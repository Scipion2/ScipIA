// Downloads models and tools through the gate, resumes after a cut and checks every file.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Engine;
using ScipIA.Core.Platform;
using ScipIA.Core.Storage;

namespace ScipIA.Core.Network;

// The hash is a SHA-256 or a SHA-512, its length tells which one
public record InstallFile(string Address,string FileName,long Size,string Hash);

public record InstallProgress(string FileName,long Received,long Total);

public static class InstallCatalog
{

    public const string ENGINE_ID="moteur";
    public const long ENGINE_SIZE=900000000;
    public const long SMALL_ENGINE_SIZE=40000000;
    public const string DOTNET_ID="dotnet";
    public const string GCC_ID="gcc";

    public static readonly InstallFile DOTNET=new InstallFile("https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.405/dotnet-sdk-10.0.405-win-x64.zip","dotnet-sdk-10.0.405-win-x64.zip",303609984,"0f6f74b00a3a610520f722ae54ef00fdd5039df797eae23f42ed705a0d7d156759ca4aedbf888f5039d60d75e9a547e330e03e3f73a567a06c519fb09237c282");
    public static readonly InstallFile GCC=new InstallFile("https://github.com/brechtsanders/winlibs_mingw/releases/download/16.1.0posix-14.0.0-ucrt-r3/winlibs-x86_64-posix-seh-gcc-16.1.0-mingw-w64ucrt-14.0.0-r3.zip","winlibs-x86_64-posix-seh-gcc-16.1.0-mingw-w64ucrt-14.0.0-r3.zip",272687771,"4273565109cd8ab8ecef1b0dc2a56fd7f5c7ee0885840a1c011b9325160ec0c3");

    // Fixed version, so everybody installs the engine that was chosen for ScipIA
    private const string ENGINE_TAG="b11785";
    private const string ENGINE_API="https://api.github.com/repos/ggml-org/llama.cpp/releases/tags/"+ENGINE_TAG;

    public static async Task<List<InstallFile>> GetEngineFilesAsync(Downloader Source,CancellationToken Cancellation)
    {

        return GetEngineFiles(await Source.GetTextAsync(ENGINE_API,Cancellation),HardwareReader.GetGraphics());

    }
    // Asks GitHub for the archives of the engine and their hashes.

    public static List<InstallFile> GetEngineFiles(string Release,string Graphics)
    {

        // CUDA 12.4 covers old and recent NVIDIA cards, the second archive holds its libraries
        string[] Names=Graphics=="cuda"?["llama-"+ENGINE_TAG+"-bin-win-cuda-12.4-x64.zip","cudart-llama-bin-win-cuda-12.4-x64.zip"]:["llama-"+ENGINE_TAG+"-bin-win-"+Graphics+"-x64.zip"];
        List<InstallFile> Files=new List<InstallFile>();
        JsonArray Assets=JsonNode.Parse(Release)?["assets"] as JsonArray??new JsonArray();

        for(int NameIndex=0;NameIndex<Names.Length;NameIndex++)
        {

            for(int Index=0;Index<Assets.Count;Index++)
            {

                string Digest=Assets[Index]?["digest"]?.GetValue<string>()??"";

                if(Assets[Index]?["name"]?.GetValue<string>()==Names[NameIndex]&&Digest.StartsWith("sha256:",StringComparison.Ordinal))
                    Files.Add(new InstallFile(Assets[Index]!["browser_download_url"]!.GetValue<string>(),Names[NameIndex],Assets[Index]!["size"]!.GetValue<long>(),Digest.Substring(7)));

            }

        }

        if(Files.Count!=Names.Length)
            throw new InvalidOperationException("GitHub ne propose plus la version "+ENGINE_TAG+" de llama.cpp.");

        return Files;

    }
    // Reads the archives in the description of a release.

}

public class Downloader : IDisposable
{

    private const int MAX_ATTEMPTS=6;
    private const int MAX_REDIRECTIONS=5;
    private static readonly TimeSpan SILENCE_LIMIT=TimeSpan.FromSeconds(60);

    private readonly OnlineGate Gate;
    private readonly Func<Uri,bool> IsAllowed;
    private readonly HttpClient Client;

    // Time before a new attempt after a network failure
    public TimeSpan RetryDelay { get; set; }=TimeSpan.FromSeconds(5);

    public Downloader(OnlineGate Gate,Func<Uri,bool>? IsAllowed=null)
    {

        this.Gate=Gate;
        this.IsAllowed=IsAllowed??IsOfficial;

        // Redirections are followed by hand, to check every address
        Client=new HttpClient(new SocketsHttpHandler { AllowAutoRedirect=false,ConnectTimeout=TimeSpan.FromSeconds(30) }) { Timeout=Timeout.InfiniteTimeSpan };
        Client.DefaultRequestHeaders.UserAgent.ParseAdd("ScipIA/"+typeof(Downloader).Assembly.GetName().Version!.ToString(3));

    }
    // Prepares a client bound to the gate and to a list of allowed sites.

