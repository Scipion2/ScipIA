// Official files of the engine and of the tools, with their hashes.

using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Platform;

namespace ScipIA.Core.Network;

// The hash is a SHA-256 or a SHA-512, its length tells which one
public record InstallFile(string Address,string FileName,long Size,string Hash);

public record InstallProgress(string FileName,long Received,long Total);

public static class InstallCatalog
{

    public const string ENGINE_ID="moteur";
    public const long ENGINE_SIZE=900000000;
    public const long SMALL_ENGINE_SIZE=40000000;
    public const string DOTNET_ID="dotnet";
    public const string GCC_ID="gcc";

    public static readonly InstallFile DOTNET=new InstallFile("https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.405/dotnet-sdk-10.0.405-win-x64.zip",
        "dotnet-sdk-10.0.405-win-x64.zip",303609984,
        "0f6f74b00a3a610520f722ae54ef00fdd5039df797eae23f42ed705a0d7d156759ca4aedbf888f5039d60d75e9a547e330e03e3f73a567a06c519fb09237c282");
    public static readonly InstallFile GCC=new InstallFile("https://github.com/brechtsanders/winlibs_mingw/releases/download/16.1.0posix-14.0.0-ucrt-r3/winlibs-x86_64-posix-seh-gcc-16.1.0-mingw-w64ucrt-14.0.0-r3.zip",
        "winlibs-x86_64-posix-seh-gcc-16.1.0-mingw-w64ucrt-14.0.0-r3.zip",272687771,
        "4273565109cd8ab8ecef1b0dc2a56fd7f5c7ee0885840a1c011b9325160ec0c3");

    // Fixed version, so everybody installs the engine that was chosen for ScipIA
    private const string ENGINE_TAG="b11785";
    private const string ENGINE_API="https://api.github.com/repos/ggml-org/llama.cpp/releases/tags/"+ENGINE_TAG;

    public static async Task<List<InstallFile>> GetEngineFilesAsync(Downloader Source,CancellationToken Cancellation)
    {

        return GetEngineFiles(await Source.GetTextAsync(ENGINE_API,Cancellation),HardwareReader.GetGraphics());

    }
    // Asks GitHub for the archives of the engine and their hashes.

    public static List<InstallFile> GetEngineFiles(string Release,string Graphics)
    {

        // CUDA 12.4 covers old and recent NVIDIA cards, the second archive holds its libraries
        string[] Names=Graphics=="cuda"?["llama-"+ENGINE_TAG+"-bin-win-cuda-12.4-x64.zip","cudart-llama-bin-win-cuda-12.4-x64.zip"]:["llama-"+ENGINE_TAG+"-bin-win-"+Graphics+"-x64.zip"];
        List<InstallFile> Files=new List<InstallFile>();
        JsonArray Assets=JsonNode.Parse(Release)?["assets"] as JsonArray??new JsonArray();

        for(int NameIndex=0;NameIndex<Names.Length;NameIndex++)
        {

            for(int Index=0;Index<Assets.Count;Index++)
            {

                string Digest=Assets[Index]?["digest"]?.GetValue<string>()??"";

                if(Assets[Index]?["name"]?.GetValue<string>()==Names[NameIndex]&&Digest.StartsWith("sha256:",StringComparison.Ordinal))
                    Files.Add(new InstallFile(Assets[Index]!["browser_download_url"]!.GetValue<string>(),Names[NameIndex],Assets[Index]!["size"]!.GetValue<long>(),Digest.Substring(7)));

            }

        }

        if(Files.Count!=Names.Length)
            throw new InvalidOperationException("GitHub ne propose plus la version "+ENGINE_TAG+" de llama.cpp.");

        return Files;

    }
    // Reads the archives in the description of a release.

}
