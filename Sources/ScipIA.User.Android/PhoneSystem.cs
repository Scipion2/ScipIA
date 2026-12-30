// Gives the interface access to Android: key store, camera, lock, battery and service.

using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Hardware.Biometrics;
using Android.OS;
using Android.Provider;
using Android.Views;
using Java.Lang;
using ScipIA.Link;
using ScipIA.User.Mobile;

namespace ScipIA.User.Android;

public class PhoneSystem : IPhoneSystem
{

    private const int NOTICE_REQUEST=41;
    private const int UNLOCK_REQUEST=42;
    private const string TAILSCALE="com.tailscale.ipn";

    private readonly Context Owner;
    private readonly SecretStore Secrets;
    private PairedComputer? Computer;
    private bool IsRead;

    public PhoneSystem(Context Owner)
    {

        this.Owner=Owner;
        Secrets=new SecretStore(Owner);

    }
    // Keeps the application context.

    public string DeviceName
    {

        get
        {

            string? Name=Settings.Global.GetString(Owner.ContentResolver,"device_name");

            return string.IsNullOrWhiteSpace(Name)?Build.Manufacturer+" "+Build.Model:Name;

        }

    }

    public PairedComputer? GetComputer()
    {

        if(!IsRead)
        {

            byte[]? Text=Secrets.GetSecret();
            Computer=Text is null?null:JsonSerializer.Deserialize(Text,LinkJson.Default.PairedComputer);
            IsRead=true;

        }

        return Computer;

    }
    // Reads the computer once.

    public void SetComputer(PairedComputer? Computer)
    {

        Secrets.SetSecret(Computer is null?null:JsonSerializer.SerializeToUtf8Bytes(Computer,LinkJson.Default.PairedComputer));
        this.Computer=Computer;
        IsRead=true;

    }
    // Saves or forgets the computer.

    private static MainActivity GetScreen()
    {

        return MainActivity.Current??throw new InvalidOperationException("L'écran de ScipIA est fermé.");

    }
    // Returns the visible screen.

    public Task<string?> GetScannedAsync()
    {

        return ScanActivity.GetScannedAsync(GetScreen());

    }
    // Opens the camera.

    //[Section Service]

    public void SetServiceStarted()
    {

        MainActivity Screen=GetScreen();

        if(OperatingSystem.IsAndroidVersionAtLeast(33)&&Screen.CheckSelfPermission(Manifest.Permission.PostNotifications)!=Permission.Granted)
            Screen.RequestPermissions([Manifest.Permission.PostNotifications],NOTICE_REQUEST);

        Owner.StartForegroundService(new Intent(Owner,typeof(LinkService)));

    }
    // Starts the background work, always from the visible screen.

    public void SetServiceStopped()
    {

        Owner.StopService(new Intent(Owner,typeof(LinkService)));

    }
    // Stops the background work.

    public bool IsBatteryFree()
    {

        return (Owner.GetSystemService(Context.PowerService) as PowerManager)?.IsIgnoringBatteryOptimizations(Owner.PackageName)??true;

    }
    // Reads the choice of the user.

    public void SetBatteryAsked()
    {

        try
        {

            GetScreen().StartActivity(new Intent(Settings.ActionRequestIgnoreBatteryOptimizations,global::Android.Net.Uri.Parse("package:"+Owner.PackageName)));

        }
        catch(ActivityNotFoundException)
        {

            GetScreen().StartActivity(new Intent(Settings.ActionSettings));

        }

    }
    // Opens the question of Android.

    //[Section Tailscale]

    public bool IsTailscaleInstalled()
    {

        return Owner.PackageManager!.GetLaunchIntentForPackage(TAILSCALE) is not null;

    }
    // Looks for the application.

    public async Task SetTailscaleInstalledAsync(Action<int> Progress)
    {

        MainActivity Screen=GetScreen();

        if(!await PackageSetup.SetAllowedAsync(Screen))
            throw new System.IO.IOException("Android n'autorise pas ScipIA à installer une application. Accepte, ou passe par le Play Store.");

        string FilePath=System.IO.Path.Combine(Owner.CacheDir!.AbsolutePath,"tailscale.apk");

        // Android would cut the download with the screen
        Screen.Window!.AddFlags(WindowManagerFlags.KeepScreenOn);

        try
        {

            using HttpClient Client=new HttpClient();
            await PackageDownload.TAILSCALE.SetSavedAsync(Client,FilePath,Progress,CancellationToken.None);
            await PackageSetup.SetInstalledAsync(Screen,FilePath,TAILSCALE);

        }
        finally
        {

            Screen.Window!.ClearFlags(WindowManagerFlags.KeepScreenOn);
            System.IO.File.Delete(FilePath);

        }

    }
    // Downloads, checks, then gives the file to Android.

