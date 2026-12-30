// Asks the model for the plan of a project.

using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;

namespace ScipIA.Core.Planning;

public class PlanBuilder
{

    private const int MAX_ATTEMPTS=4;
    private const string SCHEMA="""
        {
            "type": "object",
            "required": ["Summary", "Blocks"],
            "properties": {
                "Summary": {"type": "string"},
                "Blocks": {
                    "type": "array",
                    "items": {
                        "type": "object",
                        "required": ["Name", "Purpose", "DependsOn", "Files"],
                        "properties": {
                            "Name": {"type": "string"},
                            "Purpose": {"type": "string"},
                            "DependsOn": {"type": "array", "items": {"type": "string"}},
                            "Files": {
                                "type": "array",
                                "items": {
                                    "type": "object",
                                    "required": ["Path", "Purpose"],
                                    "properties": {"Path": {"type": "string"}, "Purpose": {"type": "string"}}
                                }
                            }
                        }
                    }
                }
            }
        }
        """;

    private readonly IChatEngine Engine;

    public PlanBuilder(IChatEngine Engine)
    {

        this.Engine=Engine;

    }
    // Keeps the engine used to think about the plan.

    public async Task<ProjectPlan> GetPlanAsync(string Request,ProjectLanguage Language,bool HasWindow,string EntryFile,int MaxFilesPerBlock,bool IsBlockModeEnabled,CancellationToken Cancellation)
    {

        ChatRequest Chat=new ChatRequest { Schema=SCHEMA,Temperature=0.2 };
        Chat.Messages.Add(new ChatMessage("system",Prompts.GetPlanPrompt(Language,HasWindow,EntryFile,MaxFilesPerBlock,IsBlockModeEnabled)));
        Chat.Messages.Add(new ChatMessage("user",Request));
        string Problem="";

        for(int Attempt=0;Attempt<MAX_ATTEMPTS;Attempt++)
        {

            ChatResult Answer=await Engine.GetAnswerAsync(Chat,null,Cancellation);
            ProjectPlan? Plan=null;

            try
            {

                Plan=JsonSerializer.Deserialize<ProjectPlan>(Answer.Content);
                Problem=Plan is null?"The plan is empty.":PlanChecker.SetValidated(Plan,EntryFile,MaxFilesPerBlock,IsBlockModeEnabled)??"";

            }
            catch(JsonException Error)
            {

                Problem="The plan is not valid JSON: "+Error.Message;

            }

            if(Plan is not null&&Problem=="")
                return Plan;

            // Only the last wrong plan is kept, to save memory
            Chat.Messages.RemoveRange(2,Chat.Messages.Count-2);
            Chat.Messages.Add(new ChatMessage("assistant",Answer.Content));
            Chat.Messages.Add(new ChatMessage("user","This plan is refused: "+Problem+" Return a corrected full plan."));

        }

        throw new InvalidOperationException("Aucun plan valable après "+MAX_ATTEMPTS+" essais. Dernier problème : "+Problem);

    }
    // Asks the model for a plan until it respects every rule.

}
