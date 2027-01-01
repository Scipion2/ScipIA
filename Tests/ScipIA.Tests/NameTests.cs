// Tests of the help given for unknown names, and of the files that Windows refuses for a moment.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Compilers;
using ScipIA.Core.Permissions;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Tests;

public static class NameTests
{

    public static Task SetNamesTestedAsync()
    {

        LibraryIndex Names=LibraryIndex.GetIndex(null);
        ProjectWorkspace Workspace=new ProjectWorkspace(Program.GetPaths(),"Demo");
        Batch Approved=new Batch();

        Approved.Files.Add("A.cs");
        Workspace.SetText("A.cs","// Demo.\n\nusing System;\n\nnamespace Demo;\n",Approved);

        CompileResult Result=new CompileResult();
        Result.Errors.Add(new CompileError("A.cs",5,"CS0246","The type or namespace name 'List<>' could not be found"));
        Result.Errors.Add(new CompileError("A.cs",6,"CS1061","'List<int>' does not contain a definition for 'Sum' and no accessible"));
        Result.Errors.Add(new CompileError("A.cs",7,"CS0246","The type or namespace name 'Timer' could not be found"));
        Result.Errors.Add(new CompileError("A.cs",8,"CS0246","The type or namespace name 'RoutedEventHandler' could not be found"));
        Result.Errors.Add(new CompileError("A.cs",8,"CS0103","The name 'Missing' does not exist in the current context"));
        Result.Errors.Add(new CompileError("B.cs",9,"CS0246","The type or namespace name 'StringBuilder' could not be found"));
        List<string> Added=NameHelper.SetUsingsAdded(Workspace,Result,Names,Approved);
        string Text=Workspace.GetText("A.cs")!;

        Program.SetChecked(Added.Count==2&&Text.StartsWith("// Demo.\n\nusing System;\nusing ")&&Text.Contains("using System.Collections.Generic;")&&Text.Contains("using System.Linq;"),"Using mal ajoutes : "+string.Join(", ",Added)+"\n"+Text);
        Program.SetChecked(!Text.Contains("Timers")&&!Text.Contains("Reflection")&&!Workspace.IsWritten("B.cs"),"Choix fait a la place du modele, ou fichier hors du lot");
        Program.SetChecked(NameHelper.SetUsingsAdded(Workspace,Result,Names,Approved).Count==0,"Using ajoute deux fois");

        string Hints=string.Join("\n",HintWriter.GetHints(Result.Errors,Names));
        Program.SetChecked(Hints.Contains("System.Threading or System.Timers")&&Hints.Contains("RoutedEventHandler does not exist")&&!Hints.Contains("AppActions"),"Aide incomplete : "+Hints);

        return Task.CompletedTask;

    }
    // Checks the usings added, the real choices left to the model and the names that do not exist.

    public static async Task SetUsingProjectTestedAsync()
    {

        ScriptedEngine Engine=new ScriptedEngine(Program.GREETER.Replace("using System;","using System;\n").Replace("return ","int Length=new StringBuilder().Length;\n        return "),Program.ENTRY);
        ProjectState State=Program.GetState();

        await new ProjectBuilder(Program.GetPaths(),Engine,new ScriptedApprover(),Text=>{}).SetProjectBuiltAsync(State,CancellationToken.None);
        Program.SetChecked(State.Status==BuildStatus.Completed,"Projet bloque : "+State.Report);
        Program.SetChecked(Engine.Requests.Count==2,"Le modele a ete interroge pour un simple using : "+Engine.Requests.Count);

    }
    // Checks that a forgotten using costs no request to the model.

    public static async Task SetSharedFileTestedAsync()
    {

        AppPaths Paths=Program.GetPaths();
        string FilePath=Path.Combine(Paths.States,"Demo.json");
        int Attempts=0;

        SafeFile.SetDone("demo",()=>
        {

            Attempts++;

            if(Attempts<4)
                throw new UnauthorizedAccessException("Access to the path is denied.");

        });
        Program.SetChecked(Attempts==4,"Tentatives : "+Attempts);

        // The window and the phone read while the agent saves: this is what stopped the real project
        JsonStore.SetValue(FilePath,Program.GetState());
        using CancellationTokenSource End=new CancellationTokenSource();
        Task Reading=Task.Run(()=>
        {

            for(;!End.IsCancellationRequested;)
                Program.SetChecked(JsonStore.GetValue<ProjectState>(FilePath)!.Name=="Demo","Lecture incomplete");

        });

        for(int Index=0;Index<1500;Index++)
            JsonStore.SetValue(FilePath,Program.GetState());

        End.Cancel();
        await Reading;

        if(!OperatingSystem.IsWindows())
            return;

        // Another program holds the file for half a second
        FileStream Other=new FileStream(FilePath,FileMode.Open,FileAccess.Read,FileShare.Read);
        Task Closing=Task.Delay(500).ContinueWith(Done=>Other.Dispose());
        JsonStore.SetValue(FilePath,Program.GetState());
        await Closing;

    }
    // Checks that a file read or held for a moment never stops a project.

}
