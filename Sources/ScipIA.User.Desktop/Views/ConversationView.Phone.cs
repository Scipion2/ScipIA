// Part of the conversation used by the phone.

using System;
using System.Collections.Generic;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ScipIA.Api;
using ScipIA.Core.Agent;
using ScipIA.Link;

namespace ScipIA.User.Desktop.Views;

public partial class ConversationView
{

    // Copy of the conversation for the phone, without the visual part
    private const int MAX_RECORDS=60;
    private const int MAX_RECORD_LENGTH=20000;

    public void SetPhoneRequest(string Text,string Mode,string Title,string LanguageName,bool HasWindow,string? Topic)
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

        // Missing when the phone has an older version: the project chosen on the computer stays
        if(Topic is not null&&Mode=="talk")
            SetTopic(Topic);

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

}
