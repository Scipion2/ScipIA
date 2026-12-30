// Tests of the plans and of the reading of code.

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Planning;

namespace ScipIA.Tests;

public static partial class Program
{

    private static Task SetPlansTestedAsync()
    {

        ProjectPlan Plan=GetState().Plan;
        SetChecked(PlanChecker.SetValidated(Plan,"Program.cs",3,true) is null,"Plan valable refuse");
        SetChecked(PlanChecker.SetValidated(Plan,"Program.cs",3,false) is not null,"Deux blocs acceptes sans decoupage");

        Plan.Blocks[0].DependsOn.Add("Main");
        SetChecked(PlanChecker.SetValidated(Plan,"Program.cs",3,true) is not null,"Cycle accepte");

        Plan=GetState().Plan;
        Plan.Blocks[0].Files.Add(new PlannedFile { Path="Greeting/Two.cs" });
        SetChecked(PlanChecker.SetValidated(Plan,"Program.cs",1,true) is not null,"Bloc trop gros accepte");

        Plan=GetState().Plan;
        Plan.Blocks[0].Files[0].Path="../Out.cs";
        SetChecked(PlanChecker.SetValidated(Plan,"Program.cs",3,true) is not null,"Chemin interdit accepte");

        Plan=GetState().Plan;
        Plan.Blocks.Reverse();
        SetChecked(PlanChecker.SetValidated(Plan,"Program.cs",3,true) is not null,"Mauvais ordre accepte");

        return Task.CompletedTask;

    }
    // Checks each rule of a plan.

    private static async Task SetPlanRetryTestedAsync()
    {

        ScriptedEngine Engine=new ScriptedEngine("not json",PLAN.Replace("Program.cs","Other.cs"),PLAN);
        ProjectPlan Plan=await new PlanBuilder(Engine).GetPlanAsync("Say hello",ProjectLanguage.CSharp,false,"Program.cs",3,true,CancellationToken.None);
        SetChecked(Plan.Blocks.Count==2&&Engine.Requests.Count==3,"Le plan n'a pas ete corrige");

    }
    // Checks that a wrong plan is sent back to the model.

    private static Task SetCodeReaderTestedAsync()
    {

        SetChecked(CodeReader.GetCode("Text\n```csharp\nint A;\n```\nEnd")=="int A;\n","Code non trouve");
        SetChecked(CodeReader.GetCode("no code") is null,"Texte pris pour du code");
        SetChecked(CodeReader.GetCode("```\nA\n```\n```\nB\n```") is null,"Reponse ambigue acceptee");
        SetChecked(CodeReader.GetCode("```\nunfinished") is null,"Bloc non ferme accepte");

        return Task.CompletedTask;

    }
    // Checks the extraction of the code.

    private static Task SetContractTestedAsync()
    {

        string Contract=CodeReader.GetContract("A.cs","namespace N;\npublic interface IThing\n{\n    // Comment\n    int GetCount();\n}\npublic class Thing\n{\n    private int Secret;\n    public int GetCount()\n    {\n        return Secret;\n    }\n}\n");
        SetChecked(Contract.Contains("int GetCount();")&&Contract.Contains("public class Thing"),"Signature absente : "+Contract);
        SetChecked(!Contract.Contains("Secret"),"Detail prive transmis");

        return Task.CompletedTask;

    }
    // Checks that the context sent to the model stays short.

}
