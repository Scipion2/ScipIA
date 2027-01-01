// Compiles C# projects with a fixed command that the model can never change.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Planning;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Compilers;

public class CSharpCompiler : ICompiler
{

    private static readonly Regex ERROR_PATTERN=new Regex(@"^\s*(?<File>[^(\r\n]+)\((?<Line>\d+),\d+\): error (?<Code>\w+): (?<Message>.*?)(?: \[[^\]]+\])?\s*$",RegexOptions.Multiline);

    private readonly AppPaths Paths;

    // Null for a console project
    private readonly ProjectStyle? Style;

    public string CommandText=>"dotnet build ("+(Style is null?"fichier projet fourni":"fichier projet et dossier Socle fournis")+" par ScipIA, sans internet)";
    public NamespaceIndex? Names=>NamespaceIndex.GetIndex(Style is null?null:WindowFoundation.GetLibraryFolder(Paths));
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

        List<string> Arguments=["build",ProjectPath,"-nologo","-v","q","-p:ImportDirectoryBuildProps=false",
            "-p:ImportDirectoryBuildTargets=false","-p:ImportDirectoryPackagesProps=false","-p:NuGetAudit=false","-p:UseSharedCompilation=false",
            "-nodeReuse:false"];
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
            Text.Append(WindowFoundation.GetLibraryItems(WindowFoundation.GetLibraryFolder(Paths)??throw new FileNotFoundException("Les bibliothèques d'interface de ScipIA sont introuvables dans App."),
                ProjectFolder));

        Text.AppendLine("</Project>");

        return Text.ToString();

    }
    // Returns the only project file ever used for generated code.

}
