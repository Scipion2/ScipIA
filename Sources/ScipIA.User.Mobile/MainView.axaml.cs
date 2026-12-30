// Whole interface of the phone: lock, pairing, follow-up, requests, projects and settings.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using ScipIA.Link;
using ScipIA.User.Shared;

namespace ScipIA.User.Mobile;

public partial class MainView : UserControl
{

    private static readonly TimeSpan NOTICE_DURATION=TimeSpan.FromSeconds(6);

    private readonly IPhoneSystem Phone;
    private readonly DispatcherTimer Clock=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
    private Func<Task>? Confirmed;
    private DateTime NoticeEnd=DateTime.MaxValue;
    private List<LinkMessage>? ShownMessages;
    private string ShownProjects="";
    private string ShownModels="";
    private string ShownSettings="";
    private double KeyboardHeight;
    private double FullHeight;
    private bool IsUnlocking;
    private bool IsAnswering;
    private long ShownQuestion;
    private long AnsweredQuestion;

    public bool IsLocked { get; private set; }=true;

    public MainView(IPhoneSystem Phone)
    {

        this.Phone=Phone;
        InitializeComponent();

        UnlockButton.Click+=async (Sender,Event)=>await SetUnlockedAsync();
        NetworkButton.Click+=async (Sender,Event)=>await SetNetworkInstalledAsync();
        NetworkOpenButton.Click+=(Sender,Event)=>Phone.SetTailscaleOpened();
        StoreButton.Click+=(Sender,Event)=>Phone.SetStoreOpened();
        UpdateNowButton.Click+=async (Sender,Event)=>await SetUpdateInstalledAsync();
        UpdateLaterButton.Click+=(Sender,Event)=>
        {

            IsUpdateRefused=true;
            UpdatePanel.IsVisible=false;

        };
        ScanButton.Click+=async (Sender,Event)=>await SetScannedAsync();
        TypeButton.Click+=(Sender,Event)=>TypePanel.IsVisible=!TypePanel.IsVisible;
        TypedButton.Click+=async (Sender,Event)=>await SetTypedAsync();

        FollowTab.IsCheckedChanged+=(Sender,Event)=>SetPageShown();
        AskTab.IsCheckedChanged+=(Sender,Event)=>SetPageShown();
        ProjectTab.IsCheckedChanged+=(Sender,Event)=>SetPageShown();
        MoreTab.IsCheckedChanged+=(Sender,Event)=>SetPageShown();

        AcceptButton.Click+=async (Sender,Event)=>await SetAnsweredAsync(true,"");
        RefuseButton.Click+=async (Sender,Event)=>await SetAnsweredAsync(false,"");
        LanguageBox.SelectionChanged+=(Sender,Event)=>SetKindAllowed();
        StopButton.Click+=(Sender,Event)=>SetConfirmed("Arrêter le travail en cours ? Un projet commencé pourra être repris.",()=>SetSentAsync(LinkCommand.STOP));
        RenewButton.Click+=async (Sender,Event)=>await SetSentAsync(LinkCommand.RENEW);
        BatteryButton.Click+=(Sender,Event)=>Phone.SetBatteryAsked();

        TalkMode.IsCheckedChanged+=(Sender,Event)=>SetModeShown();
        ChangeMode.IsCheckedChanged+=(Sender,Event)=>SetModeShown();
        SendButton.Click+=async (Sender,Event)=>await SetRequestSentAsync();
        ClearButton.Click+=(Sender,Event)=>SetConfirmed("Effacer la conversation, ici et sur le PC ?",()=>SetSentAsync(LinkCommand.CLEAR));
        CodeBackButton.Click+=(Sender,Event)=>CodePage.IsVisible=false;

        Online15.Click+=(Sender,Event)=>SetOnlineAsked("15");
        Online30.Click+=(Sender,Event)=>SetOnlineAsked("30");
        Online60.Click+=(Sender,Event)=>SetOnlineAsked("60");
        OfflineButton.Click+=async (Sender,Event)=>await SetSentAsync(LinkCommand.OFFLINE);
        SaveButton.Click+=async (Sender,Event)=>await SetSentAsync(LinkCommand.SETTINGS,("blocks",BlockSwitch.IsChecked==true?"1":"0"),("files",((int)(FilesBox.Value??3)).ToString()),("corrections",((int)(CorrectionsBox.Value??10)).ToString()));
        PartsButton.Click+=async (Sender,Event)=>await SetPartsShownAsync();
        SpeedButton.Click+=async (Sender,Event)=>await SetSentAsync(LinkCommand.SPEED);
        CompareButton.Click+=async (Sender,Event)=>await SetSentAsync(LinkCommand.COMPARE);
        PauseButton.Click+=(Sender,Event)=>
        {

            if(PhoneLink.Client is null)
                SetLinkStarted();
            else
                SetConfirmed("Fermer la liaison ici ? Tu ne recevras plus de notifications avant de la rouvrir.",SetPausedAsync);

        };
        ForgetButton.Click+=(Sender,Event)=>SetConfirmed("Oublier ce PC ? Il faudra scanner un nouveau code. Révoque aussi ce téléphone sur le PC.",SetForgottenAsync);

        ConfirmButton.Click+=async (Sender,Event)=>await SetConfirmClickedAsync();
        CancelButton.Click+=(Sender,Event)=>SetNoticeClosed();

        Clock.Tick+=(Sender,Event)=>SetRefreshed();
        VersionText.Text="Version "+Phone.VersionNumber/10000+"."+Phone.VersionNumber/100%100+"."+Phone.VersionNumber%100;

    }
    // Connects the controls.

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs Event)
    {

        base.OnAttachedToVisualTree(Event);
        PhoneLink.Changed+=SetChangeReceived;
        Clock.Start();

        if(TopLevel.GetTopLevel(this) is TopLevel Top)
        {

            Top.BackRequested+=SetBackPressed;
            Top.SizeChanged+=SetScreenResized;

            if(Top.InputPane is IInputPane Keyboard)
                Keyboard.StateChanged+=SetKeyboardMoved;

        }

    }
    // Starts listening when the view is on the screen.

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs Event)
    {

        PhoneLink.Changed-=SetChangeReceived;
        Clock.Stop();

        if(TopLevel.GetTopLevel(this) is TopLevel Top)
        {

            Top.BackRequested-=SetBackPressed;
            Top.SizeChanged-=SetScreenResized;

            if(Top.InputPane is IInputPane Keyboard)
                Keyboard.StateChanged-=SetKeyboardMoved;

        }

        base.OnDetachedFromVisualTree(Event);

    }
    // Stops listening with the view.

    private void SetChangeReceived()
    {

        Dispatcher.UIThread.Post(SetRefreshed);

    }
    // Refreshes from the thread of the interface.

    private void SetScreenResized(object? Sender,SizeChangedEventArgs Event)
    {

        SetKeyboardAvoided();

    }
    // Android may shrink the screen after the keyboard has moved.

    private void SetKeyboardMoved(object? Sender,InputPaneStateEventArgs Event)
    {

        KeyboardHeight=Event.NewState==InputPaneState.Open?Event.EndRect.Height:0;
        SetKeyboardAvoided();

    }
    // Remembers the size of the keyboard.

    private void SetKeyboardAvoided()
    {

        double Height=TopLevel.GetTopLevel(this)?.ClientSize.Height??0;

        if(KeyboardHeight==0)
            FullHeight=Height;

        double Covered=GetCovered(FullHeight,Height,KeyboardHeight);

        if(Math.Abs(Whole.Margin.Bottom-Covered)>0.5)
            Whole.Margin=new Thickness(0,0,0,Covered);

    }
    // Keeps the text visible while typing.

    public static double GetCovered(double FullHeight,double Height,double KeyboardHeight)
    {

        // Until version 14, Android shrinks the screen by itself: only what it left is added
        return Math.Max(0,KeyboardHeight-Math.Max(0,FullHeight-Height));

    }
    // Returns the part of the screen still hidden by the keyboard.

    private void SetBackPressed(object? Sender,RoutedEventArgs Event)
    {

        if(IsLocked||!HomePanel.IsVisible)
            return;

        if(NoticePanel.IsVisible)
            SetNoticeClosed();
        else if(CodePage.IsVisible)
            CodePage.IsVisible=false;
        else if(FollowTab.IsChecked!=true)
            FollowTab.IsChecked=true;
        else
            return;

        Event.Handled=true;

    }
    // Goes back one step before leaving the application.

    //[Section Lock]

    public void SetLocked()
    {

        IsLocked=true;
        SetPanelShown();

    }
    // Hides everything until the code of the phone is given.

    public void SetHidden()
    {

        PhoneLink.Client?.SetViewing(false);

    }
    // Spares the battery when the application leaves the screen.

    public async Task SetUnlockedAsync()
    {

        if(!IsLocked)
        {

            PhoneLink.Client?.SetViewing(true);
            SetNetworkShown();
            return;

        }

        if(IsUnlocking)
            return;

        IsUnlocking=true;

        try
        {

            IsLocked=!await Phone.IsUnlockedAsync();
            LockText.Text=IsLocked?"Déverrouillage annulé ou refusé.":"Utilise ton empreinte ou le code du téléphone.";

        }
        catch(InvalidOperationException Error)
        {

            LockText.Text=Error.Message;

        }

        IsUnlocking=false;

        if(!IsLocked&&Phone.GetComputer() is not null)
            SetLinkStarted();

        SetPanelShown();

    }
    // Asks for the code of the phone, then opens the link.

    private void SetLinkStarted()
    {

        PhoneLink.GetStarted(Phone)?.SetViewing(true);
        Phone.SetServiceStarted();

    }
    // Starts the link and the background service.

    private void SetPanelShown()
    {

        bool IsPaired=Phone.GetComputer() is not null;
        LockPanel.IsVisible=IsLocked;
        PairPanel.IsVisible=!IsLocked&&!IsPaired;
        HomePanel.IsVisible=!IsLocked&&IsPaired;
        BatteryCard.IsVisible=!Phone.IsBatteryFree();
        UpdatePanel.IsVisible=UpdatePanel.IsVisible&&!IsLocked;
        SetNetworkShown();
        ComputerText.Text=Phone.GetComputer()?.Name??"";
        SetRefreshed();

    }
    // Shows the lock, the pairing or the pages.

    //[Section Tailscale]

    private void SetNetworkShown()
    {

        bool IsInstalled=Phone.IsTailscaleInstalled();
        NetworkText.Text=IsInstalled?"1. Ouvre Tailscale et connecte-toi avec le même compte que sur le PC.":"1. Installe Tailscale, le réseau privé qui relie ce téléphone au PC.";
        NetworkPanel.IsVisible=!IsInstalled;
        NetworkOpenButton.IsVisible=IsInstalled;

    }
    // Shows the installation, or the way to the account.

    private async Task SetNetworkInstalledAsync()
    {

        NetworkButton.IsEnabled=false;
        StoreButton.IsEnabled=false;
        NetworkProblem.IsVisible=false;
        NetworkBar.Value=0;
        NetworkBar.IsVisible=true;

        try
        {

            await Phone.SetTailscaleInstalledAsync(Percent=>Dispatcher.UIThread.Post(()=>
            {

                NetworkBar.Value=Percent;
                NetworkButton.Content=Percent<100?"Téléchargement : "+Percent+" %":"Installation...";

            }));

        }
        catch(Exception Error) when(Error is IOException or HttpRequestException or InvalidOperationException or OperationCanceledException)
        {

            NetworkProblem.Text=Error is HttpRequestException or OperationCanceledException?"Téléchargement impossible. Vérifie la connexion du téléphone, ou passe par le Play Store.":Error.Message;
            NetworkProblem.IsVisible=true;

        }

        // Runs after the last percentage, still waiting in the queue of the interface
        Dispatcher.UIThread.Post(()=>NetworkButton.Content="Installer Tailscale (108 Mo)");
        NetworkButton.IsEnabled=true;
        StoreButton.IsEnabled=true;
        NetworkBar.IsVisible=false;
        SetNetworkShown();

    }
    // Installs Tailscale without leaving ScipIA.

    //[Section Update]

    // Until the application is opened again
    private bool IsUpdateRefused;
    private bool IsUpdating;

    private void SetUpdateShown(LinkState? State,bool IsConnected)
    {

        if(IsUpdating||IsLocked)
            return;

        bool IsNewer=IsConnected&&State!.PhoneVersion>Phone.VersionNumber;
        UpdatePanel.IsVisible=IsNewer&&!IsUpdateRefused;

        if(IsNewer)
            UpdateText.Text="Ton PC a la version "+State!.VersionText+" de l'application. ScipIA se fermera pour l'installer : rouvre-la ensuite. Android peut te demander ton accord.";

    }
    // Compares this application with the one of the computer.

    private async Task SetUpdateInstalledAsync()
    {

        LinkClient? Client=PhoneLink.Client;

        if(Client is null)
            return;

        IsUpdating=true;
        UpdateNowButton.IsEnabled=false;
        UpdateLaterButton.IsEnabled=false;
        UpdateProblem.IsVisible=false;
        UpdateBar.Value=0;
        UpdateBar.IsVisible=true;

        try
        {

            await Task.Run(()=>PhoneUpdate.SetSavedAsync(Position=>Client.GetReplyAsync(LinkCommand.UPDATE,("position",Position.ToString())),Phone.UpdatePath,Percent=>Dispatcher.UIThread.Post(()=>UpdateBar.Value=Percent)));
            await Phone.SetUpdateInstalledAsync();

        }
        catch(Exception Error) when(Error is IOException or InvalidOperationException or FormatException)
        {

            UpdateProblem.Text=Error.Message;
            UpdateProblem.IsVisible=true;

        }

        // Only reached when Android has kept this version
        IsUpdating=false;
        UpdateNowButton.IsEnabled=true;
        UpdateLaterButton.IsEnabled=true;
        UpdateBar.IsVisible=false;

    }
    // Receives the new version, then lets Android replace this one.

    //[Section Pairing]

    private async Task SetScannedAsync()
    {

        try
        {

            string? Text=await Phone.GetScannedAsync();

            if(Text is null)
                return;

            PairingCode? Code=PairingCode.GetCode(Text);

            if(Code is null)
                PairText.Text="Ce QR code n'est pas celui de ScipIA.";
            else
                await SetPairedAsync(Code);

        }
        catch(Exception Error) when(Error is InvalidOperationException or IOException)
        {

            PairText.Text=Error.Message;

        }

    }
    // Pairs with the camera.

    private async Task SetTypedAsync()
    {

        string Address=(AddressBox.Text??"").Trim();
        string Secret=SecretBox.Text??"";

        if(PairingCode.IsUsable(Address,Secret))
            await SetPairedAsync(new PairingCode(Address,PairingCode.DEFAULT_PORT,Secret));
        else
            PairText.Text="Adresse ou code incomplet. Recopie les deux lignes affichées sur le PC.";

    }
    // Pairs with the code typed by hand.

    private async Task SetPairedAsync(PairingCode Code)
    {

        ScanButton.IsEnabled=false;
        TypedButton.IsEnabled=false;
        PairText.Text="Connexion au PC...";

        try
        {

            PairedComputer Computer=await Task.Run(()=>LinkClient.GetPairedAsync(Code,Phone.DeviceName,CancellationToken.None));
            PhoneLink.SetStopped();
            Phone.SetComputer(Computer);
            PairText.Text="";
            SecretBox.Text="";
            SetLinkStarted();
            SetPanelShown();
            SetNotice("Téléphone relié à "+Computer.Name+".");

        }
        catch(IOException Error)
        {

            PairText.Text=Error.Message;

        }

        ScanButton.IsEnabled=true;
        TypedButton.IsEnabled=true;

    }
    // Exchanges the code for the lasting key.

    private Task SetPausedAsync()
    {

        Phone.SetServiceStopped();
        PhoneLink.SetStopped();
        SetNotice("Liaison fermée sur ce téléphone.");

        return Task.CompletedTask;

    }
    // Closes the link without forgetting the computer.

    private Task SetForgottenAsync()
    {

        Phone.SetServiceStopped();
        PhoneLink.SetStopped();
        Phone.SetComputer(null);
        SetPanelShown();

        return Task.CompletedTask;

    }
    // Deletes the key of this phone.

    //[Section Answers]

    private void SetNotice(string Text)
    {

        Confirmed=null;
        NoticeText.Text=Text;
        ConfirmButtons.IsVisible=false;
        NoticePanel.IsVisible=true;
        NoticeEnd=DateTime.UtcNow+NOTICE_DURATION;

    }
    // Shows a short answer.

    private void SetConfirmed(string Question,Func<Task> Work)
    {

        Confirmed=Work;
        NoticeText.Text=Question;
        ConfirmButtons.IsVisible=true;
        NoticePanel.IsVisible=true;
        NoticeEnd=DateTime.MaxValue;

    }
    // Asks before an action that matters.

    private async Task SetConfirmClickedAsync()
    {

        Func<Task>? Work=Confirmed;
        SetNoticeClosed();

        if(Work is not null)
            await Work();

    }
    // Runs the confirmed action.

    private void SetNoticeClosed()
    {

        Confirmed=null;
        NoticePanel.IsVisible=false;

    }
    // Hides the answer.

    private async Task<LinkReply?> GetReplyAsync(string Name,params (string Key,string Value)[] Values)
    {

        try
        {

            LinkClient Client=PhoneLink.Client??throw new IOException("La liaison est fermée sur ce téléphone.");

            return await Task.Run(()=>Client.GetReplyAsync(Name,Values));

        }
        catch(Exception Error) when(Error is IOException or InvalidOperationException)
        {

            SetNotice(Error.Message);

            return null;

        }

    }
    // Sends a command, shows the reason when it fails.

    private async Task<bool> SetSentAsync(string Name,params (string Key,string Value)[] Values)
    {

        LinkReply? Reply=await GetReplyAsync(Name,Values);

        if(Reply is not null)
            SetNotice(Reply.Text);

        return Reply is not null;

    }
    // Sends a command and shows the answer.

    private async Task SetAnsweredAsync(bool IsAccepted,string Choice)
    {

        LinkQuestion? Question=PhoneLink.Client?.State?.Question;

        if(Question is null||IsAnswering)
            return;

        IsAnswering=true;
        AcceptButton.IsEnabled=false;
        RefuseButton.IsEnabled=false;
        ChoiceList.IsEnabled=false;

        // Hidden at once after a success, the next state would come one second later
        if(await SetSentAsync(LinkCommand.ANSWER,("id",Question.Id.ToString()),("accepted",IsAccepted?"1":"0"),("choice",Choice),("wish",(WishBox.Text??"").Trim())))
            AnsweredQuestion=Question.Id;

        IsAnswering=false;
        AcceptButton.IsEnabled=true;
        RefuseButton.IsEnabled=true;
        ChoiceList.IsEnabled=true;
        SetRefreshed();

    }
    // Accepts or refuses the question of the computer.

    private async Task SetRequestSentAsync()
    {

        string Text=(RequestBox.Text??"").Trim();

        if(Text=="")
            return;

        SendButton.IsEnabled=false;
        string Mode=ChangeMode.IsChecked==true?"change":TalkMode.IsChecked==true?"talk":DesignMode.IsChecked==true?"design":"build";

        if(await SetSentAsync(LinkCommand.SEND,("text",Text),("mode",Mode),("title",Mode=="change"?(ChangeBox.SelectedItem as string)??"":TitleBox.Text??""),("language",LanguageBox.SelectedIndex==1?"C":"C#"),("kind",KindBox.SelectedIndex==0?"window":"console")))
            RequestBox.Text="";

        SendButton.IsEnabled=true;

    }
    // Sends a request, kept in the box when it fails.

    // Project selected for a change
    private string? ChangedName;

    private void SetModeShown()
    {

        ProjectFields.IsVisible=TalkMode.IsChecked!=true&&ChangeMode.IsChecked!=true;
        ChangeBox.IsVisible=ChangeMode.IsChecked==true;

    }
    // Shows the fields of the selected mode.

    private void SetKindAllowed()
    {

        // Windows are only made in C#
        KindBox.IsEnabled=LanguageBox.SelectedIndex==0;

        if(!KindBox.IsEnabled)
            KindBox.SelectedIndex=1;

    }
    // Keeps the kind of application possible for the language.

    private void SetOnlineAsked(string Minutes)
    {

        SetConfirmed("Ouvrir internet sur le PC pendant "+(Minutes=="60"?"1 heure":Minutes+" minutes")+" ? Le moteur d'IA reste hors ligne.",()=>SetSentAsync(LinkCommand.ONLINE,("minutes",Minutes)));

    }
    // Asks before opening the network of the computer.

    //[Section Pages]

    private void SetPageShown()
    {

        FollowPage.IsVisible=FollowTab.IsChecked==true;
        AskPage.IsVisible=AskTab.IsChecked==true;
        ProjectPage.IsVisible=ProjectTab.IsChecked==true;
        MorePage.IsVisible=MoreTab.IsChecked==true;
        CodePage.IsVisible=false;

        if(AskPage.IsVisible)
            Dispatcher.UIThread.Post(MessageScroller.ScrollToEnd,DispatcherPriority.Background);

    }
    // Switches between the four pages.

    private static IBrush GetBrush(string Name)
    {

        return (IBrush)Application.Current!.FindResource(Name)!;

    }
    // Returns a color of the visual identity.

    private static string GetDurationText(double Seconds)
    {

        TimeSpan Duration=TimeSpan.FromSeconds(Math.Max(0,Seconds));

        if(Duration.TotalHours>=1)
            return (int)Duration.TotalHours+" h "+Duration.Minutes.ToString("00");

        return Duration.TotalMinutes>=1?Duration.Minutes+" min "+Duration.Seconds.ToString("00"):Duration.Seconds+" s";

    }
    // Writes a duration in a short form.

    private void SetRefreshed()
    {

        if(NoticePanel.IsVisible&&DateTime.UtcNow>NoticeEnd)
            SetNoticeClosed();

        if(!HomePanel.IsVisible)
            return;

        LinkClient? Client=PhoneLink.Client;
        LinkState? State=Client?.State;
        bool IsConnected=Client?.Status==LinkStatus.Connected&&State is not null;

        // The clocks go on between two messages of the computer
        double Late=State is null?0:(DateTime.UtcNow-Client!.StateTime).TotalSeconds;

        SetStateShown(Client,State,IsConnected,Late);
        SetUpdateShown(State,IsConnected);
        PauseButton.Content=Client is null?"Rouvrir la liaison":"Fermer la liaison sur ce téléphone";

        if(State is null)
            return;

        SetFollowShown(State,IsConnected,Late);
        SetMessagesShown(Client!.Messages);
        SetProjectsShown(State.Projects);
        SetMoreShown(State,IsConnected,Late);

    }
    // Refreshes the screen every second and after each message.

    private void SetStateShown(LinkClient? Client,LinkState? State,bool IsConnected,double Late)
    {

        string Signal=IsConnected?State!.Signal:"ready";
        StateLight.Fill=GetBrush(Signal switch { "working"=>"StateWorking","waiting"=>"StateWaiting","completed"=>"StateCompleted","failed"=>"StateFailed",_=>"StateReady" });
        StatePanel.Background=Signal=="waiting"?GetBrush("PanelWaiting"):Signal=="failed"?GetBrush("PanelFailed"):Brushes.White;
        StopButton.IsVisible=IsConnected&&State!.IsBusy;

        if(IsConnected)
        {

            StateName.Text=State!.StateName;
            StateTime.Text=Signal=="ready"?"Aucun travail en cours":"depuis "+GetDurationText(State.ElapsedSeconds+Late);

        }
        else
        {

            StateName.Text=Client is null?"Liaison fermée":Client.Status==LinkStatus.Lost?"PC injoignable":"Connexion...";
            StateTime.Text=Client is null?"Rouvre-la dans Réglages":State is null?"Tailscale connecté ? Liaison active sur le PC ?":"Dernières nouvelles il y a "+GetDurationText(Late);

        }

        StateTime.IsVisible=StateTime.Text!="";

    }
    // Shows the state in the band at the top.

    private void SetFollowShown(LinkState State,bool IsConnected,double Late)
    {

        LinkQuestion? Question=State.Question;
        QuestionCard.IsVisible=IsConnected&&Question is not null&&Question.Id!=AnsweredQuestion;

        if(Question is not null)
        {

            QuestionTitle.Text=Question.Title;
            QuestionText.Text=Question.Text;
            QuestionDetail.Text=Question.Detail;
            QuestionFrame.IsVisible=Question.Detail!="";
            AcceptButton.Content=Question.AcceptText;
            RefuseButton.Content=Question.RefuseText;
            SetChoicesShown(Question);

        }

        TaskText.Text=State.Task;
        DetailText.Text=State.Detail;
        DetailText.IsVisible=State.Detail!=""&&IsConnected;

        // The project in progress is the one named by the current task
        LinkProject? Current=State.IsBusy?State.Projects.Find(Item=>!Item.IsCompleted&&Item.BlockCount>0&&Item.Status=="en cours"):null;
        CurrentProject.IsVisible=Current is not null;

        if(Current is not null)
        {

            CurrentText.Text=Current.Name+" : "+Current.DoneCount+" bloc(s) sur "+Current.BlockCount;
            CurrentBar.Maximum=Current.BlockCount;
            CurrentBar.Value=Current.DoneCount;

        }

        double Left=State.LinkSeconds-Late;
        LinkText.Text=Left>0?"Liaison ouverte encore "+GetDurationText(Left):"Liaison terminée. Réactive-la sur le PC.";
        RenewButton.IsVisible=IsConnected;

    }
    // Shows the question, the current work and the time left.

    private void SetChoicesShown(LinkQuestion Question)
    {

        // Drawn once per question, so a text being typed is not lost
        if(Question.Id==ShownQuestion)
            return;

        ShownQuestion=Question.Id;
        bool HasChoices=Question.Choices is not null;
        ChoiceList.Children.Clear();
        ChoiceList.IsVisible=HasChoices;
        WishBox.IsVisible=HasChoices;
        WishBox.Text="";
        AcceptButton.IsVisible=!HasChoices;

        for(int Index=0;HasChoices&&Index<Question.Choices!.Count;Index++)
        {

            string Number=Index.ToString();
            Button Use=new Button { Content="Choisir "+Question.Choices[Index].Name,HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch };
            Use.Classes.Add("accent");
            Use.Click+=async (Sender,Event)=>await SetAnsweredAsync(true,Number);
            StackPanel Row=new StackPanel { Spacing=8 };
            Row.Children.Add(StylePreview.GetView(Question.Choices[Index]));
            Row.Children.Add(Use);
            ChoiceList.Children.Add(Row);

        }

    }
    // Shows the styles of a question, with a box for another wish.

    private void SetMessagesShown(List<LinkMessage> Messages)
    {

        if(ShownMessages==Messages)
            return;

        ShownMessages=Messages;
        MessageList.Children.Clear();

        if(Messages.Count==0)
            MessageList.Children.Add(new TextBlock { Text="La conversation du PC s'affiche ici.",TextWrapping=TextWrapping.Wrap });

        for(int Index=0;Index<Messages.Count;Index++)
            MessageList.Children.Add(GetMessageView(Messages[Index]));

        Dispatcher.UIThread.Post(MessageScroller.ScrollToEnd,DispatcherPriority.Background);

    }
    // Shows the conversation of the computer.

    private static Control GetMessageView(LinkMessage Message)
    {

        SelectableTextBlock Text=new SelectableTextBlock { Text=Message.Text.Replace("```csharp\n","").Replace("```c\n","").Replace("```",""),TextWrapping=TextWrapping.Wrap };

        if(Message.Kind=="user")
            return new Border { Background=GetBrush("Ivory"),CornerRadius=new CornerRadius(8),Padding=new Thickness(14,10),Margin=new Thickness(40,0,0,0),HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Right,Child=Text };

        if(Message.Kind=="notice")
        {

            Text.Text=Message.Time+"  "+Message.Text;
            Text.Foreground=GetBrush("Muted");
            Text.FontSize=14;

            return Text;

        }

        return new Border { Background=Brushes.White,BorderBrush=GetBrush("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(14,10),Child=Text };

    }
    // Draws one message.

    private void SetProjectsShown(List<LinkProject> Projects)
    {

        string Signature="";

        for(int Index=0;Index<Projects.Count;Index++)
            Signature+=Projects[Index].Name+Projects[Index].Status+Projects[Index].DoneCount+Projects[Index].IsLaunchable+Projects[Index].IsChanged+"/"+Projects[Index].Files.Count+"|";

        if(Signature==ShownProjects&&ProjectList.Children.Count>0)
            return;

        ShownProjects=Signature;
        SetChangeListShown(Projects);
        ProjectList.Children.Clear();

        if(Projects.Count==0)
            ProjectList.Children.Add(new TextBlock { Text="Aucun projet pour le moment." });

        for(int Index=0;Index<Projects.Count;Index++)
            ProjectList.Children.Add(GetProjectView(Projects[Index]));

    }
    // Lists the projects again after a change.

    private void SetChangeListShown(List<LinkProject> Projects)
    {

        // The project leaves the list while it is being changed, then comes back selected
        ChangedName=ChangeBox.SelectedItem as string??ChangedName;
        ChangeBox.Items.Clear();

        for(int Index=0;Index<Projects.Count;Index++)
        {

            if(Projects[Index].IsCompleted)
                ChangeBox.Items.Add(Projects[Index].Name);

        }

        ChangeBox.SelectedItem=ChangedName;

    }
    // Lists the projects that can be changed, keeping the selected one.

    private Control GetProjectView(LinkProject Project)
    {

        StackPanel Content=new StackPanel { Spacing=10 };
        Content.Children.Add(new TextBlock { Text=Project.Name,FontSize=18,FontWeight=FontWeight.Bold,TextWrapping=TextWrapping.Wrap });
        Content.Children.Add(new TextBlock { Text=Project.Status+", "+Project.DoneCount+" bloc(s) sur "+Project.BlockCount,TextWrapping=TextWrapping.Wrap });

        if(!Project.IsCompleted)
        {

            Button Resume=new Button { Content="Reprendre",HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch };
            Resume.Classes.Add("accent");
            Resume.Click+=async (Sender,Event)=>await SetSentAsync(LinkCommand.RESUME,("project",Project.Name));
            Content.Children.Add(Resume);

        }

        if(Project.IsLaunchable)
        {

            Button Launch=new Button { Content="Lancer sur le PC",HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch };
            Launch.Classes.Add("accent");
            Launch.Click+=async (Sender,Event)=>
            {

                // The question of the computer appears in the follow-up page
                if(await SetSentAsync(LinkCommand.LAUNCH,("project",Project.Name)))
                    FollowTab.IsChecked=true;

            };
            Content.Children.Add(Launch);

        }

        if(Project.IsCompleted)
        {

            Button Change=new Button { Content="Retoucher",HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch };
            Change.Classes.Add("Plain");
            Change.Click+=(Sender,Event)=>
            {

                ChangeMode.IsChecked=true;
                ChangeBox.SelectedItem=Project.Name;
                AskTab.IsChecked=true;

            };
            Content.Children.Add(Change);

        }

        if(Project.IsChanged)
        {

            Button Undo=new Button { Content="Annuler la dernière retouche",HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch };
            Undo.Classes.Add("Plain");
            Undo.Click+=async (Sender,Event)=>
            {

                if(await SetSentAsync(LinkCommand.UNDO,("project",Project.Name)))
                    FollowTab.IsChecked=true;

            };
            Content.Children.Add(Undo);

        }

        for(int Index=0;Index<Project.Files.Count;Index++)
        {

            string FilePath=Project.Files[Index];
            Button Open=new Button { Content=FilePath,HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch,HorizontalContentAlignment=Avalonia.Layout.HorizontalAlignment.Left };
            Open.Classes.Add("Plain");
            Open.Click+=async (Sender,Event)=>await SetCodeShownAsync(Project.Name,FilePath);
            Content.Children.Add(Open);

        }

        return new Border { Background=Brushes.White,BorderBrush=GetBrush("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(16),Child=Content };

    }
    // Draws one project with its files.

    private async Task SetCodeShownAsync(string ProjectName,string FilePath)
    {

        LinkReply? Reply=await GetReplyAsync(LinkCommand.FILE,("project",ProjectName),("path",FilePath));

        if(Reply is null)
            return;

        CodeTitle.Text=FilePath;
        CodeText.Text=Reply.Text;
        CodePage.IsVisible=true;

    }
    // Opens a file, in read only.

    private void SetMoreShown(LinkState State,bool IsConnected,double Late)
    {

        double Left=State.OnlineSeconds-Late;
        bool IsOnline=IsConnected&&State.OnlineSeconds>0&&Left>0;
        OnlineText.Text=IsOnline?"Ouvert, reste "+GetDurationText(Left)+".":"Coupé.";
        OnlineChoices.IsVisible=!IsOnline;
        OfflineButton.IsVisible=IsOnline;
        InstallText.Text=State.InstallText;
        InstallText.IsVisible=State.InstallText!="";
        SpeedText.Text=State.SpeedText;
        SpeedText.IsVisible=State.SpeedText!="";

        // Filled again only when the computer changes, so a value being typed is not lost
        string Settings=State.IsBlockModeEnabled+"/"+State.MaxFilesPerBlock+"/"+State.MaxCorrections;

        if(Settings!=ShownSettings)
        {

            ShownSettings=Settings;
            BlockSwitch.IsChecked=State.IsBlockModeEnabled;
            FilesBox.Value=State.MaxFilesPerBlock;
            CorrectionsBox.Value=State.MaxCorrections;

        }

        string Models=State.ModelId;

        for(int Index=0;Index<State.Models.Count;Index++)
            Models+="|"+State.Models[Index].Id+State.Models[Index].IsInstalled;

        if(Models==ShownModels)
            return;

        ShownModels=Models;
        ModelList.Children.Clear();

        for(int Index=0;Index<State.Models.Count;Index++)
        {

            LinkModel Model=State.Models[Index];
            Button Choose=new Button { Content=Model.Name+(Model.Id==State.ModelId?" (utilisé)":Model.IsInstalled?"":" (absent)"),IsEnabled=Model.IsInstalled,HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch };
            Choose.Classes.Add(Model.Id==State.ModelId?"accent":"Plain");
            Choose.Click+=async (Sender,Event)=>await SetSentAsync(LinkCommand.MODEL,("id",Model.Id));
            ModelList.Children.Add(Choose);

        }

    }
    // Shows the settings of the computer.

    private async Task SetPartsShownAsync()
    {

        PartsButton.IsEnabled=false;
        LinkReply? Reply=await GetReplyAsync(LinkCommand.PARTS);
        PartsButton.IsEnabled=true;

        if(Reply?.Parts is null)
            return;

        PartList.Children.Clear();

        for(int Index=0;Index<Reply.Parts.Count;Index++)
        {

            LinkPart Part=Reply.Parts[Index];
            StackPanel Row=new StackPanel { Spacing=6 };
            Row.Children.Add(new TextBlock { Text=(Part.IsReady?"Prêt : ":"Manque : ")+Part.Name,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap });
            TextBlock Detail=new TextBlock { Text=Part.Detail };
            Detail.Classes.Add("Hint");
            Row.Children.Add(Detail);

            if(Part.InstallId!="")
            {

                Button Install=new Button { Content="Installer ("+Part.SizeText+")",HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch };
                Install.Classes.Add("Plain");
                Install.Click+=(Sender,Event)=>SetConfirmed("Télécharger "+Part.Name+" ("+Part.SizeText+") sur le PC ? Internet s'y ouvre pour 1 heure au plus.",()=>SetSentAsync(LinkCommand.INSTALL,("id",Part.InstallId)));
                Row.Children.Add(Install);

            }

            PartList.Children.Add(Row);

        }

    }
    // Checks the installation of the computer.

}
