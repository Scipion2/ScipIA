// Drives the real window without a screen: clicks, typing, approvals, then saves pictures.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ScipIA.Api;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;
using ScipIA.Core.Network;
using ScipIA.Core.Platform;
using ScipIA.Core.Storage;
using ScipIA.Link;
using ScipIA.User.Desktop;
using ScipIA.User.Desktop.Views;

namespace ScipIA.User.Tests;

public class ScriptedEngine : IChatEngine
{

    private readonly Queue<string> Answers;

    public ModelProfile? Model { get; private set; }
    public int UnloadCount { get; private set; }
    public event Action<EngineActivity>? ActivityChanged;
    public bool IsDisposed { get; private set; }

    public ScriptedEngine(params string[] Answers)
    {

        this.Answers=new Queue<string>(Answers);

    }
    // Prepares the answers returned one after the other.

    public Task SetModelAsync(ModelProfile Profile,CancellationToken Cancellation)
    {

        Model=Profile;

        return Task.CompletedTask;

    }
    // Remembers the model chosen.

    public Task SetUnloadedAsync()
    {

        UnloadCount++;

        return Task.CompletedTask;

    }
    // Counts the restarts of the engine.

    public async Task<ChatResult> GetAnswerAsync(ChatRequest Request,Action<string>? TokenReceived,CancellationToken Cancellation)
    {

        // The review of the form is tested apart
        if(Request.Messages[^1].Content.Contains("does not respect some mandatory rules"))
            throw new InvalidOperationException("Relecture non preparee");

        string Answer=Answers.Dequeue();

        ActivityChanged?.Invoke(new EngineActivity { Stage=EngineStage.Thinking,Count=312,Speed=15.2,Piece="Je compare deux approches..." });

        // WAIT simulates a long answer, only a stop can end it
        if(Answer=="WAIT")
            await Task.Delay(Timeout.Infinite,Cancellation);

        await Task.Delay(20,Cancellation);
        ActivityChanged?.Invoke(new EngineActivity { Stage=EngineStage.Writing,Count=40,Speed=15.2,Piece=Answer });
        TokenReceived?.Invoke(Answer);

        return new ChatResult { Content=Answer,TokensPerSecond=3.2 };

    }
    // Returns the next prepared answer.

    public ValueTask DisposeAsync()
    {

        IsDisposed=true;

        return ValueTask.CompletedTask;

    }
    // Records the stop of the engine.

}

public static class Program
{

    private const string PLAN="{\"Summary\":\"Un programme qui salue.\",\"Blocks\":[{\"Name\":\"Greeting\",\"Purpose\":\"Prepare le texte\",\"DependsOn\":[],\"Files\":[{\"Path\":\"Greeting/Greeter.cs\",\"Purpose\":\"Greeter.GetText\"}]},{\"Name\":\"Main\",\"Purpose\":\"Affiche le texte\",\"DependsOn\":[\"Greeting\"],\"Files\":[{\"Path\":\"Program.cs\",\"Purpose\":\"Entry point\"}]}]}";
    private const string GREETER="```csharp\n// Builds the greeting text.\nusing System;\n\nnamespace Demo;\n\npublic static class Greeter\n{\n\n    public static string GetText()\n    {\n\n        return \"Bonjour\";\n\n    }\n    // Returns the greeting.\n\n}\n```";
    private const string ENTRY="```csharp\n// Program entry point.\nusing System;\nusing Demo;\n\nConsole.WriteLine(Greeter.GetText());\n```";
    private const string REPLY="Une interface décrit ce qu'une classe sait faire, sans dire comment. Voici un exemple :\n\n```csharp\npublic interface IShape\n{\n\n    // Surface in square meters\n    double GetArea();\n\n}\n```\n\nChaque forme fournit ensuite son propre calcul.";

