// Files written by ScipIA itself in every application with a window: start, style and libraries.

using System;
using System.IO;
using System.Text;
using ScipIA.Core.Planning;
using ScipIA.Core.Storage;

namespace ScipIA.Core.Compilers;

public static class WindowFoundation
{

    public const string FOLDER="Socle";
    public const string ENTRY_FILE="MainWindow.cs";

    // What the model may use from the foundation, signatures only
    public const string CONTRACT=
        "// Socle/AppStyle.cs, written by ScipIA, already available in the same namespace\n"
        +"public static class AppStyle\n"
        +"public static IBrush Background,Surface,Text,MutedText,Accent,AccentText\n"
        +"public static CornerRadius Rounding\n"
        +"public const double SPACING=12, PADDING=16, TITLE_SIZE=26, SUBTITLE_SIZE=18, TEXT_SIZE=15\n"
        +"public static TextBlock GetTitle(string Content)\n"
        +"public static TextBlock GetSubtitle(string Content)\n"
        +"public static TextBlock GetText(string Content)\n"
        +"public static TextBlock GetMutedText(string Content)\n"
        +"public static Button GetButton(string Content,bool IsPrimary=false)\n"
        +"public static Border GetCard(Control Content)\n"
        +ActionFoundation.CONTRACT;

    public static string? GetLibraryFolder(AppPaths Paths)
    {

        // The libraries of ScipIA itself serve the projects, so nothing has to be downloaded
        string[] Folders=[AppContext.BaseDirectory,Path.Combine(Paths.Root,"App",OperatingSystem.IsWindows()?"Windows":"Linux")];

        for(int Index=0;Index<Folders.Length;Index++)
        {

            if(File.Exists(Path.Combine(Folders[Index],"Avalonia.Desktop.dll")))
                return Folders[Index];

        }

        return null;

    }
    // Finds the interface libraries, or returns null when they are missing.

    public static string GetLibraryItems(string LibraryFolder,string ProjectFolder)
    {

        string From=Path.GetRelativePath(ProjectFolder,LibraryFolder).TrimEnd(Path.DirectorySeparatorChar);
        string Native=OperatingSystem.IsWindows()?"libSkiaSharp.dll;libHarfBuzzSharp.dll;av_libglesv2.dll":"libSkiaSharp.so;libHarfBuzzSharp.so";
        string NativeFolder=Path.Combine("runtimes",OperatingSystem.IsWindows()?"win-x64":"linux-x64","native");
        StringBuilder Text=new StringBuilder();
        string[] Managed=["Avalonia*.dll","SkiaSharp.dll","HarfBuzzSharp.dll","MicroCom.Runtime.dll","Tmds.DBus.Protocol.dll"];
        string[] Natives=Native.Split(';');

        Text.AppendLine("  <!-- Libraries shipped with ScipIA. Elsewhere, replace this group by the packages Avalonia.Desktop and Avalonia.Themes.Fluent. -->");
        Text.AppendLine("  <ItemGroup>");

        for(int Index=0;Index<Managed.Length;Index++)
            Text.AppendLine("    <Reference Include=\""+GetEscaped(Path.Combine(From,Managed[Index]))+"\" />");

        for(int Index=0;Index<Natives.Length;Index++)
        {

            string Place=File.Exists(Path.Combine(LibraryFolder,Natives[Index]))?From:Path.Combine(From,NativeFolder);
            Text.AppendLine("    <None Include=\""+GetEscaped(Path.Combine(Place,Natives[Index]))+"\" CopyToOutputDirectory=\"PreserveNewest\" Link=\""+Natives[Index]+"\" Visible=\"false\" />");

        }

        Text.AppendLine("  </ItemGroup>");

        return Text.ToString();

    }
    // Returns the part of the project file that uses the libraries.

    private static string GetEscaped(string Value)
    {

        return Value.Replace("&","&amp;").Replace("\"","&quot;").Replace("<","&lt;");

    }
    // Writes a path safely in the project file.

