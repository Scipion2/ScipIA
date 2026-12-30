// Part of the conversation that plans, builds and starts the projects.

using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Layout;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;

namespace ScipIA.User.Desktop.Views;

public partial class ConversationView
{

    //[Section Projects]

    private async Task SetProjectPlannedAsync(string Text,bool IsBuilding,string Title,ProjectLanguage Language,bool HasWindow,CancellationToken Cancellation)
    {

        string Name=Session!.GetProjectName(Title);
        await SetStrongerOfferedAsync(Cancellation);

        if(Name!=Title)
            SetNotice("Le projet s'appellera "+Name+" : ce nom sert aussi de dossier et dans le code.");

        SetProgress("Préparation du plan de "+Name);
        SetNotice("Préparation du plan. Tu peux suivre l'avancement en haut de la fenêtre.");
        ProjectState State=await Session.GetNewProjectAsync(Name,Language,HasWindow,Text,Cancellation);
        SetPlan(State);

        if(HasWindow)
            State.Style=await GetStyleChosenAsync(State,"",Cancellation);

        if(!IsBuilding&&!await IsAcceptedAsync("Ce plan te convient ?","Chaque bloc demandera encore ton accord avant d'écrire.","","Générer ce projet","Pas maintenant",Cancellation))
        {

            Session.Activity.SetState(ActivityState.Stopped,"Plan de "+Name+" non généré");
            return;

        }

        await SetProjectBuiltAsync(State,Cancellation);

    }
    // Plans a project, then builds it once accepted.

    private async Task SetStrongerOfferedAsync(CancellationToken Cancellation)
    {

        ModelProfile? Stronger=Session!.GetProjectModel();

        if(Stronger is not null
                &&await IsAcceptedAsync("Changer de modèle ?","Pour du code, "+Stronger.DisplayName+" est le modèle conseillé.","",
                    "Utiliser "+Stronger.DisplayName,"Garder "+Session.Model!.DisplayName,Cancellation))
        {

            await Session.SetModelAsync(Stronger.Id,Cancellation);
            ModelChanged?.Invoke();

        }

    }
    // Offers the model advised for code when another one is in use.

    //[Section Launch]

    public async Task SetProjectLaunchedAsync(ProjectState State)
    {

        string? ProgramPath=Session!.GetProgramPath(State);

        if(Current is not null||ProgramPath is null)
            return;

        bool IsAccepted=false;
        await SetWorkDoneAsync(async Cancellation=>IsAccepted=await IsAcceptedAsync("Lancer "+State.Name+" ?",
            "Relis d'abord son code. Ce programme aura les mêmes droits que toi sur le PC, pas seulement dans le dossier de ScipIA.",ProgramPath,
            "Lancer","Annuler",Cancellation));

        if(IsAccepted)
            await SetRunWatchedAsync(State);

    }
    // Asks before each launch, then follows the program.

    private async Task SetRunWatchedAsync(ProjectState State)
    {

        string Report;

        try
        {

            SetNotice(State.Name+" est ouvert sur le PC.");
            Report=await Task.Run(()=>Session!.SetProgramRunAsync(State));

        }
        catch(Exception Error)
        {

            SetNotice("Lancement impossible : "+Error.Message);
            return;

        }

        if(Report=="")
        {

            SetNotice(State.Name+" est fermé.");
            return;

        }

        SetNotice(State.Name+" s'est arrêté sur une erreur : "+Report.Split('\n')[0].Trim());

        // Another work may have started while the program was open
        if(Current is not null)
            return;

        await SetWorkDoneAsync(async Cancellation=>
        {

            if(await IsAcceptedAsync("Corriger "+State.Name+" ?",
                    "Le modèle relira le fichier en cause, puis ScipIA compilera à nouveau. La version actuelle est sauvegardée.",
                    Report.Length>600?Report.Substring(0,600)+"...":Report,"Corriger","Laisser ainsi",Cancellation))
                await SetAgentWorkedAsync(State,()=>Session!.SetProjectRepairedAsync(State,Report,this,GetProgressSender(State),Cancellation),Cancellation);

        });

    }
    // Waits for the end of the program, and offers to correct an error.

    private void SetProgress(string Text)
    {

        ProgressReceived?.Invoke(Text);

    }
    // Sends one step to the journal.

    public void SetProjectOpened(ProjectState State)
    {

        if(State.Status==BuildStatus.Completed||Current is not null)
            return;

        Button Resume=new Button { Content="Reprendre",HorizontalAlignment=HorizontalAlignment.Left };
        Resume.Classes.Add("accent");
        Border Card=GetCard(State.Name+" n'est pas terminé",State.Report==""?"Le travail reprend au dernier fichier enregistré.":State.Report,"",Resume);

        Resume.Click+=async (Sender,Event)=>
        {

            if(Current is not null)
                return;

            Messages.Children.Remove(Card);

            if(Session?.Model is null)
                SetNotice("Installe d'abord un modèle. La liste est dans Paramètres.");
            else
                await SetWorkDoneAsync(Cancellation=>SetProjectBuiltAsync(State,Cancellation));

        };

        Messages.Children.Add(Card);
        SetScrolledToEnd();

    }
    // Offers to resume an unfinished project.

}
