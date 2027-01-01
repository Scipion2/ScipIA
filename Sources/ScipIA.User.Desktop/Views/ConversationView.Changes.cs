// Part of the conversation that changes a finished project and chooses its style.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ScipIA.Core.Agent;
using ScipIA.Core.Planning;
using ScipIA.Link;
using ScipIA.User.Shared;

namespace ScipIA.User.Desktop.Views;

public partial class ConversationView
{

    // Project selected for a change
    private string? ChangedName;

    //[Section Changes]

    public void SetProjects(List<ProjectState> States)
    {

        // The project leaves the list while it is being changed, then comes back selected
        ChangedName=(ChangeBox.SelectedItem as ComboBoxItem)?.Tag as string??ChangedName;
        ChangeBox.Items.Clear();
        SetTopicsShown(States);

        for(int Index=0;Index<States.Count;Index++)
        {

            if(States[Index].Status!=BuildStatus.Completed)
                continue;

            ComboBoxItem Item=new ComboBoxItem { Content=States[Index].Name,Tag=States[Index].Name };
            ChangeBox.Items.Add(Item);

            if(States[Index].Name==ChangedName)
                ChangeBox.SelectedItem=Item;

        }

    }
    // Lists the finished projects, keeping the selected one.

    public void SetChangeStarted(string Name)
    {

        ChangeMode.IsChecked=true;

        for(int Index=0;Index<ChangeBox.Items.Count;Index++)
        {

            if((ChangeBox.Items[Index] as ComboBoxItem)?.Tag as string==Name)
                ChangeBox.SelectedIndex=Index;

        }

        InputBox.Focus();

    }
    // Prepares a change from the panel of a project.

    private async Task<bool> SetChangeDoneAsync(string Name,string Text)
    {

        if(Session!.Model is null)
        {

            SetNotice("Installe d'abord un modèle. La liste est dans Paramètres.");
            return false;

        }

        ProjectState? State=Session.GetProject(Name);

        if(State is null)
            return false;

        SetUserMessage(Name+" : "+Text);

        return await SetWorkDoneAsync(Cancellation=>SetProjectChangedAsync(State,Text,Cancellation));

    }
    // Sends a change to the agent.

    private async Task SetProjectChangedAsync(ProjectState State,string Text,CancellationToken Cancellation)
    {

        ProjectChanged?.Invoke(State);
        await SetStrongerOfferedAsync(Cancellation);
        SetNotice("Étude de la retouche.");
        ChangePlan Plan=await Session!.GetChangePlanAsync(State,Text,Cancellation);
        ProjectStyle? Style=null;

        if(Plan.NeedsStyle)
            Style=await GetStyleChosenAsync(State,Text,Cancellation);

        string List="";

        for(int Index=0;Index<Plan.Files.Count;Index++)
            List+="\n"+Plan.Files[Index].Path;

        SetNotice(Plan.Summary+List);
        await SetAgentWorkedAsync(State,()=>Session.SetProjectChangedAsync(State,Text,Plan,Style,this,GetProgressSender(State),Cancellation),Cancellation);
        SetNotice(State.Report==""?"Retouche faite, "+State.Name+" compile. Lance-le pour voir le résultat, ou annule la retouche depuis le panneau du projet.":State.Report);
        ProjectChanged?.Invoke(State);

    }
    // Plans a change, asks for the style when needed, then applies it.

    public async Task SetChangeUndoneAsync(ProjectState State)
    {

        if(Current is not null||State.Changes.Count==0)
            return;

        string Request=State.Changes[State.Changes.Count-1].Request;

        await SetWorkDoneAsync(async Cancellation=>
        {

            if(!await IsAcceptedAsync("Annuler la dernière retouche de "+State.Name+" ?","Les fichiers reviennent à la version précédente.",Request,"Annuler la retouche","Garder",Cancellation))
                return;

            await SetAgentWorkedAsync(State,()=>Session!.SetLastChangeUndoneAsync(State,this,GetProgressSender(State),Cancellation),Cancellation);
            SetNotice(State.Report);
            ProjectChanged?.Invoke(State);

        });

    }
    // Asks, then comes back to the version from before the change.

    //[Section Style]

    private async Task<ProjectStyle> GetStyleChosenAsync(ProjectState State,string Wish,CancellationToken Cancellation)
    {

        for(;;)
        {

            SetNotice("Recherche de trois styles pour "+State.Name+".");
            List<ProjectStyle> Styles=await Session!.GetStylesAsync(State,Wish,Cancellation);
            Session.Activity.SetState(ActivityState.Waiting,"Choix du style de "+State.Name);

            try
            {

                (int Index,Wish)=await GetStyleAnswerAsync(State.Name,Styles,Cancellation);

                Session.Activity.SetState(ActivityState.Working,Index>=0?"Style choisi : "+Styles[Index].Name:"Autres styles demandés");

                if(Index>=0)
                    return Styles[Index];

            }
            catch(OperationCanceledException)
            {

                Session.Activity.SetState(ActivityState.Stopped,"Choix du style arrêté");
                throw;

            }

        }

    }
    // Proposes styles until the user chooses one.

