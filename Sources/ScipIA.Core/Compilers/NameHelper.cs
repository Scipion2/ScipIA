// Adds the missing usings of a generated file, without asking the model.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using ScipIA.Core.Permissions;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Compilers;

public static class NameHelper
{

    private static readonly Regex QUOTED_NAME=new Regex(@"'(?<Name>[A-Za-z_]\w*)(?:<[^']*>)?'");

    // Added without asking. A rare namespace may only share a name with a forgotten type of the project
    private static readonly string[] USUAL_NAMESPACES=["System.Collections.Generic","System.Collections.ObjectModel","System.Diagnostics","System.Globalization","System.IO",
        "System.Linq","System.Net","System.Net.Http","System.Net.Sockets","System.Text","System.Text.Json","System.Text.RegularExpressions","System.Threading","System.Threading.Tasks",
        "Avalonia","Avalonia.Controls","Avalonia.Controls.Primitives","Avalonia.Controls.Shapes","Avalonia.Input","Avalonia.Input.Platform","Avalonia.Interactivity","Avalonia.Layout",
        "Avalonia.Media","Avalonia.Media.Imaging","Avalonia.Platform.Storage","Avalonia.Styling","Avalonia.Threading"];

    public static List<string> SetUsingsAdded(ProjectWorkspace Workspace,CompileResult Result,LibraryIndex Names,Batch Approved)
    {

        List<string> Added=new List<string>();

        for(int Index=0;Index<Result.Errors.Count;Index++)
        {

            CompileError Error=Result.Errors[Index];
            List<string> Found=GetNamespaces(Error,Names);

            // Two possible namespaces are a real choice, left to the model
            if(Found.Count!=1||Array.IndexOf(USUAL_NAMESPACES,Found[0])<0||!Approved.IsFileAllowed(Error.File))
                continue;

            string? Content=Workspace.GetText(Error.File);
            string Line="using "+Found[0]+";";

            if(Content is null||Content.Contains(Line,StringComparison.Ordinal))
                continue;

            Workspace.SetText(Error.File,GetWithUsing(Content,Line),Approved);
            Added.Add(Line+" dans "+Error.File);

        }

        return Added;

    }
    // Adds the usings that are certain, and returns what was done. Never adds the same one twice, so it always ends.

    internal static List<string> GetNamespaces(CompileError Error,LibraryIndex Names)
    {

        string Name=GetUnknownName(Error);

        if(Name=="")
            return new List<string>();

        return IsMemberError(Error)?Names.GetExtensionNamespaces(Name):Names.GetTypeNamespaces(Name);

    }
    // Returns the namespaces that could solve an error.

    internal static string GetUnknownName(CompileError Error)
    {

        // Unknown type, unknown name, name absent from a namespace, unknown member, unknown constant or static function
        if(Error.Code is not ("CS0246" or "CS0103" or "CS0234" or "CS1061" or "CS0117"))
            return "";

        MatchCollection Quoted=QUOTED_NAME.Matches(Error.Message);

        // For a member, the first name is the type that lacks it. The order is the same in every language of the compiler
        int Position=IsMemberError(Error)?1:0;

        return Quoted.Count>Position?Quoted[Position].Groups["Name"].Value:"";

    }
    // Returns the unknown name of an error, or an empty text for the other errors.

    internal static bool IsMemberError(CompileError Error)
    {

        return Error.Code is "CS1061" or "CS0117";

    }
    // Tells whether a known type lacks a member, rather than the type itself being unknown.

    private static string GetWithUsing(string Content,string Line)
    {

        MatchCollection Usings=Regex.Matches(Content,@"^using [^;\r\n(=]+;[ \t]*\r?\n",RegexOptions.Multiline);

        if(Usings.Count>0)
        {

            Match Last=Usings[Usings.Count-1];

            return Content.Insert(Last.Index+Last.Length,Line+"\n");

        }

        // Without any using, the line goes just before the namespace, below the comment of the file
        int Place=Math.Max(0,Content.IndexOf("namespace ",StringComparison.Ordinal));

        return Content.Insert(Place,Line+"\n\n");

    }
    // Places a using after the others.

}
