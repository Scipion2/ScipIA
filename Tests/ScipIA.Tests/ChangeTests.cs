// Tests of the layout rules, of the changes of a finished project and of the tools for other computers.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;
using ScipIA.Core.Network;
using ScipIA.Core.Permissions;
using ScipIA.Core.Planning;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Tests;

public class CountingApprover : IBatchApprover
{

    public bool IsAccepting { get; set; }=true;
    public Action? Asked { get; set; }
    public List<Batch> Requests { get; }=new List<Batch>();

    public Task<bool> IsApprovedAsync(Batch Request,CancellationToken Cancellation)
    {

        Requests.Add(Request);
        Asked?.Invoke();

        return Task.FromResult(IsAccepting);

    }
    // Answers as prepared.

    public Task<bool> IsModelChangeApprovedAsync(ModelProfile Stronger,string Reason,CancellationToken Cancellation)
    {

        return Task.FromResult(false);

    }
    // Never changes model.

}

public static class ChangeTests
{

    private const string GREETER="```csharp\n// Builds the greeting text.\nusing System;\n\nnamespace Demo;\n\npublic static class Greeter\n{\n\n    public static string GetText()\n    {\n\n        return \"Bonjour\";\n\n    }\n    // Returns the greeting.\n\n}\n```";
    private const string ENTRY="```csharp\n// Entry point.\nusing System;\n\nnamespace Demo;\n\npublic static class Program\n{\n\n    public static void Main()\n    {\n\n        Console.WriteLine(Greeter.GetText());\n\n    }\n    // Writes the greeting.\n\n}\n```";

    private static void SetChecked(bool IsTrue,string Message)
    {

        if(!IsTrue)
            throw new InvalidOperationException(Message);

    }
    // Fails the test when a condition is false.

    private static AppPaths GetPaths()
    {

        return new AppPaths(Directory.CreateTempSubdirectory("ScipIA_Change_").FullName);

    }
    // Returns fresh folders.

    private static ProjectState GetState()
    {

        ProjectState State=new ProjectState { Name="Demo",Request="Dire bonjour" };
        State.Plan.Summary="Dit bonjour.";
        PlannedBlock Greeting=new PlannedBlock { Name="Greeting",Purpose="Texte" };
        Greeting.Files.Add(new PlannedFile { Path="Greeting/Greeter.cs",Purpose="Greeter.GetText" });
        PlannedBlock Main=new PlannedBlock { Name="Main",Purpose="Lancement" };
        Main.DependsOn.Add("Greeting");
        Main.Files.Add(new PlannedFile { Path="Program.cs",Purpose="Main" });
        State.Plan.Blocks.Add(Greeting);
        State.Plan.Blocks.Add(Main);

        return State;

    }
    // Prepares a small plan.

