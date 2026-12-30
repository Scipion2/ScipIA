// Applies the layout rules of the user, without ever changing the meaning of the code.

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace ScipIA.Core.Agent;

public static partial class CodeTidier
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
