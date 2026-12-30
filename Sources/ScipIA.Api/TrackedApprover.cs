// Shows in the activity that ScipIA waits for an answer of the user.

using System;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;
using ScipIA.Core.Permissions;

namespace ScipIA.Api;

public class TrackedApprover : IBatchApprover
{

    private readonly IBatchApprover Inner;
    private readonly ActivityTracker Activity;

    public TrackedApprover(IBatchApprover Inner,ActivityTracker Activity)
    {

        this.Inner=Inner;
        this.Activity=Activity;

    }
    // Wraps the questions of a user interface.

    public Task<bool> IsApprovedAsync(Batch Request,CancellationToken Cancellation)
    {

        return IsAnsweredAsync("Accord demandé, "+Request.Title,()=>Inner.IsApprovedAsync(Request,Cancellation));

    }
    // Asks for a batch.

    public Task<bool> IsModelChangeApprovedAsync(ModelProfile Stronger,string Reason,CancellationToken Cancellation)
    {

        return IsAnsweredAsync("Accord demandé, passer à "+Stronger.DisplayName,()=>Inner.IsModelChangeApprovedAsync(Stronger,Reason,Cancellation));

    }
    // Asks for a stronger model.

    private async Task<bool> IsAnsweredAsync(string Question,Func<Task<bool>> Ask)
    {

        Activity.SetState(ActivityState.Waiting,Question);
        bool IsAccepted=await Ask();
        Activity.SetState(ActivityState.Working,IsAccepted?"Accord reçu":"Refus reçu");

        return IsAccepted;

    }
    // Shows that ScipIA waits, until the answer.

}