    private const string WINDOW_PLAN="{\"Summary\":\"Un buzzer pour deux joueurs.\",\"Blocks\":[{\"Name\":\"Game\",\"Purpose\":\"Regles\",\"DependsOn\":[],\"Files\":[{\"Path\":\"Game/Round.cs\",\"Purpose\":\"Round.SetBuzzed\"}]},{\"Name\":\"Main\",\"Purpose\":\"Fenetre\",\"DependsOn\":[\"Game\"],\"Files\":[{\"Path\":\"Main/BuzzerView.cs\",\"Purpose\":\"BuzzerView\"},{\"Path\":\"MainWindow.cs\",\"Purpose\":\"MainWindow\"}]}]}";
    private const string CHANGE="{\"Summary\":\"Change le titre de la fenêtre.\",\"NeedsStyle\":false,\"Files\":[{\"Path\":\"MainWindow.cs\",\"Change\":\"New title\"}]}";
    private const string NEW_STYLE="{\"Summary\":\"Change les couleurs.\",\"NeedsStyle\":true,\"Files\":[]}";
    private const string STYLES="{\"Styles\":[{\"Name\":\"Plateau télé\",\"Description\":\"Bleu nuit et jaune vif.\",\"Background\":\"#14183A\",\"Surface\":\"#232A5C\",\"Text\":\"#FFFFFF\",\"MutedText\":\"#C5CBF0\",\"Accent\":\"#FFC928\",\"AccentText\":\"#FFFFFF\",\"Rounding\":14},{\"Name\":\"Couleur fausse\",\"Description\":\"\",\"Background\":\"red\",\"Surface\":\"#FFFFFF\",\"Text\":\"#000000\",\"MutedText\":\"#000000\",\"Accent\":\"#000000\",\"AccentText\":\"#000000\",\"Rounding\":0}]}";
    private const string ROUND="```csharp\n// Rules of one round.\nusing System;\n\nnamespace ProjetBuzzer;\n\npublic class Round\n{\n\n    public string Winner { get; private set; }=\"\";\n\n    public void SetBuzzed(string Player)\n    {\n\n        if(Winner==\"\")\n            Winner=Player;\n\n    }\n    // Keeps the first player only.\n\n}\n```";
    private const string VIEW="```csharp\n// Two buzzers and the name of the winner.\nusing System;\nusing Avalonia;\nusing Avalonia.Controls;\nusing Avalonia.Layout;\n\nnamespace ProjetBuzzer;\n\npublic class BuzzerView : UserControl\n{\n\n    private readonly Round Game=new Round();\n    private readonly TextBlock Result=AppStyle.GetSubtitle(\"Appuie le premier\");\n\n    public BuzzerView()\n    {\n\n        Grid Page=new Grid { RowDefinitions=new RowDefinitions(\"Auto,*,Auto\"),ColumnDefinitions=new ColumnDefinitions(\"*,*\"),Margin=new Thickness(AppStyle.PADDING),RowSpacing=AppStyle.SPACING,ColumnSpacing=AppStyle.SPACING };\n        TextBlock Title=AppStyle.GetTitle(\"Buzzer\");\n        Grid.SetColumnSpan(Title,2);\n        Page.Children.Add(Title);\n        Page.Children.Add(GetBuzzer(\"Alice\",0,true));\n        Page.Children.Add(GetBuzzer(\"Basile\",1,false));\n        Border Card=AppStyle.GetCard(Result);\n        Grid.SetRow(Card,2);\n        Grid.SetColumnSpan(Card,2);\n        Page.Children.Add(Card);\n        Content=Page;\n\n    }\n    // Places the controls.\n\n    private Button GetBuzzer(string Player,int Column,bool IsPrimary)\n    {\n\n        Button Buzzer=AppStyle.GetButton(Player,IsPrimary);\n        Buzzer.HorizontalAlignment=HorizontalAlignment.Stretch;\n        Buzzer.VerticalAlignment=VerticalAlignment.Stretch;\n        Buzzer.Click+=(Sender,Event)=>SetBuzzed(Player);\n        Grid.SetRow(Buzzer,1);\n        Grid.SetColumn(Buzzer,Column);\n\n        return Buzzer;\n\n    }\n    // Creates the buzzer of a player.\n\n    private void SetBuzzed(string Player)\n    {\n\n        Game.SetBuzzed(Player);\n        Result.Text=Game.Winner+\" a la main\";\n\n    }\n    // Shows the winner.\n\n}\n```";
    private const string WINDOW="```csharp\n// Main window.\nusing System;\nusing Avalonia.Controls;\nusing Avalonia.Threading;\n\nnamespace ProjetBuzzer;\n\npublic class MainWindow : Window\n{\n\n    public MainWindow()\n    {\n\n        Title=\"Buzzer\";\n        Width=640;\n        Height=420;\n        Content=new BuzzerView();\n        DispatcherTimer.RunOnce(Close,TimeSpan.FromSeconds(6));\n\n    }\n    // Assembles the view.\n\n}\n```";

    // Compiles, but stops as soon as it starts
    private const string BROKEN_WINDOW="```csharp\n// Main window.\nusing System;\nusing Avalonia.Controls;\n\nnamespace ProjetBuzzer;\n\npublic class MainWindow : Window\n{\n\n    public MainWindow()\n    {\n\n        string? Name=null;\n        Title=Name!.ToUpperInvariant();\n        Content=new BuzzerView();\n\n    }\n    // Assembles the view.\n\n}\n```";

