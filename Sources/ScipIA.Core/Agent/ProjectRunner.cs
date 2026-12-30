// Starts a generated program after the agreement of the user, and brings back its errors.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using ScipIA.Core.Compilers;
using ScipIA.Core.Storage;

namespace ScipIA.Core.Agent;

public class ProjectRunner
{

    private const int MAX_REPORT_LENGTH=6000;

    private readonly AppPaths Paths;
    private readonly object Lock=new object();

    // Programs closed by ScipIA itself, which is not an error
    private readonly HashSet<string> Stopped=new HashSet<string>();
    private readonly Dictionary<string,Process> Programs=new Dictionary<string,Process>();

    public ProjectRunner(AppPaths Paths)
    {

        this.Paths=Paths;

    }
    // Keeps the folders of ScipIA.

    public string? GetProgramPath(ProjectState State)
    {

        string Folder=Path.Combine(Paths.Projects,State.Name,"bin");
        string FileName=State.Name+(OperatingSystem.IsWindows()?".exe":"");
        string FilePath=State.Language==ProjectLanguage.CSharp?Path.Combine(Folder,"Debug","net10.0",FileName):Path.Combine(Folder,FileName);

        return State.Status==BuildStatus.Completed&&File.Exists(FilePath)?FilePath:null;

    }
    // Returns the program of a finished project, or null when there is nothing to start.

    public bool IsRunning(string Name)
    {

        lock(Lock)
            return Programs.TryGetValue(Name,out Process? Program)&&!Program.HasExited;

    }
    // Tells whether the program of a project is open.

    public async Task<string> SetProgramRunAsync(ProjectState State)
    {

        string ProgramPath=GetProgramPath(State)??throw new InvalidOperationException(State.Name+" n'a pas de programme à lancer.");

        if(IsRunning(State.Name))
            throw new InvalidOperationException(State.Name+" est déjà ouvert.");

        if(!State.HasWindow&&!OperatingSystem.IsWindows())
            throw new InvalidOperationException("Lance ce programme depuis un terminal : "+ProgramPath);

        ProcessStartInfo Info=new ProcessStartInfo(ProgramPath) { WorkingDirectory=Path.GetDirectoryName(ProgramPath)! };

        string? Runtime=DotnetTool.GetRuntimeFolder(Paths);

        if(State.HasWindow)
        {

            Info.RedirectStandardError=true;

            if(Runtime is not null)
                Info.Environment["DOTNET_ROOT"]=Runtime;

        }
        else
        {

            // A console program gets its own window, kept open at the end. The name only holds letters and digits
            Info.FileName="cmd.exe";
            Info.Arguments="/c "+State.Name+".exe & echo. & pause";
            Info.UseShellExecute=true;

        }

        using Process Program=Process.Start(Info)??throw new InvalidOperationException("Windows n'a pas lancé "+State.Name+".");

        lock(Lock)
            Programs[State.Name]=Program;

        try
        {

            string Report=State.HasWindow?await GetLastTextAsync(Program.StandardError):"";
            await Program.WaitForExitAsync();

            lock(Lock)
            {

                if(Stopped.Remove(State.Name))
                    return "";

            }

            return State.HasWindow&&Program.ExitCode!=0?(Report==""?"Code de sortie "+Program.ExitCode:Report):"";

        }
        finally
        {

            lock(Lock)
                Programs.Remove(State.Name);

        }

    }
    // Runs the program until it closes. Returns its error, or an empty text when all went well.

    private static async Task<string> GetLastTextAsync(StreamReader Source)
    {

        StringBuilder Text=new StringBuilder();
        char[] Buffer=new char[2000];

        for(int Count=await Source.ReadAsync(Buffer);Count>0;Count=await Source.ReadAsync(Buffer))
        {

            Text.Append(Buffer,0,Count);

            // The first error is the useful one, but the pipe must stay empty
            if(Text.Length>MAX_REPORT_LENGTH)
                Text.Length=MAX_REPORT_LENGTH;

        }

        return Text.ToString().Trim();

    }
    // Reads the errors of a program without keeping too much.

    public void SetStopped(string Name)
    {

        lock(Lock)
        {

            if(!Programs.TryGetValue(Name,out Process? Program)||Program.HasExited)
                return;

            Stopped.Add(Name);
            Program.Kill(true);
            Program.WaitForExit(5000);

        }

    }
    // Closes a program started here, otherwise its files could not be compiled again.

}
