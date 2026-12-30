// Builds a project block after block, and can resume after any interruption.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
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

public enum BuildStatus
{

    Running,
    Refused,
    Blocked,
    Completed

}

public class BlockState
{

    public Batch? Approved { get; set; }
    public List<string> WrittenFiles { get; set; }=new List<string>();
    public bool IsDone { get; set; }
    public int CorrectionCount { get; set; }
    public int RepeatCount { get; set; }
    public string LastSignature { get; set; }="";

    // The form of the code is corrected once per block
    public bool IsReviewed { get; set; }

}

public class ProjectState
{

    public string Name { get; set; }="";
    public string Request { get; set; }="";
    public ProjectLanguage Language { get; set; }

    // Null for a console project
    public ProjectStyle? Style { get; set; }
    public bool HasWindow { get; set; }
    public BuildStatus Status { get; set; }
    public string Report { get; set; }="";
    public ProjectPlan Plan { get; set; }=new ProjectPlan();
    public Dictionary<string,BlockState> Blocks { get; set; }=new Dictionary<string,BlockState>();
    public List<ProjectChange> Changes { get; set; }=new List<ProjectChange>();

    // Copy to put back when a change was cut in the middle, empty otherwise
    public string PendingSnapshot { get; set; }="";

}

public class ProjectBuilder
{

    private const int MAX_FORMAT_ATTEMPTS=3;
    private const int CONTRACT_LIMIT=12000;
    private const int MAX_ENGINE_FAILURES=3;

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

    public async Task SetRepairedAsync(ProjectState State,string Report,CancellationToken Cancellation)
    {

        using SleepBlocker Awake=new SleepBlocker();
        ProjectWorkspace Workspace=new ProjectWorkspace(Paths,State.Name);
        (PlannedBlock Block,string Target)=GetGuiltyFile(State.Plan,Report);
        BlockState Current=State.Blocks[Block.Name];

        State.Status=BuildStatus.Running;
        State.Report="";
        Current.IsDone=false;
        Current.CorrectionCount=0;
        Current.RepeatCount=0;
        SetSaved(State);

        Progress("Correction de "+Target+" après un arrêt du programme");
        string Context=GetContracts(State,Block,Workspace)+"\n"+Prompts.GetRepairRequest(Target,Workspace.GetText(Target)??"",Report);
        string? Code=await GetCodeAsync(State,Context,0.2,Cancellation);

        // Without a new file the old one stays, and the compilation below confirms that it still works
        if(Code is not null)
            Workspace.SetText(Target,CodeTidier.GetTidied(Code,Target),Current.Approved!);

        await SetCompiledAsync(State,Block,Current,Workspace,GetCompiler(State),Cancellation);

        if(State.Status==BuildStatus.Running)
            State.Status=BuildStatus.Completed;

        SetSaved(State);

    }
    // Corrects the file that stopped the program, then compiles again.

    private static (PlannedBlock Block,string FilePath) GetGuiltyFile(ProjectPlan Plan,string Report)
    {

        MatchCollection Places=Regex.Matches(Report,@" in (?<File>[^\r\n]+):line \d+");

        // The first line of the project in the trace is the closest to the mistake
        for(int PlaceIndex=0;PlaceIndex<Places.Count;PlaceIndex++)
        {

            string Place=Places[PlaceIndex].Groups["File"].Value.Replace('\\','/');

            for(int BlockIndex=0;BlockIndex<Plan.Blocks.Count;BlockIndex++)
            {

                for(int Index=0;Index<Plan.Blocks[BlockIndex].Files.Count;Index++)
                {

                    if(Place.EndsWith("/"+Plan.Blocks[BlockIndex].Files[Index].Path,StringComparison.OrdinalIgnoreCase))
                        return (Plan.Blocks[BlockIndex],Plan.Blocks[BlockIndex].Files[Index].Path);

                }

            }

        }

        PlannedBlock Last=Plan.Blocks[Plan.Blocks.Count-1];

        return (Last,Last.Files[Last.Files.Count-1].Path);

    }
    // Finds the file named by the error, or the last one when it names none.

