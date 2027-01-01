// Only access of the agent to the disk: one project folder, checked paths, saved versions.

using System;
using System.IO;
using System.Text;
using ScipIA.Core.Permissions;
using ScipIA.Core.Storage;

namespace ScipIA.Core.Workspace;

public class ProjectWorkspace
{

    // The window reads the files while the agent writes them
    internal static readonly object FILE_LOCK=new object();

    // Previous versions kept for each file, the oldest ones are deleted
    public const int MAX_BACKUPS=20;

    // Build files are absent on purpose: an MSBuild project can run any command while compiling
    private static readonly string[] ALLOWED_EXTENSIONS=[".cs",".c",".h",".md",".txt"];
    private static readonly string[] RESERVED_NAMES=["CON","PRN","AUX","NUL","COM","LPT","BIN","OBJ"];

    // Explicit table: the invariant globalization mode has no reliable accent removal
    private const string ACCENTED_LETTERS="àâäáãåçéèêëíìîïñóòôöõúùûüýÿÀÂÄÁÃÅÇÉÈÊËÍÌÎÏÑÓÒÔÖÕÚÙÛÜÝŸ";
    private const string PLAIN_LETTERS="aaaaaaceeeeiiiinooooouuuuyyAAAAAACEEEEIIIINOOOOOUUUUYY";

    private readonly AppPaths Paths;

    public string Name { get; }
    public string Folder { get; }

    public ProjectWorkspace(AppPaths Paths,string Name)
    {

        if(!IsNameValid(Name))
            throw new ArgumentException("Nom de projet invalide : "+Name);

        this.Paths=Paths;
        this.Name=Name;
        Folder=Path.Combine(Paths.Projects,Name);

    }
    // Binds the workspace to one folder of Projets, without creating it.

    public static bool IsNameValid(string Name)
    {

        if(string.IsNullOrEmpty(Name)||Name.Length>60||!char.IsAsciiLetter(Name[0]))
            return false;

        for(int Index=0;Index<Name.Length;Index++)
        {

            if(!char.IsAsciiLetterOrDigit(Name[Index])&&Name[Index]!='_')
                return false;

        }

        // COM1 and LPT1 are devices on Windows, so the digits are removed before the check
        return Array.IndexOf(RESERVED_NAMES,Name.TrimEnd('0','1','2','3','4','5','6','7','8','9').ToUpperInvariant())<0;

    }
    // Accepts only plain names, valid on Windows and Linux.

    public static string GetProjectName(string Title)
    {

        StringBuilder Text=new StringBuilder();
        bool IsWordStart=true;

        for(int Index=0;Index<Title.Length;Index++)
        {

            int Accent=ACCENTED_LETTERS.IndexOf(Title[Index]);
            char Letter=Accent<0?Title[Index]:PLAIN_LETTERS[Accent];
            bool IsKept=char.IsAsciiLetterOrDigit(Letter)||Letter=='_';

            if(IsKept)
                Text.Append(IsWordStart?char.ToUpperInvariant(Letter):Letter);

            IsWordStart=!IsKept;

        }

        string Name=Text.ToString();

        if(!IsNameValid(Name))
            throw new ArgumentException("Nom de projet impossible : \""+Title+"\". Il doit commencer par une lettre et tenir en 60 caractères.");

        return Name;

    }
    // Turns a free title such as "Projet Buzzer" into a name usable for a folder and a namespace.

    public static string GetNormalizedPath(string RelativePath)
    {

        string Normalized=(RelativePath??"").Trim().Replace('\\','/');
        string[] Parts=Normalized.Split('/');
        string Extension=Path.GetExtension(Normalized);

        if(Array.IndexOf(ALLOWED_EXTENSIONS,Extension)<0||Parts.Length>4)
            throw new UnauthorizedAccessException("Fichier refusé : "+RelativePath);

        for(int Index=0;Index<Parts.Length;Index++)
        {

            string Part=Index==Parts.Length-1?Parts[Index].Substring(0,Parts[Index].Length-Extension.Length):Parts[Index];

            if(!IsNameValid(Part))
                throw new UnauthorizedAccessException("Chemin refusé : "+RelativePath);

        }

        return Normalized;

    }
    // Returns a clean relative path, or refuses anything unusual such as "..", a drive or a hidden file.

    private string GetFullPath(string RelativePath)
    {

        string FullPath=Path.Combine(Folder,GetNormalizedPath(RelativePath).Replace('/',Path.DirectorySeparatorChar));

        // A link inside the project could lead anywhere else on the disk
        for(string? Current=FullPath;Current is not null&&Current.Length>=Folder.Length;Current=Path.GetDirectoryName(Current))
        {

            FileSystemInfo Entry=Directory.Exists(Current)?new DirectoryInfo(Current):new FileInfo(Current);

            if(Entry.LinkTarget is not null||(Entry.Exists&&Entry.Attributes.HasFlag(FileAttributes.ReparsePoint)))
                throw new UnauthorizedAccessException("Lien refusé : "+Current);

        }

        return FullPath;

    }
    // Converts a checked relative path into a full path, refusing links.

    public string? GetText(string RelativePath)
    {

        string FullPath=GetFullPath(RelativePath);

        lock(FILE_LOCK)
        {

            return File.Exists(FullPath)?File.ReadAllText(FullPath):null;

        }

    }
    // Reads a project file, or returns null when it does not exist.

    public bool IsWritten(string RelativePath)
    {

        return File.Exists(GetFullPath(RelativePath));

    }
    // Tells whether a project file exists, without opening it.

    public void SetText(string RelativePath,string Content,Batch Approved)
    {

        string Normalized=GetNormalizedPath(RelativePath);

        if(!Approved.IsFileAllowed(Normalized))
            throw new UnauthorizedAccessException("Fichier absent du lot autorisé : "+Normalized);

        string FullPath=GetFullPath(Normalized);
        Directory.CreateDirectory(Path.GetDirectoryName(FullPath)!);

        if(File.Exists(FullPath))
        {

            string BackupPath=Path.Combine(Paths.Backups,Name,Normalized+"."+DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fffffff"));
            Directory.CreateDirectory(Path.GetDirectoryName(BackupPath)!);
            SafeFile.SetDone(FullPath,()=>File.Copy(FullPath,BackupPath,true));
            SetOldBackupsDeleted(Normalized);

        }

        lock(FILE_LOCK)
        {

            SafeFile.SetDone(FullPath,()=>File.WriteAllText(FullPath,Content));

        }

    }
    // Writes a file listed in the approved batch, after saving its previous version.

    private void SetOldBackupsDeleted(string Normalized)
    {

        string BackupFolder=Path.GetDirectoryName(Path.Combine(Paths.Backups,Name,Normalized))!;
        string[] Copies=Directory.GetFiles(BackupFolder,Path.GetFileName(Normalized)+".*");

        // The date is in the name, so the oldest copies come first
        Array.Sort(Copies,StringComparer.Ordinal);

        try
        {

            for(int Index=0;Index<Copies.Length-MAX_BACKUPS;Index++)
                File.Delete(Copies[Index]);

        }
        catch(Exception Error) when(Error is IOException or UnauthorizedAccessException)
        {

            // A copy opened by another program is deleted next time, the project goes on

        }

    }
    // Keeps the last versions of a file. The copies made before a change are elsewhere and stay complete.

}
