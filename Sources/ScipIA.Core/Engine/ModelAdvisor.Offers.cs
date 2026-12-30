// Known models, with their official files and hashes.

using System;
using ScipIA.Core.Network;

namespace ScipIA.Core.Engine;

public static partial class ModelAdvisor
{

    // From the smallest to the most capable. The scores follow the coding tests published with the models: only their order matters
    public static readonly ModelOffer[] OFFERS=
    [

        new ModelOffer("qwen3.5-4b","qwen3.5-4b","Qwen3.5 4B","Questions simples et petits fichiers",20,1,
            new InstallFile("https://huggingface.co/unsloth/Qwen3.5-4B-GGUF/resolve/e87f176479d0855a907a41277aca2f8ee7a09523/Qwen3.5-4B-Q4_K_M.gguf",
                "Qwen3.5-4B-Q4_K_M.gguf",2740937888,"00fe7986ff5f6b463e62455821146049db6f9313603938a70800d1fb69ef11a4")),
        new ModelOffer("qwen3.5-9b","qwen3.5-9b","Qwen3.5 9B","Échanges et petits programmes",35,1,
            new InstallFile("https://huggingface.co/unsloth/Qwen3.5-9B-GGUF/resolve/3885219b6810b007914f3a7950a8d1b469d598a5/Qwen3.5-9B-Q4_K_M.gguf",
                "Qwen3.5-9B-Q4_K_M.gguf",5680522464,"03b74727a860a56338e042c4420bb3f04b2fec5734175f4cb9fa853daf52b7e8")),
        new ModelOffer("gemma-4-12b","gemma-4-12b","Gemma 4 12B","Échanges et petits programmes",42,1,
            new InstallFile("https://huggingface.co/google/gemma-4-12B-it-qat-q4_0-gguf/resolve/29d097773436b69ff9feafd636ab4cf873786537/gemma-4-12b-it-qat-q4_0.gguf",
                "gemma-4-12b-it-qat-q4_0.gguf",6975879296,"93567e57a8fe10b23569b9d9ec38cd005deedf71e29477c421a4b83f418a538b")),
        new ModelOffer("leger","gpt-oss-20b","gpt-oss-20b","Demandes simples",50,0.2,
            new InstallFile("https://huggingface.co/ggml-org/gpt-oss-20b-GGUF/resolve/41e8a94d15d62070b36cf4553a0250717ecf46b8/gpt-oss-20b-MXFP4.gguf",
                "gpt-oss-20b-MXFP4.gguf",12109566624,"27cd6c432c7672cb812a92f611cf3ba7bbc35928262bb1e1253ff4ee6ae35901")),
        new ModelOffer("qwen3.6-35b-q3","qwen3.6-35b","Qwen3.6 35B-A3B compact","Échanges et projets",56,0.13,
            new InstallFile("https://huggingface.co/unsloth/Qwen3.6-35B-A3B-GGUF/resolve/a483e9e6cbd595906af30beda3187c2663a1118c/Qwen3.6-35B-A3B-UD-IQ3_XXS.gguf",
                "Qwen3.6-35B-A3B-UD-IQ3_XXS.gguf",13211155424,"9c964e657212fea1f24905dd7b0a89b82fd807d19fab0b41da14251b07b88fbe")),
        new ModelOffer("rapide","qwen3.6-35b","Qwen3.6 35B-A3B","Échanges et projets",62,0.13,
            new InstallFile("https://huggingface.co/unsloth/Qwen3.6-35B-A3B-GGUF/resolve/a483e9e6cbd595906af30beda3187c2663a1118c/Qwen3.6-35B-A3B-UD-IQ4_XS.gguf",
                "Qwen3.6-35B-A3B-UD-IQ4_XS.gguf",17730509792,"649d7508507b84638732c4f52c24c8b15843c6dca2f3ff793ae07c14a67ebbb3")),
        new ModelOffer("qwen3.6-35b-q4","qwen3.6-35b","Qwen3.6 35B-A3B précis","Échanges et projets",64,0.13,
            new InstallFile("https://huggingface.co/unsloth/Qwen3.6-35B-A3B-GGUF/resolve/a483e9e6cbd595906af30beda3187c2663a1118c/Qwen3.6-35B-A3B-UD-Q4_K_M.gguf",
                "Qwen3.6-35B-A3B-UD-Q4_K_M.gguf",22134528992,"ac0e2c1189e055faa36eff361580e79c5bd6f8e76bffb4ce547f167d53e31a61")),
        new ModelOffer("qwen3.8-27b-q3","qwen3.8-27b","Qwen3.8 27B compact","Génération de projets",68,1,
            new InstallFile("https://huggingface.co/unsloth/Qwen3.8-27B-GGUF/resolve/4af51b3542f775b0a8e4b310bfb3f17e01c306c9/Qwen3.8-27B-UD-IQ3_S.gguf",
                "Qwen3.8-27B-UD-IQ3_S.gguf",12040883104,"d847e2c1e4aa276e4b7b8e9ad7628050e61e165d49ab995407bc36677a6f3864")),
        new ModelOffer("puissant","qwen3.8-27b","Qwen3.8 27B","Génération de projets",78,1,
            new InstallFile("https://huggingface.co/bartowski/Qwen3.8-27B-GGUF/resolve/87410e7b9a5c21e6ca70c0c9cc5237de909fe621/Qwen3.8-27B-Q4_K_M.gguf",
                "Qwen3.8-27B-Q4_K_M.gguf",17442399968,"880a52af8317974f7b4b064a6bc29ff49e188b91aa218e08eea3078b6b1cc673")),
        new ModelOffer("qwen3.8-27b-q6","qwen3.8-27b","Qwen3.8 27B précis","Génération de projets",82,1,
            new InstallFile("https://huggingface.co/unsloth/Qwen3.8-27B-GGUF/resolve/4af51b3542f775b0a8e4b310bfb3f17e01c306c9/Qwen3.8-27B-UD-Q6_K.gguf",
                "Qwen3.8-27B-UD-Q6_K.gguf",21980441504,"6cac55f876015d6d4b94b1656d23f79f424ac9b583652aedf0633dba116576a8"))

    ];

    public static ModelOffer? GetOffer(string Id)
    {

        return Array.Find(OFFERS,Item=>string.Equals(Item.Id,Id,StringComparison.OrdinalIgnoreCase));

    }
    // Finds a known model by its identifier.

}
