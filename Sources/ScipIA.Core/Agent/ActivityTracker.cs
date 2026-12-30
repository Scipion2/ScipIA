// Knows at any time what ScipIA is doing, so the user never has to guess.
using System;
using System.IO;
using System.Text;
using ScipIA.Core.Engine;

namespace ScipIA.Core.Agent;

public enum ActivityState
{

    Ready,
    Working,
    Waiting,
    Completed,

    // Stopped or refused by the user, nothing is wrong
    Stopped,

    // Error or block that cannot go on alone
    Failed

}

public class ActivitySnapshot
{

    public ActivityState State { get; init; }
    public string Task { get; init; }="";
    public string Detail { get; init; }="";

    // Grows with each new state, so an event can be announced once
    public long ChangeCount { get; init; }

    // Time since the state changed, and since the last sign of life
    public TimeSpan Elapsed { get; init; }
    public TimeSpan Silence { get; init; }

    // True when a working agent gives no sign for too long
    public bool IsSilent { get; init; }

}

public class ActivityTracker
{

    public static readonly TimeSpan SILENCE_ALERT=TimeSpan.FromMinutes(2);

    // Loading a model from a slow disk is silent by nature
    public static readonly TimeSpan LOADING_ALERT=TimeSpan.FromMinutes(8);

    private const int MAX_LIVE_LENGTH=6000;
    private const int KEPT_LIVE_LENGTH=4000;

    private readonly object Lock=new object();
    private ActivityState State=ActivityState.Ready;
    private string Task="Prêt";
    private string Detail="";
    private readonly StringBuilder LiveText=new StringBuilder();
    private long ChangeCount;
    private string? JournalPath;
    private EngineStage? Stage;
    private DateTime Start=DateTime.UtcNow;
    private DateTime LastSign=DateTime.UtcNow;

    public void SetState(ActivityState State,string Task)
    {

        lock(Lock)
        {

            // The clock restarts only when the kind of activity changes
            if(this.State!=State)
                Start=DateTime.UtcNow;

            this.State=State;
            this.Task=Task;
            ChangeCount++;
            Detail="";
            Stage=null;
            LastSign=DateTime.UtcNow;

        }

        SetJournalLine("["+GetStateName(State)+"] "+Task);

    }
    // Changes what ScipIA is doing, and writes it in the journal.

    public void SetTask(string Task)
    {

        lock(Lock)
        {

            this.Task=Task.Trim();
            Detail="";
            Stage=null;
            LastSign=DateTime.UtcNow;

        }

        SetJournalLine(Task);

    }
    // Changes the current step without leaving the current state.

    public void SetSign(EngineActivity Sign)
    {

        lock(Lock)
        {

            // The live text restarts with each request
            if(Sign.Stage is EngineStage.Loading or EngineStage.Reading)
                LiveText.Clear();

            Stage=Sign.Stage;
            LastSign=DateTime.UtcNow;
            Detail=Sign.GetText();

            LiveText.Append(Sign.Piece);

            // Only the end is shown. Cut by large steps, so the text is not moved at each piece
            if(LiveText.Length>MAX_LIVE_LENGTH)
                LiveText.Remove(0,LiveText.Length-KEPT_LIVE_LENGTH);

        }

    }
    // Records a sign of life of the engine.

    public ActivitySnapshot GetSnapshot()
    {

        lock(Lock)
        {

            TimeSpan Silence=DateTime.UtcNow-LastSign;
            TimeSpan Alert=Stage==EngineStage.Loading?LOADING_ALERT:SILENCE_ALERT;

            return new ActivitySnapshot { State=State,Task=Task,Detail=Detail,ChangeCount=ChangeCount,Elapsed=DateTime.UtcNow-Start,Silence=Silence,IsSilent=State==ActivityState.Working&&Silence>Alert };

        }

    }
    // Returns the current situation.

    public string GetLiveText()
    {

        lock(Lock)
            return LiveText.ToString();

    }
    // Returns the end of what the model is thinking or writing.

    public void SetJournal(string? JournalPath)
    {

        lock(Lock)
            this.JournalPath=JournalPath;

    }
    // Chooses the file receiving the steps, or none.

    private void SetJournalLine(string Text)
    {

        lock(Lock)
        {

            if(JournalPath is null)
                return;

            try
            {

                File.AppendAllText(JournalPath,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"  "+Text+Environment.NewLine);

            }
            catch(IOException)
            {

                // A journal opened elsewhere must never stop the agent

            }

        }

    }
    // Adds a dated line to the journal.

    public static string GetStateName(ActivityState State)
    {

        return State switch { ActivityState.Working=>"Au travail",ActivityState.Waiting=>"T'attend",ActivityState.Completed=>"Terminé",ActivityState.Stopped=>"Arrêté",ActivityState.Failed=>"Bloqué",_=>"Prêt" };

    }
    // Returns the French name of a state.

    public static string GetDurationText(TimeSpan Duration)
    {

        if(Duration.TotalHours>=1)
            return (int)Duration.TotalHours+" h "+Duration.Minutes.ToString("00");

        return Duration.TotalMinutes>=1?Duration.Minutes+" min "+Duration.Seconds.ToString("00"):Duration.Seconds+" s";

    }
    // Writes a duration in a short form.

}
