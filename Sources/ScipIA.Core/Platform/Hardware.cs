// Reads the graphics card and the memory of the computer, without administrator rights.
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace ScipIA.Core.Platform;

public class Hardware
{

    // A card under this size shares the memory of the computer, or is too small to help
    public const long SMALL_CARD=1500000000;

    // In bytes
    public long Memory { get; set; }
    public string CardName { get; set; }="";
    public long CardMemory { get; set; }

    // Kind of engine that fits the card: cuda, vulkan or cpu
    public string Graphics { get; set; }="cpu";

    public bool HasCard=>Graphics!="cpu"&&CardMemory>=SMALL_CARD;

    public string GetCardText()
    {

        string Name=CardName==""?"aucune carte reconnue":CardName;

        if(!HasCard)
            return Name+", pas de mémoire dédiée utile : les modèles tournent sur le processeur";

        return Name+", "+Math.Round(CardMemory/1073741824.0,1).ToString("0.#").Replace('.',',')+" Go dédiés, moteur "+(Graphics=="cuda"?"NVIDIA (CUDA)":"Vulkan");

    }
    // Describes the card for the user.

    public string GetMemoryText()
    {

        return Math.Round(Memory/1073741824.0)+" Go";

    }
    // Describes the memory with the figure printed on the box.

}

public static class HardwareReader
{

    private const uint NVIDIA_VENDOR=0x10DE;
    private const uint SOFTWARE_FLAG=2;

    // Positions of the functions in the tables of DXGI
    private const int ENUM_ADAPTERS=12;
    private const int GET_DESCRIPTION=10;
    private const int RELEASE=2;

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct AdapterDescription
    {

        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]
        public string Name;
        public uint Vendor;
        public uint Device;
        public uint SubSystem;
        public uint Revision;
        public nuint DedicatedVideoMemory;
        public nuint DedicatedSystemMemory;
        public nuint SharedSystemMemory;
        public long Identifier;
        public uint Flags;

    }
    // Same layout as DXGI_ADAPTER_DESC1.

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAdapters(IntPtr Factory,uint Index,out IntPtr Adapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDescription(IntPtr Adapter,out AdapterDescription Description);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint Release(IntPtr Target);

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid Kind,out IntPtr Factory);

    public static string GetGraphics()
    {

        if(!OperatingSystem.IsWindows())
            return File.Exists("/proc/driver/nvidia/version")?"cuda":Directory.Exists("/usr/share/vulkan/icd.d")?"vulkan":"cpu";

        string System32=Environment.GetFolderPath(Environment.SpecialFolder.System);

        // These libraries come with the drivers: NVIDIA first, then any other recent card
        if(File.Exists(Path.Combine(System32,"nvcuda.dll")))
            return "cuda";

        return File.Exists(Path.Combine(System32,"vulkan-1.dll"))?"vulkan":"cpu";

    }
    // Finds which engine fits the drivers of this computer.

    public static Hardware GetHardware()
    {

        Hardware Result=new Hardware { Memory=GC.GetGCMemoryInfo().TotalAvailableMemoryBytes,Graphics=GetGraphics() };

        try
        {

            if(OperatingSystem.IsWindows())
                SetWindowsCard(Result);
            else
                SetLinuxCard(Result);

        }
        catch(Exception Error) when(Error is DllNotFoundException or EntryPointNotFoundException or IOException or UnauthorizedAccessException)
        {

            // An unknown card is not a failure: the models are then chosen for the processor
            Result.CardMemory=0;

        }

        return Result;

    }
    // Reads everything once. Takes a few milliseconds.

    private static TFunction GetFunction<TFunction>(IntPtr Target,int Position) where TFunction : Delegate
    {

        return Marshal.GetDelegateForFunctionPointer<TFunction>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(Target),Position*IntPtr.Size));

    }
    // Returns a function of a COM object by its position.

    private static void SetWindowsCard(Hardware Result)
    {

        // IDXGIFactory1
        Guid Kind=new Guid("770aae78-f26f-4dba-a829-253c83d1b387");

        if(CreateDXGIFactory1(ref Kind,out IntPtr Factory)<0)
            return;

        try
        {

            EnumAdapters GetNext=GetFunction<EnumAdapters>(Factory,ENUM_ADAPTERS);

            for(uint Index=0;GetNext(Factory,Index,out IntPtr Adapter)>=0;Index++)
            {

                int Code=GetFunction<GetDescription>(Adapter,GET_DESCRIPTION)(Adapter,out AdapterDescription Card);
                GetFunction<Release>(Adapter,RELEASE)(Adapter);

                // The CUDA engine only sees NVIDIA cards
                if(Code<0||(Card.Flags&SOFTWARE_FLAG)!=0||Result.Graphics=="cuda"&&Card.Vendor!=NVIDIA_VENDOR)
                    continue;

                if(Result.CardName==""||(long)Card.DedicatedVideoMemory>Result.CardMemory)
                {

                    Result.CardName=Card.Name.Trim();
                    Result.CardMemory=(long)Card.DedicatedVideoMemory;

                }

            }

        }
        finally
        {

            GetFunction<Release>(Factory,RELEASE)(Factory);

        }

    }
    // Keeps the card with the most memory among those the engine can use.

    private static void SetLinuxCard(Hardware Result)
    {

        if(!Directory.Exists("/sys/class/drm"))
            return;

        string[] Cards=Directory.GetDirectories("/sys/class/drm","card*");

        for(int Index=0;Index<Cards.Length;Index++)
        {

            // Only published by the AMD driver
            string MemoryFile=Path.Combine(Cards[Index],"device","mem_info_vram_total");

            if(File.Exists(MemoryFile)&&long.TryParse(File.ReadAllText(MemoryFile).Trim(),out long Size)&&Size>Result.CardMemory)
            {

                Result.CardName="Carte AMD";
                Result.CardMemory=Size;

            }

        }

    }
    // Reads the memory of an AMD card. An NVIDIA card is not measured yet under Linux.

}
