// Speaks the OpenAI compatible protocol of llama-server over the local loopback.

using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace ScipIA.Core.Engine;

public class ChatClient : IDisposable
{

    private readonly HttpClient Client;

    // Receives each sign of life of the engine
    public Action<EngineActivity>? ActivityReceived { get; set; }

    public ChatClient(Uri Address,string ApiKey)
    {

        if(!IPAddress.TryParse(Address.Host,out IPAddress? Host)||!IPAddress.IsLoopback(Host))
            throw new ArgumentException("Le moteur doit rester sur cette machine : "+Address);

        SocketsHttpHandler Handler=new SocketsHttpHandler { UseProxy=false,AllowAutoRedirect=false };
        Client=new HttpClient(Handler) { BaseAddress=Address,Timeout=Timeout.InfiniteTimeSpan };
        Client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",ApiKey);

    }
    // Prepares a client that only accepts a loopback address, with no time limit.

    public async Task<bool> IsReadyAsync(CancellationToken Cancellation)
    {

        try
        {

            using HttpResponseMessage Response=await Client.GetAsync("health",Cancellation);
            return Response.IsSuccessStatusCode;

        }
        catch(HttpRequestException)
        {

            return false;

        }

    }
    // Tells whether the engine has finished loading its model.

    public async Task<ChatResult> GetAnswerAsync(ChatRequest Request,Action<string>? TokenReceived,CancellationToken Cancellation)
    {

        using HttpRequestMessage Message=new HttpRequestMessage(HttpMethod.Post,"v1/chat/completions");
        Message.Content=new StringContent(GetBody(Request),Encoding.UTF8,"application/json");

        Stopwatch Watch=Stopwatch.StartNew();
        using HttpResponseMessage Response=await Client.SendAsync(Message,HttpCompletionOption.ResponseHeadersRead,Cancellation);

        if(!Response.IsSuccessStatusCode)
            throw new InvalidOperationException("Le moteur a refusé la demande : "+await Response.Content.ReadAsStringAsync(Cancellation));

        using StreamReader Reader=new StreamReader(await Response.Content.ReadAsStreamAsync(Cancellation),Encoding.UTF8);
        StringBuilder Content=new StringBuilder();
        ChatResult Result=new ChatResult();
        bool IsFinished=false;

        for(string? Line=await Reader.ReadLineAsync(Cancellation);Line is not null;Line=await Reader.ReadLineAsync(Cancellation))
        {

            if(!Line.StartsWith("data:",StringComparison.Ordinal))
                continue;

            string Data=Line.Substring(5).Trim();

            if(Data=="[DONE]")
            {

                IsFinished=true;
                break;

            }

            JsonNode? Piece=JsonNode.Parse(Data);
            SetPiece(Piece,Content,Result,TokenReceived);
            SetActivity(Piece,Result);

        }

        // A stream cut in the middle must never pass for a complete answer
        if(!IsFinished)
            throw new IOException("La réponse du moteur a été interrompue.");

        Result.Content=GetWithoutThought(Content.ToString());
        Result.Seconds=Watch.Elapsed.TotalSeconds;

        return Result;

    }
    // Sends a request and rebuilds the answer from the event stream.

    private static string GetWithoutThought(string Content)
    {

        // Stopped by its budget, a model sometimes closes its thinking inside the answer
        string[] Lines=Content.Split('\n');
        int Last=Array.FindLastIndex(Lines,Line=>Line.Trim()=="</think>");

        return Last<0?Content:string.Join('\n',Lines,Last+1,Lines.Length-Last-1).TrimStart('\n');

    }
    // Keeps only what follows the end of the thinking.

    private static void SetPiece(JsonNode? Piece,StringBuilder Content,ChatResult Result,Action<string>? TokenReceived)
    {

        if(Piece?["error"] is JsonNode Error)
            throw new InvalidOperationException("Erreur du moteur : "+Error.ToJsonString());

        if(Piece?["timings"] is JsonNode Timings)
        {

            Result.TokensPerSecond=Timings["predicted_per_second"]?.GetValue<double>()??0;
            Result.TokenCount=Timings["predicted_n"]?.GetValue<int>()??0;
            Result.ReadTokensPerSecond=Timings["prompt_per_second"]?.GetValue<double>()??0;
            Result.ReadTokenCount=Timings["prompt_n"]?.GetValue<int>()??0;

        }

        if(Piece?["choices"] is not JsonArray Choices||Choices.Count==0)
            return;

        if(Choices[0]?["finish_reason"]?.GetValue<string>()=="length")
            Result.IsTruncated=true;

        // Everything counted so far was thinking, until the answer itself begins
        if(!string.IsNullOrEmpty(Choices[0]?["delta"]?["reasoning_content"]?.GetValue<string>()))
            Result.ThoughtCount=Result.TokenCount>0?Result.TokenCount:Result.ThoughtCount+1;

        string? Text=Choices[0]?["delta"]?["content"]?.GetValue<string>();

        if(string.IsNullOrEmpty(Text))
            return;

        Content.Append(Text);
        TokenReceived?.Invoke(Text);

    }
    // Adds one event of the stream to the result.

    private void SetActivity(JsonNode? Piece,ChatResult Result)
    {

        if(ActivityReceived is null)
            return;

        JsonNode? Delta=(Piece?["choices"] as JsonArray)?.Count>0?Piece!["choices"]![0]?["delta"]:null;
        string Thought=Delta?["reasoning_content"]?.GetValue<string>()??"";
        string Text=Delta?["content"]?.GetValue<string>()??"";

        if(Thought!="")
            ActivityReceived(new EngineActivity { Stage=EngineStage.Thinking,Count=Result.ThoughtCount,Speed=Result.TokensPerSecond,Piece=Thought });
        else if(Text!="")
            ActivityReceived(new EngineActivity { Stage=EngineStage.Writing,Count=Math.Max(0,Result.TokenCount-Result.ThoughtCount),Speed=Result.TokensPerSecond,Piece=Text });
        else if(Piece?["prompt_progress"] is JsonNode Progress)
            ActivityReceived(new EngineActivity { Stage=EngineStage.Reading,Count=Progress["processed"]?.GetValue<int>()??0,Total=Progress["total"]?.GetValue<int>()??0 });

    }
    // Tells what the engine is doing: reading, thinking or writing.

    private static string GetBody(ChatRequest Request)
    {

        JsonArray Messages=new JsonArray();

        for(int Index=0;Index<Request.Messages.Count;Index++)
            Messages.Add(new JsonObject { ["role"]=Request.Messages[Index].Role,["content"]=Request.Messages[Index].Content });

        JsonObject Body=new JsonObject
        {

            ["messages"]=Messages,
            ["stream"]=true,
            ["temperature"]=Request.Temperature,
            ["max_tokens"]=Request.MaxTokens,
            ["timings_per_token"]=true,
            ["return_progress"]=true

        };

        if(Request.Schema is not null)
            Body["response_format"]=new JsonObject { ["type"]="json_schema",["json_schema"]=new JsonObject { ["name"]="answer",["strict"]=true,["schema"]=JsonNode.Parse(Request.Schema) } };

        // Models without this setting ignore it. Documentation: tools/server/README.md of llama.cpp
        if(!Request.IsThinking)
            Body["chat_template_kwargs"]=new JsonObject { ["enable_thinking"]=false };

        return Body.ToJsonString();

    }
    // Converts a request into the JSON body expected by the engine.

    public void Dispose()
    {

        Client.Dispose();

    }
    // Releases the connection.

}
