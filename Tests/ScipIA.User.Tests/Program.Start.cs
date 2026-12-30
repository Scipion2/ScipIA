// Tests of the first launch and of the updates.

using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using ScipIA.Api;
using ScipIA.Core.Engine;
using ScipIA.Core.Network;
using ScipIA.Core.Platform;
using ScipIA.Core.Storage;
using ScipIA.User.Desktop.Views;

namespace ScipIA.User.Tests;

public static partial class Program
{

    private static Hardware GetComputer(int Memory,int Card)
    {

        return new Hardware { Memory=Memory*1073741824L,CardName="NVIDIA de test",CardMemory=Card*1073741824L,Graphics="cuda" };

    }
    // Describes the computer played by the test, in GB.

    private static Updater GetUpdater(AppPaths Paths)
    {

        // A small site plays GitHub
        byte[] Setup=RandomNumberGenerator.GetBytes(400000);
        ECDsa Author=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        string Text="{\"Version\":\"9.9.9\",\"Notes\":\"- Ouverture plus rapide\\n- Corrections\",\"Installer\":{\"FileName\":\"ScipIA-Installateur.exe\",\"Size\":"+Setup.Length+",\"Hash\":\""+Convert.ToHexString(SHA256.HashData(Setup))+"\"}}";
        string Signature=Convert.ToBase64String(Author.SignData(Encoding.UTF8.GetBytes(Text),HashAlgorithmName.SHA256,DSASignatureFormat.Rfc3279DerSequence));
        int Port=Random.Shared.Next(20000,40000);
        HttpListener Site=new HttpListener();
        Site.Prefixes.Add("http://127.0.0.1:"+Port+"/");
        Site.Start();

        _=Task.Run(async ()=>
        {

            for(;;)
            {

                HttpListenerContext Visitor=await Site.GetContextAsync();
                string Name=Visitor.Request.Url!.AbsolutePath;
                byte[] Content=Name.EndsWith(".json")?Encoding.UTF8.GetBytes(Text):Name.EndsWith(".sig")?Encoding.UTF8.GetBytes(Signature):Setup;
                Visitor.Response.ContentLength64=Content.Length;
                await Visitor.Response.OutputStream.WriteAsync(Content);
                Visitor.Response.Close();

            }

        });

        return new Updater(Paths,ScipiaSession.CurrentVersion) { BaseAddress="http://127.0.0.1:"+Port+"/",Key=Convert.ToBase64String(Author.ExportSubjectPublicKeyInfo()),IsAllowed=Address=>Address.Host=="127.0.0.1" };

    }
    // Publishes a version for the tests.

    private static async Task SetUpdateTestedAsync(bool IsNow)
    {

        AppPaths Paths=new AppPaths(Path.Combine(Path.GetTempPath(),"ScipIA_User_"+Guid.NewGuid().ToString("N")));
        ScipiaSession Session=new ScipiaSession(Paths,new ModelCatalog(Paths),new ScriptedEngine()) { Computer=GetComputer(16,8),Updates=GetUpdater(Paths) };
        string Started="";
        bool IsClosed=false;
        MainWindow Window=new MainWindow(Session) { Width=1440,Height=900,UpdateStarted=(Release,IsReopening)=>Started=Release.Version+IsReopening };
        Window.Closed+=(Sender,Event)=>IsClosed=true;
        Window.Show();
        await SetWaitedAsync(()=>GetNamed<Border>(Window,"UpdatePanel").IsVisible,"mise a jour proposee");
        await SetPictureAsync(Window,"0c-mise-a-jour");
        SetChecked(Session.Gate.GetRemaining()==TimeSpan.Zero,"La verification a ouvert l'acces de l'utilisateur");
        SetClicked(GetNamed<Button>(Window,IsNow?"UpdateNowButton":"UpdateLaterButton"));

        if(!IsNow)
        {

            await SetWaitedAsync(()=>Directory.GetFiles(Path.Combine(Paths.Logs),"ScipIA-9.9.9.exe",SearchOption.AllDirectories).Length==1,"telechargement en arriere-plan");
            await Task.Delay(500);
            SetChecked(!IsClosed&&Started==""&&!GetNamed<Border>(Window,"UpdatePanel").IsVisible,"Mise a jour lancee trop tot");
            Window.Close();

        }

        await SetWaitedAsync(()=>IsClosed,"fermeture");
        SetChecked(Started=="9.9.9"+IsNow,"Installateur mal lance : "+Started);

    }
    // Checks both answers to the question.

    private static async Task SetFirstStartTestedAsync()
    {

        await SetUpdateTestedAsync(true);
        await SetUpdateTestedAsync(false);

        // Another computer, just after the installation: nothing is there yet
        AppPaths Paths=new AppPaths(Path.Combine(Path.GetTempPath(),"ScipIA_User_"+Guid.NewGuid().ToString("N")));
        ScipiaSession Session=new ScipiaSession(Paths,new ModelCatalog(Paths),new ScriptedEngine()) { Computer=GetComputer(16,8) };
        MainWindow Window=new MainWindow(Session) { Width=1440,Height=900 };
        Window.Show();
        await SetWaitedAsync(()=>GetButton(Window,"Voir les modèles pour ce PC") is not null,"premier demarrage");
        await SetPictureAsync(Window,"0-premier-demarrage");
        SetClicked(GetButton(Window,"Voir les modèles pour ce PC")!);
        await Task.Delay(300);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
        await SetWaitedAsync(()=>GetNamed<StackPanel>(Window,"ModelList").Children.Count==2,"modeles conseilles");
        SetChecked(GetButton(Window,"Installer (13,2 Go)") is not null,"Conseil inattendu pour 16 Go et une carte de 8 Go");
        await SetPictureAsync(Window,"0b-modeles");
        SetClicked(GetButton(Window,"Installer (13,2 Go)")!);
        SetChecked(GetNamed<TextBlock>(Window,"InstallText").Text!.Contains("huggingface.co vers "+Paths.Models),"Destination fausse : "+GetNamed<TextBlock>(Window,"InstallText").Text);
        Window.Close();

    }
    // Checks what a new computer proposes.

}
