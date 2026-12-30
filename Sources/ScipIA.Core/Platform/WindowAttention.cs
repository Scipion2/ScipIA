// Makes the taskbar button blink when ScipIA waits for the user.

using System;
using System.Runtime.InteropServices;

namespace ScipIA.Core.Platform;

public static class WindowAttention
{

    // Blinks the taskbar button until the window comes to the front
    private const uint TRAY_UNTIL_FOREGROUND=2|12;

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {

        public uint Size;
        public IntPtr Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;

    }

    [DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FlashInfo Info);

    public static void SetRequested(IntPtr Window)
    {

        // Linux will get its own implementation with the port
        if(!OperatingSystem.IsWindows()||Window==IntPtr.Zero)
            return;

        FlashInfo Info=new FlashInfo { Size=(uint)Marshal.SizeOf<FlashInfo>(),Window=Window,Flags=TRAY_UNTIL_FOREGROUND,Count=uint.MaxValue };
        FlashWindowEx(ref Info);

    }
    // Asks for the attention of the user without taking the focus.

}
