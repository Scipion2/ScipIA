// Android application, started before any screen.

using System;
using Android.App;
using Android.Runtime;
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
