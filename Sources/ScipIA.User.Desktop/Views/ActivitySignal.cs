// Shows the state of ScipIA outside its window: taskbar button and icon near the clock.

using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using ScipIA.Core.Agent;
using ScipIA.Core.Platform;

namespace ScipIA.User.Desktop.Views;

public class ActivitySignal : IDisposable
{

    private const string FOLDER="avares://ScipIA.User.Desktop/Assets/Badges/";

    private readonly Window Owner;
    private readonly TaskbarBadge Badge=new TaskbarBadge();
    private readonly TrayIcon Tray=new TrayIcon();
    private string ShownName="";
    private bool IsBadgeShown;

    public ActivitySignal(Window Owner)
    {

        this.Owner=Owner;
        NativeMenuItem Open=new NativeMenuItem("Ouvrir ScipIA");
        Open.Click+=(Sender,Event)=>SetOwnerShown();
        Tray.Menu=new NativeMenu { Items={ Open } };
        Tray.Clicked+=(Sender,Event)=>SetOwnerShown();
        Tray.ToolTipText="ScipIA";
        Tray.Icon=GetTrayPicture("ready");
        Tray.IsVisible=true;

        // Avalonia only sends to the system the icons attached to the application
        TrayIcon.SetIcons(Application.Current!,new TrayIcons { Tray });

    }
    // Creates the icon near the clock, visible from every virtual desktop.

    public static string GetName(ActivitySnapshot Now)
    {

        // A silent agent is probably blocked, so it is shown like a failure
        if(Now.IsSilent)
            return "failed";

        return Now.State switch { ActivityState.Working=>"working",ActivityState.Waiting=>"waiting",ActivityState.Completed=>"completed",ActivityState.Failed=>"failed",_=>"ready" };

    }
    // Returns the name of the pictures of a state.

    public void SetState(ActivitySnapshot Now)
    {

        string Name=GetName(Now);
        string Title=Now.IsSilent?"Sans nouvelles":ActivityTracker.GetStateName(Now.State);
        string Tip="ScipIA : "+Title+(Now.State==ActivityState.Ready?"":"\n"+Now.Task);

        // Windows refuses longer texts near the clock
        Tip=Tip.Length>120?Tip.Substring(0,117)+"...":Tip;

        if(Tray.ToolTipText!=Tip)
            Tray.ToolTipText=Tip;

        if(Name!=ShownName)
        {

            Tray.Icon=GetTrayPicture(Name);
            ShownName=Name;
            IsBadgeShown=false;

        }

        // Tried again every second until the taskbar button exists and accepts it
        if(!IsBadgeShown)
            IsBadgeShown=Badge.SetShown(Owner.TryGetPlatformHandle()?.Handle??IntPtr.Zero,Name=="ready"?null:GetPicture(Name+"-"+TaskbarBadge.GetIconSize()),Title);

    }
    // Refreshes both signals when the state changes.

    private static byte[] GetPicture(string Name)
    {

        using Stream Source=AssetLoader.Open(new Uri(FOLDER+Name+".png"));
        using MemoryStream Copy=new MemoryStream();
        Source.CopyTo(Copy);

        return Copy.ToArray();

    }
    // Reads a picture stored in the application.

    private static WindowIcon GetTrayPicture(string Name)
    {

        using Stream Source=AssetLoader.Open(new Uri(FOLDER+"tray-"+Name+".png"));

        return new WindowIcon(Source);

    }
    // Reads a picture for the icon near the clock.

    private void SetOwnerShown()
    {

        if(Owner.WindowState==WindowState.Minimized)
            Owner.WindowState=WindowState.Normal;

        Owner.Show();
        Owner.Activate();

    }
    // Brings the window back in front.

    public void Dispose()
    {

        TrayIcon.SetIcons(Application.Current!,null);
        Tray.Dispose();
        Badge.Dispose();

    }
    // Removes the signals when ScipIA closes.

}
