// Conversation: mode, input box and requests in progress.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using ScipIA.Api;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;
using ScipIA.Core.Permissions;
using ScipIA.Link;

namespace ScipIA.User.Desktop.Views;

public partial class ConversationView : UserControl,IBatchApprover
{

    private ScipiaSession? Session;
    private CancellationTokenSource? Current;
    private readonly List<LinkMessage> Records=new List<LinkMessage>();
    private Action<LinkCommand>? QuestionAnswer;

    public long RecordCount { get; private set; }
    public LinkQuestion? Question { get; private set; }
    public bool IsBusy=>Current is not null;

    public event Action<bool>? BusyChanged;
    public event Action? SettingsAsked;
    public event Action? ModelChanged;
    public event Action<ProjectState>? ProjectChanged;
    public event Action<string>? ProgressReceived;

    public ConversationView()
    {

        InitializeComponent();

        TalkMode.IsCheckedChanged+=(Sender,Event)=>SetModeShown();
        DesignMode.IsCheckedChanged+=(Sender,Event)=>SetModeShown();
        BuildMode.IsCheckedChanged+=(Sender,Event)=>SetModeShown();
        ChangeMode.IsCheckedChanged+=(Sender,Event)=>SetModeShown();
        TopicBox.SelectionChanged+=(Sender,Event)=>SetTopicChosen();
        LanguageBox.SelectionChanged+=(Sender,Event)=>SetKindAllowed();
        SendButton.Click+=async (Sender,Event)=>await SetRequestSentAsync();
        StopButton.Click+=(Sender,Event)=>SetStopped();

        // Tunnel: the key is read before the text box turns it into a new line
        InputBox.AddHandler(KeyDownEvent,SetKeyPressed,RoutingStrategies.Tunnel);
        SetModeShown();
        SetWelcome();

    }
    // Prepares the controls.

    public void SetSession(ScipiaSession Session)
    {

        this.Session=Session;

    }
    // Gives the session to the view.

    private void SetModeShown()
    {

        bool IsTalking=TalkMode.IsChecked==true;
        bool IsChanging=ChangeMode.IsChecked==true;
        ProjectFields.IsVisible=!IsTalking&&!IsChanging;
        ChangeBox.IsVisible=IsChanging;
        TopicBox.IsVisible=IsTalking;
        ModeText.Text=IsChanging
            ?"Modifie un projet terminé : un bouton, une couleur, une fonction. Tu pourras annuler."
            :IsTalking
            ?"Répond sans toucher aux fichiers, en connaissant le projet choisi. Entrée pour envoyer, Maj+Entrée pour aller à la ligne."
            :DesignMode.IsChecked==true
            ?"Propose un plan en blocs et te laisse le valider. Rien n'est écrit."
            :"Prépare le plan, puis te demande un accord avant chaque bloc.";

    }
    // Explains the selected mode.

    private void SetKindAllowed()
    {

        // Windows are only made in C#
        bool IsCSharp=LanguageBox.SelectedIndex==0;
        KindBox.IsEnabled=IsCSharp;

        if(!IsCSharp)
            KindBox.SelectedIndex=1;

    }
    // Keeps the kind of application possible for the language.

    private async void SetKeyPressed(object? Sender,KeyEventArgs Event)
    {

        if(Event.Key!=Key.Enter||Event.KeyModifiers.HasFlag(KeyModifiers.Shift))
            return;

        Event.Handled=true;
        await SetRequestSentAsync();

    }
    // Sends the request with Enter.

    //[Section Requests]

