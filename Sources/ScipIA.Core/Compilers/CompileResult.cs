// What a compilation gives back: success, or a list of errors.

using System;
using System.Collections.Generic;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Compilers;

public record CompileError(string File,int Line,string Code,string Message);

public class CompileResult
{

    public bool IsSuccess { get; set; }
    public string Output { get; set; }="";
    public List<CompileError> Errors { get; set; }=new List<CompileError>();

    public string GetSignature()
    {

        List<string> Keys=new List<string>();

        // Lines are left out: the same mistake often moves by a few lines
        for(int Index=0;Index<Errors.Count;Index++)
            Keys.Add(Errors[Index].File+"|"+Errors[Index].Code+"|"+Errors[Index].Message);

        Keys.Sort(StringComparer.Ordinal);

        return Keys.Count==0?Output:string.Join("\n",Keys);

    }
    // Returns a text identical for two compilations failing the same way.

}
