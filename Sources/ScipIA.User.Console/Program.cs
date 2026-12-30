// Text interface of ScipIA. It only talks to the Api block.
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Api;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;
using ScipIA.Core.Permissions;
using ScipIA.Core.Planning;
using ScipIA.Core.Platform;

namespace ScipIA.User.ConsoleApp;

public class ConsoleApprover : IBatchApprover
{

    public Task<bool> IsApprovedAsync(Batch Request,CancellationToken Cancellation)
    {

        Console.WriteLine();
        Console.WriteLine("=== ACCORD DEMANDÉ : "+Request.Title);
        Console.WriteLine("Dossier : "+Request.Folder);

        for(int Index=0;Index<Request.Files.Count;Index++)
            Console.WriteLine("  Écrire   "+Request.Files[Index]);

        for(int Index=0;Index<Request.Commands.Count;Index++)
            Console.WriteLine("  Lancer   "+Request.Commands[Index]);

        return Task.FromResult(Program.IsConfirmed("Autoriser ce lot, corrections comprises ?"));

    }
    // Shows the whole batch, then waits for an explicit yes.

    public Task<bool> IsModelChangeApprovedAsync(ModelProfile Stronger,string Reason,CancellationToken Cancellation)
    {

        Console.WriteLine();
        Console.WriteLine("=== ACCORD DEMANDÉ : "+Reason);

        return Task.FromResult(Program.IsConfirmed("Passer à "+Stronger.DisplayName+", plus puissant mais plus lent, pour ce bloc ?"));

    }
    // Asks before using a slower model.

}

public static class Program
{

    private static CancellationTokenSource Current=new CancellationTokenSource();

    public static async Task<int> Main(string[] Arguments)
    {

        Console.OutputEncoding=Encoding.UTF8;

        // Ctrl+C stops the current work, not the application
        Console.CancelKeyPress+=(Sender,Event)=>
        {

            Event.Cancel=true;
            Current.Cancel();

        };

        // Used by the installer: ScipIA itself does not have to open
        if(Arguments.Length>0&&Arguments[0]=="tailscale")
            return await GetTailscaleResultAsync();

        try
        {

            await using ScipiaSession Session=ScipiaSession.GetSession(AppContext.BaseDirectory);

            if(Arguments.Length>0&&Arguments[0]=="diagnostic")
            {

                await SetDiagnosticsShownAsync(Session);
                return 0;

            }

            await SetSessionRunningAsync(Session);

            return 0;

        }
        catch(Exception Error)
        {

            Console.Error.WriteLine("ScipIA ne peut pas démarrer : "+Error.Message);

            return 1;

        }

    }
    // Opens the session and runs it until the user leaves.

    private static async Task<int> GetTailscaleResultAsync()
    {

        if(TailscaleSetup.IsInstalled())
            return 0;

        Console.WriteLine("Téléchargement et installation de Tailscale. Windows va te demander ton accord.");

        try
        {

            await TailscaleSetup.SetInstalledAsync(CancellationToken.None);

            return 0;

        }
        catch(Exception Error)
        {

            Console.Error.WriteLine("Tailscale n'est pas installé : "+Error.Message);

            return 1;

        }

    }
    // Installs Tailscale and returns 0 when it is there.

    public static bool IsConfirmed(string Question)
    {

        Console.Write(Question+" (oui/non) ");
        string Answer=(Console.ReadLine()??"").Trim().ToLowerInvariant();

        return Answer=="oui"||Answer=="o";

    }
    // Returns true only for a clear yes, an empty answer is a no.