    private async Task SetCompiledAsync(ProjectState State,PlannedBlock Block,BlockState Current,ProjectWorkspace Workspace,ICompiler Compiler,CancellationToken Cancellation)
    {

        for(;State.Status==BuildStatus.Running;)
        {

            Progress("  Compilation");
            CompileResult Result=await Compiler.GetResultAsync(Workspace,Cancellation);

            if(Result.IsSuccess)
            {

                if(!Current.IsReviewed)
                    await SetReviewedAsync(State,Block,Current,Workspace,Compiler,Cancellation);

                Current.IsDone=true;
                SetSaved(State);
                Progress("  Bloc valide");
                return;

            }

            string Signature=Result.GetSignature();
            Current.RepeatCount=Signature==Current.LastSignature?Current.RepeatCount+1:0;
            Current.LastSignature=Signature;

            // Four identical failures, or the end of the corrections: a better model may see the mistake
            if((Current.RepeatCount>=3||Current.CorrectionCount>=MaxCorrections)&&await SetStrongerUsedAsync("Le bloc "+Block.Name+" ne compile pas après "+Current.CorrectionCount+" corrections.",Cancellation))
            {

                Current.CorrectionCount=0;
                Current.RepeatCount=0;

            }

            if(Current.CorrectionCount>=MaxCorrections)
            {

                SetBlocked(State,"Bloc "+Block.Name+" : toujours en erreur après "+Current.CorrectionCount+" corrections.\n"+Prompts.GetFixRequest(Block.Name,"",Result.Errors,Result.Output));
                return;

            }

            Current.CorrectionCount++;

            string Target=GetFileToFix(Block,Result);
            Progress("  Correction "+Current.CorrectionCount+"/"+MaxCorrections+" de "+Target);

            // An error can come from an older block, which the user approved separately
            if(!Current.Approved!.IsFileAllowed(Target))
            {

                Batch Extra=new Batch { Title="Correction d'un fichier d'un autre bloc",Folder=Workspace.Folder };
                Extra.Files.Add(Target);

                if(!await SetBatchAskedAsync(State,Extra,Cancellation))
                    return;

                Current.Approved.Files.Add(Target);

            }

            // The same failure twice in a row means the current idea does not work
            bool IsStuck=Current.RepeatCount>=2;
            string Context=GetContracts(State,Block,Workspace)+"\n"+Prompts.GetFixRequest(Target,IsStuck?null:Workspace.GetText(Target),Result.Errors,Result.Output)+"\nPurpose of the file: "+GetPurpose(State.Plan,Target);
            string? Code=await GetCodeAsync(State,Context,IsStuck?0.8:0.2,Cancellation);

            if(Code is not null)
                Workspace.SetText(Target,CodeTidier.GetTidied(Code,Target),Current.Approved);

            SetSaved(State);

        }

    }
    // Compiles and corrects a block until it works, or until the limit is reached.

    private async Task SetReviewedAsync(ProjectState State,PlannedBlock Block,BlockState Current,ProjectWorkspace Workspace,ICompiler Compiler,CancellationToken Cancellation)
    {

        for(int Index=0;Index<Block.Files.Count;Index++)
        {

            string Target=Block.Files[Index].Path;
            string Before=Workspace.GetText(Target)??"";
            List<string> Problems=CodeRules.GetProblems(Before,Target);

            if(Problems.Count==0)
                continue;

            Progress("  Relecture de "+Target+", "+Problems.Count+" écart(s) avec tes règles");
            string? Code=null;

            // The block already compiles: a failure of the engine here must not stop the project
            try
            {

                Code=await GetCodeAsync(State,Prompts.GetReviewRequest(Target,Before,Problems),0.2,Cancellation);

            }
            catch(Exception Error) when(Error is not OperationCanceledException)
            {

                Progress("  Relecture sautée : "+Error.Message);

            }

            if(Code is null)
                continue;

            string After=CodeTidier.GetTidied(Code,Target);

            if(CodeRules.GetProblems(After,Target).Count>=Problems.Count)
                continue;

            Workspace.SetText(Target,After,Current.Approved!);

            // The form never costs the function: the working version comes back at the first error
            if(!(await Compiler.GetResultAsync(Workspace,Cancellation)).IsSuccess)
            {

                Workspace.SetText(Target,Before,Current.Approved!);
                Progress("  Relecture abandonnée pour "+Target+", la version précédente est gardée");
                await Compiler.GetResultAsync(Workspace,Cancellation);

            }

        }

        Current.IsReviewed=true;

    }
    // Asks once for a file that respects the rules, kept only if it still compiles.

