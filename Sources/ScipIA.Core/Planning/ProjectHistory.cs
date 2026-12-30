// Copies a project before a change, and puts it back.

using System;
using System.Collections.Generic;
using System.IO;
using ScipIA.Core.Agent;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Planning;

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