    private async Task SetRequestSentAsync()
    {

        string Text=(InputBox.Text??"").Trim();

        if(Text==""||Current is not null||Session is null)
            return;

        InputBox.Text="";
        string? Changed=(ChangeBox.SelectedItem as ComboBoxItem)?.Tag as string;

        if(ChangeMode.IsChecked==true&&Changed is null)
        {

            SetNotice("Choisis d'abord le projet à retoucher.");
            InputBox.Text=Text;
            return;

        }

        bool IsDone=ChangeMode.IsChecked==true
            ?await SetChangeDoneAsync(Changed!,Text)
            :await SetRequestDoneAsync(Text,TalkMode.IsChecked==true,BuildMode.IsChecked==true,(NameBox.Text??"").Trim(),
                LanguageBox.SelectedIndex==1?ProjectLanguage.C:ProjectLanguage.CSharp,KindBox.SelectedIndex==0);

        // A failed request comes back in the box, so nothing has to be typed again
        if(!IsDone&&string.IsNullOrEmpty(InputBox.Text))
            InputBox.Text=Text;

    }
    // Sends what is typed in the window.

    private async Task<bool> SetRequestDoneAsync(string Text,bool IsTalking,bool IsBuilding,string Title,ProjectLanguage Language,bool HasWindow)
    {

        if(Session!.Model is null)
        {

            SetNotice("Installe d'abord un modèle. La liste est dans Paramètres.");
            return false;

        }

        SetUserMessage(Text);

        return await SetWorkDoneAsync(Cancellation=>IsTalking?SetReplyAsync(Text,Cancellation):SetProjectPlannedAsync(Text,IsBuilding,Title,Language,HasWindow,Cancellation));

    }
    // Sends the text to the conversation or to the planner.

    private async Task<bool> SetWorkDoneAsync(Func<CancellationToken,Task> Work)
    {

        using CancellationTokenSource Source=new CancellationTokenSource();
        Current=Source;
        SendButton.IsVisible=false;
        StopButton.IsVisible=true;
        BusyChanged?.Invoke(true);

        try
        {

            await Work(Source.Token);

            return true;

        }
        catch(OperationCanceledException)
        {

            SetNotice("Arrêté. Un projet commencé se reprend depuis la liste.");

        }
        catch(Exception Error)
        {

            SetNotice("Erreur : "+Error.Message);

        }
        finally
        {

            Current=null;
            SendButton.IsVisible=true;
            StopButton.IsVisible=false;
            BusyChanged?.Invoke(false);

        }

        return false;

    }
    // Runs one task at a time and reports its problems. Returns true on success.

    public void SetStopped()
    {

        Current?.Cancel();

    }
    // Stops the current task.

    private async Task SetReplyAsync(string Text,CancellationToken Cancellation)
    {

        SelectableTextBlock Live=new SelectableTextBlock { Text="ScipIA réfléchit...",TextWrapping=TextWrapping.Wrap };
        StringBuilder Received=new StringBuilder();
        bool IsDrawingAsked=false;
        string Topic=Session!.GetTopic(Text,GetTopic());
        SetTopic(Topic);

        Messages.Children.Add(Live);
        SetScrolledToEnd();

        void SetReceived(string Piece)
        {

            lock(Received)
            {

                Received.Append(Piece);

                // One drawing shows every piece received meanwhile, so a long answer stays light
                if(IsDrawingAsked)
                    return;

                IsDrawingAsked=true;

            }

            Dispatcher.UIThread.Post(SetReceivedShown,DispatcherPriority.Background);

        }
        // Keeps a piece of the answer, from the thread of the engine.

        void SetReceivedShown()
        {

            lock(Received)
            {

                Live.Text=Received.ToString();
                IsDrawingAsked=false;

            }

            SetScrolledToEnd();

        }
        // Draws what has been received so far.

        void SetAnswerShown(ChatResult Answer)
        {

            Messages.Children.Remove(Live);
            Messages.Children.Add(GetAnswerView(Answer.Content));
            SetRecord("answer",Answer.Content);

            if(Answer.IsTruncated)
                SetNotice("Réponse coupée : la limite du modèle est atteinte.");

            SetChangeOffered(Topic);
            SetScrolledToEnd();

        }
        // Formats the finished answer, before the memory is updated.

        try
        {

            await Session!.GetReplyAsync(Text,SetReceived,Cancellation,Topic,SetAnswerShown);

        }
        catch
        {

            Messages.Children.Remove(Live);
            throw;

        }

    }
    // Shows the answer while it is written, then formats its code.

}
