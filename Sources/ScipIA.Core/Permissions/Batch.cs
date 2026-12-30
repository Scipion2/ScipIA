// Describes what the agent wants to do, so the user can accept or refuse it as a whole.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Engine;

namespace ScipIA.Core.Permissions;

public class Batch
{

    public string Title { get; set; }="";
    public string Folder { get; set; }="";
    public List<string> Files { get; set; }=new List<string>();
    public List<string> Commands { get; set; }=new List<string>();

    public bool IsFileAllowed(string RelativePath)
    {

        for(int Index=0;Index<Files.Count;Index++)
        {

            if(string.Equals(Files[Index],RelativePath,StringComparison.OrdinalIgnoreCase))
                return true;

        }

        return false;

    }
    // Tells whether a file belongs to the batch shown to the user.

}

public interface IBatchApprover
{

    // Shows the batch to the user and returns true only on an explicit yes
    Task<bool> IsApprovedAsync(Batch Request,CancellationToken Cancellation);

    // Asks before using a stronger and slower model on a stuck block
    Task<bool> IsModelChangeApprovedAsync(ModelProfile Stronger,string Reason,CancellationToken Cancellation);

}
