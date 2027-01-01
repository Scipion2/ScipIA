// Interface of the phone: events, lock and navigation.

using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using ScipIA.Link;

namespace ScipIA.User.Mobile;

public partial class MainView : UserControl
{

    private readonly IPhoneSystem Phone;
    private readonly DispatcherTimer Clock=new DispatcherTimer { Interval=TimeSpan.FromSeconds(1) };
    private DateTime NoticeEnd=DateTime.MaxValue;
    private double KeyboardHeight;
    private double FullHeight;
    private bool IsUnlocking;
    private long AnsweredQuestion;

    public bool IsLocked { get; private set; }=true;

    // Until the application is opened again
    private bool IsUpdateRefused;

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
        SaveButton.Click+=async (Sender,Event)=>await SetSentAsync(LinkCommand.SETTINGS,("blocks",BlockSwitch.IsChecked==true?"1":"0"),
            ("files",((int)(FilesBox.Value??3)).ToString()),("corrections",((int)(CorrectionsBox.Value??10)).ToString()));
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

        PhoneLink.SetStarted(Phone)?.SetViewing(true);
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
        SetProjectsShown(State.Projects,State.IsBusy);
        SetTopicShown(State.Topic);
        SetMoreShown(State,IsConnected,Late);

    }
    // Refreshes the screen every second and after each message.

}
