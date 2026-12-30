// Puts a small state icon on the Windows taskbar button of ScipIA.
using System;
using System.Runtime.InteropServices;

namespace ScipIA.Core.Platform;

// Windows finds these functions by their position, so the unused ones must stay in this order
[ComImport,Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ITaskbarList3
{

    // Prepares the object
    [PreserveSig] int HrInit();

    // Unused, from the first version of the interface
    [PreserveSig] int AddTab(IntPtr Window);
    [PreserveSig] int DeleteTab(IntPtr Window);
    [PreserveSig] int ActivateTab(IntPtr Window);
    [PreserveSig] int SetActiveAlt(IntPtr Window);

    // Unused, from the second version
    [PreserveSig] int MarkFullscreenWindow(IntPtr Window,int IsFullscreen);

    // Unused, progress bar and thumbnails
    [PreserveSig] int SetProgressValue(IntPtr Window,ulong Completed,ulong Total);
    [PreserveSig] int SetProgressState(IntPtr Window,int Flags);
    [PreserveSig] int RegisterTab(IntPtr Tab,IntPtr Window);
    [PreserveSig] int UnregisterTab(IntPtr Tab);
    [PreserveSig] int SetTabOrder(IntPtr Tab,IntPtr InsertBefore);
    [PreserveSig] int SetTabActive(IntPtr Tab,IntPtr Window,uint Reserved);
    [PreserveSig] int ThumbBarAddButtons(IntPtr Window,uint Count,IntPtr Buttons);
    [PreserveSig] int ThumbBarUpdateButtons(IntPtr Window,uint Count,IntPtr Buttons);
    [PreserveSig] int ThumbBarSetImageList(IntPtr Window,IntPtr Images);

    // Places an icon on the taskbar button, or removes it when the icon is zero
    [PreserveSig] int SetOverlayIcon(IntPtr Window,IntPtr Icon,[MarshalAs(UnmanagedType.LPWStr)] string? Description);

}

public class TaskbarBadge : IDisposable
{

    private const int SMALL_ICON_WIDTH=49;
    private const uint ICON_VERSION=0x00030000;
    private static readonly Guid TASKBAR_CLASS=new Guid("56FDF344-FD6D-11D0-958A-006097C9A090");

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int Index);

    [DllImport("user32.dll",SetLastError=true)]
    private static extern IntPtr CreateIconFromResourceEx(byte[] Data,uint Size,bool IsIcon,uint Version,int Width,int Height,uint Flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr Icon);

    private ITaskbarList3? Taskbar;
    private IntPtr Icon=IntPtr.Zero;

    public static int GetIconSize()
    {

        int Size=OperatingSystem.IsWindows()?GetSystemMetrics(SMALL_ICON_WIDTH):16;

        return Size<=16?16:Size<=20?20:Size<=24?24:32;

    }
    // Returns the picture size that fits the scale of the screen.

    public bool SetShown(IntPtr Window,byte[]? Picture,string Description)
    {

        if(!OperatingSystem.IsWindows()||Window==IntPtr.Zero)
            return false;

        try
        {

            Taskbar??=GetTaskbar();
            IntPtr NewIcon=Picture is null?IntPtr.Zero:CreateIconFromResourceEx(Picture,(uint)Picture.Length,true,ICON_VERSION,0,0,0);

            if(Picture is not null&&NewIcon==IntPtr.Zero)
                return false;

            bool IsAccepted=Taskbar.SetOverlayIcon(Window,NewIcon,Description)>=0;

            // Windows keeps its own copy, so the previous icon can be released
            if(Icon!=IntPtr.Zero)
                DestroyIcon(Icon);

            Icon=NewIcon;

            return IsAccepted;

        }
        catch(Exception Error) when(Error is COMException or InvalidCastException)
        {

            // Explorer may be restarting: the object is created again at the next attempt
            Taskbar=null;

            return false;

        }

    }
    // Shows a PNG picture on the taskbar button, or removes it. Returns true when Windows accepted.

    private static ITaskbarList3 GetTaskbar()
    {

        if(!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();

        ITaskbarList3 Created=(ITaskbarList3)Activator.CreateInstance(Type.GetTypeFromCLSID(TASKBAR_CLASS)!)!;
        Marshal.ThrowExceptionForHR(Created.HrInit());

        return Created;

    }
    // Connects to the Windows taskbar.

    public void Dispose()
    {

        if(Icon!=IntPtr.Zero)
            DestroyIcon(Icon);

        Icon=IntPtr.Zero;

    }
    // Releases the last icon.

}