    public static void SetWritten(string ProjectFolder,string ProjectName,ProjectStyle Style,bool HasEntry)
    {

        // The colors come from the disk: checked again, because they become source code
        ProjectStyle Safe=StyleChecker.GetCorrected(Style)??StyleChecker.GetDefaults()[0];
        string Folder=Path.Combine(ProjectFolder,FOLDER);
        string StartPath=Path.Combine(Folder,"AppStart.cs");
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder,"AppStyle.cs"),GetStyleText(ProjectName,Safe));
        File.WriteAllText(Path.Combine(Folder,ActionFoundation.FILE_NAME),ActionFoundation.GetActionsText(ProjectName));

        // The start needs the main window, which comes with the last block
        if(HasEntry)
            File.WriteAllText(StartPath,GetStartText(ProjectName,Safe));
        else if(File.Exists(StartPath))
            File.Delete(StartPath);

    }
    // Writes the foundation before each compilation.

    private static string GetStartText(string ProjectName,ProjectStyle Style)
    {

        return """
// Starts the application and applies its style. Written by ScipIA, replaced at each compilation.
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace @NAME@;

public class AppStart : Application
{

    [STAThread]
    public static int Main(string[] Arguments)
    {

        try
        {

            return AppBuilder.Configure<AppStart>().UsePlatformDetect().StartWithClassicDesktopLifetime(Arguments);

        }
        catch(Exception Error)
        {

            // Read by ScipIA, which can then offer a correction
            Console.Error.WriteLine(Error);

            return 1;

        }

    }
    // Runs the window until it closes.

    public override void Initialize()
    {

        ThemeVariant Variant=ThemeVariant.@VARIANT@;
        FluentTheme Theme=new FluentTheme();
        Theme.Palettes[Variant]=new ColorPaletteResources { Accent=Color.Parse("@ACCENT@"),RegionColor=Color.Parse("@BACKGROUND@") };
        RequestedThemeVariant=Variant;

        // The theme would write in white on every accent color, even a light one
        string[] States=["","PointerOver","Pressed"];

        for(int Index=0;Index<States.Length;Index++)
            Resources["AccentButtonForeground"+States[Index]]=AppStyle.AccentText;

        Styles.Add(Theme);

        Style Window=new Style(Selected=>Selected.Is<Window>());
        Window.Setters.Add(new Setter(Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty,AppStyle.Background));
        Window.Setters.Add(new Setter(Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty,AppStyle.Text));
        Window.Setters.Add(new Setter(Avalonia.Controls.Primitives.TemplatedControl.FontSizeProperty,AppStyle.TEXT_SIZE));
        Styles.Add(Window);
        SetRounded<Button>();
        SetRounded<TextBox>();
        SetRounded<ComboBox>();
        SetRounded<NumericUpDown>();

    }
    // Applies the colors and shapes chosen for the project.

    private void SetRounded<TControl>() where TControl : Avalonia.Controls.Primitives.TemplatedControl
    {

        Style Shape=new Style(Selected=>Selected.OfType<TControl>());
        Shape.Setters.Add(new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty,AppStyle.Rounding));
        Shape.Setters.Add(new Setter(Avalonia.Layout.Layoutable.MinHeightProperty,40.0));
        Styles.Add(Shape);

    }
    // Gives the same shape to every control of a kind.

    public override void OnFrameworkInitializationCompleted()
    {

        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime Desktop)
            Desktop.MainWindow=new MainWindow();

        base.OnFrameworkInitializationCompleted();

    }
    // Opens the main window.

}
""".Replace("@NAME@",ProjectName).Replace("@VARIANT@",StyleChecker.IsDark(Style)?"Dark":"Light").Replace("@ACCENT@",Style.Accent).Replace("@BACKGROUND@",Style.Background);

    }
    // Returns the start file.

    private static string GetStyleText(string ProjectName,ProjectStyle Style)
    {

        return """
// Colors, sizes and ready-made controls of the application. Written by ScipIA, replaced at each compilation.
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace @NAME@;

public static class AppStyle
{

    public const double SPACING=12;
    public const double PADDING=16;
    public const double TITLE_SIZE=26;
    public const double SUBTITLE_SIZE=18;
    public const double TEXT_SIZE=15;

    public static readonly IBrush Background=GetBrush("@BACKGROUND@");
    public static readonly IBrush Surface=GetBrush("@SURFACE@");
    public static readonly IBrush Text=GetBrush("@TEXT@");
    public static readonly IBrush MutedText=GetBrush("@MUTED@");
    public static readonly IBrush Accent=GetBrush("@ACCENT@");
    public static readonly IBrush AccentText=GetBrush("@ACCENTTEXT@");
    public static readonly CornerRadius Rounding=new CornerRadius(@ROUNDING@);

    private static IBrush GetBrush(string Code)
    {

        return new SolidColorBrush(Color.Parse(Code)).ToImmutable();

    }
    // Creates a brush from a color code.

    private static TextBlock GetTextBlock(string Content,double Size,FontWeight Weight,IBrush Color)
    {

        return new TextBlock { Text=Content,FontSize=Size,FontWeight=Weight,Foreground=Color,TextWrapping=TextWrapping.Wrap };

    }
    // Creates a text that wraps.

    public static TextBlock GetTitle(string Content)
    {

        return GetTextBlock(Content,TITLE_SIZE,FontWeight.Bold,Text);

    }
    // Returns a page title.

    public static TextBlock GetSubtitle(string Content)
    {

        return GetTextBlock(Content,SUBTITLE_SIZE,FontWeight.SemiBold,Text);

    }
    // Returns a section title.

    public static TextBlock GetText(string Content)
    {

        return GetTextBlock(Content,TEXT_SIZE,FontWeight.Normal,Text);

    }
    // Returns a normal text.

    public static TextBlock GetMutedText(string Content)
    {

        return GetTextBlock(Content,TEXT_SIZE,FontWeight.Normal,MutedText);

    }
    // Returns a secondary text.

    public static Button GetButton(string Content,bool IsPrimary=false)
    {

        Button Result=new Button { Content=Content,Padding=new Thickness(PADDING,8),HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center };

        // This class of the theme brings the accent color, also under the mouse
        if(IsPrimary)
            Result.Classes.Add("accent");

        return Result;

    }
    // Returns a button, the primary one carries the main action.

    public static Border GetCard(Control Content)
    {

        return new Border { Background=Surface,CornerRadius=Rounding,Padding=new Thickness(PADDING),Child=Content };

    }
    // Returns a framed area.

}
""".Replace("@NAME@",ProjectName).Replace("@BACKGROUND@",Style.Background).Replace("@SURFACE@",Style.Surface).Replace("@TEXT@",Style.Text).Replace("@MUTED@",Style.MutedText).Replace("@ACCENT@",Style.Accent).Replace("@ACCENTTEXT@",Style.AccentText).Replace("@ROUNDING@",Style.Rounding.ToString());

    }
    // Returns the style file.

}
