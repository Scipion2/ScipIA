// Installs an application through Android, which always asks the user first.
using System;
using System.IO;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;

namespace ScipIA.User.Android;

public static class PackageSetup
{

    private const int SOURCE_REQUEST=43;
    private const string RESULT_ACTION="com.scipia.mobile.PACKAGE_RESULT";

    public static async Task<bool> SetAllowedAsync(MainActivity Screen)
    {

        if(Screen.PackageManager!.CanRequestPackageInstalls())
            return true;

        TaskCompletionSource Closed=new TaskCompletionSource();

        void SetResult(int Request,Result Code,Intent? Data)
        {

            if(Request!=SOURCE_REQUEST)
                return;

            Screen.ActivityResult-=SetResult;
            Closed.TrySetResult();

        }
        // The page of Android has no answer of its own, only its end matters.

        Screen.ActivityResult+=SetResult;
        Screen.StartActivityForResult(new Intent(Settings.ActionManageUnknownAppSources,global::Android.Net.Uri.Parse("package:"+Screen.PackageName)),SOURCE_REQUEST);
        await Closed.Task;

        return Screen.PackageManager.CanRequestPackageInstalls();

    }
    // Opens the page of Android where ScipIA is allowed to install an application.

    public static async Task SetInstalledAsync(MainActivity Screen,string FilePath,string PackageName)
    {

        PackageInstaller Installer=Screen.PackageManager!.PackageInstaller;
        PackageInstaller.SessionParams Options=new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
        Options.SetAppPackageName(PackageName);

        // Android may accept to update ScipIA without asking again, it decides alone
        if(OperatingSystem.IsAndroidVersionAtLeast(31)&&PackageName==Screen.PackageName)
            Options.SetRequireUserAction((int)PackageInstallUserAction.NotRequired);

        int Number=Installer.CreateSession(Options);
        ResultReceiver Receiver=new ResultReceiver(Screen);
        IntentFilter Filter=new IntentFilter(RESULT_ACTION);

        // Android only: no other application can send a false result
        if(OperatingSystem.IsAndroidVersionAtLeast(33))
            Screen.RegisterReceiver(Receiver,Filter,ReceiverFlags.NotExported);
        else
            Screen.RegisterReceiver(Receiver,Filter);

        try
        {

            using PackageInstaller.Session Work=Installer.OpenSession(Number);

            await Task.Run(()=>
            {

                using FileStream Source=File.OpenRead(FilePath);
                using Stream Target=Work.OpenWrite("package",0,Source.Length);
                Source.CopyTo(Target);
                Work.Fsync(Target);

            });

            PendingIntentFlags Flags=PendingIntentFlags.UpdateCurrent|(OperatingSystem.IsAndroidVersionAtLeast(31)?PendingIntentFlags.Mutable:0);
            PendingIntent Answer=PendingIntent.GetBroadcast(Screen,Number,new Intent(RESULT_ACTION).SetPackage(Screen.PackageName),Flags)!;
            Work.Commit(Answer.IntentSender);
            await Receiver.Result;

        }
        finally
        {

            Screen.UnregisterReceiver(Receiver);

        }

    }
    // Gives the file to Android, then waits for the answer of the user and the end of the installation.

    private class ResultReceiver : BroadcastReceiver
    {

        private readonly Activity Screen;
        private readonly TaskCompletionSource Answer=new TaskCompletionSource();

        public Task Result=>Answer.Task;

        public ResultReceiver(Activity Screen)
        {

            this.Screen=Screen;

        }
        // Keeps the screen that shows the question.

        public override void OnReceive(Context? Owner,Intent? Data)
        {

            PackageInstallStatus Status=(PackageInstallStatus)Data!.GetIntExtra(PackageInstaller.ExtraStatus,(int)PackageInstallStatus.Failure);

            if(Status==PackageInstallStatus.PendingUserAction)
                Screen.StartActivity((Intent)Data.GetParcelableExtra(Intent.ExtraIntent)!);
            else if(Status==PackageInstallStatus.Success)
                Answer.TrySetResult();
            else if(Status==PackageInstallStatus.FailureAborted)
                Answer.TrySetException(new IOException("Installation annulée."));
            else
                Answer.TrySetException(new IOException("Android a refusé l'installation : "+Data.GetStringExtra(PackageInstaller.ExtraStatusMessage)));

        }
        // Shows the question of Android, then reads the result.

    }

}