    private static string PictureFolder="";

    public static int Main(string[] Arguments)
    {

        PictureFolder=Arguments.Length>0?Arguments[0]:Path.Combine(Path.GetTempPath(),"ScipIA_Pictures");
        Directory.CreateDirectory(PictureFolder);
        using HeadlessUnitTestSession Interface=HeadlessUnitTestSession.StartNew(typeof(TestApp));

        try
        {

            // Waited from the main thread, because the interface thread cannot wait for its own end
            Interface.Dispatch(SetWindowTestedAsync,CancellationToken.None).GetAwaiter().GetResult();
            Console.WriteLine("[OK] Interface complete");

            return 0;

        }
        catch(Exception Error)
        {

            Console.WriteLine("[ECHEC] "+Error);

            return 1;

        }

    }
    // Runs the scenario on the interface thread.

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

    private static async Task<bool> SetWindowTestedAsync()
    {

        await SetFirstStartTestedAsync();
        string Root=Path.Combine(Path.GetTempPath(),"ScipIA_User_"+Guid.NewGuid().ToString("N"));
        AppPaths Paths=new AppPaths(Root);
        File.WriteAllText(Path.Combine(Paths.Models,"gpt-oss-20b-MXFP4.gguf"),"");
        File.WriteAllText(Path.Combine(Paths.Models,"Qwen3.8-27B-Q4_K_M.gguf"),"");
        ScriptedEngine Engine=new ScriptedEngine(REPLY,"WAIT",PLAN,GREETER,ENTRY,REPLY,PLAN,GREETER.Replace("Demo","ProjetTelephone"),ENTRY.Replace("Demo","ProjetTelephone"),"WAIT",WINDOW_PLAN,STYLES,ROUND,VIEW,BROKEN_WINDOW,WINDOW,CHANGE,WINDOW.Replace("Title=\"Buzzer\"","Title=\"Grand buzzer\""),NEW_STYLE,STYLES);
        ScipiaSession Session=new ScipiaSession(Paths,new ModelCatalog(Paths),Engine);
        Session.Settings.ProjectModelId="puissant";
        Session.Computer=GetComputer(16,4);
        MainWindow Window=new MainWindow(Session) { Width=1440,Height=900 };
        Window.Show();
        await SetWaitedAsync(()=>Engine.Model is not null,"modele choisi au demarrage");
        SetChecked(Engine.Model!.Id=="puissant","Le meilleur modele installe est attendu");
        await SetPictureAsync(Window,"1-accueil");

        SetChecked(TrayIcon.GetIcons(Application.Current!)?.Count==1,"Icone pres de l'horloge non rattachee");

        // Every state must have its pictures, at every size
        string[] Names=["working","waiting","completed","failed"];

        for(int Index=0;Index<Names.Length;Index++)
        {

            SetChecked(Avalonia.Platform.AssetLoader.Exists(new Uri("avares://ScipIA.User.Desktop/Assets/Badges/tray-"+Names[Index]+".png")),"Icone absente : "+Names[Index]);

            for(int Size=16;Size<=32;Size+=Size==24?8:4)
                SetChecked(Avalonia.Platform.AssetLoader.Exists(new Uri("avares://ScipIA.User.Desktop/Assets/Badges/"+Names[Index]+"-"+Size+".png")),"Pastille absente : "+Names[Index]+Size);

        }

        SetChecked(ActivitySignal.GetName(new ActivitySnapshot { State=ActivityState.Working,IsSilent=true })=="failed","Silence non signale");

        ComboBox Models=GetNamed<ComboBox>(Window,"ModelBox");
        SetChecked(Models.Items.Count==2,"Un modele absent est proposable");
        Models.SelectedIndex=0;
        await SetWaitedAsync(()=>Engine.Model!.Id=="leger","changement de modele");

        await SetSentAsync(Window,"C'est quoi une interface en C# ?");
        await SetWaitedAsync(()=>GetButton(Window,"Copier") is not null,"reponse avec code");
        await SetPictureAsync(Window,"2-discussion");

        await SetSentAsync(Window,"Question longue");
        await SetWaitedAsync(()=>GetNamed<Button>(Window,"StopButton").IsVisible,"bouton Arreter");
        await Task.Delay(1300);
        SetChecked(Window.Title=="Au travail - ScipIA"&&GetNamed<TextBlock>(Window,"ActivityText").Text!.Contains("réflexion, 312 tokens"),"Travail en cours invisible : "+Window.Title);
        await SetPictureAsync(Window,"2b-au-travail");
        SetClicked(GetNamed<Button>(Window,"StopButton"));
        await SetWaitedAsync(()=>GetNamed<Button>(Window,"SendButton").IsVisible,"arret");
        SetChecked(GetNamed<TextBox>(Window,"InputBox").Text=="Question longue","La demande arretee est perdue");

        SetClicked(GetNamed<Button>(Window,"NetworkButton"));
        await SetPictureAsync(Window,"3-demande-internet");
        SetChecked(Session.Gate.GetRemaining()==TimeSpan.Zero,"Internet ouvert sans accord");
        SetClicked(GetNamed<Button>(Window,"OnlineButton"));
        SetChecked(Session.Gate.GetRemaining()>TimeSpan.FromMinutes(14),"Internet non ouvert apres accord");

        GetNamed<RadioButton>(Window,"BuildMode").IsChecked=true;
        GetNamed<TextBox>(Window,"NameBox").Text="démo";
        GetNamed<ComboBox>(Window,"LanguageBox").SelectedIndex=1;
        SetChecked(!GetNamed<ComboBox>(Window,"KindBox").IsEnabled&&GetNamed<ComboBox>(Window,"KindBox").SelectedIndex==1,"Fenetre proposee en C");
        GetNamed<ComboBox>(Window,"LanguageBox").SelectedIndex=0;
        await SetSentAsync(Window,"Un programme qui dit bonjour");
        await SetAnsweredAsync(Window,"Utiliser Qwen3.8 27B");
        await SetWaitedAsync(()=>GetButton(Window,"Autoriser ce lot") is not null,"premier lot");
        SetChecked(Engine.Model!.Id=="puissant","Modele puissant non applique");
        SetChecked(!Directory.Exists(Path.Combine(Paths.Projects,"Demo")),"Fichier ecrit avant l'accord");
        await Task.Delay(1300);
        SetChecked(Window.Title=="T'attend - ScipIA","Attente d'accord invisible : "+Window.Title);
        await SetPictureAsync(Window,"4-accord");
        await SetAnsweredAsync(Window,"Autoriser ce lot");
        await Task.Delay(300);
        await SetAnsweredAsync(Window,"Autoriser ce lot");
        await SetWaitedAsync(()=>GetNamed<Button>(Window,"SendButton").IsVisible,"fin du projet");
        SetChecked(File.Exists(Path.Combine(Paths.Projects,"Demo","bin","Debug","net10.0","Demo.dll")),"Projet non compile");
        SetChecked(GetNamed<ListBox>(Window,"FileList").Items.Count==2,"Fichiers absents de l'interface");
        SetChecked(GetNamed<ListBox>(Window,"ProjectList").Items.Count==1,"Projet absent de la liste");
        await Task.Delay(1300);
        SetChecked(Window.Title=="Terminé - ScipIA","Fin invisible : "+Window.Title);
        await SetPictureAsync(Window,"5-projet");

        SetClicked(GetNamed<Button>(Window,"SettingsButton"));
        await Task.Delay(300);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
        await SetWaitedAsync(()=>GetNamed<StackPanel>(Window,"DiagnosticList").Children.Count>5,"diagnostic");
        SetClicked(GetButton(Window,"Installer (13,2 Go)")??throw new InvalidOperationException("Bouton Installer absent"));
        await SetPictureAsync(Window,"6b-installation");
        SetChecked(GetNamed<Button>(Window,"InstallButton").IsEffectivelyVisible,"Accord non demande avant le telechargement");
        SetClicked(GetNamed<Button>(Window,"InstallCloseButton"));
        GetNamed<NumericUpDown>(Window,"FilesBox").Value=2;
        SetChecked(Session.Settings.MaxFilesPerBlock==2,"Reglage non enregistre");
        await SetPictureAsync(Window,"6-parametres");

        SetClicked(GetNamed<Button>(Window,"SettingsButton"));
        await SetPhoneTestedAsync(Window,Session,Paths,Engine);
        SetClicked(GetNamed<Button>(Window,"SettingsButton"));
        SetClicked(GetNamed<Button>(Window,"SettingsButton"));
        await SetApplicationTestedAsync(Window,Session,Paths);
        Window.Width=960;
        Window.Height=620;
        SetClicked(GetNamed<Button>(Window,"SettingsButton"));
        await SetPictureAsync(Window,"7-petite-fenetre");

        Window.Close();
        SetChecked(TrayIcon.GetIcons(Application.Current!) is null,"Icone pres de l'horloge conservee apres la fermeture");
        SetChecked(Engine.IsDisposed&&Session.Gate.GetRemaining()==TimeSpan.Zero,"Moteur ou reseau encore actif apres la fermeture");

        return true;

    }
    // Plays a whole visit: talk, stop, network, project, settings, closing.