    //[Section Changes]

    public async Task SetChangedAsync(ProjectState State,string Request,ChangePlan Plan,ProjectStyle? Style,CancellationToken Cancellation)
    {

        using SleepBlocker Awake=new SleepBlocker();
        ProjectWorkspace Workspace=new ProjectWorkspace(Paths,State.Name);
        ProjectHistory History=new ProjectHistory(Paths);
        Batch Approved=new Batch { Title="Retouche : "+Plan.Summary,Folder=Workspace.Folder };

        for(int Index=0;Index<Plan.Files.Count;Index++)
            Approved.Files.Add(Plan.Files[Index].Path);

        Approved.Commands.Add(GetCompiler(State).CommandText);

        if(!await Approver.IsApprovedAsync(Approved,Cancellation))
        {

            State.Report="Retouche refusée, rien n'a changé.";
            SetSaved(State);
            return;

        }

        string Snapshot=History.SetNewSnapshot(State);
        State.PendingSnapshot=Snapshot;
        State.Status=BuildStatus.Running;
        State.Report="";
        SetSaved(State);

        try
        {

            State.Style=Style??State.Style;
            await SetFilesChangedAsync(State,Request,Plan,Workspace,Approved,Cancellation);

        }
        catch
        {

            await SetChangeCancelledAsync(State,Snapshot,"Retouche arrêtée, la version précédente est remise.");
            throw;

        }

        if(State.Status!=BuildStatus.Running)
        {

            await SetChangeCancelledAsync(State,Snapshot,"Retouche abandonnée, la version précédente est remise. "+State.Report);
            return;

        }

        State.PendingSnapshot="";
        State.Changes.Add(new ProjectChange { Request=Request,Time=DateTime.UtcNow,Snapshot=Snapshot });
        State.Status=BuildStatus.Completed;
        SetSaved(State);

    }
    // Changes a finished project. It always ends with a version that compiles.

    private async Task SetFilesChangedAsync(ProjectState State,string Request,ChangePlan Plan,ProjectWorkspace Workspace,Batch Approved,CancellationToken Cancellation)
    {

        // A block apart, which sees all the others, so the plan of the project stays readable
        PlannedBlock Work=new PlannedBlock { Name="Retouche",Purpose=Plan.Summary };
        BlockState Current=new BlockState { Approved=Approved };

        for(int Index=0;Index<State.Plan.Blocks.Count;Index++)
            Work.DependsOn.Add(State.Plan.Blocks[Index].Name);

        for(int Index=0;Index<Plan.Files.Count;Index++)
        {

            PlannedChange File=Plan.Files[Index];
            Progress("Retouche de "+File.Path);
            string? Code=await GetCodeAsync(State,Prompts.GetChangeRequest(State.Plan,Request,File,Workspace.GetText(File.Path),GetContracts(State,Work,Workspace)),0.2,Cancellation);

            if(Code is null)
            {

                SetBlocked(State,"Le modèle n'a pas rendu de fichier exploitable pour "+File.Path+".");
                return;

            }

            Workspace.SetText(File.Path,CodeTidier.GetTidied(Code,File.Path),Approved);
            PlannedFile? Existing=State.Plan.GetFiles().Find(Item=>Item.Path==File.Path);

            // A new file joins the last block, before the entry point that uses it
            if(Existing is null)
            {

                PlannedBlock Last=State.Plan.Blocks[State.Plan.Blocks.Count-1];
                Existing=new PlannedFile { Path=File.Path,Purpose=File.Change };
                Last.Files.Insert(0,Existing);
                State.Blocks[Last.Name].WrittenFiles.Add(File.Path);
                State.Blocks[Last.Name].Approved?.Files.Add(File.Path);

            }

            Work.Files.Add(Existing);
            SetSaved(State);

        }

        if(Work.Files.Count>0)
        {

            await SetCompiledAsync(State,Work,Current,Workspace,GetCompiler(State),Cancellation);
            return;

        }

        Progress("Application du nouveau style");
        CompileResult Result=await GetCompiler(State).GetResultAsync(Workspace,Cancellation);

        if(!Result.IsSuccess)
            SetBlocked(State,"Le projet ne compile plus avec ce style.");

    }
    // Rewrites the listed files, then compiles and corrects them.

