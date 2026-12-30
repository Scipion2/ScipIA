// Main window: models, network access, projects and navigation.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using ScipIA.Api;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;
using ScipIA.Core.Platform;
using ScipIA.Link;

namespace ScipIA.User.Desktop.Views;

public partial class MainWindow : Window
{

    private readonly ScipiaSession Session;
    private readonly DispatcherTimer Clock=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };

    // True while the lists are filled by code, so their events are ignored
    private bool IsFilling;
    private bool WasOnline;
    private bool IsLightOn;
    private ActivityState LastState;
    private readonly ActivitySignal Signal;

    // Last list read from the disk, shared with the phone
    private List<ProjectState> Projects=new List<ProjectState>();
    private bool IsBusy;

    public MainWindow(ScipiaSession Session)
    {

        this.Session=Session;
        InitializeComponent();

        Conversation.SetSession(Session);
        Project.SetSession(Session);
        Settings.SetSession(Session);

        Signal=new ActivitySignal(this);
        Link=new LinkServer(Session.PhonesPath,this);
        Phone.SetLink(Link);
        FolderText.Text="Fichiers : accord par lot, dans "+Session.ProjectsFolder;
        DurationBox.SelectedIndex=Session.Settings.OnlineMinutes>=60?2:Session.Settings.OnlineMinutes>=30?1:0;

        NetworkButton.Click+=(Sender,Event)=>SetNetworkPanel(!NetworkPanel.IsVisible,false);
        NetworkCloseButton.Click+=(Sender,Event)=>SetNetworkPanel(false,false);
        OnlineButton.Click+=SetOnline;
        OfflineButton.Click+=SetOffline;
        SettingsButton.Click+=(Sender,Event)=>SetPageShown(Settings.IsVisible?WorkPanel:Settings);
        PhoneButton.Click+=(Sender,Event)=>SetPageShown(Phone.IsVisible?WorkPanel:Phone);
        ConversationButton.Click+=(Sender,Event)=>Conversation.SetCleared();
        ModelBox.SelectionChanged+=SetSelectedModel;
        ProjectList.SelectionChanged+=SetSelectedProject;
        Conversation.BusyChanged+=SetBusy;
        Conversation.ModelChanged+=SetModelsShown;
        Conversation.SettingsAsked+=()=>SetPageShown(Settings);
        Conversation.ProjectChanged+=SetProjectShown;
        Project.LaunchAsked+=async State=>
        {

            SetPageShown(WorkPanel);
            await Conversation.SetProjectLaunchedAsync(State);

        };
        Project.ChangeAsked+=State=>
        {

            SetPageShown(WorkPanel);
            Conversation.SetChangeStarted(State.Name);

        };
        Project.UndoAsked+=async State=>
        {

            SetPageShown(WorkPanel);
            await Conversation.SetChangeUndoneAsync(State);

        };
        Conversation.ProgressReceived+=Project.SetProgress;
        Settings.BusyChanged+=SetBusy;
        UpdateNowButton.Click+=async (Sender,Event)=>await SetUpdateChosenAsync(true);
        UpdateLaterButton.Click+=async (Sender,Event)=>await SetUpdateChosenAsync(false);
        Settings.UpdateAsked+=async ()=>await SetUpdateCheckedAsync(true);
        Clock.Tick+=(Sender,Event)=>
        {

            SetNetworkShown();
            SetActivityShown();
            SetPhoneShown();

        };
        Opened+=async (Sender,Event)=>await SetLoadedAsync();
        Closing+=SetClosed;

    }
    // Connects the views to the session.

    private async Task SetLoadedAsync()
    {

        await Session.SetLastModelAsync(CancellationToken.None);
        SetModelsShown();
        Projects=Session.GetProjects();
        SetProjectsShown(null);
        SetNetworkShown();
        SetActivityShown();
        Clock.Start();

        if(Session.Model is null)
            Conversation.SetModelMissing(Session.Computer);

        if(Session.Settings.IsUpdateChecked)
            await SetUpdateCheckedAsync(false);

    }
    // Shows the saved models and projects when the window opens.

    private void SetClosed(object? Sender,WindowClosingEventArgs Event)
    {

        Clock.Stop();
        Link.Dispose();
        Signal.Dispose();
        Conversation.SetStopped();
        Settings.SetStopped();

        // The engine must be stopped before the window disappears, otherwise it keeps its memory
        Session.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(15));
        SetUpdateStarted();

    }
    // Stops the current work, the network and the engine.

    private void SetBusy(bool IsBusy)
    {

        this.IsBusy=IsBusy;
        ModelBox.IsEnabled=!IsBusy;
        ProjectList.IsEnabled=!IsBusy;
        ConversationButton.IsEnabled=!IsBusy;
        Project.SetBusy(IsBusy);
        SettingsButton.IsEnabled=!IsBusy||Settings.IsVisible;

    }
    // Locks what cannot change during a request.

    private void SetPageShown(Control Page)
    {

        WorkPanel.IsVisible=Page==WorkPanel;
        Settings.IsVisible=Page==Settings;
        Phone.IsVisible=Page==Phone;
        SettingsButton.Content=Page==Settings?"Retour à l'atelier":"Paramètres";
        SettingsButton.IsEnabled=!IsBusy||Page==Settings;
        SetPhoneShown();

        if(Page==Settings)
            Settings.SetShown();
        else if(Page==WorkPanel)
            SetModelsShown();
        else
            Phone.SetShown();

    }
    // Switches between the workshop, the settings and the phone.

    //[Section Activity]

    private void SetActivityShown()
    {

        ActivitySnapshot Now=Session.Activity.GetSnapshot();
        bool IsCalling=Now.State==ActivityState.Waiting;
        string Name=Now.IsSilent?"Sans nouvelles":ActivityTracker.GetStateName(Now.State);

        // The light only blinks while the engine really gives signs of life
        IsLightOn=Now.State!=ActivityState.Working||Now.Silence>TimeSpan.FromSeconds(5)||!IsLightOn;
        ActivityLight.Opacity=IsLightOn?1:0.3;
        ActivityLight.Fill=(IBrush)Application.Current!.FindResource(ActivitySignal.GetName(Now) switch
        {

            "working"=>"StateWorking",
            "waiting"=>"StateWaiting",
            "completed"=>"StateCompleted",
            "failed"=>"StateFailed",
            _=>"StateReady"

        })!;
        ActivityPanel.Background=IsCalling
            ?(IBrush)Application.Current!.FindResource("PanelWaiting")!
            :ActivitySignal.GetName(Now)=="failed"
            ?(IBrush)Application.Current!.FindResource("PanelFailed")!
            :Brushes.White;
        Signal.SetState(Now);
        ActivityName.Text=Name;
        ActivityText.Text=Now.IsSilent
            ?Now.Task+". Aucun signe depuis "+ActivityTracker.GetDurationText(Now.Silence)
                +" : attends encore un peu, ou clique sur Arrêter puis reprends."
            :Now.Task+(Now.Detail==""?"":" : "+Now.Detail);
        ToolTip.SetTip(ActivityText,ActivityText.Text);

        string Elapsed="depuis "+ActivityTracker.GetDurationText(Now.Elapsed);
        ActivityTime.Text=Now.State==ActivityState.Ready?"":Now.State==ActivityState.Working&&!Now.IsSilent?Elapsed+", dernier signe il y a "+ActivityTracker.GetDurationText(Now.Silence):Elapsed;

        // The title is visible in the taskbar, even when the window is hidden
        Title=Now.State==ActivityState.Ready?"ScipIA":Name+" - ScipIA";
        Project.SetLiveText(Session.Activity.GetLiveText());

        if(LastState!=Now.State&&(IsCalling||(LastState!=ActivityState.Ready&&Now.State is ActivityState.Completed or ActivityState.Stopped or ActivityState.Failed))&&!IsActive)
            WindowAttention.SetRequested(TryGetPlatformHandle()?.Handle??IntPtr.Zero);

        LastState=Now.State;

    }
    // Shows every second whether the agent works, waits or has stopped.

    //[Section Models]

    private void SetModelsShown()
    {

        IsFilling=true;
        ModelBox.Items.Clear();

        for(int Index=0;Index<Session.Catalog.Profiles.Count;Index++)
        {

            ModelProfile Profile=Session.Catalog.Profiles[Index];
            bool IsInstalled=Session.Catalog.GetModelFile(Profile) is not null;
            ComboBoxItem Item=new ComboBoxItem { Content=Profile.DisplayName+(IsInstalled?"":" (absent)"),Tag=Profile.Id,IsEnabled=IsInstalled };
            ToolTip.SetTip(Item,Profile.Usage);
            ModelBox.Items.Add(Item);

            if(Profile.Id==Session.Model?.Id)
                ModelBox.SelectedItem=Item;

        }

        IsFilling=false;

    }
    // Lists the models, those missing on disk cannot be chosen.

    private async void SetSelectedModel(object? Sender,SelectionChangedEventArgs Event)
    {

        if(IsFilling||ModelBox.SelectedItem is not ComboBoxItem { Tag: string Id })
            return;

        try
        {

            await SetModelChosenAsync(Id);

        }
        catch(Exception Error)
        {

            Conversation.SetNotice(Error.Message);
            SetModelsShown();

        }

    }
    // Switches model, the conversation goes on.

    private async Task SetModelChosenAsync(string Id)
    {

        ModelProfile Profile=await Session.SetModelAsync(Id,CancellationToken.None);
        Conversation.SetNotice("Modèle : "+Profile.DisplayName+". Il se charge à la prochaine demande.");

    }
    // Applies a model chosen in the window or on the phone.

    //[Section Network]

    private void SetNetworkPanel(bool IsShown,bool IsExpired)
    {

        bool IsOnline=Session.Gate.GetRemaining()>TimeSpan.Zero;
        NetworkPanel.IsVisible=IsShown;
        NetworkTitle.Text=IsOnline?"Accès à internet ouvert":IsExpired?"Délai écoulé, accès coupé":"Autoriser internet pour une durée limitée ?";
        NetworkText.Text=IsOnline
            ?"Les fichiers et les commandes restent soumis à ton accord."
            :"Le modèle reste local. Dans cette version, l'accès sert seulement aux installations de la page Paramètres.";
        DurationBox.IsVisible=!IsOnline;
        OnlineButton.IsVisible=!IsOnline;
        OfflineButton.IsVisible=IsOnline;

    }
    // Shows or hides the network request.

    private void SetOnline(object? Sender,RoutedEventArgs Event)
    {

        if(DurationBox.SelectedItem is not ComboBoxItem { Tag: string Minutes })
            return;

        Session.Gate.SetOnline(TimeSpan.FromMinutes(int.Parse(Minutes)));
        SetNetworkPanel(false,false);
        SetNetworkShown();

    }
    // Opens the network after the click of the user.

    private void SetOffline(object? Sender,RoutedEventArgs Event)
    {

        Session.Gate.SetOffline();
        WasOnline=false;
        SetNetworkPanel(false,false);
        SetNetworkShown();

    }
    // Closes the network at once.

    private void SetNetworkShown()
    {

        TimeSpan Remaining=Session.Gate.GetRemaining();
        bool IsOnline=Remaining>TimeSpan.Zero;

        // Total minutes, because one hour would be shown as 00:00
        string Time=(int)Remaining.TotalMinutes+":"+Remaining.Seconds.ToString("00");

        if(WasOnline&&!IsOnline)
            SetNetworkPanel(true,true);

        WasOnline=IsOnline;
        NetworkButton.Content=IsOnline?"En ligne, reste "+Time:"Hors ligne";
        NetworkButton.Classes.Set("Online",IsOnline);
        NetworkButton.Classes.Set("Dark",!IsOnline);
        NetworkRight.Text=IsOnline?"Internet : ouvert, reste "+Time:"Internet : coupé";

    }
    // Refreshes the countdown every second.

    //[Section Projects]

    private void SetProjectsShown(string? SelectedName)
    {

        IsFilling=true;
        ProjectList.Items.Clear();
        Conversation.SetProjects(Projects);

        for(int Index=0;Index<Projects.Count;Index++)
        {

            ListBoxItem Item=new ListBoxItem { Content=Projects[Index].Name+"\n"+GetStatusName(Projects[Index].Status),Tag=Projects[Index].Name };
            ProjectList.Items.Add(Item);

            if(Projects[Index].Name==SelectedName)
                ProjectList.SelectedItem=Item;

        }

        IsFilling=false;

    }
    // Lists the saved projects with their status.

    public static string GetStatusName(BuildStatus Status)
    {

        return Status switch { BuildStatus.Completed=>"terminé",BuildStatus.Refused=>"lot refusé",BuildStatus.Blocked=>"bloqué",_=>"en cours" };

    }
    // Returns the French name of a status.

    private void SetProjectShown(ProjectState State)
    {

        // Only this project is read again. The copy of the disk is stable, the agent still changes the other one
        ProjectState Saved=Session.GetProject(State.Name)??State;
        int Position=Projects.FindIndex(Item=>Item.Name==State.Name);

        if(Position>=0)
            Projects[Position]=Saved;
        else
            Projects=Session.GetProjects();

        SetProjectsShown(State.Name);
        Project.SetProject(Saved);

    }
    // Refreshes the project after each step of the agent.

    private void SetSelectedProject(object? Sender,SelectionChangedEventArgs Event)
    {

        if(IsFilling||ProjectList.SelectedItem is not ListBoxItem { Tag: string Name })
            return;

        ProjectState? State=Session.GetProject(Name);

        if(State is null)
            return;

        Project.SetProject(State);
        Conversation.SetProjectOpened(State);

    }
    // Opens the project chosen in the list.

}