    private static async Task SetSessionRunningAsync(ScipiaSession Session)
    {

        Console.WriteLine("ScipIA "+typeof(ScipiaSession).Assembly.GetName().Version!.ToString(3)+", hors ligne. Tape /aide pour les commandes.");

        if(await Session.SetLastModelAsync(CancellationToken.None))
            Console.WriteLine("Modèle : "+Session.Model!.DisplayName);
        else
            Console.WriteLine("Aucun modèle installe. Tape /diagnostic pour voir ce qui manque.");

        for(bool IsOpen=true;IsOpen;)
        {

            string Network=Session.Gate.GetRemaining()>TimeSpan.Zero?" [EN LIGNE "+Session.Gate.GetRemaining().ToString(@"mm\:ss")+"]":"";
            Console.Write("\n"+(Session.Model?.DisplayName??"sans modèle")+Network+" > ");
            string? Line=Console.ReadLine();

            if(Line is null)
            {

                // Ctrl+C also returns an empty line, a real end of input keeps the token intact
                if(!Current.IsCancellationRequested)
                    return;

                Current=new CancellationTokenSource();
                continue;

            }

            Current=new CancellationTokenSource();

            try
            {

                IsOpen=await IsLineHandledAsync(Session,Line.Trim(),Current.Token);

            }
            catch(OperationCanceledException)
            {

                Console.WriteLine("\nArrêté. Un projet en cours se reprend avec /reprendre.");

            }
            catch(Exception Error)
            {

                Console.WriteLine("\nErreur : "+Error.Message);

            }

        }

    }
    // Reads the messages and commands one by one.

