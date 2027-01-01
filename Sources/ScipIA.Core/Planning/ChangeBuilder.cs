// Asks the model which files a change concerns, and checks its answer.

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Compilers;
using ScipIA.Core.Engine;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Planning;

public class ChangeBuilder
{

    public const int MAX_FILES=6;

    private const int MAX_ATTEMPTS=4;
    private const int FULL_TEXT_LIMIT=14000;
    private const string SCHEMA="""
        {
            "type": "object",
            "required": ["Summary", "NeedsStyle", "Files"],
            "properties": {
                "Summary": {"type": "string"},
                "NeedsStyle": {"type": "boolean"},
                "Files": {
                    "type": "array",
                    "items": {
                        "type": "object",
                        "required": ["Path", "Change"],
                        "properties": {"Path": {"type": "string"}, "Change": {"type": "string"}}
                    }
                }
            }
        }
        """;

    private readonly IChatEngine Engine;
    private readonly AppPaths Paths;

    public ChangeBuilder(IChatEngine Engine,AppPaths Paths)
    {

        this.Engine=Engine;
        this.Paths=Paths;

    }
    // Keeps the engine and the folders.

    public async Task<ChangePlan> GetPlanAsync(ProjectState State,string Request,string Memory,CancellationToken Cancellation)
    {

        ChatRequest Chat=new ChatRequest { Schema=SCHEMA,Temperature=0.2 };
        Chat.Messages.Add(new ChatMessage("system",Prompts.GetChangePlanPrompt(State.Language,State.HasWindow,MAX_FILES)));
        Chat.Messages.Add(new ChatMessage("user",GetProjectText(State)
            +(Memory==""?"":"\nEarlier exchanges about this project. Follow what the user decided in them, the change may refer to them:\n"+Memory+"\n")
            +"\nChange wanted by the user: "+Request));
        string Problem="";

        for(int Attempt=0;Attempt<MAX_ATTEMPTS;Attempt++)
        {

            ChatResult Answer=await Engine.GetAnswerAsync(Chat,null,Cancellation);
            ChangePlan? Plan=null;

            try
            {

                Plan=JsonSerializer.Deserialize<ChangePlan>(Answer.Content);
                Problem=Plan is null?"The answer is empty.":SetValidated(Plan,State)??"";

            }
            catch(JsonException Error)
            {

                Problem="The answer is not valid JSON: "+Error.Message;

            }

            if(Plan is not null&&Problem=="")
                return Plan;

            Chat.Messages.RemoveRange(2,Chat.Messages.Count-2);
            Chat.Messages.Add(new ChatMessage("assistant",Answer.Content));
            Chat.Messages.Add(new ChatMessage("user","This answer is refused: "+Problem+" Return a corrected full answer."));

        }

        throw new InvalidOperationException("Retouche non comprise après "+MAX_ATTEMPTS+" essais. Décris-la autrement. Dernier problème : "+Problem);

    }
    // Asks the model which files to change until the answer is usable.

    private string GetProjectText(ProjectState State)
    {

        ProjectWorkspace Workspace=new ProjectWorkspace(Paths,State.Name);
        StringBuilder Text=new StringBuilder("Project: "+State.Plan.Summary+"\nFiles:\n");
        StringBuilder Full=new StringBuilder();
        StringBuilder Short=new StringBuilder();
        List<PlannedFile> Files=State.Plan.GetFiles();

        for(int Index=0;Index<Files.Count;Index++)
        {

            string Content=Workspace.GetText(Files[Index].Path)??"";
            Text.AppendLine("- "+Files[Index].Path+": "+Files[Index].Purpose);
            Full.Append("// "+Files[Index].Path+"\n"+Content+"\n");
            Short.Append(CodeReader.GetContract(Files[Index].Path,Content));

        }

        // A small project is given whole: the answer is then much more precise
        string Code=Full.Length<=FULL_TEXT_LIMIT?Full.ToString():Short.ToString();

        return Text+"Code:\n"+(Code.Length>FULL_TEXT_LIMIT?Code.Substring(0,FULL_TEXT_LIMIT):Code);

    }
    // Describes the project to the model.

    public static string? SetValidated(ChangePlan Plan,ProjectState State)
    {

        HashSet<string> Known=new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if(!State.HasWindow)
            Plan.NeedsStyle=false;

        if(Plan.Files.Count==0&&!Plan.NeedsStyle)
            return "No file is listed.";

        if(Plan.Files.Count>MAX_FILES)
            return "More than "+MAX_FILES+" files. Keep only the necessary ones.";

        for(int Index=0;Index<Plan.Files.Count;Index++)
        {

            string FilePath;

            try
            {

                FilePath=ProjectWorkspace.GetNormalizedPath(Plan.Files[Index].Path);

            }
            catch(UnauthorizedAccessException)
            {

                return "Forbidden file path: "+Plan.Files[Index].Path;

            }

            if(State.HasWindow&&(FilePath.StartsWith(WindowFoundation.FOLDER+"/",StringComparison.OrdinalIgnoreCase)||FilePath=="Program.cs"))
                return FilePath+" belongs to the foundation. Use NeedsStyle for the colors and shapes.";

            if(FilePath.EndsWith(".cs",StringComparison.Ordinal)!=(State.Language==ProjectLanguage.CSharp))
                return "Wrong kind of file: "+FilePath;

            if(!Known.Add(FilePath))
                return "File listed twice: "+FilePath;

            // The exact name already used wins, Windows does not see the difference of case
            PlannedFile? Existing=State.Plan.GetFiles().Find(Item=>string.Equals(Item.Path,FilePath,StringComparison.OrdinalIgnoreCase));
            Plan.Files[Index].Path=Existing?.Path??FilePath;

        }

        return null;

    }
    // Cleans the paths of an answer and returns its first problem, or null when it can be applied.

}
