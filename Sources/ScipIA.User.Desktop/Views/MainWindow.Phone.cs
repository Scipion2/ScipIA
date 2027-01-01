// Does for the phone what a click in the window would do. The engine never sees the link.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using ScipIA.Api;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;
using ScipIA.Link;

namespace ScipIA.User.Desktop.Views;

public partial class MainWindow : ILinkDesk
{

    private readonly LinkServer Link;

    private void SetPhoneShown()
    {

        TimeSpan Remaining=Link.GetRemaining();
        PhoneButton.Content=Phone.IsVisible?"Retour à l'atelier":Remaining>TimeSpan.Zero?"Téléphone, reste "+ActivityTracker.GetDurationText(Remaining):"Téléphone";
        PhoneButton.Classes.Set("Online",Remaining>TimeSpan.Zero&&!Phone.IsVisible);
        PhoneButton.Classes.Set("Dark",Remaining==TimeSpan.Zero||Phone.IsVisible);
        Phone.SetRefreshed();

    }
    // Shows in the header whether the link is open.

    public Task<LinkState> GetStateAsync()
    {

        return Dispatcher.UIThread.InvokeAsync(GetState).GetTask();

    }
    // Reads the window from its own thread.

    public Task<List<LinkMessage>> GetMessagesAsync()
    {

        return Dispatcher.UIThread.InvokeAsync(Conversation.GetRecords).GetTask();

    }
    // Reads the conversation from the thread of the window.

    public Task<LinkReply> GetReplyAsync(LinkCommand Command)
    {

        return Dispatcher.UIThread.InvokeAsync(()=>GetCommandReplyAsync(Command));

    }
    // Runs a command on the thread of the window.

    private LinkState GetState()
    {

        ActivitySnapshot Now=Session.Activity.GetSnapshot();
        LinkState State=new LinkState
        {

            Signal=ActivitySignal.GetName(Now),
            StateName=Now.IsSilent?"Sans nouvelles":ActivityTracker.GetStateName(Now.State),
            Task=Now.Task,
            Detail=Now.Detail,
            ElapsedSeconds=Now.Elapsed.TotalSeconds,
            SilenceSeconds=Now.Silence.TotalSeconds,
            ChangeCount=Now.ChangeCount,
            IsBusy=IsBusy,
            Question=Conversation.Question,
            ModelId=Session.Model?.Id??"",
            OnlineSeconds=Session.Gate.GetRemaining().TotalSeconds,
            IsBlockModeEnabled=Session.Settings.IsBlockModeEnabled,
            MaxFilesPerBlock=Session.Settings.MaxFilesPerBlock,
            MaxCorrections=Session.Settings.MaxCorrections,
            InstallText=Settings.InstallReport,
            SpeedText=Settings.SpeedReport,
            MessageCount=Conversation.RecordCount,
            Topic=Session.Settings.TopicName,
            PhoneVersion=Session.PhoneVersion,
            VersionText=ScipiaSession.CurrentVersion.ToString(3)

        };

        for(int Index=0;Index<Session.Catalog.Profiles.Count;Index++)
        {

            ModelProfile Profile=Session.Catalog.Profiles[Index];
            State.Models.Add(new LinkModel { Id=Profile.Id,Name=Profile.DisplayName,IsInstalled=Session.Catalog.GetModelFile(Profile) is not null });

        }

        for(int Index=0;Index<Projects.Count;Index++)
            State.Projects.Add(GetLinkProject(Projects[Index]));

        return State;

    }
    // Gathers what the phone shows.

    private LinkProject GetLinkProject(ProjectState State)
    {

        LinkProject Result=new LinkProject
        {

            Name=State.Name,
            Status=Session.GetStatusName(State),
            IsRunning=Session.WorkedProject==State.Name,
            IsCompleted=State.Status==BuildStatus.Completed,
            IsLaunchable=Session.GetProgramPath(State) is not null,
            IsChanged=State.Status==BuildStatus.Completed&&State.Changes.Count>0,
            BlockCount=State.Plan.Blocks.Count

        };

        for(int Index=0;Index<State.Plan.Blocks.Count;Index++)
        {

            if(!State.Blocks.TryGetValue(State.Plan.Blocks[Index].Name,out BlockState? Block))
                continue;

            if(Block.IsDone)
                Result.DoneCount++;

            Result.Files.AddRange(Block.WrittenFiles);

        }

        return Result;

    }
    // Sums up a project.

    private void SetBusyRefused()
    {

        if(IsBusy)
            throw new InvalidOperationException("ScipIA travaille déjà. Attends la fin ou arrête d'abord.");

    }
    // Refuses what cannot be done during a request.

    private ProjectState GetChosenProject(string Name)
    {

        return Session.GetProject(Name)??throw new InvalidOperationException("Projet introuvable : "+Name);

    }
    // Finds the project named by the phone.