    private static async Task<bool> IsLineHandledAsync(ScipiaSession Session,string Line,CancellationToken Cancellation)
    {

        string[] Parts=Line.Split(' ',2,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        string Value=Parts.Length>1?Parts[1]:"";

        if(Parts.Length==0)
            return true;

        switch(Parts[0].ToLowerInvariant())
        {

            case "/quitter":
                return false;

            case "/aide":
                SetHelpShown();
                break;

            case "/modele":
                await SetModelChosenAsync(Session,Value,Cancellation);
                break;

            case "/projet":
                await SetProjectCreatedAsync(Session,Cancellation);
                break;

            case "/reprendre":
                await SetProjectResumedAsync(Session,Value,Cancellation);
                break;

            case "/blocs":
                SetBlockMode(Session,Value);
                break;

            case "/enligne":
                SetOnline(Session,Value);
                break;

            case "/horsligne":
                Session.Gate.SetOffline();
                Console.WriteLine("Hors ligne.");
                break;

            case "/nouveau":
                Session.SetConversationCleared();
                Console.WriteLine("Nouvelle conversation.");
                break;

            case "/diagnostic":
                await SetDiagnosticsShownAsync(Session);
                break;

            case "/vitesse":
                await SetSpeedShownAsync(Session,Cancellation);
                break;

            default:
                if(Line[0]=='/')
                    Console.WriteLine("Commande inconnue. Tape /aide.");
                else
                    await SetReplyShownAsync(Session,Line,Cancellation);
                break;

        }

        return true;

    }
    // Runs one line, returns false when the user leaves.

    private static void SetHelpShown()
    {

        Console.WriteLine("/modele [nom]     voir ou changer de modèle, la conversation continue");
        Console.WriteLine("/projet           creer un projet C# ou C");
        Console.WriteLine("/reprendre [nom]  reprendre un projet interrompu");
        Console.WriteLine("/blocs [oui|non] [fichiers]  découper les projets en blocs, 3 fichiers par bloc par défaut");
        Console.WriteLine("/enligne [min]    ouvrir internet de 1 à 60 minutes");
        Console.WriteLine("/horsligne        couper internet");
        Console.WriteLine("/vitesse          mesurer le modèle actuel");
        Console.WriteLine("/diagnostic       vérifier l'installation");
        Console.WriteLine("/nouveau          vider la conversation");
        Console.WriteLine("/quitter          fermer ScipIA");
        Console.WriteLine("Ctrl+C            arrêter la réponse ou le projet en cours");

    }
    // Lists the commands.

    private static async Task SetReplyShownAsync(ScipiaSession Session,string Text,CancellationToken Cancellation)
    {

        ChatResult Answer=await Session.GetReplyAsync(Text,Console.Write,Cancellation);
        Console.WriteLine(Answer.IsTruncated?"\n[Réponse coupée : limite atteinte]":"");

    }
    // Prints the answer while the model writes it.

    private static async Task SetModelChosenAsync(ScipiaSession Session,string Id,CancellationToken Cancellation)
    {

        if(Id!="")
        {

            ModelProfile Profile=await Session.SetModelAsync(Id,Cancellation);
            Console.WriteLine("Modèle : "+Profile.DisplayName+". Il se charge à la prochaine demande.");
            return;

        }

        for(int Index=0;Index<Session.Catalog.Profiles.Count;Index++)
        {

            ModelProfile Profile=Session.Catalog.Profiles[Index];
            string State=Profile.Id==Session.Model?.Id?"actuel":Session.Catalog.GetModelFile(Profile) is null?"absent":"installé";
            Console.WriteLine(Profile.Id.PadRight(10)+Profile.DisplayName.PadRight(20)+State.PadRight(10)+Profile.Usage);

        }

    }
    // Lists the models, or switches to the one given.

    private static async Task SetProjectCreatedAsync(ScipiaSession Session,CancellationToken Cancellation)
    {

        ModelProfile? Stronger=Session.GetProjectModel();

        if(Stronger is not null&&IsConfirmed("Pour du code, "+Stronger.DisplayName+" est conseillé. L'utiliser ?"))
            await Session.SetModelAsync(Stronger.Id,Cancellation);

        Console.Write("Nom du projet : ");
        string Name=Session.GetProjectName((Console.ReadLine()??"").Trim());
        Console.WriteLine("Nom retenu : "+Name);
        Console.Write("Langage (C# ou C) : ");
        string LanguageName=(Console.ReadLine()??"").Trim().ToUpperInvariant();

        if(LanguageName!="C#"&&LanguageName!="C")
            throw new ArgumentException("Langage inconnu.");

        bool HasWindow=LanguageName=="C#"&&IsConfirmed("Une application avec une fenêtre ?");
        Console.WriteLine("Décris le projet, puis valide une ligne vide :");
        StringBuilder Request=new StringBuilder();

        for(string? Line=Console.ReadLine();!string.IsNullOrWhiteSpace(Line);Line=Console.ReadLine())
            Request.AppendLine(Line);

        if(Request.Length==0)
            throw new ArgumentException("Description vide.");

        Console.WriteLine("Préparation du plan, sans rien écrire...");
        ProjectState State=await Session.GetNewProjectAsync(Name,LanguageName=="C"?ProjectLanguage.C:ProjectLanguage.CSharp,HasWindow,Request.ToString(),Cancellation);
        SetPlanShown(State);

        if(HasWindow)
            await SetStyleChosenAsync(Session,State,Cancellation);

        if(IsConfirmed("Ce plan te convient ?"))
            await SetProjectBuiltAsync(Session,State,Cancellation);

    }
    // Asks for the project, shows its plan, then builds it.

    private static async Task SetStyleChosenAsync(ScipiaSession Session,ProjectState State,CancellationToken Cancellation)
    {

        string Wish="";

        for(;State.Style is null;)
        {

            Console.WriteLine("Recherche de trois styles...");
            List<ProjectStyle> Styles=await Session.GetStylesAsync(State,Wish,Cancellation);

            for(int Index=0;Index<Styles.Count;Index++)
                Console.WriteLine((Index+1)+". "+Styles[Index].Name+" : "+Styles[Index].Description);

            Console.Write("Numéro du style, ou décris celui que tu veux : ");
            Wish=(Console.ReadLine()??"1").Trim();

            if(int.TryParse(Wish,out int Number)&&Number>=1&&Number<=Styles.Count)
                State.Style=Styles[Number-1];

        }

    }
    // Proposes styles until one is chosen.

    private static void SetPlanShown(ProjectState State)
    {

        Console.WriteLine("\n"+State.Plan.Summary);

        for(int BlockIndex=0;BlockIndex<State.Plan.Blocks.Count;BlockIndex++)
        {

            Console.WriteLine((BlockIndex+1)+". "+State.Plan.Blocks[BlockIndex].Name+" : "+State.Plan.Blocks[BlockIndex].Purpose);

            for(int Index=0;Index<State.Plan.Blocks[BlockIndex].Files.Count;Index++)
                Console.WriteLine("   - "+State.Plan.Blocks[BlockIndex].Files[Index].Path);

        }

    }
    // Prints the blocks of a plan.

    private static async Task SetProjectBuiltAsync(ScipiaSession Session,ProjectState State,CancellationToken Cancellation)
    {

        await Session.SetProjectBuiltAsync(State,new ConsoleApprover(),SetProgressShown,Cancellation);

        string Result=State.Status==BuildStatus.Completed?"Projet terminé : tous les blocs compilent. Relis le code avant de le lancer.":"Projet arrêté. "+State.Report;
        Console.WriteLine("\n"+Result);

    }
    // Builds a project and prints its result.

    private static void SetProgressShown(string Text)
    {

        Console.WriteLine(DateTime.Now.ToString("HH:mm:ss")+"  "+Text);

    }
    // Prints one step with its time.

    private static async Task SetProjectResumedAsync(ScipiaSession Session,string Name,CancellationToken Cancellation)
    {

        ProjectState? State=Name==""?null:Session.GetProject(Name);

        if(State is not null)
        {

            await SetProjectBuiltAsync(Session,State,Cancellation);
            return;

        }

        List<ProjectState> States=Session.GetProjects();

        if(States.Count==0)
            Console.WriteLine("Aucun projet enregistré.");

        for(int Index=0;Index<States.Count;Index++)
            Console.WriteLine(States[Index].Name.PadRight(24)+GetStatusName(States[Index].Status));

    }
    // Resumes the project given, or lists the projects.

    private static string GetStatusName(BuildStatus Status)
    {

        return Status switch { BuildStatus.Completed=>"terminé",BuildStatus.Refused=>"lot refusé",BuildStatus.Blocked=>"bloqué",_=>"interrompu" };

    }
    // Returns the French name of a status.

    private static void SetBlockMode(ScipiaSession Session,string Value)
    {

        string[] Options=Value.Split(' ',StringSplitOptions.RemoveEmptyEntries);

        if(Options.Length>0)
            Session.Settings.IsBlockModeEnabled=Options[0]=="oui";

        if(Options.Length>1&&int.TryParse(Options[1],out int Count)&&Count>=1&&Count<=10)
            Session.Settings.MaxFilesPerBlock=Count;

        Session.SetSettingsSaved();
        Console.WriteLine(Session.Settings.IsBlockModeEnabled?"Découpage actif, "+Session.Settings.MaxFilesPerBlock+" fichiers au plus par bloc.":"Découpage inactif : un seul lot par projet.");

    }
    // Sets how projects are split.

    private static void SetOnline(ScipiaSession Session,string Value)
    {

        int Minutes=int.TryParse(Value,out int Parsed)?Parsed:Session.Settings.OnlineMinutes;

        if(Minutes<1||Minutes>60)
            throw new ArgumentException("Choisis entre 1 et 60 minutes.");

        if(!IsConfirmed("Ouvrir internet pendant "+Minutes+" minutes ?"))
            return;

        Session.Gate.SetOnline(TimeSpan.FromMinutes(Minutes));
        Console.WriteLine("En ligne. Coupure automatique dans "+Minutes+" minutes. Les installations se font depuis la fenêtre ScipIA, page Paramètres.");

    }
    // Opens the network after a confirmation, for a limited time.

    private static async Task SetSpeedShownAsync(ScipiaSession Session,CancellationToken Cancellation)
    {

        Console.WriteLine("Mesure en cours, le premier chargement peut prendre plusieurs minutes...");
        SpeedReport Result=await Session.GetSpeedAsync(Cancellation);
        Console.WriteLine(Result.GetText());

    }
    // Prints the measured speed and what it means for a project.

    private static async Task SetDiagnosticsShownAsync(ScipiaSession Session)
    {

        List<Diagnostic> Results=await Session.GetDiagnosticsAsync(CancellationToken.None);

        for(int Index=0;Index<Results.Count;Index++)
            Console.WriteLine(("["+(Results[Index].IsReady?"OK":Results[Index].Label!=""?Results[Index].Label.ToUpperInvariant():"MANQUE")+"]").PadRight(16)+Results[Index].Name.PadRight(28)+Results[Index].Detail);

    }
    // Prints the state of the installation.

}
