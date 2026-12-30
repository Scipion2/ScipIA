// Conversation: messages, project plans, approval of batches and input box.
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ScipIA.Api;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;
using ScipIA.Core.Permissions;
using ScipIA.Core.Planning;
using ScipIA.Core.Platform;
using ScipIA.Link;
using ScipIA.User.Shared;

namespace ScipIA.User.Desktop.Views;

public partial class ConversationView : UserControl,IBatchApprover
{

    private ScipiaSession? Session;
    private CancellationTokenSource? Current;

    // Copy of the conversation for the phone, without the visual part
    private const int MAX_RECORDS=60;
    private const int MAX_RECORD_LENGTH=20000;
    private readonly List<LinkMessage> Records=new List<LinkMessage>();
    private Action<LinkCommand>? QuestionAnswer;
    private long QuestionCount;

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

    // Project selected for a change
    private string? ChangedName;

    private void SetModeShown()
    {

        bool IsTalking=TalkMode.IsChecked==true;
        bool IsChanging=ChangeMode.IsChecked==true;
        ProjectFields.IsVisible=!IsTalking&&!IsChanging;
        ChangeBox.IsVisible=IsChanging;
        ModeText.Text=IsChanging?"Modifie un projet terminé : un bouton, une couleur, une fonction. Tu pourras annuler.":IsTalking?"Répond sans toucher aux fichiers. Entrée pour envoyer, Maj+Entrée pour aller à la ligne.":DesignMode.IsChecked==true?"Propose un plan en blocs et te laisse le valider. Rien n'est écrit.":"Prépare le plan, puis te demande un accord avant chaque bloc.";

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

        bool IsDone=ChangeMode.IsChecked==true?await SetChangeDoneAsync(Changed!,Text):await SetRequestDoneAsync(Text,TalkMode.IsChecked==true,BuildMode.IsChecked==true,(NameBox.Text??"").Trim(),LanguageBox.SelectedIndex==1?ProjectLanguage.C:ProjectLanguage.CSharp,KindBox.SelectedIndex==0);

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

        try
        {

            ChatResult Answer=await Session!.GetReplyAsync(Text,SetReceived,Cancellation);

            Messages.Children.Remove(Live);
            Messages.Children.Add(GetAnswerView(Answer.Content));
            SetRecord("answer",Answer.Content);

            if(Answer.IsTruncated)
                SetNotice("Réponse coupée : la limite du modèle est atteinte.");

            SetScrolledToEnd();

        }
        catch
        {

            Messages.Children.Remove(Live);
            throw;

        }

    }
    // Shows the answer while it is written, then formats its code.

    //[Section Projects]

    private async Task SetProjectPlannedAsync(string Text,bool IsBuilding,string Title,ProjectLanguage Language,bool HasWindow,CancellationToken Cancellation)
    {

        string Name=Session!.GetProjectName(Title);
        await SetStrongerOfferedAsync(Cancellation);

        if(Name!=Title)
            SetNotice("Le projet s'appellera "+Name+" : ce nom sert aussi de dossier et dans le code.");

        SetProgress("Préparation du plan de "+Name);
        SetNotice("Préparation du plan. Tu peux suivre l'avancement en haut de la fenêtre.");
        ProjectState State=await Session.GetNewProjectAsync(Name,Language,HasWindow,Text,Cancellation);
        SetPlan(State);

        if(HasWindow)
            State.Style=await GetStyleChosenAsync(State,"",Cancellation);

        if(!IsBuilding&&!await IsAcceptedAsync("Ce plan te convient ?","Chaque bloc demandera encore ton accord avant d'écrire.","","Générer ce projet","Pas maintenant",Cancellation))
        {

            Session.Activity.SetState(ActivityState.Stopped,"Plan de "+Name+" non généré");
            return;

        }

        await SetProjectBuiltAsync(State,Cancellation);

    }
    // Plans a project, then builds it once accepted.

    private async Task SetStrongerOfferedAsync(CancellationToken Cancellation)
    {

        ModelProfile? Stronger=Session!.GetProjectModel();

        if(Stronger is not null&&await IsAcceptedAsync("Changer de modèle ?","Pour du code, "+Stronger.DisplayName+" est le modèle conseillé.","","Utiliser "+Stronger.DisplayName,"Garder "+Session.Model!.DisplayName,Cancellation))
        {

            await Session.SetModelAsync(Stronger.Id,Cancellation);
            ModelChanged?.Invoke();

        }

    }
    // Offers the model advised for code when another one is in use.

