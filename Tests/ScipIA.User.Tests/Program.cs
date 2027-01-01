// Drives the real window without a screen: clicks, typing, approvals, then saves pictures.

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using ScipIA.Api;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;
using ScipIA.Core.Storage;
using ScipIA.User.Desktop;
using ScipIA.User.Desktop.Views;

namespace ScipIA.User.Tests;

public static partial class Program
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

        // The memory of a project can be read, then erased in two clicks
        Session.SetTopicSaved("Demo");
        GetNamed<RadioButton>(Window,"TalkMode").IsChecked=true;
        GetNamed<ListBox>(Window,"ProjectList").SelectedIndex=0;
        await Task.Delay(100);
        SetChecked((GetNamed<ComboBox>(Window,"TopicBox").SelectedItem as ComboBoxItem)?.Tag as string=="Demo","Projet ouvert non suivi");
        SetClicked(GetNamed<Button>(Window,"MemoryButton"));
        await SetPictureAsync(Window,"14-memoire");
        SetClicked(GetButton(Window,"Oublier ces échanges")!);
        SetChecked(Session.GetMemory("Demo").Exchanges.Count==1,"Memoire effacee sans confirmation");
        SetClicked(GetButton(Window,"Oui, effacer définitivement")!);
        SetChecked(Session.GetMemory("Demo").IsEmpty(),"Memoire non effacee");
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