    private static async Task SetPhoneTestedAsync(MainWindow Window,ScipiaSession Session,AppPaths Paths,ScriptedEngine Engine)
    {

        PhoneView Page=GetNamed<PhoneView>(Window,"Phone");
        Page.GetAddress=()=>null;
        Page.IsNetworkInstalled=()=>false;
        SetClicked(GetNamed<Button>(Window,"PhoneButton"));
        await SetPictureAsync(Window,"8-telephone");
        SetClicked(GetNamed<Button>(Window,"StartButton"));
        SetChecked(GetNamed<TextBlock>(Window,"ProblemText").Text!.Contains("Tailscale"),"Absence de Tailscale non expliquee");
        SetChecked(GetNamed<Button>(Window,"TailscaleButton").IsEffectivelyVisible&&GetNamed<Button>(Window,"TailscaleButton").Content as string=="Installer Tailscale","Tailscale non propose");
        await SetPictureAsync(Window,"8-telephone-sans-tailscale");

        Page.IsNetworkInstalled=()=>true;
        Page.GetAddress=()=>IPAddress.Loopback;
        Page.Port=0;
        SetClicked(GetNamed<Button>(Window,"AddButton"));
        await SetPictureAsync(Window,"9-telephone-code");
        SetChecked(GetNamed<Border>(Window,"CodePanel").IsVisible,"QR code absent");
        await SetPictureAsync(Window,"9-telephone-code");

        // The picture itself is read, as the camera of the phone would do
        PairingCode Code=PairingCode.GetCode(GetQrText(Path.Combine(PictureFolder,"9-telephone-code.png")))??throw new InvalidOperationException("QR code illisible a l'ecran");
        PairedComputer Computer=await Task.Run(()=>LinkClient.GetPairedAsync(Code,"Pixel de test",CancellationToken.None));
        using CancellationTokenSource Life=new CancellationTokenSource();
        LinkClient Phone=new LinkClient(Computer,"Pixel de test");
        Task Running=Task.Run(()=>Phone.SetConnectedAsync(Life.Token));
        Phone.SetViewing(true);
        await SetWaitedAsync(()=>Phone.State is not null&&Phone.Messages.Count>0,"etat sur le telephone");
        SetChecked(Phone.State!.Projects.Count==1&&Phone.State.Projects[0].DoneCount==2&&Phone.State.Projects[0].Files.Count==2,"Projet mal decrit");
        await SetPictureAsync(Window,"10-telephone-connecte");

        await Phone.GetReplyAsync(LinkCommand.SEND,("text","Et en C ?"),("mode","talk"));
        await SetWaitedAsync(()=>Phone.Messages[^1].Kind=="answer","reponse sur le telephone");

        // A whole project, driven and approved from the phone only
        await SetFailedAsync(()=>Phone.GetReplyAsync(LinkCommand.SEND,("text","x"),("mode","build"),("title","2048")),"Nom impossible accepte");
        await Phone.GetReplyAsync(LinkCommand.SEND,("text","Un programme qui dit bonjour"),("mode","build"),("title","Projet téléphone"),("language","C#"));
        await SetWaitedAsync(()=>Phone.State!.Question is not null,"premier lot sur le telephone");
        LinkQuestion First=Phone.State!.Question!;
        SetChecked(First.Detail.Contains("Greeting/Greeter.cs")&&First.AcceptText=="Autoriser ce lot"&&Phone.State.Signal=="waiting","Lot mal decrit : "+First.Detail);
        SetChecked(!Directory.Exists(Path.Combine(Paths.Projects,"ProjetTelephone")),"Fichier ecrit avant l'accord du telephone");
        await SetFailedAsync(()=>Phone.GetReplyAsync(LinkCommand.CLEAR),"Conversation effacee pendant un travail");
        await Phone.GetReplyAsync(LinkCommand.ANSWER,("id",First.Id.ToString()),("accepted","1"));
        await SetFailedAsync(()=>Phone.GetReplyAsync(LinkCommand.ANSWER,("id",First.Id.ToString()),("accepted","1")),"Deux reponses a la meme question");
        await SetWaitedAsync(()=>Phone.State!.Question is not null&&Phone.State.Question.Id!=First.Id,"second lot sur le telephone");
        await Phone.GetReplyAsync(LinkCommand.ANSWER,("id",Phone.State.Question!.Id.ToString()),("accepted","1"));
        await SetWaitedAsync(()=>Phone.State!.Signal=="completed"&&!Phone.State.IsBusy,"fin sur le telephone");
        SetChecked(File.Exists(Path.Combine(Paths.Projects,"ProjetTelephone","bin","Debug","net10.0","ProjetTelephone.dll")),"Projet du telephone non compile");
        LinkReply Text=await Phone.GetReplyAsync(LinkCommand.FILE,("project","ProjetTelephone"),("path","Program.cs"));
        SetChecked(Text.Text.Contains("Greeter.GetText"),"Code illisible du telephone");
        await SetFailedAsync(()=>Phone.GetReplyAsync(LinkCommand.FILE,("project","ProjetTelephone"),("path","../../Journaux/parametres.json")),"Fichier hors projet lisible");

        // Everything else a click can do
        await Phone.GetReplyAsync(LinkCommand.OFFLINE);
        SetChecked(Session.Gate.GetRemaining()==TimeSpan.Zero,"Internet non coupe");
        await Phone.GetReplyAsync(LinkCommand.ONLINE,("minutes","15"));
        SetChecked(Session.Gate.GetRemaining()>TimeSpan.FromMinutes(14),"Internet non ouvert");
        await Phone.GetReplyAsync(LinkCommand.SETTINGS,("blocks","1"),("files","4"),("corrections","12"));
        SetChecked(Session.Settings.MaxFilesPerBlock==4&&Session.Settings.MaxCorrections==12,"Reglages non appliques");
        SetChecked((await Phone.GetReplyAsync(LinkCommand.PARTS)).Parts!.Count>5,"Installation non decrite");
        await Phone.GetReplyAsync(LinkCommand.MODEL,("id","leger"));
        SetChecked(Engine.Model!.Id=="leger","Modele non change");
        await Phone.GetReplyAsync(LinkCommand.SEND,("text","Question longue"),("mode","talk"));
        await SetWaitedAsync(()=>Phone.State!.IsBusy,"travail vu du telephone");
        await Phone.GetReplyAsync(LinkCommand.STOP);
        await SetWaitedAsync(()=>!Phone.State!.IsBusy,"arret du telephone");
        await Phone.GetReplyAsync(LinkCommand.RENEW);

        // A lost phone: two clicks
        await SetAnsweredAsync(Window,"Révoquer");
        await SetPictureAsync(Window,"11-telephone-revocation");
        await SetAnsweredAsync(Window,"Oui, révoquer");
        await SetWaitedAsync(()=>Phone.Status==LinkStatus.Lost,"telephone revoque");
        Life.Cancel();
        await Running;
        SetClicked(GetNamed<Button>(Window,"StopButton",Page));
        SetChecked(GetNamed<TextBlock>(Window,"LinkTitle").Text=="Liaison coupée","Liaison encore active");

    }
    // Drives the computer with a real phone client: pairing, project, settings, revocation.

