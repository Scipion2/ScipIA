// Part of the conversation that asks the user and waits for the answer.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using ScipIA.Core.Engine;
using ScipIA.Core.Permissions;
using ScipIA.Link;

namespace ScipIA.User.Desktop.Views;

public partial class ConversationView
{

    private long QuestionCount;

    public Task<bool> IsApprovedAsync(Batch Request,CancellationToken Cancellation)
    {

        StringBuilder Detail=new StringBuilder(Request.Folder);

        for(int Index=0;Index<Request.Files.Count;Index++)
            Detail.Append("\n  Écrire   ").Append(Request.Files[Index]);

        for(int Index=0;Index<Request.Commands.Count;Index++)
            Detail.Append("\n  Lancer   ").Append(Request.Commands[Index]);

        return Dispatcher.UIThread.InvokeAsync(()=>IsAcceptedAsync(Request.Title,"Les corrections de ces fichiers sont comprises dans l'accord.",
            Detail.ToString(),"Autoriser ce lot","Refuser",Cancellation));

    }
    // Shows the whole batch and waits for the click of the user.

    public Task<bool> IsModelChangeApprovedAsync(ModelProfile Stronger,string Reason,CancellationToken Cancellation)
    {

        return Dispatcher.UIThread.InvokeAsync(()=>IsAcceptedAsync("Passer à "+Stronger.DisplayName+" ?",
            Reason+" Ce modèle est meilleur en code, mais beaucoup plus lent. Il ne servira que pour ce bloc.","","Utiliser "+Stronger.DisplayName,
            "Continuer sans",Cancellation));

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

}
