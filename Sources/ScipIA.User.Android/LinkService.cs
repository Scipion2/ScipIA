// Keeps the link alive when the screen is off, and shows the notifications.

using System;
using System.Threading;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Net;
using Android.OS;
using ScipIA.Link;
using ScipIA.User.Mobile;

namespace ScipIA.User.Android;

[Service(Exported=false,ForegroundServiceType=ForegroundService.TypeConnectedDevice)]
public class LinkService : Service
{

    private const int STATE_ID=1;
    private const int EVENT_ID=2;
    private const string STATE_CHANNEL="state";
    private const string EVENT_CHANNEL="event";
    private static readonly TimeSpan CHECK_PERIOD=TimeSpan.FromSeconds(30);

    // Without any answer for so long, trying again only empties the battery
    private static readonly TimeSpan GIVE_UP_DELAY=TimeSpan.FromMinutes(30);

    private readonly object Lock=new object();
    private readonly NoticeMaker Maker=new NoticeMaker();
    private NotificationManager? Notices;
    private NetworkWatcher? Watcher;
    private Timer? Clock;
    private LinkState? LastState;
    private string LastSummary="";
    private DateTime LastConnected=DateTime.UtcNow;
    private bool IsStarted;

    public override IBinder? OnBind(Intent? Request)
    {

        return null;

    }
    // Nobody binds to this service.

    public override StartCommandResult OnStartCommand(Intent? Request,StartCommandFlags Flags,int StartId)
    {

        Notices=(NotificationManager)GetSystemService(NotificationService)!;
        Notices.CreateNotificationChannel(new NotificationChannel(STATE_CHANNEL,"État de ScipIA",NotificationImportance.Low));
        Notices.CreateNotificationChannel(new NotificationChannel(EVENT_CHANNEL,"Accord demandé, fin et problème",NotificationImportance.High));

        try
        {

            Notification First=GetNotification(STATE_CHANNEL,"ScipIA","Connexion au PC",true);

            if(OperatingSystem.IsAndroidVersionAtLeast(29))
                StartForeground(STATE_ID,First,ForegroundService.TypeConnectedDevice);
            else
                StartForeground(STATE_ID,First);

        }
        catch(Java.Lang.Exception)
        {

            // Android refuses a start from the background: the next opening of ScipIA does it
            StopSelf();
            return StartCommandResult.NotSticky;

        }

        if(PhoneLink.SetStarted(App.Phone!) is null)
        {

            StopSelf();
            return StartCommandResult.NotSticky;

        }

        if(!IsStarted)
        {

            IsStarted=true;
            PhoneLink.Changed+=SetRefreshed;
            Clock=new Timer(State=>SetChecked(),null,CHECK_PERIOD,CHECK_PERIOD);
            Watcher=new NetworkWatcher();
            ((ConnectivityManager)GetSystemService(ConnectivityService)!).RegisterDefaultNetworkCallback(Watcher);

        }

        SetRefreshed();

        return StartCommandResult.Sticky;

    }
    // Starts the link, also after Android stopped the application to free memory.

    private Notification GetNotification(string Channel,string Title,string Text,bool IsPermanent)
    {

        Intent Open=new Intent(this,typeof(MainActivity));
        Open.AddFlags(ActivityFlags.SingleTop|ActivityFlags.NewTask);
        PendingIntent Target=PendingIntent.GetActivity(this,0,Open,PendingIntentFlags.Immutable|PendingIntentFlags.UpdateCurrent)!;

        // Private: the lock screen shows that ScipIA has news, not the name of the project
        return new Notification.Builder(this,Channel)
            .SetSmallIcon(Resource.Drawable.pawn)!
            .SetColor(unchecked((int)0xFF3A66C0))!
            .SetContentTitle(Title)!
            .SetContentText(Text)!
            .SetStyle(new Notification.BigTextStyle().BigText(Text))!
            .SetContentIntent(Target)!
            .SetOngoing(IsPermanent)!
            .SetAutoCancel(!IsPermanent)!
            .SetOnlyAlertOnce(IsPermanent)!
            .SetVisibility(NotificationVisibility.Private)!
            .Build()!;

    }
    // Builds a notification that opens ScipIA.

    private void SetRefreshed()
    {

        lock(Lock)
        {

            LinkClient? Client=PhoneLink.Client;

            if(!IsStarted||Client is null)
                return;

            if(Client.Status==LinkStatus.Connected)
                LastConnected=DateTime.UtcNow;

            string Summary=NoticeMaker.GetSummary(Client.Status,Client.State);

            if(Summary!=LastSummary)
            {

                LastSummary=Summary;
                Notices!.Notify(STATE_ID,GetNotification(STATE_CHANNEL,"ScipIA",Summary,true));

            }

            LinkState? State=Client.State;

            if(State is null||State==LastState)
                return;

            LastState=State;
            PhoneNotice? News=Maker.GetNotice(State);

            if(News is not null)
                Notices!.Notify(EVENT_ID,GetNotification(EVENT_CHANNEL,News.Title,News.Text,false));
            else if(State.Question is null&&State.Signal=="working")
                Notices!.Cancel(EVENT_ID);

        }

    }
    // Updates the permanent notification, and announces what is new.

    private void SetChecked()
    {

        LinkClient? Client=PhoneLink.Client;

        if(Client is null||Client.Status==LinkStatus.Connected)
            return;

        bool IsEnded=Client.State is not null&&DateTime.UtcNow>Client.StateTime.AddSeconds(Client.State.LinkSeconds);

        if(!IsEnded&&DateTime.UtcNow-LastConnected<GIVE_UP_DELAY)
            return;

        Notices!.Notify(EVENT_ID,
            GetNotification(EVENT_CHANNEL,IsEnded?"Liaison terminée":"PC injoignable",
                IsEnded?"Les 6 heures sont passées. Réactive la liaison sur le PC.":"Aucune réponse depuis 30 minutes. Ouvre ScipIA pour réessayer.",
                false));
        PhoneLink.SetStopped();
        StopSelf();

    }
    // Stops trying when the link is over or the computer is off.

    public override void OnDestroy()
    {

        lock(Lock)
        {

            if(IsStarted)
            {

                PhoneLink.Changed-=SetRefreshed;
                ((ConnectivityManager)GetSystemService(ConnectivityService)!).UnregisterNetworkCallback(Watcher!);

            }

            IsStarted=false;
            Clock?.Dispose();
            Clock=null;

        }

        StopForeground(StopForegroundFlags.Remove);
        base.OnDestroy();

    }
    // Releases everything.

    private class NetworkWatcher : ConnectivityManager.NetworkCallback
    {

        public override void OnAvailable(Network Network)
        {

            PhoneLink.Client?.SetWoken();

        }
        // Connects again as soon as the phone finds a network.

    }

}