    //[Section Changes]

    public void SetProjects(List<ProjectState> States)
    {

        // The project leaves the list while it is being changed, then comes back selected
        ChangedName=(ChangeBox.SelectedItem as ComboBoxItem)?.Tag as string??ChangedName;
        ChangeBox.Items.Clear();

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
            LinkChoice Choice=new LinkChoice { Name=Style.Name,Description=Style.Description,Background=Style.Background,Surface=Style.Surface,Text=Style.Text,MutedText=Style.MutedText,Accent=Style.Accent,AccentText=Style.AccentText,Rounding=Style.Rounding };
            Button Use=new Button { Content="Choisir "+Style.Name,HorizontalAlignment=HorizontalAlignment.Stretch };
            Use.Classes.Add("accent");
            Use.Click+=(Sender,Event)=>Answer.TrySetResult((Chosen,""));
            StackPanel Column=new StackPanel { Spacing=8,Width=250 };
            Column.Children.Add(StylePreview.GetView(Choice));
            Column.Children.Add(Use);
            List.Children.Add(Column);
            Choices.Add(Choice);

        }

        TextBox WishBox=new TextBox { Name="WishBox",PlaceholderText="Le style que tu imagines, par exemple : rétro, néon sur fond noir",MinHeight=42,CornerRadius=new CornerRadius(8),VerticalContentAlignment=VerticalAlignment.Center };
        Button More=new Button { Content="Proposer d'autres styles",HorizontalAlignment=HorizontalAlignment.Left };
        More.Classes.Add("Plain");
        More.Click+=(Sender,Event)=>Answer.TrySetResult((-1,(WishBox.Text??"").Trim()));

        StackPanel Actions=new StackPanel { Spacing=12 };
        Actions.Children.Add(List);
        Actions.Children.Add(WishBox);
        Actions.Children.Add(More);

        (int Index,string Wish) Result=await GetAnswerAsync("Quel style pour "+Name+" ?","Il fixe les couleurs et les formes de toute l'application.","",Actions,Choices[0].Name,"Proposer d'autres styles",Choices,Command=>Answer.TrySetResult(Command.GetValue("accepted")!="1"?(-1,Command.GetValue("wish")):(int.TryParse(Command.GetValue("choice"),out int Chosen)&&Chosen>=0&&Chosen<Styles.Count?Chosen:0,"")),Answer,Cancellation);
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

