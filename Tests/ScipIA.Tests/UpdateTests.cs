// Tests of the updates: signature, versions, download and arguments of the installer.

using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Network;
using ScipIA.Core.Storage;

namespace ScipIA.Tests;

public static class UpdateTests
{

    private static void SetChecked(bool IsTrue,string Message)
    {

        if(!IsTrue)
            throw new InvalidOperationException(Message);

    }
    // Fails the test when a condition is false.

    private static AppPaths GetPaths()
    {

        return new AppPaths(Directory.CreateTempSubdirectory("ScipIA_Update_").FullName);

    }
    // Returns fresh folders.

    private static string GetText(string Version,byte[] Setup,string FileName="ScipIA-Installateur.exe")
    {

        return "{\"Version\":\""+Version+"\",\"Notes\":\"Plus rapide, é\",\"Installer\":{\"FileName\":\""+FileName+"\",\"Size\":"+Setup.Length+",\"Hash\":\""+Convert.ToHexString(SHA256.HashData(Setup))+"\"}}";

    }
    // Describes a version.

    private static string GetSignature(ECDsa Author,string Text)
    {

        return Convert.ToBase64String(Author.SignData(Encoding.UTF8.GetBytes(Text),HashAlgorithmName.SHA256,DSASignatureFormat.Rfc3279DerSequence));

    }
    // Signs as openssl does.

    private static void SetRefused(Updater Target,string Text,string Signature,string Message)
    {

        try
        {

            Target.GetChecked(Text,Signature);

        }
        catch(InvalidDataException)
        {

            return;

        }

        throw new InvalidOperationException(Message);

    }
    // Checks that a version is refused.

    public static Task SetSignatureTestedAsync()
    {

        using ECDsa Author=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using ECDsa Thief=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Updater Target=new Updater(GetPaths(),new Version(0,9,0,0)) { Key=Convert.ToBase64String(Author.ExportSubjectPublicKeyInfo()) };
        byte[] Setup=[1,2,3];
        string Text=GetText("0.9.1",Setup);
        string Signature=GetSignature(Author,Text);

        SetChecked(Target.GetChecked(Text,Signature)?.Version=="0.9.1","Bonne version refusee");
        SetRefused(Target,Text,GetSignature(Thief,Text),"Signature d'un autre acceptee");
        SetRefused(Target,Text.Replace("0.9.1","0.9.2"),Signature,"Texte modifie accepte");
        SetRefused(Target,Text,"","Version sans signature acceptee");
        SetRefused(Target,Text,"pas du base64 !","Signature illisible acceptee");

        // Signed, but not newer
        string[] Old=["0.9.0","0.8.9"];

        for(int Index=0;Index<Old.Length;Index++)
        {

            string Previous=GetText(Old[Index],Setup);
            SetChecked(Target.GetChecked(Previous,GetSignature(Author,Previous)) is null,"Ancienne version proposee : "+Old[Index]);

        }

        string Ten=GetText("0.10.0",Setup);
        SetChecked(Target.GetChecked(Ten,GetSignature(Author,Ten)) is not null,"0.10 crue plus ancienne que 0.9");
        string Path=GetText("0.9.1",Setup,"../ScipIA.exe");
        SetRefused(Target,Path,GetSignature(Author,Path),"Chemin dangereux accepte");

        // The key written in ScipIA must be readable
        using ECDsa Real=ECDsa.Create();
        Real.ImportSubjectPublicKeyInfo(Convert.FromBase64String(Updater.PUBLIC_KEY),out int Ignored);

        return Task.CompletedTask;

    }
    // Checks that only the author can publish, and only newer versions.

