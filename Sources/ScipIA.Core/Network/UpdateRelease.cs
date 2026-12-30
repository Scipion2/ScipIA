// Description of a published version of ScipIA.

using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Storage;

namespace ScipIA.Core.Network;

public class UpdateFile
{

    public string FileName { get; set; }="";
    public long Size { get; set; }
    public string Hash { get; set; }="";

}

public class UpdateRelease
{

    public string Version { get; set; }="";
    public string Notes { get; set; }="";
    public UpdateFile Installer { get; set; }=new UpdateFile();

}
