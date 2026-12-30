// Applies the layout rules of the user by itself, and finds what only a rewriting can correct.
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace ScipIA.Core.Agent;

public static class CodeTidier
{

    // Replaces a character of a text or of a comment, so the searches below only see code
    private const char HIDDEN='\u0001';

    private static readonly Regex TAB=new Regex(@"\t");
    private static readonly Regex KEYWORD_SPACE=new Regex(@"\b(if|for|foreach|while|switch|catch|using|lock|fixed) \(");
    private static readonly Regex OPERATOR_SPACE=new Regex(@"(?<=[\w)\]""\u0001>?!]) (==|!=|<=|>=|\+=|-=|\*=|/=|%=|\|=|&=|&&|\|\||=>|=|\+|-|\*|/|%) (?=\S)");
    private static readonly Regex COMPARE_SPACE=new Regex(@"(?<=[\w)\]]) ([<>]) (?=[\w(\-])");
    private static readonly Regex NEW_VARIABLE=new Regex(@"\bvar (?<Name>\w+)(?<Sign> ?= ?)new (?<Type>[A-Za-z_][\w.<>,\[\]? ]*?)(?=[({\n])");
    private static readonly Regex STYLE_VARIABLE=new Regex(@"\bvar (?=\w+ ?= ?AppStyle\.Get(?<Kind>Title|Subtitle|Text|MutedText|Button|Card)\()");
    private static readonly Regex HEADER=new Regex(@"^(else|try|finally|do|get|set|init|add|remove)$|\b(class|struct|interface|enum|record|namespace|union)\b|\)$");
    private static readonly Regex CLOSED_THEN=new Regex(@"^\}\s*(else|catch|finally|while)\b");

    public static bool IsHandled(string FilePath)
    {

        return FilePath.EndsWith(".cs",StringComparison.Ordinal)||FilePath.EndsWith(".c",StringComparison.Ordinal)||FilePath.EndsWith(".h",StringComparison.Ordinal);

    }
    // Tells whether a file holds code.

    public static string GetMask(string Text,bool IsCSharp,HashSet<int>? OpenLines=null)
    {

        StringBuilder Mask=new StringBuilder(Text);
        int Index=0;
        int LineNumber=0;

        void SetHidden(int End)
        {

            for(;Index<End&&Index<Text.Length;Index++)
            {

                if(Mask[Index]!='\n')
                    Mask[Index]=HIDDEN;
                else
                    OpenLines?.Add(++LineNumber);

            }

        }
        // Hides everything up to a position, the ends of lines excepted.

        int GetEnd(string Mark,int From)
        {

            int Found=From>Text.Length?-1:Text.IndexOf(Mark,From,StringComparison.Ordinal);

            return Found<0?Text.Length:Found+Mark.Length;

        }
        // Returns the position after the next mark.

        for(;Index<Text.Length;)
        {

            char Letter=Text[Index];
            char Next=Index+1<Text.Length?Text[Index+1]:'\0';

            if(Letter=='/'&&Next=='/')
                SetHidden(GetEnd("\n",Index)-(GetEnd("\n",Index)==Text.Length?0:1));
            else if(Letter=='/'&&Next=='*')
                SetHidden(GetEnd("*/",Index+2));
            else if(IsCSharp&&string.CompareOrdinal(Text,Index,"\"\"\"",0,3)==0)
            {

                int Count=0;

                for(;Index+Count<Text.Length&&Text[Index+Count]=='"';)
                    Count++;

                SetHidden(GetEnd(new string('"',Count),Index+Count));

            }
            else if(Letter=='"')
            {

                bool IsVerbatim=IsCSharp&&(Index>0&&Text[Index-1]=='@'||Index>1&&Text[Index-1]=='$'&&Text[Index-2]=='@');
                int End=Index+1;

                for(;End<Text.Length;End++)
                {

                    if(!IsVerbatim&&Text[End]=='\\')
                        End++;
                    else if(Text[End]=='"'&&IsVerbatim&&End+1<Text.Length&&Text[End+1]=='"')
                        End++;
                    else if(Text[End]=='"'||!IsVerbatim&&Text[End]=='\n')
                        break;

                }

                SetHidden(End+1);

            }
            else if(Letter=='\''&&(Index+2<Text.Length&&(Next=='\\'||Text[Index+2]=='\'')))
                SetHidden(GetEnd("'",Index+(Next=='\\'?3:2)));
            else
            {

                if(Letter=='\n')
                    LineNumber++;

                Index++;

            }

        }

        return Mask.ToString();

    }
    // Returns the same text with the comments and the texts hidden, position for position. The lines starting inside a text are listed apart.