    public static async Task SetReleaseTestedAsync()
    {

        AppPaths Paths=GetPaths();
        SetChecked(!new Updater(Paths,new Version(0,9,0)).IsConfigured,"Adresse inventee");
        Directory.CreateDirectory(Path.Combine(Paths.Root,"App"));
        File.WriteAllText(Path.Combine(Paths.Root,"App","depot.txt"),"moi/ScipIA\n");
        Updater Target=new Updater(Paths,new Version(0,9,0));
        SetChecked(Target.BaseAddress=="https://github.com/moi/ScipIA/releases/","Adresse mal lue");
        SetChecked(!Target.IsAllowed(new Uri("https://github.com.evil.fr/x"))&&!Target.IsAllowed(new Uri("http://github.com/x"))&&Target.IsAllowed(new Uri("https://release-assets.githubusercontent.com/x")),"Sites mal verifies");
        File.WriteAllText(Path.Combine(Paths.Root,"App","depot.txt"),"../../evil");
        SetChecked(!new Updater(Paths,new Version(0,9,0)).IsConfigured,"Adresse douteuse acceptee");

        // A small site plays GitHub
        byte[] Setup=new byte[300000];
        Random.Shared.NextBytes(Setup);
        using ECDsa Author=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        string Text=GetText("0.9.1",Setup);
        using TcpListener Site=new TcpListener(IPAddress.Loopback,0);
        Site.Start();
        int Port=((IPEndPoint)Site.LocalEndpoint).Port;
        using CancellationTokenSource End=new CancellationTokenSource();
        Task Life=SetSiteRunningAsync(Site,Request=>Request.Contains("version.json")?Encoding.UTF8.GetBytes(Text):Request.Contains("version.sig")?Encoding.UTF8.GetBytes(GetSignature(Author,Text)):Request.Contains("/download/v0.9.1/ScipIA-Installateur.exe")?Setup:[],End.Token);
        Target=new Updater(Paths,new Version(0,9,0,0)) { BaseAddress="http://127.0.0.1:"+Port+"/",Key=Convert.ToBase64String(Author.ExportSubjectPublicKeyInfo()),IsAllowed=Address=>Address.Host=="127.0.0.1" };
        UpdateRelease Release=await Target.GetReleaseAsync(CancellationToken.None)??throw new InvalidOperationException("Version non trouvee");
        SetChecked(Release.Notes=="Plus rapide, é"&&!Target.IsReady(Release),"Version mal lue");
        await Target.SetDownloadedAsync(Release,Step=>{},CancellationToken.None);
        SetChecked(Target.IsReady(Release),"Installateur non garde");

        // Changed on the disk after the download
        string SetupPath=Path.Combine(Paths.Logs,"MiseAJour","ScipIA-0.9.1.exe");
        File.AppendAllText(SetupPath,"x");
        SetChecked(!Target.IsReady(Release),"Installateur modifie accepte");
        await Target.SetDownloadedAsync(Release,Step=>{},CancellationToken.None);
        SetChecked(Target.IsReady(Release),"Installateur modifie non remplace");
        SetChecked(Target.GetArguments(true)=="/S /MAJ /OUVRIR /D="+Paths.Root&&!Target.GetArguments(false).Contains("OUVRIR"),"Arguments faux : "+Target.GetArguments(true));
        End.Cancel();
        Site.Stop();

    }
    // Plays the whole search and download.

    private static async Task SetSiteRunningAsync(TcpListener Site,Func<string,byte[]> GetContent,CancellationToken Cancellation)
    {

        try
        {

            for(;;)
            {

                using TcpClient Visitor=await Site.AcceptTcpClientAsync(Cancellation);
                NetworkStream Line=Visitor.GetStream();
                byte[] Buffer=new byte[8192];
                int Count=await Line.ReadAsync(Buffer,Cancellation);
                byte[] Content=GetContent(Encoding.ASCII.GetString(Buffer,0,Count).Split('\n')[0]);
                await Line.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 "+(Content.Length==0?"404 Not Found":"200 OK")+"\r\nContent-Length: "+Content.Length+"\r\nConnection: close\r\n\r\n"),Cancellation);
                await Line.WriteAsync(Content,Cancellation);

            }

        }
        catch(Exception Error) when(Error is OperationCanceledException or SocketException or ObjectDisposedException)
        {

            // End of the test

        }

    }
    // Answers one visitor after the other.

}