    public static bool IsOfficial(Uri Address)
    {

        string Host=Address.Host;

        return Address.Scheme=="https"&&(Host=="huggingface.co"||Host.EndsWith(".hf.co",StringComparison.Ordinal)||Host.EndsWith(".huggingface.co",StringComparison.Ordinal)||Host=="builds.dotnet.microsoft.com"||Host=="github.com"||Host=="api.github.com"||Host.EndsWith(".githubusercontent.com",StringComparison.Ordinal));

    }
    // Accepts only Hugging Face, GitHub and Microsoft for .NET, over an encrypted connection.

    private async Task<HttpResponseMessage> GetResponseAsync(string Address,long Start,CancellationToken Cancellation)
    {

        Uri Current=new Uri(Address);

        for(int Index=0;Index<MAX_REDIRECTIONS;Index++)
        {

            if(!IsAllowed(Current))
                throw new UnauthorizedAccessException("Site refusé : "+Current.Host);

            using HttpRequestMessage Request=new HttpRequestMessage(HttpMethod.Get,Current);

            if(Start>0)
                Request.Headers.Range=new RangeHeaderValue(Start,null);

            HttpResponseMessage Response=await Client.SendAsync(Request,HttpCompletionOption.ResponseHeadersRead,Cancellation);
            int Code=(int)Response.StatusCode;

            if(Code<300||Code>=400||Response.Headers.Location is null)
                return Response;

            Current=new Uri(Current,Response.Headers.Location);
            Response.Dispose();

        }

        throw new HttpRequestException("Trop de redirections.");

    }
    // Opens an address, checking the site at each redirection.

    public async Task<string> GetTextAsync(string Address,CancellationToken Cancellation)
    {

        using CancellationTokenSource Linked=CancellationTokenSource.CreateLinkedTokenSource(Cancellation,Gate.GetSessionToken());
        using HttpResponseMessage Response=await GetResponseAsync(Address,0,Linked.Token);
        Response.EnsureSuccessStatusCode();

        return await Response.Content.ReadAsStringAsync(Linked.Token);

    }
    // Reads a short text.

    public async Task SetDownloadedAsync(InstallFile Source,string TargetPath,Action<InstallProgress> Progress,CancellationToken Cancellation)
    {

        if(File.Exists(TargetPath))
            return;

        using CancellationTokenSource Linked=CancellationTokenSource.CreateLinkedTokenSource(Cancellation,Gate.GetSessionToken());
        string PartialPath=TargetPath+".partiel";
        SetSpaceChecked(Source,PartialPath);

        for(int Attempt=1;GetLength(PartialPath)<Source.Size;Attempt++)
        {

            long Before=GetLength(PartialPath);

            try
            {

                await SetPartContinuedAsync(Source,PartialPath,Progress,Linked.Token);

            }
            catch(Exception Error) when(!Linked.IsCancellationRequested&&Error is HttpRequestException or IOException or TimeoutException)
            {

                // Progress resets the count: a slow line may be cut many times on a large file
                if(GetLength(PartialPath)>Before)
                    Attempt=0;

                if(Attempt>=MAX_ATTEMPTS)
                    throw;

                await Task.Delay(RetryDelay,Linked.Token);

            }

        }

        Progress(new InstallProgress(Source.FileName,Source.Size,Source.Size));
        string Hash;

        // The check is local, so it does not depend on the online time
        await using(FileStream Partial=File.OpenRead(PartialPath))
            Hash=Convert.ToHexString(Source.Hash.Length==128?await SHA512.HashDataAsync(Partial,Cancellation):await SHA256.HashDataAsync(Partial,Cancellation));

        if(!string.Equals(Hash,Source.Hash,StringComparison.OrdinalIgnoreCase))
        {

            File.Delete(PartialPath);
            throw new InvalidDataException("Fichier refusé, son empreinte n'est pas celle annoncée : "+Source.FileName);

        }

        File.Move(PartialPath,TargetPath);

    }
    // Downloads or resumes a file, then keeps it only if its hash is right.

    private async Task SetPartContinuedAsync(InstallFile Source,string PartialPath,Action<InstallProgress> Progress,CancellationToken Cancellation)
    {

        long Start=GetLength(PartialPath);
        using HttpResponseMessage Response=await GetResponseAsync(Source.Address,Start,Cancellation);
        Response.EnsureSuccessStatusCode();

        // A server that ignores the position sends the whole file again
        bool IsResumed=Response.StatusCode==HttpStatusCode.PartialContent;
        long Received=IsResumed?Start:0;
        await using FileStream Target=new FileStream(PartialPath,IsResumed?FileMode.Append:FileMode.Create,FileAccess.Write);
        await using Stream Content=await Response.Content.ReadAsStreamAsync(Cancellation);
        using CancellationTokenSource Silence=CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        byte[] Buffer=new byte[1048576];
        DateTime LastProgress=DateTime.MinValue;

        for(;;)
        {

            int Count;
            Silence.CancelAfter(SILENCE_LIMIT);

            try
            {

                Count=await Content.ReadAsync(Buffer,Silence.Token);

            }
            catch(OperationCanceledException) when(!Cancellation.IsCancellationRequested)
            {

                throw new TimeoutException("Le site ne répond plus.");

            }

            if(Count==0)
                break;

            await Target.WriteAsync(Buffer.AsMemory(0,Count),Cancellation);
            Received+=Count;

            if(Received>Source.Size)
                throw new InvalidDataException("Fichier plus gros que prévu : "+Source.FileName);

            if(DateTime.UtcNow-LastProgress>TimeSpan.FromMilliseconds(500))
            {

                LastProgress=DateTime.UtcNow;
                Progress(new InstallProgress(Source.FileName,Received,Source.Size));

            }

        }

        if(Received<Source.Size)
            throw new IOException("Téléchargement interrompu.");

    }
    // Continues a partial file from its current length.

