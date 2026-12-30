// One line of the check of this computer.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Compilers;
using ScipIA.Core.Engine;
using ScipIA.Core.Network;
using ScipIA.Core.Permissions;
using ScipIA.Core.Planning;
using ScipIA.Core.Platform;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Api;

public class Diagnostic
{

    public string Name { get; set; }="";
    public bool IsReady { get; set; }
    public string Detail { get; set; }="";

    // Shown apart, with a role instead of "Manque"
    public bool IsModel { get; set; }
    public string Label { get; set; }="";

    // Set when ScipIA can install the missing part by itself
    public string? InstallId { get; set; }
    public long InstallSize { get; set; }

}
