// What ScipIA expects from the engine that runs a model.

using System;
using System.Threading;
using System.Threading.Tasks;

namespace ScipIA.Core.Engine;

public interface IChatEngine : IAsyncDisposable
{

    // Raised at each sign of life, from any thread
    event Action<EngineActivity>? ActivityChanged;

    // Model currently selected, null before the first selection
    ModelProfile? Model { get; }

    // Selects the model used by the next requests
    Task SetModelAsync(ModelProfile Profile,CancellationToken Cancellation);

    // Frees the memory. The model is loaded again by the next request
    Task SetUnloadedAsync();

    // Sends the messages and returns the whole answer, TokenReceived gets each piece live
    Task<ChatResult> GetAnswerAsync(ChatRequest Request,Action<string>? TokenReceived,CancellationToken Cancellation);

}
