// Files that a change touches, proposed by the model.

using System;
using System.Collections.Generic;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Planning;

public class PlannedChange
{

    public string Path { get; set; }="";
    public string Change { get; set; }="";

}

public class ChangePlan
{

    public string Summary { get; set; }="";

    // True when the colors or the shapes of the whole application must change
    public bool NeedsStyle { get; set; }
    public List<PlannedChange> Files { get; set; }=new List<PlannedChange>();

}
