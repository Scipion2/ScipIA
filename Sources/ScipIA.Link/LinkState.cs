// Situation of ScipIA, as sent to the phone.

using System;
using System.Collections.Generic;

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

    // True while ScipIA works on it: there is nothing to resume
    public bool IsRunning { get; set; }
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

    // Project followed by the conversation, empty for none
    public string Topic { get; set; }="";

    // Version of the application kept on the computer, 0 when it has none
    public int PhoneVersion { get; set; }
    public string VersionText { get; set; }="";

    public string GetSignature()
    {

        return Signal+"|"+StateName+"|"+Task+"|"+ChangeCount+"|"+IsBusy+"|"+Question?.Id+"|"+ModelId+"|"+(OnlineSeconds>0)+"|"+IsBlockModeEnabled
            +MaxFilesPerBlock+"/"+MaxCorrections+"|"+Projects.Count+"|"+SpeedText+"|"+PhoneVersion;

    }
    // Sums up what deserves to wake a phone in a pocket.

}
