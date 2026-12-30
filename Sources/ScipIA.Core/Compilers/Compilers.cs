// Compiles generated projects with fixed commands that the model can never change.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Planning;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Compilers;

public record CompileError(string File,int Line,string Code,string Message);

public class CompileResult
{

    public bool IsSuccess { get; set; }
    public string Output { get; set; }="";
    public List<CompileError> Errors { get; set; }=new List<CompileError>();

    public string GetSignature()
    {

        List<string> Keys=new List<string>();

        // Lines are left out: the same mistake often moves by a few lines
        for(int Index=0;Index<Errors.Count;Index++)
            Keys.Add(Errors[Index].File+"|"+Errors[Index].Code+"|"+Errors[Index].Message);

        Keys.Sort(StringComparer.Ordinal);

        return Keys.Count==0?Output:string.Join("\n",Keys);

    }
    // Returns a text identical for two compilations failing the same way.

}

public interface ICompiler
{

    // Command shown to the user in the batch
    string CommandText { get; }

    // File holding the program entry point
    string EntryFile { get; }

    // Compiles the whole project folder
    Task<CompileResult> GetResultAsync(ProjectWorkspace Workspace,CancellationToken Cancellation);

}

public static class ProcessRunner
{

    public static async Task<(int ExitCode,string Output)> GetOutputAsync(string Program,List<string> Arguments,string Folder,TimeSpan Limit,CancellationToken Cancellation)
    {

        ProcessStartInfo Info=new ProcessStartInfo(Program) { UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Folder };

        for(int Index=0;Index<Arguments.Count;Index++)
            Info.ArgumentList.Add(Arguments[Index]);

        Info.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";
        Info.Environment["DOTNET_CLI_UI_LANGUAGE"]="en";
        Info.Environment["DOTNET_NOLOGO"]="1";
        Info.Environment["LC_ALL"]="C";

        using Process Command=new Process { StartInfo=Info };
        using CancellationTokenSource Timer=CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        Timer.CancelAfter(Limit);
        Command.Start();

        try
        {

            // Both streams are read together, otherwise a full one would block the program
            Task<string> Output=Command.StandardOutput.ReadToEndAsync(Timer.Token);
            Task<string> Error=Command.StandardError.ReadToEndAsync(Timer.Token);
            await Command.WaitForExitAsync(Timer.Token);

            return (Command.ExitCode,await Output+await Error);

        }
        catch(OperationCanceledException)
        {

            Command.Kill(true);
            Cancellation.ThrowIfCancellationRequested();

            return (-1,"Commande arrêtée après "+Limit.TotalMinutes+" minutes.");

        }

    }
    // Runs a program without any shell and returns its exit code and output.

}

public class CSharpCompiler : ICompiler
{

    private static readonly Regex ERROR_PATTERN=new Regex(@"^\s*(?<File>[^(\r\n]+)\((?<Line>\d+),\d+\): error (?<Code>\w+): (?<Message>.*?)(?: \[[^\]]+\])?\s*$",RegexOptions.Multiline);

    private readonly AppPaths Paths;

    // Null for a console project
    private readonly ProjectStyle? Style;

    public string CommandText=>"dotnet build ("+(Style is null?"fichier projet fourni":"fichier projet et dossier Socle fournis")+" par ScipIA, sans internet)";
    public string EntryFile=>Style is null?"Program.cs":WindowFoundation.ENTRY_FILE;

    public CSharpCompiler(AppPaths Paths,ProjectStyle? Style)
    {

        this.Paths=Paths;
        this.Style=Style;

    }
    // Prepares the compilation of a console program, or of a window with its style.

    public async Task<CompileResult> GetResultAsync(ProjectWorkspace Workspace,CancellationToken Cancellation)
    {

        string ProjectPath=Path.Combine(Workspace.Folder,Workspace.Name+".csproj");
        bool HasEntry=Workspace.GetText(EntryFile) is not null;

        // Rewritten before each build, so its content is always the one of ScipIA
        File.WriteAllText(ProjectPath,GetProjectText(HasEntry,Workspace.Folder));

        if(Style is not null)
            WindowFoundation.SetWritten(Workspace.Folder,Workspace.Name,Style,HasEntry);

        File.WriteAllText(Path.Combine(Workspace.Folder,"nuget.config"),"<configuration><packageSources><clear /></packageSources></configuration>");

        List<string> Arguments=["build",ProjectPath,"-nologo","-v","q","-p:ImportDirectoryBuildProps=false","-p:ImportDirectoryBuildTargets=false","-p:ImportDirectoryPackagesProps=false","-p:NuGetAudit=false","-p:UseSharedCompilation=false","-nodeReuse:false"];
        (int ExitCode,string Output)=await ProcessRunner.GetOutputAsync(DotnetTool.GetCommand(Paths),Arguments,Workspace.Folder,TimeSpan.FromMinutes(10),Cancellation);

        return CompilerOutput.GetResult(Workspace,ERROR_PATTERN,ExitCode,Output);

    }
    // Builds the C# project, as a library until its entry file exists.

