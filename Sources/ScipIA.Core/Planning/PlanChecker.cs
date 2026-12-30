// Refuses the plans that could not be built block after block.

using System;
using System.Collections.Generic;
using ScipIA.Core.Compilers;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Planning;

public static class PlanChecker
{

    public static string? SetValidated(ProjectPlan Plan,string EntryFile,int MaxFilesPerBlock,bool IsBlockModeEnabled)
    {

        HashSet<string> Names=new HashSet<string>();
        HashSet<string> Files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int EntryBlock=-1;

        if(Plan.Blocks.Count==0)
            return "The plan has no block.";

        if(!IsBlockModeEnabled&&Plan.Blocks.Count>1)
            return "The plan must have exactly one block.";

        for(int BlockIndex=0;BlockIndex<Plan.Blocks.Count;BlockIndex++)
        {

            PlannedBlock Block=Plan.Blocks[BlockIndex];

            if(!ProjectWorkspace.IsNameValid(Block.Name)||Names.Contains(Block.Name))
                return "Invalid or duplicated block name: "+Block.Name;

            if(Block.Files.Count==0)
                return "Block "+Block.Name+" has no file.";

            if(IsBlockModeEnabled&&Block.Files.Count>MaxFilesPerBlock)
                return "Block "+Block.Name+" has more than "+MaxFilesPerBlock+" files. Split it.";

            // Names holds only the previous blocks, which also makes cycles impossible
            for(int Index=0;Index<Block.DependsOn.Count;Index++)
            {

                if(!Names.Contains(Block.DependsOn[Index]))
                    return "Block "+Block.Name+" depends on "+Block.DependsOn[Index]+", which is not an earlier block.";

            }

            Names.Add(Block.Name);

            for(int Index=0;Index<Block.Files.Count;Index++)
            {

                try
                {

                    Block.Files[Index].Path=ProjectWorkspace.GetNormalizedPath(Block.Files[Index].Path);

                }
                catch(UnauthorizedAccessException)
                {

                    return "Forbidden file path: "+Block.Files[Index].Path;

                }

                // The foundation belongs to ScipIA, a second start would not even compile
                if(EntryFile==WindowFoundation.ENTRY_FILE&&(Block.Files[Index].Path.StartsWith(WindowFoundation.FOLDER+"/",StringComparison.OrdinalIgnoreCase)||Block.Files[Index].Path=="Program.cs"))
                    return "Already provided, never plan it: "+Block.Files[Index].Path;

                if(!Files.Add(Block.Files[Index].Path))
                    return "File planned twice: "+Block.Files[Index].Path;

                if(Block.Files[Index].Path==EntryFile)
                    EntryBlock=BlockIndex;

            }

        }

        return EntryBlock==Plan.Blocks.Count-1?null:"The last block must contain "+EntryFile+" at the project root.";

    }
    // Cleans the paths of a plan and returns its first problem, or null when it can be built block after block.

}
