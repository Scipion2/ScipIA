// Speed of a model, with what it means for a project.

using System;
using ScipIA.Core.Agent;

namespace ScipIA.Api;

public class SpeedReport
{

    public double ReadSpeed { get; set; }
    public double WriteSpeed { get; set; }

    public string GetText()
    {

        if(ReadSpeed<=0||WriteSpeed<=0)
            return "Mesure incomplète.";

        // A usual file: 900 tokens read, 1000 of thinking and 700 of code
        double Seconds=900/ReadSpeed+1700/WriteSpeed;

        return "Lecture "+ReadSpeed.ToString("F1").Replace('.',',')+" tokens/s, écriture "+WriteSpeed.ToString("F1").Replace('.',',')
            +" tokens/s. Compte environ "+ActivityTracker.GetDurationText(TimeSpan.FromSeconds(Seconds))
            +" par fichier, réflexion comprise, sans les corrections.";

    }
    // Explains the measure with a realistic example.

}
