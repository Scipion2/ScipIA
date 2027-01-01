// Compiles the blocks, then corrects them until they work and respect the rules.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Compilers;
using ScipIA.Core.Permissions;
using ScipIA.Core.Planning;
using ScipIA.Core.Platform;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Agent;

public partial class ProjectBuilder
{

    public async Task SetRepairedAsync(ProjectState State,string Report,CancellationToken Cancellation)
    {

        using SleepBlocker Awake=new SleepBlocker();
        ProjectWorkspace Workspace=new ProjectWorkspace(Paths,State.Name);
        (PlannedBlock Block,string Target)=GetGuiltyFile(State.Plan,Report);
        BlockState Current=State.Blocks[Block.Name];

        State.Status=BuildStatus.Running;
        State.Report="";
        Current.IsDone=false;
        Current.SetCorrectionsReset();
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

            SetErrorShown(Result);

            // A missing using is added at once: a model needs several minutes for it, and often fails
            List<string> Added=Compiler.Names is null?new List<string>():NameHelper.SetUsingsAdded(Workspace,Result,Compiler.Names,Current.Approved!);

            if(Added.Count>0)
            {

                Progress("  Ajouté par ScipIA : "+string.Join(", ",Added));
                continue;

            }

            string Signature=Result.GetSignature();

            // The same failure can come back after another one, which is also a way of going round in circles
            if(Current.KnownSignatures.Contains(Signature))
                Current.RepeatCount++;
            else
                Current.KnownSignatures.Add(Signature);

            Current.LastSignature=Signature;

            // Three failures already seen, or the end of the corrections: a better model may see the mistake
            if((Current.RepeatCount>=3||Current.CorrectionCount>=MaxCorrections)
                    &&await SetStrongerUsedAsync("Le bloc "+Block.Name+" ne compile pas après "+Current.CorrectionCount+" corrections.",Cancellation))
                Current.SetCorrectionsReset();

            if(Current.CorrectionCount>=MaxCorrections)
            {

                SetBlocked(State,"Bloc "+Block.Name+" : toujours en erreur après "+Current.CorrectionCount+" corrections.\n"+Prompts.GetFixRequest(Block.Name,"",Result.Errors,Result.Output,new List<string>()));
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

            List<string> Hints=Compiler.Names is null?new List<string>():HintWriter.GetHints(Result.Errors,Compiler.Names);

            // Two failures already seen mean the current idea does not work
            bool IsStuck=Current.RepeatCount>=2;
            string Context=GetContracts(State,Block,Workspace)+"\n"
                +Prompts.GetFixRequest(Target,IsStuck?null:Workspace.GetText(Target),Result.Errors,Result.Output,Hints)+"\nPurpose of the file: "
                +GetPurpose(State.Plan,Target);
            string? Code=await GetCodeAsync(State,Context,IsStuck?0.8:0.2,Cancellation);

            if(Code is not null)
                Workspace.SetText(Target,CodeTidier.GetTidied(Code,Target),Current.Approved);

            SetSaved(State);

        }

    }
    // Compiles and corrects a block until it works, or until the limit is reached.

    private void SetErrorShown(CompileResult Result)
    {

        if(Result.Errors.Count==0)
            return;

        CompileError First=Result.Errors[0];
        string Message=First.Message.Length>160?First.Message.Substring(0,160)+"...":First.Message;

        Progress("  Erreur"+(Result.Errors.Count>1?" (1 sur "+Result.Errors.Count+")":"")+" : "+First.File+" ligne "+First.Line+", "+First.Code+" "+Message);

    }
    // Writes the first error in the log, so a failure can be understood afterwards.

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

            // Only the form changes and the result is compiled, so the model answers without thinking.
            // The block already compiles: a failure of the engine here must not stop the project
            try
            {

                Code=await GetCodeAsync(State,Prompts.GetReviewRequest(Target,Before,Problems),0.2,Cancellation,false);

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

}
