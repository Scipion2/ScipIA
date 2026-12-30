// Data exchanged with a language model, whatever engine runs it.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ScipIA.Core.Engine;

public record ChatMessage(string Role,string Content);

public class ChatRequest
{

    public List<ChatMessage> Messages { get; set; }=new List<ChatMessage>();
    public double Temperature { get; set; }=0.3;
    public int MaxTokens { get; set; }=8192;

    // Optional JSON schema the answer must follow
    public string? Schema { get; set; }

}

public class ChatResult
{

    public string Content { get; set; }="";
    public bool IsTruncated { get; set; }
    public int TokenCount { get; set; }
    public double Seconds { get; set; }

    // Measured by the engine itself, zero when unknown
    public double TokensPerSecond { get; set; }
    public double ReadTokensPerSecond { get; set; }
    public int ReadTokenCount { get; set; }

    // Tokens spent thinking before the answer, included in TokenCount
    public int ThoughtCount { get; set; }

}

public enum EngineStage
{

    Loading,
    Reading,
    Thinking,
    Writing

}

public class EngineActivity
{

    public EngineStage Stage { get; init; }

    // Tokens done, and the total when it is known
    public int Count { get; init; }
    public int Total { get; init; }
    public double Speed { get; init; }
    public string Piece { get; init; }="";

    public string GetText()
    {

        string Rate=Speed>0?", "+Speed.ToString("F1").Replace('.',',')+" tokens/s":"";

        return Stage switch
        {

            EngineStage.Loading=>"chargement du modèle",
            EngineStage.Reading=>"lecture de la demande"+(Total>0?", "+(100*Count/Total)+" %":""),
            EngineStage.Thinking=>"réflexion, "+Count+" tokens"+Rate,
            _=>"écriture, "+Count+" tokens"+Rate

        };

    }
    // Describes the sign of life for the user.

}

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
