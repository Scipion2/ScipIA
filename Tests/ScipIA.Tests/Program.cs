// Runs every ScipIA test without any external package, so it works offline.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Api;
using ScipIA.Core.Agent;
using ScipIA.Core.Compilers;
using ScipIA.Core.Engine;
using ScipIA.Core.Network;
using ScipIA.Core.Permissions;
using ScipIA.Core.Planning;
using ScipIA.Core.Platform;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Tests;

public class ScriptedEngine : IChatEngine
{

    private readonly Queue<string> Answers;

    public ModelProfile? Model { get; private set; }
    public int UnloadCount { get; private set; }
    public bool IsReviewing { get; set; }
    public event Action<EngineActivity>? ActivityChanged;
    public List<ChatRequest> Requests { get; }=new List<ChatRequest>();

    public ScriptedEngine(params string[] Answers)
    {

        this.Answers=new Queue<string>(Answers);

    }
    // Prepares the answers returned one after the other.

    public Task SetModelAsync(ModelProfile Profile,CancellationToken Cancellation)
    {

        Model=Profile;

        return Task.CompletedTask;

    }
    // Remembers the model chosen.

    public Task SetUnloadedAsync()
    {

        UnloadCount++;

        return Task.CompletedTask;

    }
    // Counts the restarts of the engine.

    public Task<ChatResult> GetAnswerAsync(ChatRequest Request,Action<string>? TokenReceived,CancellationToken Cancellation)
    {

        // The review of the form is tested apart: elsewhere it is skipped, as when the engine fails
        if(!IsReviewing&&Request.Messages[^1].Content.Contains("does not respect some mandatory rules"))
            throw new InvalidOperationException("Relecture non preparee");

        Requests.Add(Request);

        ActivityChanged?.Invoke(new EngineActivity { Stage=EngineStage.Writing,Count=1 });

        // CUT and STOP simulate a truncated answer and a crash
        if(Answers.Count==0||Answers.Peek()=="STOP")
        {

            Answers.TryDequeue(out string? Ignored);
            throw new IOException("Coupure simulee");

        }

        string Answer=Answers.Dequeue();

        return Task.FromResult(new ChatResult { Content=Answer,IsTruncated=Answer=="CUT" });

    }
    // Returns the next prepared answer.

    public ValueTask DisposeAsync()
    {

        return ValueTask.CompletedTask;

    }
    // Nothing to release.

}

public class ScriptedApprover : IBatchApprover
{

    private readonly int RefusedIndex;

    public List<Batch> Batches { get; }=new List<Batch>();
    public int ModelChangeCount { get; private set; }
    public bool IsModelChangeAccepted { get; set; }

    public ScriptedApprover(int RefusedIndex=-1)
    {

        this.RefusedIndex=RefusedIndex;

    }
    // Accepts every batch except the one at the given position.

    public Task<bool> IsApprovedAsync(Batch Request,CancellationToken Cancellation)
    {

        Batches.Add(Request);

        return Task.FromResult(Batches.Count-1!=RefusedIndex);

    }
    // Records the batch and answers.

    public Task<bool> IsModelChangeApprovedAsync(ModelProfile Stronger,string Reason,CancellationToken Cancellation)
    {

        ModelChangeCount++;

        return Task.FromResult(IsModelChangeAccepted);

    }
    // Records the question and answers.

}

public static class Program
{

    private static readonly string TestRoot=Path.Combine(Path.GetTempPath(),"ScipIA_Tests_"+Guid.NewGuid().ToString("N"));
    private static int RootCount;

    private const string PLAN="{\"Summary\":\"Greeter\",\"Blocks\":[{\"Name\":\"Greeting\",\"Purpose\":\"Text\",\"DependsOn\":[],\"Files\":[{\"Path\":\"Greeting/Greeter.cs\",\"Purpose\":\"Greeter.GetText\"}]},{\"Name\":\"Main\",\"Purpose\":\"Entry\",\"DependsOn\":[\"Greeting\"],\"Files\":[{\"Path\":\"Program.cs\",\"Purpose\":\"Entry point\"}]}]}";
    private const string GREETER="```csharp\nusing System;\n\nnamespace Demo;\n\npublic static class Greeter\n{\n\n    public static string GetText()\n    {\n\n        return \"Bonjour\";\n\n    }\n\n}\n```";
    private const string ENTRY="```csharp\nusing System;\nusing Demo;\n\nConsole.WriteLine(Greeter.GetText());\n```";
    private const string BROKEN="```csharp\nusing System;\n\nConsole.WriteLine(Missing.GetText());\n```";

