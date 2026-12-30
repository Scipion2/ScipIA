// Projects in the console: creation, resumption and style.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Api;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;
using ScipIA.Core.Planning;

namespace ScipIA.User.ConsoleApp;

public static partial class Program
{

    private static async Task SetProjectCreatedAsync(ScipiaSession Session,CancellationToken Cancellation)
    {

        ModelProfile? Stronger=Session.GetProjectModel();

        if(Stronger is not null&&IsConfirmed("Pour du code, "+Stronger.DisplayName+" est conseillé. L'utiliser ?"))
            await Session.SetModelAsync(Stronger.Id,Cancellation);

        Console.Write("Nom du projet : ");
        string Name=Session.GetProjectName((Console.ReadLine()??"").Trim());
        Console.WriteLine("Nom retenu : "+Name);
        Console.Write("Langage (C# ou C) : ");
        string LanguageName=(Console.ReadLine()??"").Trim().ToUpperInvariant();

        if(LanguageName!="C#"&&LanguageName!="C")
            throw new ArgumentException("Langage inconnu.");

        bool HasWindow=LanguageName=="C#"&&IsConfirmed("Une application avec une fenêtre ?");
        Console.WriteLine("Décris le projet, puis valide une ligne vide :");
        StringBuilder Request=new StringBuilder();

        for(string? Line=Console.ReadLine();!string.IsNullOrWhiteSpace(Line);Line=Console.ReadLine())
            Request.AppendLine(Line);

        if(Request.Length==0)
            throw new ArgumentException("Description vide.");

        Console.WriteLine("Préparation du plan, sans rien écrire...");
        ProjectState State=await Session.GetNewProjectAsync(Name,LanguageName=="C"?ProjectLanguage.C:ProjectLanguage.CSharp,HasWindow,Request.ToString(),Cancellation);
        SetPlanShown(State);

        if(HasWindow)
            await SetStyleChosenAsync(Session,State,Cancellation);

        if(IsConfirmed("Ce plan te convient ?"))
            await SetProjectBuiltAsync(Session,State,Cancellation);

    }
    // Asks for the project, shows its plan, then builds it.

    private static async Task SetStyleChosenAsync(ScipiaSession Session,ProjectState State,CancellationToken Cancellation)
    {

        string Wish="";

        for(;State.Style is null;)
        {

            Console.WriteLine("Recherche de trois styles...");
            List<ProjectStyle> Styles=await Session.GetStylesAsync(State,Wish,Cancellation);

            for(int Index=0;Index<Styles.Count;Index++)
                Console.WriteLine((Index+1)+". "+Styles[Index].Name+" : "+Styles[Index].Description);

            Console.Write("Numéro du style, ou décris celui que tu veux : ");
            Wish=(Console.ReadLine()??"1").Trim();

            if(int.TryParse(Wish,out int Number)&&Number>=1&&Number<=Styles.Count)
                State.Style=Styles[Number-1];

        }

    }
    // Proposes styles until one is chosen.

    private static void SetPlanShown(ProjectState State)
    {

        Console.WriteLine("\n"+State.Plan.Summary);

        for(int BlockIndex=0;BlockIndex<State.Plan.Blocks.Count;BlockIndex++)
        {

            Console.WriteLine((BlockIndex+1)+". "+State.Plan.Blocks[BlockIndex].Name+" : "+State.Plan.Blocks[BlockIndex].Purpose);

            for(int Index=0;Index<State.Plan.Blocks[BlockIndex].Files.Count;Index++)
                Console.WriteLine("   - "+State.Plan.Blocks[BlockIndex].Files[Index].Path);

        }

    }
    // Prints the blocks of a plan.

    private static async Task SetProjectBuiltAsync(ScipiaSession Session,ProjectState State,CancellationToken Cancellation)
    {

        await Session.SetProjectBuiltAsync(State,new ConsoleApprover(),SetProgressShown,Cancellation);

        string Result=State.Status==BuildStatus.Completed?"Projet terminé : tous les blocs compilent. Relis le code avant de le lancer.":"Projet arrêté. "+State.Report;
        Console.WriteLine("\n"+Result);

    }
    // Builds a project and prints its result.

    private static void SetProgressShown(string Text)
    {

        Console.WriteLine(DateTime.Now.ToString("HH:mm:ss")+"  "+Text);

    }
    // Prints one step with its time.

    private static async Task SetProjectResumedAsync(ScipiaSession Session,string Name,CancellationToken Cancellation)
    {

        ProjectState? State=Name==""?null:Session.GetProject(Name);

        if(State is not null)
        {

            await SetProjectBuiltAsync(Session,State,Cancellation);
            return;

        }

        List<ProjectState> States=Session.GetProjects();

        if(States.Count==0)
            Console.WriteLine("Aucun projet enregistré.");

        for(int Index=0;Index<States.Count;Index++)
            Console.WriteLine(States[Index].Name.PadRight(24)+GetStatusName(States[Index].Status));

    }
    // Resumes the project given, or lists the projects.

    private static string GetStatusName(BuildStatus Status)
    {

        return Status switch { BuildStatus.Completed=>"terminé",BuildStatus.Refused=>"lot refusé",BuildStatus.Blocked=>"bloqué",_=>"interrompu" };

    }
    // Returns the French name of a status.

}
