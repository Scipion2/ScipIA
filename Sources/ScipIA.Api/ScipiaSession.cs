// Single entry point of the user interfaces: they never touch the Core by themselves.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Compilers;
using ScipIA.Core.Engine;
using ScipIA.Core.Network;
using ScipIA.Core.Permissions;
using ScipIA.Core.Planning;
using ScipIA.Core.Platform;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Api;

public class AppSettings
{

    public string ModelId { get; set; }="";
    public bool IsBlockModeEnabled { get; set; }=true;
    public int MaxFilesPerBlock { get; set; }=3;
    public int MaxCorrections { get; set; }=10;
    public int OnlineMinutes { get; set; }=15;
    public bool IsUpdateChecked { get; set; }=true;

    // Model used for the projects: the best balance between speed and quality on this PC
    public string ProjectModelId { get; set; }="rapide";

}

public class Diagnostic
{

    public string Name { get; set; }="";
    public bool IsReady { get; set; }
    public string Detail { get; set; }="";

    // Shown apart, with a role instead of "Manque"
    public bool IsModel { get; set; }
    public string Label { get; set; }="";

    // Set when ScipIA can install the missing part by itself
    public string? InstallId { get; set; }
    public long InstallSize { get; set; }

}

public class SpeedReport
{

    public double ReadSpeed { get; set; }
    public double WriteSpeed { get; set; }

    public string GetText()
    {

        if(ReadSpeed<=0||WriteSpeed<=0)
            return "Mesure incomplète.";

        // A usual file: 900 tokens read, 1000 of thinking and 700 of code
        double Seconds=900/ReadSpeed+1700/WriteSpeed;

        return "Lecture "+ReadSpeed.ToString("F1").Replace('.',',')+" tokens/s, écriture "+WriteSpeed.ToString("F1").Replace('.',',')+" tokens/s. Compte environ "+ActivityTracker.GetDurationText(TimeSpan.FromSeconds(Seconds))+" par fichier, réflexion comprise, sans les corrections.";

    }
    // Explains the measure with a realistic example.

}

public class TrackedApprover : IBatchApprover
{

    private readonly IBatchApprover Inner;
    private readonly ActivityTracker Activity;

    public TrackedApprover(IBatchApprover Inner,ActivityTracker Activity)
    {

        this.Inner=Inner;
        this.Activity=Activity;

    }
    // Wraps the questions of a user interface.

    public Task<bool> IsApprovedAsync(Batch Request,CancellationToken Cancellation)
    {

        return IsAnsweredAsync("Accord demandé, "+Request.Title,()=>Inner.IsApprovedAsync(Request,Cancellation));

    }
    // Asks for a batch.

    public Task<bool> IsModelChangeApprovedAsync(ModelProfile Stronger,string Reason,CancellationToken Cancellation)
    {

        return IsAnsweredAsync("Accord demandé, passer à "+Stronger.DisplayName,()=>Inner.IsModelChangeApprovedAsync(Stronger,Reason,Cancellation));

    }
    // Asks for a stronger model.

    private async Task<bool> IsAnsweredAsync(string Question,Func<Task<bool>> Ask)
    {

        Activity.SetState(ActivityState.Waiting,Question);
        bool IsAccepted=await Ask();
        Activity.SetState(ActivityState.Working,IsAccepted?"Accord reçu":"Refus reçu");

        return IsAccepted;

    }
    // Shows that ScipIA waits, until the answer.

}

public class ScipiaSession : IAsyncDisposable
{

    // About three characters per token, half of the context is kept for the answer
    private const double HISTORY_CHARACTERS_PER_TOKEN=1.5;

    private readonly AppPaths Paths;
    private readonly IChatEngine Engine;
    private readonly string SettingsPath;
    private readonly ProjectRunner Runner;
    private readonly List<ChatMessage> History=new List<ChatMessage>();

    // Held open while the session lives, null for the tests
    private FileStream? SessionGuard { get; init; }

    public ModelCatalog Catalog { get; }
    public OnlineGate Gate { get; }=new OnlineGate();
    public AppSettings Settings { get; }
    public ActivityTracker Activity { get; }=new ActivityTracker();
    public ModelProfile? Model=>Engine.Model;
    public string ProjectsFolder=>Paths.Projects;
    public string PhonesPath=>Path.Combine(Paths.Logs,"telephones.dat");

