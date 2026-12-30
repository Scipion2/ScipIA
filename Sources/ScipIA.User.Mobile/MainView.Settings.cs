// Page of the settings: network, models and installation of the computer.

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using ScipIA.Link;

namespace ScipIA.User.Mobile;

public partial class MainView
{

    private string ShownModels="";
    private string ShownSettings="";

    private void SetMoreShown(LinkState State,bool IsConnected,double Late)
    {

        double Left=State.OnlineSeconds-Late;
        bool IsOnline=IsConnected&&State.OnlineSeconds>0&&Left>0;
        OnlineText.Text=IsOnline?"Ouvert, reste "+GetDurationText(Left)+".":"Coupé.";
        OnlineChoices.IsVisible=!IsOnline;
        OfflineButton.IsVisible=IsOnline;
        InstallText.Text=State.InstallText;
        InstallText.IsVisible=State.InstallText!="";
        SpeedText.Text=State.SpeedText;
        SpeedText.IsVisible=State.SpeedText!="";

        // Filled again only when the computer changes, so a value being typed is not lost
        string Settings=State.IsBlockModeEnabled+"/"+State.MaxFilesPerBlock+"/"+State.MaxCorrections;

        if(Settings!=ShownSettings)
        {

            ShownSettings=Settings;
            BlockSwitch.IsChecked=State.IsBlockModeEnabled;
            FilesBox.Value=State.MaxFilesPerBlock;
            CorrectionsBox.Value=State.MaxCorrections;

        }

        string Models=State.ModelId;

        for(int Index=0;Index<State.Models.Count;Index++)
            Models+="|"+State.Models[Index].Id+State.Models[Index].IsInstalled;

        if(Models==ShownModels)
            return;

        ShownModels=Models;
        ModelList.Children.Clear();

        for(int Index=0;Index<State.Models.Count;Index++)
        {

            LinkModel Model=State.Models[Index];
            Button Choose=new Button
            {

                Content=Model.Name+(Model.Id==State.ModelId?" (utilisé)":Model.IsInstalled?"":" (absent)"),
                IsEnabled=Model.IsInstalled,
                HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch

            };
            Choose.Classes.Add(Model.Id==State.ModelId?"accent":"Plain");
            Choose.Click+=async (Sender,Event)=>await SetSentAsync(LinkCommand.MODEL,("id",Model.Id));
            ModelList.Children.Add(Choose);

        }

    }
    // Shows the settings of the computer.

    private async Task SetPartsShownAsync()
    {

        PartsButton.IsEnabled=false;
        LinkReply? Reply=await GetReplyAsync(LinkCommand.PARTS);
        PartsButton.IsEnabled=true;

        if(Reply?.Parts is null)
            return;

        PartList.Children.Clear();

        for(int Index=0;Index<Reply.Parts.Count;Index++)
        {

            LinkPart Part=Reply.Parts[Index];
            StackPanel Row=new StackPanel { Spacing=6 };
            Row.Children.Add(new TextBlock { Text=(Part.IsReady?"Prêt : ":"Manque : ")+Part.Name,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap });
            TextBlock Detail=new TextBlock { Text=Part.Detail };
            Detail.Classes.Add("Hint");
            Row.Children.Add(Detail);

            if(Part.InstallId!="")
            {

                Button Install=new Button { Content="Installer ("+Part.SizeText+")",HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch };
                Install.Classes.Add("Plain");
                string Question="Télécharger "+Part.Name+" ("+Part.SizeText+") sur le PC ? Internet s'y ouvre pour 1 heure au plus.";
                Install.Click+=(Sender,Event)=>SetConfirmed(Question,()=>SetSentAsync(LinkCommand.INSTALL,("id",Part.InstallId)));
                Row.Children.Add(Install);

            }

            PartList.Children.Add(Row);

        }

    }
    // Checks the installation of the computer.

}
