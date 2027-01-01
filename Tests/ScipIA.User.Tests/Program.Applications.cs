// Tests of the applications with a window and of their changes.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using ScipIA.Api;
using ScipIA.Core.Agent;
using ScipIA.Core.Compilers;
using ScipIA.Core.Storage;
using ScipIA.User.Desktop.Views;

namespace ScipIA.User.Tests;

public static partial class Program
{

    private static async Task SetApplicationTestedAsync(MainWindow Window,ScipiaSession Session,AppPaths Paths)
    {

        string Folder=Path.Combine(Paths.Projects,"ProjetBuzzer");

        // The two mistakes that blocked the real project
        LibraryIndex Names=LibraryIndex.GetIndex(WindowFoundation.GetLibraryFolder(Paths));
        SetChecked(string.Join(",",Names.GetExtensionNamespaces("SetTextAsync"))=="Avalonia.Input.Platform","Presse-papiers introuvable : "+string.Join(",",Names.GetExtensionNamespaces("SetTextAsync")));
        SetChecked(Names.GetTypeNamespaces("RoutedEventHandler").Count==0&&string.Join(",",Names.GetTypeNamespaces("UserControl"))=="Avalonia.Controls","Types d'Avalonia mal lus");
        SetHintsTested(Names);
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

    private static void SetHintsTested(LibraryIndex Names)
    {

        // Error received by the compiler, then what the model must be told
        string[][] Cases=
        [
            ["CS1061","'Application' does not contain a definition for 'Shutdown' and no accessible extension method 'Shutdown' accepting","AppActions.SetApplicationClosed"],
            ["CS1061","'Application' does not contain a definition for 'GetApplication' and no accessible extension method","No library type has it"],
            ["CS1061","'TextBox' does not contain a definition for 'Placeholder' and no accessible extension method","PlaceholderText { get; set; }"],
            ["CS1061","'Button' does not contain a definition for 'StorageProvider' and no accessible extension method","Avalonia.Controls.TopLevel"],
            ["CS0117","'HorizontalAlignment' does not contain a definition for 'Middle'","Center"],
            ["CS0246","The type or namespace name 'RoutedEventHandler' could not be found","EventHandler<RoutedEventArgs>"],
            ["CS0200","Property or indexer 'Panel.Children' cannot be assigned to -- it is read only","Children.Add("],
            ["CS1729","'RowDefinitions' does not contain a constructor that takes 2 arguments","new RowDefinitions(string"]
        ];

        for(int Index=0;Index<Cases.Length;Index++)
        {

            List<string> Hints=HintWriter.GetHints([new CompileError("A.cs",1,Cases[Index][0],Cases[Index][1])],Names);
            SetChecked(Hints.Count==1&&Hints[0].Contains(Cases[Index][2])&&Hints[0].Length<1500,"Aide absente ou trop longue pour "+Cases[Index][1]+"\n"+string.Join("\n",Hints));

        }

        // The code of the project is not in the libraries: nothing is invented about it
        SetChecked(HintWriter.GetHints([new CompileError("A.cs",1,"CS1061","'GameSession' does not contain a definition for 'Start' and no accessible")],Names).Count==0,"Aide inventee");

    }
    // Checks the explanations on real mistakes of the models.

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

}
