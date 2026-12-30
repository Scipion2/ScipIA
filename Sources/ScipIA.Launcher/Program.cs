// Small program of the Launcher folder: it opens the ScipIA window kept in App.

using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace ScipIA.Launcher;

public static class Program
{

    private const uint ERROR_ICON=0x10;

    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr Owner,string Text,string Title,uint Options);

    public static int Main()
    {

        string AppPath=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","App","Windows","ScipIA.User.Desktop.exe"));

        try
        {

            ProcessStartInfo Info=new ProcessStartInfo(AppPath) { UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(AppPath)! };
            using Process? App=Process.Start(Info);

            return 0;

        }
        catch(Exception Error)
        {

            // Without a console, a message box is the only way to explain the problem
            MessageBoxW(IntPtr.Zero,"Impossible d'ouvrir "+AppPath+"\n\n"+Error.Message+"\n\nLance Compiler-ScipIA.cmd pour recréer l'application.","ScipIA",ERROR_ICON);

            return 1;

        }

    }
    // Opens ScipIA, or explains why it cannot.

}
