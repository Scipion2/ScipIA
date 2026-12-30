// Asks the agreements of the user in the console.

using System;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Engine;
using ScipIA.Core.Permissions;

namespace ScipIA.User.ConsoleApp;

public class ConsoleApprover : IBatchApprover
{

    public Task<bool> IsApprovedAsync(Batch Request,CancellationToken Cancellation)
    {

        Console.WriteLine();
        Console.WriteLine("=== ACCORD DEMANDÉ : "+Request.Title);
        Console.WriteLine("Dossier : "+Request.Folder);

        for(int Index=0;Index<Request.Files.Count;Index++)
            Console.WriteLine("  Écrire   "+Request.Files[Index]);

        for(int Index=0;Index<Request.Commands.Count;Index++)
            Console.WriteLine("  Lancer   "+Request.Commands[Index]);

        return Task.FromResult(Program.IsConfirmed("Autoriser ce lot, corrections comprises ?"));

    }
    // Shows the whole batch, then waits for an explicit yes.

    public Task<bool> IsModelChangeApprovedAsync(ModelProfile Stronger,string Reason,CancellationToken Cancellation)
    {

        Console.WriteLine();
        Console.WriteLine("=== ACCORD DEMANDÉ : "+Reason);

        return Task.FromResult(Program.IsConfirmed("Passer à "+Stronger.DisplayName+", plus puissant mais plus lent, pour ce bloc ?"));

    }
    // Asks before using a slower model.

}
