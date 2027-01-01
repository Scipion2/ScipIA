// Tests of the conversation and of the projects.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Api;
using ScipIA.Core.Agent;
using ScipIA.Core.Compilers;
using ScipIA.Core.Engine;
using ScipIA.Core.Planning;
using ScipIA.Core.Platform;
using ScipIA.Core.Storage;

namespace ScipIA.Tests;

public static partial class Program
{

    //[Section Conversation]

    private static async Task SetModelSwitchTestedAsync()
    {

        AppPaths Paths=GetPaths();
        File.WriteAllText(Path.Combine(Paths.Models,"gpt-oss-20b-MXFP4.gguf"),"");
        File.WriteAllText(Path.Combine(Paths.Models,"Qwen3.8-27B-Q4_K_M.gguf"),"");
        ModelCatalog Catalog=new ModelCatalog(Paths);
        ScriptedEngine Engine=new ScriptedEngine("One","Two");
        await using ScipiaSession Session=new ScipiaSession(Paths,Catalog,Engine);
        await Session.SetModelAsync("leger",CancellationToken.None);
        await Session.GetReplyAsync("First",null,CancellationToken.None);
        await Session.SetModelAsync("puissant",CancellationToken.None);
        await Session.GetReplyAsync("Second",null,CancellationToken.None);
        SetChecked(Engine.Model?.Id=="puissant","Modele inchange");
        SetChecked(Engine.Requests[1].Messages.Count==4&&Engine.Requests[1].Messages[2].Content=="One","Conversation perdue");

    }
    // Checks that the second model receives what was said to the first.

    private static async Task SetHistoryTestedAsync()
    {

        AppPaths Paths=GetPaths();
        File.WriteAllText(Path.Combine(Paths.Models,"gpt-oss-20b-MXFP4.gguf"),"");
        string Long=new string('a',10000);
        ScriptedEngine Engine=new ScriptedEngine(Long,Long,"- Rien de décidé.","End");
        await using ScipiaSession Session=new ScipiaSession(Paths,new ModelCatalog(Paths),Engine);
        await Session.SetModelAsync("leger",CancellationToken.None);
        await Session.GetReplyAsync("First",null,CancellationToken.None);
        await Session.GetReplyAsync("Second",null,CancellationToken.None);
        await Session.GetReplyAsync("Third",null,CancellationToken.None);
        SetChecked(Engine.Requests[3].Messages.Count==6||Engine.Requests[3].Messages.Count==4,"Historique inattendu");

        int Total=0;

        for(int Index=0;Index<Engine.Requests[3].Messages.Count;Index++)
            Total+=Engine.Requests[3].Messages[Index].Content.Length;

        SetChecked(Total<16384*1.5+1000,"Historique trop long : "+Total);

    }
    // Checks that old exchanges are dropped before the memory overflows.

    private static async Task SetSettingsTestedAsync()
    {

        AppPaths Paths=GetPaths();
        ModelCatalog Catalog=new ModelCatalog(Paths);
        await using ScipiaSession First=new ScipiaSession(Paths,Catalog,new ScriptedEngine());
        First.Settings.IsBlockModeEnabled=false;
        First.Settings.MaxFilesPerBlock=5;
        First.SetSettingsSaved();
        await using ScipiaSession Second=new ScipiaSession(Paths,Catalog,new ScriptedEngine());
        SetChecked(!Second.Settings.IsBlockModeEnabled&&Second.Settings.MaxFilesPerBlock==5,"Reglages perdus");

    }
    // Checks that the settings survive a restart.

    //[Section Projects]

    private static async Task SetCSharpProjectTestedAsync()
    {

        AppPaths Paths=GetPaths();
        ScriptedApprover Approver=new ScriptedApprover();
        ProjectState State=GetState();
        await new ProjectBuilder(Paths,new ScriptedEngine(GREETER,ENTRY),Approver,SetProgressIgnored).SetProjectBuiltAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Completed,"Etat : "+State.Status+" "+State.Report);
        SetChecked(Approver.Batches.Count==2,"Un accord par bloc attendu");

