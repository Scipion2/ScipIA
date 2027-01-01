// Page of the projects, with their files in read only.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ScipIA.Link;

namespace ScipIA.User.Mobile;

public partial class MainView
{

    private string ShownProjects="";

    // Project selected for a change
    private string? ChangedName;

    private const string GENERAL_TOPIC="Discussion générale, sans projet";
    private string? ShownTopic;

    private void SetProjectsShown(List<LinkProject> Projects,bool IsBusy)
    {

        string Signature=IsBusy+"|";

        for(int Index=0;Index<Projects.Count;Index++)
            Signature+=Projects[Index].Name+Projects[Index].Status+Projects[Index].DoneCount+Projects[Index].IsLaunchable
                +Projects[Index].IsChanged+Projects[Index].IsRunning+"/"+Projects[Index].Files.Count+"|";

        if(Signature==ShownProjects&&ProjectList.Children.Count>0)
            return;

        ShownProjects=Signature;
        SetChangeListShown(Projects);
        SetTopicsShown(Projects);
        ProjectList.Children.Clear();

        if(Projects.Count==0)
            ProjectList.Children.Add(new TextBlock { Text="Aucun projet pour le moment." });

        for(int Index=0;Index<Projects.Count;Index++)
            ProjectList.Children.Add(GetProjectView(Projects[Index],IsBusy));

    }
    // Lists the projects again after a change.

    private void SetChangeListShown(List<LinkProject> Projects)
    {

        // The project leaves the list while it is being changed, then comes back selected
        ChangedName=ChangeBox.SelectedItem as string??ChangedName;
        ChangeBox.Items.Clear();

        for(int Index=0;Index<Projects.Count;Index++)
        {

            if(Projects[Index].IsCompleted)
                ChangeBox.Items.Add(Projects[Index].Name);

        }

        ChangeBox.SelectedItem=ChangedName;

    }
    // Lists the projects that can be changed, keeping the selected one.

    private void SetTopicsShown(List<LinkProject> Projects)
    {

        string Topic=GetTopic();
        TopicBox.Items.Clear();
        TopicBox.Items.Add(GENERAL_TOPIC);

        for(int Index=0;Index<Projects.Count;Index++)
            TopicBox.Items.Add(Projects[Index].Name);

        TopicBox.SelectedItem=Topic!=""&&TopicBox.Items.Contains(Topic)?Topic:GENERAL_TOPIC;
        ShownTopic=null;

    }
    // Lists the projects that can be talked about.

    private void SetTopicShown(string Topic)
    {

        // Only a change made on the computer moves the choice, never the clock
        if(Topic==ShownTopic)
            return;

        ShownTopic=Topic;
        TopicBox.SelectedItem=Topic!=""&&TopicBox.Items.Contains(Topic)?Topic:GENERAL_TOPIC;

    }
    // Follows the project chosen on the computer.

    private string GetTopic()
    {

        return TopicBox.SelectedItem is string Name&&Name!=GENERAL_TOPIC?Name:"";

    }
    // Returns the project of the discussion, empty for none.

    private Control GetProjectView(LinkProject Project,bool IsBusy)
    {

        StackPanel Content=new StackPanel { Spacing=10 };
        Content.Children.Add(new TextBlock { Text=Project.Name,FontSize=18,FontWeight=FontWeight.Bold,TextWrapping=TextWrapping.Wrap });
        Content.Children.Add(new TextBlock { Text=Project.Status+", "+Project.DoneCount+" bloc(s) sur "+Project.BlockCount,TextWrapping=TextWrapping.Wrap });

        if(IsBusy)
            Content.Children.Add(new TextBlock
            {

                Text=Project.IsRunning?"ScipIA travaille dessus en ce moment.":"Actions disponibles à la fin du travail en cours.",
                TextWrapping=TextWrapping.Wrap,
                Foreground=GetBrush("Muted")

            });

        // Nothing can start during another work, and a running project has nothing to resume
        if(!IsBusy&&!Project.IsCompleted&&!Project.IsRunning)
        {

            Button Resume=new Button { Content="Reprendre",HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch };
            Resume.Classes.Add("accent");
            Resume.Click+=async (Sender,Event)=>await SetSentAsync(LinkCommand.RESUME,("project",Project.Name));
            Content.Children.Add(Resume);

        }

        if(!IsBusy&&Project.IsLaunchable)
        {

            Button Launch=new Button { Content="Lancer sur le PC",HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch };
            Launch.Classes.Add("accent");
            Launch.Click+=async (Sender,Event)=>
            {

                // The question of the computer appears in the follow-up page
                if(await SetSentAsync(LinkCommand.LAUNCH,("project",Project.Name)))
                    FollowTab.IsChecked=true;

            };
            Content.Children.Add(Launch);

        }

        if(!IsBusy&&Project.IsCompleted)
        {

            Button Change=new Button { Content="Retoucher",HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch };
            Change.Classes.Add("Plain");
            Change.Click+=(Sender,Event)=>
            {

                ChangeMode.IsChecked=true;
                ChangeBox.SelectedItem=Project.Name;
                AskTab.IsChecked=true;

            };
            Content.Children.Add(Change);

        }

        if(!IsBusy&&Project.IsChanged)
        {

            Button Undo=new Button { Content="Annuler la dernière retouche",HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch };
            Undo.Classes.Add("Plain");
            Undo.Click+=async (Sender,Event)=>
            {

                if(await SetSentAsync(LinkCommand.UNDO,("project",Project.Name)))
                    FollowTab.IsChecked=true;

            };
            Content.Children.Add(Undo);

        }

        for(int Index=0;Index<Project.Files.Count;Index++)
        {

            string FilePath=Project.Files[Index];
            Button Open=new Button { Content=FilePath,HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch,HorizontalContentAlignment=Avalonia.Layout.HorizontalAlignment.Left };
            Open.Classes.Add("Plain");
            Open.Click+=async (Sender,Event)=>await SetCodeShownAsync(Project.Name,FilePath);
            Content.Children.Add(Open);

        }

        return new Border { Background=Brushes.White,BorderBrush=GetBrush("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(16),Child=Content };

    }
    // Draws one project with its files.

    private async Task SetCodeShownAsync(string ProjectName,string FilePath)
    {

        LinkReply? Reply=await GetReplyAsync(LinkCommand.FILE,("project",ProjectName),("path",FilePath));

        if(Reply is null)
            return;

        CodeTitle.Text=FilePath;
        CodeText.Text=Reply.Text;
        CodePage.IsVisible=true;

    }
    // Opens a file, in read only.

}
