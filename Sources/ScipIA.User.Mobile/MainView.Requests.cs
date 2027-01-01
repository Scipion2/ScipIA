// Part of the phone interface that sends the requests, the answers and the commands.

using System;
using System.IO;
using System.Threading.Tasks;
using ScipIA.Link;

namespace ScipIA.User.Mobile;

public partial class MainView
{

    private static readonly TimeSpan NOTICE_DURATION=TimeSpan.FromSeconds(6);
    private Func<Task>? Confirmed;
    private bool IsAnswering;

    private void SetNotice(string Text)
    {

        Confirmed=null;
        NoticeText.Text=Text;
        ConfirmButtons.IsVisible=false;
        NoticePanel.IsVisible=true;
        NoticeEnd=DateTime.UtcNow+NOTICE_DURATION;

    }
    // Shows a short answer.

    private void SetConfirmed(string Question,Func<Task> Work)
    {

        Confirmed=Work;
        NoticeText.Text=Question;
        ConfirmButtons.IsVisible=true;
        NoticePanel.IsVisible=true;
        NoticeEnd=DateTime.MaxValue;

    }
    // Asks before an action that matters.

    private async Task SetConfirmClickedAsync()
    {

        Func<Task>? Work=Confirmed;
        SetNoticeClosed();

        if(Work is not null)
            await Work();

    }
    // Runs the confirmed action.

    private void SetNoticeClosed()
    {

        Confirmed=null;
        NoticePanel.IsVisible=false;

    }
    // Hides the answer.

    private async Task<LinkReply?> GetReplyAsync(string Name,params (string Key,string Value)[] Values)
    {

        try
        {

            LinkClient Client=PhoneLink.Client??throw new IOException("La liaison est fermée sur ce téléphone.");

            return await Task.Run(()=>Client.GetReplyAsync(Name,Values));

        }
        catch(Exception Error) when(Error is IOException or InvalidOperationException)
        {

            SetNotice(Error.Message);

            return null;

        }

    }
    // Sends a command, shows the reason when it fails.

    private async Task<bool> SetSentAsync(string Name,params (string Key,string Value)[] Values)
    {

        LinkReply? Reply=await GetReplyAsync(Name,Values);

        if(Reply is not null)
            SetNotice(Reply.Text);

        return Reply is not null;

    }
    // Sends a command and shows the answer.

    private async Task SetAnsweredAsync(bool IsAccepted,string Choice)
    {

        LinkQuestion? Question=PhoneLink.Client?.State?.Question;

        if(Question is null||IsAnswering)
            return;

        IsAnswering=true;
        AcceptButton.IsEnabled=false;
        RefuseButton.IsEnabled=false;
        ChoiceList.IsEnabled=false;

        // Hidden at once after a success, the next state would come one second later
        if(await SetSentAsync(LinkCommand.ANSWER,("id",Question.Id.ToString()),("accepted",IsAccepted?"1":"0"),("choice",Choice),("wish",(WishBox.Text??"").Trim())))
            AnsweredQuestion=Question.Id;

        IsAnswering=false;
        AcceptButton.IsEnabled=true;
        RefuseButton.IsEnabled=true;
        ChoiceList.IsEnabled=true;
        SetRefreshed();

    }
    // Accepts or refuses the question of the computer.

    private async Task SetRequestSentAsync()
    {

        string Text=(RequestBox.Text??"").Trim();

        if(Text=="")
            return;

        SendButton.IsEnabled=false;
        string Mode=ChangeMode.IsChecked==true?"change":TalkMode.IsChecked==true?"talk":DesignMode.IsChecked==true?"design":"build";

        if(await SetSentAsync(LinkCommand.SEND,("text",Text),("mode",Mode),
                ("title",Mode=="change"?(ChangeBox.SelectedItem as string)??"":TitleBox.Text??""),("language",LanguageBox.SelectedIndex==1?"C":"C#"),
                ("kind",KindBox.SelectedIndex==0?"window":"console"),("topic",GetTopic())))
            RequestBox.Text="";

        SendButton.IsEnabled=true;

    }
    // Sends a request, kept in the box when it fails.

    private void SetModeShown()
    {

        ProjectFields.IsVisible=TalkMode.IsChecked!=true&&ChangeMode.IsChecked!=true;
        ChangeBox.IsVisible=ChangeMode.IsChecked==true;
        TopicBox.IsVisible=TalkMode.IsChecked==true;

    }
    // Shows the fields of the selected mode.

    private void SetKindAllowed()
    {

        // Windows are only made in C#
        KindBox.IsEnabled=LanguageBox.SelectedIndex==0;

        if(!KindBox.IsEnabled)
            KindBox.SelectedIndex=1;

    }
    // Keeps the kind of application possible for the language.

    private void SetOnlineAsked(string Minutes)
    {

        SetConfirmed("Ouvrir internet sur le PC pendant "+(Minutes=="60"?"1 heure":Minutes+" minutes")+" ? Le moteur d'IA reste hors ligne.",()=>SetSentAsync(LinkCommand.ONLINE,("minutes",Minutes)));

    }
    // Asks before opening the network of the computer.

}
