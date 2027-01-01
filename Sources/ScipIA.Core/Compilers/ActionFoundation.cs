// Ready-made actions given to every application with a window: clipboard, files, questions, timer and closing.

using System;

namespace ScipIA.Core.Compilers;

public static class ActionFoundation
{

    public const string FILE_NAME="AppActions.cs";

    // What the model may use, signatures only. Source is any control already in the window, usually this
    public const string CONTRACT=
        "// Socle/AppActions.cs, written by ScipIA, already available in the same namespace. Source is a control of the window, usually this\n"
        +"public static class AppActions\n"
        +"public static async Task<bool> SetTextCopiedAsync(Control Source,string Text)\n"
        +"public static void SetApplicationClosed()\n"
        +"public static async Task SetMessageShownAsync(Control Source,string Message)\n"
        +"public static async Task<bool> IsConfirmedAsync(Control Source,string Question,string AcceptText=\"Oui\",string RefuseText=\"Annuler\")\n"
        +"public static async Task<string?> GetOpenedPathAsync(Control Source,string Title,params string[] Extensions) // null when cancelled\n"
        +"public static async Task<string?> GetSavedPathAsync(Control Source,string Title,string SuggestedName) // null when cancelled\n"
        +"public static async Task<string?> GetFolderPathAsync(Control Source,string Title) // null when cancelled\n"
        +"public static DispatcherTimer GetStartedTimer(TimeSpan Interval,Action Tick) // Stop() and Start() are available\n"
        +"public static void SetOnInterface(Action Change) // from another thread\n";

    public static string GetActionsText(string ProjectName)
    {

        return """
// Usual actions of an application with a window. Written by ScipIA, replaced at each compilation.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace @NAME@;

public static class AppActions
{

    public static async Task<bool> SetTextCopiedAsync(Control Source,string Text)
    {

        IClipboard? Clipboard=TopLevel.GetTopLevel(Source)?.Clipboard;

        if(Clipboard is null)
            return false;

        await Clipboard.SetTextAsync(Text);

        return true;

    }
    // Copies a text, returns false when the clipboard is not available.

    public static void SetApplicationClosed()
    {

        // Later, so the click that asked for it ends normally
        Dispatcher.UIThread.Post(()=>
        {

            if(Application.Current?.ApplicationLifetime is IControlledApplicationLifetime Life)
                Life.Shutdown();

        });

    }
    // Closes every window and ends the application.

    public static async Task SetMessageShownAsync(Control Source,string Message)
    {

        await GetAnswerAsync(Source,Message,"OK",null);

    }
    // Shows a message and waits until it is read.

    public static async Task<bool> IsConfirmedAsync(Control Source,string Question,string AcceptText="Oui",string RefuseText="Annuler")
    {

        return await GetAnswerAsync(Source,Question,AcceptText,RefuseText);

    }
    // Asks a question. Closing the small window means no.

    private static async Task<bool> GetAnswerAsync(Control Source,string Content,string AcceptText,string? RefuseText)
    {

        if(TopLevel.GetTopLevel(Source) is not Window Owner)
            return false;

        Window Box=new Window
        {

            Title=Owner.Title,
            SizeToContent=SizeToContent.WidthAndHeight,
            MinWidth=320,
            MaxWidth=520,
            CanResize=false,
            ShowInTaskbar=false,
            WindowStartupLocation=WindowStartupLocation.CenterOwner

        };

        StackPanel Choices=new StackPanel { Orientation=Orientation.Horizontal,Spacing=AppStyle.SPACING,HorizontalAlignment=HorizontalAlignment.Right };
        Button Accept=AppStyle.GetButton(AcceptText,true);
        Accept.IsDefault=true;
        Accept.Click+=(Sender,Event)=>Box.Close(true);

        if(RefuseText is not null)
        {

            Button Refuse=AppStyle.GetButton(RefuseText);
            Refuse.IsCancel=true;
            Refuse.Click+=(Sender,Event)=>Box.Close(false);
            Choices.Children.Add(Refuse);

        }

        Choices.Children.Add(Accept);

        StackPanel Page=new StackPanel { Spacing=AppStyle.PADDING,Margin=new Thickness(AppStyle.PADDING) };
        Page.Children.Add(AppStyle.GetText(Content));
        Page.Children.Add(Choices);
        Box.Content=Page;

        return await Box.ShowDialog<bool>(Owner);

    }
    // Opens a small window over the application and returns the choice.

    public static async Task<string?> GetOpenedPathAsync(Control Source,string Title,params string[] Extensions)
    {

        IStorageProvider? Storage=TopLevel.GetTopLevel(Source)?.StorageProvider;

        if(Storage is null)
            return null;

        FilePickerOpenOptions Options=new FilePickerOpenOptions { Title=Title,AllowMultiple=false };

        if(Extensions.Length>0)
        {

            List<string> Patterns=new List<string>();

            // Accepts png, .png and *.png
            for(int Index=0;Index<Extensions.Length;Index++)
                Patterns.Add("*."+Extensions[Index].TrimStart('*','.'));

            Options.FileTypeFilter=[new FilePickerFileType(string.Join(", ",Patterns)) { Patterns=Patterns }];

        }

        IReadOnlyList<IStorageFile> Files=await Storage.OpenFilePickerAsync(Options);

        return Files.Count==0?null:Files[0].TryGetLocalPath();

    }
    // Asks the user for an existing file.

    public static async Task<string?> GetSavedPathAsync(Control Source,string Title,string SuggestedName)
    {

        IStorageProvider? Storage=TopLevel.GetTopLevel(Source)?.StorageProvider;

        if(Storage is null)
            return null;

        IStorageFile? Target=await Storage.SaveFilePickerAsync(new FilePickerSaveOptions { Title=Title,SuggestedFileName=SuggestedName,ShowOverwritePrompt=true });

        return Target?.TryGetLocalPath();

    }
    // Asks the user where to save a file.

    public static async Task<string?> GetFolderPathAsync(Control Source,string Title)
    {

        IStorageProvider? Storage=TopLevel.GetTopLevel(Source)?.StorageProvider;

        if(Storage is null)
            return null;

        IReadOnlyList<IStorageFolder> Folders=await Storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title=Title,AllowMultiple=false });

        return Folders.Count==0?null:Folders[0].TryGetLocalPath();

    }
    // Asks the user for a folder.

    public static DispatcherTimer GetStartedTimer(TimeSpan Interval,Action Tick)
    {

        DispatcherTimer Timer=new DispatcherTimer { Interval=Interval };
        Timer.Tick+=(Sender,Event)=>Tick();
        Timer.Start();

        return Timer;

    }
    // Repeats an action that can change the window.

    public static void SetOnInterface(Action Change)
    {

        if(Dispatcher.UIThread.CheckAccess())
            Change();
        else
            Dispatcher.UIThread.Post(Change);

    }
    // Changes the window safely, whatever the current thread.

}
""".Replace("@NAME@",ProjectName);

    }
    // Returns the source file of the actions.

}
