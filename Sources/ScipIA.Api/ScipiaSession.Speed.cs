// Measure of the current model, and choice of its fastest way of loading.

using System;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Agent;
using ScipIA.Core.Engine;

namespace ScipIA.Api;

public partial class ScipiaSession
{

    private async Task<SpeedReport> GetMeasureAsync(CancellationToken Cancellation)
    {

        // The real instructions of a project, so the measure looks like the real work
        string Instructions=Prompts.GetFilePrompt(ProjectLanguage.CSharp,false,"Library");
        ChatRequest Warm=new ChatRequest { MaxTokens=16 };
        Warm.Messages.Add(new ChatMessage("user","Say hello."));
        ChatRequest Request=new ChatRequest { MaxTokens=160 };
        Request.Messages.Add(new ChatMessage("system",Instructions));
        Request.Messages.Add(new ChatMessage("user","Write a C# class that stores and sorts a list of books."));

        // The first answer also reads the file from the disk, so it is not counted
        await Engine.GetAnswerAsync(Warm,null,Cancellation);
        ChatResult Result=await Engine.GetAnswerAsync(Request,null,Cancellation);

        return new SpeedReport { ReadSpeed=Result.ReadTokensPerSecond,WriteSpeed=Result.TokensPerSecond };

    }
    // Measures the loaded model on a request similar to a project.

    public Task<SpeedReport> GetSpeedAsync(CancellationToken Cancellation)
    {

        return GetTrackedAsync("Mesure de vitesse",()=>GetMeasureAsync(Cancellation),Result=>"Mesure terminée");

    }
    // Measures the current model.

    public Task<string> SetBestLoadModeAsync(CancellationToken Cancellation)
    {

        ModelProfile Profile=Model??throw new InvalidOperationException("Aucun modèle sélectionné.");

        return GetTrackedAsync("Comparaison des réglages de "+Profile.DisplayName,async ()=>
        {

            string Before=Profile.LoadMode;
            string Best=Before;

            try
            {

                string[] Modes=["auto","none"];
                double BestSeconds=double.MaxValue;
                string Report="";

                for(int Index=0;Index<Modes.Length;Index++)
                {

                    Profile.LoadMode=Modes[Index];
                    await Engine.SetUnloadedAsync();
                    SpeedReport Speed=await GetMeasureAsync(Cancellation);
                    double Seconds=900/Speed.ReadSpeed+1700/Speed.WriteSpeed;
                    Report+=(Index==0?"Réglage normal : ":"\nChargement complet en RAM : ")+Speed.GetText();

                    // Five percent at least, a smaller gap is only noise
                    if(Seconds<BestSeconds*0.95)
                    {

                        BestSeconds=Seconds;
                        Best=Modes[Index];

                    }

                }

                Before=Best;

                return Report+"\nRéglage gardé : "+(Best=="auto"?"normal.":"chargement complet en RAM.");

            }
            finally
            {

                // A stopped comparison restores the previous choice
                Profile.LoadMode=Before;
                Catalog.SetSaved();
                await Engine.SetUnloadedAsync();

            }

        },Result=>"Comparaison terminée");

    }
    // Tries the two ways of loading the current model and keeps the faster one.

}
