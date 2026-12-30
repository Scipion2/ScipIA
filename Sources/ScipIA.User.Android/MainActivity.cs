// Android entry points of ScipIA: the application and its only main screen.
using System;
using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Avalonia.Android;
using ScipIA.User.Mobile;

namespace ScipIA.User.Android;

[Application]
public class ScipiaApplication : AvaloniaAndroidApplication<App>
{

    protected ScipiaApplication(IntPtr Reference,JniHandleOwnership Transfer) : base(Reference,Transfer)
    {
    }
    // Required by Android.

    public override void OnCreate()
    {

        App.Phone=new PhoneSystem(this);
        base.OnCreate();

    }
    // Gives the phone to the interface before it starts.

}

[Activity(Label="ScipIA",MainLauncher=true,Theme="@style/ScipiaTheme",LaunchMode=LaunchMode.SingleTask,WindowSoftInputMode=SoftInput.AdjustResize,ScreenOrientation=ScreenOrientation.Portrait,ConfigurationChanges=ConfigChanges.Orientation|ConfigChanges.ScreenSize|ConfigChanges.UiMode|ConfigChanges.KeyboardHidden|ConfigChanges.Density|ConfigChanges.FontScale)]
public class MainActivity : AvaloniaMainActivity
{

    // A short absence, such as reading a message, does not ask for the code again
    private const long LOCK_DELAY_MILLISECONDS=60000;
    private const long PROMPT_PAUSE_MILLISECONDS=1500;

    private long HiddenAt;
    private long PromptEnd;

    public static MainActivity? Current { get; private set; }

    protected override void OnCreate(Bundle? State)
    {

        base.OnCreate(State);
        Current=this;

        // The list of recent applications must not show the code of a project
        if(OperatingSystem.IsAndroidVersionAtLeast(33))
            SetRecentsScreenshotEnabled(false);

    }
    // Prepares the screen.

    protected override async void OnResume()
    {

        base.OnResume();
        Current=this;

        if(Content is not MainView View)
            return;

        if(HiddenAt>0&&SystemClock.ElapsedRealtime()-HiddenAt>LOCK_DELAY_MILLISECONDS)
            View.SetLocked();

        HiddenAt=0;

        // Closing the question of Android resumes this screen: it must not come back in a loop
        if(View.IsLocked&&SystemClock.ElapsedRealtime()-PromptEnd<PROMPT_PAUSE_MILLISECONDS)
            return;

        await View.SetUnlockedAsync();
        PromptEnd=SystemClock.ElapsedRealtime();

    }
    // Asks for the code after a long absence.

    protected override void OnStop()
    {

        // The camera of ScipIA covers this screen without leaving the application
        HiddenAt=ScanActivity.IsOpen?0:SystemClock.ElapsedRealtime();
        (Content as MainView)?.SetHidden();
        base.OnStop();

    }
    // Remembers when the screen was left.

    protected override void OnDestroy()
    {

        if(Current==this)
            Current=null;

        base.OnDestroy();

    }
    // Forgets the screen.

}
