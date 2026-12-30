// Phone played by a script.

using System;
using System.IO;
using System.Threading.Tasks;
using ScipIA.Link;
using ScipIA.User.Mobile;

namespace ScipIA.Phone.Tests;

public class ScriptedPhone : IPhoneSystem
{

    private PairedComputer? Computer;

    public string? ScannedText { get; set; }
    public bool IsOwner { get; set; }
    public int ServiceCount { get; private set; }
    public string DeviceName=>"Pixel de test";

    public PairedComputer? GetComputer()
    {

        return Computer;

    }
    // Returns the computer kept in memory.

    public void SetComputer(PairedComputer? Computer)
    {

        this.Computer=Computer;

    }
    // Keeps the computer in memory.

    public Task<string?> GetScannedAsync()
    {

        return Task.FromResult(ScannedText);

    }
    // Returns the prepared code.

    public void SetServiceStarted()
    {

        ServiceCount++;

    }
    // Counts the starts.

    public void SetServiceStopped()
    {

        ServiceCount=0;

    }
    // Records the stop.

    public Task<bool> IsUnlockedAsync()
    {

        return Task.FromResult(IsOwner);

    }
    // Accepts or refuses the owner.

    public bool IsBatteryFree()
    {

        return false;

    }
    // Shows the card about the battery.

    public void SetBatteryAsked()
    {
    }
    // Nothing to open.

    public bool HasTailscale { get; set; }
    public bool IsRefused { get; set; }

    public bool IsTailscaleInstalled()
    {

        return HasTailscale;

    }
    // Tells what the test has prepared.

    public async Task SetTailscaleInstalledAsync(Action<int> Progress)
    {

        Progress(40);
        await Task.Delay(300);

        if(IsRefused)
            throw new IOException("Installation annulée.");

        Progress(100);
        HasTailscale=true;

    }
    // Plays an installation, accepted or refused.

    public void SetTailscaleOpened()
    {
    }
    // Nothing to open.

    public void SetStoreOpened()
    {
    }
    // Nothing to open.

    public int VersionNumber=>900;
    public string UpdatePath { get; }=Path.Combine(Path.GetTempPath(),"ScipIA_"+Guid.NewGuid().ToString("N")+".apk");
    public byte[]? Installed { get; private set; }

    public Task SetUpdateInstalledAsync()
    {

        Installed=File.ReadAllBytes(UpdatePath);

        return Task.CompletedTask;

    }
    // Keeps what Android would have received.

}
