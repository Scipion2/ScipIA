// Situation of ScipIA at a given moment.

using System;

namespace ScipIA.Core.Agent;

public enum ActivityState
{

    Ready,
    Working,
    Waiting,
    Completed,

    // Stopped or refused by the user, nothing is wrong
    Stopped,

    // Error or block that cannot go on alone
    Failed

}

public class ActivitySnapshot
{

    public ActivityState State { get; init; }
    public string Task { get; init; }="";
    public string Detail { get; init; }="";

    // Grows with each new state, so an event can be announced once
    public long ChangeCount { get; init; }

    // Time since the state changed, and since the last sign of life
    public TimeSpan Elapsed { get; init; }
    public TimeSpan Silence { get; init; }

    // True when a working agent gives no sign for too long
    public bool IsSilent { get; init; }

}
