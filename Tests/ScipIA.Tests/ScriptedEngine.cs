// Engine and user played by a script, so the tests always give the same result.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Engine;
using ScipIA.Core.Permissions;

namespace ScipIA.Tests;

public class ScriptedEngine : IChatEngine
{

    private readonly Queue<string> Answers;

    public ModelProfile? Model { get; private set; }
    public int UnloadCount { get; private set; }
    public bool IsReviewing { get; set; }
    public event Action<EngineActivity>? ActivityChanged;
    public List<ChatRequest> Requests { get; }=new List<ChatRequest>();

    public ScriptedEngine(params string[] Answers)
    {

        this.Answers=new Queue<string>(Answers);

    }
    // Prepares the answers returned one after the other.

    public Task SetModelAsync(ModelProfile Profile,CancellationToken Cancellation)
    {

        Model=Profile;

        return Task.CompletedTask;

    }
    // Remembers the model chosen.

    public Task SetUnloadedAsync()
    {

        UnloadCount++;

        return Task.CompletedTask;

    }
    // Counts the restarts of the engine.

    public Task<ChatResult> GetAnswerAsync(ChatRequest Request,Action<string>? TokenReceived,CancellationToken Cancellation)
    {

        // The review of the form is tested apart: elsewhere it is skipped, as when the engine fails
        if(!IsReviewing&&Request.Messages[^1].Content.Contains("does not respect some mandatory rules"))
            throw new InvalidOperationException("Relecture non preparee");

        Requests.Add(Request);

        ActivityChanged?.Invoke(new EngineActivity { Stage=EngineStage.Writing,Count=1 });

        // CUT and STOP simulate a truncated answer and a crash
        if(Answers.Count==0||Answers.Peek()=="STOP")
        {

            Answers.TryDequeue(out string? Ignored);
            throw new IOException("Coupure simulee");

        }

        string Answer=Answers.Dequeue();

        return Task.FromResult(new ChatResult { Content=Answer,IsTruncated=Answer=="CUT" });

    }
    // Returns the next prepared answer.

    public ValueTask DisposeAsync()
    {

        return ValueTask.CompletedTask;

    }
    // Nothing to release.

}

public class ScriptedApprover : IBatchApprover
{

    private readonly int RefusedIndex;

    public List<Batch> Batches { get; }=new List<Batch>();
    public int ModelChangeCount { get; private set; }
    public bool IsModelChangeAccepted { get; set; }

    public ScriptedApprover(int RefusedIndex=-1)
    {

        this.RefusedIndex=RefusedIndex;

    }
    // Accepts every batch except the one at the given position.

    public Task<bool> IsApprovedAsync(Batch Request,CancellationToken Cancellation)
    {

        Batches.Add(Request);

        return Task.FromResult(Batches.Count-1!=RefusedIndex);

    }
    // Records the batch and answers.

    public Task<bool> IsModelChangeApprovedAsync(ModelProfile Stronger,string Reason,CancellationToken Cancellation)
    {

        ModelChangeCount++;

        return Task.FromResult(IsModelChangeAccepted);

    }
    // Records the question and answers.

}