    private async Task<(int Index,string Wish)> GetStyleAnswerAsync(string Name,List<ProjectStyle> Styles,CancellationToken Cancellation)
    {

        TaskCompletionSource<(int Index,string Wish)> Answer=new TaskCompletionSource<(int Index,string Wish)>();
        List<LinkChoice> Choices=new List<LinkChoice>();
        WrapPanel List=new WrapPanel { ItemSpacing=12,LineSpacing=12 };

        for(int Index=0;Index<Styles.Count;Index++)
        {

            int Chosen=Index;
            ProjectStyle Style=Styles[Index];
            LinkChoice Choice=new LinkChoice
            {

                Name=Style.Name,
                Description=Style.Description,
                Background=Style.Background,
                Surface=Style.Surface,
                Text=Style.Text,
                MutedText=Style.MutedText,
                Accent=Style.Accent,
                AccentText=Style.AccentText,
                Rounding=Style.Rounding

            };
            Button Use=new Button { Content="Choisir "+Style.Name,HorizontalAlignment=HorizontalAlignment.Stretch };
            Use.Classes.Add("accent");
            Use.Click+=(Sender,Event)=>Answer.TrySetResult((Chosen,""));
            StackPanel Column=new StackPanel { Spacing=8,Width=250 };
            Column.Children.Add(StylePreview.GetView(Choice));
            Column.Children.Add(Use);
            List.Children.Add(Column);
            Choices.Add(Choice);

        }

        TextBox WishBox=new TextBox
        {

            Name="WishBox",
            PlaceholderText="Le style que tu imagines, par exemple : rétro, néon sur fond noir",
            MinHeight=42,
            CornerRadius=new CornerRadius(8),
            VerticalContentAlignment=VerticalAlignment.Center

        };
        Button More=new Button { Content="Proposer d'autres styles",HorizontalAlignment=HorizontalAlignment.Left };
        More.Classes.Add("Plain");
        More.Click+=(Sender,Event)=>Answer.TrySetResult((-1,(WishBox.Text??"").Trim()));

        StackPanel Actions=new StackPanel { Spacing=12 };
        Actions.Children.Add(List);
        Actions.Children.Add(WishBox);
        Actions.Children.Add(More);

        (int Index,string Wish) Result=await GetAnswerAsync("Quel style pour "+Name+" ?",
            "Il fixe les couleurs et les formes de toute l'application.","",Actions,Choices[0].Name,"Proposer d'autres styles",Choices,
            Command=>Answer.TrySetResult(Command.GetValue("accepted")!="1"
                ?(-1,Command.GetValue("wish"))
                :(int.TryParse(Command.GetValue("choice"),out int Chosen)&&Chosen>=0&&Chosen<Styles.Count?Chosen:0,"")),
            Answer,Cancellation);
        SetNotice(Result.Index>=0?"Style choisi : "+Styles[Result.Index].Name:"Autres styles demandés"+(Result.Wish==""?".":" : "+Result.Wish));

        return Result;

    }
    // Shows the styles and waits for a choice, or for a wish.

    private void SetPlan(ProjectState State)
    {

        StringBuilder Text=new StringBuilder();

        for(int BlockIndex=0;BlockIndex<State.Plan.Blocks.Count;BlockIndex++)
        {

            Text.Append(BlockIndex==0?"":"\n\n").Append(BlockIndex+1).Append(". ").Append(State.Plan.Blocks[BlockIndex].Name).Append(" : ").Append(State.Plan.Blocks[BlockIndex].Purpose);

            for(int Index=0;Index<State.Plan.Blocks[BlockIndex].Files.Count;Index++)
                Text.Append("\n    ").Append(State.Plan.Blocks[BlockIndex].Files[Index].Path);

        }

        StackPanel Content=new StackPanel { Spacing=10 };
        Content.Children.Add(new TextBlock { Text="Plan de "+State.Name,FontSize=20,FontWeight=FontWeight.Bold });
        Content.Children.Add(new SelectableTextBlock { Text=State.Plan.Summary,TextWrapping=TextWrapping.Wrap });
        Content.Children.Add(new SelectableTextBlock { Text=Text.ToString(),TextWrapping=TextWrapping.Wrap });
        Messages.Children.Add(Content);
        SetRecord("answer","Plan de "+State.Name+"\n"+State.Plan.Summary+"\n\n"+Text);
        SetScrolledToEnd();

    }
    // Shows the blocks and files of a plan.

    private async Task SetProjectBuiltAsync(ProjectState State,CancellationToken Cancellation)
    {

        await SetAgentWorkedAsync(State,()=>Session!.SetProjectBuiltAsync(State,this,GetProgressSender(State),Cancellation),Cancellation);

    }
    // Builds or resumes a project.

    private Action<string> GetProgressSender(ProjectState State)
    {

        return Line=>Dispatcher.UIThread.Post(()=>
        {

            SetProgress(Line);
            ProjectChanged?.Invoke(State);

        });

    }
    // Returns what the agent calls at each step, from its own thread.

    private async Task SetAgentWorkedAsync(ProjectState State,Func<Task> Work,CancellationToken Cancellation)
    {

        // What is said next is about this project
        Session!.SetTopicSaved(State.Name);
        SetTopic(State.Name);

        // Runs away from the interface thread, so the window never freezes
        try
        {

            await Task.Run(Work,Cancellation);

        }
        finally
        {

            // Also after a stop, otherwise the list would still say that it is running
            ProjectChanged?.Invoke(State);

        }

        SetNotice(State.Status==BuildStatus.Completed
            ?State.Name+" est terminé : tous les blocs compilent. Relis le code, puis lance-le depuis le panneau du projet."
            :State.Name+" est arrêté. "+State.Report);

    }
    // Builds or resumes a project in the background.

}