    private string GetProjectText(bool HasEntry,string ProjectFolder)
    {

        StringBuilder Text=new StringBuilder();

        Text.AppendLine("<Project Sdk=\"Microsoft.NET.Sdk\">");
        Text.AppendLine("  <PropertyGroup>");
        Text.AppendLine("    <TargetFramework>net10.0</TargetFramework>");
        Text.AppendLine("    <OutputType>"+(!HasEntry?"Library":Style is null?"Exe":"WinExe")+"</OutputType>");
        Text.AppendLine("    <Nullable>enable</Nullable>");
        Text.AppendLine("    <ImplicitUsings>disable</ImplicitUsings>");

        string? Runtime=DotnetTool.GetRuntimeFolder(Paths);

        // Lets the program start with a double click on a computer without .NET
        if(Runtime is not null)
        {

            string From=Path.GetRelativePath(Path.Combine(ProjectFolder,"bin","Debug","net10.0"),Runtime);
            Text.AppendLine("    <AppHostDotNetSearch>AppRelative;EnvironmentVariable;Global</AppHostDotNetSearch>");
            Text.AppendLine("    <AppHostRelativeDotNet>"+From+"</AppHostRelativeDotNet>");

        }

        Text.AppendLine("  </PropertyGroup>");

        if(Style is not null)
            Text.Append(WindowFoundation.GetLibraryItems(WindowFoundation.GetLibraryFolder(Paths)??throw new FileNotFoundException("Les bibliothèques d'interface de ScipIA sont introuvables dans App."),ProjectFolder));

        Text.AppendLine("</Project>");

        return Text.ToString();

    }
    // Returns the only project file ever used for generated code.

}

public class CCompiler : ICompiler
{

    private static readonly Regex ERROR_PATTERN=new Regex(@"^(?<File>[^:\r\n]+(?::[\\/][^:\r\n]+)?):(?<Line>\d+):\d+: (?:fatal )?(?<Code>error): (?<Message>.*?)\s*$",RegexOptions.Multiline);

    private readonly AppPaths Paths;

    public string CommandText=>"gcc -Wall -Wextra -std=c17";
    public string EntryFile=>"main.c";

    public CCompiler(AppPaths Paths)
    {

        this.Paths=Paths;

    }
    // Keeps the tools folder, where the portable compiler is unpacked.

    public string? GetCompilerPath()
    {

        if(!OperatingSystem.IsWindows())
            return File.Exists("/usr/bin/gcc")?"/usr/bin/gcc":null;

        string[] Files=Directory.GetFiles(Paths.Tools,"gcc.exe",SearchOption.AllDirectories);

        return Files.Length==0?null:Files[0];

    }
    // Returns the gcc program, or null when it is not installed.

    public async Task<CompileResult> GetResultAsync(ProjectWorkspace Workspace,CancellationToken Cancellation)
    {

        string Compiler=GetCompilerPath()??throw new FileNotFoundException("gcc est absent du dossier Outils.");
        string OutputFolder=Path.Combine(Workspace.Folder,"bin");
        bool HasEntry=Workspace.GetText(EntryFile) is not null;
        string[] Sources=Directory.GetFiles(Workspace.Folder,"*.c",SearchOption.AllDirectories);
        List<string> Arguments=["-Wall","-Wextra","-std=c17","-I",Workspace.Folder];

        if(Sources.Length==0)
            return new CompileResult { IsSuccess=true };

        // Without an entry file nothing can be linked, so only the syntax is checked
        if(!HasEntry)
            Arguments.Add("-fsyntax-only");
        else
        {

            Directory.CreateDirectory(OutputFolder);
            Arguments.Add("-o");
            Arguments.Add(Path.Combine(OutputFolder,Workspace.Name+(OperatingSystem.IsWindows()?".exe":"")));

        }

        Array.Sort(Sources,StringComparer.Ordinal);
        Arguments.AddRange(Sources);

        if(HasEntry)
            Arguments.Add("-lm");

        (int ExitCode,string Output)=await ProcessRunner.GetOutputAsync(Compiler,Arguments,Workspace.Folder,TimeSpan.FromMinutes(10),Cancellation);

        return CompilerOutput.GetResult(Workspace,ERROR_PATTERN,ExitCode,Output);

    }
    // Compiles every C file of the project with gcc.

}

public static class CompilerOutput
{

    public static CompileResult GetResult(ProjectWorkspace Workspace,Regex Pattern,int ExitCode,string Output)
    {

        CompileResult Result=new CompileResult { IsSuccess=ExitCode==0,Output=Output };
        HashSet<string> Known=new HashSet<string>();
        MatchCollection Matches=Pattern.Matches(Output);

        for(int Index=0;Index<Matches.Count;Index++)
        {

            string FullPath=Path.GetFullPath(Matches[Index].Groups["File"].Value.Trim(),Workspace.Folder);
            string RelativePath=Path.GetRelativePath(Workspace.Folder,FullPath).Replace('\\','/');
            CompileError Error=new CompileError(RelativePath,int.Parse(Matches[Index].Groups["Line"].Value),Matches[Index].Groups["Code"].Value,Matches[Index].Groups["Message"].Value);

            // dotnet prints each error twice
            if(Known.Add(Error.ToString()))
                Result.Errors.Add(Error);

        }

        return Result;

    }
    // Turns the raw text of a compiler into a list of distinct errors.

}
