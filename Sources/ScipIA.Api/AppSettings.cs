// Choices of the user, saved between two launches.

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

public class AppSettings
{

    public string ModelId { get; set; }="";
    public bool IsBlockModeEnabled { get; set; }=true;
    public int MaxFilesPerBlock { get; set; }=3;
    public int MaxCorrections { get; set; }=10;
    public int OnlineMinutes { get; set; }=15;
    public bool IsUpdateChecked { get; set; }=true;

    // Project followed by the conversation, empty for none
    public string TopicName { get; set; }="";

    // Model used for the projects: the best balance between speed and quality on this PC
    public string ProjectModelId { get; set; }="rapide";

}
