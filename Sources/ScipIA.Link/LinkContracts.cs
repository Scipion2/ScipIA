// Everything the computer and the phone say to each other.
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace ScipIA.Link;

public class LinkQuestion
{

    public long Id { get; set; }
    public string Title { get; set; }="";
    public string Text { get; set; }="";
    public string Detail { get; set; }="";
    public string AcceptText { get; set; }="";
    public string RefuseText { get; set; }="";

    // Styles to choose from, null for a simple yes or no
    public List<LinkChoice>? Choices { get; set; }

}

public class LinkChoice
{

    public string Name { get; set; }="";
    public string Description { get; set; }="";
    public string Background { get; set; }="";
    public string Surface { get; set; }="";
    public string Text { get; set; }="";
    public string MutedText { get; set; }="";
    public string Accent { get; set; }="";
    public string AccentText { get; set; }="";
    public int Rounding { get; set; }

}

public class LinkMessage
{

    // "user", "answer" or "notice"
    public string Kind { get; set; }="";
    public string Text { get; set; }="";
    public string Time { get; set; }="";

}

public class LinkProject
{

    public string Name { get; set; }="";
    public string Status { get; set; }="";
    public bool IsCompleted { get; set; }
    public bool IsLaunchable { get; set; }

    // True when the last change can be undone
    public bool IsChanged { get; set; }
    public int DoneCount { get; set; }
    public int BlockCount { get; set; }
    public List<string> Files { get; set; }=new List<string>();

}

public class LinkModel
{

    public string Id { get; set; }="";
    public string Name { get; set; }="";
    public bool IsInstalled { get; set; }

}

public class LinkState
{

    // "ready", "working", "waiting", "completed" or "failed", same names as the badges
    public string Signal { get; set; }="ready";
    public string StateName { get; set; }="";
    public string Task { get; set; }="";
    public string Detail { get; set; }="";
    public double ElapsedSeconds { get; set; }
    public double SilenceSeconds { get; set; }

    // Grows each time the activity changes, so an event is announced only once
    public long ChangeCount { get; set; }
    public bool IsBusy { get; set; }
    public LinkQuestion? Question { get; set; }

    public string ModelId { get; set; }="";
    public List<LinkModel> Models { get; set; }=new List<LinkModel>();
    public List<LinkProject> Projects { get; set; }=new List<LinkProject>();

    public double OnlineSeconds { get; set; }
    public double LinkSeconds { get; set; }

    public bool IsBlockModeEnabled { get; set; }
    public int MaxFilesPerBlock { get; set; }
    public int MaxCorrections { get; set; }

    // Result of the installations and of the measures
    public string InstallText { get; set; }="";
    public string SpeedText { get; set; }="";

    public long MessageCount { get; set; }

    // Version of the application kept on the computer, 0 when it has none
    public int PhoneVersion { get; set; }
    public string VersionText { get; set; }="";

    public string GetSignature()
    {

        return Signal+"|"+StateName+"|"+Task+"|"+ChangeCount+"|"+IsBusy+"|"+Question?.Id+"|"+ModelId+"|"+(OnlineSeconds>0)+"|"+IsBlockModeEnabled+MaxFilesPerBlock+"/"+MaxCorrections+"|"+Projects.Count+"|"+SpeedText+"|"+PhoneVersion;

    }
    // Sums up what deserves to wake a phone in a pocket.

}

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

public class LinkFrame
{

    // Only one of these is filled in each frame, an empty frame is a sign of life
    public LinkState? State { get; set; }
    public List<LinkMessage>? Messages { get; set; }
    public LinkCommand? Command { get; set; }
    public LinkReply? Reply { get; set; }
    public LinkWelcome? Welcome { get; set; }
    public LinkHello? Hello { get; set; }

}

public class LinkHello
{

    public string DeviceName { get; set; }="";

}

public class LinkWelcome
{

    // Filled only by a pairing: the lasting identity and key of the phone
    public string DeviceId { get; set; }="";
    public string Key { get; set; }="";
    public string ComputerName { get; set; }="";

}

// Written at compile time: the phone build removes what reflection would need
[JsonSerializable(typeof(LinkFrame))]
[JsonSerializable(typeof(PairedComputer))]
[JsonSerializable(typeof(List<PairedDevice>))]
public partial class LinkJson : JsonSerializerContext
{
}

public class PairedComputer
{

    public string Address { get; set; }="";
    public int Port { get; set; }
    public string Name { get; set; }="";
    public string DeviceId { get; set; }="";
    public string Key { get; set; }="";

}

public class PairedDevice
{

    public string Id { get; set; }="";
    public string Name { get; set; }="";
    public string Key { get; set; }="";
    public DateTime Added { get; set; }
    public DateTime LastSeen { get; set; }

}

public interface ILinkDesk
{

    // Returns the current situation of ScipIA
    Task<LinkState> GetStateAsync();

    // Returns the recent conversation
    Task<List<LinkMessage>> GetMessagesAsync();

    // Does what the phone asks, exactly as a click in the window
    Task<LinkReply> GetReplyAsync(LinkCommand Command);

}
