// Settings of the projects, state of the installation and speed of the model.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ScipIA.Api;
using ScipIA.Core.Network;

namespace ScipIA.User.Desktop.Views;

public partial class SettingsView : UserControl
{

    private ScipiaSession? Session;
    private CancellationTokenSource? Current;

    // True while the values are filled by code, so they are not saved again
    private bool IsFilling;
    private Diagnostic? Selected;

    public event Action<bool>? BusyChanged;
    public event Action? UpdateAsked;

    // Read by the phone, empty when there is nothing to follow
    public string InstallReport=>InstallPanel.IsVisible?InstallTitle.Text+"\n"+InstallText.Text:"";
    public string SpeedReport=>SpeedText.Text??"";

    public SettingsView()
    {

        InitializeComponent();
        UpdateState.Text="Version "+ScipiaSession.CurrentVersion.ToString(3);
        UpdateSwitch.IsCheckedChanged+=(Sender,Event)=>SetSaved();
        UpdateButton.Click+=(Sender,Event)=>UpdateAsked?.Invoke();
        BlockSwitch.IsCheckedChanged+=(Sender,Event)=>SetSaved();
        FilesBox.ValueChanged+=(Sender,Event)=>SetSaved();
        CorrectionsBox.ValueChanged+=(Sender,Event)=>SetSaved();
        CheckButton.Click+=async (Sender,Event)=>await SetDiagnosticsShownAsync();
        SpeedButton.Click+=async (Sender,Event)=>await SetSpeedShownAsync(false);
        CompareButton.Click+=async (Sender,Event)=>await SetSpeedShownAsync(true);
        InstallButton.Click+=async (Sender,Event)=>await SetInstalledAsync();
        InstallCloseButton.Click+=(Sender,Event)=>SetInstallClosed();

    }
    // Prepares the controls.

    public void SetSession(ScipiaSession Session)
    {

        this.Session=Session;

    }
    // Gives the session to the view.

    public async void SetShown()
    {

        IsFilling=true;
        UpdateSwitch.IsChecked=Session!.Settings.IsUpdateChecked;
        BlockSwitch.IsChecked=Session!.Settings.IsBlockModeEnabled;
        FilesBox.Value=Session.Settings.MaxFilesPerBlock;
        CorrectionsBox.Value=Session.Settings.MaxCorrections;
        FilesBox.IsEnabled=Session.Settings.IsBlockModeEnabled;
        IsFilling=false;

        await SetDiagnosticsShownAsync();

    }
    // Shows the saved values when the page opens.

    public void SetUpdateShown(string Text)
    {

        UpdateState.Text="Version "+ScipiaSession.CurrentVersion.ToString(3)+". "+Text;

    }
    // Shows the result of the last check.

    private void SetSaved()
    {

        if(IsFilling||Session is null)
            return;

        Session.Settings.IsUpdateChecked=UpdateSwitch.IsChecked==true;
        Session.Settings.IsBlockModeEnabled=BlockSwitch.IsChecked==true;
        Session.Settings.MaxFilesPerBlock=(int)(FilesBox.Value??3);
        Session.Settings.MaxCorrections=(int)(CorrectionsBox.Value??10);
        FilesBox.IsEnabled=Session.Settings.IsBlockModeEnabled;
        Session.SetSettingsSaved();

    }
    // Saves each change at once.

    private async Task SetDiagnosticsShownAsync()
    {

        CheckButton.IsEnabled=false;

        try
        {

            List<Diagnostic> Results=await Session!.GetDiagnosticsAsync(CancellationToken.None);
            DiagnosticList.Children.Clear();
            ModelList.Children.Clear();

            for(int Index=0;Index<Results.Count;Index++)
                (Results[Index].IsModel?ModelList:DiagnosticList).Children.Add(GetDiagnosticView(Results[Index]));

        }
        catch(Exception Error)
        {

            SpeedText.Text="Vérification impossible : "+Error.Message;

        }

        CheckButton.IsEnabled=true;
        SpeedButton.IsEnabled=Session!.Model is not null&&Current is null;
        CompareButton.IsEnabled=SpeedButton.IsEnabled;

    }
    // Checks the installation again.

