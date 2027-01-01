// Tests of the engine and of the change of model.

using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Api;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;
using ScipIA.Core.Storage;

namespace ScipIA.Tests;

public static partial class Program
{

    private static Task SetRemoteEngineTestedAsync()
    {

        SetRefused<ArgumentException>(()=>new ChatClient(new Uri("http://192.168.1.10:8080/"),"key"),"Adresse distante acceptee");

        return Task.CompletedTask;

    }
    // Checks that the engine address must be local.

    private static async Task<ChatResult> GetStreamedAnswerAsync(string Stream,bool IsThinking=true)
    {

        TcpListener Listener=new TcpListener(IPAddress.Loopback,0);
        Listener.Start();
        int Port=((IPEndPoint)Listener.LocalEndpoint).Port;
        Task Server=Task.Run(async ()=>
        {

            using TcpClient Connection=await Listener.AcceptTcpClientAsync();
            NetworkStream Network=Connection.GetStream();
            byte[] Received=new byte[65536];
            string Text="";

            // The headers and the body can arrive in two parts
            for(;!Text.Contains("return_progress");)
            {

                int Count=await Network.ReadAsync(Received);
                SetChecked(Count>0,"Requete vide");
                Text+=Encoding.UTF8.GetString(Received,0,Count);

            }

            SetChecked(Text.Contains("\"chat_template_kwargs\":{\"enable_thinking\":false}")!=IsThinking,"Reflexion mal demandee au moteur");
            await Network.WriteAsync(Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nConnection: close\r\n\r\n"+Stream));

        });

        try
        {

            using ChatClient Client=new ChatClient(new Uri("http://127.0.0.1:"+Port+"/"),"key");
            ChatRequest Request=new ChatRequest { IsThinking=IsThinking };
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
        ChatResult Direct=await GetStreamedAnswerAsync("data: {\"choices\":[{\"delta\":{\"content\":\"Ok\"}}]}\n\ndata: [DONE]\n\n",false);
        SetChecked(Direct.Content=="Ok"&&Direct.ThoughtCount==0,"Reponse sans reflexion mal lue");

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
        await new ProjectBuilder(GetPaths(),Engine,new ScriptedApprover(),SetProgressIgnored).SetProjectBuiltAsync(State,CancellationToken.None);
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
        await Builder.SetProjectBuiltAsync(State,CancellationToken.None);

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

    private static async Task SetCardRefusalTestedAsync()
    {

        if(OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("faux moteur propre a Linux");

        AppPaths Paths=GetPaths();
        string CallsPath=Path.Combine(Paths.Logs,"calls.txt");
        string ServerPath=Path.Combine(Paths.Tools,"llama-server");
        ModelProfile Profile=new ModelProfile { Id="demo",DisplayName="Demo",FilePattern="demo",LoadMode="none" };

        // This false engine notes how it is started, then fails like the graphics card does
        File.WriteAllText(Path.Combine(Paths.Models,"demo.gguf"),"x");
        File.WriteAllText(ServerPath,"#!/bin/sh\necho \"$CUDA_MODULE_LOADING $*\" | tr '\\n' ' ' >> '"+CallsPath+"'\necho >> '"+CallsPath+"'\necho 'E CUDA error: shared object initialization failed' >&2\nexit 1\n");
        File.SetUnixFileMode(ServerPath,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);

        await using LlamaServerEngine Engine=new LlamaServerEngine(Paths,new ModelCatalog(Paths));
        ChatRequest Request=new ChatRequest();
        Request.Messages.Add(new ChatMessage("user","Hi"));
        await Engine.SetModelAsync(Profile,CancellationToken.None);

        string Message=await GetFailureAsync(Engine,Request);
        string[] Calls=File.ReadAllLines(CallsPath);
        SetChecked(Calls.Length==2,"Tentatives : "+Calls.Length);
        SetChecked(Calls[0].StartsWith(" ")&&Calls[0].Contains("--load-mode none"),"Premiere tentative modifiee : "+Calls[0]);
        SetChecked(Calls[1].StartsWith("EAGER ")&&Calls[1].Contains("--load-mode auto"),"Seconde tentative : "+Calls[1]);
        SetChecked(Message.Contains("carte graphique"),"Cause absente du message : "+Message);
        SetChecked(File.ReadAllLines(Path.Combine(Paths.Logs,"moteur-demo.log")).Length==2,"Journal du premier echec perdu");

        await GetFailureAsync(Engine,Request);
        Calls=File.ReadAllLines(CallsPath);
        SetChecked(Calls.Length==3&&Calls[2].StartsWith("EAGER "),"Mode prudent oublie");

        // Any other failure must not be tried twice
        File.WriteAllText(ServerPath,File.ReadAllText(ServerPath).Replace("shared object initialization failed","other"));
        await using LlamaServerEngine Other=new LlamaServerEngine(Paths,new ModelCatalog(Paths));
        await Other.SetModelAsync(Profile,CancellationToken.None);
        Message=await GetFailureAsync(Other,Request);
        SetChecked(File.ReadAllLines(CallsPath).Length==4&&!Message.Contains("carte graphique"),"Autre panne mal traitee : "+Message);

    }
    // Checks that a refusal of the card gives one more careful start, and only one.

    private static async Task<string> GetFailureAsync(LlamaServerEngine Engine,ChatRequest Request)
    {

        try
        {

            await Engine.GetAnswerAsync(Request,null,CancellationToken.None);

        }
        catch(InvalidOperationException Error)
        {

            return Error.Message;

        }

        throw new InvalidOperationException("Le faux moteur aurait dû échouer");

    }
    // Returns the message shown when the engine cannot start.

}
