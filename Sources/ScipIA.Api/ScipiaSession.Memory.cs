// Conversation of the user, about a project or not, with what was said before.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;
using ScipIA.Core.Memory;

namespace ScipIA.Api;

public partial class ScipiaSession
{

    // About three characters per token, half of the context is kept for the answer
    private const double HISTORY_CHARACTERS_PER_TOKEN=1.5;
    private const int SAFETY_LENGTH=600;
    private const int CHANGE_MEMORY_LENGTH=5000;
    private const int MIN_TOPIC_LENGTH=5;

    private readonly MemoryStore Memories;

    // Project being built or changed right now, empty otherwise
    public string WorkedProject { get; private set; }="";

    //[Section Topic]

    public string GetTopic(string Text,string Current)
    {

        string Written=GetLetters(Text);
        string Topic="";
        int Length=0;
        List<ProjectState> States=GetProjects();

        for(int Index=0;Index<States.Count;Index++)
        {

            string Name=GetLetters(States[Index].Name);
            string Short=Name.StartsWith("projet",StringComparison.Ordinal)?Name.Substring(6):Name;
            bool IsNamed=Short.Length>=MIN_TOPIC_LENGTH&&Written.Contains(Short,StringComparison.Ordinal);

            // The longest name wins: BuzzerTest must not be taken for Buzzer
            if(IsNamed&&Short.Length>Length)
            {

                Topic=States[Index].Name;
                Length=Short.Length;

            }

        }

        return Topic!=""?Topic:Current!=""&&GetProject(Current) is not null?Current:"";

    }
    // Returns the project named in a text, or the current one.

    private static string GetLetters(string Text)
    {

        StringBuilder Letters=new StringBuilder();

        for(int Index=0;Index<Text.Length;Index++)
        {

            if(char.IsLetterOrDigit(Text[Index]))
                Letters.Append(char.ToLowerInvariant(Text[Index]));

        }

        return Letters.ToString();

    }
    // Keeps only letters and digits, so "Projet Buzzer" and ProjetBuzzer are the same.

    public void SetTopicSaved(string Name)
    {

        if(Settings.TopicName==Name)
            return;

        Settings.TopicName=Name;
        SetSettingsSaved();

    }
    // Remembers the project followed by the conversation.

    public string GetStatusName(ProjectState State)
    {

        // A stopped work keeps the same saved status as a running one
        return State.Status switch
        {

            BuildStatus.Completed=>"terminé",
            BuildStatus.Refused=>"lot refusé",
            BuildStatus.Blocked=>"bloqué",
            _=>WorkedProject==State.Name?"en cours":"interrompu"

        };

    }
    // Returns the French name of the real status of a project.

    //[Section Conversation]

    public async Task<ChatResult> GetReplyAsync(string Text,Action<string>? TokenReceived,CancellationToken Cancellation,string Topic="",Action<ChatResult>? Answered=null)
    {

        ProjectState? State=Topic==""?null:GetProject(Topic);
        string Name=State?.Name??"";
        ProjectMemory Memory=Memories.GetMemory(Name);
        string Instructions=Prompts.CHAT+(State is null?"":Prompts.PROJECT_CHAT+ProjectFolder.GetText(Paths,State,GetStatusName(State),Text))
            +(Memory.Summary==""?"":"\n\nRésumé des échanges précédents :\n"+Memory.Summary);
        int Limit=(int)(GetContextSize()*HISTORY_CHARACTERS_PER_TOKEN)-Instructions.Length-Text.Length-SAFETY_LENGTH;
        ChatRequest Request=new ChatRequest { Temperature=0.6,MaxTokens=GetContextSize()/2 };
        Request.Messages.Add(new ChatMessage("system",Instructions));

        for(int Index=Memory.GetRecentStart(Limit);Index<Memory.Exchanges.Count;Index++)
        {

            Request.Messages.Add(new ChatMessage("user",Memory.Exchanges[Index].Question));
            Request.Messages.Add(new ChatMessage("assistant",Memory.Exchanges[Index].Answer));

        }

        Request.Messages.Add(new ChatMessage("user",Text));

        return await GetTrackedAsync("Réponse à ta question",async ()=>
        {

            ChatResult Answer=await Engine.GetAnswerAsync(Request,TokenReceived,Cancellation);

            // Saved only now, so a cancelled answer leaves the conversation clean
            Memory=Memories.SetExchangeAdded(Name,Text,Answer.Content);
            Answered?.Invoke(Answer);
            await SetMemoryCondensedAsync(Name,Memory,Cancellation);

            return Answer;

        },Result=>"Réponse donnée");

    }
    // Answers a message with the current model, knowing the project and what was said before.

    private async Task SetMemoryCondensedAsync(string Name,ProjectMemory Memory,CancellationToken Cancellation)
    {

        if(!MemoryKeeper.IsFull(Memory))
            return;

        try
        {

            Activity.SetTask("Mise à jour de la mémoire");
            ProjectMemory? Condensed=await new MemoryKeeper(Engine).GetCondensedAsync(Memory,Cancellation);

            if(Condensed is not null)
                Memories.SetMemory(Name,Condensed);

        }
        catch(Exception Error) when(Error is not OutOfMemoryException)
        {

            // The answer is already given and the exchanges are saved: this work is simply done next time
            Activity.SetTask("Mémoire gardée telle quelle : "+Error.Message);

        }

    }
    // Sums up the old exchanges when there are too many of them.

    private int GetContextSize()
    {

        return Model?.ContextSize??8192;

    }
    // Returns the memory of the current model, in tokens.

    private string GetChangeMemory(string Name)
    {

        ProjectMemory Memory=Memories.GetMemory(Name);
        StringBuilder Text=new StringBuilder(Memory.Summary);

        for(int Index=Memory.GetRecentStart(CHANGE_MEMORY_LENGTH-Memory.Summary.Length);Index<Memory.Exchanges.Count;Index++)
            Text.Append("\nUser: ").Append(Memory.Exchanges[Index].Question).Append("\nScipIA: ").Append(Memory.Exchanges[Index].Answer);

        // The end of a last long exchange is worth more than nothing
        if(Text.Length==Memory.Summary.Length&&Memory.Exchanges.Count>0)
        {

            MemoryExchange Last=Memory.Exchanges[Memory.Exchanges.Count-1];
            int Room=Math.Max(0,CHANGE_MEMORY_LENGTH-Memory.Summary.Length);
            string Exchange="\nUser: "+Last.Question+"\nScipIA: "+Last.Answer;
            Text.Append(Exchange.Length>Room?Exchange.Substring(Exchange.Length-Room):Exchange);

        }

        return Text.ToString().Trim();

    }
    // Writes what was said about a project, for a change.

    public ProjectMemory GetMemory(string Name)
    {

        return Memories.GetMemory(Name);

    }
    // Returns what ScipIA remembers of a project, to show it to the user.

    public void SetMemoryForgotten(string Name)
    {

        Memories.SetForgotten(Name);

    }
    // Erases the exchanges about a project. Its plan and its code stay.

    public void SetConversationCleared()
    {

        Memories.SetForgotten("");

    }
    // Starts a new general conversation. The memory of the projects stays.

}
