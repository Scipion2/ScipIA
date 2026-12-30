// Entry point of the desktop application.

using System;
using Avalonia;
using Avalonia.Controls;

namespace ScipIA.User.Desktop;

public static class Program
{

    [STAThread]
    public static int Main(string[] Arguments)
    {

        return AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(Arguments);

    }
    // Runs the interface until the last window closes.

}