    public static Task SetTidyTestedAsync()
    {

        string Before="using System;\nusing System;\nnamespace Demo {\n    class A {\n        const string RAW = \"\"\"\n            a = b\n\n\n            { if (x) }\n            \"\"\";\n        int Get(int X, int Y) {\n            // a = b\n            var List = new List<Dictionary<int, string>>();\n            if (X == 1) return X - -Y;\n            if (X >= 2) {\n                X += 1;\n            } else {\n                X = X * 2;\n            }\n            string Text = \"a = b { \\\" == }\" + '\\'' + '{';\n            Func<int, int> Twice = Value => Value * 2;\n            for (int I = 0; I < 3; I++) { X = I; }\n            return X;\n        }\n    }\n}\n";
        string After=CodeTidier.GetTidied(Before,"A.cs");
        string[] Expected=["namespace Demo;\n\nclass A\n{\n\n    const","            a = b\n\n\n            { if (x) }\n","    int Get(int X, int Y)\n    {\n\n        // a = b\n","        List<Dictionary<int, string>> List=new List<Dictionary<int, string>>();","        if(X==1)\n            return X - -Y;","        if(X>=2)\n        {\n\n            X+=1;\n\n        }\n        else\n        {\n\n            X=X*2;\n\n        }","\"a = b { \\\" == }\"+'\\''+'{';","Twice=Value=>Value*2;","for(int I=0; I<3; I++)"];

        for(int Index=0;Index<Expected.Length;Index++)
            SetChecked(After.Contains(Expected[Index]),"Attendu : "+Expected[Index]+"\nObtenu :\n"+After);

        SetChecked(After.IndexOf("using System;",StringComparison.Ordinal)==After.LastIndexOf("using System;",StringComparison.Ordinal),"using double garde");
        SetChecked(CodeTidier.GetTidied(After,"A.cs")==After,"Mise en forme instable");

        string C=CodeTidier.GetTidied("#define MAX(a, b) if (a == b) {\nint X = a / *p;\nint *q = &x;\n","a.c");
        SetChecked(C.Contains("#define MAX(a, b) if (a == b) {\n")&&C.Contains("a / *p")&&C.Contains("*q=&x"),"C deforme : "+C);
        SetChecked(CodeTidier.GetTidied("a = b","notes.md")=="a = b","Texte modifie");

        List<string> Problems=CodeRules.GetProblems("using System;\nclass A\n{\n\n    void SetIt()\n    {\n\n        var X=1;\n        int count=0;\n        while(true){}\n\n    }\n\n}\n","A.cs");
        SetChecked(Problems.Count==5,"Ecarts mal comptes : "+string.Join(" / ",Problems));

        return Task.CompletedTask;

    }
    // Checks the corrections, and what must never be touched.

    public static async Task SetReviewTestedAsync()
    {

        AppPaths Paths=GetPaths();
        string Lazy=GREETER.Replace("return \"Bonjour\";","var Text=\"Bonjour\".Trim();\n\n        return Text;");
        string Bad=ENTRY.Replace("Console.WriteLine(Greeter.GetText());","var Text=Greeter.GetText().Trim();\n        Console.WriteLine(Text);");

        // The first review works, the second one breaks the program and must be thrown away
        ScriptedEngine Engine=new ScriptedEngine(Lazy,GREETER,Bad,ENTRY.Replace("Greeter","Unknown")) { IsReviewing=true };
        ProjectState State=GetState();
        await new ProjectBuilder(Paths,Engine,new CountingApprover(),Line=>{}).SetProjectBuiltAsync(State,CancellationToken.None);
        SetChecked(Engine.Requests.Count==4&&Engine.Requests[0].IsThinking&&!Engine.Requests[1].IsThinking&&Engine.Requests[2].IsThinking&&!Engine.Requests[3].IsThinking,"Reflexion demandee au mauvais moment");
        ProjectWorkspace Workspace=new ProjectWorkspace(Paths,"Demo");
        SetChecked(State.Status==BuildStatus.Completed,"Projet non termine : "+State.Report);
        SetChecked(!Workspace.GetText("Greeting/Greeter.cs")!.Contains("var "),"Relecture perdue");
        SetChecked(Workspace.GetText("Program.cs")!.Contains("var ")&&!Workspace.GetText("Program.cs")!.Contains("Unknown"),"Relecture cassee gardee");

    }
    // A review is kept only when the project still compiles.