    public void SetTailscaleOpened()
    {

        Intent? Opening=Owner.PackageManager!.GetLaunchIntentForPackage(TAILSCALE);

        if(Opening is not null)
            GetScreen().StartActivity(Opening);

    }
    // Opens the application.

    public void SetStoreOpened()
    {

        try
        {

            GetScreen().StartActivity(new Intent(Intent.ActionView,global::Android.Net.Uri.Parse("market://details?id="+TAILSCALE)));

        }
        catch(ActivityNotFoundException)
        {

            GetScreen().StartActivity(new Intent(Intent.ActionView,global::Android.Net.Uri.Parse("https://play.google.com/store/apps/details?id="+TAILSCALE)));

        }

    }
    // Opens the store, or its page in the browser.

    //[Section Update]

    public int VersionNumber=>Owner.PackageManager!.GetPackageInfo(Owner.PackageName!,0)?.VersionCode??0;
    public string UpdatePath=>System.IO.Path.Combine(Owner.CacheDir!.AbsolutePath,"scipia.apk");

    public async Task SetUpdateInstalledAsync()
    {

        MainActivity Screen=GetScreen();

        try
        {

            if(!await PackageSetup.SetAllowedAsync(Screen))
                throw new System.IO.IOException("Android n'autorise pas ScipIA à installer sa mise à jour.");

            // Android refuses a file that is not signed with the key of this application
            await PackageSetup.SetInstalledAsync(Screen,UpdatePath,Owner.PackageName!);

        }
        finally
        {

            System.IO.File.Delete(UpdatePath);

        }

    }
    // Asks Android to replace this version.

    //[Section Lock]

    public Task<bool> IsUnlockedAsync()
    {

        MainActivity Screen=GetScreen();
        KeyguardManager Guard=(KeyguardManager)Owner.GetSystemService(Context.KeyguardService)!;

        if(!Guard.IsDeviceSecure)
            throw new InvalidOperationException("Protège d'abord ton téléphone par un code ou une empreinte, dans les paramètres d'Android.");

        TaskCompletionSource<bool> Answer=new TaskCompletionSource<bool>();

        if(OperatingSystem.IsAndroidVersionAtLeast(30))
        {

            BiometricPrompt Prompt=new BiometricPrompt.Builder(Screen)
                .SetTitle("Ouvrir ScipIA")
                .SetAllowedAuthenticators((int)(BiometricManagerAuthenticators.BiometricStrong|BiometricManagerAuthenticators.DeviceCredential))
                .Build();
            Prompt.Authenticate(new CancellationSignal(),Screen.MainExecutor!,new UnlockCallback(Answer));

            return Answer.Task;

        }

        Intent? Question=Guard.CreateConfirmDeviceCredentialIntent("Ouvrir ScipIA",null);

        if(Question is null)
            return Task.FromResult(false);

        void SetResult(int Request,Result Code,Intent? Data)
        {

            if(Request!=UNLOCK_REQUEST)
                return;

            Screen.ActivityResult-=SetResult;
            Answer.TrySetResult(Code==Result.Ok);

        }
        // Receives the answer of the older versions of Android.

        Screen.ActivityResult+=SetResult;
        Screen.StartActivityForResult(Question,UNLOCK_REQUEST);

        return Answer.Task;

    }
    // Asks for the fingerprint, the face or the code of the phone.

    private class UnlockCallback : BiometricPrompt.AuthenticationCallback
    {

        private readonly TaskCompletionSource<bool> Answer;

        public UnlockCallback(TaskCompletionSource<bool> Answer)
        {

            this.Answer=Answer;

        }
        // Keeps the waiting task.

        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? Result)
        {

            Answer.TrySetResult(true);

        }
        // The owner is here.

        public override void OnAuthenticationError(BiometricErrorCode Code,ICharSequence? Text)
        {

            Answer.TrySetResult(false);

        }
        // Closed or refused. A finger badly read is not an error, Android goes on by itself.

    }

}
