// Starts, watches and stops the local llama-server process, one model at a time.

using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Storage;

namespace ScipIA.Core.Engine;

public class LlamaServerEngine : IChatEngine
{

    // Error of the graphics card when Windows lacks memory, known and intermittent: github.com/ollama/ollama/issues/17380
    private const string CARD_REFUSAL="shared object initialization failed";

    private readonly AppPaths Paths;
    private readonly ModelCatalog Catalog;
    private readonly string ProcessIdPath;
    private Process? Server;
    private ChatClient? Client;
    private TextWriter? Log;
    private volatile bool IsCardRefusing;
    private bool IsCautious;

    public ModelProfile? Model { get; private set; }
    public event Action<EngineActivity>? ActivityChanged;

    public LlamaServerEngine(AppPaths Paths,ModelCatalog Catalog)
    {

        this.Paths=Paths;
        this.Catalog=Catalog;
        ProcessIdPath=Path.Combine(Paths.Logs,"moteur.pid");

    }
    // Keeps the paths needed to start the engine later.

    public string? GetServerPath()
    {

        string Name=OperatingSystem.IsWindows()?"llama-server.exe":"llama-server";
        string[] Files=Directory.GetFiles(Paths.Tools,Name,SearchOption.AllDirectories);

        return Files.Length==0?null:Files[0];

    }
    // Returns the llama-server program found in the tools folder.

    public Task SetModelAsync(ModelProfile Profile,CancellationToken Cancellation)
    {

        if(Catalog.GetModelFile(Profile) is null)
            throw new FileNotFoundException("Modèle absent du dossier Modeles : "+Profile.DisplayName+" (nom attendu : *"+Profile.FilePattern+"*.gguf)");

        if(Model?.Id!=Profile.Id)
            SetStopped();

        // The process starts on the first request, so browsing models costs nothing
        Model=Profile;

        return Task.CompletedTask;

    }
    // Selects a model and frees the memory used by the previous one.

    public Task SetUnloadedAsync()
    {

        SetStopped();

        return Task.CompletedTask;

    }
    // Stops the engine but keeps the model selected.

    public async Task<ChatResult> GetAnswerAsync(ChatRequest Request,Action<string>? TokenReceived,CancellationToken Cancellation)
    {

        if(Client is null||Server is null||Server.HasExited)
            await SetStartedAsync(Cancellation);

        return await Client!.GetAnswerAsync(Request,TokenReceived,Cancellation);

    }
    // Starts the engine when needed, then forwards the request.

    private async Task SetStartedAsync(CancellationToken Cancellation)
    {

        // The refusal can also come later, during an answer
        if(IsCardRefusing)
            IsCautious=true;

        try
        {

            await SetServerStartedAsync(false,Cancellation);

        }
        catch(InvalidOperationException) when(IsCardRefusing&&!IsCautious)
        {

            // Kept until ScipIA closes, so the next loadings do not lose two minutes on the same refusal
            IsCautious=true;
            await SetServerStartedAsync(true,Cancellation);

        }

    }
    // Starts the engine, and tries once more in a cautious way when the graphics card refuses.

