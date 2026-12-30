// Drives the interface of the phone without a phone, linked to a computer that plays a role.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using ScipIA.Link;
using ScipIA.User.Mobile;

namespace ScipIA.Phone.Tests;

public class ScriptedDesk : ILinkDesk
{

    public LinkState State { get; set; }=new LinkState();
    public List<LinkMessage> Messages { get; }=new List<LinkMessage>();
    public List<LinkCommand> Commands { get; }=new List<LinkCommand>();
    public byte[] Update { get; }=RandomNumberGenerator.GetBytes(1000000);
    public bool IsDamaged { get; set; }

    public Task<LinkState> GetStateAsync()
    {

        return Task.FromResult(State);

    }
    // Returns the prepared state.

    public Task<List<LinkMessage>> GetMessagesAsync()
    {

        return Task.FromResult(new List<LinkMessage>(Messages));

    }
    // Returns the prepared conversation.

    public Task<LinkReply> GetReplyAsync(LinkCommand Command)
    {

        Commands.Add(Command);

        if(Command.Name==LinkCommand.MODEL)
            throw new InvalidOperationException("ScipIA travaille déjà.");

        if(Command.Name==LinkCommand.FILE)
            return Task.FromResult(new LinkReply { Text="// Round of the game.\nusing System;\n\nnamespace ProjetBuzzer;\n\npublic class Round\n{\n\n    public int Number { get; set; }\n\n}" });

        if(Command.Name==LinkCommand.UPDATE)
        {

            int Position=int.Parse(Command.GetValue("position"));

            return Task.FromResult(new LinkReply { Text=Convert.ToBase64String(Update[Position..Math.Min(Update.Length,Position+393216)]),FileSize=Update.Length,FileHash=IsDamaged?new string('0',64):Convert.ToHexString(SHA256.HashData(Update)) });

        }

        if(Command.Name==LinkCommand.PARTS)
            return Task.FromResult(new LinkReply { Parts=[new LinkPart { Name="Compilateur C",Detail="absent" },new LinkPart { Name="Modèle Qwen3.8 27B",Detail="absent",InstallId="puissant",SizeText="17,7 Go" }] });

        return Task.FromResult(new LinkReply { Text="Fait." });

    }
    // Records the command and answers.

}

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

public static class Program
{

    private static string PictureFolder="";

    public static int Main(string[] Arguments)
    {

        PictureFolder=Arguments.Length>0?Arguments[0]:Path.Combine(Path.GetTempPath(),"ScipIA_Phone");
        Directory.CreateDirectory(PictureFolder);
        using HeadlessUnitTestSession Interface=HeadlessUnitTestSession.StartNew(typeof(TestApp));

        try
        {

            SetNoticesTested();
            SetCameraTested();
            SetDownloadTestedAsync().GetAwaiter().GetResult();
            SetChecked(MainView.GetCovered(850,850,300)==300&&MainView.GetCovered(850,550,300)==0&&MainView.GetCovered(850,850,0)==0,"Clavier mal evite");
            Interface.Dispatch(SetVisitTestedAsync,CancellationToken.None).GetAwaiter().GetResult();
            Console.WriteLine("[OK] Application du telephone complete");

            return 0;

        }
        catch(Exception Error)
        {

            Console.WriteLine("[ECHEC] "+Error);

            return 1;

        }

    }
    // Runs the tests of the phone.

    private class ScriptedSite : HttpMessageHandler
    {