    private Grid GetDiagnosticView(Diagnostic Result)
    {

        Grid Row=new Grid { ColumnDefinitions=new ColumnDefinitions("120,230,*,Auto") };
        TextBlock Label=new TextBlock
        {

            Text=Result.Label!=""?Result.Label:Result.IsReady?"Prêt":"Manque",
            FontSize=14,
            FontWeight=FontWeight.SemiBold,
            TextAlignment=TextAlignment.Center,
            Foreground=Result.IsReady?Brushes.White:(IBrush)Application.Current!.FindResource("Ink")!

        };
        Border State=new Border
        {

            Background=(IBrush)Application.Current!.FindResource(Result.IsReady?"Blue":Result.IsModel?"Ivory":"SoftRose")!,
            CornerRadius=new CornerRadius(6),
            Padding=new Thickness(0,3),
            Margin=new Thickness(0,0,14,0),
            VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center,
            Child=Label

        };
        TextBlock Name=new TextBlock { Text=Result.Name,VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center };
        SelectableTextBlock Detail=new SelectableTextBlock { Text=Result.Detail,TextWrapping=TextWrapping.Wrap,VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center };
        Grid.SetColumn(Name,1);
        Grid.SetColumn(Detail,2);
        Row.Children.Add(State);
        Row.Children.Add(Name);
        Row.Children.Add(Detail);

        if(Result.InstallId is not null)
        {

            Button Install=new Button { Content="Installer ("+GetSizeText(Result.InstallSize)+")" };
            Install.Classes.Add("Plain");
            Install.Click+=(Sender,Event)=>SetInstallAsked(Result);
            Grid.SetColumn(Install,3);
            Row.Children.Add(Install);

        }

        return Row;

    }
    // Shows one line of the installation, with a button when ScipIA can fix it.

    //[Section Phone]

    public async Task SetPhoneInstallAsync(string InstallId)
    {

        List<Diagnostic> Results=await Session!.GetDiagnosticsAsync(CancellationToken.None);
        Diagnostic Target=Results.Find(Item=>Item.InstallId==InstallId)??throw new InvalidOperationException("Déjà installé, ou inconnu.");

        if(Current is not null)
            throw new InvalidOperationException("ScipIA est déjà occupée.");

        SetInstallAsked(Target);
        _=SetInstalledAsync();

    }
    // Starts an installation agreed on the phone.

    public void SetPhoneMeasure(bool IsComparing)
    {

        _=SetSpeedShownAsync(IsComparing);

    }
    // Starts a measure asked on the phone.

    //[Section Installation]

    public static string GetSizeText(long Size)
    {

        return (Size/1e9).ToString("F1").Replace('.',',')+" Go";

    }
    // Writes a size in gigabytes.

    private void SetInstallAsked(Diagnostic Target)
    {

        if(Current is not null)
            return;

        Selected=Target;
        InstallPanel.IsVisible=true;
        InstallBar.IsVisible=false;
        InstallButton.IsVisible=true;
        InstallCloseButton.Content="Annuler";
        InstallTitle.Text="Télécharger "+Target.Name+" ?";
        InstallText.Text="Environ "+GetSizeText(Target.InstallSize)+", depuis "
            +(Target.IsModel?"huggingface.co":Target.InstallId==InstallCatalog.DOTNET_ID?"microsoft.com":"github.com")+" vers "
            +Path.Combine(Path.GetDirectoryName(Session!.ProjectsFolder)!,Target.IsModel?"Modeles":"Outils")
            +".\nInternet s'ouvre pour 1 heure au plus et se coupe dès la fin. Une coupure ne fait rien perdre : relance pour reprendre.";
        InstallPanel.BringIntoView();

    }
    // Explains the download and waits for the agreement of the user.

    private void SetInstallClosed()
    {

        if(Current is not null)
            SetStopped();
        else
            InstallPanel.IsVisible=false;

    }
    // Stops the download in progress, or closes the panel.

