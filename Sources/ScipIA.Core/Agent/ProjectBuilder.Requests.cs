// Questions asked to the user and to the model while a project is built.

using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Compilers;
using ScipIA.Core.Engine;
using ScipIA.Core.Permissions;
using ScipIA.Core.Planning;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Agent;

public partial class ProjectBuilder
{

    private const int MAX_FORMAT_ATTEMPTS=3;
    private const int CONTRACT_LIMIT=12000;
    private const int MAX_ENGINE_FAILURES=3;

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

    private async Task<string?> GetCodeAsync(ProjectState State,string Request,double Temperature,CancellationToken Cancellation,bool IsThinking=true)
    {

        ChatRequest Chat=new ChatRequest { Temperature=Temperature,IsThinking=IsThinking };
        Chat.Messages.Add(new ChatMessage("system",Prompts.GetFilePrompt(State.Language,State.HasWindow,State.Name)));
        Chat.Messages.Add(new ChatMessage("user",Request));

        for(int Attempt=0;Attempt<MAX_FORMAT_ATTEMPTS;Attempt++)
        {

            ChatResult Answer=await GetSafeAnswerAsync(Chat,Cancellation);
            Progress("  Réponse reçue : "+Answer.TokenCount+" tokens dont "+Answer.ThoughtCount+" de réflexion, en "+ActivityTracker.GetDurationText(TimeSpan.FromSeconds(Answer.Seconds)));
            string? Code=Answer.IsTruncated?null:CodeReader.GetCode(Answer.Content);

            if(Code is not null)
                return Code;

            Chat.Messages[1]=new ChatMessage("user",
                Request+"\nYour previous answer was "
                    +(Answer.IsTruncated?"too long and got cut. Write a shorter file.":"not a single code block. Return exactly one code block."));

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

}
