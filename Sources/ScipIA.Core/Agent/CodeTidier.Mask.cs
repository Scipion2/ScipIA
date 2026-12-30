// Separates the code from the texts and the comments, which must never be changed.

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace ScipIA.Core.Agent;

public static partial class CodeTidier
{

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

}
