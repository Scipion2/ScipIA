// Keeps the memories on the disk, one file per project.

using System;
using System.IO;
using System.Text.Json;
using ScipIA.Core.Storage;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Memory;

public class MemoryStore
{

    // No project can have this name, a name starts with a letter
    private const string GENERAL_NAME="_generale";
    private const int MAX_TEXT_LENGTH=8000;

    private readonly string Folder;

    public MemoryStore(AppPaths Paths)
    {

        Folder=Path.Combine(Paths.Logs,"Memoires");
        Directory.CreateDirectory(Folder);

    }
    // Prepares the folder.

    private string GetPath(string Name,string Extension)
    {

        if(Name!=""&&!ProjectWorkspace.IsNameValid(Name))
            throw new ArgumentException("Nom de projet invalide : "+Name);

        return Path.Combine(Folder,(Name==""?GENERAL_NAME:Name)+Extension);

    }
    // Returns a file of the memory. An empty name is the general conversation.

    public ProjectMemory GetMemory(string Name)
    {

        try
        {

            return JsonStore.GetValue<ProjectMemory>(GetPath(Name,".json"))??new ProjectMemory();

        }
        catch(JsonException)
        {

            // A damaged memory must not prevent ScipIA from answering, the full text stays in the archive
            return new ProjectMemory();

        }

    }
    // Reads a memory, empty when nothing was said.

    public void SetMemory(string Name,ProjectMemory Memory)
    {

        JsonStore.SetValue(GetPath(Name,".json"),Memory);

    }
    // Writes a memory.

    public ProjectMemory SetExchangeAdded(string Name,string Question,string Answer)
    {

        ProjectMemory Memory=GetMemory(Name);
        DateTime Now=DateTime.Now;
        string ArchivePath=GetPath(Name,".txt");
        Memory.Exchanges.Add(new MemoryExchange { Time=Now,Question=GetShortened(Question),Answer=GetShortened(Answer) });
        SetMemory(Name,Memory);

        // Never summed up: it allows the user to check what the summary says
        SafeFile.SetDone(ArchivePath,()=>File.AppendAllText(ArchivePath,"["+Now.ToString("yyyy-MM-dd HH:mm")+"] Toi :\n"+Question+"\n\nScipIA :\n"+Answer+"\n\n"));

        return Memory;

    }
    // Adds an exchange to the memory, and to the full archive.

    private static string GetShortened(string Text)
    {

        return Text.Length>MAX_TEXT_LENGTH?Text.Substring(0,MAX_TEXT_LENGTH)+"\n[...]":Text;

    }
    // Avoids one huge text filling the whole memory.

    public void SetForgotten(string Name)
    {

        SafeFile.SetDone(GetPath(Name,".json"),()=>File.Delete(GetPath(Name,".json")));
        SafeFile.SetDone(GetPath(Name,".txt"),()=>File.Delete(GetPath(Name,".txt")));

    }
    // Erases a memory and its archive.

}
