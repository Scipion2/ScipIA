// Finds in a file the rules of the user that only a rewriting can correct.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ScipIA.Core.Agent;

public static class CodeRules
{

    private const int MAX_PROBLEMS=15;

    private static readonly Regex CONTROL=new Regex(@"^(if|for|foreach|while|switch|using|lock|catch|fixed|else|do|try|finally|checked|unchecked|unsafe)\b|\b(class|struct|interface|enum|record|namespace|new)\b");
    private static readonly Regex LOWER_NAME=new Regex(@"^(?!return\b|using\b|await\b|throw\b|goto\b|else\b|case\b|new\b|yield\b|extern\b|typedef\b|struct\b|import\b)(?:(?:const|static|readonly|private|public|internal|protected|unsigned) )*[A-Za-z_][\w.<>,\[\]?*]* \*?(?<Name>[a-z]\w{2,}) ?(=|;)");

    public static List<string> GetProblems(string Text,string FilePath)
    {

        List<string> Problems=new List<string>();

        if(!CodeTidier.IsHandled(FilePath))
            return Problems;

        bool IsCSharp=FilePath.EndsWith(".cs",StringComparison.Ordinal);
        string[] Lines=Text.Split('\n');
        string[] Masks=CodeTidier.GetMask(Text,IsCSharp).Split('\n');
        Stack<bool> Methods=new Stack<bool>();
        string Header="";

        if(!Lines[0].TrimStart().StartsWith("//",StringComparison.Ordinal))
            Problems.Add("line 1: the file must start with a short // comment about its purpose");

        for(int Index=0;Index<Lines.Length&&Problems.Count<MAX_PROBLEMS;Index++)
        {

            string Code=Masks[Index].Trim();
            string Place="line "+(Index+1)+": ";

            if(Lines[Index].TrimStart().StartsWith("///",StringComparison.Ordinal))
                Problems.Add(Place+"use // instead of ///");

            if(Code=="")
                continue;

            if(IsCSharp&&Regex.IsMatch(Code,@"\bvar\b"))
                Problems.Add(Place+"write the real type instead of var");

            if(Regex.IsMatch(Code,@"\bwhile\b|\bdo\b\s*(\{|$)")||Regex.IsMatch(Code,@"(?<!await )\bforeach\b"))
                Problems.Add(Place+"use a for loop instead of while, do or foreach");

            if(IsCSharp&&Code.StartsWith("namespace ",StringComparison.Ordinal)&&!Code.EndsWith(';'))
                Problems.Add(Place+"use a file-scoped namespace");

            Match Name=LOWER_NAME.Match(Code);

            if(Name.Success)
                Problems.Add(Place+"name "+Name.Groups["Name"].Value+" in PascalCase");

            for(int Position=0;Position<Code.Length;Position++)
            {

                if(Code[Position]=='{')
                    Methods.Push(Code=="{"&&IsMethod(Header));
                else if(Code[Position]=='}'&&Methods.Count>0&&Methods.Pop()&&!IsCommentNext(Lines,Index))
                    Problems.Add(Place+"add one // comment on its own line just below this closing brace, about the role of the function");

            }

            Header=Code;

        }

        return Problems;

    }
    // Lists the rules of the user that the file does not respect.

    private static bool IsMethod(string Header)
    {

        int Opening=Header.IndexOf('(');

        return Opening>0&&!CONTROL.IsMatch(Header)&&!Header.Contains("=>",StringComparison.Ordinal)&&Header.IndexOf('=') is int Equal&&(Equal<0||Equal>Opening)&&!Header.EndsWith(';');

    }
    // Tells whether a line announces a function.

    private static bool IsCommentNext(string[] Lines,int Index)
    {

        for(Index++;Index<Lines.Length;Index++)
        {

            if(Lines[Index].Trim()!="")
                return Lines[Index].TrimStart().StartsWith("//",StringComparison.Ordinal);

        }

        return false;

    }
    // Tells whether the next line is a comment.

}
