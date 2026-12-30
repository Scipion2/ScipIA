// Keeps the keys of the phones unreadable for the other users of the computer.

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace ScipIA.Link;

public static class SecretProtector
{

    // Never shows a window of the system
    private const int NO_WINDOW=1;

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlock
    {

        public int Size;
        public IntPtr Data;

    }

    [DllImport("crypt32.dll",SetLastError=true,CharSet=CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref DataBlock Input,string? Description,IntPtr Entropy,IntPtr Reserved,IntPtr Prompt,int Flags,out DataBlock Output);

    [DllImport("crypt32.dll",SetLastError=true,CharSet=CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref DataBlock Input,IntPtr Description,IntPtr Entropy,IntPtr Reserved,IntPtr Prompt,int Flags,out DataBlock Output);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr Data);

    public static void SetSaved(string FilePath,byte[] Text)
    {

        string TemporaryPath=FilePath+".tmp";
        File.WriteAllBytes(TemporaryPath,OperatingSystem.IsWindows()?GetConverted(Text,true):Text);

        if(!OperatingSystem.IsWindows())
            File.SetUnixFileMode(TemporaryPath,UnixFileMode.UserRead|UnixFileMode.UserWrite);

        File.Move(TemporaryPath,FilePath,true);

    }
    // Writes a secret file, tied to the Windows account or reserved to the Linux user.

    public static byte[]? GetSaved(string FilePath)
    {

        if(!File.Exists(FilePath))
            return null;

        byte[] Bytes=File.ReadAllBytes(FilePath);

        return OperatingSystem.IsWindows()?GetConverted(Bytes,false):Bytes;

    }
    // Reads a secret file, or returns null when it does not exist.

    private static byte[] GetConverted(byte[] Bytes,bool IsProtecting)
    {

        GCHandle Pin=GCHandle.Alloc(Bytes,GCHandleType.Pinned);
        DataBlock Output=default;

        try
        {

            DataBlock Input=new DataBlock { Size=Bytes.Length,Data=Pin.AddrOfPinnedObject() };
            bool IsDone=IsProtecting
                ?CryptProtectData(ref Input,null,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,NO_WINDOW,out Output)
                :CryptUnprotectData(ref Input,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,NO_WINDOW,out Output);

            if(!IsDone)
                throw new CryptographicException(Marshal.GetLastPInvokeError());

            byte[] Result=new byte[Output.Size];
            Marshal.Copy(Output.Data,Result,0,Output.Size);

            return Result;

        }
        finally
        {

            Pin.Free();

            if(Output.Data!=IntPtr.Zero)
                LocalFree(Output.Data);

        }

    }
    // Calls the protection of Windows, tied to the current account.

}
