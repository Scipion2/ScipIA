// Explains the errors of a compilation to the model with facts read in the libraries, which it cannot look up by itself.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ScipIA.Core.Compilers;

public static class HintWriter
{

    private const int MAX_HINTS=8;
    private const int MAX_HOLDERS=5;
    private const int MAX_MEMBERS=40;

    // Every quoted name, even complete such as 'Avalonia.Controls.Button' or 'List<int>'
    private static readonly Regex QUOTED_TYPE=new Regex(@"'(?<Name>[A-Za-z_][\w.]*)(?:<[^']*>)?\??(?:\[\])?(?:\([^']*\))?'");

    // Habits of WPF, with what this project already has
    private static readonly (string Name,string Advice)[] REPLACEMENTS=
    [
        ("RoutedEventHandler","Use EventHandler<RoutedEventArgs>, or a plain Action."),
        ("Visibility","Use the property IsVisible, true or false."),
        ("DependencyProperty","Keep the value in a private field, or use StyledProperty."),
        ("MessageBox","Call AppActions.SetMessageShownAsync, or AppActions.IsConfirmedAsync for a question."),
        ("Shutdown","Call AppActions.SetApplicationClosed()."),
        ("Clipboard","Call AppActions.SetTextCopiedAsync(this,Text)."),
        ("SetTextAsync","Call AppActions.SetTextCopiedAsync(this,Text)."),
        ("OpenFileDialog","Call AppActions.GetOpenedPathAsync."),
        ("SaveFileDialog","Call AppActions.GetSavedPathAsync."),
        ("Dispatcher","Call AppActions.SetOnInterface."),
        ("BeginInvoke","Call AppActions.SetOnInterface.")
    ];

    public static List<string> GetHints(List<CompileError> Errors,LibraryIndex Names)
    {

        List<string> Hints=new List<string>();

        for(int Index=0;Index<Errors.Count&&Hints.Count<MAX_HINTS;Index++)
        {

            string Hint=GetHint(Errors[Index],Names);

            if(Hint!=""&&!Hints.Contains(Hint))
                Hints.Add(Hint);

        }

        return Hints;

    }
    // Returns one fact for each error that the libraries can explain.

    private static string GetHint(CompileError Error,LibraryIndex Names)
    {

        if(NameHelper.IsMemberError(Error))
            return GetMemberHint(Error,Names);

        MatchCollection Quoted=QUOTED_TYPE.Matches(Error.Message);
        string First=Quoted.Count>0?Quoted[0].Groups["Name"].Value:"";

        switch(Error.Code)
        {

            case "CS1729":
                return GetConstructorHint(First,Names);

            case "CS1501":
                return GetSignatureHint(First,Names);

            case "CS0200":
                return First==""?"":First+" is read only. If it is a collection, add to it: "+GetLastPart(First)+".Add(Item), or "+GetLastPart(First)+"={ First,Second } inside new ...{ }.";

        }

        string Name=NameHelper.GetUnknownName(Error);

        return Name==""?"":GetTypeHint(Name,NameHelper.GetNamespaces(Error,Names),Names);

    }
    // Chooses the explanation by the kind of error.

    private static string GetTypeHint(string Name,List<string> Namespaces,LibraryIndex Names)
    {

        string Advice=GetAdvice(Name,Names);

        if(Namespaces.Count>0)
            return "The libraries have a "+Name+" in "+string.Join(" or ",Namespaces)+". Add the using only if this is the one you need."+(Advice==""?"":" Simpler: "+Advice);

        if(Advice!="")
            return Name+" does not exist in Avalonia. "+Advice;

        // A lowercase name is a keyword or a variable, not a type
        return char.IsAsciiLetterUpper(Name[0])?Name+" does not exist in the available libraries. Do not use it unless this project declares it.":"";

    }
    // Explains an unknown type.

    private static string GetMemberHint(CompileError Error,LibraryIndex Names)
    {

        MatchCollection Quoted=QUOTED_TYPE.Matches(Error.Message);

        if(Quoted.Count<2)
            return "";

        string TypeName=GetLastPart(Quoted[0].Groups["Name"].Value);
        string Member=Quoted[1].Groups["Name"].Value;
        List<LibraryType> Types=Names.GetTypes(TypeName);

        // A type of the project: its signatures are already in the request
        if(Types.Count==0)
            return "";

        string Hint=TypeName+" has no "+Member+".";
        string Advice=GetAdvice(Member,Names);
        List<string> Namespaces=Names.GetExtensionNamespaces(Member);

        if(Advice!="")
            return Hint+" "+Advice;

        if(Namespaces.Count>0)
            return Hint+" An extension method with this name needs using "+string.Join(" or ",Namespaces)+".";

        // A value of an enumeration found elsewhere would be misleading
        return Hint+(Error.Code=="CS1061"?GetHoldersText(Member,Names):"")+" What "+TypeName+" really has: "+GetMembersText(Types[0],Member,Names)+".";

    }
    // Explains a member that a type does not have: where it is, and what the type offers instead.

