// Runs every ScipIA test without any external package, so it works offline.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Planning;
using ScipIA.Core.Storage;

namespace ScipIA.Tests;

public static partial class Program
{

    private static readonly string TestRoot=Path.Combine(Path.GetTempPath(),"ScipIA_Tests_"+Guid.NewGuid().ToString("N"));
    private static int RootCount;

    private const string PLAN="{\"Summary\":\"Greeter\",\"Blocks\":[{\"Name\":\"Greeting\",\"Purpose\":\"Text\",\"DependsOn\":[],\"Files\":[{\"Path\":\"Greeting/Greeter.cs\",\"Purpose\":\"Greeter.GetText\"}]},{\"Name\":\"Main\",\"Purpose\":\"Entry\",\"DependsOn\":[\"Greeting\"],\"Files\":[{\"Path\":\"Program.cs\",\"Purpose\":\"Entry point\"}]}]}";
    internal const string GREETER="```csharp\nusing System;\n\nnamespace Demo;\n\npublic static class Greeter\n{\n\n    public static string GetText()\n    {\n\n        return \"Bonjour\";\n\n    }\n\n}\n```";
    internal const string ENTRY="```csharp\nusing System;\nusing Demo;\n\nConsole.WriteLine(Greeter.GetText());\n```";
    private const string BROKEN="```csharp\nusing System;\n\nConsole.WriteLine(Missing.GetText());\n```";

