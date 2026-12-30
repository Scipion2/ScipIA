// Reads the code returned by the model, and sums up the files already written.

using System;
using System.Text;

namespace ScipIA.Core.Agent;

public static class CodeReader
{

    public static string? GetCode(string Answer)
    {

        string Text=Answer.Replace("\r\n","\n");
        int Start=Text.IndexOf("```",StringComparison.Ordinal);

        if(Start<0)
            return null;

        int FirstLine=Text.IndexOf('\n',Start);

        if(FirstLine<0)
            return null;

        int End=Text.IndexOf("\n```",FirstLine,StringComparison.Ordinal);

        // Several blocks are ambiguous, so the answer is refused rather than guessed
        if(End<0||Text.IndexOf("```",End+4,StringComparison.Ordinal)>=0)
            return null;

        string Code=Text.Substring(FirstLine+1,End-FirstLine-1).Trim('\n');

        return Code==""?null:Code+"\n";

    }
    // Returns the single code block of an answer, or null when it is missing or ambiguous.

    public static string GetContract(string Path,string Content)
    {

        // A C header already is a contract
        if(Path.EndsWith(".h",StringComparison.Ordinal))
            return "// "+Path+"\n"+Content;

        if(!Path.EndsWith(".cs",StringComparison.Ordinal))
            return "";

        StringBuilder Contract=new StringBuilder("// "+Path+"\n");
        string[] Lines=Content.Replace("\r\n","\n").Split('\n');
        int InterfaceDepth=-1;
        int Depth=0;

        for(int Index=0;Index<Lines.Length;Index++)
        {

            string Line=Lines[Index].Trim();
            bool IsPublic=Line.StartsWith("public ",StringComparison.Ordinal)||Line.StartsWith("namespace ",StringComparison.Ordinal);
            bool IsInterfaceMember=InterfaceDepth>=0&&Depth>InterfaceDepth&&Line.EndsWith(';');

            if(IsPublic||IsInterfaceMember)
                Contract.AppendLine(Line);

            if(InterfaceDepth<0&&Line.Contains("interface ",StringComparison.Ordinal)&&!Line.StartsWith("//",StringComparison.Ordinal))
                InterfaceDepth=Depth;

            Depth+=Line.Split('{').Length-Line.Split('}').Length;

            if(InterfaceDepth>=0&&Line.EndsWith('}')&&Depth<=InterfaceDepth)
                InterfaceDepth=-1;

        }

        return Contract.ToString();

    }
    // Returns only the public signatures of a file, to keep the next requests short.

}
