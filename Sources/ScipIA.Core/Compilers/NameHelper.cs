// Solves the unknown names of a compilation: adds the missing usings, and explains the others to the model.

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

    // Names of WPF that the models often write by mistake, with what Avalonia uses
    private static readonly (string Name,string Advice)[] REPLACEMENTS=
    [
        ("RoutedEventHandler","Use EventHandler<RoutedEventArgs>, with using Avalonia.Interactivity, or a plain Action."),
        ("MessageBox","Show the message in a TextBlock of the window."),
        ("Visibility","Use the property IsVisible, true or false."),
        ("DependencyProperty","Keep the value in a private field, or use StyledProperty.")
    ];

    public static List<string> SetUsingsAdded(ProjectWorkspace Workspace,CompileResult Result,NamespaceIndex Names,Batch Approved)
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

    public static List<string> GetHints(List<CompileError> Errors,NamespaceIndex Names)
    {

        List<string> Hints=new List<string>();

        for(int Index=0;Index<Errors.Count;Index++)
        {

            string Name=GetUnknownName(Errors[Index]);
            List<string> Found=GetNamespaces(Errors[Index],Names);
            string Hint="";

            if(Found.Count>0)
                Hint="The libraries have a "+Name+" in "+string.Join(" or ",Found)+". Add the using only if this is the one you need.";
            else if(Name!=""&&Errors[Index].Code!="CS1061")
                Hint=GetAbsentHint(Name);

            if(Hint!=""&&!Hints.Contains(Hint))
                Hints.Add(Hint);

        }

        return Hints;

    }
    // Explains the unknown names to the model, which cannot look them up by itself.

    private static string GetAbsentHint(string Name)
    {

        for(int Index=0;Index<REPLACEMENTS.Length;Index++)
        {

            if(REPLACEMENTS[Index].Name==Name)
                return Name+" does not exist in Avalonia. "+REPLACEMENTS[Index].Advice;

        }

        // A lowercase name is a keyword or a variable, not a type
        return char.IsAsciiLetterUpper(Name[0])?Name+" does not exist in the available libraries. Do not use it unless this project declares it.":"";

    }
    // Explains a name that no library contains.

    private static List<string> GetNamespaces(CompileError Error,NamespaceIndex Names)
    {

        string Name=GetUnknownName(Error);

        if(Name=="")
            return new List<string>();

        return Error.Code=="CS1061"?Names.GetExtensionNamespaces(Name):Names.GetTypeNamespaces(Name);

    }
    // Returns the namespaces that could solve an error.

    private static string GetUnknownName(CompileError Error)
    {

        // Unknown type, unknown name, name absent from a namespace, unknown member
        if(Error.Code is not ("CS0246" or "CS0103" or "CS0234" or "CS1061"))
            return "";

        MatchCollection Quoted=QUOTED_NAME.Matches(Error.Message);

        // For a member, the first name is the type that lacks it. The order is the same in every language of the compiler
        int Position=Error.Code=="CS1061"?1:0;

        return Quoted.Count>Position?Quoted[Position].Groups["Name"].Value:"";

    }
    // Returns the unknown name of an error, or an empty text for the other errors.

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
