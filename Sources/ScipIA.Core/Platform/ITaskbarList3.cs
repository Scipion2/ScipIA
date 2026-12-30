// Functions of the Windows taskbar, in the order fixed by Windows.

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