    public static async Task<int> Main()
    {

        List<(string Name,Func<Task> Test)> Tests=new List<(string Name,Func<Task> Test)>();
        Tests.Add(("Chemins dangereux refuses",SetDangerousPathsTestedAsync));
        Tests.Add(("Lien symbolique refuse",SetLinkTestedAsync));
        Tests.Add(("Ecriture hors lot refusee",SetBatchTestedAsync));
        Tests.Add(("Sauvegarde et retour arriere",SetBackupTestedAsync));
        Tests.Add(("Plans invalides detectes",SetPlansTestedAsync));
        Tests.Add(("Plan corrige apres refus",SetPlanRetryTestedAsync));
        Tests.Add(("Lecture du code rendu",SetCodeReaderTestedAsync));
        Tests.Add(("Contrats sans le corps des fonctions",SetContractTestedAsync));
        Tests.Add(("Mode en ligne limite dans le temps",SetGateTestedAsync));
        Tests.Add(("Requete web refusee hors ligne",SetHandlerTestedAsync));
        Tests.Add(("Installation : seuls les sites officiels",SetOfficialTestedAsync));
        Tests.Add(("Installation : reprise et empreinte",SetDownloadTestedAsync));
        Tests.Add(("Installation : fichier modifie refuse",SetTamperedTestedAsync));
        Tests.Add(("Installation : refusee hors ligne",SetOfflineDownloadTestedAsync));
        Tests.Add(("Installation : archives du moteur",SetEngineFilesTestedAsync));
        Tests.Add(("Moteur distant refuse",SetRemoteEngineTestedAsync));
        Tests.Add(("Lecture du flux du moteur",SetStreamTestedAsync));
        Tests.Add(("Reflexion separee du texte et comptee",SetThoughtTestedAsync));
        Tests.Add(("Etat visible : travail, attente, silence, fin",SetActivityTestedAsync));
        Tests.Add(("Moteur en panne relance",SetEngineFailureTestedAsync));
        Tests.Add(("Bloc coince : modele puissant sur accord",SetEscalationTestedAsync));
        Tests.Add(("Bloc coince : refus respecte",SetEscalationRefusedTestedAsync));
        Tests.Add(("Ancien catalogue toujours lisible",SetOldCatalogTestedAsync));
        Tests.Add(("Flux coupe detecte",SetCutStreamTestedAsync));
        Tests.Add(("Changement de modele, conversation gardee",SetModelSwitchTestedAsync));
        Tests.Add(("Historique limite a la memoire du modele",SetHistoryTestedAsync));
        Tests.Add(("Reglages conserves",SetSettingsTestedAsync));
        Tests.Add(("Projet C# complet en deux blocs",SetCSharpProjectTestedAsync));
        Tests.Add(("Correction apres erreur",SetCorrectionTestedAsync));
        Tests.Add(("Lot refuse, rien n'est ecrit",SetRefusalTestedAsync));
        Tests.Add(("Reprise apres coupure",SetResumeTestedAsync));
        Tests.Add(("Arret propre sur erreur repetee",SetBlockedTestedAsync));
        Tests.Add(("Reponse coupee redemandee",SetTruncatedTestedAsync));
        Tests.Add(("Mise en forme : regles appliquees, sens du code garde",ChangeTests.SetTidyTestedAsync));
        Tests.Add(("Relecture : code conforme garde seulement s'il compile",ChangeTests.SetReviewTestedAsync));
        Tests.Add(("Retouche : faite, annulee, refusee, ratee, coupee",ChangeTests.SetChangeTestedAsync));
        Tests.Add(("Retouche : reponses dangereuses refusees",ChangeTests.SetChangePlanTestedAsync));
        Tests.Add(("Mise a jour : signature et numeros",UpdateTests.SetSignatureTestedAsync));
        Tests.Add(("Mise a jour : recherche et telechargement",UpdateTests.SetReleaseTestedAsync));
        Tests.Add(("Materiel : lecture de ce PC",HardwareTests.SetReadingTestedAsync));
        Tests.Add(("Materiel : modeles conseilles sur 45 PC",HardwareTests.SetAdviceTestedAsync));
        Tests.Add(("Materiel : modeles installes reconnus",HardwareTests.SetCatalogTestedAsync));
        Tests.Add(("Outils : extraction, carte graphique",ChangeTests.SetToolTestedAsync));
        Tests.Add(("Styles : couleurs sures et lisibles",SetStylesTestedAsync));
        Tests.Add(("Projet C complet",SetCProjectTestedAsync));
        Tests.Add(("Telephone : appairage, commandes, coupure, revocation",LinkTests.SetVisitTestedAsync));
        Tests.Add(("Telephone : mauvaise cle, espionnage, rejeu, bruit",LinkTests.SetHostileTestedAsync));
        Tests.Add(("Telephone : message double refuse",LinkTests.SetRepeatedTestedAsync));
        Tests.Add(("Telephone : code et adresses",LinkTests.SetCodeTestedAsync));
        Tests.Add(("Telephone : cles protegees sur le disque",LinkTests.SetSecretFileTestedAsync));
        Tests.Add(("Blocage de la veille",SetSleepTestedAsync));

        int Passed=0;
        int Skipped=0;

        for(int Index=0;Index<Tests.Count;Index++)
        {

            try
            {

                await Tests[Index].Test();
                Passed++;
                Console.WriteLine("[OK]     "+Tests[Index].Name);

            }
            catch(NotSupportedException Reason)
            {

                Skipped++;
                Console.WriteLine("[IGNORE] "+Tests[Index].Name+" : "+Reason.Message);

            }
            catch(Exception Error)
            {

                Console.WriteLine("[ECHEC]  "+Tests[Index].Name+" : "+Error.Message);

            }

        }

        if(Directory.Exists(TestRoot))
            Directory.Delete(TestRoot,true);

        int Failed=Tests.Count-Passed-Skipped;
        Console.WriteLine("\n"+Passed+" reussis, "+Failed+" en echec, "+Skipped+" ignores.");

        return Failed==0?0:1;

    }
    // Runs the tests one by one and returns 0 when none failed.

    //[Section Helpers]

    private static void SetChecked(bool IsTrue,string Message)
    {

        if(!IsTrue)
            throw new InvalidOperationException(Message);

    }
    // Fails the test when a condition is false.

    private static void SetRefused<TError>(Action Attempt,string Message) where TError : Exception
    {

        try
        {

            Attempt();

        }
        catch(TError)
        {

            return;

        }

        throw new InvalidOperationException(Message);

    }
    // Fails the test when an action is not refused.

    private static AppPaths GetPaths()
    {

        RootCount++;

        return new AppPaths(Path.Combine(TestRoot,"Root"+RootCount));

    }
    // Returns a fresh ScipIA folder in the temporary folder of the system.

    private static ProjectState GetState()
    {

        return new ProjectState { Name="Demo",Language=ProjectLanguage.CSharp,Plan=System.Text.Json.JsonSerializer.Deserialize<ProjectPlan>(PLAN)! };

    }
    // Returns the sample project of two blocks.

    private static void SetProgressIgnored(string Text)
    {
    }
    // Hides the progress during the tests.

    //[Section Security]

