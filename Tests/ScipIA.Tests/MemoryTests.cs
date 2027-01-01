// Checks what ScipIA knows and remembers of a project.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Api;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;
using ScipIA.Core.Memory;
using ScipIA.Core.Permissions;
using ScipIA.Core.Planning;
using ScipIA.Core.Storage;

namespace ScipIA.Tests;

public static class MemoryTests
{

    private static void SetChecked(bool IsTrue,string Message)
    {

        if(!IsTrue)
            throw new InvalidOperationException(Message);

    }
    // Fails the test when a condition is false.

    private static ScipiaSession GetSession(AppPaths Paths,IChatEngine Engine)
    {

        return new ScipiaSession(Paths,new ModelCatalog(Paths),Engine);

    }
    // Opens ScipIA on a folder.

    private static void SetStateSaved(AppPaths Paths,ProjectState State)
    {

        JsonStore.SetValue(Path.Combine(Paths.States,State.Name+".json"),State);

    }
    // Writes the progress of a project, as the agent does.

    public static async Task SetProjectTestedAsync()
    {

        AppPaths Paths=Program.GetPaths();
        ProjectState State=Program.GetState();
        State.Request="Un programme qui salue, avec un mode nuit";
        ScriptedEngine Engine=new ScriptedEngine(Program.GREETER,Program.ENTRY,"Il manque le mode nuit.");

        await using(ScipiaSession Session=GetSession(Paths,Engine))
        {

            string During="";
            await Session.SetProjectBuiltAsync(State,new ScriptedApprover(),Line=>During=Session.GetStatusName(State),CancellationToken.None);
            SetChecked(During=="en cours"&&Session.WorkedProject==""&&Session.GetStatusName(State)=="terminé","Etat affiche faux : "+During);

            State.Status=BuildStatus.Running;
            SetChecked(Session.GetStatusName(State)=="interrompu","Projet interrompu affiche en cours");

            await Session.GetReplyAsync("Comble les trous",null,CancellationToken.None,"Demo");
            string Known=Engine.Requests[2].Messages[0].Content;
            SetChecked(Known.Contains("avec un mode nuit")&&Known.Contains("return \"Bonjour\"")&&Known.Contains("Greeting (fait)"),"Dossier incomplet : "+Known);

        }

        // ScipIA was closed: the next answer still knows what was said, the other conversation does not
        ScriptedEngine Second=new ScriptedEngine("Oui.","Bonjour.","{\"Summary\":\"Ajoute la nuit\",\"NeedsStyle\":false,\"Files\":[{\"Path\":\"Program.cs\",\"Change\":\"Night\"}]}",Program.ENTRY);
        await using ScipiaSession Opened=GetSession(Paths,Second);
        await Opened.GetReplyAsync("On le fait",null,CancellationToken.None,"Demo");
        await Opened.GetReplyAsync("Salut",null,CancellationToken.None);
        SetChecked(Second.Requests[0].Messages.Count==4&&Second.Requests[0].Messages[2].Content=="Il manque le mode nuit.","Echange perdu a la fermeture");
        SetChecked(Second.Requests[1].Messages.Count==2&&!Second.Requests[1].Messages[0].Content.Contains("mode nuit"),"Projet melange a la discussion generale");

        // A change knows the discussion, then the discussion knows the change
        ProjectState Saved=Opened.GetProject("Demo")!;
        ChangePlan Plan=await Opened.GetChangePlanAsync(Saved,"Applique ce que nous venons de décider",CancellationToken.None);
        SetChecked(Second.Requests[2].Messages[1].Content.Contains("Il manque le mode nuit."),"Retouche sans memoire");
        await Opened.SetProjectChangedAsync(Saved,"Applique",Plan,null,new ScriptedApprover(),Line=>{},CancellationToken.None);
        ProjectMemory Memory=Opened.GetMemory("Demo");
        SetChecked(Memory.Exchanges.Count==3&&Memory.Exchanges[2].Answer.Contains("Ajoute la nuit"),"Retouche absente de la memoire");

        Opened.SetMemoryForgotten("Demo");
        SetChecked(Opened.GetMemory("Demo").IsEmpty()&&Directory.GetFiles(Path.Combine(Paths.Logs,"Memoires"),"Demo*").Length==0,"Memoire non effacee");
        SetChecked(!Opened.GetMemory("").IsEmpty(),"Autre memoire effacee");

    }
    // Talks about a project, closes, comes back, changes it, then forgets.