    private async Task<LinkReply> GetCommandReplyAsync(LinkCommand Command)
    {

        switch(Command.Name)
        {

            case LinkCommand.SEND:
                SetBusyRefused();
                Conversation.SetPhoneRequest(Command.GetValue("text"),Command.GetValue("mode"),Command.GetValue("title"),Command.GetValue("language"),Command.GetValue("kind")=="window",
                    Command.Values.TryGetValue("topic",out string? Topic)?Topic:null);
                return new LinkReply { Text="Demande envoyée." };

            case LinkCommand.ANSWER:
                Conversation.SetPhoneAnswer(long.Parse(Command.GetValue("id")),Command);
                return new LinkReply { Text="Réponse envoyée." };

            case LinkCommand.STOP:
                Conversation.SetStopped();
                Settings.SetStopped();
                return new LinkReply { Text="Arrêt demandé." };

            case LinkCommand.RESUME:
                SetBusyRefused();
                Conversation.SetPhoneResume(GetChosenProject(Command.GetValue("project")));
                return new LinkReply { Text="Reprise lancée." };

            case LinkCommand.LAUNCH:
                SetBusyRefused();
                ProjectState Launched=GetChosenProject(Command.GetValue("project"));

                if(Session.GetProgramPath(Launched) is null)
                    throw new InvalidOperationException(Launched.Name+" n'a pas de programme à lancer.");

                _=Conversation.SetProjectLaunchedAsync(Launched);
                return new LinkReply { Text="Confirme le lancement." };

            case LinkCommand.UNDO:
                SetBusyRefused();
                ProjectState Changed=GetChosenProject(Command.GetValue("project"));

                if(Changed.Changes.Count==0)
                    throw new InvalidOperationException("Aucune retouche à annuler.");

                _=Conversation.SetChangeUndoneAsync(Changed);
                return new LinkReply { Text="Confirme l'annulation." };

            case LinkCommand.CLEAR:
                SetBusyRefused();
                Conversation.SetCleared();
                return new LinkReply { Text="Nouvelle conversation." };

            case LinkCommand.MODEL:
                SetBusyRefused();
                await SetModelChosenAsync(Command.GetValue("id"));
                SetModelsShown();
                return new LinkReply { Text="Modèle changé." };

            case LinkCommand.ONLINE:
                Session.Gate.SetOnline(TimeSpan.FromMinutes(int.Parse(Command.GetValue("minutes"))));
                SetNetworkPanel(false,false);
                SetNetworkShown();
                Conversation.SetNotice("Accès à internet autorisé depuis le téléphone pour "+Command.GetValue("minutes")+" minutes.");
                return new LinkReply { Text="Accès à internet ouvert." };

            case LinkCommand.OFFLINE:
                SetOffline(null,new Avalonia.Interactivity.RoutedEventArgs());
                return new LinkReply { Text="Accès à internet coupé." };

            case LinkCommand.SETTINGS:
                Session.Settings.IsBlockModeEnabled=Command.GetValue("blocks")=="1";
                Session.Settings.MaxFilesPerBlock=Math.Clamp(int.Parse(Command.GetValue("files")),1,10);
                Session.Settings.MaxCorrections=Math.Clamp(int.Parse(Command.GetValue("corrections")),1,50);
                Session.SetSettingsSaved();

                if(Settings.IsVisible)
                    Settings.SetShown();

                return new LinkReply { Text="Réglages enregistrés." };

            case LinkCommand.PARTS:
                return new LinkReply { Parts=GetLinkParts(await Session.GetDiagnosticsAsync(CancellationToken.None)) };

            case LinkCommand.INSTALL:
                SetBusyRefused();
                await Settings.SetPhoneInstallAsync(Command.GetValue("id"));
                return new LinkReply { Text="Téléchargement lancé." };

            case LinkCommand.SPEED:
            case LinkCommand.COMPARE:
                SetBusyRefused();

                if(Session.Model is null)
                    throw new InvalidOperationException("Aucun modèle n'est choisi.");

                Settings.SetPhoneMeasure(Command.Name==LinkCommand.COMPARE);
                return new LinkReply { Text="Mesure lancée." };

            case LinkCommand.UPDATE:
                (byte[] Content,long Size,string Hash)=await Session.GetPhonePartAsync(long.Parse(Command.GetValue("position")));
                return new LinkReply { Text=Convert.ToBase64String(Content),FileSize=Size,FileHash=Hash };

            case LinkCommand.FILE:
                return new LinkReply { Text=Session.GetProjectText(GetChosenProject(Command.GetValue("project")),Command.GetValue("path")) };

            default:
                throw new InvalidOperationException("Commande inconnue. Mets à jour ScipIA sur le PC.");

        }

    }
    // Runs one command. A long work only starts here, its progress is seen in the state.

    private static List<LinkPart> GetLinkParts(List<Diagnostic> Results)
    {

        List<LinkPart> Parts=new List<LinkPart>();

        for(int Index=0;Index<Results.Count;Index++)
            Parts.Add(new LinkPart
            {

                Name=Results[Index].Name,
                Detail=(Results[Index].IsModel&&!Results[Index].IsReady?Results[Index].Label+". ":"")+Results[Index].Detail,
                IsReady=Results[Index].IsReady,
                InstallId=Results[Index].InstallId??"",
                SizeText=Results[Index].InstallId is null?"":SettingsView.GetSizeText(Results[Index].InstallSize)

            });

        return Parts;

    }
    // Converts the state of the installation.

}
