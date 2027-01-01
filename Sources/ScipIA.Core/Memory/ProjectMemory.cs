// What ScipIA remembers of the exchanges about one project, or about the general conversation.

using System;
using System.Collections.Generic;

namespace ScipIA.Core.Memory;

public class MemoryExchange
{

    public DateTime Time { get; set; }
    public string Question { get; set; }="";
    public string Answer { get; set; }="";

}

public class ProjectMemory
{

    // Old exchanges, summed up by the model
    public string Summary { get; set; }="";

    // Recent exchanges, word for word
    public List<MemoryExchange> Exchanges { get; set; }=new List<MemoryExchange>();

    public bool IsEmpty()
    {

        return Summary==""&&Exchanges.Count==0;

    }
    // Tells whether nothing has been said yet.

    public int GetLength(int Start)
    {

        int Length=0;

        for(int Index=Start;Index<Exchanges.Count;Index++)
            Length+=Exchanges[Index].Question.Length+Exchanges[Index].Answer.Length;

        return Length;

    }
    // Measures the exchanges from a position to the last one, in characters.

    public int GetRecentStart(int Limit)
    {

        int Start=Exchanges.Count;

        // Question and answer are kept or dropped together
        for(int Index=Exchanges.Count-1;Index>=0;Index--)
        {

            if(GetLength(Index)>Limit)
                break;

            Start=Index;

        }

        return Start;

    }
    // Returns the position of the first exchange that fits in the limit.

}