    public ScipiaSession(AppPaths Paths,ModelCatalog Catalog,IChatEngine Engine)
    {

        this.Paths=Paths;
        Updates=new Updater(Paths,CurrentVersion);
        this.Catalog=Catalog;
        this.Engine=Engine;
        Runner=new ProjectRunner(Paths);
        Engine.ActivityChanged+=Activity.SetSign;
        SettingsPath=Path.Combine(Paths.Logs,"parametres.json");
        Settings=JsonStore.GetValue<AppSettings>(SettingsPath)??new AppSettings();

    }
    // Opens a session on a ScipIA folder.

    // Replaced by the tests, which publish their own versions
    public Updater Updates { get; set; }

    // Replaced by the tests, which play other computers
    public Hardware Computer { get; set; }=HardwareReader.GetHardware();

    // Free space kept on the disk after a download, in GB
    private const double FREE_MARGIN=5;
    private const int PHONE_PART_SIZE=393216;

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

            if(Known is not null&&Catalog.GetModelFile(Catalog.Profiles[Index]) is not null&&ModelAdvisor.IsFitting(Known,Computer)&&ModelAdvisor.GetSpeed(Known,Computer)>=ModelAdvisor.COMFORT_SPEED&&Catalog.Profiles[Index].Power>(Best?.Power??0))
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

    //[Section Conversation]

    public async Task<ChatResult> GetReplyAsync(string Text,Action<string>? TokenReceived,CancellationToken Cancellation)
    {

        ChatMessage Question=new ChatMessage("user",Text);
        ChatRequest Request=new ChatRequest { Temperature=0.6,MaxTokens=GetContextSize()/2 };
        Request.Messages.Add(new ChatMessage("system",Prompts.CHAT));
        Request.Messages.AddRange(GetRecentHistory(Text.Length));
        Request.Messages.Add(Question);

        ChatResult Answer=await GetTrackedAsync("Réponse à ta question",()=>Engine.GetAnswerAsync(Request,TokenReceived,Cancellation),Result=>"Réponse donnée");

        // Saved only now, so a cancelled answer leaves the conversation clean
        History.Add(Question);
        History.Add(new ChatMessage("assistant",Answer.Content));

        return Answer;

    }
    // Answers a message with the current model and the recent conversation.

    private int GetContextSize()
    {

        return Model?.ContextSize??8192;

    }
    // Returns the memory of the current model, in tokens.

    private List<ChatMessage> GetRecentHistory(int UsedCharacters)
    {

        int Limit=(int)(GetContextSize()*HISTORY_CHARACTERS_PER_TOKEN)-UsedCharacters;
        int Start=History.Count;

        // Question and answer are kept or dropped together
        for(int Index=History.Count-2;Index>=0;Index-=2)
        {

            Limit-=History[Index].Content.Length+History[Index+1].Content.Length;

            if(Limit<0)
                break;

            Start=Index;

        }

        return History.GetRange(Start,History.Count-Start);

    }
    // Returns the latest exchanges that fit in the memory of the model.

    public void SetConversationCleared()
    {

        History.Clear();

    }
    // Starts a new conversation.

    //[Section Projects]

    public string GetProjectName(string Title)
    {

        return ProjectWorkspace.GetProjectName(Title);

    }
    // Returns the name a project will really have.

    public async Task<ProjectState> GetNewProjectAsync(string Name,ProjectLanguage Language,bool HasWindow,string Request,CancellationToken Cancellation)
    {

        ProjectWorkspace Workspace=new ProjectWorkspace(Paths,Name);

        if(Directory.Exists(Workspace.Folder)||GetProject(Name) is not null)
            throw new InvalidOperationException("Le projet "+Name+" existe déjà.");

        if(HasWindow&&Language!=ProjectLanguage.CSharp)
            throw new InvalidOperationException("Les applications avec fenêtre se créent en C#.");

        string EntryFile=HasWindow?WindowFoundation.ENTRY_FILE:Language==ProjectLanguage.CSharp?"Program.cs":"main.c";
        Activity.SetJournal(GetJournalPath(Name));
        ProjectPlan Plan=await GetTrackedAsync("Plan de "+Name,()=>new PlanBuilder(Engine).GetPlanAsync(Request,Language,HasWindow,EntryFile,Settings.MaxFilesPerBlock,Settings.IsBlockModeEnabled,Cancellation),Result=>"Plan de "+Name+" prêt, "+Result.Blocks.Count+" blocs");

        return new ProjectState { Name=Name,Language=Language,HasWindow=HasWindow,Request=Request,Plan=Plan };

    }
    // Plans a project. Nothing is written before the first approved batch.

