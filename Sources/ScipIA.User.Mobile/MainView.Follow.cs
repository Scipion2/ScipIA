// Page that follows the work in progress and shows the conversation.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ScipIA.Link;
using ScipIA.User.Shared;

namespace ScipIA.User.Mobile;

public partial class MainView
{

    private List<LinkMessage>? ShownMessages;
    private long ShownQuestion;

    private void SetStateShown(LinkClient? Client,LinkState? State,bool IsConnected,double Late)
    {

        string Signal=IsConnected?State!.Signal:"ready";
        StateLight.Fill=GetBrush(Signal switch { "working"=>"StateWorking","waiting"=>"StateWaiting","completed"=>"StateCompleted","failed"=>"StateFailed",_=>"StateReady" });
        StatePanel.Background=Signal=="waiting"?GetBrush("PanelWaiting"):Signal=="failed"?GetBrush("PanelFailed"):Brushes.White;
        StopButton.IsVisible=IsConnected&&State!.IsBusy;

        if(IsConnected)
        {

            StateName.Text=State!.StateName;
            StateTime.Text=Signal=="ready"?"Aucun travail en cours":"depuis "+GetDurationText(State.ElapsedSeconds+Late);

        }
        else
        {

            StateName.Text=Client is null?"Liaison fermée":Client.Status==LinkStatus.Lost?"PC injoignable":"Connexion...";
            StateTime.Text=Client is null?"Rouvre-la dans Réglages":State is null?"Tailscale connecté ? Liaison active sur le PC ?":"Dernières nouvelles il y a "+GetDurationText(Late);

        }

        StateTime.IsVisible=StateTime.Text!="";

    }
    // Shows the state in the band at the top.

    private void SetFollowShown(LinkState State,bool IsConnected,double Late)
    {

        LinkQuestion? Question=State.Question;
        QuestionCard.IsVisible=IsConnected&&Question is not null&&Question.Id!=AnsweredQuestion;

        if(Question is not null)
        {

            QuestionTitle.Text=Question.Title;
            QuestionText.Text=Question.Text;
            QuestionDetail.Text=Question.Detail;
            QuestionFrame.IsVisible=Question.Detail!="";
            AcceptLabel.Text=Question.AcceptText==""?"Accepter":Question.AcceptText;
            RefuseLabel.Text=Question.RefuseText==""?"Refuser":Question.RefuseText;
            SetChoicesShown(Question);

        }

        TaskText.Text=State.Task;
        DetailText.Text=State.Detail;
        DetailText.IsVisible=State.Detail!=""&&IsConnected;

        // The project in progress is the one named by the current task
        LinkProject? Current=State.IsBusy?State.Projects.Find(Item=>!Item.IsCompleted&&Item.BlockCount>0&&Item.Status=="en cours"):null;
        CurrentProject.IsVisible=Current is not null;

        if(Current is not null)
        {

            CurrentText.Text=Current.Name+" : "+Current.DoneCount+" bloc(s) sur "+Current.BlockCount;
            CurrentBar.Maximum=Current.BlockCount;
            CurrentBar.Value=Current.DoneCount;

        }

        double Left=State.LinkSeconds-Late;
        LinkText.Text=Left>0?"Liaison ouverte encore "+GetDurationText(Left):"Liaison terminée. Réactive-la sur le PC.";
        RenewButton.IsVisible=IsConnected;

    }
    // Shows the question, the current work and the time left.

    private void SetChoicesShown(LinkQuestion Question)
    {

        // Drawn once per question, so a text being typed is not lost
        if(Question.Id==ShownQuestion)
            return;

        ShownQuestion=Question.Id;
        bool HasChoices=Question.Choices is not null;
        ChoiceList.Children.Clear();
        ChoiceList.IsVisible=HasChoices;
        WishBox.IsVisible=HasChoices;
        WishBox.Text="";
        AcceptButton.IsVisible=!HasChoices;

        for(int Index=0;HasChoices&&Index<Question.Choices!.Count;Index++)
        {

            string Number=Index.ToString();
            Button Use=new Button { Content="Choisir "+Question.Choices[Index].Name,HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch };
            Use.Classes.Add("accent");
            Use.Click+=async (Sender,Event)=>await SetAnsweredAsync(true,Number);
            StackPanel Row=new StackPanel { Spacing=8 };
            Row.Children.Add(StylePreview.GetView(Question.Choices[Index]));
            Row.Children.Add(Use);
            ChoiceList.Children.Add(Row);

        }

    }
    // Shows the styles of a question, with a box for another wish.

    private void SetMessagesShown(List<LinkMessage> Messages)
    {

        if(ShownMessages==Messages)
            return;

        ShownMessages=Messages;
        MessageList.Children.Clear();

        if(Messages.Count==0)
            MessageList.Children.Add(new TextBlock { Text="La conversation du PC s'affiche ici.",TextWrapping=TextWrapping.Wrap });

        for(int Index=0;Index<Messages.Count;Index++)
            MessageList.Children.Add(GetMessageView(Messages[Index]));

        Dispatcher.UIThread.Post(MessageScroller.ScrollToEnd,DispatcherPriority.Background);

    }
    // Shows the conversation of the computer.

    private static Control GetMessageView(LinkMessage Message)
    {

        SelectableTextBlock Text=new SelectableTextBlock { Text=Message.Text.Replace("```csharp\n","").Replace("```c\n","").Replace("```",""),TextWrapping=TextWrapping.Wrap };

        if(Message.Kind=="user")
            return new Border
            {

                Background=GetBrush("Ivory"),
                CornerRadius=new CornerRadius(8),
                Padding=new Thickness(14,10),
                Margin=new Thickness(40,0,0,0),
                HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Right,
                Child=Text

            };

        if(Message.Kind=="notice")
        {

            Text.Text=Message.Time+"  "+Message.Text;
            Text.Foreground=GetBrush("Muted");
            Text.FontSize=14;

            return Text;

        }

        return new Border { Background=Brushes.White,BorderBrush=GetBrush("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(14,10),Child=Text };

    }
    // Draws one message.

}
