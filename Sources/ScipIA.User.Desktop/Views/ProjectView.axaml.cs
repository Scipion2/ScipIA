// Shows the files of a project and the journal of the agent, in read only.

using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ScipIA.Api;
using ScipIA.Core.Agent;

namespace ScipIA.User.Desktop.Views;

public partial class ProjectView : UserControl
{

    private const int MAX_LOG_LENGTH=60000;

    private ScipiaSession? Session;
    private ProjectState? State;

    public event Action<ProjectState>? LaunchAsked;
    public event Action<ProjectState>? ChangeAsked;
    public event Action<ProjectState>? UndoAsked;
    public event Action<ProjectState>? MemoryAsked;

    public ProjectView()
    {

        InitializeComponent();
        LaunchButton.Click+=(Sender,Event)=>
        {

            if(State is not null)
                LaunchAsked?.Invoke(State);

        };
        ChangeButton.Click+=(Sender,Event)=>
        {

            if(State is not null)
                ChangeAsked?.Invoke(State);

        };
        UndoButton.Click+=(Sender,Event)=>
        {

            if(State is not null)
                UndoAsked?.Invoke(State);

        };
        MemoryButton.Click+=(Sender,Event)=>
        {

            if(State is not null)
                MemoryAsked?.Invoke(State);

        };
        FileList.SelectionChanged+=(Sender,Event)=>SetFileShown();

    }
    // Prepares the controls.

    public void SetSession(ScipiaSession Session)
    {

        this.Session=Session;

    }
    // Gives the session to the view.

    public void SetProject(ProjectState State)
    {

        int DoneCount=0;

        for(int Index=0;Index<State.Plan.Blocks.Count;Index++)
        {

            if(State.Blocks.TryGetValue(State.Plan.Blocks[Index].Name,out BlockState? Block)&&Block.IsDone)
                DoneCount++;

        }

        string? Selected=this.State?.Name==State.Name?GetSelectedPath():null;
        this.State=State;
        ProjectName.Text=State.Name;
        ProjectBar.IsVisible=State.Plan.Blocks.Count>0;
        ProjectBar.Maximum=Math.Max(1,State.Plan.Blocks.Count);
        ProjectBar.Value=DoneCount;
        ProjectStatus.Text=Session!.GetStatusName(State)+", "+DoneCount+" bloc(s) valide(s) sur "+State.Plan.Blocks.Count;

        MemoryButton.IsVisible=true;
        LaunchButton.IsVisible=Session!.GetProgramPath(State) is not null;
        ChangeButton.IsVisible=State.Status==BuildStatus.Completed;
        UndoButton.IsVisible=State.Status==BuildStatus.Completed&&State.Changes.Count>0;

        List<string> Files=Session!.GetProjectFiles(State);
        FileList.Items.Clear();

        for(int Index=0;Index<Files.Count;Index++)
        {

            ListBoxItem Item=new ListBoxItem { Content=Files[Index],Tag=Files[Index],FontFamily=(FontFamily)Avalonia.Application.Current!.FindResource("CodeFont")!,FontSize=14 };
            FileList.Items.Add(Item);

            if(Files[Index]==Selected)
                FileList.SelectedItem=Item;

        }

        if(FileList.SelectedItem is null&&Files.Count>0)
            FileList.SelectedIndex=0;

        SetFileShown();

    }
    // Shows a project, keeping the opened file when it is the same one.

    public void SetBusy(bool IsBusy)
    {

        LaunchButton.IsEnabled=!IsBusy;
        ChangeButton.IsEnabled=!IsBusy;
        UndoButton.IsEnabled=!IsBusy;
        MemoryButton.IsEnabled=!IsBusy;

    }
    // Avoids a launch during a compilation.

    private string? GetSelectedPath()
    {

        return (FileList.SelectedItem as ListBoxItem)?.Tag as string;

    }
    // Returns the file selected in the list.

    private void SetFileShown()
    {

        string? FilePath=GetSelectedPath();
        FileText.Text=FilePath is null||State is null?"":Session!.GetProjectText(State,FilePath);

    }
    // Shows the content of the selected file.

    public void SetLiveText(string Text)
    {

        // Nothing is redrawn while the text stays the same
        if(LiveText.Text==Text)
            return;

        LiveText.Text=Text;
        Dispatcher.UIThread.Post(LiveScroller.ScrollToEnd,DispatcherPriority.Background);

    }
    // Shows what the model is thinking or writing right now.

    public void SetProgress(string Line)
    {

        string Text=LogText.Text+DateTime.Now.ToString("HH:mm:ss")+"  "+Line+"\n";

        // Old lines are dropped, a build can last for hours
        LogText.Text=Text.Length>MAX_LOG_LENGTH?Text.Substring(Text.Length-MAX_LOG_LENGTH/2):Text;
        Dispatcher.UIThread.Post(LogScroller.ScrollToEnd,DispatcherPriority.Background);

    }
    // Adds one step to the journal.

}
