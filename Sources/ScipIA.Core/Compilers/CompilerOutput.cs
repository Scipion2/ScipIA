// Reads the text printed by a compiler.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Compilers;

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