    private async Task SetInstalledAsync()
    {

        if(Current is not null||Selected?.InstallId is null)
            return;

        using CancellationTokenSource Source=new CancellationTokenSource();
        Current=Source;
        bool IsOpenedHere=Session!.Gate.GetRemaining()==TimeSpan.Zero;

        if(IsOpenedHere)
            Session.Gate.SetOnline(OnlineGate.MAX_DURATION);

        InstallButton.IsVisible=false;
        InstallBar.IsVisible=true;
        InstallBar.Value=0;
        InstallCloseButton.Content="Arrêter";
        InstallTitle.Text="Téléchargement : "+Selected.Name;
        InstallText.Text="Connexion...";
        BusyChanged?.Invoke(true);

        try
        {

            string InstallId=Selected.InstallId;
            await Task.Run(()=>Session.SetInstalledAsync(InstallId,Step=>Dispatcher.UIThread.Post(()=>SetInstallProgress(Step)),Source.Token));
            InstallTitle.Text=Selected.Name+" est installé.";
            InstallText.Text="Fichier vérifié : son empreinte est celle publiée par la source.";

        }
        catch(OperationCanceledException)
        {

            InstallTitle.Text="Téléchargement en pause";
            InstallText.Text=(Source.IsCancellationRequested?"Arrêté à ta demande.":"L'accès à internet est coupé.")+" Clique à nouveau sur Installer pour reprendre là où il en est.";

        }
        catch(Exception Error)
        {

            InstallTitle.Text="Installation impossible pour le moment";
            InstallText.Text=Error.Message+"\nCe qui est déjà reçu est conservé, sauf si le fichier a été refusé.";

        }

        if(IsOpenedHere)
            Session.Gate.SetOffline();

        Current=null;
        InstallBar.IsVisible=false;
        InstallCloseButton.Content="Fermer";
        BusyChanged?.Invoke(false);
        await SetDiagnosticsShownAsync();

    }
    // Opens the network, installs the part, then closes the network.

    private void SetInstallProgress(InstallProgress Step)
    {

        // A late message must not replace the final result
        if(Current is null)
            return;

        InstallBar.Value=100.0*Step.Received/Step.Total;
        InstallText.Text=Step.Received==Step.Total
            ?"Vérification de "+Step.FileName+", cela peut prendre quelques minutes."
            :Step.FileName+" : "+GetSizeText(Step.Received)+" sur "+GetSizeText(Step.Total);

    }
    // Refreshes the bar.

    private async Task SetSpeedShownAsync(bool IsComparing)
    {

        if(Current is not null)
        {

            SetStopped();
            return;

        }

        using CancellationTokenSource Source=new CancellationTokenSource();
        Current=Source;
        InstallPanel.IsVisible=false;
        CompareButton.IsEnabled=false;
        SpeedButton.Content="Arrêter la mesure";
        SpeedText.Text=(IsComparing?"Le modèle est chargé deux fois, une par réglage.":"Mesure en cours.")+" Suis l'avancement en haut de la fenêtre.";
        BusyChanged?.Invoke(true);

        try
        {

            string Name=Session!.Model!.DisplayName;
            string Report=IsComparing?await Task.Run(()=>Session.SetBestLoadModeAsync(Source.Token)):(await Task.Run(()=>Session.GetSpeedAsync(Source.Token))).GetText();
            SpeedText.Text=Name+"\n"+Report;

        }
        catch(OperationCanceledException)
        {

            SpeedText.Text="Mesure arrêtée.";

        }
        catch(Exception Error)
        {

            SpeedText.Text="Mesure impossible : "+Error.Message;

        }

        Current=null;
        CompareButton.IsEnabled=true;
        SpeedButton.Content="Mesurer la vitesse du modèle";
        BusyChanged?.Invoke(false);

    }
    // Measures the model or compares its settings, a second click stops the measure.

    public void SetStopped()
    {

        Current?.Cancel();

    }
    // Stops the measure.

}
