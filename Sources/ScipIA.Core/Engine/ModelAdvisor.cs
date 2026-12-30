// Chooses the models that fit a computer.

using System;
using System.Collections.Generic;
using ScipIA.Core.Platform;

namespace ScipIA.Core.Engine;

public static partial class ModelAdvisor
{

    public const double FAST_SPEED=20;
    public const double COMFORT_SPEED=9;
    public const double LOWEST_SPEED=2;

    // Bytes read per second, on purpose under what recent parts can do
    private const double CARD_SPEED=240e9;
    private const double MEMORY_SPEED=35e9;

    // Room for the conversation and the engine, next to the model
    private const double WORK_SIZE=1.5e9;

    private static double GetCardRoom(Hardware Computer)
    {

        return Computer.HasCard?Math.Max(0,Computer.CardMemory*0.9-2e9):0;

    }
    // Returns what a model can take on the card, the screen and the conversation set apart.

    public static bool IsFitting(ModelOffer Offer,Hardware Computer)
    {

        // Windows and the other programs keep at least 4 GB
        double Room=GetCardRoom(Computer)+Computer.Memory-Math.Max(4e9,Computer.Memory*0.2);

        return Offer.Source.Size+WORK_SIZE<=Room;

    }
    // Tells whether a model fits in the memory, card and computer together.

    public static double GetSpeed(ModelOffer Offer,Hardware Computer)
    {

        double CardShare=Math.Min(1,GetCardRoom(Computer)/Offer.Source.Size);
        double Read=Offer.Source.Size*Offer.ActiveShare;

        return 1/(Read*CardShare/CARD_SPEED+Read*(1-CardShare)/MEMORY_SPEED);

    }
    // Estimates the tokens per second: writing one means reading the active part of the model once.

    public static List<ModelAdvice> GetAdvices(Hardware Computer,Func<ModelOffer,bool> IsInstalled)
    {

        List<ModelOffer> Fitting=new List<ModelOffer>();

        for(int Index=0;Index<OFFERS.Length;Index++)
        {

            ModelOffer Offer=OFFERS[Index];

            // Another size of a model already there would cost a long download for a small gain
            bool HasRelative=!IsInstalled(Offer)&&Array.Exists(OFFERS,Item=>Item.Family==Offer.Family&&IsInstalled(Item)&&IsFitting(Item,Computer)&&GetSpeed(Item,Computer)>=LOWEST_SPEED);

            if(IsFitting(Offer,Computer)&&GetSpeed(Offer,Computer)>=LOWEST_SPEED&&!HasRelative)
                Fitting.Add(Offer);

        }

        List<ModelAdvice> Advices=new List<ModelAdvice>();

        if(Fitting.Count==0)
            return Advices;

        ModelOffer GetBest(double Speed,ModelOffer Start)
        {

            ModelOffer Best=Start;

            for(int Index=0;Index<Fitting.Count;Index++)
            {

                if(GetSpeed(Fitting[Index],Computer)>=Speed&&(GetSpeed(Best,Computer)<Speed||Fitting[Index].Quality>Best.Quality))
                    Best=Fitting[Index];

            }

            return Best;

        }
        // Returns the most capable model above a speed, or the starting one when there is none.

        void SetAdded(string Role,ModelOffer Offer)
        {

            Advices.Add(new ModelAdvice { Role=Role,Offer=Offer,IsInstalled=IsInstalled(Offer),Speed=GetSpeed(Offer,Computer) });

        }
        // Adds one line to the answer.

        // On a slow computer, the smallest model is the least slow one
        ModelOffer Advised=GetBest(COMFORT_SPEED,Fitting[0]);
        SetAdded("Conseillé",Advised);

        ModelOffer Strongest=GetBest(LOWEST_SPEED,Advised);

        if(Strongest.Family!=Advised.Family)
            SetAdded("Plus puissant",Strongest);

        double Faster=Math.Max(FAST_SPEED,GetSpeed(Advised,Computer)*1.5);
        ModelOffer Light=GetBest(Faster,Advised);

        // A model twice less capable is no longer an alternative
        if(Light.Family!=Advised.Family&&GetSpeed(Light,Computer)>=Faster&&Light.Quality*2>=Advised.Quality)
            SetAdded("Plus rapide",Light);

        return Advices;

    }
    // Returns one to three models for this computer, the advised one first.

}
