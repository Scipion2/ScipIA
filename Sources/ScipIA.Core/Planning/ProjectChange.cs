// Change already made on a finished project.

using System;
using ScipIA.Core.Engine;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Planning;

public class ProjectChange
{

    public string Request { get; set; }="";
    public DateTime Time { get; set; }

    // Folder of the copy made just before the change
    public string Snapshot { get; set; }="";

}
