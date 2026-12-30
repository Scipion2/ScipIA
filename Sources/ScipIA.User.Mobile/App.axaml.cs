// Starts the interface of the phone.

using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace ScipIA.User.Mobile;

public class App : Application
{

    // Filled by the Android project before the interface starts
    public static IPhoneSystem? Phone { get; set; }

    public override void Initialize()
    {

        AvaloniaXamlLoader.Load(this);

    }
    // Loads the colors, fonts and styles.

    public override void OnFrameworkInitializationCompleted()
    {

        // The activity can be created several times during the life of the application
        if(ApplicationLifetime is IActivityApplicationLifetime Activity)
            Activity.MainViewFactory=()=>new MainView(Phone!);
        else if(ApplicationLifetime is ISingleViewApplicationLifetime Single)
            Single.MainView=new MainView(Phone!);

        base.OnFrameworkInitializationCompleted();

    }
    // Opens the only view.

}
