// What the phone asks, and what the computer answers.

using System;
using System.Collections.Generic;

namespace ScipIA.Link;

public class LinkCommand
{

    public const string SEND="send";
    public const string ANSWER="answer";
    public const string STOP="stop";
    public const string LAUNCH="launch";
    public const string UNDO="undo";
    public const string RESUME="resume";
    public const string CLEAR="clear";
    public const string MODEL="model";
    public const string ONLINE="online";
    public const string OFFLINE="offline";
    public const string SETTINGS="settings";
    public const string PARTS="parts";
    public const string INSTALL="install";
    public const string SPEED="speed";
    public const string COMPARE="compare";
    public const string FILE="file";
    public const string UPDATE="update";

    // The two next ones are handled by the link itself
    public const string RENEW="renew";
    public const string VIEW="view";

    public long Id { get; set; }
    public string Name { get; set; }="";
    public Dictionary<string,string> Values { get; set; }=new Dictionary<string,string>();

    public string GetValue(string Key)
    {

        return Values.TryGetValue(Key,out string? Value)?Value:"";

    }
    // Reads a parameter, empty when it is missing.

}

public class LinkReply
{

    public long Id { get; set; }
    public string Error { get; set; }="";
    public string Text { get; set; }="";
    public List<LinkPart>? Parts { get; set; }

    // Filled with a part of the application
    public long FileSize { get; set; }
    public string FileHash { get; set; }="";

}

public class LinkPart
{

    public string Name { get; set; }="";
    public string Detail { get; set; }="";
    public bool IsReady { get; set; }
    public string InstallId { get; set; }="";
    public string SizeText { get; set; }="";

}
