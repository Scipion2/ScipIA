// Page of the phone: opening of the link, pairing by QR code and revocation.

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ScipIA.Core.Agent;
using ScipIA.Core.Platform;
using ScipIA.Link;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace ScipIA.User.Desktop.Views;

public partial class PhoneView : UserControl
{

    private const int NETWORK_CHECK_SECONDS=5;

    private LinkServer? Link;
    private string ShownDevices="";
    private string AskedDevice="";
    private string Problem="";
    private IPAddress? Address;
    private DateTime NextCheck;
    private bool IsChecking;

    // Replaced by the tests, which have no Tailscale
    public Func<IPAddress?> GetAddress { get; set; }=PrivateNetwork.GetAddress;
    public Func<bool> IsNetworkInstalled { get; set; }=TailscaleSetup.IsInstalled;
    public int Port { get; set; }=PairingCode.DEFAULT_PORT;

    public PhoneView()
    {

        InitializeComponent();
        StartButton.Click+=(Sender,Event)=>SetStarted();
        RenewButton.Click+=(Sender,Event)=>SetStarted();
        StopButton.Click+=(Sender,Event)=>SetStopped();
        TailscaleButton.Click+=async (Sender,Event)=>await SetNetworkOpenedAsync();
        AddButton.Click+=(Sender,Event)=>SetCodeShown();
        CodeCloseButton.Click+=(Sender,Event)=>SetCodeClosed();

    }
    // Prepares the controls.

    public void SetLink(LinkServer Link)
    {

        this.Link=Link;
        Link.DevicePaired+=Name=>Dispatcher.UIThread.Post(()=>
        {

            CodePanel.IsVisible=false;
            Problem="";
            SetRefreshed();

        });

    }
    // Gives the link to the view.

    public void SetShown()
    {

        NextCheck=DateTime.MinValue;
        AskedDevice="";
        ShownDevices="";
        SetRefreshed();

    }
    // Refreshes everything when the page opens.

    private bool SetStarted()
    {

        Address=GetAddress();

        if(Address is null)
        {

            Problem=IsNetworkInstalled()
                ?"Tailscale n'est pas connecté sur ce PC. Ouvre-le, connecte-toi, puis réessaie."
                :"Tailscale n'est pas installé sur ce PC. Clique sur Installer Tailscale : Windows te demandera ton accord. Connecte-toi ensuite dans Tailscale, avec le même compte que sur le téléphone.";
            SetRefreshed();

            return false;

        }

        try
        {

            if(Link!.GetRemaining()>TimeSpan.Zero)
                Link.SetRenewed();
            else
                Link.SetStarted(Address,Port);

            Problem="";

        }
        catch(Exception Error) when(Error is SocketException or InvalidOperationException)
        {

            Problem="Activation impossible : "+Error.Message;

        }

        SetRefreshed();

        return Problem=="";

    }
    // Opens the link, or gives it six new hours.

    private async Task SetNetworkOpenedAsync()
    {

        TailscaleButton.IsEnabled=false;

        try
        {

            if(IsNetworkInstalled())
                TailscaleSetup.SetOpened();
            else
            {

                Problem="Tailscale se télécharge et s'installe. Windows va te demander ton accord.";
                SetRefreshed();
                await Task.Run(()=>TailscaleSetup.SetInstalledAsync(CancellationToken.None));

            }

            Problem="Connecte-toi dans la fenêtre de Tailscale, puis clique sur Activer.";

        }
        catch(Exception Error) when(Error is System.IO.IOException or System.ComponentModel.Win32Exception or HttpRequestException or OperationCanceledException or InvalidOperationException)
        {

            // Windows also raises an error when the user refuses
            Problem="Tailscale n'est pas prêt : "+Error.Message;

        }

        TailscaleButton.IsEnabled=true;

        SetRefreshed();

    }
    // Installs Tailscale, or opens it to connect the account.

    private void SetStopped()
    {

        CodePanel.IsVisible=false;
        Link!.SetStopped();
        SetRefreshed();

    }
    // Closes the link at once.

