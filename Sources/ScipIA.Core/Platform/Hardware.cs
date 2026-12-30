// Graphics card and memory of a computer.

using System;

namespace ScipIA.Core.Platform;

public class Hardware
{

    // A card under this size shares the memory of the computer, or is too small to help
    public const long SMALL_CARD=1500000000;

    // In bytes
    public long Memory { get; set; }
    public string CardName { get; set; }="";
    public long CardMemory { get; set; }

    // Kind of engine that fits the card: cuda, vulkan or cpu
    public string Graphics { get; set; }="cpu";

    public bool HasCard=>Graphics!="cpu"&&CardMemory>=SMALL_CARD;

    public string GetCardText()
    {

        string Name=CardName==""?"aucune carte reconnue":CardName;

        if(!HasCard)
            return Name+", pas de mémoire dédiée utile : les modèles tournent sur le processeur";

        return Name+", "+Math.Round(CardMemory/1073741824.0,1).ToString("0.#").Replace('.',',')+" Go dédiés, moteur "+(Graphics=="cuda"?"NVIDIA (CUDA)":"Vulkan");

    }
    // Describes the card for the user.

    public string GetMemoryText()
    {

        return Math.Round(Memory/1073741824.0)+" Go";

    }
    // Describes the memory with the figure printed on the box.

}