    private static Task SetDangerousPathsTestedAsync()
    {

        string[] Paths=["../Out.cs","A/../../Out.cs","/etc/Out.cs","C:\\Windows\\Out.cs","\\\\Server\\Share\\Out.cs","Demo.csproj","Directory.Build.targets","Run.cmd","Run.ps1",".git/Out.cs","A/.hidden.cs","File.cs:Stream.cs","CON.cs","nul.txt","LPT1.cs","obj/Out.cs","Out.cs ","A//Out.cs",""," ","A/B/C/D/E.cs","Name.g.cs"];

        for(int Index=0;Index<Paths.Length;Index++)
        {

            string Candidate=Paths[Index];

            // A trailing space is only trimmed, the result is then a normal path
            if(Candidate=="Out.cs ")
                SetChecked(ProjectWorkspace.GetNormalizedPath(Candidate)=="Out.cs","Espace final conserve");
            else
                SetRefused<UnauthorizedAccessException>(()=>ProjectWorkspace.GetNormalizedPath(Candidate),"Accepte : "+Candidate);

        }

        SetChecked(ProjectWorkspace.GetNormalizedPath("Block\\File.cs")=="Block/File.cs","Chemin normal refuse");
        SetRefused<ArgumentException>(()=>new ProjectWorkspace(GetPaths(),"../App"),"Nom de projet dangereux accepte");
        SetChecked(ProjectWorkspace.GetProjectName("Projet Buzzer")=="ProjetBuzzer","Espace mal converti");
        SetChecked(ProjectWorkspace.GetProjectName("l'été à la-mer 2")=="LEteALaMer2","Accents mal convertis");
        SetChecked(ProjectWorkspace.GetProjectName("PremierTest2")=="PremierTest2","Nom deja correct modifie");
        SetRefused<ArgumentException>(()=>ProjectWorkspace.GetProjectName("2048"),"Nom commencant par un chiffre accepte");
        SetRefused<ArgumentException>(()=>ProjectWorkspace.GetProjectName("con"),"Nom reserve accepte");
        SetRefused<ArgumentException>(()=>ProjectWorkspace.GetProjectName(" !? "),"Nom vide accepte");

        return Task.CompletedTask;

    }
    // Tries to leave the project folder in every known way.

    private static Task SetLinkTestedAsync()
    {

        AppPaths Paths=GetPaths();
        ProjectWorkspace Workspace=new ProjectWorkspace(Paths,"Demo");
        Batch Approved=new Batch();
        Approved.Files.Add("Link/Out.cs");
        Directory.CreateDirectory(Workspace.Folder);

        try
        {

            Directory.CreateSymbolicLink(Path.Combine(Workspace.Folder,"Link"),Paths.Logs);

        }
        catch(Exception Error) when(Error is IOException or UnauthorizedAccessException)
        {

            throw new NotSupportedException("Windows reserve la creation de liens aux administrateurs");

        }

        SetRefused<UnauthorizedAccessException>(()=>Workspace.SetText("Link/Out.cs","x",Approved),"Lien suivi");

        return Task.CompletedTask;

    }
    // Checks that a link cannot lead out of the project.

    private static Task SetBatchTestedAsync()
    {

        ProjectWorkspace Workspace=new ProjectWorkspace(GetPaths(),"Demo");
        Batch Approved=new Batch();
        Approved.Files.Add("A.cs");
        SetRefused<UnauthorizedAccessException>(()=>Workspace.SetText("B.cs","x",Approved),"Fichier hors lot accepte");
        SetChecked(!Directory.Exists(Workspace.Folder),"Dossier cree malgre le refus");

        return Task.CompletedTask;

    }
    // Checks that only approved files can be written.

    private static Task SetBackupTestedAsync()
    {

        ProjectWorkspace Workspace=new ProjectWorkspace(GetPaths(),"Demo");
        Batch Approved=new Batch();
        Approved.Files.Add("A.cs");
        Workspace.SetText("A.cs","one",Approved);
        SetChecked(!Workspace.SetPreviousText("A.cs"),"Version inattendue");
        Workspace.SetText("A.cs","two",Approved);
        SetChecked(Workspace.SetPreviousText("A.cs")&&Workspace.GetText("A.cs")=="one","Version precedente perdue");

        return Task.CompletedTask;

    }
    // Checks that an overwritten file can be restored.

    //[Section Planning]

    private static Task SetPlansTestedAsync()
    {

        ProjectPlan Plan=GetState().Plan;
        SetChecked(PlanChecker.GetProblem(Plan,"Program.cs",3,true) is null,"Plan valable refuse");
        SetChecked(PlanChecker.GetProblem(Plan,"Program.cs",3,false) is not null,"Deux blocs acceptes sans decoupage");

        Plan.Blocks[0].DependsOn.Add("Main");
        SetChecked(PlanChecker.GetProblem(Plan,"Program.cs",3,true) is not null,"Cycle accepte");

        Plan=GetState().Plan;
        Plan.Blocks[0].Files.Add(new PlannedFile { Path="Greeting/Two.cs" });
        SetChecked(PlanChecker.GetProblem(Plan,"Program.cs",1,true) is not null,"Bloc trop gros accepte");

        Plan=GetState().Plan;
        Plan.Blocks[0].Files[0].Path="../Out.cs";
        SetChecked(PlanChecker.GetProblem(Plan,"Program.cs",3,true) is not null,"Chemin interdit accepte");

        Plan=GetState().Plan;
        Plan.Blocks.Reverse();
        SetChecked(PlanChecker.GetProblem(Plan,"Program.cs",3,true) is not null,"Mauvais ordre accepte");

        return Task.CompletedTask;

    }
    // Checks each rule of a plan.

    private static async Task SetPlanRetryTestedAsync()
    {

        ScriptedEngine Engine=new ScriptedEngine("not json",PLAN.Replace("Program.cs","Other.cs"),PLAN);
        ProjectPlan Plan=await new PlanBuilder(Engine).GetPlanAsync("Say hello",ProjectLanguage.CSharp,false,"Program.cs",3,true,CancellationToken.None);
        SetChecked(Plan.Blocks.Count==2&&Engine.Requests.Count==3,"Le plan n'a pas ete corrige");

    }
    // Checks that a wrong plan is sent back to the model.

    private static Task SetCodeReaderTestedAsync()
    {

        SetChecked(CodeReader.GetCode("Text\n```csharp\nint A;\n```\nEnd")=="int A;\n","Code non trouve");
        SetChecked(CodeReader.GetCode("no code") is null,"Texte pris pour du code");
        SetChecked(CodeReader.GetCode("```\nA\n```\n```\nB\n```") is null,"Reponse ambigue acceptee");
        SetChecked(CodeReader.GetCode("```\nunfinished") is null,"Bloc non ferme accepte");

        return Task.CompletedTask;

    }
    // Checks the extraction of the code.

