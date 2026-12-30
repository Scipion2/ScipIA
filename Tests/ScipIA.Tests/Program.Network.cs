// Tests of the gate and of the downloads.

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Network;
using ScipIA.Core.Storage;

namespace ScipIA.Tests;

public static partial class Program
{

    //[Section Network]

    private static async Task SetGateTestedAsync()
    {

        using OnlineGate Gate=new OnlineGate();
        SetChecked(Gate.GetRemaining()==TimeSpan.Zero,"Ouvert au demarrage");
        SetRefused<ArgumentOutOfRangeException>(()=>Gate.SetOnline(TimeSpan.FromHours(2)),"Duree trop longue acceptee");
        Gate.SetOnline(TimeSpan.FromMilliseconds(300));
        CancellationToken Session=Gate.GetSessionToken();
        await Task.Delay(700);
        SetChecked(Session.IsCancellationRequested,"Acces toujours ouvert");
        SetRefused<InvalidOperationException>(()=>Gate.GetSessionToken(),"Acces encore donne");

    }
    // Checks the automatic cut.

    //[Section Installation]

    private static Task SetOfficialTestedAsync()
    {

        string[] Refused=["http://huggingface.co/a","https://huggingface.co.evil.com/a","https://evilhf.co/a","https://github.com.evil.com/a","https://example.com/a"];

        for(int Index=0;Index<Refused.Length;Index++)
            SetChecked(!Downloader.IsOfficial(new Uri(Refused[Index])),"Site accepte : "+Refused[Index]);

        SetChecked(Downloader.IsOfficial(new Uri("https://us.aws.cdn.hf.co/a"))&&Downloader.IsOfficial(new Uri("https://github.com/a")),"Site officiel refuse");

        return Task.CompletedTask;

    }
    // Checks look-alike addresses.

    private static async Task SetFileServedAsync(HttpListener Listener,byte[] Content,int CutCount,List<string> Ranges)
    {

        for(int Index=0;Index<=CutCount;Index++)
        {

            HttpListenerContext Context=await Listener.GetContextAsync();
            string Range=Context.Request.Headers["Range"]??"";
            Ranges.Add(Range);
            int Start=Range==""?0:int.Parse(Range.Replace("bytes=","").TrimEnd('-'));
            Context.Response.StatusCode=Range==""?200:206;

            // Each cut sends a third of the file, then drops the connection
            Context.Response.ContentLength64=Content.Length-Start;
            int Count=Index<CutCount?Content.Length/3:Content.Length-Start;
            await Context.Response.OutputStream.WriteAsync(Content.AsMemory(Start,Count));
            await Context.Response.OutputStream.FlushAsync();

            if(Index<CutCount)
            {

                await Task.Delay(300);
                Context.Response.Abort();

            }
            else
                Context.Response.Close();

        }

    }
    // Serves a file and cuts the connection the given number of times.

    private static async Task<List<string>> GetDownloadRangesAsync(string TargetPath,byte[] Served,string Hash,int CutCount)
    {

        using HttpListener Listener=new HttpListener();
        string Address="http://127.0.0.1:"+(20000+Random.Shared.Next(20000))+"/";
        Listener.Prefixes.Add(Address);
        Listener.Start();
        List<string> Ranges=new List<string>();
        Task Server=SetFileServedAsync(Listener,Served,CutCount,Ranges);
        using OnlineGate Gate=new OnlineGate();
        Gate.SetOnline(TimeSpan.FromMinutes(1));
        using Downloader Client=new Downloader(Gate,Site=>Site.Host=="127.0.0.1") { RetryDelay=TimeSpan.FromMilliseconds(50) };
        await Client.SetDownloadedAsync(new InstallFile(Address+"file","file",Served.Length,Hash),TargetPath,Step=>{},CancellationToken.None);
        await Server;

        return Ranges;

    }
    // Downloads from a local server and returns the positions requested.

    private static async Task SetDownloadTestedAsync()
    {

        byte[] Content=new byte[3000000];
        Random.Shared.NextBytes(Content);
        string TargetPath=Path.Combine(GetPaths().Models,"file.gguf");
        List<string> Ranges=await GetDownloadRangesAsync(TargetPath,Content,Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Content)),2);
        SetChecked(Ranges.Count==3&&Ranges[1]!=""&&Ranges[2]!="","Pas de reprise : "+string.Join(",",Ranges));
        SetChecked(File.ReadAllBytes(TargetPath).AsSpan().SequenceEqual(Content)&&!File.Exists(TargetPath+".partiel"),"Fichier incorrect");

    }
    // Cuts the connection twice, the file must still be complete.

    private static async Task SetTamperedTestedAsync()
    {

        string TargetPath=Path.Combine(GetPaths().Models,"file.gguf");

        try
        {

            await GetDownloadRangesAsync(TargetPath,new byte[1000],new string('0',64),0);

        }
        catch(InvalidDataException)
        {

            SetChecked(!File.Exists(TargetPath)&&!File.Exists(TargetPath+".partiel"),"Fichier refuse mais conserve");
            return;

        }

        throw new InvalidOperationException("Fichier modifie accepte");

    }
    // Checks that a wrong hash removes the file.

    private static async Task SetOfflineDownloadTestedAsync()
    {

        AppPaths Paths=GetPaths();
        using OnlineGate Gate=new OnlineGate();

        try
        {

            await new Installer(Paths,Gate).SetModelInstalledAsync("leger",Step=>{},CancellationToken.None);

        }
        catch(InvalidOperationException)
        {

            SetChecked(Directory.GetFiles(Paths.Models).Length==0,"Fichier cree hors ligne");
            return;

        }

        throw new InvalidOperationException("Telechargement parti hors ligne");

    }
    // Checks that nothing is downloaded without the agreement of the user.

    private static Task SetEngineFilesTestedAsync()
    {

        string Release="{\"assets\":[{\"name\":\"llama-b11785-bin-win-cuda-12.4-x64.zip\",\"digest\":\"sha256:aa\",\"size\":5,\"browser_download_url\":\"https://github.com/a\"},{\"name\":\"cudart-llama-bin-win-cuda-12.4-x64.zip\",\"digest\":\"sha256:bb\",\"size\":6,\"browser_download_url\":\"https://github.com/b\"}]}";
        List<InstallFile> Files=InstallCatalog.GetEngineFiles(Release,"cuda");
        SetChecked(Files.Count==2&&Files[0].Hash=="aa"&&Files[1].Size==6,"Archives mal lues");
        SetRefused<InvalidOperationException>(()=>InstallCatalog.GetEngineFiles(Release.Replace("sha256:bb",""),"cuda"),"Archive sans empreinte acceptee");

        AppPaths Paths=GetPaths();
        List<string> Archives=new List<string>();

        for(int Index=0;Index<2;Index++)
        {

            string Source=Path.Combine(Paths.Root,"Source"+Index);
            Directory.CreateDirectory(Source);
            File.WriteAllText(Path.Combine(Source,Index==0?"llama-server.exe":"library.dll"),"x");
            Archives.Add(Path.Combine(Paths.Tools,Index+".zip"));
            System.IO.Compression.ZipFile.CreateFromDirectory(Source,Archives[Index]);

        }

        Installer.SetArchivesExtracted(Archives,Path.Combine(Paths.Tools,"llama"));
        SetChecked(File.Exists(Path.Combine(Paths.Tools,"llama","llama-server.exe"))&&File.Exists(Path.Combine(Paths.Tools,"llama","library.dll"))&&!File.Exists(Archives[0]),"Extraction incorrecte");

        return Task.CompletedTask;

    }
    // Checks the choice of the archives and their extraction.

}