        // Runs away from the interface thread, so the window never freezes
        await Task.Run(Work,Cancellation);
        ProjectChanged?.Invoke(State);
        SetNotice(State.Status==BuildStatus.Completed?State.Name+" est terminé : tous les blocs compilent. Relis le code, puis lance-le depuis le panneau du projet.":State.Name+" est arrêté. "+State.Report);

    }
    // Builds or resumes a project in the background.

    //[Section Launch]

    public async Task SetProjectLaunchedAsync(ProjectState State)
    {

        string? ProgramPath=Session!.GetProgramPath(State);

        if(Current is not null||ProgramPath is null)
            return;

        bool IsAccepted=false;
        await SetWorkDoneAsync(async Cancellation=>IsAccepted=await IsAcceptedAsync("Lancer "+State.Name+" ?","Relis d'abord son code. Ce programme aura les mêmes droits que toi sur le PC, pas seulement dans le dossier de ScipIA.",ProgramPath,"Lancer","Annuler",Cancellation));

        if(IsAccepted)
            await SetRunWatchedAsync(State);

    }
    // Asks before each launch, then follows the program.

    private async Task SetRunWatchedAsync(ProjectState State)
    {

        string Report;

        try
        {

            SetNotice(State.Name+" est ouvert sur le PC.");
            Report=await Task.Run(()=>Session!.SetProgramRunAsync(State));

        }
        catch(Exception Error)
        {

            SetNotice("Lancement impossible : "+Error.Message);
            return;

        }

        if(Report=="")
        {

            SetNotice(State.Name+" est fermé.");
            return;

        }

        SetNotice(State.Name+" s'est arrêté sur une erreur : "+Report.Split('\n')[0].Trim());

        // Another work may have started while the program was open
        if(Current is not null)
            return;

        await SetWorkDoneAsync(async Cancellation=>
        {

            if(await IsAcceptedAsync("Corriger "+State.Name+" ?","Le modèle relira le fichier en cause, puis ScipIA compilera à nouveau. La version actuelle est sauvegardée.",Report.Length>600?Report.Substring(0,600)+"...":Report,"Corriger","Laisser ainsi",Cancellation))
                await SetAgentWorkedAsync(State,()=>Session!.SetProjectRepairedAsync(State,Report,this,GetProgressSender(State),Cancellation),Cancellation);

        });

    }
    // Waits for the end of the program, and offers to correct an error.

    private void SetProgress(string Text)
    {

        ProgressReceived?.Invoke(Text);

    }
    // Sends one step to the journal.

    public void SetProjectOpened(ProjectState State)
    {

        if(State.Status==BuildStatus.Completed||Current is not null)
            return;

        Button Resume=new Button { Content="Reprendre",HorizontalAlignment=HorizontalAlignment.Left };
        Resume.Classes.Add("accent");
        Border Card=GetCard(State.Name+" n'est pas terminé",State.Report==""?"Le travail reprend au dernier fichier enregistré.":State.Report,"",Resume);

        Resume.Click+=async (Sender,Event)=>
        {

            if(Current is not null)
                return;

            Messages.Children.Remove(Card);

            if(Session?.Model is null)
                SetNotice("Installe d'abord un modèle. La liste est dans Paramètres.");
            else
                await SetWorkDoneAsync(Cancellation=>SetProjectBuiltAsync(State,Cancellation));

        };

        Messages.Children.Add(Card);
        SetScrolledToEnd();

    }
    // Offers to resume an unfinished project.

    //[Section Approval]

    public Task<bool> IsApprovedAsync(Batch Request,CancellationToken Cancellation)
    {

        StringBuilder Detail=new StringBuilder(Request.Folder);

        for(int Index=0;Index<Request.Files.Count;Index++)
            Detail.Append("\n  Écrire   ").Append(Request.Files[Index]);

        for(int Index=0;Index<Request.Commands.Count;Index++)
            Detail.Append("\n  Lancer   ").Append(Request.Commands[Index]);

        return Dispatcher.UIThread.InvokeAsync(()=>IsAcceptedAsync(Request.Title,"Les corrections de ces fichiers sont comprises dans l'accord.",Detail.ToString(),"Autoriser ce lot","Refuser",Cancellation));

    }
    // Shows the whole batch and waits for the click of the user.

    public Task<bool> IsModelChangeApprovedAsync(ModelProfile Stronger,string Reason,CancellationToken Cancellation)
    {

        return Dispatcher.UIThread.InvokeAsync(()=>IsAcceptedAsync("Passer à "+Stronger.DisplayName+" ?",Reason+" Ce modèle est meilleur en code, mais beaucoup plus lent. Il ne servira que pour ce bloc.","","Utiliser "+Stronger.DisplayName,"Continuer sans",Cancellation));

    }
    // Asks before using a stronger model on a stuck block.

    private async Task<bool> IsAcceptedAsync(string Title,string Text,string Detail,string AcceptText,string RefuseText,CancellationToken Cancellation)
    {

        TaskCompletionSource<bool> Answer=new TaskCompletionSource<bool>();
        Button Accept=new Button { Content=AcceptText };
        Button Refuse=new Button { Content=RefuseText };
        Accept.Classes.Add("accent");
        Refuse.Classes.Add("Plain");
        Accept.Click+=(Sender,Event)=>Answer.TrySetResult(true);
        Refuse.Click+=(Sender,Event)=>Answer.TrySetResult(false);

        StackPanel Buttons=new StackPanel { Orientation=Orientation.Horizontal,Spacing=10 };
        Buttons.Children.Add(Accept);
        Buttons.Children.Add(Refuse);
        bool IsAccepted=await GetAnswerAsync(Title,Text,Detail,Buttons,AcceptText,RefuseText,null,Command=>Answer.TrySetResult(Command.GetValue("accepted")=="1"),Answer,Cancellation);
        SetNotice((IsAccepted?"Accepté : ":"Refusé : ")+Title);

        return IsAccepted;

    }
    // Shows a question answered by yes or no.

    private async Task<TAnswer> GetAnswerAsync<TAnswer>(string Title,string Text,string Detail,Control Actions,string AcceptText,string RefuseText,List<LinkChoice>? Choices,Action<LinkCommand> PhoneAnswer,TaskCompletionSource<TAnswer> Answer,CancellationToken Cancellation)
    {

        Border Card=GetCard(Title,Text,Detail,Actions);
        Messages.Children.Add(Card);
        QuestionAnswer=PhoneAnswer;
        Question=new LinkQuestion { Id=++QuestionCount,Title=Title,Text=Text,Detail=Detail,AcceptText=AcceptText,RefuseText=RefuseText,Choices=Choices };
        SetScrolledToEnd();

        using CancellationTokenRegistration Registration=Cancellation.Register(()=>Answer.TrySetCanceled(Cancellation));

        try
        {

            return await Answer.Task;

        }
        finally
        {

            Question=null;
            QuestionAnswer=null;
            Messages.Children.Remove(Card);

        }

    }
    // Shows a question card and returns the choice.

    //[Section Phone]

    public void SetPhoneRequest(string Text,string Mode,string Title,string LanguageName,bool HasWindow)
    {

        if(Text.Trim()=="")
            throw new ArgumentException("La demande est vide.");

        if(Mode=="change")
        {

            if(Session!.GetProject(Title)?.Status!=BuildStatus.Completed)
                throw new InvalidOperationException("Choisis un projet terminé.");

            if(Session.Model is null)
                throw new InvalidOperationException("Aucun modèle n'est choisi.");

            _=SetChangeDoneAsync(Title,Text.Trim());
            return;

        }

        // Checked before anything starts, so the phone shows the reason at once
        if(Mode!="talk")
            Session!.GetProjectName(Title.Trim());

        if(Session!.Model is null)
            throw new InvalidOperationException("Aucun modèle n'est choisi.");

        _=SetRequestDoneAsync(Text.Trim(),Mode=="talk",Mode=="build",Title.Trim(),LanguageName=="C"?ProjectLanguage.C:ProjectLanguage.CSharp,HasWindow&&LanguageName!="C");

    }
    // Starts a request written on the phone.

    public void SetPhoneAnswer(long Id,LinkCommand Command)
    {

        // The number avoids answering the next question by mistake
        if(Question?.Id!=Id||QuestionAnswer is null)
            throw new InvalidOperationException("Cette question a déjà une réponse.");

        SetNotice("Réponse reçue du téléphone.");
        QuestionAnswer(Command);

    }
    // Answers the question on the screen, as a click would.

    public void SetPhoneResume(ProjectState State)
    {

        if(State.Status==BuildStatus.Completed)
            throw new InvalidOperationException(State.Name+" est déjà terminé.");

        if(Session!.Model is null)
            throw new InvalidOperationException("Aucun modèle n'est choisi.");

        SetNotice("Reprise de "+State.Name+" demandée depuis le téléphone.");
        _=SetWorkDoneAsync(Cancellation=>SetProjectBuiltAsync(State,Cancellation));

    }
    // Resumes a project chosen on the phone.

    public List<LinkMessage> GetRecords()
    {

        return new List<LinkMessage>(Records);

    }
    // Returns the recent conversation.

    private void SetRecord(string Kind,string Text)
    {

        Records.Add(new LinkMessage { Kind=Kind,Text=Text.Length>MAX_RECORD_LENGTH?Text.Substring(0,MAX_RECORD_LENGTH)+"\n[...]":Text,Time=DateTime.Now.ToString("HH:mm") });
        RecordCount++;

        if(Records.Count>MAX_RECORDS)
            Records.RemoveAt(0);

    }
    // Keeps a copy of a message for the phone.

    //[Section Messages]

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
        Messages.Children.Add(new Border { Background=GetBrush("Ivory"),CornerRadius=new CornerRadius(8),Padding=new Thickness(16,12),Margin=new Thickness(60,0,0,0),HorizontalAlignment=HorizontalAlignment.Right,Child=Message });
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
        SetNotice("Aucun modèle n'est installé.\nCarte graphique : "+Computer.GetCardText()+".\nMémoire : "+Computer.GetMemoryText()+".\n"+(Advices.Count==0?"Ce PC n'a pas assez de mémoire pour faire tourner un modèle.":"Modèle conseillé pour ce PC : "+Advices[0].Offer.DisplayName+", "+SettingsView.GetSizeText(Advices[0].Offer.Source.Size)+" à télécharger."));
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

    }
    // Starts a new conversation.

    private void SetScrolledToEnd()
    {

        Dispatcher.UIThread.Post(Scroller.ScrollToEnd,DispatcherPriority.Background);

    }
    // Keeps the last message visible.

}
