// Known models with their official files, and the choice of those that fit a computer.
using System;
using System.Collections.Generic;
using System.IO;
using ScipIA.Core.Network;
using ScipIA.Core.Platform;

namespace ScipIA.Core.Engine;

// ActiveShare is the part of the file read for each token: all of it for a dense model, a little for a mixture of experts
public record ModelOffer(string Id,string Family,string DisplayName,string Usage,int Quality,double ActiveShare,InstallFile Source);

public class ModelAdvice
{

    public required ModelOffer Offer { get; init; }

    // Conseillé, Plus puissant or Plus rapide
    public required string Role { get; init; }
    public bool IsInstalled { get; set; }

    // Estimated tokens per second
    public double Speed { get; set; }

    public string GetSpeedText()
    {

        return Speed>=ModelAdvisor.FAST_SPEED?"rapide":Speed>=ModelAdvisor.COMFORT_SPEED?"vitesse correcte":"lent";

    }
    // Describes the estimate without a figure, which would look more precise than it is.

}

public static class ModelAdvisor
{

    public const double FAST_SPEED=20;
    public const double COMFORT_SPEED=9;
    public const double LOWEST_SPEED=2;

    // Bytes read per second, on purpose under what recent parts can do
    private const double CARD_SPEED=240e9;
    private const double MEMORY_SPEED=35e9;

    // Room for the conversation and the engine, next to the model
    private const double WORK_SIZE=1.5e9;

    // From the smallest to the most capable. The scores follow the coding tests published with the models: only their order matters
    public static readonly ModelOffer[] OFFERS=
    [

        new ModelOffer("qwen3.5-4b","qwen3.5-4b","Qwen3.5 4B","Questions simples et petits fichiers",20,1,new InstallFile("https://huggingface.co/unsloth/Qwen3.5-4B-GGUF/resolve/e87f176479d0855a907a41277aca2f8ee7a09523/Qwen3.5-4B-Q4_K_M.gguf","Qwen3.5-4B-Q4_K_M.gguf",2740937888,"00fe7986ff5f6b463e62455821146049db6f9313603938a70800d1fb69ef11a4")),
        new ModelOffer("qwen3.5-9b","qwen3.5-9b","Qwen3.5 9B","Échanges et petits programmes",35,1,new InstallFile("https://huggingface.co/unsloth/Qwen3.5-9B-GGUF/resolve/3885219b6810b007914f3a7950a8d1b469d598a5/Qwen3.5-9B-Q4_K_M.gguf","Qwen3.5-9B-Q4_K_M.gguf",5680522464,"03b74727a860a56338e042c4420bb3f04b2fec5734175f4cb9fa853daf52b7e8")),
        new ModelOffer("gemma-4-12b","gemma-4-12b","Gemma 4 12B","Échanges et petits programmes",42,1,new InstallFile("https://huggingface.co/google/gemma-4-12B-it-qat-q4_0-gguf/resolve/29d097773436b69ff9feafd636ab4cf873786537/gemma-4-12b-it-qat-q4_0.gguf","gemma-4-12b-it-qat-q4_0.gguf",6975879296,"93567e57a8fe10b23569b9d9ec38cd005deedf71e29477c421a4b83f418a538b")),
        new ModelOffer("leger","gpt-oss-20b","gpt-oss-20b","Demandes simples",50,0.2,new InstallFile("https://huggingface.co/ggml-org/gpt-oss-20b-GGUF/resolve/41e8a94d15d62070b36cf4553a0250717ecf46b8/gpt-oss-20b-MXFP4.gguf","gpt-oss-20b-MXFP4.gguf",12109566624,"27cd6c432c7672cb812a92f611cf3ba7bbc35928262bb1e1253ff4ee6ae35901")),
        new ModelOffer("qwen3.6-35b-q3","qwen3.6-35b","Qwen3.6 35B-A3B compact","Échanges et projets",56,0.13,new InstallFile("https://huggingface.co/unsloth/Qwen3.6-35B-A3B-GGUF/resolve/a483e9e6cbd595906af30beda3187c2663a1118c/Qwen3.6-35B-A3B-UD-IQ3_XXS.gguf","Qwen3.6-35B-A3B-UD-IQ3_XXS.gguf",13211155424,"9c964e657212fea1f24905dd7b0a89b82fd807d19fab0b41da14251b07b88fbe")),
        new ModelOffer("rapide","qwen3.6-35b","Qwen3.6 35B-A3B","Échanges et projets",62,0.13,new InstallFile("https://huggingface.co/unsloth/Qwen3.6-35B-A3B-GGUF/resolve/a483e9e6cbd595906af30beda3187c2663a1118c/Qwen3.6-35B-A3B-UD-IQ4_XS.gguf","Qwen3.6-35B-A3B-UD-IQ4_XS.gguf",17730509792,"649d7508507b84638732c4f52c24c8b15843c6dca2f3ff793ae07c14a67ebbb3")),
        new ModelOffer("qwen3.6-35b-q4","qwen3.6-35b","Qwen3.6 35B-A3B précis","Échanges et projets",64,0.13,new InstallFile("https://huggingface.co/unsloth/Qwen3.6-35B-A3B-GGUF/resolve/a483e9e6cbd595906af30beda3187c2663a1118c/Qwen3.6-35B-A3B-UD-Q4_K_M.gguf","Qwen3.6-35B-A3B-UD-Q4_K_M.gguf",22134528992,"ac0e2c1189e055faa36eff361580e79c5bd6f8e76bffb4ce547f167d53e31a61")),
        new ModelOffer("qwen3.8-27b-q3","qwen3.8-27b","Qwen3.8 27B compact","Génération de projets",68,1,new InstallFile("https://huggingface.co/unsloth/Qwen3.8-27B-GGUF/resolve/4af51b3542f775b0a8e4b310bfb3f17e01c306c9/Qwen3.8-27B-UD-IQ3_S.gguf","Qwen3.8-27B-UD-IQ3_S.gguf",12040883104,"d847e2c1e4aa276e4b7b8e9ad7628050e61e165d49ab995407bc36677a6f3864")),
        new ModelOffer("puissant","qwen3.8-27b","Qwen3.8 27B","Génération de projets",78,1,new InstallFile("https://huggingface.co/bartowski/Qwen3.8-27B-GGUF/resolve/87410e7b9a5c21e6ca70c0c9cc5237de909fe621/Qwen3.8-27B-Q4_K_M.gguf","Qwen3.8-27B-Q4_K_M.gguf",17442399968,"880a52af8317974f7b4b064a6bc29ff49e188b91aa218e08eea3078b6b1cc673")),
        new ModelOffer("qwen3.8-27b-q6","qwen3.8-27b","Qwen3.8 27B précis","Génération de projets",82,1,new InstallFile("https://huggingface.co/unsloth/Qwen3.8-27B-GGUF/resolve/4af51b3542f775b0a8e4b310bfb3f17e01c306c9/Qwen3.8-27B-UD-Q6_K.gguf","Qwen3.8-27B-UD-Q6_K.gguf",21980441504,"6cac55f876015d6d4b94b1656d23f79f424ac9b583652aedf0633dba116576a8"))

    ];

    public static ModelOffer? GetOffer(string Id)
    {

        return Array.Find(OFFERS,Item=>string.Equals(Item.Id,Id,StringComparison.OrdinalIgnoreCase));

    }
    // Finds a known model by its identifier.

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