    public static async Task SetChangeTestedAsync()
    {

        AppPaths Paths=GetPaths();
        ProjectState State=GetState();
        CountingApprover Approver=new CountingApprover();
        await new ProjectBuilder(Paths,new ScriptedEngine(GREETER,ENTRY),Approver,Line=>{}).SetProjectBuiltAsync(State,CancellationToken.None);
        ProjectWorkspace Workspace=new ProjectWorkspace(Paths,"Demo");
        string FirstGreeter=Workspace.GetText("Greeting/Greeter.cs")!;

        ChangePlan GetPlan(string FilePath)
        {

            return new ChangePlan { Summary="Change le texte",Files=[new PlannedChange { Path=FilePath,Change="Say hello" }] };

        }
        // Prepares a change of one file.

        // Refused: nothing moves
        Approver.IsAccepting=false;
        await new ProjectBuilder(Paths,new ScriptedEngine(),Approver,Line=>{}).SetChangedAsync(State,"x",GetPlan("Program.cs"),null,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Completed&&State.Changes.Count==0&&State.Report.Contains("refus"),"Refus mal traite");
        Approver.IsAccepting=true;

        // Done, with a new file
        string Extra=GREETER.Replace("Greeter","Farewell").Replace("Bonjour","Au revoir");
        ChangePlan Two=GetPlan("Greeting/Farewell.cs");
        Two.Files.Add(new PlannedChange { Path="Program.cs",Change="Use it" });
        await new ProjectBuilder(Paths,new ScriptedEngine(Extra,ENTRY.Replace("Greeter.","Farewell.")),Approver,Line=>{}).SetChangedAsync(State,"Dire au revoir",Two,null,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Completed&&State.Changes.Count==1&&State.PendingSnapshot=="","Retouche non faite : "+State.Report);
        SetChecked(Approver.Requests[^1].Files.Count==2&&State.Plan.GetFiles().Count==3&&Workspace.GetText("Program.cs")!.Contains("Farewell"),"Retouche incomplete");

        // Never compiles: the working version comes back
        string Broken=ENTRY.Replace("Greeter.","Nothing.");
        await new ProjectBuilder(Paths,new ScriptedEngine(Broken,Broken,Broken),Approver,Line=>{}) { MaxCorrections=2 }.SetChangedAsync(State,"y",GetPlan("Program.cs"),null,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Completed&&State.Changes.Count==1&&State.Report.Contains("abandonn")&&Workspace.GetText("Program.cs")!.Contains("Farewell"),"Retouche ratee gardee : "+State.Report);

        // Stopped by the user in the middle
        using CancellationTokenSource Stop=new CancellationTokenSource();
        ProjectBuilder Cut=new ProjectBuilder(Paths,new ScriptedEngine(Broken),Approver,Line=>
        {

            if(Line.Contains("Compilation"))
                Stop.Cancel();

        });

        try
        {

            await Cut.SetChangedAsync(State,"z",GetPlan("Program.cs"),null,Stop.Token);
            SetChecked(false,"Arret ignore");

        }
        catch(OperationCanceledException)
        {

            SetChecked(State.Status==BuildStatus.Completed&&Workspace.GetText("Program.cs")!.Contains("Farewell"),"Arret : version precedente perdue");

        }

        // Computer switched off in the middle: the resume puts the copy back
        string Snapshot=new ProjectHistory(Paths).SetNewSnapshot(State);
        File.WriteAllText(Path.Combine(Workspace.Folder,"Program.cs"),"cut");
        State.PendingSnapshot=Snapshot;
        State.Status=BuildStatus.Running;
        await new ProjectBuilder(Paths,new ScriptedEngine(),Approver,Line=>{}).SetProjectBuiltAsync(State,CancellationToken.None);
        SetChecked(State.Status==BuildStatus.Completed&&Workspace.GetText("Program.cs")!.Contains("Farewell")&&State.PendingSnapshot=="","Reprise apres coupure ratee");

        // Undone, the added file goes away
        await new ProjectBuilder(Paths,new ScriptedEngine(),Approver,Line=>{}).SetLastChangeUndoneAsync(State,CancellationToken.None);
        SetChecked(State.Changes.Count==0&&Workspace.GetText("Greeting/Farewell.cs") is null&&Workspace.GetText("Greeting/Greeter.cs")==FirstGreeter&&Workspace.GetText("Program.cs")!.Contains("Greeter."),"Annulation incomplete");
        SetChecked(JsonStore.GetValue<ProjectState>(Path.Combine(Paths.States,"Demo.json"))!.Changes.Count==0,"Annulation non enregistree");

    }
    // Plays every end a change can have.

