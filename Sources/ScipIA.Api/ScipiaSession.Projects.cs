// Projects seen by the user interfaces: plan, build, change, launch and reading.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Compilers;
using ScipIA.Core.Permissions;
using ScipIA.Core.Planning;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Api;

public partial class ScipiaSession
{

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
        ProjectPlan Plan=await GetTrackedAsync("Plan de "+Name,
            ()=>new PlanBuilder(Engine).GetPlanAsync(Request,Language,HasWindow,EntryFile,Settings.MaxFilesPerBlock,Settings.IsBlockModeEnabled,
                Cancellation),
            Result=>"Plan de "+Name+" prêt, "+Result.Blocks.Count+" blocs");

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

        string? GetEndText(ProjectState Result)
        {

            if(Result.Status!=BuildStatus.Completed)
                return null;

            if(Result.Report!="")
                return Result.Name+" : "+Result.Report.Split('\n')[0];

            // A project is masculine in French, the other works are feminine
            return Title+(Title.StartsWith("Projet",StringComparison.Ordinal)?" terminé":" terminée");

        }
        // Writes the final state, or returns null when the work did not reach its end.

        // An open program locks the files that the compiler must replace
        Runner.SetStopped(State.Name);
        Activity.SetJournal(GetJournalPath(State.Name));

        ProjectBuilder Builder=new ProjectBuilder(Paths,Engine,new TrackedApprover(Approver,Activity),Line=>
        {

            Activity.SetTask(Line);
            Progress(Line);

        }) { MaxCorrections=Settings.MaxCorrections,Stronger=GetStrongerModel() };

        WorkedProject=State.Name;

        try
        {

            await GetTrackedAsync(Title,async ()=>
            {

                await Work(Builder);

                return State;

            },GetEndText);

        }
        finally
        {

            WorkedProject="";

        }

        if(State.Status!=BuildStatus.Completed)
            Activity.SetState(State.Status==BuildStatus.Refused?ActivityState.Stopped:ActivityState.Failed,"Projet "+State.Name+" arrêté. "+State.Report.Split('\n')[0]);

    }
    // Prepares the agent, runs its work and leaves a clear final state.

    private string GetJournalPath(string Name)
    {

        return Path.Combine(Paths.Logs,"projet-"+Name+".log");

    }
    // Returns the dated journal of a project.

    //[Section Changes]

    public Task<ChangePlan> GetChangePlanAsync(ProjectState State,string Request,CancellationToken Cancellation)
    {

        if(State.Status!=BuildStatus.Completed)
            throw new InvalidOperationException(State.Name+" n'est pas terminé. Reprends-le d'abord.");

        Activity.SetJournal(GetJournalPath(State.Name));

        return GetTrackedAsync("Étude de la retouche de "+State.Name,()=>new ChangeBuilder(Engine,Paths).GetPlanAsync(State,Request,GetChangeMemory(State.Name),Cancellation),Result=>null);

    }
    // Asks the model which files a change concerns. Nothing is written.

    public async Task SetProjectChangedAsync(ProjectState State,string Request,ChangePlan Plan,ProjectStyle? Style,IBatchApprover Approver,Action<string> Progress,CancellationToken Cancellation)
    {

        await SetWorkedAsync(State,"Retouche de "+State.Name,Approver,Progress,Builder=>Builder.SetChangedAsync(State,Request,Plan,Style,Cancellation));
        Memories.SetExchangeAdded(State.Name,"(Retoucher) "+Request,State.Report==""?"Retouche faite : "+Plan.Summary:"Retouche demandée, résultat : "+State.Report);

    }
    // Changes a finished project.

    public async Task SetLastChangeUndoneAsync(ProjectState State,IBatchApprover Approver,Action<string> Progress,CancellationToken Cancellation)
    {

        await SetWorkedAsync(State,"Annulation de la retouche de "+State.Name,Approver,Progress,Builder=>Builder.SetLastChangeUndoneAsync(State,Cancellation));
        Memories.SetExchangeAdded(State.Name,"(Annuler la dernière retouche)",State.Report);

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

}
