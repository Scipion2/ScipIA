// Downloads a file through the gate, resumes after a cut and checks its hash.

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace ScipIA.Core.Network;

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

        return Address.Scheme=="https"
            &&(Host=="huggingface.co"
                ||Host.EndsWith(".hf.co",StringComparison.Ordinal)
                ||Host.EndsWith(".huggingface.co",StringComparison.Ordinal)
                ||Host=="builds.dotnet.microsoft.com"
                ||Host=="github.com"
                ||Host=="api.github.com"
                ||Host.EndsWith(".githubusercontent.com",StringComparison.Ordinal));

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
