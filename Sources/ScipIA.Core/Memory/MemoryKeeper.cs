// Sums up the old exchanges, so a memory always fits in the model.

using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Engine;

namespace ScipIA.Core.Memory;

public class MemoryKeeper
{

    // In characters. Above the first limit, the oldest exchanges are summed up until the second one
    public const int FULL_LENGTH=9000;
    public const int KEPT_LENGTH=4500;
    public const int SUMMARY_LENGTH=3000;
    private const int MAX_PART_LENGTH=12000;

    private const string INSTRUCTIONS=
        "Tu tiens la mémoire d'un projet. Réécris le résumé en y intégrant les anciens échanges. "
        +"Garde uniquement ce qui servira plus tard : décisions prises, contraintes, préférences, problèmes constatés, points encore ouverts. "
        +"Distingue ce que l'utilisateur a décidé de ce que tu as seulement proposé. Conserve les noms, les valeurs et les fichiers exacts. "
        +"Quand une décision en remplace une autre, garde la dernière. N'invente rien et ne réponds pas aux questions. "
        +"Réponds seulement par le résumé, en français, en phrases courtes précédées d'un tiret, 2000 caractères au plus.";

    private readonly IChatEngine Engine;

    public MemoryKeeper(IChatEngine Engine)
    {

        this.Engine=Engine;

    }
    // Keeps the engine that writes the summary.

    public static bool IsFull(ProjectMemory Memory)
    {

        return Memory.Exchanges.Count>1&&Memory.GetLength(0)>FULL_LENGTH;

    }
    // Tells whether the old exchanges must be summed up.

    public async Task<ProjectMemory?> GetCondensedAsync(ProjectMemory Memory,CancellationToken Cancellation)
    {

        // The last exchange always stays word for word
        int Start=Math.Min(Memory.GetRecentStart(KEPT_LENGTH),Memory.Exchanges.Count-1);
        StringBuilder Text=new StringBuilder("Résumé actuel :\n"+(Memory.Summary==""?"(vide)":Memory.Summary)+"\n\nAnciens échanges à intégrer :\n");
        int Count=0;

        for(;Count<Start;Count++)
        {

            string Part="\nUtilisateur : "+Memory.Exchanges[Count].Question+"\nScipIA : "+Memory.Exchanges[Count].Answer+"\n";

            // The rest waits for the next time
            if(Count>0&&Text.Length+Part.Length>MAX_PART_LENGTH)
                break;

            Text.Append(Part);

        }

        ChatRequest Request=new ChatRequest { Temperature=0.2,MaxTokens=1500,IsThinking=false };
        Request.Messages.Add(new ChatMessage("system",INSTRUCTIONS));
        Request.Messages.Add(new ChatMessage("user",Text.ToString()));
        ChatResult Answer=await Engine.GetAnswerAsync(Request,null,Cancellation);
        string Summary=Answer.Content.Trim();

        // A doubtful summary is refused: nothing is lost, the exchanges are still there
        if(Summary==""||Answer.IsTruncated||Summary.Length>SUMMARY_LENGTH)
            return null;

        return new ProjectMemory { Summary=Summary,Exchanges=Memory.Exchanges.GetRange(Count,Memory.Exchanges.Count-Count) };

    }
    // Returns a shorter memory, or null when the summary is not usable.

}
