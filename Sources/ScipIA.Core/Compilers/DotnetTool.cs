// Finds the .NET used by the projects: the one installed by ScipIA, or the one of the computer.

using System;
using System.IO;
using ScipIA.Core.Storage;

namespace ScipIA.Core.Compilers;

public static class DotnetTool
{

    private static string ProgramName=>OperatingSystem.IsWindows()?"dotnet.exe":"dotnet";

    public static string GetCommand(AppPaths Paths)
    {

        string Own=Path.Combine(Paths.Tools,"dotnet",ProgramName);

        return File.Exists(Own)?Own:"dotnet";

    }
    // Returns the program that compiles C#, its own copy first.

    public static string? GetRuntimeFolder(AppPaths Paths)
    {

        string[] Folders=[Path.Combine(Paths.Tools,"dotnet"),Path.Combine(Paths.Root,"App","dotnet")];

        for(int Index=0;Index<Folders.Length;Index++)
        {

            if(File.Exists(Path.Combine(Folders[Index],ProgramName)))
                return Folders[Index];

        }

        return null;

    }
    // Returns the .NET that runs the generated programs, null when the one of the computer is used.

}
