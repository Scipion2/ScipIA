// Part of the window that proposes, downloads and starts the new versions of ScipIA.

using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using ScipIA.Api;
using ScipIA.Core.Network;

namespace ScipIA.User.Desktop.Views;

public partial class MainWindow : Window
{

    private readonly CancellationTokenSource UpdateLife=new CancellationTokenSource();
    private UpdateRelease? NewRelease;
    private bool IsUpdateReady;
    private bool IsReopening;

    // Replaced by the tests, which must not start an installer
    public Action<UpdateRelease,bool>? UpdateStarted { get; set; }

    private async Task SetUpdateCheckedAsync(bool IsAsked)
    {

        if(!Session.Updates.IsConfigured||NewRelease is not null&&!IsAsked)
        {

            if(IsAsked)
                Settings.SetUpdateShown("L'adresse des mises à jour n'est pas encore réglée dans cette version.");

            return;

        }

        try
        {

            NewRelease=await Task.Run(()=>Session.Updates.GetReleaseAsync(UpdateLife.Token));
            Settings.SetUpdateShown(NewRelease is null?"ScipIA est à jour.":"Version "+NewRelease.Version+" disponible.");

            if(NewRelease is not null&&!IsUpdateReady)
                SetUpdateShown(NewRelease);

        }
        catch(Exception Error) when(Error is HttpRequestException or IOException or OperationCanceledException or InvalidDataException or System.Text.Json.JsonException)
        {

            // Without internet, ScipIA starts as usual. A refused signature is worth a word
            Settings.SetUpdateShown(Error is InvalidDataException?Error.Message:"Vérification impossible pour le moment.");

            if(Error is InvalidDataException)
                Conversation.SetNotice(Error.Message);

        }

    }
    // Compares this version with the last one published. The model takes no part in it.

    private void SetUpdateShown(UpdateRelease Release)
    {

        UpdateText.Text="ScipIA "+Release.Version+" remplace la "+ScipiaSession.CurrentVersion.ToString(3)
            +". Tes projets, tes modèles et tes réglages restent en place."+(Release.Notes==""?"":"\n\n"+Release.Notes);
        UpdateQuestion.Text="Veux-tu l'installer maintenant, ou au prochain lancement ?";
        UpdateBar.IsVisible=false;
        UpdateButtons.IsVisible=true;
        UpdatePanel.IsVisible=true;

    }
    // Opens the question over the window.

    private async Task SetUpdateChosenAsync(bool IsNow)
    {

        UpdateRelease Release=NewRelease!;

        if(IsNow&&IsBusy)
        {

            UpdateQuestion.Text="ScipIA travaille. Attends la fin, ou choisis le prochain lancement.";
            return;

        }

        UpdateButtons.IsVisible=false;
        UpdatePanel.IsVisible=IsNow;
        UpdateBar.IsVisible=true;
        UpdateBar.Value=0;
        UpdateQuestion.Text="Téléchargement...";

        if(!IsNow)
            Conversation.SetNotice("La version "+Release.Version+" se télécharge. Elle s'installera quand tu fermeras ScipIA.");

        try
        {

            await Task.Run(()=>Session.Updates.SetDownloadedAsync(Release,Step=>Dispatcher.UIThread.Post(()=>SetUpdateProgress(Step)),UpdateLife.Token));
            IsUpdateReady=true;
            Settings.SetUpdateShown("Version "+Release.Version+" prête. Elle s'installe à la fermeture de ScipIA.");

            if(!IsNow)
                return;

            UpdateQuestion.Text="ScipIA se ferme, s'installe et se rouvre.";
            IsReopening=true;
            Close();

        }
        catch(OperationCanceledException)
        {

            // Closed in the middle: what is received is kept for the next time

        }
        catch(Exception Error) when(Error is HttpRequestException or IOException or InvalidDataException or TimeoutException or UnauthorizedAccessException)
        {

            UpdatePanel.IsVisible=false;
            Conversation.SetNotice("Mise à jour remise à plus tard : "+Error.Message);

        }

    }
    // Downloads the version, then installs it at once or when the window closes.

    private void SetUpdateProgress(InstallProgress Step)
    {

        UpdateBar.Value=100.0*Step.Received/Step.Total;
        UpdateQuestion.Text="Téléchargement : "+Step.Received/1000000+" Mo sur "+Step.Total/1000000+" Mo";

    }
    // Refreshes the bar.

    private void SetUpdateStarted()
    {

        UpdateLife.Cancel();

        if(!IsUpdateReady||NewRelease is null)
            return;

        try
        {

            if(UpdateStarted is not null)
                UpdateStarted(NewRelease,IsReopening);
            else
                Session.Updates.SetInstallStarted(NewRelease,IsReopening);

        }
        catch(Exception Error) when(Error is IOException or InvalidDataException or System.ComponentModel.Win32Exception)
        {

            // The question comes back at the next start

        }

    }
    // Last thing done by the window: the installer waits for its end.

}