    public void SetRefreshed()
    {

        if(Link is null)
            return;

        TimeSpan Remaining=Link.GetRemaining();
        bool IsOpen=Remaining>TimeSpan.Zero;
        bool HasNetwork=IsNetworkInstalled();
        TailscaleButton.IsVisible=!IsOpen&&(!HasNetwork||Problem.StartsWith("Tailscale",StringComparison.Ordinal));
        TailscaleButton.Content=HasNetwork?"Ouvrir Tailscale":"Installer Tailscale";

        if(IsOpen)
            SetNetworkChecked();

        if(!IsVisible)
            return;

        string Shown=Problem==""?Link.Problem:Problem;
        LinkTitle.Text=IsOpen?"Liaison active, reste "+ActivityTracker.GetDurationText(Remaining):"Liaison coupée";
        LinkText.Text=IsOpen
            ?"Seuls les téléphones autorisés, connectés à ton réseau Tailscale, peuvent joindre ScipIA ("+Address+")."
            :"Active la liaison avant de partir. Elle se coupe seule après 6 heures, et peut être prolongée depuis le téléphone tant qu'elle est ouverte. Le moteur d'IA reste hors ligne.";
        ProblemText.Text=Shown;
        ProblemText.IsVisible=Shown!="";
        StartButton.IsVisible=!IsOpen;
        RenewButton.IsVisible=IsOpen;
        StopButton.IsVisible=IsOpen;

        TimeSpan CodeRemaining=Link.GetPairingRemaining();

        if(CodePanel.IsVisible&&CodeRemaining==TimeSpan.Zero)
            CodePanel.IsVisible=false;

        CodeTime.Text="Il ne sert qu'une fois. Encore "+ActivityTracker.GetDurationText(CodeRemaining)+".";
        SetDevicesShown();

    }
    // Refreshes the page every second.

    private async void SetNetworkChecked()
    {

        if(IsChecking||DateTime.UtcNow<NextCheck)
            return;

        IsChecking=true;

        try
        {

            // Slow on some computers, so it never runs on the thread of the window
            IPAddress? Found=await Task.Run(GetAddress);

            if(Found is null)
                Problem="Tailscale est déconnecté : le téléphone ne peut plus joindre ce PC.";
            else if(Address is null||!Found.Equals(Address)||Problem.StartsWith("Tailscale",StringComparison.Ordinal))
            {

                Link!.SetMoved(Found);
                Problem="";

            }

            Address=Found;

        }
        catch(Exception Error) when(Error is SocketException or System.Net.NetworkInformation.NetworkInformationException)
        {

            Problem="Tailscale répond mal, nouvel essai dans quelques secondes.";

        }

        NextCheck=DateTime.UtcNow.AddSeconds(NETWORK_CHECK_SECONDS);
        IsChecking=false;

    }
    // Watches Tailscale while the link is open, and listens again after a cut.

    //[Section Phones]

    private void SetDevicesShown()
    {

        List<(PairedDevice Device,bool IsConnected)> Devices=Link!.GetDevices();
        string Signature=AskedDevice;

        for(int Index=0;Index<Devices.Count;Index++)
            Signature+="|"+Devices[Index].Device.Id+Devices[Index].IsConnected;

        // Rebuilt only after a change, otherwise a click could be lost
        if(Signature==ShownDevices&&DeviceList.Children.Count>0)
            return;

        ShownDevices=Signature;
        DeviceList.Children.Clear();

        if(Devices.Count==0)
            DeviceList.Children.Add(new TextBlock { Text="Aucun téléphone pour le moment." });

        for(int Index=0;Index<Devices.Count;Index++)
            DeviceList.Children.Add(GetDeviceView(Devices[Index].Device,Devices[Index].IsConnected));

    }
    // Lists the phones.

