// Change asked on a finished project: which files to touch, and how to come back.
using System;
using System.Collections.Generic;
using System.IO;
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

public class PlannedChange
{

    public string Path { get; set; }="";
    public string Change { get; set; }="";

}

public class ChangePlan
{

    public string Summary { get; set; }="";

    // True when the colors or the shapes of the whole application must change
    public bool NeedsStyle { get; set; }
    public List<PlannedChange> Files { get; set; }=new List<PlannedChange>();

}

public class ProjectChange
{

    public string Request { get; set; }="";
    public DateTime Time { get; set; }

    // Folder of the copy made just before the change
    public string Snapshot { get; set; }="";

}

public class ChangeBuilder
{

    public const int MAX_FILES=6;

    private const int MAX_ATTEMPTS=4;
    private const int FULL_TEXT_LIMIT=14000;
    private const string SCHEMA="{\"type\":\"object\",\"required\":[\"Summary\",\"NeedsStyle\",\"Files\"],\"properties\":{\"Summary\":{\"type\":\"string\"},\"NeedsStyle\":{\"type\":\"boolean\"},\"Files\":{\"type\":\"array\",\"items\":{\"type\":\"object\",\"required\":[\"Path\",\"Change\"],\"properties\":{\"Path\":{\"type\":\"string\"},\"Change\":{\"type\":\"string\"}}}}}}";

    private readonly IChatEngine Engine;
    private readonly AppPaths Paths;

    public ChangeBuilder(IChatEngine Engine,AppPaths Paths)
    {

        this.Engine=Engine;
        this.Paths=Paths;

    }
    // Keeps the engine and the folders.

    public async Task<ChangePlan> GetPlanAsync(ProjectState State,string Request,CancellationToken Cancellation)
    {

        ChatRequest Chat=new ChatRequest { Schema=SCHEMA,Temperature=0.2 };
        Chat.Messages.Add(new ChatMessage("system",Prompts.GetChangePlanPrompt(State.Language,State.HasWindow,MAX_FILES)));
        Chat.Messages.Add(new ChatMessage("user",GetProjectText(State)+"\nChange wanted by the user: "+Request));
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

public class ProjectHistory
{

    private const string STATE_FILE="etat.json";

    private readonly AppPaths Paths;

    public ProjectHistory(AppPaths Paths)
    {

        this.Paths=Paths;

    }
    // Keeps the folders.

    public string SetNewSnapshot(ProjectState State)
    {

        string Name="retouche-"+DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fffffff");
        string Folder=Path.Combine(Paths.Backups,State.Name,Name);
        ProjectWorkspace Workspace=new ProjectWorkspace(Paths,State.Name);
        List<PlannedFile> Files=State.Plan.GetFiles();

        for(int Index=0;Index<Files.Count;Index++)
        {

            string? Content=Workspace.GetText(Files[Index].Path);

            if(Content is null)
                continue;

            string Target=Path.Combine(Folder,Files[Index].Path);
            Directory.CreateDirectory(Path.GetDirectoryName(Target)!);
            File.WriteAllText(Target,Content);

        }

        // Written last: a copy without it is not complete and is never used
        JsonStore.SetValue(Path.Combine(Folder,STATE_FILE),State);

        return Name;

    }
    // Copies the whole project before a change.

    public void SetRestored(ProjectState State,string Snapshot)
    {

        string Folder=Path.Combine(Paths.Backups,State.Name,Path.GetFileName(Snapshot));
        ProjectState Old=JsonStore.GetValue<ProjectState>(Path.Combine(Folder,STATE_FILE))??throw new FileNotFoundException("La copie d'avant la retouche est introuvable.");
        string ProjectFolder=new ProjectWorkspace(Paths,State.Name).Folder;
        List<PlannedFile> Current=State.Plan.GetFiles();
        List<PlannedFile> Files=Old.Plan.GetFiles();

        for(int Index=0;Index<Current.Count;Index++)
        {

            string Extra=Path.Combine(ProjectFolder,ProjectWorkspace.GetNormalizedPath(Current[Index].Path));

            // A file created by the change goes away with it
            if(!Files.Exists(Item=>string.Equals(Item.Path,Current[Index].Path,StringComparison.OrdinalIgnoreCase))&&File.Exists(Extra))
                File.Delete(Extra);

        }

        for(int Index=0;Index<Files.Count;Index++)
        {

            string Source=Path.Combine(Folder,Files[Index].Path);

            if(!File.Exists(Source))
                continue;

            lock(ProjectWorkspace.FILE_LOCK)
            {

                File.Copy(Source,Path.Combine(ProjectFolder,ProjectWorkspace.GetNormalizedPath(Files[Index].Path)),true);

            }

        }

        State.Plan=Old.Plan;
        State.Blocks=Old.Blocks;
        State.Style=Old.Style;
        State.Changes=Old.Changes;
        State.PendingSnapshot="";

    }
    // Puts the files, the plan and the style back as they were.

}
