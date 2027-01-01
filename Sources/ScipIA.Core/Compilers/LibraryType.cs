// Public type of a library, with what can be used on it.

using System;
using System.Collections.Generic;

namespace ScipIA.Core.Compilers;

public record LibraryMember(string Name,string Signature);

public class LibraryType
{

    public string Name { get; set; }="";
    public string Namespace { get; set; }="";

    // Full names of the base type and of the interfaces
    public List<string> Parents { get; }=new List<string>();

    // Declared by this type only, the parents hold the others
    public List<LibraryMember> Members { get; }=new List<LibraryMember>();
    public List<string> Constructors { get; }=new List<string>();

    public bool IsHolding(string MemberName)
    {

        for(int Index=0;Index<Members.Count;Index++)
        {

            if(Members[Index].Name==MemberName)
                return true;

        }

        return false;

    }
    // Tells whether this type itself declares a member.

}
