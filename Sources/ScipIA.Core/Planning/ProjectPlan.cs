// Splits a project into small blocks, each one light enough for a local model.
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Compilers;
using ScipIA.Core.Engine;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Planning;

public class PlannedFile
{

    public string Path { get; set; }="";
    public string Purpose { get; set; }="";

}

public class PlannedBlock
{

    public string Name { get; set; }="";
    public string Purpose { get; set; }="";
    public List<string> DependsOn { get; set; }=new List<string>();
    public List<PlannedFile> Files { get; set; }=new List<PlannedFile>();

}

public class ProjectPlan
{

    public string Summary { get; set; }="";
    public List<PlannedBlock> Blocks { get; set; }=new List<PlannedBlock>();

    public PlannedBlock? GetBlock(string Name)
    {

        for(int Index=0;Index<Blocks.Count;Index++)
        {

            if(Blocks[Index].Name==Name)
                return Blocks[Index];

        }

        return null;

    }
    // Finds a block by its name.

    public List<PlannedFile> GetFiles()
    {

        List<PlannedFile> Files=new List<PlannedFile>();

        for(int Index=0;Index<Blocks.Count;Index++)
            Files.AddRange(Blocks[Index].Files);

        return Files;

    }
    // Lists the files of every block, in order.

}

public static class PlanChecker
{

    public static string? SetValidated(ProjectPlan Plan,string EntryFile,int MaxFilesPerBlock,bool IsBlockModeEnabled)
    {

        HashSet<string> Names=new HashSet<string>();
        HashSet<string> Files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int EntryBlock=-1;

        if(Plan.Blocks.Count==0)
            return "The plan has no block.";

        if(!IsBlockModeEnabled&&Plan.Blocks.Count>1)
            return "The plan must have exactly one block.";

        for(int BlockIndex=0;BlockIndex<Plan.Blocks.Count;BlockIndex++)
        {

            PlannedBlock Block=Plan.Blocks[BlockIndex];

            if(!ProjectWorkspace.IsNameValid(Block.Name)||Names.Contains(Block.Name))
                return "Invalid or duplicated block name: "+Block.Name;

            if(Block.Files.Count==0)
                return "Block "+Block.Name+" has no file.";

            if(IsBlockModeEnabled&&Block.Files.Count>MaxFilesPerBlock)
                return "Block "+Block.Name+" has more than "+MaxFilesPerBlock+" files. Split it.";

            // Names holds only the previous blocks, which also makes cycles impossible
            for(int Index=0;Index<Block.DependsOn.Count;Index++)
            {

                if(!Names.Contains(Block.DependsOn[Index]))
                    return "Block "+Block.Name+" depends on "+Block.DependsOn[Index]+", which is not an earlier block.";

            }

            Names.Add(Block.Name);

            for(int Index=0;Index<Block.Files.Count;Index++)
            {

                try
                {

                    Block.Files[Index].Path=ProjectWorkspace.GetNormalizedPath(Block.Files[Index].Path);

                }
                catch(UnauthorizedAccessException)
                {

                    return "Forbidden file path: "+Block.Files[Index].Path;

                }

                // The foundation belongs to ScipIA, a second start would not even compile
                if(EntryFile==WindowFoundation.ENTRY_FILE&&(Block.Files[Index].Path.StartsWith(WindowFoundation.FOLDER+"/",StringComparison.OrdinalIgnoreCase)||Block.Files[Index].Path=="Program.cs"))
                    return "Already provided, never plan it: "+Block.Files[Index].Path;

                if(!Files.Add(Block.Files[Index].Path))
                    return "File planned twice: "+Block.Files[Index].Path;

                if(Block.Files[Index].Path==EntryFile)
                    EntryBlock=BlockIndex;

            }

        }

        return EntryBlock==Plan.Blocks.Count-1?null:"The last block must contain "+EntryFile+" at the project root.";

    }
    // Cleans the paths of a plan and returns its first problem, or null when it can be built block after block.

}

public class PlanBuilder
{

    private const int MAX_ATTEMPTS=4;
    private const string SCHEMA="{\"type\":\"object\",\"required\":[\"Summary\",\"Blocks\"],\"properties\":{\"Summary\":{\"type\":\"string\"},\"Blocks\":{\"type\":\"array\",\"items\":{\"type\":\"object\",\"required\":[\"Name\",\"Purpose\",\"DependsOn\",\"Files\"],\"properties\":{\"Name\":{\"type\":\"string\"},\"Purpose\":{\"type\":\"string\"},\"DependsOn\":{\"type\":\"array\",\"items\":{\"type\":\"string\"}},\"Files\":{\"type\":\"array\",\"items\":{\"type\":\"object\",\"required\":[\"Path\",\"Purpose\"],\"properties\":{\"Path\":{\"type\":\"string\"},\"Purpose\":{\"type\":\"string\"}}}}}}}}}";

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
