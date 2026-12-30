// Check of this computer, and installation of what is missing.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Compilers;
using ScipIA.Core.Engine;
using ScipIA.Core.Network;
using ScipIA.Core.Platform;

namespace ScipIA.Api;

public partial class ScipiaSession
{

    // Free space kept on the disk after a download, in GB
    private const double FREE_MARGIN=5;

    //[Section Diagnostics]

    public async Task<List<Diagnostic>> GetDiagnosticsAsync(CancellationToken Cancellation)
    {

        // A check asked by the user must see a file copied one second ago
        Catalog.SetFilesForgotten();

        List<Diagnostic> Results=new List<Diagnostic>();
        string? ServerPath=Engine is LlamaServerEngine Local?Local.GetServerPath():null;
        string? GccPath=new CCompiler(Paths).GetCompilerPath();
        DriveInfo Drive=new DriveInfo(Path.GetPathRoot(Paths.Root)!);
        double FreeSpace=Drive.AvailableFreeSpace/1e9;
        bool IsWindows=OperatingSystem.IsWindows();
        List<ModelAdvice> Advices=ModelAdvisor.GetAdvices(Computer,Catalog.IsInstalled);

        // An engine copied from another computer can be made for a card that is not here
        bool IsForeign=IsWindows&&ServerPath is not null&&Computer.Graphics!="cuda"&&File.Exists(Path.Combine(Path.GetDirectoryName(ServerPath)!,"ggml-cuda.dll"));

        Results.Add(new Diagnostic { Name="Carte graphique",IsReady=true,Detail=Computer.GetCardText() });
        Results.Add(new Diagnostic { Name="Mémoire",IsReady=Advices.Count>0,Detail=Computer.GetMemoryText()+(Advices.Count>0?"":", trop peu pour faire tourner un modèle") });
        Results.Add(new Diagnostic
        {

            Name="Moteur llama-server",
            IsReady=ServerPath is not null&&!IsForeign,
            Detail=IsForeign?"prévu pour une carte NVIDIA, absente de ce PC":ServerPath??"absent",
            InstallId=(ServerPath is null||IsForeign)&&IsWindows?InstallCatalog.ENGINE_ID:null,
            InstallSize=Computer.Graphics=="cuda"?InstallCatalog.ENGINE_SIZE:InstallCatalog.SMALL_ENGINE_SIZE

        });

        for(int Index=0;Index<Advices.Count;Index++)
        {

            ModelAdvice Advice=Advices[Index];
            double Missing=Advice.Offer.Source.Size/1e9+FREE_MARGIN-FreeSpace;
            bool IsBlocked=!Advice.IsInstalled&&Missing>0;
            Results.Add(new Diagnostic
            {

                IsModel=true,
                Label=Advice.IsInstalled?"Prêt":Advice.Role,
                IsReady=Advice.IsInstalled,
                Name=Advice.Offer.DisplayName,
                Detail=(Advice.IsInstalled?Advice.Role+" pour ce PC. ":"")+Advice.Offer.Usage+", "+Advice.GetSpeedText()
                    +(IsBlocked?". Il manque "+Math.Ceiling(Missing)+" Go sur le disque":""),
                InstallId=Advice.IsInstalled||IsBlocked?null:Advice.Offer.Id,
                InstallSize=Advice.Offer.Source.Size

            });

        }

        // Models already there but not advised here stay visible
        for(int Index=0;Index<Catalog.Profiles.Count;Index++)
        {

            ModelProfile Profile=Catalog.Profiles[Index];
            ModelOffer? Known=ModelAdvisor.GetOffer(Profile.Id);

            if(Catalog.GetModelFile(Profile) is not null&&!Advices.Exists(Item=>Item.Offer.Id==Profile.Id))
                Results.Add(new Diagnostic
                {

                    IsModel=true,
                    Label="Prêt",
                    IsReady=true,
                    Name=Profile.DisplayName,
                    Detail=Profile.Usage+(Known is null?"":ModelAdvisor.IsFitting(Known,Computer)?", installé en plus":", trop lourd pour ce PC")

                });

        }

        Results.Add(await GetSdkDiagnosticAsync(Cancellation));
        Results.Add(new Diagnostic
        {

            Name="Compilateur C",
            IsReady=GccPath is not null,
            Detail=GccPath??"absent, utile seulement pour les projets en C",
            InstallId=GccPath is null&&IsWindows?InstallCatalog.GCC_ID:null,
            InstallSize=InstallCatalog.GCC.Size

        });

        if(IsWindows)
            Results.Add(new Diagnostic
            {

                Name="Tailscale",
                IsReady=TailscaleSetup.IsInstalled(),
                Detail=TailscaleSetup.IsInstalled()
                    ?"installé"
                    :"absent, utile seulement pour relier un téléphone. À installer depuis la page Téléphone"

            });

        Results.Add(new Diagnostic { Name="Système de fichiers",IsReady=!OperatingSystem.IsWindows()||Drive.DriveFormat=="NTFS",Detail=Drive.DriveFormat });
        Results.Add(new Diagnostic { Name="Espace libre",IsReady=FreeSpace>=FREE_MARGIN,Detail=FreeSpace.ToString("F0")+" Go" });

        return Results;

    }
    // Checks everything ScipIA needs on this computer.

    public async Task SetInstalledAsync(string InstallId,Action<InstallProgress> Progress,CancellationToken Cancellation)
    {

        Installer Setup=new Installer(Paths,Gate);

        if(InstallId==InstallCatalog.ENGINE_ID)
            await Setup.SetEngineInstalledAsync(Progress,Cancellation);
        else if(InstallId==InstallCatalog.DOTNET_ID)
            await Setup.SetToolInstalledAsync(InstallCatalog.DOTNET,"dotnet",Progress,Cancellation);
        else if(InstallId==InstallCatalog.GCC_ID)
            await Setup.SetToolInstalledAsync(InstallCatalog.GCC,"gcc",Progress,Cancellation);
        else
        {

            await Setup.SetModelInstalledAsync(InstallId,Progress,Cancellation);
            Catalog.SetOfferAdded(ModelAdvisor.GetOffer(InstallId)!);

        }

        // The first model installed becomes usable without any other action
        if(Model is null)
            await SetLastModelAsync(Cancellation);

    }
    // Installs a missing part. The network must have been opened by the user before.

    //[Section Updates]

    private async Task<Diagnostic> GetSdkDiagnosticAsync(CancellationToken Cancellation)
    {

        Diagnostic Result=new Diagnostic { Name="SDK .NET 10",Detail="absent, nécessaire pour les projets en C#" };

        try
        {

            (int ExitCode,string Output)=await ProcessRunner.GetOutputAsync(DotnetTool.GetCommand(Paths),["--list-sdks"],AppContext.BaseDirectory,TimeSpan.FromSeconds(30),Cancellation);
            Result.IsReady=ExitCode==0&&(Output.StartsWith("10.",StringComparison.Ordinal)||Output.Contains("\n10.",StringComparison.Ordinal));

            if(Result.IsReady)
                Result.Detail="installé";

        }
        catch(System.ComponentModel.Win32Exception)
        {

            // Raised when dotnet itself is missing: the default detail already says so

        }

        if(!Result.IsReady&&OperatingSystem.IsWindows())
        {

            Result.InstallId=InstallCatalog.DOTNET_ID;
            Result.InstallSize=InstallCatalog.DOTNET.Size;

        }

        return Result;

    }
    // Checks the tool that compiles C# projects.

}