    public Task SetProjectBuiltAsync(ProjectState State,IBatchApprover Approver,Action<string> Progress,CancellationToken Cancellation)
    {

        return SetWorkedAsync(State,"Projet "+State.Name,Approver,Progress,Builder=>Builder.SetProjectBuiltAsync(State,Cancellation));

    }
    // Builds or resumes a project.

    private async Task SetWorkedAsync(ProjectState State,string Title,IBatchApprover Approver,Action<string> Progress,Func<ProjectBuilder,Task> Work)
    {

        // An open program locks the files that the compiler must replace
        Runner.SetStopped(State.Name);
        Activity.SetJournal(GetJournalPath(State.Name));

        ProjectBuilder Builder=new ProjectBuilder(Paths,Engine,new TrackedApprover(Approver,Activity),Line=>
        {

            Activity.SetTask(Line);
            Progress(Line);

        }) { MaxCorrections=Settings.MaxCorrections,Stronger=GetStrongerModel() };

        await GetTrackedAsync(Title,async ()=>
        {

            await Work(Builder);

            return State;

        },Result=>Result.Status!=BuildStatus.Completed?null:State.Report!=""?State.Name+" : "+State.Report.Split('\n')[0]:Title+" terminé"+(Title.StartsWith("Projet",StringComparison.Ordinal)?"":"e"));

        if(State.Status!=BuildStatus.Completed)
            Activity.SetState(State.Status==BuildStatus.Refused?ActivityState.Stopped:ActivityState.Failed,"Projet "+State.Name+" arrêté. "+State.Report.Split('\n')[0]);

    }
    // Prepares the agent, runs its work and leaves a clear final state.

    private string GetJournalPath(string Name)
    {

        return Path.Combine(Paths.Logs,"projet-"+Name+".log");

    }
    // Returns the dated journal of a project.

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

    //[Section Changes]

    public Task<ChangePlan> GetChangePlanAsync(ProjectState State,string Request,CancellationToken Cancellation)
    {

        if(State.Status!=BuildStatus.Completed)
            throw new InvalidOperationException(State.Name+" n'est pas terminé. Reprends-le d'abord.");

        Activity.SetJournal(GetJournalPath(State.Name));

        return GetTrackedAsync("Étude de la retouche de "+State.Name,()=>new ChangeBuilder(Engine,Paths).GetPlanAsync(State,Request,Cancellation),Result=>null);

    }
    // Asks the model which files a change concerns. Nothing is written.

    public Task SetProjectChangedAsync(ProjectState State,string Request,ChangePlan Plan,ProjectStyle? Style,IBatchApprover Approver,Action<string> Progress,CancellationToken Cancellation)
    {

        return SetWorkedAsync(State,"Retouche de "+State.Name,Approver,Progress,Builder=>Builder.SetChangedAsync(State,Request,Plan,Style,Cancellation));

    }
    // Changes a finished project.

    public Task SetLastChangeUndoneAsync(ProjectState State,IBatchApprover Approver,Action<string> Progress,CancellationToken Cancellation)
    {

        return SetWorkedAsync(State,"Annulation de la retouche de "+State.Name,Approver,Progress,Builder=>Builder.SetLastChangeUndoneAsync(State,Cancellation));

    }
    // Comes back to the version from before the last change.

    //[Section Windows]

    public Task<List<ProjectStyle>> GetStylesAsync(ProjectState State,string Wish,CancellationToken Cancellation)
    {

        return GetTrackedAsync("Styles pour "+State.Name,()=>new StyleBuilder(Engine).GetStylesAsync(State.Request,State.Plan.Summary,Wish,Cancellation),Result=>null);

    }
    // Asks the model for three styles that fit a project.

    public string? GetProgramPath(ProjectState State)
    {

        return Runner.GetProgramPath(State);

    }
    // Returns the program that can be started, or null.

    public Task<string> SetProgramRunAsync(ProjectState State)
    {

        return Runner.SetProgramRunAsync(State);

    }
    // Starts a program and waits for its end. Must only follow an agreement of the user.

    public Task SetProjectRepairedAsync(ProjectState State,string Report,IBatchApprover Approver,Action<string> Progress,CancellationToken Cancellation)
    {

        return SetWorkedAsync(State,"Correction de "+State.Name,Approver,Progress,Builder=>Builder.SetRepairedAsync(State,Report,Cancellation));

    }
    // Corrects a program that stopped by itself.