    public static async Task SetCondensedTestedAsync()
    {

        AppPaths Paths=Program.GetPaths();
        string Long=new string('b',4000);
        string TooLong=new string('c',MemoryKeeper.SUMMARY_LENGTH+1);

        // Third answer: the summary is too long and refused. Fourth: the engine fails. Fifth: accepted
        ScriptedEngine Engine=new ScriptedEngine("UN "+Long,"DEUX "+Long,"TROIS "+Long,TooLong,"QUATRE","STOP","CINQ","- Le fond est bleu.","SIX");
        await using ScipiaSession Session=GetSession(Paths,Engine);

        for(int Index=0;Index<4;Index++)
            await Session.GetReplyAsync("Question "+Index,null,CancellationToken.None);

        SetChecked(Session.GetMemory("").Exchanges.Count==4&&Session.GetMemory("").Summary=="","Echange perdu apres un resume refuse");
        await Session.GetReplyAsync("Question 4",null,CancellationToken.None);
        ProjectMemory Memory=Session.GetMemory("");
        SetChecked(Memory.Summary=="- Le fond est bleu."&&Memory.Exchanges.Count is >0 and <5&&Memory.Exchanges[^1].Answer=="CINQ","Resume absent");
        SetChecked(!Engine.Requests[^1].IsThinking&&Engine.Requests[^1].Messages[1].Content.Contains("UN bbb"),"Resume mal demande");
        await Session.GetReplyAsync("Et la couleur ?",null,CancellationToken.None);
        SetChecked(Engine.Requests[^1].Messages[0].Content.Contains("Le fond est bleu"),"Resume non transmis");
        string Archive=File.ReadAllText(Path.Combine(Paths.Logs,"Memoires","_generale.txt"));
        SetChecked(Archive.Contains("UN bbb")&&Archive.Contains("SIX"),"Archive incomplete");

        // A damaged file must not prevent an answer
        File.WriteAllText(Path.Combine(Paths.Logs,"Memoires","_generale.json"),"{ oops");
        SetChecked(Session.GetMemory("").IsEmpty(),"Memoire abimee bloquante");

    }
    // Sums up only when needed, and never loses an exchange.

    public static async Task SetTopicTestedAsync()
    {

        AppPaths Paths=Program.GetPaths();
        string[] Names=["ProjetBuzzer","BuzzerTest","PremierTest"];

        for(int Index=0;Index<Names.Length;Index++)
        {

            ProjectState State=Program.GetState();
            State.Name=Names[Index];
            State.Request=new string('d',9000);
            SetStateSaved(Paths,State);

        }

        await using ScipiaSession Session=GetSession(Paths,new ScriptedEngine());
        SetChecked(Session.GetTopic("Reprends le projet buzzer pour combler les trous","")=="ProjetBuzzer","Projet non reconnu");
        SetChecked(Session.GetTopic("Et sur le buzzer test ?","ProjetBuzzer")=="BuzzerTest","Mauvais projet");
        SetChecked(Session.GetTopic("Et la suite ?","PremierTest")=="PremierTest","Projet en cours perdu");
        SetChecked(Session.GetTopic("Et la suite ?","Disparu")=="","Projet disparu garde");

        string Text=ProjectFolder.GetText(Paths,Session.GetProject("ProjetBuzzer")!,"bloqué","");
        SetChecked(Text.Length<=ProjectFolder.MAX_LENGTH+200&&Text.Contains("[suite coupée]")&&Text.Contains("Aucun fichier"),"Dossier trop long : "+Text.Length);

    }
    // Recognizes the project named in a sentence, and keeps its folder short.

}
