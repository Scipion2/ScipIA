// Installs and opens Tailscale on Windows, with the official setup program taken from Tailscale.

using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Network;

namespace ScipIA.Core.Platform;

public static class TailscaleSetup
{

    private const string SITE="pkgs.tailscale.com";

    // Not given with ScipIA, because its window is not open source. The hash is published next to the file
    public static readonly InstallFile SETUP=new InstallFile("https://"+SITE+"/stable/tailscale-setup-1.106.6.exe","tailscale-setup-1.106.6.exe",
        1105992,"91d41e542cf8869f071e3c7cc6d4b932fc7003d32d23e61a092cfcddea047045");

    private static string ProgramPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Tailscale","tailscale-ipn.exe");

    public static bool IsInstalled()
    {

        // Elsewhere the packages of the system do it
        return !OperatingSystem.IsWindows()||File.Exists(ProgramPath);

    }
    // Tells whether Tailscale is on this computer.

    public static async Task SetInstalledAsync(CancellationToken Cancellation)
    {

        string SetupPath=Path.Combine(Directory.CreateTempSubdirectory("ScipIA_").FullName,SETUP.FileName);

        // Opened by a click of the user, for this site only
        using(OnlineGate Door=new OnlineGate())
        using(Downloader Client=new Downloader(Door,Address=>Address.Scheme=="https"&&Address.Host==SITE))
        {

            Door.SetOnline(TimeSpan.FromMinutes(5));
            await Client.SetDownloadedAsync(SETUP,SetupPath,Step=>{},Cancellation);

        }

        // Windows shows its own question before giving the administrator rights
        using Process Setup=Process.Start(new ProcessStartInfo(SetupPath,"/passive /norestart") { UseShellExecute=true })??throw new IOException("L'installateur de Tailscale n'a pas démarré.");
        await Setup.WaitForExitAsync(Cancellation);
        Directory.Delete(Path.GetDirectoryName(SetupPath)!,true);

        if(!IsInstalled())
            throw new IOException("L'installation n'est pas allée au bout.");

    }
    // Downloads the setup program, checks it, then waits for its end.

    public static void SetOpened()
    {

        using Process? Program=Process.Start(new ProcessStartInfo(ProgramPath) { UseShellExecute=true });

    }
    // Opens Tailscale, where the user connects the account.

}