    public static async Task<int> Main()
    {

        List<(string Name,Func<Task> Test)> Tests=new List<(string Name,Func<Task> Test)>();
        Tests.Add(("Chemins dangereux refuses",SetDangerousPathsTestedAsync));
        Tests.Add(("Lien symbolique refuse",SetLinkTestedAsync));
        Tests.Add(("Ecriture hors lot refusee",SetBatchTestedAsync));
        Tests.Add(("Sauvegarde avant remplacement",SetBackupTestedAsync));
        Tests.Add(("Plans invalides detectes",SetPlansTestedAsync));
        Tests.Add(("Plan corrige apres refus",SetPlanRetryTestedAsync));
        Tests.Add(("Lecture du code rendu",SetCodeReaderTestedAsync));
        Tests.Add(("Contrats sans le corps des fonctions",SetContractTestedAsync));
        Tests.Add(("Mode en ligne limite dans le temps",SetGateTestedAsync));
        Tests.Add(("Installation : seuls les sites officiels",SetOfficialTestedAsync));
        Tests.Add(("Installation : reprise et empreinte",SetDownloadTestedAsync));
        Tests.Add(("Installation : fichier modifie refuse",SetTamperedTestedAsync));
        Tests.Add(("Installation : refusee hors ligne",SetOfflineDownloadTestedAsync));
        Tests.Add(("Installation : archives du moteur",SetEngineFilesTestedAsync));
        Tests.Add(("Moteur distant refuse",SetRemoteEngineTestedAsync));
        Tests.Add(("Lecture du flux du moteur",SetStreamTestedAsync));
        Tests.Add(("Reflexion separee du texte et comptee",SetThoughtTestedAsync));
        Tests.Add(("Etat visible : travail, attente, silence, fin",SetActivityTestedAsync));
        Tests.Add(("Moteur en panne relance",SetEngineFailureTestedAsync));
        Tests.Add(("Carte graphique qui refuse : seconde tentative prudente",SetCardRefusalTestedAsync));
        Tests.Add(("Bloc coince : modele puissant sur accord",SetEscalationTestedAsync));
        Tests.Add(("Bloc coince : refus respecte",SetEscalationRefusedTestedAsync));
        Tests.Add(("Ancien catalogue toujours lisible",SetOldCatalogTestedAsync));
        Tests.Add(("Flux coupe detecte",SetCutStreamTestedAsync));
        Tests.Add(("Changement de modele, conversation gardee",SetModelSwitchTestedAsync));
        Tests.Add(("Historique limite a la memoire du modele",SetHistoryTestedAsync));
        Tests.Add(("Memoire : projet connu, gardee apres fermeture",MemoryTests.SetProjectTestedAsync));
        Tests.Add(("Memoire : resume des anciens echanges, rien de perdu",MemoryTests.SetCondensedTestedAsync));
        Tests.Add(("Memoire : projet reconnu dans la phrase",MemoryTests.SetTopicTestedAsync));
        Tests.Add(("Reglages conserves",SetSettingsTestedAsync));
        Tests.Add(("Projet C# complet en deux blocs",SetCSharpProjectTestedAsync));
        Tests.Add(("Correction apres erreur",SetCorrectionTestedAsync));
        Tests.Add(("Lot refuse, rien n'est ecrit",SetRefusalTestedAsync));
        Tests.Add(("Reprise apres coupure",SetResumeTestedAsync));
        Tests.Add(("Arret propre sur erreur repetee",SetBlockedTestedAsync));
        Tests.Add(("Reponse coupee redemandee",SetTruncatedTestedAsync));
        Tests.Add(("Mise en forme : regles appliquees, sens du code garde",ChangeTests.SetTidyTestedAsync));
        Tests.Add(("Relecture : code conforme garde seulement s'il compile",ChangeTests.SetReviewTestedAsync));
        Tests.Add(("Noms inconnus : using ajoute, aide donnee",NameTests.SetNamesTestedAsync));
        Tests.Add(("Using oublie : aucun appel au modele",NameTests.SetUsingProjectTestedAsync));
        Tests.Add(("Fichier occupe un instant : le projet continue",NameTests.SetSharedFileTestedAsync));
        Tests.Add(("Retouche : faite, annulee, refusee, ratee, coupee",ChangeTests.SetChangeTestedAsync));
        Tests.Add(("Retouche : reponses dangereuses refusees",ChangeTests.SetChangePlanTestedAsync));
        Tests.Add(("Mise a jour : signature et numeros",UpdateTests.SetSignatureTestedAsync));
        Tests.Add(("Mise a jour : recherche et telechargement",UpdateTests.SetReleaseTestedAsync));
        Tests.Add(("Materiel : lecture de ce PC",HardwareTests.SetReadingTestedAsync));
        Tests.Add(("Materiel : modeles conseilles sur 45 PC",HardwareTests.SetAdviceTestedAsync));
        Tests.Add(("Materiel : modeles installes reconnus",HardwareTests.SetCatalogTestedAsync));
        Tests.Add(("Outils : extraction, carte graphique",ChangeTests.SetToolTestedAsync));
        Tests.Add(("Styles : couleurs sures et lisibles",SetStylesTestedAsync));
        Tests.Add(("Projet C complet",SetCProjectTestedAsync));
        Tests.Add(("Telephone : appairage, commandes, coupure, revocation",LinkTests.SetVisitTestedAsync));
        Tests.Add(("Telephone : mauvaise cle, espionnage, rejeu, bruit",LinkTests.SetHostileTestedAsync));
        Tests.Add(("Telephone : message double refuse",LinkTests.SetRepeatedTestedAsync));
        Tests.Add(("Telephone : code et adresses",LinkTests.SetCodeTestedAsync));
        Tests.Add(("Telephone : cles protegees sur le disque",LinkTests.SetSecretFileTestedAsync));
        Tests.Add(("Blocage de la veille",SetSleepTestedAsync));

        int Passed=0;
        int Skipped=0;

        for(int Index=0;Index<Tests.Count;Index++)
        {

            try
            {

                await Tests[Index].Test();
                Passed++;
                Console.WriteLine("[OK]     "+Tests[Index].Name);

            }
            catch(NotSupportedException Reason)
            {

                Skipped++;
                Console.WriteLine("[IGNORE] "+Tests[Index].Name+" : "+Reason.Message);

            }
            catch(Exception Error)
            {

                Console.WriteLine("[ECHEC]  "+Tests[Index].Name+" : "+Error.Message);

            }

        }

        if(Directory.Exists(TestRoot))
            Directory.Delete(TestRoot,true);

        int Failed=Tests.Count-Passed-Skipped;
        Console.WriteLine("\n"+Passed+" reussis, "+Failed+" en echec, "+Skipped+" ignores.");

        return Failed==0?0:1;

    }
    // Runs the tests one by one and returns 0 when none failed.

    //[Section Helpers]

    internal static void SetChecked(bool IsTrue,string Message)
    {

        if(!IsTrue)
            throw new InvalidOperationException(Message);

    }
    // Fails the test when a condition is false.

    private static void SetRefused<TError>(Action Attempt,string Message) where TError : Exception
    {

        try
        {

            Attempt();

        }
        catch(TError)
        {

            return;

        }

        throw new InvalidOperationException(Message);

    }
    // Fails the test when an action is not refused.

    internal static AppPaths GetPaths()
    {

        RootCount++;

        return new AppPaths(Path.Combine(TestRoot,"Root"+RootCount));

    }
    // Returns a fresh ScipIA folder in the temporary folder of the system.

    internal static ProjectState GetState()
    {

        return new ProjectState { Name="Demo",Language=ProjectLanguage.CSharp,Plan=System.Text.Json.JsonSerializer.Deserialize<ProjectPlan>(PLAN)! };

    }
    // Returns the sample project of two blocks.

    private static void SetProgressIgnored(string Text)
    {
    }
    // Hides the progress during the tests.

}