    private static string GetHoldersText(string Member,LibraryIndex Names)
    {

        List<LibraryType> Holders=Names.GetHolders(Member);

        // A very common name would only give a long list without interest
        if(Holders.Count==0||Holders.Count>MAX_HOLDERS)
            return Holders.Count==0?" No library type has it.":"";

        List<string> Places=new List<string>();

        for(int Index=0;Index<Holders.Count;Index++)
            Places.Add(Holders[Index].Namespace+"."+Holders[Index].Name);

        return " It exists on "+string.Join(", ",Places)+".";

    }
    // Tells which types have a member.

    private static string GetMembersText(LibraryType Type,string Wanted,LibraryIndex Names)
    {

        List<LibraryMember> Members=Names.GetMembers(Type);
        List<string> Close=new List<string>();
        List<string> Others=new List<string>();

        for(int Index=0;Index<Members.Count;Index++)
        {

            LibraryMember Current=Members[Index];

            if(Close.Contains(Current.Signature)||Others.Contains(Current.Name))
                continue;

            // The complete signature only for what looks like the wanted member
            if(IsClose(Current.Name,Wanted))
                Close.Add(Current.Signature);
            else
                Others.Add(Current.Name);

        }

        if(Close.Count>MAX_HINTS)
            Close.RemoveRange(MAX_HINTS,Close.Count-MAX_HINTS);

        int Room=Math.Max(0,MAX_MEMBERS-Close.Count);

        if(Others.Count>Room)
            Others.RemoveRange(Room,Others.Count-Room);

        Close.AddRange(Others);

        return string.Join("; ",Close);

    }
    // Lists the members of a type, those that look like the wanted one first.

    private static bool IsClose(string Name,string Wanted)
    {

        if(Name.Contains(Wanted,StringComparison.OrdinalIgnoreCase)||Wanted.Contains(Name,StringComparison.OrdinalIgnoreCase)&&Name.Length>3)
            return true;

        // Same words in another order or with another ending, such as SetText and TextChanged
        MatchCollection Words=Regex.Matches(Wanted,"[A-Z][a-z]{3,}");

        for(int Index=0;Index<Words.Count;Index++)
        {

            if(Name.Contains(Words[Index].Value,StringComparison.Ordinal))
                return true;

        }

        return false;

    }
    // Tells whether two names share a word.

    private static string GetConstructorHint(string TypeName,LibraryIndex Names)
    {

        List<LibraryType> Types=Names.GetTypes(GetLastPart(TypeName));

        if(Types.Count==0||Types[0].Constructors.Count==0)
            return "";

        return "Constructors of "+Types[0].Name+": "+string.Join("; ",Types[0].Constructors)+".";

    }
    // Gives the real constructors of a type.

    private static string GetSignatureHint(string FunctionName,LibraryIndex Names)
    {

        List<LibraryType> Holders=Names.GetHolders(FunctionName);

        if(Holders.Count==0||Holders.Count>MAX_HOLDERS)
            return "";

        List<string> Signatures=new List<string>();

        for(int TypeIndex=0;TypeIndex<Holders.Count;TypeIndex++)
        {

            for(int Index=0;Index<Holders[TypeIndex].Members.Count;Index++)
            {

                if(Holders[TypeIndex].Members[Index].Name==FunctionName)
                    Signatures.Add(Holders[TypeIndex].Name+": "+Holders[TypeIndex].Members[Index].Signature);

            }

        }

        return "Signatures of "+FunctionName+": "+string.Join("; ",Signatures)+".";

    }
    // Gives the real parameters of a function.

    private static string GetAdvice(string Name,LibraryIndex Names)
    {

        // These replacements only exist in an application with a window
        for(int Index=0;Index<REPLACEMENTS.Length&&Names.HasInterface;Index++)
        {

            if(REPLACEMENTS[Index].Name==Name)
                return REPLACEMENTS[Index].Advice;

        }

        return "";

    }
    // Returns the ready-made function that replaces a name.

    private static string GetLastPart(string Name)
    {

        return Name.Substring(Name.LastIndexOf('.')+1);

    }
    // Keeps Button from Avalonia.Controls.Button.

}
