// Reads and writes JSON documents, never leaving half a file.

using System;
using System.IO;
using System.Text.Json;

namespace ScipIA.Core.Storage;

public static class JsonStore
{

    // Windows refuses to replace a file while it is read, even with a shared opening
    private static readonly object FILE_LOCK=new object();

    private static readonly JsonSerializerOptions Options=new JsonSerializerOptions(JsonSerializerDefaults.General) { WriteIndented=true,PropertyNameCaseInsensitive=true };

    public static TValue? GetValue<TValue>(string FilePath) where TValue : class
    {

        lock(FILE_LOCK)
        {

            if(!File.Exists(FilePath))
                return null;

            using FileStream Source=new FileStream(FilePath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);

            return JsonSerializer.Deserialize<TValue>(Source,Options);

        }

    }
    // Reads a JSON document, or returns null when the file does not exist.

    public static void SetValue<TValue>(string FilePath,TValue Value)
    {

        // Written beside the target then moved, so a power cut never leaves half a file
        string TemporaryPath=FilePath+".tmp";

        string Text=JsonSerializer.Serialize(Value,Options);

        lock(FILE_LOCK)
        {

            SafeFile.SetDone(TemporaryPath,()=>File.WriteAllText(TemporaryPath,Text));
            SafeFile.SetDone(FilePath,()=>File.Move(TemporaryPath,FilePath,true));

        }

    }
    // Writes a JSON document in one atomic step.

}