    private static long GetLength(string FilePath)
    {

        return File.Exists(FilePath)?new FileInfo(FilePath).Length:0;

    }
    // Returns the size of a file, zero when it does not exist.

    private static void SetSpaceChecked(InstallFile Source,string PartialPath)
    {

        // A partial file larger than expected cannot be resumed
        if(GetLength(PartialPath)>Source.Size)
            File.Delete(PartialPath);

        long Needed=Source.Size-GetLength(PartialPath)+2000000000;
        long Free=new DriveInfo(Path.GetDirectoryName(Path.GetFullPath(PartialPath))!).AvailableFreeSpace;

        if(Free<Needed)
            throw new IOException("Espace insuffisant : il faut "+(Needed/1e9).ToString("F0")+" Go libres, il en reste "+(Free/1e9).ToString("F0")+".");

    }
    // Refuses to start when the disk is too full.

    public void Dispose()
    {

        Client.Dispose();

    }
    // Closes the connections.

}

public class Installer
{

    private readonly AppPaths Paths;
    private readonly OnlineGate Gate;

    public Installer(AppPaths Paths,OnlineGate Gate)
    {

        this.Paths=Paths;
        this.Gate=Gate;

    }
    // Keeps the folders and the gate.

    public async Task SetModelInstalledAsync(string ProfileId,Action<InstallProgress> Progress,CancellationToken Cancellation)
    {

        InstallFile Source=ModelAdvisor.GetOffer(ProfileId)?.Source??throw new ArgumentException("Aucun téléchargement connu pour "+ProfileId);
        using SleepBlocker Awake=new SleepBlocker();
        using Downloader Client=new Downloader(Gate);
        await Client.SetDownloadedAsync(Source,Path.Combine(Paths.Models,Source.FileName),Progress,Cancellation);

    }
    // Installs a model in the Modeles folder.

    public async Task SetEngineInstalledAsync(Action<InstallProgress> Progress,CancellationToken Cancellation)
    {

        using SleepBlocker Awake=new SleepBlocker();
        using Downloader Client=new Downloader(Gate);
        List<InstallFile> Files=await InstallCatalog.GetEngineFilesAsync(Client,Cancellation);
        List<string> Archives=new List<string>();

        for(int Index=0;Index<Files.Count;Index++)
        {

            string ArchivePath=Path.Combine(Paths.Tools,Files[Index].FileName);
            await Client.SetDownloadedAsync(Files[Index],ArchivePath,Progress,Cancellation);
            Archives.Add(ArchivePath);

        }

        await Task.Run(()=>SetArchivesExtracted(Archives,Path.Combine(Paths.Tools,"llama")),Cancellation);

    }
    // Installs llama.cpp, with the CUDA libraries for an NVIDIA card, in the Outils folder.

    public async Task SetToolInstalledAsync(InstallFile Source,string FolderName,Action<InstallProgress> Progress,CancellationToken Cancellation)
    {

        using SleepBlocker Awake=new SleepBlocker();
        using Downloader Client=new Downloader(Gate);
        string ArchivePath=Path.Combine(Paths.Tools,Source.FileName);
        await Client.SetDownloadedAsync(Source,ArchivePath,Progress,Cancellation);
        await Task.Run(()=>SetToolExtracted(ArchivePath,Path.Combine(Paths.Tools,FolderName)),Cancellation);

    }
    // Installs a tool made of one archive.

    public static void SetToolExtracted(string ArchivePath,string TargetFolder)
    {

        string PartialFolder=TargetFolder+".partiel";

        if(Directory.Exists(PartialFolder))
            Directory.Delete(PartialFolder,true);

        // Renamed at the end only: a cut never leaves a tool that looks ready
        ZipFile.ExtractToDirectory(ArchivePath,PartialFolder);

        if(Directory.Exists(TargetFolder))
            Directory.Delete(TargetFolder,true);

        Directory.Move(PartialFolder,TargetFolder);
        File.Delete(ArchivePath);

    }
    // Extracts a checked archive into its own folder, then removes it.

    public static void SetArchivesExtracted(List<string> Archives,string TargetFolder)
    {

        // Libraries first and program last: a partial extraction is never taken for a ready engine
        for(int Index=Archives.Count-1;Index>=0;Index--)
            ZipFile.ExtractToDirectory(Archives[Index],TargetFolder,true);

        for(int Index=0;Index<Archives.Count;Index++)
            File.Delete(Archives[Index]);

    }
    // Extracts checked archives into one folder, then removes them.

}
