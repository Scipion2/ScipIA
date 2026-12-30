// Part of the phone interface that installs Tailscale and pairs with the computer.

using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using ScipIA.Link;

namespace ScipIA.User.Mobile;

public partial class MainView
{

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

}
