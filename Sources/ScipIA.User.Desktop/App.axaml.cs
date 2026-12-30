// Starts the desktop interface of ScipIA and shows a clear message when it cannot open.
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using ScipIA.Api;
using ScipIA.User.Desktop.Views;

namespace ScipIA.User.Desktop;

public class App : Application
{

    public override void Initialize()
    {

        AvaloniaXamlLoader.Load(this);

    }
    // Loads the colors, fonts and styles.

    public override void OnFrameworkInitializationCompleted()
    {

        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime Desktop)
            Desktop.MainWindow=GetFirstWindow();

        base.OnFrameworkInitializationCompleted();

    }
    // Opens the first window.

    private static Window GetFirstWindow()
    {

        try
        {

            return new MainWindow(ScipiaSession.GetSession(AppContext.BaseDirectory));

        }
        catch(Exception Error)
        {

            TextBlock Message=new TextBlock { Text="ScipIA ne peut pas démarrer.\n\n"+Error.Message,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(28) };

            return new Window { Title="ScipIA",Width=520,Height=220,Content=Message };

        }

    }
    // Returns the main window, or a window explaining the problem.

}

public static class Program
{

    [STAThread]
    public static int Main(string[] Arguments)
    {

        return AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(Arguments);

    }
    // Runs the interface until the last window closes.

}
