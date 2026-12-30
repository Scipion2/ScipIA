// Builds a project block after block, and can resume after any interruption.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Compilers;
using ScipIA.Core.Engine;
using ScipIA.Core.Permissions;
using ScipIA.Core.Planning;
using ScipIA.Core.Platform;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Agent;

public partial class ProjectBuilder
{

    private readonly AppPaths Paths;
    private readonly IChatEngine Engine;
    private readonly IBatchApprover Approver;
    private readonly Action<string> Progress;

    // Corrections allowed for one block before asking for help
    public int MaxCorrections { get; set; }=10;

    // Model offered when a block stays stuck, null when none is better
    public ModelProfile? Stronger { get; set; }

    public ProjectBuilder(AppPaths Paths,IChatEngine Engine,IBatchApprover Approver,Action<string> Progress)
    {

        this.Paths=Paths;
        this.Engine=Engine;
        this.Approver=Approver;
        this.Progress=Progress;

    }
    // Gathers what the agent needs to work.

    public string GetStatePath(string Name)
    {

        return Path.Combine(Paths.States,Name+".json");

    }
    // Returns the file where the progress of a project is saved.

    private ICompiler GetCompiler(ProjectState State)
    {

        return State.Language==ProjectLanguage.C?new CCompiler(Paths):new CSharpCompiler(Paths,State.HasWindow?State.Style??StyleChecker.GetDefaults()[0]:null);

    }
    // Returns the compiler of a project.

    public async Task SetProjectBuiltAsync(ProjectState State,CancellationToken Cancellation)
    {

        using SleepBlocker Awake=new SleepBlocker();
        ProjectWorkspace Workspace=new ProjectWorkspace(Paths,State.Name);
        ICompiler Compiler=GetCompiler(State);

        if(State.PendingSnapshot!="")
        {

            Progress("Remise en place de la version d'avant la retouche interrompue");
            new ProjectHistory(Paths).SetRestored(State,State.PendingSnapshot);

        }

        State.Status=BuildStatus.Running;
        State.Report="";
        SetSaved(State);

        for(int Index=0;Index<State.Plan.Blocks.Count&&State.Status==BuildStatus.Running;Index++)
        {

            PlannedBlock Block=State.Plan.Blocks[Index];

            if(!State.Blocks.ContainsKey(Block.Name))
                State.Blocks[Block.Name]=new BlockState();

            if(State.Blocks[Block.Name].IsDone)
                continue;

            // A new launch gives a stuck block its full number of corrections again
            State.Blocks[Block.Name].CorrectionCount=0;
            State.Blocks[Block.Name].RepeatCount=0;

            Progress("Bloc "+(Index+1)+"/"+State.Plan.Blocks.Count+" : "+Block.Name);
            ModelProfile? Usual=Engine.Model;
            await SetBlockAsync(State,Block,Workspace,Compiler,Cancellation);

            // The strong model only serves the stuck block, the next one starts with the usual model
            if(Usual is not null&&Engine.Model?.Id!=Usual.Id)
            {

                await Engine.SetModelAsync(Usual,Cancellation);
                Progress("  Retour au modèle "+Usual.DisplayName);

            }

        }

        if(State.Status==BuildStatus.Running)
            State.Status=BuildStatus.Completed;

        SetSaved(State);

    }
    // Builds every remaining block, saving the progress after each step.

    private async Task SetBlockAsync(ProjectState State,PlannedBlock Block,ProjectWorkspace Workspace,ICompiler Compiler,CancellationToken Cancellation)
    {

        BlockState Current=State.Blocks[Block.Name];

        if(Current.Approved is null)
        {

            Batch Request=new Batch { Title="Bloc "+Block.Name+" : "+Block.Purpose,Folder=Workspace.Folder };

            for(int Index=0;Index<Block.Files.Count;Index++)
                Request.Files.Add(Block.Files[Index].Path);

            Request.Commands.Add(Compiler.CommandText);

            if(!await SetBatchAskedAsync(State,Request,Cancellation))
                return;

            Current.Approved=Request;
            Directory.CreateDirectory(Workspace.Folder);
            SetSaved(State);

        }

        for(int Index=0;Index<Block.Files.Count;Index++)
        {

            PlannedFile File=Block.Files[Index];

            if(Current.WrittenFiles.Contains(File.Path))
                continue;

            Progress("  Écriture de "+File.Path);
            string Request=Prompts.GetFileRequest(State.Plan,Block,File,GetContracts(State,Block,Workspace));
            string? Code=await GetCodeAsync(State,Request,0.2,Cancellation);

            if(Code is null&&await SetStrongerUsedAsync("Aucun fichier exploitable pour "+File.Path+".",Cancellation))
                Code=await GetCodeAsync(State,Request,0.2,Cancellation);

            if(Code is null)
            {

                SetBlocked(State,"Le modèle n'a pas rendu de fichier exploitable pour "+File.Path+". Essaie un modèle plus puissant.");
                return;

            }

            Workspace.SetText(File.Path,CodeTidier.GetTidied(Code,File.Path),Current.Approved);
            Current.WrittenFiles.Add(File.Path);
            SetSaved(State);

        }

        await SetCompiledAsync(State,Block,Current,Workspace,Compiler,Cancellation);

    }
    // Asks for approval, writes the files of a block, then makes them compile.

    private void SetBlocked(ProjectState State,string Report)
    {

        State.Status=BuildStatus.Blocked;
        State.Report=Report;

    }
    // Stops the project and keeps the reason for the user.

    private void SetSaved(ProjectState State)
    {

        JsonStore.SetValue(GetStatePath(State.Name),State);

    }
    // Saves the progress on disk.

}
