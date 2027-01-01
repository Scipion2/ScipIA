// Single entry point of the user interfaces: they never touch the Core by themselves.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;
using ScipIA.Core.Memory;
using ScipIA.Core.Network;
using ScipIA.Core.Platform;
using ScipIA.Core.Storage;

namespace ScipIA.Api;

public partial class ScipiaSession : IAsyncDisposable
{

    private readonly AppPaths Paths;
    private readonly IChatEngine Engine;
    private readonly string SettingsPath;
    private readonly ProjectRunner Runner;

    // Held open while the session lives, null for the tests
    private FileStream? SessionGuard { get; init; }

    public ModelCatalog Catalog { get; }
    public OnlineGate Gate { get; }=new OnlineGate();
    public AppSettings Settings { get; }
    public ActivityTracker Activity { get; }=new ActivityTracker();
    public ModelProfile? Model=>Engine.Model;
    public string ProjectsFolder=>Paths.Projects;
    public string PhonesPath=>Path.Combine(Paths.Logs,"telephones.dat");

    // Replaced by the tests, which play other computers
    public Hardware Computer { get; set; }=HardwareReader.GetHardware();

    public ScipiaSession(AppPaths Paths,ModelCatalog Catalog,IChatEngine Engine)
    {

        this.Paths=Paths;
        Updates=new Updater(Paths,CurrentVersion);
        this.Catalog=Catalog;
        this.Engine=Engine;
        Runner=new ProjectRunner(Paths);
        Memories=new MemoryStore(Paths);
        Engine.ActivityChanged+=Activity.SetSign;
        SettingsPath=Path.Combine(Paths.Logs,"parametres.json");
        Settings=JsonStore.GetValue<AppSettings>(SettingsPath)??new AppSettings();

    }
    // Opens a session on a ScipIA folder.

    public static ScipiaSession GetSession(string StartFolder)
    {

        AppPaths Paths=new AppPaths(AppPaths.GetRoot(StartFolder));
        FileStream Guard;

        try
        {

            // Two sessions would stop each other's engine and share the same project states
            Guard=new FileStream(Path.Combine(Paths.Logs,"session.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);

        }
        catch(IOException)
        {

            throw new InvalidOperationException("ScipIA est déjà ouverte.");

        }

        ModelCatalog Catalog=new ModelCatalog(Paths);

        return new ScipiaSession(Paths,Catalog,new LlamaServerEngine(Paths,Catalog)) { SessionGuard=Guard };

    }
    // Creates the session used by the real application.

    public void SetSettingsSaved()
    {

        JsonStore.SetValue(SettingsPath,Settings);

    }
    // Writes the settings on disk.

    //[Section Models]

    public async Task<ModelProfile> SetModelAsync(string Id,CancellationToken Cancellation)
    {

        ModelProfile Profile=Catalog.GetProfile(Id)??throw new ArgumentException("Modèle inconnu : "+Id);
        await Engine.SetModelAsync(Profile,Cancellation);
        Settings.ModelId=Profile.Id;
        SetSettingsSaved();

        return Profile;

    }
    // Switches model at any time. The conversation is kept.

    public async Task<bool> SetLastModelAsync(CancellationToken Cancellation)
    {

        ModelProfile? Profile=Catalog.GetProfile(Settings.ModelId);

        if(Profile is null||Catalog.GetModelFile(Profile) is null)
            Profile=GetInstalledProjectModel()??Catalog.GetStrongestInstalled();

        if(Profile is null)
            return false;

        await Engine.SetModelAsync(Profile,Cancellation);

        return true;

    }
    // Selects the last model used, or the best one installed. Returns false when there is none.

    private ModelProfile? GetInstalledProjectModel()
    {

        ModelProfile? Profile=Catalog.GetProfile(Settings.ProjectModelId);

        if(Profile is not null&&Catalog.GetModelFile(Profile) is not null)
            return Profile;

        ModelProfile? Best=null;

        // On another computer, the best installed model that is not too slow there
        for(int Index=0;Index<Catalog.Profiles.Count;Index++)
        {

            ModelOffer? Known=ModelAdvisor.GetOffer(Catalog.Profiles[Index].Id);

            if(Known is not null
                    &&Catalog.GetModelFile(Catalog.Profiles[Index]) is not null
                    &&ModelAdvisor.IsFitting(Known,Computer)
                    &&ModelAdvisor.GetSpeed(Known,Computer)>=ModelAdvisor.COMFORT_SPEED
                    &&Catalog.Profiles[Index].Power>(Best?.Power??0))
                Best=Catalog.Profiles[Index];

        }

        return Best;

    }
    // Returns the model of the projects when its file is present, or the best one for this computer.

    public ModelProfile? GetProjectModel()
    {

        ModelProfile? Profile=GetInstalledProjectModel();

        return Profile is not null&&Profile.Power>(Model?.Power??0)?Profile:null;

    }
    // Returns the model to offer before a project, or null when the current one is good enough.

    public ModelProfile? GetStrongerModel()
    {

        ModelProfile? Strongest=Catalog.GetStrongestInstalled();

        return Strongest is not null&&Strongest.Power>(Model?.Power??0)?Strongest:null;

    }
    // Returns a better installed model for code, or null when the best one is already used.

    //[Section Activity]

    private async Task<TResult> GetTrackedAsync<TResult>(string Name,Func<Task<TResult>> Work,Func<TResult,string?> GetEndText)
    {

        Activity.SetState(ActivityState.Working,Name);

        try
        {

            TResult Result=await Work();
            string? EndText=GetEndText(Result);

            if(EndText is not null)
                Activity.SetState(ActivityState.Completed,EndText);

            return Result;

        }
        catch(OperationCanceledException)
        {

            Activity.SetState(ActivityState.Stopped,Name+" : arrêté à ta demande");
            throw;

        }
        catch(Exception Error)
        {

            Activity.SetState(ActivityState.Failed,Name+" : "+Error.Message);
            throw;

        }

    }
    // Runs a task and always leaves a clear final state.

    //[Section End]

    public async ValueTask DisposeAsync()
    {

        Gate.Dispose();
        await Engine.DisposeAsync();
        SessionGuard?.Dispose();

    }
    // Cuts the network and stops the engine.

}