    private async Task SetChangeCancelledAsync(ProjectState State,string Snapshot,string Report)
    {

        new ProjectHistory(Paths).SetRestored(State,Snapshot);
        State.Status=BuildStatus.Completed;
        State.Report=Report;
        SetSaved(State);

        // The program on the disk must match the files again, even after a stop
        await GetCompiler(State).GetResultAsync(new ProjectWorkspace(Paths,State.Name),CancellationToken.None);

    }
    // Comes back to the version that worked.

    public async Task SetLastChangeUndoneAsync(ProjectState State,CancellationToken Cancellation)
    {

        if(State.Changes.Count==0)
            throw new InvalidOperationException("Aucune retouche à annuler.");

        string Request=State.Changes[State.Changes.Count-1].Request;
        Progress("Annulation de la retouche : "+Request);
        new ProjectHistory(Paths).SetRestored(State,State.Changes[State.Changes.Count-1].Snapshot);
        State.Status=BuildStatus.Completed;
        State.Report="Retouche annulée : "+Request;
        SetSaved(State);
        CompileResult Result=await GetCompiler(State).GetResultAsync(new ProjectWorkspace(Paths,State.Name),Cancellation);

        if(!Result.IsSuccess)
            throw new InvalidOperationException("Les fichiers sont remis en place, mais la compilation a échoué.");

    }
    // Puts back the version from before the last change.

    private async Task<bool> SetStrongerUsedAsync(string Reason,CancellationToken Cancellation)
    {

        if(Stronger is null||Engine.Model?.Id==Stronger.Id)
            return false;

        ModelProfile Candidate=Stronger;
        bool IsAccepted=await Approver.IsModelChangeApprovedAsync(Candidate,Reason,Cancellation);

        if(!IsAccepted)
        {

            // A refusal is not asked again during this run
            Stronger=null;
            return false;

        }

        await Engine.SetModelAsync(Candidate,Cancellation);
        Progress("  Passage au modèle "+Candidate.DisplayName);

        return true;

    }
    // Offers the stronger model, returns true when it is now in use.

    private async Task<bool> SetBatchAskedAsync(ProjectState State,Batch Request,CancellationToken Cancellation)
    {

        if(await Approver.IsApprovedAsync(Request,Cancellation))
            return true;

        State.Status=BuildStatus.Refused;
        State.Report="Lot refusé : "+Request.Title;

        return false;

    }
    // Asks the user, and stops the project on a refusal.

    private async Task<string?> GetCodeAsync(ProjectState State,string Request,double Temperature,CancellationToken Cancellation)
    {

        ChatRequest Chat=new ChatRequest { Temperature=Temperature };
        Chat.Messages.Add(new ChatMessage("system",Prompts.GetFilePrompt(State.Language,State.HasWindow,State.Name)));
        Chat.Messages.Add(new ChatMessage("user",Request));

        for(int Attempt=0;Attempt<MAX_FORMAT_ATTEMPTS;Attempt++)
        {

            ChatResult Answer=await GetSafeAnswerAsync(Chat,Cancellation);
            Progress("  Réponse reçue : "+Answer.TokenCount+" tokens dont "+Answer.ThoughtCount+" de réflexion, en "+ActivityTracker.GetDurationText(TimeSpan.FromSeconds(Answer.Seconds)));
            string? Code=Answer.IsTruncated?null:CodeReader.GetCode(Answer.Content);

            if(Code is not null)
                return Code;

            Chat.Messages[1]=new ChatMessage("user",Request+"\nYour previous answer was "+(Answer.IsTruncated?"too long and got cut. Write a shorter file.":"not a single code block. Return exactly one code block."));

        }

        return null;

    }
    // Asks for one file and refuses cut or ambiguous answers.

