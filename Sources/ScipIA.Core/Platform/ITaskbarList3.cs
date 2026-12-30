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

    // Unused: adds a window to the taskbar
    [PreserveSig] int AddTab(IntPtr Window);

    // Unused: removes a window from the taskbar
    [PreserveSig] int DeleteTab(IntPtr Window);

    // Unused: shows a button as active
    [PreserveSig] int ActivateTab(IntPtr Window);

    // Unused: marks a button as active
    [PreserveSig] int SetActiveAlt(IntPtr Window);

    // Unused: announces a full screen window
    [PreserveSig] int MarkFullscreenWindow(IntPtr Window,int IsFullscreen);

    // Unused: fills the progress bar
    [PreserveSig] int SetProgressValue(IntPtr Window,ulong Completed,ulong Total);

    // Unused: chooses the kind of progress bar
    [PreserveSig] int SetProgressState(IntPtr Window,int Flags);

    // Unused: announces a tab of the window
    [PreserveSig] int RegisterTab(IntPtr Tab,IntPtr Window);

    // Unused: forgets a tab
    [PreserveSig] int UnregisterTab(IntPtr Tab);

    // Unused: moves a tab
    [PreserveSig] int SetTabOrder(IntPtr Tab,IntPtr InsertBefore);

    // Unused: chooses the active tab
    [PreserveSig] int SetTabActive(IntPtr Tab,IntPtr Window,uint Reserved);

    // Unused: adds buttons under the thumbnail
    [PreserveSig] int ThumbBarAddButtons(IntPtr Window,uint Count,IntPtr Buttons);

    // Unused: changes these buttons
    [PreserveSig] int ThumbBarUpdateButtons(IntPtr Window,uint Count,IntPtr Buttons);

    // Unused: gives the pictures of these buttons
    [PreserveSig] int ThumbBarSetImageList(IntPtr Window,IntPtr Images);

    // Places an icon on the taskbar button, or removes it when the icon is zero
    [PreserveSig] int SetOverlayIcon(IntPtr Window,IntPtr Icon,[MarshalAs(UnmanagedType.LPWStr)] string? Description);

}