    private static Task SetContractTestedAsync()
    {

        string Contract=CodeReader.GetContract("A.cs","namespace N;\npublic interface IThing\n{\n    // Comment\n    int GetCount();\n}\npublic class Thing\n{\n    private int Secret;\n    public int GetCount()\n    {\n        return Secret;\n    }\n}\n");
        SetChecked(Contract.Contains("int GetCount();")&&Contract.Contains("public class Thing"),"Signature absente : "+Contract);
        SetChecked(!Contract.Contains("Secret"),"Detail prive transmis");

        return Task.CompletedTask;

    }
    // Checks that the context sent to the model stays short.

    //[Section Network]

    private static async Task SetGateTestedAsync()
    {

        using OnlineGate Gate=new OnlineGate();
        SetChecked(Gate.GetRemaining()==TimeSpan.Zero,"Ouvert au demarrage");
        SetRefused<ArgumentOutOfRangeException>(()=>Gate.SetOnline(TimeSpan.FromHours(2)),"Duree trop longue acceptee");
        Gate.SetOnline(TimeSpan.FromMilliseconds(300));
        CancellationToken Session=Gate.GetSessionToken();
        await Task.Delay(700);
        SetChecked(Session.IsCancellationRequested,"Acces toujours ouvert");
        SetRefused<InvalidOperationException>(()=>Gate.GetSessionToken(),"Acces encore donne");

    }
    // Checks the automatic cut.

    private static async Task SetHandlerTestedAsync()
    {

        using OnlineGate Gate=new OnlineGate();
        using HttpClient Client=new HttpClient(new OnlineHandler(Gate,new HttpClientHandler()));

        try
        {

            await Client.GetAsync("http://127.0.0.1:9/");

        }
        catch(InvalidOperationException)
        {

            return;

        }

        throw new InvalidOperationException("Requete partie hors ligne");

    }
    // Checks that nothing leaves while the door is closed.

    //[Section Installation]

    private static Task SetOfficialTestedAsync()
    {

        string[] Refused=["http://huggingface.co/a","https://huggingface.co.evil.com/a","https://evilhf.co/a","https://github.com.evil.com/a","https://example.com/a"];

        for(int Index=0;Index<Refused.Length;Index++)
            SetChecked(!Downloader.IsOfficial(new Uri(Refused[Index])),"Site accepte : "+Refused[Index]);

        SetChecked(Downloader.IsOfficial(new Uri("https://us.aws.cdn.hf.co/a"))&&Downloader.IsOfficial(new Uri("https://github.com/a")),"Site officiel refuse");

        return Task.CompletedTask;

    }
    // Checks look-alike addresses.

    private static async Task SetFileServedAsync(HttpListener Listener,byte[] Content,int CutCount,List<string> Ranges)
    {

        for(int Index=0;Index<=CutCount;Index++)
        {

            HttpListenerContext Context=await Listener.GetContextAsync();
            string Range=Context.Request.Headers["Range"]??"";
            Ranges.Add(Range);
            int Start=Range==""?0:int.Parse(Range.Replace("bytes=","").TrimEnd('-'));
            Context.Response.StatusCode=Range==""?200:206;

            // Each cut sends a third of the file, then drops the connection
            Context.Response.ContentLength64=Content.Length-Start;
            int Count=Index<CutCount?Content.Length/3:Content.Length-Start;
            await Context.Response.OutputStream.WriteAsync(Content.AsMemory(Start,Count));
            await Context.Response.OutputStream.FlushAsync();

            if(Index<CutCount)
            {

                await Task.Delay(300);
                Context.Response.Abort();

            }
            else
                Context.Response.Close();

        }

    }
    // Serves a file and cuts the connection the given number of times.

    private static async Task<List<string>> GetDownloadRangesAsync(string TargetPath,byte[] Served,string Hash,int CutCount)
    {

        using HttpListener Listener=new HttpListener();
        string Address="http://127.0.0.1:"+(20000+Random.Shared.Next(20000))+"/";
        Listener.Prefixes.Add(Address);
        Listener.Start();
        List<string> Ranges=new List<string>();
        Task Server=SetFileServedAsync(Listener,Served,CutCount,Ranges);
        using OnlineGate Gate=new OnlineGate();
        Gate.SetOnline(TimeSpan.FromMinutes(1));
        using Downloader Client=new Downloader(Gate,Site=>Site.Host=="127.0.0.1") { RetryDelay=TimeSpan.FromMilliseconds(50) };
        await Client.SetDownloadedAsync(new InstallFile(Address+"file","file",Served.Length,Hash),TargetPath,Step=>{},CancellationToken.None);
        await Server;

        return Ranges;

    }
    // Downloads from a local server and returns the positions requested.

