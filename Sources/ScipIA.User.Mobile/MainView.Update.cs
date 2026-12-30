// Part of the phone interface that installs its new version.

using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Threading;
using ScipIA.Link;

namespace ScipIA.User.Mobile;

public partial class MainView
{

    private bool IsUpdating;

    private void SetUpdateShown(LinkState? State,bool IsConnected)
    {

        if(IsUpdating||IsLocked)
            return;

        bool IsNewer=IsConnected&&State!.PhoneVersion>Phone.VersionNumber;
        UpdatePanel.IsVisible=IsNewer&&!IsUpdateRefused;

        if(IsNewer)
            UpdateText.Text="Ton PC a la version "+State!.VersionText+" de l'application. ScipIA se fermera pour l'installer : rouvre-la ensuite. Android peut te demander ton accord.";

    }
    // Compares this application with the one of the computer.

    private async Task SetUpdateInstalledAsync()
    {

        LinkClient? Client=PhoneLink.Client;

        if(Client is null)
            return;

        IsUpdating=true;
        UpdateNowButton.IsEnabled=false;
        UpdateLaterButton.IsEnabled=false;
        UpdateProblem.IsVisible=false;
        UpdateBar.Value=0;
        UpdateBar.IsVisible=true;

        try
        {

            await Task.Run(()=>PhoneUpdate.SetSavedAsync(Position=>Client.GetReplyAsync(LinkCommand.UPDATE,("position",Position.ToString())),
                Phone.UpdatePath,Percent=>Dispatcher.UIThread.Post(()=>UpdateBar.Value=Percent)));
            await Phone.SetUpdateInstalledAsync();

        }
        catch(Exception Error) when(Error is IOException or InvalidOperationException or FormatException)
        {

            UpdateProblem.Text=Error.Message;
            UpdateProblem.IsVisible=true;

        }

        // Only reached when Android has kept this version
        IsUpdating=false;
        UpdateNowButton.IsEnabled=true;
        UpdateLaterButton.IsEnabled=true;
        UpdateBar.IsVisible=false;

    }
    // Receives the new version, then lets Android replace this one.

}
