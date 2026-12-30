// Holds the instructions given to the model and reads the code it returns.
using System;
using System.Collections.Generic;
using System.Text;
using ScipIA.Core.Compilers;
using ScipIA.Core.Planning;

namespace ScipIA.Core.Agent;

public enum ProjectLanguage
{

    CSharp,
    C

}

public static class Prompts
{

    public const string CHAT="Tu es ScipIA, un assistant qui fonctionne entièrement sur le PC de l'utilisateur. Réponds en français, avec précision. Dis clairement quand tu ne sais pas, et corrige l'utilisateur s'il se trompe. Tu n'as pas accès à internet ni aux fichiers pendant la discussion.";

    private const string STYLE="Naming and layout rules, all mandatory:\n- English identifiers and English comments, only // comments.\n- PascalCase for everything: functions, parameters, local variables and private fields.\n- Function names start with Get (returns data), Set (changes data) or Is (returns a boolean), except the entry point.\n- Only for loops. Never while, do or foreach.\n- No spaces around operators: A=B, A==B.\n- One blank line after each opening brace and before each closing brace. An if with a single instruction has no braces.\n- A short comment at the top of the file, and one comment on its own line, just below the closing brace of each function.\nExample of the expected layout:\npublic static int GetSum(List<int> Numbers)\n{\n\n    int Sum=0;\n\n    for(int Index=0;Index<Numbers.Count;Index++)\n        Sum+=Numbers[Index];\n\n    return Sum;\n\n}\n// Returns the sum of a list.\n- Text shown to the user is in the language of the project description, French by default.";

    private const string CSHARP_STYLE="\n- C# on .NET 10. Always list every using, starting with using System. Implicit usings are disabled.\n- Never use var. Use file-scoped namespaces.\n- Numbers typed by the user are read with CultureInfo.CurrentCulture and NumberStyles.Float.\n- Only the .NET base library, no NuGet package.";

    private const string WINDOW_STYLE="\n- C# on .NET 10. Always list every using, starting with using System. Implicit usings are disabled.\n- Never use var. Use file-scoped namespaces.\n- Numbers typed by the user are read with CultureInfo.CurrentCulture and NumberStyles.Float.\n- Only the .NET base library and Avalonia 12. No XAML, no other package, no WPF or Windows Forms type.\n- Usual usings of a view: Avalonia, Avalonia.Controls, Avalonia.Input, Avalonia.Interactivity, Avalonia.Layout, Avalonia.Media, Avalonia.Threading.\n- Build the interface in code. Example: Grid Page=new Grid { RowDefinitions=new RowDefinitions(\"Auto,*,Auto\"),ColumnDefinitions=new ColumnDefinitions(\"*,*\"),RowSpacing=AppStyle.SPACING,ColumnSpacing=AppStyle.SPACING,Margin=new Thickness(AppStyle.PADDING) }; Grid.SetRow(List,1); Page.Children.Add(List); Content=Page;\n- The page must look finished: the main content takes a * row or column and fills the window, controls never touch each other, related controls share an AppStyle.GetCard, and an important button gets HorizontalAlignment=HorizontalAlignment.Stretch, and VerticalAlignment=VerticalAlignment.Stretch when it must be large. Only one kind of action is primary.\n- A view is a class that inherits UserControl and sets Content in its constructor. Keep the controls that change in private fields.\n- Colors, texts, buttons and cards come from AppStyle, never from a color written in the code.\n- Events: Save.Click+=(Sender,Event)=>SetSaved(); A TextBox uses PlaceholderText. A ComboBox or ListBox uses ItemsSource and SelectedItem.\n- Use DispatcherTimer for a timer, and Dispatcher.UIThread.Post to change the window from another thread. Never block the interface.\n- There is no MessageBox: show messages in a TextBlock of the window. An expected error is shown to the user and never closes the window.\n- The window stays usable when it is resized: use Grid and ScrollViewer, not Canvas with fixed positions.";

    public const string STYLES="You are the art director of a desktop application. Return only a JSON object with three clearly different styles that fit the application and its users. Colors are written #RRGGBB. Background is the page, Surface the cards placed on it, Accent the main buttons, AccentText the text on them. Text and MutedText must be easy to read on Background and on Surface. Rounding goes from 0 (square) to 24 (very round). Name (two or three words) and Description (one short sentence) are in French. If the user already describes a style, the three proposals are variations of it.";

    private const string C_STYLE="\n- C17 with the standard library only. Every header has an include guard.\n- Include project headers by their path from the project root.";

    public static string GetPlanPrompt(ProjectLanguage Language,bool HasWindow,string EntryFile,int MaxFilesPerBlock,bool IsBlockModeEnabled)
    {

        StringBuilder Text=new StringBuilder();

        Text.AppendLine("You are the architect of a "+(HasWindow?"desktop application with a window, written with C# and Avalonia, without XAML":"console project in "+GetLanguageName(Language))+". Return only a JSON plan.");
        Text.AppendLine(IsBlockModeEnabled?"Split the project into small independent blocks with one responsibility each, at most "+MaxFilesPerBlock+" files per block.":"Put every file in exactly one block.");
        Text.AppendLine("A block may only depend on earlier blocks. The last block contains "+EntryFile+" at the project root.");

        if(HasWindow)
        {

            Text.AppendLine(EntryFile+" holds public class MainWindow : Window with a constructor without parameter. It only assembles the views.");
            Text.AppendLine("First plan the blocks of data and rules, without any Avalonia type, then the views, one UserControl per file, then the main window.");
            Text.AppendLine("The start of the application and the class AppStyle, which holds the colors and ready-made controls, already exist in the folder "+WindowFoundation.FOLDER+". Never plan Program.cs, App.cs, a style file or this folder.");

        }

        Text.AppendLine("Names use only letters and digits. Paths look like BlockName/FileName.cs, or .c and .h for C. Never plan project, build or configuration files.");
        Text.AppendLine("Every type and function uses PascalCase. Function names start with Get (returns data), Set (changes or shows data) or Is (returns a boolean), never with another verb.");
        Text.AppendLine("Write Summary and every Purpose in French, for the user. Names stay in English.");
        Text.AppendLine("Each Purpose names the types and functions the file must expose, so that another developer could write it alone.");

        return Text.ToString();

    }
    // Returns the instructions of the planning step.

