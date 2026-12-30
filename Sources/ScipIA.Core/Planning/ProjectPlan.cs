// Plan of a project, in small blocks light enough for a local model.

using System;
using System.Collections.Generic;

namespace ScipIA.Core.Planning;

public class PlannedFile
{

    public string Path { get; set; }="";
    public string Purpose { get; set; }="";

}

public class PlannedBlock
{

    public string Name { get; set; }="";
    public string Purpose { get; set; }="";
    public List<string> DependsOn { get; set; }=new List<string>();
    public List<PlannedFile> Files { get; set; }=new List<PlannedFile>();

}

public class ProjectPlan
{

    public string Summary { get; set; }="";
    public List<PlannedBlock> Blocks { get; set; }=new List<PlannedBlock>();

    public PlannedBlock? GetBlock(string Name)
    {

        for(int Index=0;Index<Blocks.Count;Index++)
        {

            if(Blocks[Index].Name==Name)
                return Blocks[Index];

        }

        return null;

    }
    // Finds a block by its name.

    public List<PlannedFile> GetFiles()
    {

        List<PlannedFile> Files=new List<PlannedFile>();

        for(int Index=0;Index<Blocks.Count;Index++)
            Files.AddRange(Blocks[Index].Files);

        return Files;

    }
    // Lists the files of every block, in order.

}
