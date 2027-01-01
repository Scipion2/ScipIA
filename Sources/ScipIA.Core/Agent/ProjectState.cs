// Progress of a project, saved after each step so the work can always resume.

using System;
using System.Collections.Generic;
using ScipIA.Core.Permissions;
using ScipIA.Core.Planning;

namespace ScipIA.Core.Agent;

public enum BuildStatus
{

    Running,
    Refused,
    Blocked,
    Completed

}

public class BlockState
{

    public Batch? Approved { get; set; }
    public List<string> WrittenFiles { get; set; }=new List<string>();
    public bool IsDone { get; set; }
    public int CorrectionCount { get; set; }
    public int RepeatCount { get; set; }
    public string LastSignature { get; set; }="";

    // Failures already seen with the current model, to notice that two mistakes take turns
    public List<string> KnownSignatures { get; set; }=new List<string>();

    // The form of the code is corrected once per block
    public bool IsReviewed { get; set; }

    public void SetCorrectionsReset()
    {

        CorrectionCount=0;
        RepeatCount=0;
        KnownSignatures.Clear();

    }
    // Gives the block its full number of corrections again.

}

public class ProjectState
{

    public string Name { get; set; }="";
    public string Request { get; set; }="";
    public ProjectLanguage Language { get; set; }

    // Null for a console project
    public ProjectStyle? Style { get; set; }
    public bool HasWindow { get; set; }
    public BuildStatus Status { get; set; }
    public string Report { get; set; }="";
    public ProjectPlan Plan { get; set; }=new ProjectPlan();
    public Dictionary<string,BlockState> Blocks { get; set; }=new Dictionary<string,BlockState>();
    public List<ProjectChange> Changes { get; set; }=new List<ProjectChange>();

    // Copy to put back when a change was cut in the middle, empty otherwise
    public string PendingSnapshot { get; set; }="";

}
