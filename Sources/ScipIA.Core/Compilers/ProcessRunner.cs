// Runs a program without any shell, within a time limit.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace ScipIA.Core.Compilers;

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
