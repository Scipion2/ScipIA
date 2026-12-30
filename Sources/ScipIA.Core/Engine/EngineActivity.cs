// Signs of life given by the engine while it works.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ScipIA.Core.Engine;

public enum EngineStage
{

    Loading,
    Reading,
    Thinking,
    Writing

}

public class EngineActivity
{

    public EngineStage Stage { get; init; }

    // Tokens done, and the total when it is known
    public int Count { get; init; }
    public int Total { get; init; }
    public double Speed { get; init; }
    public string Piece { get; init; }="";

    public string GetText()
    {

        string Rate=Speed>0?", "+Speed.ToString("F1").Replace('.',',')+" tokens/s":"";

        return Stage switch
        {

            EngineStage.Loading=>"chargement du modèle",
            EngineStage.Reading=>"lecture de la demande"+(Total>0?", "+(100*Count/Total)+" %":""),
            EngineStage.Thinking=>"réflexion, "+Count+" tokens"+Rate,
            _=>"écriture, "+Count+" tokens"+Rate

        };

    }
    // Describes the sign of life for the user.

}