    private static async Task SetApplicationTestedAsync(MainWindow Window,ScipiaSession Session,AppPaths Paths)
    {

        string Folder=Path.Combine(Paths.Projects,"ProjetBuzzer");
        await Task.Delay(300);
        GetNamed<RadioButton>(Window,"BuildMode").IsChecked=true;
        GetNamed<ComboBox>(Window,"KindBox").SelectedIndex=0;
        GetNamed<TextBox>(Window,"NameBox").Text="Projet Buzzer";
        await SetSentAsync(Window,"Un buzzer pour deux joueurs");
        await SetAnsweredAsync(Window,"Garder gpt-oss-20b");

        // Three styles are always offered: one good, one refused and replaced, one missing
        await SetWaitedAsync(()=>GetButton(Window,"Choisir Plateau télé") is not null,"choix du style");
        SetChecked(GetButton(Window,"Choisir Clair et sobre") is not null&&GetButton(Window,"Choisir Couleur fausse") is null,"Styles mal completes");
        await Task.Delay(1200);
        SetChecked(Window.Title=="T'attend - ScipIA","Attente du style invisible");
        SetChecked(!Directory.Exists(Folder),"Fichier ecrit avant le choix du style");
        await SetPictureAsync(Window,"12-styles");
        await SetAnsweredAsync(Window,"Choisir Plateau télé");
        await SetAnsweredAsync(Window,"Autoriser ce lot");
        await Task.Delay(300);
        await SetAnsweredAsync(Window,"Autoriser ce lot");
        await SetWaitedAsync(()=>GetNamed<Button>(Window,"SendButton").IsVisible,"fin de l'application");
        ProjectState State=Session.GetProject("ProjetBuzzer")!;
        SetChecked(State.Status==BuildStatus.Completed,"Application non compilee : "+State.Report);
        SetChecked(File.ReadAllText(Path.Combine(Folder,"Socle","AppStyle.cs")).Contains("#FFC928")&&State.Style!.AccentText!="#FFFFFF","Style absent ou illisible");
        await SetPictureAsync(Window,"13-application");

        if(OperatingSystem.IsLinux()&&string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
        {

            Console.WriteLine("[IGNORE] Lancement de l'application : aucun ecran");
            return;

        }

        // Refused, then started: it stops on an error, which the agent corrects
        SetClicked(GetNamed<Button>(Window,"LaunchButton"));
        await SetAnsweredAsync(Window,"Annuler");
        SetChecked(Session.GetProgramPath(State) is not null,"Programme introuvable");
        await Task.Delay(300);
        SetClicked(GetNamed<Button>(Window,"LaunchButton"));
        await SetPictureAsync(Window,"14-lancement");
        await SetAnsweredAsync(Window,"Lancer",true);
        await SetWaitedAsync(()=>GetButton(Window,"Corriger") is not null,"erreur au lancement");
        await SetPictureAsync(Window,"15-correction");
        await SetAnsweredAsync(Window,"Corriger");
        await SetWaitedAsync(()=>GetNamed<Button>(Window,"SendButton").IsVisible&&File.ReadAllText(Path.Combine(Folder,"MainWindow.cs")).Contains("RunOnce"),"correction");
        SetChecked(Session.GetProject("ProjetBuzzer")!.Status==BuildStatus.Completed,"Correction non compilee");
        await Task.Delay(300);
        SetClicked(GetNamed<Button>(Window,"LaunchButton"));
        await SetAnsweredAsync(Window,"Lancer",true);
        await SetWaitedAsync(()=>GetNamed<StackPanel>(Window,"Messages").Children.OfType<SelectableTextBlock>().Any(Item=>Item.Text=="ProjetBuzzer est fermé."),"fermeture normale");
        await SetChangeTestedAsync(Window,Session,Folder);

    }
    // Creates an application with a window, chooses its style, starts it and corrects it.

    private static async Task SetChangeTestedAsync(MainWindow Window,ScipiaSession Session,string Folder)
    {

        await Task.Delay(300);
        SetClicked(GetNamed<Button>(Window,"ChangeButton"));
        SetChecked(GetNamed<RadioButton>(Window,"ChangeMode").IsChecked==true&&(GetNamed<ComboBox>(Window,"ChangeBox").SelectedItem as ComboBoxItem)?.Content as string=="ProjetBuzzer","Retouche mal preparee");
        await SetSentAsync(Window,"Change le titre");
        await SetPictureAsync(Window,"16-demande");
        await SetAnsweredAsync(Window,"Garder gpt-oss-20b");
        await SetPictureAsync(Window,"16-retouche");
        await SetAnsweredAsync(Window,"Autoriser ce lot");
        await SetWaitedAsync(()=>GetNamed<Button>(Window,"SendButton").IsVisible,"fin de la retouche");
        SetChecked(File.ReadAllText(Path.Combine(Folder,"MainWindow.cs")).Contains("Grand buzzer")&&GetNamed<Button>(Window,"UndoButton").IsVisible,"Retouche absente : "+Session.GetProject("ProjetBuzzer")!.Report);

        // Other colors: the three styles come back, no file of the model changes
        await SetSentAsync(Window,"Mets des couleurs claires");
        await SetAnsweredAsync(Window,"Garder gpt-oss-20b");
        await SetAnsweredAsync(Window,"Choisir Clair et sobre");
        await SetAnsweredAsync(Window,"Autoriser ce lot");
        await SetWaitedAsync(()=>GetNamed<Button>(Window,"SendButton").IsVisible,"fin du changement de style");
        SetChecked(File.ReadAllText(Path.Combine(Folder,"Socle","AppStyle.cs")).Contains("#2F62D0"),"Nouveau style absent");
        await SetPictureAsync(Window,"17-retouchee");

        // Undone twice, one step at a time
        await SetAnsweredAsync(Window,"Annuler la retouche");
        await SetAnsweredAsync(Window,"Annuler la retouche",true);
        await SetWaitedAsync(()=>GetNamed<Button>(Window,"SendButton").IsVisible&&File.ReadAllText(Path.Combine(Folder,"Socle","AppStyle.cs")).Contains("#FFC928"),"premiere annulation");
        await Task.Delay(300);
        await SetAnsweredAsync(Window,"Annuler la retouche");
        await SetAnsweredAsync(Window,"Annuler la retouche",true);
        await SetWaitedAsync(()=>GetNamed<Button>(Window,"SendButton").IsVisible&&!File.ReadAllText(Path.Combine(Folder,"MainWindow.cs")).Contains("Grand buzzer"),"seconde annulation");
        SetChecked(!GetNamed<Button>(Window,"UndoButton").IsVisible,"Annulation encore proposee");

    }
    // Changes a finished application, its style too, then comes back.

    private static string GetQrText(string PicturePath)
    {

        using SkiaSharp.SKBitmap Picture=SkiaSharp.SKBitmap.Decode(PicturePath);
        byte[] Pixels=new byte[Picture.Width*Picture.Height];

        for(int Index=0;Index<Pixels.Length;Index++)
            Pixels[Index]=Picture.GetPixel(Index%Picture.Width,Index/Picture.Width).Green;

        ZXing.BinaryBitmap Source=new ZXing.BinaryBitmap(new ZXing.Common.HybridBinarizer(new ZXing.PlanarYUVLuminanceSource(Pixels,Picture.Width,Picture.Height,0,0,Picture.Width,Picture.Height,false)));

        return new ZXing.QrCode.QRCodeReader().decode(Source,new Dictionary<ZXing.DecodeHintType,object> { [ZXing.DecodeHintType.TRY_HARDER]=true })?.Text??"";

    }
    // Reads the QR code of a picture.

    private static async Task SetFailedAsync(Func<Task> Attempt,string Message)
    {

        try
        {

            await Attempt();

        }
        catch(InvalidOperationException)
        {

            return;

        }

        throw new TimeoutException(Message);

    }
    // Fails when the computer does not refuse.

    //[Section Helpers]

    private static void SetChecked(bool IsTrue,string Message)
    {

        if(!IsTrue)
            throw new InvalidOperationException(Message);

    }
    // Fails when a condition is false.

    private static async Task SetWaitedAsync(Func<bool> Condition,string Name)
    {

        for(int Attempt=0;!Condition();Attempt++)
        {

            if(Attempt>1200)
                throw new TimeoutException("Attente trop longue : "+Name);

            await Task.Delay(50);

        }

    }
    // Waits up to one minute for a change on the screen.

    private static TControl GetNamed<TControl>(Window Window,string Name,Visual? Area=null) where TControl : Control
    {

        return (Area??Window).GetVisualDescendants().OfType<TControl>().First(Item=>Item.Name==Name);

    }
    // Finds a control by its name.

    private static Button? GetButton(Window Window,string Text)
    {

        return Window.GetVisualDescendants().OfType<Button>().FirstOrDefault(Item=>Item.Content as string==Text);

    }
    // Finds a button by its text.

    private static void SetClicked(Button Target)
    {

        SetChecked(Target.IsEffectivelyEnabled&&Target.IsEffectivelyVisible,"Bouton inutilisable : "+Target.Content);
        Target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    }
    // Clicks a button that a user could click.

    private static async Task SetAnsweredAsync(Window Window,string Text,bool IsInCard=false)
    {

        // The panel of the project also has a button named Lancer
        Button? GetTarget()=>IsInCard?GetNamed<StackPanel>(Window,"Messages").GetVisualDescendants().OfType<Button>().FirstOrDefault(Item=>Item.Content as string==Text):GetButton(Window,Text);
        await SetWaitedAsync(()=>GetTarget() is not null,Text);
        SetClicked(GetTarget()!);

    }
    // Waits for a card, then answers it.

    private static async Task SetSentAsync(Window Window,string Text)
    {

        GetNamed<TextBox>(Window,"InputBox").Text=Text;
        SetClicked(GetNamed<Button>(Window,"SendButton"));
        await Task.Delay(50);

    }
    // Types a request and sends it.

    private static async Task SetPictureAsync(Window Window,string Name)
    {

        await Task.Delay(400);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
        using WriteableBitmap? Picture=Window.CaptureRenderedFrame();
        Picture?.Save(Path.Combine(PictureFolder,Name+".png"),new PngBitmapEncoderOptions());

    }
    // Saves what the user would see.

}

public class TestApp
{

    public static AppBuilder BuildAvaloniaApp()
    {

        return AppBuilder.Configure<App>().UseSkia().UseHarfBuzz().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing=false });

    }
    // Prepares the interface without any screen.

}
