// Describes a project to the model: what was asked, what was planned, what really exists.

using System;
using System.Collections.Generic;
using System.Text;
using ScipIA.Core.Agent;
using ScipIA.Core.Planning;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Memory;

public static class ProjectFolder
{

    public const int MAX_LENGTH=15000;
    private const int MAX_REQUEST_LENGTH=5000;
    private const int MAX_PLAN_LENGTH=4500;
    private const int MAX_CHANGE_COUNT=10;

    // Kept for the sentences around the code
    private const int NOTES_LENGTH=800;

    public static string GetText(AppPaths Paths,ProjectState State,string StatusName,string Question)
    {

        ProjectWorkspace Workspace=new ProjectWorkspace(Paths,State.Name);
        StringBuilder Text=new StringBuilder("Projet : "+State.Name+", "+(State.Language==ProjectLanguage.CSharp?"C#":"C")
            +(State.HasWindow?", application avec fenêtre Avalonia":", programme en console")+". État : "+StatusName+".\n");

        Text.Append("\nDemande d'origine de l'utilisateur :\n").Append(GetCut(State.Request,MAX_REQUEST_LENGTH)).Append('\n');
        Text.Append("\nPlan suivi :\n").Append(GetCut(GetPlanText(State),MAX_PLAN_LENGTH)).Append('\n');

        if(State.Changes.Count>0)
            Text.Append("\nRetouches déjà faites :\n");

        for(int Index=Math.Max(0,State.Changes.Count-MAX_CHANGE_COUNT);Index<State.Changes.Count;Index++)
            Text.Append("- ").Append(GetCut(State.Changes[Index].Request,200)).Append('\n');

        if(State.Report!="")
            Text.Append("\nDernier compte rendu :\n").Append(GetCut(State.Report,800)).Append('\n');

        return Text+GetCodeText(State,Workspace,Question,MAX_LENGTH-Text.Length);

    }
    // Writes the folder of a project, always below the maximum length.

    private static string GetPlanText(ProjectState State)
    {

        StringBuilder Text=new StringBuilder(State.Plan.Summary+"\n");

        for(int Index=0;Index<State.Plan.Blocks.Count;Index++)
        {

            PlannedBlock Block=State.Plan.Blocks[Index];
            bool IsDone=State.Blocks.TryGetValue(Block.Name,out BlockState? Progress)&&Progress.IsDone;
            Text.Append("- ").Append(Block.Name).Append(IsDone?" (fait) : ":" (pas encore fait) : ").Append(GetCut(Block.Purpose,180)).Append('\n');

        }

        return Text.ToString();

    }
    // Writes the blocks with their progress.

    private static string GetCodeText(ProjectState State,ProjectWorkspace Workspace,string Question,int Limit)
    {

        List<PlannedFile> Planned=State.Plan.GetFiles();
        List<(string Path,string Full,string Short)> Files=new List<(string Path,string Full,string Short)>();
        int Length=NOTES_LENGTH;

        for(int Index=0;Index<Planned.Count;Index++)
        {

            string? Content=Workspace.GetText(Planned[Index].Path);

            if(Content is null)
                continue;

            string FilePath=Planned[Index].Path;
            Files.Add((FilePath,"// "+FilePath+" (complet)\n"+GetCompact(Content)+"\n",CodeReader.GetContract(FilePath,Content)));
            Length+=Files[Files.Count-1].Short.Length;

        }

        if(Files.Count==0)
            return "\nAucun fichier n'est encore écrit.\n";

        HashSet<int> Whole=new HashSet<int>();

        // Two passes: the files named in the question, then the others from the last one, which links everything
        for(int Pass=0;Pass<2;Pass++)
        {

            for(int Index=Files.Count-1;Index>=0;Index--)
            {

                int Growth=Files[Index].Full.Length-Files[Index].Short.Length;
                bool IsNamed=Question.Contains(System.IO.Path.GetFileNameWithoutExtension(Files[Index].Path),StringComparison.OrdinalIgnoreCase);

                if(Whole.Contains(Index)||(Pass==0&&!IsNamed)||Length+Growth>Limit)
                    continue;

                Whole.Add(Index);
                Length+=Growth;

            }

        }

        StringBuilder Text=new StringBuilder("\nCode actuel. Seuls les fichiers marqués (complet) sont montrés en entier, les autres n'ont que leurs signatures publiques : "
            +"ne dis jamais qu'une de leurs fonctions est vide, tu ne la vois pas.\n");
        StringBuilder Missing=new StringBuilder();

        for(int Index=0;Index<Files.Count;Index++)
        {

            string Part=Whole.Contains(Index)?Files[Index].Full:Files[Index].Short;

            if(Part==""||Text.Length+Part.Length>Limit-NOTES_LENGTH/2)
                Missing.Append(Missing.Length==0?"":", ").Append(Files[Index].Path);
            else
                Text.Append(Part);

        }

        if(Missing.Length>0)
            Text.Append("Fichiers existants non montrés, faute de place : ").Append(GetCut(Missing.ToString(),250)).Append('\n');

        return Text.ToString();

    }
    // Writes the signatures of every file, and the whole code of the most useful ones.

    private static string GetCompact(string Content)
    {

        StringBuilder Text=new StringBuilder();
        string[] Lines=Content.Replace("\r\n","\n").Split('\n');

        for(int Index=0;Index<Lines.Length;Index++)
        {

            if(!string.IsNullOrWhiteSpace(Lines[Index])&&!Lines[Index].StartsWith("using ",StringComparison.Ordinal))
                Text.Append(Lines[Index].TrimEnd()).Append('\n');

        }

        return Text.ToString();

    }
    // Removes the blank lines and the using, which teach nothing here.

    private static string GetCut(string Text,int Limit)
    {

        return Text.Length>Limit?Text.Substring(0,Limit)+" [suite coupée]":Text;

    }
    // Cuts a long text, and says so.

}
