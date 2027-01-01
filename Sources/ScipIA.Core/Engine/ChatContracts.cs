// Data exchanged with a language model, whatever engine runs it.

using System;
using System.Collections.Generic;

namespace ScipIA.Core.Engine;

public record ChatMessage(string Role,string Content);

public class ChatRequest
{

    public List<ChatMessage> Messages { get; set; }=new List<ChatMessage>();
    public double Temperature { get; set; }=0.3;
    public int MaxTokens { get; set; }=8192;

    // False for a simple work, where thinking costs time without making the answer better
    public bool IsThinking { get; set; }=true;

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