    private static async Task SetDownloadTestedAsync()
    {

        byte[] Content=new byte[3000000];
        Random.Shared.NextBytes(Content);
        string TargetPath=Path.Combine(GetPaths().Models,"file.gguf");
        List<string> Ranges=await GetDownloadRangesAsync(TargetPath,Content,Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Content)),2);
        SetChecked(Ranges.Count==3&&Ranges[1]!=""&&Ranges[2]!="","Pas de reprise : "+string.Join(",",Ranges));
        SetChecked(File.ReadAllBytes(TargetPath).AsSpan().SequenceEqual(Content)&&!File.Exists(TargetPath+".partiel"),"Fichier incorrect");

    }
    // Cuts the connection twice, the file must still be complete.

    private static async Task SetTamperedTestedAsync()
    {

        string TargetPath=Path.Combine(GetPaths().Models,"file.gguf");

        try
        {

            await GetDownloadRangesAsync(TargetPath,new byte[1000],new string('0',64),0);

        }
        catch(InvalidDataException)
        {

            SetChecked(!File.Exists(TargetPath)&&!File.Exists(TargetPath+".partiel"),"Fichier refuse mais conserve");
            return;

        }

        throw new InvalidOperationException("Fichier modifie accepte");

    }
    // Checks that a wrong hash removes the file.

    private static async Task SetOfflineDownloadTestedAsync()
    {

        AppPaths Paths=GetPaths();
        using OnlineGate Gate=new OnlineGate();

        try
        {

            await new Installer(Paths,Gate).SetModelInstalledAsync("leger",Step=>{},CancellationToken.None);

        }
        catch(InvalidOperationException)
        {

            SetChecked(Directory.GetFiles(Paths.Models).Length==0,"Fichier cree hors ligne");
            return;

        }

        throw new InvalidOperationException("Telechargement parti hors ligne");

    }
    // Checks that nothing is downloaded without the agreement of the user.

    private static Task SetEngineFilesTestedAsync()
    {

        string Release="{\"assets\":[{\"name\":\"llama-b11785-bin-win-cuda-12.4-x64.zip\",\"digest\":\"sha256:aa\",\"size\":5,\"browser_download_url\":\"https://github.com/a\"},{\"name\":\"cudart-llama-bin-win-cuda-12.4-x64.zip\",\"digest\":\"sha256:bb\",\"size\":6,\"browser_download_url\":\"https://github.com/b\"}]}";
        List<InstallFile> Files=InstallCatalog.GetEngineFiles(Release,"cuda");
        SetChecked(Files.Count==2&&Files[0].Hash=="aa"&&Files[1].Size==6,"Archives mal lues");
        SetRefused<InvalidOperationException>(()=>InstallCatalog.GetEngineFiles(Release.Replace("sha256:bb",""),"cuda"),"Archive sans empreinte acceptee");

        AppPaths Paths=GetPaths();
        List<string> Archives=new List<string>();

        for(int Index=0;Index<2;Index++)
        {

            string Source=Path.Combine(Paths.Root,"Source"+Index);
            Directory.CreateDirectory(Source);
            File.WriteAllText(Path.Combine(Source,Index==0?"llama-server.exe":"library.dll"),"x");
            Archives.Add(Path.Combine(Paths.Tools,Index+".zip"));
            System.IO.Compression.ZipFile.CreateFromDirectory(Source,Archives[Index]);

        }

        Installer.SetArchivesExtracted(Archives,Path.Combine(Paths.Tools,"llama"));
        SetChecked(File.Exists(Path.Combine(Paths.Tools,"llama","llama-server.exe"))&&File.Exists(Path.Combine(Paths.Tools,"llama","library.dll"))&&!File.Exists(Archives[0]),"Extraction incorrecte");

        return Task.CompletedTask;

    }
    // Checks the choice of the archives and their extraction.

    //[Section Engine]

    private static Task SetRemoteEngineTestedAsync()
    {

        SetRefused<ArgumentException>(()=>new ChatClient(new Uri("http://192.168.1.10:8080/"),"key"),"Adresse distante acceptee");

        return Task.CompletedTask;

    }
    // Checks that the engine address must be local.

    private static async Task<ChatResult> GetStreamedAnswerAsync(string Stream)
    {

        TcpListener Listener=new TcpListener(IPAddress.Loopback,0);
        Listener.Start();
        int Port=((IPEndPoint)Listener.LocalEndpoint).Port;
        Task Server=Task.Run(async ()=>
        {

            using TcpClient Connection=await Listener.AcceptTcpClientAsync();
            NetworkStream Network=Connection.GetStream();
            int Count=await Network.ReadAsync(new byte[65536]);
            SetChecked(Count>0,"Requete vide");
            await Network.WriteAsync(Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n"+Stream));

        });

        try
        {

            using ChatClient Client=new ChatClient(new Uri("http://127.0.0.1:"+Port+"/"),"key");
            ChatRequest Request=new ChatRequest();
            Request.Messages.Add(new ChatMessage("user","Hi"));

            return await Client.GetAnswerAsync(Request,null,CancellationToken.None);

        }
        finally
        {

            await Server;
            Listener.Stop();

        }

    }
    // Plays a prepared stream through a real local connection.

    private static async Task SetStreamTestedAsync()
    {

        string Stream="data: {\"choices\":[{\"delta\":{\"role\":\"assistant\",\"content\":null}}]}\n\ndata: {\"choices\":[{\"delta\":{\"content\":\"Été \"}}]}\n\ndata: {\"choices\":[{\"delta\":{\"content\":\"ok\"},\"finish_reason\":null}]}\n\ndata: {\"choices\":[{\"delta\":{},\"finish_reason\":\"length\"}],\"timings\":{\"predicted_n\":2,\"predicted_per_second\":3.5}}\n\ndata: [DONE]\n\n";
        ChatResult Result=await GetStreamedAnswerAsync(Stream);
        SetChecked(Result.Content=="Été ok","Texte recu : "+Result.Content);
        SetChecked(Result.IsTruncated&&Result.TokenCount==2&&Result.TokensPerSecond==3.5,"Mesures incorrectes");

    }
    // Checks the text, the accents, the limit and the speed.

    private static async Task SetThoughtTestedAsync()
    {

        string Stream="data: {\"choices\":[{\"delta\":{\"reasoning_content\":\"Hmm\"}}],\"timings\":{\"predicted_n\":7}}\n\ndata: {\"choices\":[{\"delta\":{\"content\":\"Yes\"}}],\"timings\":{\"predicted_n\":9,\"prompt_n\":5,\"prompt_per_second\":50.0}}\n\ndata: [DONE]\n\n";
        ChatResult Result=await GetStreamedAnswerAsync(Stream);
        SetChecked(Result.Content=="Yes","La reflexion est melangee au texte : "+Result.Content);
        ChatResult Late=await GetStreamedAnswerAsync("data: {\"choices\":[{\"delta\":{\"content\":\"Draft\\n</think>\\n\\nFinal\"}}]}\n\ndata: [DONE]\n\n");
        SetChecked(Late.Content=="Final","Fin de reflexion laissee dans la reponse : "+Late.Content);
        SetChecked(Result.ThoughtCount==7&&Result.TokenCount==9&&Result.ReadTokensPerSecond==50,"Comptes incorrects");

    }
    // Checks that the thinking never reaches a file.

    private static async Task SetActivityTestedAsync()
    {

        AppPaths Paths=GetPaths();
        ScriptedEngine Engine=new ScriptedEngine(GREETER,ENTRY);
        await using ScipiaSession Session=new ScipiaSession(Paths,new ModelCatalog(Paths),Engine);
        SetChecked(Session.Activity.GetSnapshot().State==ActivityState.Ready,"Etat initial");
        ProjectState State=GetState();
        await Session.SetProjectBuiltAsync(State,new ScriptedApprover(),SetProgressIgnored,CancellationToken.None);
        SetChecked(Session.Activity.GetSnapshot().State==ActivityState.Completed,"Fin non signalee");

        string Journal=File.ReadAllText(Path.Combine(Paths.Logs,"projet-Demo.log"));
        SetChecked(Journal.Contains("[T'attend]")&&Journal.Contains("Accord reçu")&&Journal.Contains("[Terminé]"),"Journal incomplet : "+Journal);

        ProjectState Refused=GetState();
        Refused.Name="Refused";
        await Session.SetProjectBuiltAsync(Refused,new ScriptedApprover(0),SetProgressIgnored,CancellationToken.None);
        SetChecked(Session.Activity.GetSnapshot().State==ActivityState.Stopped,"Arret non signale");

        ScriptedEngine Broken=new ScriptedEngine(GREETER,BROKEN,BROKEN);
        await using ScipiaSession Other=new ScipiaSession(GetPaths(),new ModelCatalog(Paths),Broken);
        Other.Settings.MaxCorrections=1;
        await Other.SetProjectBuiltAsync(GetState(),new ScriptedApprover(),SetProgressIgnored,CancellationToken.None);
        SetChecked(Other.Activity.GetSnapshot().State==ActivityState.Failed,"Blocage non signale : "+Other.Activity.GetSnapshot().State);
        SetChecked(ActivityTracker.GetDurationText(TimeSpan.FromMinutes(127))=="2 h 07","Duree mal ecrite");

    }
    // Checks each state shown to the user and the journal on disk.

    private static async Task SetEngineFailureTestedAsync()
    {

        ScriptedEngine Engine=new ScriptedEngine("STOP",GREETER,ENTRY);
        ProjectState State=GetState();
        await new ProjectBuilder(GetPaths(),Engine,new ScriptedApprover(),SetProgressIgnored).SetProjectAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Completed&&Engine.UnloadCount==1,"Panne non rattrapee : "+State.Status);

    }
    // Crashes the engine once, the project must still finish.

    private static async Task<(ProjectState State,ScriptedEngine Engine,ScriptedApprover Approver)> GetStuckProjectAsync(bool IsAccepted,params string[] Answers)
    {

        ScriptedEngine Engine=new ScriptedEngine(Answers);
        await Engine.SetModelAsync(new ModelProfile { Id="rapide",Power=2 },CancellationToken.None);
        ScriptedApprover Approver=new ScriptedApprover { IsModelChangeAccepted=IsAccepted };
        ProjectState State=GetState();
        ProjectBuilder Builder=new ProjectBuilder(GetPaths(),Engine,Approver,SetProgressIgnored) { MaxCorrections=3,Stronger=new ModelProfile { Id="puissant",Power=3 } };
        await Builder.SetProjectAsync(State,CancellationToken.None);

        return (State,Engine,Approver);

    }
    // Builds a project whose second block keeps failing.

    private static async Task SetEscalationTestedAsync()
    {

        (ProjectState State,ScriptedEngine Engine,ScriptedApprover Approver)=await GetStuckProjectAsync(true,GREETER,BROKEN,BROKEN,BROKEN,BROKEN,ENTRY);
        SetChecked(State.Status==BuildStatus.Completed&&Approver.ModelChangeCount==1,"Etat : "+State.Status+", questions : "+Approver.ModelChangeCount);
        SetChecked(Engine.Model!.Id=="rapide","Le modele habituel n'est pas revenu");

    }
    // Checks the strong model is used once, then released.

    private static async Task SetEscalationRefusedTestedAsync()
    {

        (ProjectState State,ScriptedEngine Engine,ScriptedApprover Approver)=await GetStuckProjectAsync(false,GREETER,BROKEN,BROKEN,BROKEN,BROKEN);
        SetChecked(State.Status==BuildStatus.Blocked&&Approver.ModelChangeCount==1&&Engine.Model!.Id=="rapide","Refus ignore : "+State.Status);

    }
    // Checks that a refusal changes nothing and is asked only once.

    private static Task SetOldCatalogTestedAsync()
    {

        AppPaths Paths=GetPaths();
        File.WriteAllText(Path.Combine(Paths.Models,"catalogue.json"),"[{\"Id\":\"rapide\",\"DisplayName\":\"Qwen\",\"FilePattern\":\"Qwen\",\"Power\":2,\"ContextSize\":16384,\"Arguments\":[]}]");
        ModelProfile Profile=new ModelCatalog(Paths).Profiles[0];
        SetChecked(Profile.ReasoningBudget==1536&&Profile.LoadMode=="auto","Nouveaux reglages absents");

        return Task.CompletedTask;

    }
    // Checks that the catalogue already on the PC gets the new settings.

    private static async Task SetCutStreamTestedAsync()
    {

        try
        {

            await GetStreamedAnswerAsync("data: {\"choices\":[{\"delta\":{\"content\":\"half\"}}]}\n\n");

        }
        catch(IOException)
        {

            return;

        }

        throw new InvalidOperationException("Reponse incomplete acceptee");

    }
    // Checks that an interrupted answer is never used.

    //[Section Conversation]

    private static async Task SetModelSwitchTestedAsync()
    {

        AppPaths Paths=GetPaths();
        File.WriteAllText(Path.Combine(Paths.Models,"gpt-oss-20b-MXFP4.gguf"),"");
        File.WriteAllText(Path.Combine(Paths.Models,"Qwen3.8-27B-Q4_K_M.gguf"),"");
        ModelCatalog Catalog=new ModelCatalog(Paths);
        ScriptedEngine Engine=new ScriptedEngine("One","Two");
        await using ScipiaSession Session=new ScipiaSession(Paths,Catalog,Engine);
        await Session.SetModelAsync("leger",CancellationToken.None);
        await Session.GetReplyAsync("First",null,CancellationToken.None);
        await Session.SetModelAsync("puissant",CancellationToken.None);
        await Session.GetReplyAsync("Second",null,CancellationToken.None);
        SetChecked(Engine.Model?.Id=="puissant","Modele inchange");
        SetChecked(Engine.Requests[1].Messages.Count==4&&Engine.Requests[1].Messages[2].Content=="One","Conversation perdue");

    }
    // Checks that the second model receives what was said to the first.

    private static async Task SetHistoryTestedAsync()
    {

        AppPaths Paths=GetPaths();
        File.WriteAllText(Path.Combine(Paths.Models,"gpt-oss-20b-MXFP4.gguf"),"");
        string Long=new string('a',10000);
        ScriptedEngine Engine=new ScriptedEngine(Long,Long,"End");
        await using ScipiaSession Session=new ScipiaSession(Paths,new ModelCatalog(Paths),Engine);
        await Session.SetModelAsync("leger",CancellationToken.None);
        await Session.GetReplyAsync("First",null,CancellationToken.None);
        await Session.GetReplyAsync("Second",null,CancellationToken.None);
        await Session.GetReplyAsync("Third",null,CancellationToken.None);
        SetChecked(Engine.Requests[2].Messages.Count==6||Engine.Requests[2].Messages.Count==4,"Historique inattendu");

        int Total=0;

        for(int Index=0;Index<Engine.Requests[2].Messages.Count;Index++)
            Total+=Engine.Requests[2].Messages[Index].Content.Length;

        SetChecked(Total<16384*1.5+1000,"Historique trop long : "+Total);

    }
    // Checks that old exchanges are dropped before the memory overflows.

    private static async Task SetSettingsTestedAsync()
    {

        AppPaths Paths=GetPaths();
        ModelCatalog Catalog=new ModelCatalog(Paths);
        await using ScipiaSession First=new ScipiaSession(Paths,Catalog,new ScriptedEngine());
        First.Settings.IsBlockModeEnabled=false;
        First.Settings.MaxFilesPerBlock=5;
        First.SetSettingsSaved();
        await using ScipiaSession Second=new ScipiaSession(Paths,Catalog,new ScriptedEngine());
        SetChecked(!Second.Settings.IsBlockModeEnabled&&Second.Settings.MaxFilesPerBlock==5,"Reglages perdus");

    }
    // Checks that the settings survive a restart.

    //[Section Projects]

    private static async Task SetCSharpProjectTestedAsync()
    {

        AppPaths Paths=GetPaths();
        ScriptedApprover Approver=new ScriptedApprover();
        ProjectState State=GetState();
        await new ProjectBuilder(Paths,new ScriptedEngine(GREETER,ENTRY),Approver,SetProgressIgnored).SetProjectAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Completed,"Etat : "+State.Status+" "+State.Report);
        SetChecked(Approver.Batches.Count==2,"Un accord par bloc attendu");

        (int ExitCode,string Output)=await ProcessRunner.GetOutputAsync("dotnet",[Path.Combine(Paths.Projects,"Demo","bin","Debug","net10.0","Demo.dll")],Paths.Projects,TimeSpan.FromMinutes(1),CancellationToken.None);
        SetChecked(ExitCode==0&&Output.Trim()=="Bonjour","Sortie : "+Output);

    }
    // Builds the sample with the real compiler, then runs it.

    private static async Task SetCorrectionTestedAsync()
    {

        ScriptedEngine Engine=new ScriptedEngine(GREETER,BROKEN,ENTRY);
        ProjectState State=GetState();
        await new ProjectBuilder(GetPaths(),Engine,new ScriptedApprover(),SetProgressIgnored).SetProjectAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Completed&&State.Blocks["Main"].CorrectionCount==1,"Correction absente : "+State.Report);
        SetChecked(Engine.Requests[2].Messages[1].Content.Contains("CS0103"),"Erreur non transmise au modele");

    }
    // Checks that a compiler error is sent back and fixed.

    private static async Task SetRefusalTestedAsync()
    {

        AppPaths Paths=GetPaths();
        ScriptedEngine Engine=new ScriptedEngine(GREETER);
        ProjectState State=GetState();
        await new ProjectBuilder(Paths,Engine,new ScriptedApprover(0),SetProgressIgnored).SetProjectAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Refused&&Engine.Requests.Count==0,"Travail fait malgre le refus");
        SetChecked(Directory.GetFileSystemEntries(Paths.Projects).Length==0,"Fichier ecrit malgre le refus");

    }
    // Checks that a refusal stops everything.

    private static async Task SetResumeTestedAsync()
    {

        AppPaths Paths=GetPaths();
        ProjectState State=GetState();

        try
        {

            await new ProjectBuilder(Paths,new ScriptedEngine(GREETER,"STOP"),new ScriptedApprover(),SetProgressIgnored).SetProjectAsync(State,CancellationToken.None);

        }
        catch(IOException)
        {
        }

        ProjectState Saved=JsonStore.GetValue<ProjectState>(Path.Combine(Paths.States,"Demo.json"))!;
        SetChecked(Saved.Blocks["Greeting"].IsDone&&!Saved.Blocks["Main"].IsDone,"Progression mal enregistree");

        ScriptedEngine Engine=new ScriptedEngine(ENTRY);
        ScriptedApprover Approver=new ScriptedApprover();
        await new ProjectBuilder(Paths,Engine,Approver,SetProgressIgnored).SetProjectAsync(Saved,CancellationToken.None);
        SetChecked(Saved.Status==BuildStatus.Completed&&Engine.Requests.Count==1,"Travail refait");
        SetChecked(Approver.Batches.Count==0,"Lot deja accepte redemande");

    }
    // Cuts the generation, then resumes from the saved file.

    private static async Task SetBlockedTestedAsync()
    {

        AppPaths Paths=GetPaths();
        ProjectState State=GetState();
        ScriptedEngine Engine=new ScriptedEngine(GREETER,BROKEN,BROKEN,BROKEN,BROKEN);
        ProjectBuilder Builder=new ProjectBuilder(Paths,Engine,new ScriptedApprover(),SetProgressIgnored) { MaxCorrections=3 };
        await Builder.SetProjectAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Blocked&&State.Report.Contains("CS0103"),"Etat : "+State.Status);
        SetChecked(Engine.Requests[4].Messages[1].Content.Contains("from scratch"),"Aucun changement d'approche");

        ProjectBuilder Second=new ProjectBuilder(Paths,new ScriptedEngine(ENTRY),new ScriptedApprover(),SetProgressIgnored);
        await Second.SetProjectAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Completed,"Reprise impossible apres un blocage");

    }
    // Checks the change of approach, the clean stop, and the resume.

    private static async Task SetTruncatedTestedAsync()
    {

        ScriptedEngine Engine=new ScriptedEngine("CUT",GREETER,ENTRY);
        ProjectState State=GetState();
        await new ProjectBuilder(GetPaths(),Engine,new ScriptedApprover(),SetProgressIgnored).SetProjectAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Completed&&Engine.Requests.Count==3,"Reponse coupee mal geree");

    }
    // Checks that a cut file is asked again.

    private static async Task SetCProjectTestedAsync()
    {

        AppPaths Paths=GetPaths();

        if(new CCompiler(Paths).GetCompilerPath() is null)
            throw new NotSupportedException("gcc absent, a verifier avec /diagnostic");

        ProjectPlan Plan=new ProjectPlan { Summary="Sum" };
        PlannedBlock Math=new PlannedBlock { Name="Sum" };
        Math.Files.Add(new PlannedFile { Path="Sum/Sum.h" });
        Math.Files.Add(new PlannedFile { Path="Sum/Sum.c" });
        PlannedBlock Entry=new PlannedBlock { Name="Main" };
        Entry.DependsOn.Add("Sum");
        Entry.Files.Add(new PlannedFile { Path="main.c" });
        Plan.Blocks.Add(Math);
        Plan.Blocks.Add(Entry);
        ProjectState State=new ProjectState { Name="DemoC",Language=ProjectLanguage.C,Plan=Plan };
        ScriptedEngine Engine=new ScriptedEngine("```c\n#ifndef SUM_H\n#define SUM_H\nint GetSum(int A,int B);\n#endif\n```","```c\n#include \"Sum/Sum.h\"\nint GetSum(int A,int B) { return A+B; }\n```","```c\n#include \"Sum/Sum.h\"\nint main(void) { return Missing; }\n```","```c\n#include <stdio.h>\n#include \"Sum/Sum.h\"\nint main(void) { printf(\"%d\",GetSum(2,3)); return 0; }\n```");
        await new ProjectBuilder(Paths,Engine,new ScriptedApprover(),SetProgressIgnored).SetProjectAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Completed&&State.Blocks["Main"].CorrectionCount==1,"Etat : "+State.Status+" "+State.Report);

        string ProgramPath=Path.Combine(Paths.Projects,"DemoC","bin","DemoC"+(OperatingSystem.IsWindows()?".exe":""));
        (int ExitCode,string Output)=await ProcessRunner.GetOutputAsync(ProgramPath,[],Paths.Projects,TimeSpan.FromMinutes(1),CancellationToken.None);
        SetChecked(ExitCode==0&&Output=="5","Sortie : "+Output);

    }
    // Builds a C project with one correction, then runs it.

    private static async Task SetStylesTestedAsync()
    {

        // A color becomes source code, so nothing else than a color may pass
        string[] Dangerous=["red","#FFF","#12345G","#1234567","\");Process.Start(\"","#-12345","# 12345",""];

        for(int Index=0;Index<Dangerous.Length;Index++)
            SetChecked(!StyleChecker.IsColor(Dangerous[Index]),"Couleur acceptee : "+Dangerous[Index]);

        ProjectStyle Unreadable=new ProjectStyle { Name="A\nB",Background="#FFFFFF",Surface="#000000",Text="#EEEEEE",MutedText="#DDDDDD",Accent="#FFFF00",AccentText="#FFFFFF",Rounding=500 };
        List<ProjectStyle> Styles=StyleChecker.GetDefaults();
        Styles.Add(StyleChecker.GetCorrected(Unreadable)!);

        for(int Index=0;Index<Styles.Count;Index++)
        {

            ProjectStyle Style=Styles[Index];
            double Worst=Math.Min(Math.Min(StyleChecker.GetContrast(Style.Text,Style.Background),StyleChecker.GetContrast(Style.Text,Style.Surface)),Math.Min(Math.Min(StyleChecker.GetContrast(Style.MutedText,Style.Background),StyleChecker.GetContrast(Style.MutedText,Style.Surface)),StyleChecker.GetContrast(Style.AccentText,Style.Accent)));
            SetChecked(Worst>=4.5&&Style.Rounding<=24&&!Style.Name.Contains('\n'),"Style illisible : "+Style.Name+" "+Worst);

        }

        // A model that answers anything never stops a project
        List<ProjectStyle> Rescued=await new StyleBuilder(new ScriptedEngine("rien")).GetStylesAsync("x","y","",CancellationToken.None);
        SetChecked(Rescued.Count==3,"Styles de secours absents");

        ProjectPlan Plan=new ProjectPlan();
        PlannedBlock Main=new PlannedBlock { Name="Main" };
        Main.Files.Add(new PlannedFile { Path="MainWindow.cs" });
        Main.Files.Add(new PlannedFile { Path="Program.cs" });
        Plan.Blocks.Add(Main);
        SetChecked(PlanChecker.GetProblem(Plan,"MainWindow.cs",3,true)!.Contains("Already provided"),"Second demarrage accepte");
        Main.Files[1].Path="Socle/AppStyle.cs";
        SetChecked(PlanChecker.GetProblem(Plan,"MainWindow.cs",3,true)!.Contains("Already provided"),"Socle remplacable");
        Main.Files.RemoveAt(1);
        SetChecked(PlanChecker.GetProblem(Plan,"MainWindow.cs",3,true) is null,"Plan de fenetre refuse");

    }
    // Checks the colors, their contrast and the protected files.

    private static Task SetSleepTestedAsync()
    {

        if(!OperatingSystem.IsWindows())
            throw new NotSupportedException("propre a Windows");

        using SleepBlocker Blocker=new SleepBlocker();
        SetChecked(Blocker.IsActive,"Windows a refuse la demande");

        return Task.CompletedTask;

    }
    // Checks that Windows accepts to stay awake.

}