    public ProjectState? GetProject(string Name)
    {

        return ProjectWorkspace.IsNameValid(Name)?JsonStore.GetValue<ProjectState>(Path.Combine(Paths.States,Name+".json")):null;

    }
    // Reads the saved progress of a project.

    public List<ProjectState> GetProjects()
    {

        List<ProjectState> States=new List<ProjectState>();
        string[] Files=Directory.GetFiles(Paths.States,"*.json");
        Array.Sort(Files,StringComparer.OrdinalIgnoreCase);

        for(int Index=0;Index<Files.Length;Index++)
        {

            ProjectState? State=JsonStore.GetValue<ProjectState>(Files[Index]);

            if(State is not null)
                States.Add(State);

        }

        return States;

    }
    // Lists the saved projects.

    public List<string> GetProjectFiles(ProjectState State)
    {

        ProjectWorkspace Workspace=new ProjectWorkspace(Paths,State.Name);
        List<string> Files=new List<string>();

        for(int BlockIndex=0;BlockIndex<State.Plan.Blocks.Count;BlockIndex++)
        {

            for(int Index=0;Index<State.Plan.Blocks[BlockIndex].Files.Count;Index++)
            {

                if(Workspace.IsWritten(State.Plan.Blocks[BlockIndex].Files[Index].Path))
                    Files.Add(State.Plan.Blocks[BlockIndex].Files[Index].Path);

            }

        }

        return Files;

    }
    // Lists the files already written, in the order of the plan.

    public string GetProjectText(ProjectState State,string FilePath)
    {

        return new ProjectWorkspace(Paths,State.Name).GetText(FilePath)??"";

    }
    // Reads one file of a project.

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
        Results.Add(new Diagnostic { Name="Moteur llama-server",IsReady=ServerPath is not null&&!IsForeign,Detail=IsForeign?"prévu pour une carte NVIDIA, absente de ce PC":ServerPath??"absent",InstallId=(ServerPath is null||IsForeign)&&IsWindows?InstallCatalog.ENGINE_ID:null,InstallSize=Computer.Graphics=="cuda"?InstallCatalog.ENGINE_SIZE:InstallCatalog.SMALL_ENGINE_SIZE });

        for(int Index=0;Index<Advices.Count;Index++)
        {

            ModelAdvice Advice=Advices[Index];
            double Missing=Advice.Offer.Source.Size/1e9+FREE_MARGIN-FreeSpace;
            bool IsBlocked=!Advice.IsInstalled&&Missing>0;
            Results.Add(new Diagnostic { IsModel=true,Label=Advice.IsInstalled?"Prêt":Advice.Role,IsReady=Advice.IsInstalled,Name=Advice.Offer.DisplayName,Detail=(Advice.IsInstalled?Advice.Role+" pour ce PC. ":"")+Advice.Offer.Usage+", "+Advice.GetSpeedText()+(IsBlocked?". Il manque "+Math.Ceiling(Missing)+" Go sur le disque":""),InstallId=Advice.IsInstalled||IsBlocked?null:Advice.Offer.Id,InstallSize=Advice.Offer.Source.Size });

        }

        // Models already there but not advised here stay visible
        for(int Index=0;Index<Catalog.Profiles.Count;Index++)
        {

            ModelProfile Profile=Catalog.Profiles[Index];
            ModelOffer? Known=ModelAdvisor.GetOffer(Profile.Id);

            if(Catalog.GetModelFile(Profile) is not null&&!Advices.Exists(Item=>Item.Offer.Id==Profile.Id))
                Results.Add(new Diagnostic { IsModel=true,Label="Prêt",IsReady=true,Name=Profile.DisplayName,Detail=Profile.Usage+(Known is null?"":ModelAdvisor.IsFitting(Known,Computer)?", installé en plus":", trop lourd pour ce PC") });

        }

        Results.Add(await GetSdkDiagnosticAsync(Cancellation));
        Results.Add(new Diagnostic { Name="Compilateur C",IsReady=GccPath is not null,Detail=GccPath??"absent, utile seulement pour les projets en C",InstallId=GccPath is null&&IsWindows?InstallCatalog.GCC_ID:null,InstallSize=InstallCatalog.GCC.Size });

        if(IsWindows)
            Results.Add(new Diagnostic { Name="Tailscale",IsReady=TailscaleSetup.IsInstalled(),Detail=TailscaleSetup.IsInstalled()?"installé":"absent, utile seulement pour relier un téléphone. À installer depuis la page Téléphone" });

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

