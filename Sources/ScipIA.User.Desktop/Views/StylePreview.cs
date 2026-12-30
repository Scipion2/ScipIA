// Small picture of a style, the same on the computer and on the phone.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ScipIA.Link;

namespace ScipIA.User.Shared;

public static class StylePreview
{

    private static IBrush GetBrush(string Code)
    {

        // The phone receives this text from the network, an unknown color must not stop it
        return Color.TryParse(Code,out Color Value)?new SolidColorBrush(Value):Brushes.Gray;

    }
    // Creates a brush from a color code.

    public static Control GetView(LinkChoice Choice)
    {

        CornerRadius Rounding=new CornerRadius(Choice.Rounding);
        StackPanel Texts=new StackPanel { Spacing=4 };
        Texts.Children.Add(new TextBlock { Text=Choice.Name,FontSize=18,FontWeight=FontWeight.Bold,Foreground=GetBrush(Choice.Text),TextWrapping=TextWrapping.Wrap });
        Texts.Children.Add(new TextBlock { Text=Choice.Description,Foreground=GetBrush(Choice.MutedText),TextWrapping=TextWrapping.Wrap });
        Texts.Children.Add(new Border
        {

            Background=GetBrush(Choice.Accent),
            CornerRadius=Rounding,
            Padding=new Thickness(14,7),
            Margin=new Thickness(0,8,0,0),
            HorizontalAlignment=HorizontalAlignment.Left,
            Child=new TextBlock { Text="Bouton principal",Foreground=GetBrush(Choice.AccentText),FontWeight=FontWeight.SemiBold }

        });
        Border Card=new Border { Background=GetBrush(Choice.Surface),CornerRadius=Rounding,Padding=new Thickness(14),Child=Texts };

        return new Border { Background=GetBrush(Choice.Background),Padding=new Thickness(14),Child=Card };

    }
    // Draws a page, a card, two texts and a button with the colors of the style.

}
