// Prevents Windows from sleeping during a long generation.

using System;
using System.Runtime.InteropServices;

namespace ScipIA.Core.Platform;

public class SleepBlocker : IDisposable
{

    private const uint SIMPLE_REASON=1;
    private const int SYSTEM_REQUIRED=1;

    // Reserved keeps the size of the native union, larger than the simple text
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct ReasonContext
    {

        public uint Version;
        public uint Flags;
        public IntPtr Reason;
        public IntPtr Reserved1;
        public IntPtr Reserved2;

    }

    [DllImport("kernel32.dll",SetLastError=true)]
    private static extern IntPtr PowerCreateRequest(ref ReasonContext Context);

    [DllImport("kernel32.dll",SetLastError=true)]
    private static extern bool PowerSetRequest(IntPtr Handle,int RequestType);

    [DllImport("kernel32.dll",SetLastError=true)]
    private static extern bool CloseHandle(IntPtr Handle);

    private IntPtr Handle=IntPtr.Zero;

    public bool IsActive { get; }

    public SleepBlocker()
    {

        // Linux will get its own implementation with the port
        if(!OperatingSystem.IsWindows())
            return;

        IntPtr Text=Marshal.StringToHGlobalUni("ScipIA génère un projet");

        try
        {

            ReasonContext Context=new ReasonContext { Version=0,Flags=SIMPLE_REASON,Reason=Text };
            Handle=PowerCreateRequest(ref Context);
            IsActive=Handle!=IntPtr.Zero&&Handle!=new IntPtr(-1)&&PowerSetRequest(Handle,SYSTEM_REQUIRED);

        }
        finally
        {

            Marshal.FreeHGlobal(Text);

        }

    }
    // Asks the system to stay awake. The screen may still turn off.

    public void Dispose()
    {

        if(Handle!=IntPtr.Zero&&Handle!=new IntPtr(-1))
            CloseHandle(Handle);

        Handle=IntPtr.Zero;

    }
    // Lets the system sleep again.

}