    public static Version CurrentVersion=>typeof(ScipiaSession).Assembly.GetName().Version!;

    // The number of the application follows the one of ScipIA: 0.9.1 gives 901
    public int PhoneVersion=>File.Exists(PhonePath)?CurrentVersion.Major*10000+CurrentVersion.Minor*100+CurrentVersion.Build:0;
    private string PhonePath=>Path.Combine(Paths.Root,"Telephone","ScipIA.apk");
    private string PhoneHash="";

    public async Task<(byte[] Content,long Size,string Hash)> GetPhonePartAsync(long Position)
    {

        await using FileStream Source=new FileStream(PhonePath,FileMode.Open,FileAccess.Read,FileShare.Read);

        if(PhoneHash=="")
            PhoneHash=Convert.ToHexString(await SHA256.HashDataAsync(Source));

        if(Position<0||Position>=Source.Length)
            throw new InvalidOperationException("Position hors du fichier.");

        Source.Position=Position;
        byte[] Content=new byte[Math.Min(PHONE_PART_SIZE,Source.Length-Position)];
        await Source.ReadExactlyAsync(Content);

        return (Content,Source.Length,PhoneHash);

    }
    // Reads a part of the phone application, never another file.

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

    private async Task<SpeedReport> GetMeasureAsync(CancellationToken Cancellation)
    {

        // The real instructions of a project, so the measure looks like the real work
        string Instructions=Prompts.GetFilePrompt(ProjectLanguage.CSharp,false,"Library");
        ChatRequest Warm=new ChatRequest { MaxTokens=16 };
        Warm.Messages.Add(new ChatMessage("user","Say hello."));
        ChatRequest Request=new ChatRequest { MaxTokens=160 };
        Request.Messages.Add(new ChatMessage("system",Instructions));
        Request.Messages.Add(new ChatMessage("user","Write a C# class that stores and sorts a list of books."));

        // The first answer also reads the file from the disk, so it is not counted
        await Engine.GetAnswerAsync(Warm,null,Cancellation);
        ChatResult Result=await Engine.GetAnswerAsync(Request,null,Cancellation);

        return new SpeedReport { ReadSpeed=Result.ReadTokensPerSecond,WriteSpeed=Result.TokensPerSecond };

    }
    // Measures the loaded model on a request similar to a project.

    public Task<SpeedReport> GetSpeedAsync(CancellationToken Cancellation)
    {

        return GetTrackedAsync("Mesure de vitesse",()=>GetMeasureAsync(Cancellation),Result=>"Mesure terminée");

    }
    // Measures the current model.

    public Task<string> SetBestLoadModeAsync(CancellationToken Cancellation)
    {

        ModelProfile Profile=Model??throw new InvalidOperationException("Aucun modèle sélectionné.");

        return GetTrackedAsync("Comparaison des réglages de "+Profile.DisplayName,async ()=>
        {

            string Before=Profile.LoadMode;
            string Best=Before;

            try
            {

                string[] Modes=["auto","none"];
                double BestSeconds=double.MaxValue;
                string Report="";

                for(int Index=0;Index<Modes.Length;Index++)
                {

                    Profile.LoadMode=Modes[Index];
                    await Engine.SetUnloadedAsync();
                    SpeedReport Speed=await GetMeasureAsync(Cancellation);
                    double Seconds=900/Speed.ReadSpeed+1700/Speed.WriteSpeed;
                    Report+=(Index==0?"Réglage normal : ":"\nChargement complet en RAM : ")+Speed.GetText();

                    // Five percent at least, a smaller gap is only noise
                    if(Seconds<BestSeconds*0.95)
                    {

                        BestSeconds=Seconds;
                        Best=Modes[Index];

                    }

                }

                Before=Best;

                return Report+"\nRéglage gardé : "+(Best=="auto"?"normal.":"chargement complet en RAM.");

            }
            finally
            {

                // A stopped comparison restores the previous choice
                Profile.LoadMode=Before;
                Catalog.SetSaved();
                await Engine.SetUnloadedAsync();

            }

        },Result=>"Comparaison terminée");

    }
    // Tries the two ways of loading the current model and keeps the faster one.

    public async ValueTask DisposeAsync()
    {

        Gate.Dispose();
        await Engine.DisposeAsync();
        SessionGuard?.Dispose();

    }
    // Cuts the network and stops the engine.

}
