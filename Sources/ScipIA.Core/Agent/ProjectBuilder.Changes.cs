// Changes a finished project, and comes back to the previous version when asked or when it fails.

using System;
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

}
