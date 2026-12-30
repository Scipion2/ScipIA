// Installs the models and the tools in the folders of ScipIA.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Engine;
using ScipIA.Core.Platform;
using ScipIA.Core.Storage;

namespace ScipIA.Core.Network;

public class Installer
{

    private readonly AppPaths Paths;
    private readonly OnlineGate Gate;

    public Installer(AppPaths Paths,OnlineGate Gate)
    {

        this.Paths=Paths;
        this.Gate=Gate;

    }
    // Keeps the folders and the gate.

    public async Task SetModelInstalledAsync(string ProfileId,Action<InstallProgress> Progress,CancellationToken Cancellation)
    {

        InstallFile Source=ModelAdvisor.GetOffer(ProfileId)?.Source??throw new ArgumentException("Aucun téléchargement connu pour "+ProfileId);
        using SleepBlocker Awake=new SleepBlocker();
        using Downloader Client=new Downloader(Gate);
        await Client.SetDownloadedAsync(Source,Path.Combine(Paths.Models,Source.FileName),Progress,Cancellation);

    }
    // Installs a model in the Modeles folder.

    public async Task SetEngineInstalledAsync(Action<InstallProgress> Progress,CancellationToken Cancellation)
    {

        using SleepBlocker Awake=new SleepBlocker();
        using Downloader Client=new Downloader(Gate);
        List<InstallFile> Files=await InstallCatalog.GetEngineFilesAsync(Client,Cancellation);
        List<string> Archives=new List<string>();

        for(int Index=0;Index<Files.Count;Index++)
        {

            string ArchivePath=Path.Combine(Paths.Tools,Files[Index].FileName);
            await Client.SetDownloadedAsync(Files[Index],ArchivePath,Progress,Cancellation);
            Archives.Add(ArchivePath);

        }

        await Task.Run(()=>SetArchivesExtracted(Archives,Path.Combine(Paths.Tools,"llama")),Cancellation);

    }
    // Installs llama.cpp, with the CUDA libraries for an NVIDIA card, in the Outils folder.

    public async Task SetToolInstalledAsync(InstallFile Source,string FolderName,Action<InstallProgress> Progress,CancellationToken Cancellation)
    {

        using SleepBlocker Awake=new SleepBlocker();
        using Downloader Client=new Downloader(Gate);
        string ArchivePath=Path.Combine(Paths.Tools,Source.FileName);
        await Client.SetDownloadedAsync(Source,ArchivePath,Progress,Cancellation);
        await Task.Run(()=>SetToolExtracted(ArchivePath,Path.Combine(Paths.Tools,FolderName)),Cancellation);

    }
    // Installs a tool made of one archive.

    public static void SetToolExtracted(string ArchivePath,string TargetFolder)
    {

        string PartialFolder=TargetFolder+".partiel";

        if(Directory.Exists(PartialFolder))
            Directory.Delete(PartialFolder,true);

        // Renamed at the end only: a cut never leaves a tool that looks ready
        ZipFile.ExtractToDirectory(ArchivePath,PartialFolder);

        if(Directory.Exists(TargetFolder))
            Directory.Delete(TargetFolder,true);

        Directory.Move(PartialFolder,TargetFolder);
        File.Delete(ArchivePath);

    }
    // Extracts a checked archive into its own folder, then removes it.

    public static void SetArchivesExtracted(List<string> Archives,string TargetFolder)
    {

        // Libraries first and program last: a partial extraction is never taken for a ready engine
        for(int Index=Archives.Count-1;Index>=0;Index--)
            ZipFile.ExtractToDirectory(Archives[Index],TargetFolder,true);

        for(int Index=0;Index<Archives.Count;Index++)
            File.Delete(Archives[Index]);

    }
    // Extracts checked archives into one folder, then removes them.

}
