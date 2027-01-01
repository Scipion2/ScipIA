// Part of the conversation that draws the messages and the cards.

using System;
using System.Collections.Generic;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ScipIA.Core.Engine;
using ScipIA.Core.Platform;

namespace ScipIA.User.Desktop.Views;

public partial class ConversationView
{

    private static Border GetCard(string Title,string Text,string Detail,Control Actions)
    {

        StackPanel Content=new StackPanel { Spacing=12 };
        Content.Children.Add(new TextBlock { Text=Title,FontWeight=FontWeight.SemiBold,FontSize=18,TextWrapping=TextWrapping.Wrap });
        Content.Children.Add(new SelectableTextBlock { Text=Text,TextWrapping=TextWrapping.Wrap });

        if(Detail!="")
        {

            SelectableTextBlock Code=new SelectableTextBlock { Text=Detail,TextWrapping=TextWrapping.Wrap };
            Code.Classes.Add("Code");
            Content.Children.Add(new Border { Background=GetBrush("PaleBlue"),CornerRadius=new CornerRadius(6),Padding=new Thickness(12),Child=Code });

        }

        Content.Children.Add(Actions);
        Border Card=new Border { Child=Content };
        Card.Classes.Add("Card");

        return Card;

    }
    // Builds a card with a title, a text, an optional detail and buttons.

    private static IBrush GetBrush(string Name)
    {

        return (IBrush)Application.Current!.FindResource(Name)!;

    }
    // Returns a color of the visual identity.

    private void SetUserMessage(string Text)
    {

        SetRecord("user",Text);
        SelectableTextBlock Message=new SelectableTextBlock { Text=Text,TextWrapping=TextWrapping.Wrap };
        Messages.Children.Add(new Border
        {

            Background=GetBrush("Ivory"),
            CornerRadius=new CornerRadius(8),
            Padding=new Thickness(16,12),
            Margin=new Thickness(60,0,0,0),
            HorizontalAlignment=HorizontalAlignment.Right,
            Child=Message

        });
        SetScrolledToEnd();

    }
    // Adds a message of the user.

    public void SetNotice(string Text)
    {

        SetRecord("notice",Text);
        SelectableTextBlock Notice=new SelectableTextBlock { Text=Text,TextWrapping=TextWrapping.Wrap,Foreground=GetBrush("Muted"),FontSize=15 };
        Messages.Children.Add(Notice);
        SetScrolledToEnd();

    }
    // Adds a short information of the application.

    private Control GetAnswerView(string Answer)
    {

        StackPanel View=new StackPanel { Spacing=10 };
        string[] Lines=Answer.Replace("\r\n","\n").Split('\n');
        StringBuilder Part=new StringBuilder();
        bool IsCode=false;

        for(int Index=0;Index<=Lines.Length;Index++)
        {

            bool IsFence=Index<Lines.Length&&Lines[Index].TrimStart().StartsWith("```",StringComparison.Ordinal);

            if(Index<Lines.Length&&!IsFence)
            {

                Part.Append(Lines[Index]).Append('\n');
                continue;

            }

            string Text=Part.ToString().Trim('\n');

            if(Text!="")
                View.Children.Add(IsCode?GetCodeView(Text):new SelectableTextBlock { Text=Text,TextWrapping=TextWrapping.Wrap,LineHeight=24 });

            Part.Clear();
            IsCode=!IsCode;

        }

        return View;

    }
    // Splits an answer into plain text and code blocks.

    private Control GetCodeView(string Code)
    {

        SelectableTextBlock Text=new SelectableTextBlock { Text=Code,Foreground=GetBrush("Ivory") };
        Text.Classes.Add("Code");
        Button Copy=new Button { Content="Copier",HorizontalAlignment=HorizontalAlignment.Right };
        Copy.Classes.Add("Dark");
        Copy.Click+=async (Sender,Event)=>
        {

            if(TopLevel.GetTopLevel(this)?.Clipboard is IClipboard Clipboard)
                await Clipboard.SetTextAsync(Code);

            Copy.Content="Copié";

        };

        StackPanel Content=new StackPanel { Spacing=8 };
        Content.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,Content=Text });
        Content.Children.Add(Copy);

        return new Border { Background=GetBrush("Ink"),CornerRadius=new CornerRadius(8),Padding=new Thickness(16),Child=Content };

    }
    // Shows a code block with its copy button.

    private void SetWelcome()
    {

        TextBlock Title=new TextBlock { Text="Que veux-tu faire ?" };
        Title.Classes.Add("Title");
        Messages.Children.Add(Title);
        Messages.Children.Add(new TextBlock { Text="Pose une question, ou choisis Concevoir ou Générer pour créer un projet C# ou C.",TextWrapping=TextWrapping.Wrap });

    }
    // Shows the first lines of an empty conversation.

    public void SetModelMissing(Hardware Computer)
    {

        List<ModelAdvice> Advices=ModelAdvisor.GetAdvices(Computer,Item=>false);
        SetNotice("Aucun modèle n'est installé.\nCarte graphique : "+Computer.GetCardText()+".\nMémoire : "+Computer.GetMemoryText()+".\n"
            +(Advices.Count==0
                ?"Ce PC n'a pas assez de mémoire pour faire tourner un modèle."
                :"Modèle conseillé pour ce PC : "+Advices[0].Offer.DisplayName+", "+SettingsView.GetSizeText(Advices[0].Offer.Source.Size)
                    +" à télécharger."));
        Button Open=new Button { Content="Voir les modèles pour ce PC" };
        Open.Classes.Add("accent");
        Open.Click+=(Sender,Event)=>SettingsAsked?.Invoke();
        Messages.Children.Add(Open);

    }
    // Shows what fits this computer when nothing is installed yet.

    public void SetCleared()
    {

        if(Current is not null)
            return;

        Session?.SetConversationCleared();
        Records.Clear();
        RecordCount++;
        Messages.Children.Clear();
        SetWelcome();

        if(GetTopic()!="")
            SetNotice("La mémoire de "+GetTopic()+" est gardée. Pour l'effacer, utilise le bouton Mémoire du projet.");

    }
    // Starts a new conversation.

    private void SetScrolledToEnd()
    {

        Dispatcher.UIThread.Post(Scroller.ScrollToEnd,DispatcherPriority.Background);

    }
    // Keeps the last message visible.

}
