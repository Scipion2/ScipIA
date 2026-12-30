// Locates the ScipIA folders and reads or writes JSON documents safely.
using System;
using System.IO;
using System.Text.Json;

namespace ScipIA.Core.Storage;

public class AppPaths
{

    public const string MARKER_FILE="ScipIA.root";

    public string Root { get; }
    public string Models { get; }
    public string Tools { get; }
    public string Logs { get; }
    public string Projects { get; }

    // States and backups live outside Projects, so generated code can never rewrite them
    public string States { get; }
    public string Backups { get; }

    public AppPaths(string RootFolder)
    {

        Root=Path.GetFullPath(RootFolder);
        Models=Path.Combine(Root,"Modeles");
        Tools=Path.Combine(Root,"Outils");
        Logs=Path.Combine(Root,"Journaux");
        Projects=Path.Combine(Root,"Projets");
        States=Path.Combine(Logs,"Etats");
        Backups=Path.Combine(Logs,"Sauvegardes");

        Directory.CreateDirectory(Models);
        Directory.CreateDirectory(Tools);
        Directory.CreateDirectory(Projects);
        Directory.CreateDirectory(States);
        Directory.CreateDirectory(Backups);

    }
    // Builds every ScipIA path from the root folder and creates the missing folders.

    public static string GetRoot(string StartFolder)
    {

        DirectoryInfo? Folder=new DirectoryInfo(StartFolder);

        for(;Folder is not null;Folder=Folder.Parent)
        {

            if(File.Exists(Path.Combine(Folder.FullName,MARKER_FILE)))
                return Folder.FullName;

        }

        throw new DirectoryNotFoundException("Fichier "+MARKER_FILE+" introuvable au-dessus de "+StartFolder);

    }
    // Returns the closest parent folder holding the root marker.

}

public static class JsonStore
{

    private static readonly JsonSerializerOptions Options=new JsonSerializerOptions(JsonSerializerDefaults.General) { WriteIndented=true,PropertyNameCaseInsensitive=true };

    public static TValue? GetValue<TValue>(string FilePath) where TValue : class
    {

        if(!File.Exists(FilePath))
            return null;

        // Shared opening: reading a project never prevents the agent from saving it
        using FileStream Source=new FileStream(FilePath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);

        return JsonSerializer.Deserialize<TValue>(Source,Options);

    }
    // Reads a JSON document, or returns null when the file does not exist.

    public static void SetValue<TValue>(string FilePath,TValue Value)
    {

        // Written beside the target then moved, so a power cut never leaves half a file
        string TemporaryPath=FilePath+".tmp";

        File.WriteAllText(TemporaryPath,JsonSerializer.Serialize(Value,Options));
        File.Move(TemporaryPath,FilePath,true);

    }
    // Writes a JSON document in one atomic step.

}
