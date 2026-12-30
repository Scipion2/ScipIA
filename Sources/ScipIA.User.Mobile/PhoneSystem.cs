// What the interface needs from the phone, and the link shared with the background service.
using System;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Link;

namespace ScipIA.User.Mobile;

public interface IPhoneSystem
{

    // Name shown on the computer
    string DeviceName { get; }

    // Reads the paired computer, null before the pairing
    PairedComputer? GetComputer();

    // Saves the paired computer, or forgets it with null
    void SetComputer(PairedComputer? Computer);

    // Opens the camera and returns the text of a QR code, null when closed
    Task<string?> GetScannedAsync();

    // Keeps the link alive in the background and shows the notifications
    void SetServiceStarted();

    // Stops the background work
    void SetServiceStopped();

    // Asks for the code or the fingerprint of the phone
    Task<bool> IsUnlockedAsync();

    // Tells whether Android lets the link live when the screen is off
    bool IsBatteryFree();

    // Opens the question of Android about the battery
    void SetBatteryAsked();

    // Tells whether the Tailscale application is on the phone
    bool IsTailscaleInstalled();

    // Downloads the official application and lets Android install it, with the percentage received
    Task SetTailscaleInstalledAsync(Action<int> Progress);

    // Opens Tailscale, where the user connects the account
    void SetTailscaleOpened();

    // Opens the page of Tailscale in the store of the phone
    void SetStoreOpened();

    // Number of this application, compared with the one kept on the computer
    int VersionNumber { get; }

    // Where the new version is written before its installation
    string UpdatePath { get; }

    // Gives the new version to Android, which closes this one
    Task SetUpdateInstalledAsync();

}

public static class PhoneLink
{

    private static readonly object Lock=new object();
    private static CancellationTokenSource? Life;

    public static LinkClient? Client { get; private set; }

    // Raised from any thread
    public static event Action? Changed;

    public static LinkClient? SetStarted(IPhoneSystem Phone)
    {

        lock(Lock)
        {

            if(Client is not null)
                return Client;

            PairedComputer? Computer=Phone.GetComputer();

            if(Computer is null)
                return null;

            LinkClient NewClient=new LinkClient(Computer,Phone.DeviceName);
            NewClient.Changed+=()=>Changed?.Invoke();
            Life=new CancellationTokenSource();
            CancellationToken Token=Life.Token;
            Client=NewClient;
            _=Task.Run(()=>NewClient.SetConnectedAsync(Token));

            return NewClient;

        }

    }
    // Returns the running link, or starts it with the paired computer.

    public static void SetStopped()
    {

        lock(Lock)
        {

            Life?.Cancel();
            Life=null;
            Client=null;

        }

        Changed?.Invoke();

    }
    // Closes the link.

}