    public static string GetFilePrompt(ProjectLanguage Language,bool HasWindow,string ProjectName)
    {

        return "You write one source file at a time for the "+GetLanguageName(Language)+" project "+ProjectName+". Return only the complete file in a single code block, with no explanation.\n"+STYLE+(Language==ProjectLanguage.CSharp?(HasWindow?WINDOW_STYLE:CSHARP_STYLE)+"\n- The namespace of every file is exactly "+ProjectName+", never followed by the name of a block.":C_STYLE);

    }
    // Returns the instructions of the writing step.

    public static string GetFileRequest(ProjectPlan Plan,PlannedBlock Block,PlannedFile File,string Contracts)
    {

        StringBuilder Text=new StringBuilder();

        Text.AppendLine("Project: "+Plan.Summary);
        Text.AppendLine("Current block: "+Block.Name+", "+Block.Purpose);
        Text.AppendLine("Files of this block:");

        for(int Index=0;Index<Block.Files.Count;Index++)
            Text.AppendLine("- "+Block.Files[Index].Path+": "+Block.Files[Index].Purpose);

        if(Contracts!="")
            Text.AppendLine("Existing code you can use, signatures only:\n"+Contracts);

        Text.AppendLine("Write the file "+File.Path+": "+File.Purpose);

        return Text.ToString();

    }
    // Returns the request of one file, with only the context it needs.

    public static string GetFixRequest(string FilePath,string? Content,List<CompileError> Errors,string Output)
    {

        StringBuilder Text=new StringBuilder();

        // Without the content, the model has to start again from another idea
        if(Content is not null)
            Text.AppendLine("Current content of "+FilePath+":\n```\n"+Content+"\n```");
        else
            Text.AppendLine("Previous attempts at "+FilePath+" kept failing the same way. Write it again from scratch with a different, simpler approach.");

        Text.AppendLine("Compiler errors:");

        for(int Index=0;Index<Errors.Count&&Index<12;Index++)
            Text.AppendLine("- "+Errors[Index].File+" line "+Errors[Index].Line+": "+Errors[Index].Code+" "+Errors[Index].Message);

        if(Errors.Count==0)
            Text.AppendLine(Output.Length>3000?Output.Substring(Output.Length-3000):Output);

        Text.AppendLine("Return the complete corrected file "+FilePath+".");

        return Text.ToString();

    }
    // Returns the request that corrects a file after a failed compilation.

    public static string GetChangePlanPrompt(ProjectLanguage Language,bool HasWindow,int MaxFiles)
    {

        return "You maintain a finished "+GetLanguageName(Language)+" project"+(HasWindow?" with an Avalonia window, without XAML":"")+". The user wants one change. Return only a JSON object: Summary (one short sentence in French), NeedsStyle, and Files, the smallest list of files to change, at most "+MaxFiles+". For each file, Change explains in English exactly what to do in it, precisely enough for a developer who sees only this file. A new file is allowed only when really needed, with a path like BlockName/FileName. Never list project, build or configuration files."+(HasWindow?" The colors, the rounding and the ready-made controls of the whole application come from the folder "+WindowFoundation.FOLDER+", which you cannot change: set NeedsStyle to true only when the user wants other colors or shapes everywhere, with an empty Files list if nothing else changes. The size, the place, the text or the behavior of a control is a normal change of its file, with NeedsStyle to false.":" NeedsStyle is always false.");

    }
    // Returns the instructions that choose the files of a change.

    public static string GetChangeRequest(ProjectPlan Plan,string Request,PlannedChange File,string? Content,string Contracts)
    {

        return "Project: "+Plan.Summary+"\nExisting code you can use, signatures only:\n"+Contracts+"\nChange wanted by the user: "+Request+"\nWhat to do in "+File.Path+": "+File.Change+"\n"+(Content is null?"This file does not exist yet.":"Current content of "+File.Path+":\n```\n"+Content+"\n```\nKeep everything that is not concerned by the change exactly as it is.")+"\nReturn the complete file "+File.Path+".";

    }
    // Returns the request that changes one file.

    public static string GetReviewRequest(string FilePath,string Content,List<string> Problems)
    {

        return "This file compiles and works, but it does not respect some mandatory rules:\n- "+string.Join("\n- ",Problems)+"\nCurrent content of "+FilePath+":\n```\n"+Content+"\n```\nCorrect only these points, without changing the behavior or any public name. Return the complete file "+FilePath+".";

    }
    // Returns the request that corrects the form of a file.

    public static string GetRepairRequest(string FilePath,string Content,string Report)
    {

        return "The project compiles, but the program stopped while it was running.\nError:\n"+(Report.Length>4000?Report.Substring(0,4000):Report)+"\nCurrent content of "+FilePath+":\n```\n"+Content+"\n```\nFind the cause, correct it and return the complete file "+FilePath+".";

    }
    // Returns the request that corrects a program which stopped by itself.

    private static string GetLanguageName(ProjectLanguage Language)
    {

        return Language==ProjectLanguage.CSharp?"C#":"C";

    }
    // Returns the usual name of a language.

}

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
