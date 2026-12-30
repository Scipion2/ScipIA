// Engine played by a script, so the tests always give the same result.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;

namespace ScipIA.User.Tests;

public class ScriptedEngine : IChatEngine
{

    private readonly Queue<string> Answers;

    public ModelProfile? Model { get; private set; }
    public int UnloadCount { get; private set; }
    public event Action<EngineActivity>? ActivityChanged;
    public bool IsDisposed { get; private set; }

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

    public async Task<ChatResult> GetAnswerAsync(ChatRequest Request,Action<string>? TokenReceived,CancellationToken Cancellation)
    {

        // The review of the form is tested apart
        if(Request.Messages[^1].Content.Contains("does not respect some mandatory rules"))
            throw new InvalidOperationException("Relecture non preparee");

        string Answer=Answers.Dequeue();

        ActivityChanged?.Invoke(new EngineActivity { Stage=EngineStage.Thinking,Count=312,Speed=15.2,Piece="Je compare deux approches..." });

        // WAIT simulates a long answer, only a stop can end it
        if(Answer=="WAIT")
            await Task.Delay(Timeout.Infinite,Cancellation);

        await Task.Delay(20,Cancellation);
        ActivityChanged?.Invoke(new EngineActivity { Stage=EngineStage.Writing,Count=40,Speed=15.2,Piece=Answer });
        TokenReceived?.Invoke(Answer);

        return new ChatResult { Content=Answer,TokensPerSecond=3.2 };

    }
    // Returns the next prepared answer.

    public ValueTask DisposeAsync()
    {

        IsDisposed=true;

        return ValueTask.CompletedTask;

    }
    // Records the stop of the engine.

}
