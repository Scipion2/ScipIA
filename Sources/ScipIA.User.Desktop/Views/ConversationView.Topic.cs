// Part of the conversation that follows one project and shows what ScipIA remembers of it.

using System;
using System.Collections.Generic;
using System.Text;
using Avalonia.Controls;
using Avalonia.Layout;
using ScipIA.Core.Agent;
using ScipIA.Core.Memory;

namespace ScipIA.User.Desktop.Views;

public partial class ConversationView
{

    private const int SHOWN_EXCHANGE_COUNT=5;
    private const int SHOWN_LENGTH=400;
    private bool IsFillingTopics;

    private void SetTopicsShown(List<ProjectState> States)
    {

        string Topic=Session?.Settings.TopicName??"";
        IsFillingTopics=true;
        TopicBox.Items.Clear();
        TopicBox.Items.Add(new ComboBoxItem { Content="Discussion générale, sans projet",Tag="" });

        for(int Index=0;Index<States.Count;Index++)
            TopicBox.Items.Add(new ComboBoxItem { Content="Projet "+States[Index].Name,Tag=States[Index].Name });

        IsFillingTopics=false;
        SetTopic(Topic);

    }
    // Lists the projects that can be talked about, keeping the selected one.

    public void SetTopic(string Name)
    {

        int Position=0;

        for(int Index=0;Index<TopicBox.Items.Count;Index++)
        {

            if((TopicBox.Items[Index] as ComboBoxItem)?.Tag as string==Name)
                Position=Index;

        }

        TopicBox.SelectedIndex=Position;

    }
    // Follows a project, or none when it is unknown.

    private string GetTopic()
    {

        return (TopicBox.SelectedItem as ComboBoxItem)?.Tag as string??"";

    }
    // Returns the project followed by the conversation.

    private void SetTopicChosen()
    {

        if(!IsFillingTopics&&TopicBox.SelectedItem is not null)
            Session?.SetTopicSaved(GetTopic());

    }
    // Remembers the choice for the next launch.

    private void SetChangeOffered(string Topic)
    {

        if(Topic==""||Session!.GetProject(Topic)?.Status!=BuildStatus.Completed)
            return;

        Button Apply=new Button { Content="Retoucher "+Topic+" avec cet échange",HorizontalAlignment=HorizontalAlignment.Left };
        Apply.Classes.Add("Plain");
        Apply.Click+=(Sender,Event)=>
        {

            SetChangeStarted(Topic);

            // Only a proposal, the user completes it before sending
            if(string.IsNullOrWhiteSpace(InputBox.Text))
                InputBox.Text="Applique ce que nous venons de décider.";

        };
        Messages.Children.Add(Apply);

    }
    // Goes from the discussion to the change, which knows this exchange.

    public void SetMemoryShown(string Name)
    {

        ProjectMemory Memory=Session!.GetMemory(Name);

        if(Memory.IsEmpty())
        {

            SetNotice("Aucun échange sur "+Name+" pour le moment. ScipIA connaît déjà sa demande d'origine, son plan, son code et ses retouches.");
            return;

        }

        StringBuilder Text=new StringBuilder();

        if(Memory.Summary!="")
            Text.Append("Résumé des anciens échanges :\n").Append(Memory.Summary).Append("\n\n");

        Text.Append("Derniers échanges, gardés mot pour mot : ").Append(Memory.Exchanges.Count);

        for(int Index=Math.Max(0,Memory.Exchanges.Count-SHOWN_EXCHANGE_COUNT);Index<Memory.Exchanges.Count;Index++)
            Text.Append("\n\n").Append(Memory.Exchanges[Index].Time.ToString("dd/MM HH:mm")).Append("  Toi : ").Append(GetShortened(Memory.Exchanges[Index].Question))
                .Append("\nScipIA : ").Append(GetShortened(Memory.Exchanges[Index].Answer));

        Button Forget=new Button { Content="Oublier ces échanges" };
        Button Close=new Button { Content="Fermer" };
        Forget.Classes.Add("Plain");
        Close.Classes.Add("accent");
        StackPanel Actions=new StackPanel { Orientation=Orientation.Horizontal,Spacing=10 };
        Actions.Children.Add(Close);
        Actions.Children.Add(Forget);
        Border Card=GetCard("Mémoire de "+Name,Text.ToString(),"",Actions);
        Close.Click+=(Sender,Event)=>Messages.Children.Remove(Card);
        Forget.Click+=(Sender,Event)=>
        {

            // Two clicks, because nothing can bring the exchanges back
            if(Forget.Content as string=="Oublier ces échanges")
            {

                Forget.Content="Oui, effacer définitivement";
                return;

            }

            Messages.Children.Remove(Card);
            Session!.SetMemoryForgotten(Name);
            SetNotice("Échanges sur "+Name+" effacés. Son plan, son code et ses retouches sont gardés.");

        };
        Messages.Children.Add(Card);
        SetScrolledToEnd();

    }
    // Shows what ScipIA remembers of a project, and allows it to be erased.

    private static string GetShortened(string Text)
    {

        return Text.Length>SHOWN_LENGTH?Text.Substring(0,SHOWN_LENGTH)+"...":Text;

    }
    // Cuts a long text for the screen.

}
