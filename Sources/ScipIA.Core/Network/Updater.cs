// Finds, checks and installs the new versions of ScipIA published on GitHub.
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Storage;

namespace ScipIA.Core.Network;

public class UpdateFile
{

    public string FileName { get; set; }="";
    public long Size { get; set; }
    public string Hash { get; set; }="";

}

public class UpdateRelease
{

    public string Version { get; set; }="";
    public string Notes { get; set; }="";
    public UpdateFile Installer { get; set; }=new UpdateFile();

}

public class Updater
{

    public const string RELEASE_FILE="version.json";
    public const string SIGNATURE_FILE="version.sig";
    public const string REPOSITORY_FILE="depot.txt";

    // The private half stays with the author: without it, nobody can publish a version that ScipIA accepts
    public const string PUBLIC_KEY="MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEDRRqSQG37WkhmQAWrtt9nxxjaYNUZbZ+FtWz3SJ2W7E0kcSA42tGs9r43jQuGgK0KPFs0FC2CSVDChugPRFrfA==";

    private const long MAX_SIZE=2000000000;
    private static readonly TimeSpan CHECK_LIMIT=TimeSpan.FromSeconds(20);
    private static readonly Regex REPOSITORY=new Regex(@"^[A-Za-z0-9_-]{1,39}/[A-Za-z0-9._-]{1,100}$");
    private static readonly Regex FILE_NAME=new Regex(@"^[A-Za-z0-9_-]{1,60}\.exe$");

    private readonly AppPaths Paths;
    private readonly Version Current;

    // Replaced by the tests, which publish on this computer
    public string BaseAddress { get; set; }="";
    public string Key { get; set; }=PUBLIC_KEY;
    public Func<Uri,bool> IsAllowed { get; set; }=IsUpdateSite;

    public bool IsConfigured=>BaseAddress!="";

    public Updater(AppPaths Paths,Version Current)
    {

        this.Paths=Paths;
        this.Current=new Version(Current.Major,Current.Minor,Math.Max(0,Current.Build));
        string RepositoryPath=Path.Combine(Paths.Root,"App",REPOSITORY_FILE);
        string Repository=File.Exists(RepositoryPath)?File.ReadAllText(RepositoryPath).Trim():"";

        if(REPOSITORY.IsMatch(Repository))
            BaseAddress="https://github.com/"+Repository+"/releases/";

    }
    // Reads the address of the repository, kept in a file so that a fork only changes one line and the key.

    private static bool IsUpdateSite(Uri Address)
    {

        return Address.Scheme=="https"&&(Address.Host=="github.com"||Address.Host.EndsWith(".githubusercontent.com",StringComparison.Ordinal));

    }
    // Accepts only GitHub, over an encrypted connection.

    private string GetSetupPath(UpdateRelease Release)
    {

        return Path.Combine(Paths.Logs,"MiseAJour","ScipIA-"+Release.Version+".exe");

    }
    // Returns where the installer is saved.

    public async Task<UpdateRelease?> GetReleaseAsync(CancellationToken Cancellation)
    {

        if(!IsConfigured)
            return null;

        // This door is separate from the one of the user, only leads to GitHub and never serves the model
        using OnlineGate Door=new OnlineGate();
        Door.SetOnline(CHECK_LIMIT);
        using Downloader Client=new Downloader(Door,IsAllowed);
        string Text=await Client.GetTextAsync(BaseAddress+"latest/download/"+RELEASE_FILE,Cancellation);
        string Signature=await Client.GetTextAsync(BaseAddress+"latest/download/"+SIGNATURE_FILE,Cancellation);

        return GetChecked(Text,Signature);

    }
    // Asks which version is the last one. Returns null when this one is up to date.

    public UpdateRelease? GetChecked(string Text,string Signature)
    {

        using ECDsa Checker=ECDsa.Create();
        Checker.ImportSubjectPublicKeyInfo(Convert.FromBase64String(Key),out int Ignored);
        byte[] Seal=new byte[256];

        if(!Convert.TryFromBase64String(Signature.Trim(),Seal,out int Size)||!Checker.VerifyData(Encoding.UTF8.GetBytes(Text),Seal.AsSpan(0,Size),HashAlgorithmName.SHA256,DSASignatureFormat.Rfc3279DerSequence))
            throw new InvalidDataException("Mise à jour refusée : elle n'est pas signée par l'auteur de ScipIA.");

        UpdateRelease Release=JsonSerializer.Deserialize<UpdateRelease>(Text)??throw new InvalidDataException("Mise à jour illisible.");

        if(!Version.TryParse(Release.Version,out Version? Published)||Published.Build<0||Published.Revision>=0||!FILE_NAME.IsMatch(Release.Installer.FileName)||Release.Installer.Hash.Length!=64||Release.Installer.Size<=0||Release.Installer.Size>MAX_SIZE)
            throw new InvalidDataException("Mise à jour illisible.");

        // An old version, even signed, is never put back
        return Published>Current?Release:null;

    }
    // Reads the description of a version, only when its signature is right.

    public async Task SetDownloadedAsync(UpdateRelease Release,Action<InstallProgress> Progress,CancellationToken Cancellation)
    {

        string SetupPath=GetSetupPath(Release);
        string Folder=Path.GetDirectoryName(SetupPath)!;
        Directory.CreateDirectory(Folder);
        string[] Files=Directory.GetFiles(Folder);

        // Installers of the previous updates
        for(int Index=0;Index<Files.Length;Index++)
        {

            if(!Path.GetFileName(Files[Index]).StartsWith(Path.GetFileName(SetupPath),StringComparison.Ordinal))
                File.Delete(Files[Index]);

        }

        if(IsReady(Release))
            return;

        File.Delete(SetupPath);
        using OnlineGate Door=new OnlineGate();
        Door.SetOnline(OnlineGate.MAX_DURATION);
        using Downloader Client=new Downloader(Door,IsAllowed);
        await Client.SetDownloadedAsync(new InstallFile(BaseAddress+"download/v"+Release.Version+"/"+Release.Installer.FileName,Release.Installer.FileName,Release.Installer.Size,Release.Installer.Hash),SetupPath,Progress,Cancellation);

    }
    // Downloads the installer, or resumes it.

    public bool IsReady(UpdateRelease Release)
    {

        string SetupPath=GetSetupPath(Release);

        if(!File.Exists(SetupPath))
            return false;

        using FileStream Setup=File.OpenRead(SetupPath);

        return Setup.Length==Release.Installer.Size&&string.Equals(Convert.ToHexString(SHA256.HashData(Setup)),Release.Installer.Hash,StringComparison.OrdinalIgnoreCase);

    }
    // Checks the installer again, just before it is used.

    public string GetArguments(bool IsReopening)
    {

        // The folder must come last, without quotes, even with spaces
        return "/S /MAJ "+(IsReopening?"/OUVRIR ":"")+"/D="+Paths.Root.TrimEnd(Path.DirectorySeparatorChar);

    }
    // Prepares the silent update of this folder.

    public void SetInstallStarted(UpdateRelease Release,bool IsReopening)
    {

        if(!IsReady(Release))
            throw new InvalidDataException("La mise à jour n'est pas complète.");

        // The installer waits until ScipIA has closed
        using Process? Setup=Process.Start(new ProcessStartInfo(GetSetupPath(Release),GetArguments(IsReopening)) { UseShellExecute=false,WorkingDirectory=Path.GetTempPath() });

    }
    // Starts the installer. ScipIA must close right after.

}