        public byte[] Content { get; set; }=[];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage Request,CancellationToken Cancellation)
        {

            return Task.FromResult(new HttpResponseMessage { Content=new ByteArrayContent(Content) });

        }
        // Answers with the prepared file.

    }
    // Replaces the site of Tailscale.

    private static async Task SetDownloadTestedAsync()
    {

        byte[] Right=new byte[400000];
        Random.Shared.NextBytes(Right);
        byte[] Wrong=(byte[])Right.Clone();
        Wrong[300000]^=1;
        PackageDownload Package=new PackageDownload("https://example.org/a.apk",Right.Length,Convert.ToHexString(SHA256.HashData(Right)));
        string Target=Path.Combine(PictureFolder,"a.apk");
        int Last=0;
        await Package.SetSavedAsync(new HttpClient(new ScriptedSite { Content=Right }),Target,Percent=>Last=Percent,CancellationToken.None);
        SetChecked(Last==100&&File.ReadAllBytes(Target).AsSpan().SequenceEqual(Right),"Telechargement incomplet");
        byte[][] Refused=[Wrong,Right[..200000],[..Right,1]];

        for(int Index=0;Index<Refused.Length;Index++)
        {

            try
            {

                await Package.SetSavedAsync(new HttpClient(new ScriptedSite { Content=Refused[Index] }),Target,Percent=>{},CancellationToken.None);

            }
            catch(IOException)
            {

                SetChecked(!File.Exists(Target),"Fichier refuse conserve");
                continue;

            }

            SetChecked(false,"Fichier modifie accepte : "+Index);

        }

    }
    // Checks that only the exact file of Tailscale is kept.

    private static LinkState GetState(string Signal,string Name,long Count)
    {

        LinkState State=new LinkState { Signal=Signal,StateName=Name,Task="Écriture de Game/Round.cs",Detail=Signal=="working"?"écriture, 412 tokens, 16,9 tokens/s":"",ElapsedSeconds=75,ChangeCount=Count,IsBusy=Signal is "working" or "waiting",ModelId="rapide",LinkSeconds=20000,IsBlockModeEnabled=true,MaxFilesPerBlock=3,MaxCorrections=10,MessageCount=1 };
        State.Models.Add(new LinkModel { Id="leger",Name="gpt-oss-20b",IsInstalled=true });
        State.Models.Add(new LinkModel { Id="rapide",Name="Qwen3.6 35B-A3B",IsInstalled=true });
        State.Models.Add(new LinkModel { Id="puissant",Name="Qwen3.8 27B" });
        State.Projects.Add(new LinkProject { Name="PremierTest",Status="bloqué",DoneCount=3,BlockCount=4,Files=["InputParser/InputParser.cs"] });
        State.Projects.Add(new LinkProject { Name="ProjetBuzzer",Status="en cours",DoneCount=1,BlockCount=4,Files=["Game/Round.cs"] });

        return State;

    }
    // Prepares a realistic state.

    private static LinkState GetWaitingState(long Id)
    {

        LinkState State=GetState("waiting","T'attend",Id);
        State.Question=new LinkQuestion { Id=Id,Title="Bloc Players : 2 fichiers",Text="Les corrections de ces fichiers sont comprises dans l'accord.",Detail="D:\\ScipIA\\Projets\\ProjetBuzzer\n  Écrire   Players/Player.cs\n  Écrire   Players/PlayerList.cs\n  Lancer   dotnet build ProjetBuzzer.csproj",AcceptText="Autoriser ce lot",RefuseText="Refuser" };

        return State;

    }
    // Prepares a question.

    private static void SetNoticesTested()
    {

        NoticeMaker Maker=new NoticeMaker();
        SetChecked(Maker.GetNotice(GetState("completed","Terminé",4)) is null,"Ancienne fin annoncee a la connexion");
        SetChecked(Maker.GetNotice(GetState("working","Au travail",5)) is null,"Simple travail annonce");
        SetChecked(Maker.GetNotice(GetWaitingState(6))?.Title=="ScipIA t'attend"&&Maker.GetNotice(GetWaitingState(6)) is null,"Question annoncee zero ou deux fois");
        SetChecked(Maker.GetNotice(GetWaitingState(7)) is not null,"Question suivante oubliee");
        SetChecked(Maker.GetNotice(GetState("completed","Terminé",8))?.Title=="ScipIA a terminé","Fin oubliee");
        SetChecked(Maker.GetNotice(GetState("failed","Bloqué",9))?.Title=="ScipIA : bloqué","Blocage oublie");
        LinkState Ending=GetState("working","Au travail",10);
        Ending.LinkSeconds=1500;
        SetChecked(Maker.GetNotice(Ending)!.Title.Contains("25 min")&&Maker.GetNotice(Ending) is null,"Fin de liaison mal annoncee");
        SetChecked(new NoticeMaker().GetNotice(GetWaitingState(6)) is not null,"Question deja posee oubliee a la connexion");

    }
    // Checks what makes the phone ring.

    private static void SetCameraTested()
    {

        string Text=new PairingCode("100.101.102.103",47615,PairingCode.GetNewSecret()).GetQrText();
        ZXing.Common.BitMatrix Code=new ZXing.QrCode.QRCodeWriter().encode(Text,ZXing.BarcodeFormat.QR_CODE,0,0);
        const int WIDTH=1280;
        const int HEIGHT=720;
        Random Noise=new Random(6);

        // The phone sees a small, turned, grey and grainy code in the middle of a picture
        for(int Angle=0;Angle<360;Angle+=33)
        {

            bool IsRead=false;

            // The hand moves a little between two pictures, one readable picture is enough
            for(int Attempt=0;Attempt<5&&!IsRead;Attempt++)
                IsRead=QrReader.GetText(GetCameraPicture(Code,Angle+Attempt,Noise,WIDTH,HEIGHT),WIDTH,HEIGHT)==Text;

            SetChecked(IsRead,"QR code illisible a "+Angle+" degres");

        }

        SetChecked(QrReader.GetText(new byte[WIDTH*HEIGHT*3/2],WIDTH,HEIGHT) is null,"Code vu dans une image vide");

    }
    // Reads the code as a camera would see it.

    private static byte[] GetCameraPicture(ZXing.Common.BitMatrix Code,double Angle,Random Noise,int Width,int Height)
    {

        byte[] Picture=new byte[Width*Height*3/2];
        double Cosine=Math.Cos(Angle*Math.PI/180)/8.5;
        double Sine=Math.Sin(Angle*Math.PI/180)/8.5;

        for(int Index=0;Index<Width*Height;Index++)
        {

            double X=Index%Width-600;
            double Y=Index/Width-350;
            int Column=(int)Math.Floor(X*Cosine+Y*Sine+Code.Width/2.0);
            int Row=(int)Math.Floor(Y*Cosine-X*Sine+Code.Height/2.0);
            bool IsBlack=Column>=0&&Row>=0&&Column<Code.Width&&Row<Code.Height&&Code[Column,Row];
            Picture[Index]=(byte)((IsBlack?60:190)+Noise.Next(-25,25));

        }

        return Picture;

    }
    // Draws a turned, grey and grainy code in the middle of a picture.

    private static async Task<bool> SetVisitTestedAsync()
    {

        ScriptedDesk Desk=new ScriptedDesk { State=GetState("working","Au travail",1) };
        Desk.Messages.Add(new LinkMessage { Kind="user",Text="Un buzzer multijoueur en console",Time="18:02" });
        Desk.Messages.Add(new LinkMessage { Kind="notice",Text="Préparation du plan.",Time="18:02" });
        Desk.Messages.Add(new LinkMessage { Kind="answer",Text="Plan de ProjetBuzzer\nUne partie de buzzer en console.\n\n1. Game : règles du jeu\n    Game/Round.cs\n\n2. Main : lancement\n    Program.cs",Time="18:04" });
        using LinkServer Server=new LinkServer(Path.Combine(Directory.CreateTempSubdirectory("ScipIA_Phone_").FullName,"telephones.dat"),Desk);
        Server.SetStarted(IPAddress.Loopback,0);

        ScriptedPhone Phone=new ScriptedPhone();
        MainView View=new MainView(Phone);
        Window Screen=new Window { Width=412,Height=870,Content=View };
        Screen.Show();
        await View.SetUnlockedAsync();
        SetChecked(View.IsLocked&&!GetNamed<Grid>(Screen,"HomePanel").IsVisible,"Ouvert sans le proprietaire");
        await SetPictureAsync(Screen,"t1-verrou");
        Phone.IsOwner=true;
        await SetClickedAsync(Screen,"UnlockButton");
        await SetPictureAsync(Screen,"t2-appairage");

        Phone.ScannedText="https://example.com";
        // Tailscale: refused once, then installed without leaving the application
        SetChecked(GetNamed<Button>(Screen,"NetworkButton").IsEffectivelyVisible&&!GetNamed<Button>(Screen,"NetworkOpenButton").IsEffectivelyVisible,"Tailscale non propose");
        await SetPictureAsync(Screen,"t0-tailscale");
        Phone.IsRefused=true;
        await SetClickedAsync(Screen,"NetworkButton");
        await SetWaitedAsync(()=>GetNamed<TextBlock>(Screen,"NetworkProblem").IsVisible&&GetNamed<Button>(Screen,"NetworkButton").IsEnabled,"refus de Tailscale");
        Phone.IsRefused=false;
        await SetClickedAsync(Screen,"NetworkButton");
        await SetWaitedAsync(()=>GetNamed<Button>(Screen,"NetworkOpenButton").IsEffectivelyVisible,"Tailscale installe");

        await SetClickedAsync(Screen,"ScanButton");
        SetChecked(GetNamed<TextBlock>(Screen,"PairText").Text!.Contains("pas celui"),"QR code etranger accepte");
        Phone.ScannedText=Server.SetNewPairing("127.0.0.1").GetQrText();
        await SetClickedAsync(Screen,"ScanButton");
        await SetWaitedAsync(()=>GetNamed<TextBlock>(Screen,"StateName").Text=="Au travail","etat du PC");
        SetChecked(Phone.ServiceCount==1,"Service non demarre");
        await SetPictureAsync(Screen,"t3-suivi");

        // A question, answered once
        // New version on the computer: damaged once, then received whole
        LinkState Newer=GetState("ready","Prêt",50);
        Newer.PhoneVersion=901;
        Newer.VersionText="0.9.1";
        Desk.State=Newer;
        await SetWaitedAsync(()=>GetNamed<Border>(Screen,"UpdatePanel").IsVisible,"mise a jour proposee");
        await SetPictureAsync(Screen,"t14-mise-a-jour");
        Desk.IsDamaged=true;
        await SetClickedAsync(Screen,"UpdateNowButton");
        await SetWaitedAsync(()=>GetNamed<TextBlock>(Screen,"UpdateProblem").IsVisible,"fichier abime");
        SetChecked(Phone.Installed is null,"Fichier abime installe");
        Desk.IsDamaged=false;
        await SetClickedAsync(Screen,"UpdateNowButton");
        await SetWaitedAsync(()=>Phone.Installed is not null,"mise a jour recue");
        SetChecked(Phone.Installed!.AsSpan().SequenceEqual(Desk.Update),"Mise a jour differente");
        await SetWaitedAsync(()=>GetNamed<Button>(Screen,"UpdateLaterButton").IsEnabled,"fin de la mise a jour");
        await SetClickedAsync(Screen,"UpdateLaterButton");
        await Task.Delay(1500);
        SetChecked(!GetNamed<Border>(Screen,"UpdatePanel").IsVisible,"Question reposee apres un refus");

        Desk.State=GetWaitingState(2);
        await SetWaitedAsync(()=>GetNamed<Border>(Screen,"QuestionCard").IsVisible,"question");
        await SetPictureAsync(Screen,"t4-accord");
        await SetClickedAsync(Screen,"AcceptButton");
        await SetWaitedAsync(()=>Desk.Commands.Exists(Item=>Item.Name==LinkCommand.ANSWER&&Item.GetValue("id")=="2"&&Item.GetValue("accepted")=="1"),"reponse");
        await SetWaitedAsync(()=>!GetNamed<Border>(Screen,"QuestionCard").IsVisible,"question cachee");
        Desk.State=GetWaitingState(3);
        await SetWaitedAsync(()=>GetNamed<Border>(Screen,"QuestionCard").IsVisible,"question suivante");
        await SetClickedAsync(Screen,"RefuseButton");
        await SetWaitedAsync(()=>Desk.Commands.Exists(Item=>Item.Name==LinkCommand.ANSWER&&Item.GetValue("id")=="3"&&Item.GetValue("accepted")=="0"),"refus");

        // Three styles, a wish, then a choice
        LinkState Choosing=GetWaitingState(20);
        Choosing.Question!.Title="Quel style pour ProjetBuzzer ?";
        Choosing.Question.Detail="";
        Choosing.Question.RefuseText="Proposer d'autres styles";
        Choosing.Question.Choices=[new LinkChoice { Name="Plateau télé",Description="Bleu nuit et jaune vif.",Background="#14183A",Surface="#232A5C",Text="#FFFFFF",MutedText="#C5CBF0",Accent="#FFC928",AccentText="#101418",Rounding=14 },new LinkChoice { Name="Clair",Description="Fond clair.",Background="#F4F6FA",Surface="#FFFFFF",Text="#161B26",MutedText="#525C70",Accent="oops",AccentText="#FFFFFF" }];
        Desk.State=Choosing;
        await SetWaitedAsync(()=>GetNamed<StackPanel>(Screen,"ChoiceList").IsEffectivelyVisible,"styles");
        SetChecked(!GetNamed<Button>(Screen,"AcceptButton").IsVisible,"Bouton oui visible pour un choix");
        GetNamed<TextBox>(Screen,"WishBox").Text="rétro";
        await SetPictureAsync(Screen,"t12-styles");
        await SetClickedAsync(Screen,"RefuseButton");
        await SetWaitedAsync(()=>Desk.Commands.Exists(Item=>Item.GetValue("id")=="20"&&Item.GetValue("wish")=="rétro"),"souhait");
        LinkState Again=GetWaitingState(21);
        Again.Question!.Choices=Choosing.Question.Choices;
        Desk.State=Again;
        await SetWaitedAsync(()=>GetNamed<Border>(Screen,"QuestionCard").IsVisible&&GetNamed<TextBox>(Screen,"WishBox").Text=="","nouveaux styles");
        await SetTextClickedAsync(Screen,"Choisir Clair");
        await SetWaitedAsync(()=>Desk.Commands.Exists(Item=>Item.GetValue("id")=="21"&&Item.GetValue("accepted")=="1"&&Item.GetValue("choice")=="1"),"style choisi");

        Desk.State=GetState("completed","Terminé",4);
        Desk.State.Projects[1].IsCompleted=true;
        Desk.State.Projects[1].IsLaunchable=true;
        Desk.State.Projects[1].IsChanged=true;
        GetNamed<RadioButton>(Screen,"AskTab").IsChecked=true;
        GetNamed<RadioButton>(Screen,"BuildMode").IsChecked=true;
        await SetPictureAsync(Screen,"t5-demande");
        GetNamed<TextBox>(Screen,"TitleBox").Text="Projet Buzzer";
        GetNamed<TextBox>(Screen,"RequestBox").Text="Un buzzer";
        await SetClickedAsync(Screen,"SendButton");
        await SetWaitedAsync(()=>Desk.Commands.Exists(Item=>Item.Name==LinkCommand.SEND&&Item.GetValue("mode")=="build"&&Item.GetValue("title")=="Projet Buzzer"&&Item.GetValue("language")=="C#"&&Item.GetValue("kind")=="window"),"demande");
        await SetWaitedAsync(()=>GetNamed<TextBox>(Screen,"RequestBox").Text=="","demande videe");

        GetNamed<RadioButton>(Screen,"ProjectTab").IsChecked=true;
        await SetPictureAsync(Screen,"t6-projets");
        await SetTextClickedAsync(Screen,"Annuler la dernière retouche");
        await SetWaitedAsync(()=>Desk.Commands.Exists(Item=>Item.Name==LinkCommand.UNDO&&Item.GetValue("project")=="ProjetBuzzer"),"annulation");
        GetNamed<RadioButton>(Screen,"ProjectTab").IsChecked=true;
        await SetTextClickedAsync(Screen,"Retoucher");
        GetNamed<TextBox>(Screen,"RequestBox").Text="Agrandis le bouton";
        await SetPictureAsync(Screen,"t13-retouche");
        await SetClickedAsync(Screen,"SendButton");
        await SetWaitedAsync(()=>Desk.Commands.Exists(Item=>Item.GetValue("mode")=="change"&&Item.GetValue("title")=="ProjetBuzzer"&&Item.GetValue("text")=="Agrandis le bouton"),"retouche");
        GetNamed<RadioButton>(Screen,"ProjectTab").IsChecked=true;
        await SetTextClickedAsync(Screen,"Lancer sur le PC");
        await SetWaitedAsync(()=>Desk.Commands.Exists(Item=>Item.Name==LinkCommand.LAUNCH&&Item.GetValue("project")=="ProjetBuzzer"),"lancement");
        await SetWaitedAsync(()=>GetNamed<RadioButton>(Screen,"FollowTab").IsChecked==true,"retour au suivi");
        GetNamed<RadioButton>(Screen,"ProjectTab").IsChecked=true;
        await SetTextClickedAsync(Screen,"Game/Round.cs");
        await SetWaitedAsync(()=>GetNamed<Grid>(Screen,"CodePage").IsVisible,"code");
        await SetPictureAsync(Screen,"t7-code");
        await SetClickedAsync(Screen,"CodeBackButton");

        GetNamed<RadioButton>(Screen,"MoreTab").IsChecked=true;
        await SetPictureAsync(Screen,"t8-reglages");
        await SetClickedAsync(Screen,"Online15");
        SetChecked(!Desk.Commands.Exists(Item=>Item.Name==LinkCommand.ONLINE),"Internet ouvert sans confirmation");
        await SetPictureAsync(Screen,"t9-confirmation");
        await SetClickedAsync(Screen,"ConfirmButton");
        await SetWaitedAsync(()=>Desk.Commands.Exists(Item=>Item.Name==LinkCommand.ONLINE&&Item.GetValue("minutes")=="15"),"internet");
        await SetTextClickedAsync(Screen,"gpt-oss-20b");
        await SetWaitedAsync(()=>GetNamed<TextBlock>(Screen,"NoticeText").Text=="ScipIA travaille déjà.","raison du refus");
        await SetClickedAsync(Screen,"PartsButton");
        await SetWaitedAsync(()=>GetNamed<StackPanel>(Screen,"PartList").Children.Count==2,"installation");
        GetNamed<StackPanel>(Screen,"PartList").BringIntoView();
        await SetPictureAsync(Screen,"t10-installation");

        // Out of reach, then back, then locked, then forgotten
        int Port=Server.GetPort();
        Server.SetStopped();
        await SetWaitedAsync(()=>GetNamed<TextBlock>(Screen,"StateName").Text=="PC injoignable","coupure");
        GetNamed<RadioButton>(Screen,"FollowTab").IsChecked=true;
        await SetPictureAsync(Screen,"t11-injoignable");
        Server.SetStarted(IPAddress.Loopback,Port);
        PhoneLink.Client!.SetWoken();
        await SetWaitedAsync(()=>GetNamed<TextBlock>(Screen,"StateName").Text=="Terminé","retour");
        View.SetLocked();
        SetChecked(!GetNamed<Grid>(Screen,"HomePanel").IsVisible,"Contenu visible verrouille");
        await View.SetUnlockedAsync();
        GetNamed<RadioButton>(Screen,"MoreTab").IsChecked=true;
        await SetClickedAsync(Screen,"ForgetButton");
        await SetClickedAsync(Screen,"ConfirmButton");
        SetChecked(Phone.GetComputer() is null&&PhoneLink.Client is null&&Phone.ServiceCount==0&&GetNamed<ScrollViewer>(Screen,"PairPanel").IsVisible,"PC non oublie");
        Screen.Close();

        return true;

    }
    // Plays a whole visit: lock, pairing, approval, request, projects, settings, cut.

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

            if(Attempt>300)
                throw new TimeoutException("Attente trop longue : "+Name);

            await Task.Delay(50);

        }

    }
    // Waits up to fifteen seconds.

    private static TControl GetNamed<TControl>(Window Screen,string Name) where TControl : Control
    {

        return Screen.GetVisualDescendants().OfType<TControl>().First(Item=>Item.Name==Name);

    }
    // Finds a control by its name.

    private static async Task SetClickedAsync(Window Screen,string Name)
    {

        await Task.Delay(60);
        SetButtonClicked(GetNamed<Button>(Screen,Name));
        await Task.Delay(60);

    }
    // Clicks a button found by its name.

    private static async Task SetTextClickedAsync(Window Screen,string Text)
    {

        await Task.Delay(60);
        SetButtonClicked(Screen.GetVisualDescendants().OfType<Button>().First(Item=>Item.Content as string==Text&&Item is not RadioButton));
        await Task.Delay(60);

    }
    // Clicks a button found by its text.

    private static void SetButtonClicked(Button Target)
    {

        SetChecked(Target.IsEffectivelyEnabled&&Target.IsEffectivelyVisible,"Bouton inutilisable : "+Target.Name+Target.Content);
        Target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    }
    // Clicks a button that a finger could reach.

    private static async Task SetPictureAsync(Window Screen,string Name)
    {

        await Task.Delay(400);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(3);
        using WriteableBitmap? Picture=Screen.CaptureRenderedFrame();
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