    private async Task SetServerStartedAsync(bool IsLogKept,CancellationToken Cancellation)
    {

        SetStopped();
        SetOrphanStopped();
        IsCardRefusing=false;

        ModelProfile Profile=Model??throw new InvalidOperationException("Aucun modèle sélectionné.");
        string ServerPath=GetServerPath()??throw new FileNotFoundException("llama-server est absent du dossier Outils.");
        string ModelFile=Catalog.GetModelFile(Profile)??throw new FileNotFoundException("Fichier du modèle introuvable : "+Profile.DisplayName);
        int Port=GetFreePort();
        string ApiKey=Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

        ProcessStartInfo Info=new ProcessStartInfo(ServerPath)
        {

            UseShellExecute=false,
            CreateNoWindow=true,
            RedirectStandardError=true,
            RedirectStandardOutput=true,
            WorkingDirectory=Path.GetDirectoryName(ServerPath)!

        };
        string[] Arguments=["--offline","--host","127.0.0.1","--port",Port.ToString(),"-m",ModelFile,"-c",Profile.ContextSize.ToString(),"-np",
            "1","--load-mode",IsCautious?"auto":Profile.LoadMode,"--reasoning-budget",Profile.ReasoningBudget.ToString(),"--reasoning-budget-message",
            "\nI have analysed enough. I now write the final answer.\n"];

        for(int Index=0;Index<Arguments.Length;Index++)
            Info.ArgumentList.Add(Arguments[Index]);

        for(int Index=0;Index<Profile.Arguments.Count;Index++)
            Info.ArgumentList.Add(Profile.Arguments[Index]);

        // The key goes through the environment, so other programs cannot read it in the command line
        Info.Environment["LLAMA_API_KEY"]=ApiKey;

        // The card loads its programs at the start, before the model fills the memory: github.com/ollama/ollama/pull/18978
        if(IsCautious)
            Info.Environment["CUDA_MODULE_LOADING"]="EAGER";

        // Both output streams write from different threads, so the log is shared safely
        TextWriter CurrentLog=TextWriter.Synchronized(new StreamWriter(Path.Combine(Paths.Logs,"moteur-"+Profile.Id+".log"),IsLogKept) { AutoFlush=true });
        Log=CurrentLog;
        Server=new Process { StartInfo=Info };
        Server.OutputDataReceived+=(Sender,Event)=>SetLogLine(CurrentLog,Event.Data);
        Server.ErrorDataReceived+=(Sender,Event)=>SetLogLine(CurrentLog,Event.Data);
        Server.Start();
        Server.BeginOutputReadLine();
        Server.BeginErrorReadLine();
        File.WriteAllText(ProcessIdPath,Server.Id.ToString());

        ChatClient Candidate=new ChatClient(new Uri("http://127.0.0.1:"+Port+"/"),ApiKey) { ActivityReceived=Sign=>ActivityChanged?.Invoke(Sign) };
        ActivityChanged?.Invoke(new EngineActivity { Stage=EngineStage.Loading });

        try
        {

            for(bool IsReady=false;!IsReady;)
            {

                if(Server.HasExited)
                {

                    // The last lines arrive after the end of the process, and they hold the cause
                    await Server.WaitForExitAsync(Cancellation);

                    throw new InvalidOperationException((IsCardRefusing
                        ?"La carte graphique a refusé le modèle, sans doute par manque de mémoire libre. Ferme les programmes lourds, comme le navigateur ou un jeu, puis réessaie."
                        :"Le moteur s'est arrêté au chargement.")+" Détail dans Journaux/moteur-"+Profile.Id+".log");

                }

                await Task.Delay(500,Cancellation);
                IsReady=await Candidate.IsReadyAsync(Cancellation);

            }

            Client=Candidate;

        }
        catch
        {

            Candidate.Dispose();
            SetStopped();
            throw;

        }

    }
    // Runs llama-server offline on a private port and waits until the model is loaded.

    private void SetLogLine(TextWriter Target,string? Line)
    {

        try
        {

            if(Line is null)
                return;

            if(Line.Contains(CARD_REFUSAL,StringComparison.Ordinal))
                IsCardRefusing=true;

            Target.WriteLine(Line);

        }
        catch(ObjectDisposedException)
        {
        }

    }
    // Adds a line to the engine log and notices a refusal of the card, ignoring the lines received after the stop.

    private static int GetFreePort()
    {

        TcpListener Listener=new TcpListener(IPAddress.Loopback,0);
        Listener.Start();
        int Port=((IPEndPoint)Listener.LocalEndpoint).Port;
        Listener.Stop();

        return Port;

    }
    // Asks the system for an unused local port.

    private void SetOrphanStopped()
    {

        if(!File.Exists(ProcessIdPath)||!int.TryParse(File.ReadAllText(ProcessIdPath),out int ProcessId))
            return;

        try
        {

            using Process Orphan=Process.GetProcessById(ProcessId);

            // Identifiers are recycled, so the program name is checked before any stop
            if(Orphan.ProcessName=="llama-server")
                Orphan.Kill(true);

        }
        catch(Exception Error) when(Error is ArgumentException or InvalidOperationException)
        {
        }

        File.Delete(ProcessIdPath);

    }
    // Stops an engine left behind by a previous crash of ScipIA.

    private void SetStopped()
    {

        Client?.Dispose();
        Client=null;

        if(Server is not null)
        {

            try
            {

                if(!Server.HasExited)
                {

                    Server.Kill(true);
                    Server.WaitForExit(10000);

                }

            }
            catch(InvalidOperationException)
            {
            }

            Server.Dispose();
            Server=null;
            File.Delete(ProcessIdPath);

        }

        Log?.Dispose();
        Log=null;

    }
    // Stops the engine and frees its memory.

    public ValueTask DisposeAsync()
    {

        SetStopped();

        return ValueTask.CompletedTask;

    }
    // Stops the engine when ScipIA closes.

}
