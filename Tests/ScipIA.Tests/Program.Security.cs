// Tests of the paths, the links and the batches.

using System;
using System.IO;
using System.Threading.Tasks;
using ScipIA.Core.Permissions;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Tests;

public static partial class Program
{

    private static Task SetDangerousPathsTestedAsync()
    {

        string[] Paths=["../Out.cs","A/../../Out.cs","/etc/Out.cs","C:\\Windows\\Out.cs","\\\\Server\\Share\\Out.cs","Demo.csproj","Directory.Build.targets","Run.cmd","Run.ps1",".git/Out.cs","A/.hidden.cs","File.cs:Stream.cs","CON.cs","nul.txt","LPT1.cs","obj/Out.cs","Out.cs ","A//Out.cs",""," ","A/B/C/D/E.cs","Name.g.cs"];

        for(int Index=0;Index<Paths.Length;Index++)
        {

            string Candidate=Paths[Index];

            // A trailing space is only trimmed, the result is then a normal path
            if(Candidate=="Out.cs ")
                SetChecked(ProjectWorkspace.GetNormalizedPath(Candidate)=="Out.cs","Espace final conserve");
            else
                SetRefused<UnauthorizedAccessException>(()=>ProjectWorkspace.GetNormalizedPath(Candidate),"Accepte : "+Candidate);

        }

        SetChecked(ProjectWorkspace.GetNormalizedPath("Block\\File.cs")=="Block/File.cs","Chemin normal refuse");
        SetRefused<ArgumentException>(()=>new ProjectWorkspace(GetPaths(),"../App"),"Nom de projet dangereux accepte");
        SetChecked(ProjectWorkspace.GetProjectName("Projet Buzzer")=="ProjetBuzzer","Espace mal converti");
        SetChecked(ProjectWorkspace.GetProjectName("l'été à la-mer 2")=="LEteALaMer2","Accents mal convertis");
        SetChecked(ProjectWorkspace.GetProjectName("PremierTest2")=="PremierTest2","Nom deja correct modifie");
        SetRefused<ArgumentException>(()=>ProjectWorkspace.GetProjectName("2048"),"Nom commencant par un chiffre accepte");
        SetRefused<ArgumentException>(()=>ProjectWorkspace.GetProjectName("con"),"Nom reserve accepte");
        SetRefused<ArgumentException>(()=>ProjectWorkspace.GetProjectName(" !? "),"Nom vide accepte");

        return Task.CompletedTask;

    }
    // Tries to leave the project folder in every known way.

    private static Task SetLinkTestedAsync()
    {

        AppPaths Paths=GetPaths();
        ProjectWorkspace Workspace=new ProjectWorkspace(Paths,"Demo");
        Batch Approved=new Batch();
        Approved.Files.Add("Link/Out.cs");
        Directory.CreateDirectory(Workspace.Folder);

        try
        {

            Directory.CreateSymbolicLink(Path.Combine(Workspace.Folder,"Link"),Paths.Logs);

        }
        catch(Exception Error) when(Error is IOException or UnauthorizedAccessException)
        {

            throw new NotSupportedException("Windows reserve la creation de liens aux administrateurs");

        }

        SetRefused<UnauthorizedAccessException>(()=>Workspace.SetText("Link/Out.cs","x",Approved),"Lien suivi");

        return Task.CompletedTask;

    }
    // Checks that a link cannot lead out of the project.

    private static Task SetBatchTestedAsync()
    {

        ProjectWorkspace Workspace=new ProjectWorkspace(GetPaths(),"Demo");
        Batch Approved=new Batch();
        Approved.Files.Add("A.cs");
        SetRefused<UnauthorizedAccessException>(()=>Workspace.SetText("B.cs","x",Approved),"Fichier hors lot accepte");
        SetChecked(!Directory.Exists(Workspace.Folder),"Dossier cree malgre le refus");

        return Task.CompletedTask;

    }
    // Checks that only approved files can be written.

    private static Task SetBackupTestedAsync()
    {

        AppPaths Paths=GetPaths();
        ProjectWorkspace Workspace=new ProjectWorkspace(Paths,"Demo");
        Batch Approved=new Batch();
        string Folder=Path.Combine(Paths.Backups,"Demo");

        Approved.Files.Add("A.cs");
        Workspace.SetText("A.cs","one",Approved);
        SetChecked(!Directory.Exists(Folder),"Copie inattendue");

        Workspace.SetText("A.cs","two",Approved);
        string[] Copies=Directory.GetFiles(Folder,"A.cs.*");
        SetChecked(Copies.Length==1&&File.ReadAllText(Copies[0])=="one"&&Workspace.GetText("A.cs")=="two","Version précédente perdue");

        // Same beginning of name: its copies must not be counted with those of A.cs
        Approved.Files.Add("A.c");
        Workspace.SetText("A.c","other",Approved);
        Workspace.SetText("A.c","last",Approved);

        for(int Index=0;Index<30;Index++)
            Workspace.SetText("A.cs","version "+Index,Approved);

        Copies=Directory.GetFiles(Folder,"A.cs.*");
        Array.Sort(Copies,StringComparer.Ordinal);
        SetChecked(Copies.Length==ProjectWorkspace.MAX_BACKUPS,"Nombre de copies inattendu : "+Copies.Length);
        SetChecked(File.ReadAllText(Copies[0])=="version 9"&&File.ReadAllText(Copies[Copies.Length-1])=="version 28","Mauvaises copies supprimées");
        SetChecked(Directory.GetFiles(Folder,"A.c.*").Length==1,"Copie d'un autre fichier supprimée");

        return Task.CompletedTask;

    }
    // Checks that the previous versions of an overwritten file are kept, up to the limit.

}