    private static string GetReplaced(string Text,bool IsCSharp,Regex Pattern,Func<Match,string,string?> GetValue)
    {

        string Mask=GetMask(Text,IsCSharp);
        StringBuilder Result=new StringBuilder();
        int Position=0;

        for(Match Found=Pattern.Match(Mask);Found.Success;Found=Found.NextMatch())
        {

            string? Value=GetValue(Found,Mask);

            if(Value is null)
                continue;

            Result.Append(Text,Position,Found.Index-Position).Append(Value);
            Position=Found.Index+Found.Length;

        }

        return Result.Append(Text,Position,Text.Length-Position).ToString();

    }
    // Replaces what is found in the code, never in a text or a comment.

    private static bool IsDirective(string Mask,int Index)
    {

        int Start=Mask.LastIndexOf('\n',Math.Max(0,Index-1))+1;

        return Mask.AsSpan(Start,Index-Start).TrimStart().StartsWith("#");

    }
    // Tells whether a position belongs to a line such as #define.

    private static string? GetGluedOperator(Match Found,string Mask)
    {

        string Sign=Found.Groups[1].Value;
        char Before=Mask[Found.Index-1];
        char After=Mask[Found.Index+Found.Length];

        // Two signs side by side would become another one: a - -b, or a / *p
        bool IsRisky=Sign is "+" or "-"&&(After is '+' or '-'||Before is '+' or '-')||Sign is "/"&&After is '/' or '*'||IsDirective(Mask,Found.Index);

        return IsRisky?null:Sign;

    }
    // Removes the spaces around an operator when the meaning cannot change.

    public static string GetTidied(string Text,string FilePath)
    {

        if(!IsHandled(FilePath))
            return Text;

        bool IsCSharp=FilePath.EndsWith(".cs",StringComparison.Ordinal);
        string Result=GetReplaced(Text.Replace("\r\n","\n"),IsCSharp,TAB,(Found,Mask)=>"    ");

        if(IsCSharp)
            Result=GetReplaced(GetFlatNamespace(Result),true,STYLE_VARIABLE,(Found,Mask)=>Found.Groups["Kind"].Value switch { "Button"=>"Button ","Card"=>"Border ",_=>"TextBlock " });

        if(IsCSharp)
            Result=GetReplaced(Result,true,NEW_VARIABLE,(Found,Mask)=>Found.Groups["Type"].Value.TrimEnd()+" "+Found.Groups["Name"].Value+Found.Groups["Sign"].Value+"new "+Found.Groups["Type"].Value);

        Result=GetReplaced(Result,IsCSharp,KEYWORD_SPACE,(Found,Mask)=>IsDirective(Mask,Found.Index)?null:Found.Groups[1].Value+"(");
        Result=GetReplaced(Result,IsCSharp,OPERATOR_SPACE,GetGluedOperator);
        Result=GetReplaced(Result,IsCSharp,COMPARE_SPACE,(Found,Mask)=>
        {

            int Start=Mask.LastIndexOf('\n',Found.Index)+1;
            int End=Mask.IndexOf('\n',Found.Index);
            string Line=Mask.Substring(Start,(End<0?Mask.Length:End)-Start);

            // With both signs on a line, the compiler could read a generic type
            return Line.Contains('<')&&Line.Contains('>')||IsDirective(Mask,Found.Index)?null:Found.Groups[1].Value;

        });

        return GetAired(GetBracesMoved(Result,IsCSharp),IsCSharp);

    }
    // Returns the file with the layout of the user. The meaning of the code never changes.

    private static string GetFlatNamespace(string Text)
    {

        string[] Lines=Text.TrimEnd().Split('\n');
        HashSet<int> OpenLines=new HashSet<int>();
        string[] Masks=GetMask(Text.TrimEnd(),true,OpenLines).Split('\n');
        int Start=-1;

        for(int Index=0;Index<Lines.Length;Index++)
        {

            if(!Masks[Index].StartsWith("namespace ",StringComparison.Ordinal))
                continue;

            // Two namespaces in one file cannot be flattened
            if(Start>=0||Masks[Index].Contains(';'))
                return Text;

            Start=Index;

        }

        if(Start<0||Lines[Lines.Length-1]!="}")
            return Text;

        bool IsSameLine=Masks[Start].TrimEnd().EndsWith('{');

        if(!IsSameLine&&(Start+1>=Lines.Length||Lines[Start+1].Trim()!="{"))
            return Text;

        StringBuilder Result=new StringBuilder();

        for(int Index=0;Index<Lines.Length-1;Index++)
        {

            if(Index==Start)
                Result.Append(Lines[Index].TrimEnd().TrimEnd('{').TrimEnd()).Append(";\n").Append(IsSameLine?"\n":"");
            else if(Index==Start+1&&!IsSameLine)
                Result.Append('\n');
            else
                Result.Append(Index>Start&&Lines[Index].StartsWith("    ",StringComparison.Ordinal)&&!OpenLines.Contains(Index)?Lines[Index].Substring(4):Lines[Index]).Append('\n');

        }

        return Result.ToString();

    }
    // Turns a namespace with braces into the short form, one level of indentation less.

