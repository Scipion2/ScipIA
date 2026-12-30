// What ScipIA expects from the interface that asks the user.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Engine;

namespace ScipIA.Core.Permissions;

public interface IBatchApprover
{

    // Shows the batch to the user and returns true only on an explicit yes
    Task<bool> IsApprovedAsync(Batch Request,CancellationToken Cancellation);

    // Asks before using a stronger and slower model on a stuck block
    Task<bool> IsModelChangeApprovedAsync(ModelProfile Stronger,string Reason,CancellationToken Cancellation);

}
