// Compiles C projects with a fixed command that the model can never change.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Compilers;

public class CCompiler : ICompiler
{

    private static readonly Regex ERROR_PATTERN=new Regex(@"^(?<File>[^:\r\n]+(?::[\\/][^:\r\n]+)?):(?<Line>\d+):\d+: (?:fatal )?(?<Code>error): (?<Message>.*?)\s*$",RegexOptions.Multiline);

    private readonly AppPaths Paths;

    public string CommandText=>"gcc -Wall -Wextra -std=c17";
    public string EntryFile=>"main.c";
    public NamespaceIndex? Names=>null;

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
