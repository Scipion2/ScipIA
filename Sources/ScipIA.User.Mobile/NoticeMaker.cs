// Decides what deserves a notification, and only once.

using System;
using ScipIA.Link;

namespace ScipIA.User.Mobile;

public class PhoneNotice
{

    public string Title { get; init; }="";
    public string Text { get; init; }="";

}

public class NoticeMaker
{

    public static readonly TimeSpan END_WARNING=TimeSpan.FromMinutes(30);

    private LinkState? Last;
    private long LastQuestion;
    private bool IsEndAnnounced;

    public PhoneNotice? GetNotice(LinkState Now)
    {

        LinkState? Before=Last;
        Last=Now;

        // A question is announced even at the first connection, someone waits behind it
        if(Now.Question is not null&&Now.Question.Id!=LastQuestion)
        {

            LastQuestion=Now.Question.Id;

            return new PhoneNotice { Title="ScipIA t'attend",Text=Now.Question.Title };

        }

        if(Now.Question is null)
            LastQuestion=0;

        if(Now.LinkSeconds>END_WARNING.TotalSeconds)
            IsEndAnnounced=false;
        else if(!IsEndAnnounced&&Now.LinkSeconds>0)
        {

            IsEndAnnounced=true;

            return new PhoneNotice { Title="La liaison se coupe dans "+(int)Math.Ceiling(Now.LinkSeconds/60)+" min",Text="Ouvre ScipIA pour la prolonger de 6 heures." };

        }

        // The rest compares two situations, the first one is only a starting point
        if(Before is null)
            return null;

        if(Now.Signal=="failed"&&Before.Signal!="failed")
            return new PhoneNotice { Title="ScipIA : "+Now.StateName.ToLowerInvariant(),Text=Now.Task };

        if(Now.Signal=="completed"&&(Before.Signal!="completed"||Before.ChangeCount!=Now.ChangeCount))
            return new PhoneNotice { Title="ScipIA a terminé",Text=Now.Task };

        if(Before.IsBusy&&!Now.IsBusy&&Before.InstallText!=""&&Now.InstallText!="")
            return new PhoneNotice { Title="Installation",Text=Now.InstallText.Split('\n')[0] };

        return null;

    }
    // Compares the new situation with the last one.

    public static string GetSummary(LinkStatus Status,LinkState? State)
    {

        if(Status!=LinkStatus.Connected||State is null)
            return Status==LinkStatus.Lost?"PC injoignable, nouvel essai automatique":"Connexion au PC";

        return State.StateName+(State.Task==""||State.Signal=="ready"?"":" : "+State.Task);

    }
    // Writes the permanent notification.

}