    private static int GetThenStart(string Code)
    {

        int Depth=0;

        if(!Code.StartsWith("if(",StringComparison.Ordinal)&&!Code.StartsWith("else if(",StringComparison.Ordinal)||!Code.EndsWith(';'))
            return -1;

        for(int Index=0;Index<Code.Length;Index++)
        {

            if(Code[Index]=='(')
                Depth++;
            else if(Code[Index]==')'&&--Depth==0)
                return Code[Index+1]==';'?-1:Index+1;

        }

        return -1;

    }
    // Returns where the instruction of a one-line if starts, or -1.

    private static string GetBracesMoved(string Text,bool IsCSharp)
    {

        string[] Lines=Text.Split('\n');
        string[] Masks=GetMask(Text,IsCSharp).Split('\n');
        StringBuilder Result=new StringBuilder();

        for(int Index=0;Index<Lines.Length;Index++)
        {

            string Line=Lines[Index];
            string Code=Masks[Index].Trim();
            string Indent=Line.Substring(0,Line.Length-Line.TrimStart().Length);

            int Then=GetThenStart(Code);

            if(Then>0)
            {

                string Whole=Line.Trim();
                Result.Append(Indent).Append(Whole.AsSpan(0,Then)).Append('\n').Append(Indent).Append("    ").Append(Whole.AsSpan(Then).TrimStart()).Append('\n');
                continue;

            }

            if(Code.StartsWith('#')||Code.Contains(HIDDEN)&&!Code.EndsWith('{'))
            {

                Result.Append(Line).Append('\n');
                continue;

            }

            // "} else" becomes two lines, then "else {" is treated like the others
            if(CLOSED_THEN.IsMatch(Code)&&!Code.StartsWith("} while",StringComparison.Ordinal))
            {

                Result.Append(Indent).Append("}\n");
                Line=Indent+Line.Trim().Substring(1).TrimStart();
                Code=Code.Substring(1).TrimStart();

            }

            string Before=Code.EndsWith('{')?Code.Substring(0,Code.Length-1).TrimEnd():"";

            if(Before!=""&&HEADER.IsMatch(Before)&&!Before.EndsWith("=>",StringComparison.Ordinal))
                Result.Append(Line.TrimEnd().AsSpan(0,Line.TrimEnd().Length-1).TrimEnd()).Append('\n').Append(Indent).Append("{\n");
            else
                Result.Append(Line).Append('\n');

        }

        return Result.ToString();

    }
    // Places each opening brace of a block on its own line.

    private static string GetAired(string Text,bool IsCSharp)
    {

        string[] Lines=Text.TrimEnd('\n').Split('\n');
        HashSet<int> OpenLines=new HashSet<int>();
        string[] Masks=GetMask(Text,IsCSharp,OpenLines).Split('\n');
        List<string> Result=new List<string>();
        HashSet<string> Usings=new HashSet<string>(StringComparer.Ordinal);
        string LastCode="";

        for(int Index=0;Index<Lines.Length;Index++)
        {

            string Code=Masks[Index].Trim();
            string Line=Lines[Index];

            // Inside a long text, blank lines and spaces are data
            if(OpenLines.Contains(Index))
            {

                Result.Add(Line);
                LastCode=Code;
                continue;

            }

            if(IsCSharp&&Code.StartsWith("using ",StringComparison.Ordinal)&&Code.EndsWith(';')&&!Line.StartsWith(' ')&&!Usings.Add(Code))
                continue;

            if(Code=="")
            {

                // One blank line at most
                if(Result.Count>0&&Result[Result.Count-1]!="")
                    Result.Add("");

                continue;

            }

            bool IsClosing=Code.StartsWith('}');
            bool IsEmptyBlock=IsClosing&&LastCode.EndsWith('{');

            if(IsEmptyBlock&&Result.Count>0&&Result[Result.Count-1]=="")
                Result.RemoveAt(Result.Count-1);

            if(!IsEmptyBlock&&Result.Count>0&&Result[Result.Count-1]!=""&&(IsClosing||LastCode.EndsWith('{')))
                Result.Add("");

            Result.Add(Line.TrimEnd());
            LastCode=Code;

        }

        return string.Join("\n",Result).TrimEnd('\n')+"\n";

    }
    // Adds the blank lines around the content of the braces and removes the useless ones.

}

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