    private Control GetDeviceView(PairedDevice Device,bool IsConnected)
    {

        bool IsAsked=AskedDevice==Device.Id;
        Grid Row=new Grid { ColumnDefinitions=new ColumnDefinitions("*,Auto") };
        StackPanel Texts=new StackPanel { Spacing=2,VerticalAlignment=VerticalAlignment.Center };
        Texts.Children.Add(new TextBlock { Text=IsAsked?"Révoquer "+Device.Name+" ?":Device.Name,FontWeight=FontWeight.SemiBold });
        string State=IsConnected?"Connecté":"Vu le "+Device.LastSeen.ToLocalTime().ToString("dd/MM/yyyy à HH:mm");
        TextBlock Detail=new TextBlock { Text=IsAsked?"Il est coupé tout de suite et ne pourra revenir qu'avec un nouveau code.":State };
        Detail.Classes.Add("Hint");
        Texts.Children.Add(Detail);

        StackPanel Buttons=new StackPanel { Orientation=Orientation.Horizontal,Spacing=10 };
        Button Revoke=new Button { Content=IsAsked?"Oui, révoquer":"Révoquer" };
        Revoke.Classes.Add(IsAsked?"Online":"Plain");
        Revoke.Click+=(Sender,Event)=>SetRevokeClicked(Device.Id,IsAsked);
        Buttons.Children.Add(Revoke);

        if(IsAsked)
        {

            Button Keep=new Button { Content="Garder" };
            Keep.Classes.Add("Plain");
            Keep.Click+=(Sender,Event)=>
            {

                AskedDevice="";
                SetRefreshed();

            };

            Buttons.Children.Add(Keep);

        }

        Grid.SetColumn(Buttons,1);
        Row.Children.Add(Texts);
        Row.Children.Add(Buttons);

        return new Border
        {

            Background=Brushes.White,
            BorderBrush=(IBrush)Application.Current!.FindResource("Line")!,
            BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(8),
            Padding=new Thickness(16,12),
            Child=Row

        };

    }
    // Shows a phone with its revocation, confirmed by a second click.

    private void SetRevokeClicked(string DeviceId,bool IsConfirmed)
    {

        if(IsConfirmed)
            Link!.SetRevoked(DeviceId);

        AskedDevice=IsConfirmed?"":DeviceId;
        SetRefreshed();

    }
    // Asks once, then revokes.

    //[Section Pairing]

    private void SetCodeShown()
    {

        // A click on this button also opens the link, otherwise the phone could not answer
        if(Link!.GetRemaining()==TimeSpan.Zero&&!SetStarted())
            return;

        PairingCode Code=Link.SetNewPairing(Address!.ToString());
        CodePicture.Data=GetPicture(Code.GetQrText());
        CodeText.Text="Adresse  "+Code.Address+"\nCode     "+Code.GetGroupedSecret();
        CodePanel.IsVisible=true;
        SetRefreshed();
        CodePanel.BringIntoView();

    }
    // Shows a new code, valid five minutes and once.

    private void SetCodeClosed()
    {

        Link!.SetPairingClosed();
        CodePanel.IsVisible=false;

    }
    // Forgets the code.

    public static Geometry GetPicture(string Text)
    {

        Dictionary<EncodeHintType,object> Options=new Dictionary<EncodeHintType,object>
        {

            [EncodeHintType.MARGIN]=0,
            [EncodeHintType.ERROR_CORRECTION]=ZXing.QrCode.Internal.ErrorCorrectionLevel.M

        };

        BitMatrix Matrix=new QRCodeWriter().encode(Text,BarcodeFormat.QR_CODE,0,0,Options);
        StreamGeometry Picture=new StreamGeometry();
        using StreamGeometryContext Pen=Picture.Open();

        for(int Row=0;Row<Matrix.Height;Row++)
        {

            for(int Column=0;Column<Matrix.Width;Column++)
            {

                if(!Matrix[Column,Row])
                    continue;

                int Start=Column;

                // Neighbours are drawn together, so no thin line appears between them
                for(;Column+1<Matrix.Width&&Matrix[Column+1,Row];)
                    Column++;

                Pen.BeginFigure(new Point(Start,Row),true);
                Pen.LineTo(new Point(Column+1,Row));
                Pen.LineTo(new Point(Column+1,Row+1.02));
                Pen.LineTo(new Point(Start,Row+1.02));
                Pen.EndFigure(true);

            }

        }

        return Picture;

    }
    // Draws a QR code.

}