        (int ExitCode,string Output)=await ProcessRunner.GetOutputAsync("dotnet",[Path.Combine(Paths.Projects,"Demo","bin","Debug","net10.0","Demo.dll")],Paths.Projects,TimeSpan.FromMinutes(1),CancellationToken.None);
        SetChecked(ExitCode==0&&Output.Trim()=="Bonjour","Sortie : "+Output);

    }
    // Builds the sample with the real compiler, then runs it.

    private static async Task SetCorrectionTestedAsync()
    {

        ScriptedEngine Engine=new ScriptedEngine(GREETER,BROKEN,ENTRY);
        ProjectState State=GetState();
        await new ProjectBuilder(GetPaths(),Engine,new ScriptedApprover(),SetProgressIgnored).SetProjectBuiltAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Completed&&State.Blocks["Main"].CorrectionCount==1,"Correction absente : "+State.Report);
        SetChecked(Engine.Requests[2].Messages[1].Content.Contains("CS0103"),"Erreur non transmise au modele");

    }
    // Checks that a compiler error is sent back and fixed.

    private static async Task SetRefusalTestedAsync()
    {

        AppPaths Paths=GetPaths();
        ScriptedEngine Engine=new ScriptedEngine(GREETER);
        ProjectState State=GetState();
        await new ProjectBuilder(Paths,Engine,new ScriptedApprover(0),SetProgressIgnored).SetProjectBuiltAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Refused&&Engine.Requests.Count==0,"Travail fait malgre le refus");
        SetChecked(Directory.GetFileSystemEntries(Paths.Projects).Length==0,"Fichier ecrit malgre le refus");

    }
    // Checks that a refusal stops everything.

    private static async Task SetResumeTestedAsync()
    {

        AppPaths Paths=GetPaths();
        ProjectState State=GetState();

        try
        {

            await new ProjectBuilder(Paths,new ScriptedEngine(GREETER,"STOP"),new ScriptedApprover(),SetProgressIgnored).SetProjectBuiltAsync(State,CancellationToken.None);

        }
        catch(IOException)
        {
        }

        ProjectState Saved=JsonStore.GetValue<ProjectState>(Path.Combine(Paths.States,"Demo.json"))!;
        SetChecked(Saved.Blocks["Greeting"].IsDone&&!Saved.Blocks["Main"].IsDone,"Progression mal enregistree");

        ScriptedEngine Engine=new ScriptedEngine(ENTRY);
        ScriptedApprover Approver=new ScriptedApprover();
        await new ProjectBuilder(Paths,Engine,Approver,SetProgressIgnored).SetProjectBuiltAsync(Saved,CancellationToken.None);
        SetChecked(Saved.Status==BuildStatus.Completed&&Engine.Requests.Count==1,"Travail refait");
        SetChecked(Approver.Batches.Count==0,"Lot deja accepte redemande");

    }
    // Cuts the generation, then resumes from the saved file.

    private static async Task SetBlockedTestedAsync()
    {

        AppPaths Paths=GetPaths();
        ProjectState State=GetState();
        ScriptedEngine Engine=new ScriptedEngine(GREETER,BROKEN,BROKEN,BROKEN,BROKEN);
        ProjectBuilder Builder=new ProjectBuilder(Paths,Engine,new ScriptedApprover(),SetProgressIgnored) { MaxCorrections=3 };
        await Builder.SetProjectBuiltAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Blocked&&State.Report.Contains("CS0103"),"Etat : "+State.Status);
        SetChecked(Engine.Requests[4].Messages[1].Content.Contains("from scratch"),"Aucun changement d'approche");

        ProjectBuilder Second=new ProjectBuilder(Paths,new ScriptedEngine(ENTRY),new ScriptedApprover(),SetProgressIgnored);
        await Second.SetProjectBuiltAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Completed,"Reprise impossible apres un blocage");

    }
    // Checks the change of approach, the clean stop, and the resume.

    private static async Task SetTruncatedTestedAsync()
    {

        ScriptedEngine Engine=new ScriptedEngine("CUT",GREETER,ENTRY);
        ProjectState State=GetState();
        await new ProjectBuilder(GetPaths(),Engine,new ScriptedApprover(),SetProgressIgnored).SetProjectBuiltAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Completed&&Engine.Requests.Count==3,"Reponse coupee mal geree");

    }
    // Checks that a cut file is asked again.

    private static async Task SetCProjectTestedAsync()
    {

        AppPaths Paths=GetPaths();

        if(new CCompiler(Paths).GetCompilerPath() is null)
            throw new NotSupportedException("gcc absent, a verifier avec /diagnostic");

        ProjectPlan Plan=new ProjectPlan { Summary="Sum" };
        PlannedBlock Math=new PlannedBlock { Name="Sum" };
        Math.Files.Add(new PlannedFile { Path="Sum/Sum.h" });
        Math.Files.Add(new PlannedFile { Path="Sum/Sum.c" });
        PlannedBlock Entry=new PlannedBlock { Name="Main" };
        Entry.DependsOn.Add("Sum");
        Entry.Files.Add(new PlannedFile { Path="main.c" });
        Plan.Blocks.Add(Math);
        Plan.Blocks.Add(Entry);
        ProjectState State=new ProjectState { Name="DemoC",Language=ProjectLanguage.C,Plan=Plan };
        ScriptedEngine Engine=new ScriptedEngine("```c\n#ifndef SUM_H\n#define SUM_H\nint GetSum(int A,int B);\n#endif\n```","```c\n#include \"Sum/Sum.h\"\nint GetSum(int A,int B) { return A+B; }\n```","```c\n#include \"Sum/Sum.h\"\nint main(void) { return Missing; }\n```","```c\n#include <stdio.h>\n#include \"Sum/Sum.h\"\nint main(void) { printf(\"%d\",GetSum(2,3)); return 0; }\n```");
        await new ProjectBuilder(Paths,Engine,new ScriptedApprover(),SetProgressIgnored).SetProjectBuiltAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Completed&&State.Blocks["Main"].CorrectionCount==1,"Etat : "+State.Status+" "+State.Report);

        string ProgramPath=Path.Combine(Paths.Projects,"DemoC","bin","DemoC"+(OperatingSystem.IsWindows()?".exe":""));
        (int ExitCode,string Output)=await ProcessRunner.GetOutputAsync(ProgramPath,[],Paths.Projects,TimeSpan.FromMinutes(1),CancellationToken.None);
        SetChecked(ExitCode==0&&Output=="5","Sortie : "+Output);

    }
    // Builds a C project with one correction, then runs it.

    private static async Task SetStylesTestedAsync()
    {

        // A color becomes source code, so nothing else than a color may pass
        string[] Dangerous=["red","#FFF","#12345G","#1234567","\");Process.Start(\"","#-12345","# 12345",""];

        for(int Index=0;Index<Dangerous.Length;Index++)
            SetChecked(!StyleChecker.IsColor(Dangerous[Index]),"Couleur acceptee : "+Dangerous[Index]);

        ProjectStyle Unreadable=new ProjectStyle { Name="A\nB",Background="#FFFFFF",Surface="#000000",Text="#EEEEEE",MutedText="#DDDDDD",Accent="#FFFF00",AccentText="#FFFFFF",Rounding=500 };
        List<ProjectStyle> Styles=StyleChecker.GetDefaults();
        Styles.Add(StyleChecker.GetCorrected(Unreadable)!);

        for(int Index=0;Index<Styles.Count;Index++)
        {

            ProjectStyle Style=Styles[Index];
            double Worst=Math.Min(Math.Min(StyleChecker.GetContrast(Style.Text,Style.Background),StyleChecker.GetContrast(Style.Text,Style.Surface)),Math.Min(Math.Min(StyleChecker.GetContrast(Style.MutedText,Style.Background),StyleChecker.GetContrast(Style.MutedText,Style.Surface)),StyleChecker.GetContrast(Style.AccentText,Style.Accent)));
            SetChecked(Worst>=4.5&&Style.Rounding<=24&&!Style.Name.Contains('\n'),"Style illisible : "+Style.Name+" "+Worst);

        }

        // A model that answers anything never stops a project
        List<ProjectStyle> Rescued=await new StyleBuilder(new ScriptedEngine("rien")).GetStylesAsync("x","y","",CancellationToken.None);
        SetChecked(Rescued.Count==3,"Styles de secours absents");

        ProjectPlan Plan=new ProjectPlan();
        PlannedBlock Main=new PlannedBlock { Name="Main" };
        Main.Files.Add(new PlannedFile { Path="MainWindow.cs" });
        Main.Files.Add(new PlannedFile { Path="Program.cs" });
        Plan.Blocks.Add(Main);
        SetChecked(PlanChecker.SetValidated(Plan,"MainWindow.cs",3,true)!.Contains("Already provided"),"Second demarrage accepte");
        Main.Files[1].Path="Socle/AppStyle.cs";
        SetChecked(PlanChecker.SetValidated(Plan,"MainWindow.cs",3,true)!.Contains("Already provided"),"Socle remplacable");
        Main.Files.RemoveAt(1);
        SetChecked(PlanChecker.SetValidated(Plan,"MainWindow.cs",3,true) is null,"Plan de fenetre refuse");

    }
    // Checks the colors, their contrast and the protected files.

    private static Task SetSleepTestedAsync()
    {

        if(!OperatingSystem.IsWindows())
            throw new NotSupportedException("propre a Windows");

        using SleepBlocker Blocker=new SleepBlocker();
        SetChecked(Blocker.IsActive,"Windows a refuse la demande");

        return Task.CompletedTask;

    }
    // Checks that Windows accepts to stay awake.

}