    public static async Task SetChangePlanTestedAsync()
    {

        ProjectState State=GetState();
        State.HasWindow=true;
        string[] Dangerous=["../Program.cs","Socle/AppStyle.cs","socle/AppStart.cs","Program.cs","Demo.csproj","nuget.config","main.c"];

        for(int Index=0;Index<Dangerous.Length;Index++)
        {

            ChangePlan Plan=new ChangePlan { Files=[new PlannedChange { Path=Dangerous[Index] }] };
            SetChecked(ChangeBuilder.SetValidated(Plan,State) is not null,"Fichier accepte : "+Dangerous[Index]);

        }

        ChangePlan Case=new ChangePlan { Files=[new PlannedChange { Path="greeting/greeter.cs" }] };
        SetChecked(ChangeBuilder.SetValidated(Case,State) is null&&Case.Files[0].Path=="Greeting/Greeter.cs","Casse differente mal traitee");
        SetChecked(ChangeBuilder.SetValidated(new ChangePlan { NeedsStyle=true },State) is null,"Changement de style refuse");
        State.HasWindow=false;
        SetChecked(ChangeBuilder.SetValidated(new ChangePlan { NeedsStyle=true },State) is not null,"Style accepte sans fenetre");

        // A wrong answer is explained to the model, which corrects it
        ScriptedEngine Engine=new ScriptedEngine("rien","{\"Summary\":\"x\",\"NeedsStyle\":false,\"Files\":[]}","{\"Summary\":\"Texte\",\"NeedsStyle\":false,\"Files\":[{\"Path\":\"Program.cs\",\"Change\":\"y\"}]}");
        ChangePlan Final=await new ChangeBuilder(Engine,GetPaths()).GetPlanAsync(State,"Change","",CancellationToken.None);
        SetChecked(Final.Files.Count==1&&Engine.Requests.Count==3,"Correction du plan de retouche ratee");

    }
    // Checks what a change may touch.

    public static Task SetToolTestedAsync()
    {

        string Folder=Directory.CreateTempSubdirectory("ScipIA_Tool_").FullName;
        string Archive=Path.Combine(Folder,"tool.zip");
        string Target=Path.Combine(Folder,"dotnet");
        Directory.CreateDirectory(Path.Combine(Target,"old"));
        Directory.CreateDirectory(Target+".partiel");

        using(ZipArchive Zip=ZipFile.Open(Archive,ZipArchiveMode.Create))
            Zip.CreateEntry("bin/tool.txt");

        Installer.SetToolExtracted(Archive,Target);
        SetChecked(File.Exists(Path.Combine(Target,"bin","tool.txt"))&&!Directory.Exists(Path.Combine(Target,"old"))&&!Directory.Exists(Target+".partiel")&&!File.Exists(Archive),"Extraction incomplete");

        string Release="{\"assets\":[{\"name\":\"llama-b11785-bin-win-vulkan-x64.zip\",\"size\":5,\"digest\":\"sha256:aa\",\"browser_download_url\":\"https://github.com/x\"}]}";
        SetChecked(InstallCatalog.GetEngineFiles(Release,"vulkan").Count==1,"Moteur sans NVIDIA introuvable");
        SetChecked(Downloader.IsOfficial(new Uri(InstallCatalog.DOTNET.Address))&&Downloader.IsOfficial(new Uri(InstallCatalog.GCC.Address))&&!Downloader.IsOfficial(new Uri("https://dotnet.microsoft.com.evil.fr/x")),"Sites mal verifies");
        SetChecked(InstallCatalog.DOTNET.Hash.Length==128&&InstallCatalog.GCC.Hash.Length==64,"Empreinte incomplete");

        return Task.CompletedTask;

    }
    // Checks the tools needed on another computer.

}