    private async Task<ChatResult> GetSafeAnswerAsync(ChatRequest Chat,CancellationToken Cancellation)
    {

        for(int Failure=1;;Failure++)
        {

            try
            {

                return await Engine.GetAnswerAsync(Chat,null,Cancellation);

            }
            catch(Exception Error) when(Failure<MAX_ENGINE_FAILURES&&!Cancellation.IsCancellationRequested&&Error is IOException or HttpRequestException)
            {

                // A long night must survive an engine crash: it is loaded again, then asked again
                Progress("  Le moteur s'est interrompu, nouvel essai "+(Failure+1)+"/"+MAX_ENGINE_FAILURES+" : "+Error.Message);
                await Engine.SetUnloadedAsync();

            }

        }

    }
    // Asks the engine, and restarts it when it fails.

    private static string GetContracts(ProjectState State,PlannedBlock Block,ProjectWorkspace Workspace)
    {

        StringBuilder Contracts=new StringBuilder(State.HasWindow?WindowFoundation.CONTRACT:"");

        for(int BlockIndex=0;BlockIndex<=Block.DependsOn.Count;BlockIndex++)
        {

            // The current block comes first: its own files matter most
            PlannedBlock Source=BlockIndex==0?Block:State.Plan.GetBlock(Block.DependsOn[BlockIndex-1])!;

            for(int Index=0;Index<Source.Files.Count;Index++)
            {

                string? Content=Workspace.GetText(Source.Files[Index].Path);

                if(Content is null)
                    continue;

                string Contract=CodeReader.GetContract(Source.Files[Index].Path,Content);

                if(Contracts.Length+Contract.Length<=CONTRACT_LIMIT)
                    Contracts.Append(Contract);

            }

        }

        return Contracts.ToString();

    }
    // Gathers the signatures of the current block and of its dependencies.

    private static string GetFileToFix(PlannedBlock Block,CompileResult Result)
    {

        for(int ErrorIndex=0;ErrorIndex<Result.Errors.Count;ErrorIndex++)
        {

            for(int Index=0;Index<Block.Files.Count;Index++)
            {

                if(Block.Files[Index].Path==Result.Errors[ErrorIndex].File)
                    return Block.Files[Index].Path;

            }

        }

        for(int ErrorIndex=0;ErrorIndex<Result.Errors.Count;ErrorIndex++)
        {

            try
            {

                string FilePath=ProjectWorkspace.GetNormalizedPath(Result.Errors[ErrorIndex].File);

                // An error of the foundation comes from the file that uses it badly
                if(!FilePath.StartsWith(WindowFoundation.FOLDER+"/",StringComparison.Ordinal))
                    return FilePath;

            }
            catch(UnauthorizedAccessException)
            {
            }

        }

        return Block.Files[Block.Files.Count-1].Path;

    }
    // Chooses the file to correct, preferring those of the current block.

    private static string GetPurpose(ProjectPlan Plan,string FilePath)
    {

        for(int BlockIndex=0;BlockIndex<Plan.Blocks.Count;BlockIndex++)
        {

            for(int Index=0;Index<Plan.Blocks[BlockIndex].Files.Count;Index++)
            {

                if(Plan.Blocks[BlockIndex].Files[Index].Path==FilePath)
                    return Plan.Blocks[BlockIndex].Files[Index].Purpose;

            }

        }

        return "";

    }
    // Returns the role planned for a file.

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
