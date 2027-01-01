// Tells in which namespace a type or an extension method is, by reading the libraries without loading them.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace ScipIA.Core.Compilers;

public class NamespaceIndex
{

    private static readonly object CACHE_LOCK=new object();
    private static readonly Dictionary<string,NamespaceIndex> KNOWN=new Dictionary<string,NamespaceIndex>();

    private readonly Dictionary<string,SortedSet<string>> Types=new Dictionary<string,SortedSet<string>>(StringComparer.Ordinal);
    private readonly Dictionary<string,SortedSet<string>> Extensions=new Dictionary<string,SortedSet<string>>(StringComparer.Ordinal);

    private NamespaceIndex(string? LibraryFolder)
    {

        SetFolderRead(Path.GetDirectoryName(typeof(object).Assembly.Location),"System*.dll");
        SetFolderRead(LibraryFolder,"Avalonia*.dll");

    }
    // Reads the libraries of .NET, and those of the interface for a project with a window.

    public static NamespaceIndex GetIndex(string? LibraryFolder)
    {

        lock(CACHE_LOCK)
        {

            string Key=LibraryFolder??"";

            if(!KNOWN.TryGetValue(Key,out NamespaceIndex? Index))
            {

                Index=new NamespaceIndex(LibraryFolder);
                KNOWN[Key]=Index;

            }

            return Index;

        }

    }
    // Returns the index of a set of libraries, read only once.

    public List<string> GetTypeNamespaces(string Name)
    {

        return Types.TryGetValue(Name,out SortedSet<string>? Found)?new List<string>(Found):new List<string>();

    }
    // Returns the namespaces that contain a type of this name.

    public List<string> GetExtensionNamespaces(string Name)
    {

        return Extensions.TryGetValue(Name,out SortedSet<string>? Found)?new List<string>(Found):new List<string>();

    }
    // Returns the namespaces that contain an extension method of this name.

    private void SetFolderRead(string? Folder,string Pattern)
    {

        if(string.IsNullOrEmpty(Folder)||!Directory.Exists(Folder))
            return;

        string[] Files=Directory.GetFiles(Folder,Pattern);

        for(int Index=0;Index<Files.Length;Index++)
        {

            try
            {

                using FileStream Source=new FileStream(Files[Index],FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                using PEReader Library=new PEReader(Source);

                if(Library.HasMetadata)
                    SetLibraryRead(Library.GetMetadataReader());

            }
            catch(Exception Error) when(Error is BadImageFormatException or IOException or UnauthorizedAccessException)
            {

                // A library that cannot be read only makes the help less complete

            }

        }

    }
    // Reads every library of a folder.

    private void SetLibraryRead(MetadataReader Reader)
    {

        // These collections have no index, so their enumerator is used in a for loop
        for(TypeDefinitionHandleCollection.Enumerator Handles=Reader.TypeDefinitions.GetEnumerator();Handles.MoveNext();)
        {

            TypeDefinition Definition=Reader.GetTypeDefinition(Handles.Current);
            string Namespace=Reader.GetString(Definition.Namespace);

            if((Definition.Attributes&TypeAttributes.VisibilityMask)!=TypeAttributes.Public||!IsUseful(Namespace))
                continue;

            // List<T> is stored as List`1
            SetAdded(Types,Reader.GetString(Definition.Name).Split('`')[0],Namespace);

            // Extension methods only exist in static classes, which are abstract and sealed
            if((Definition.Attributes&(TypeAttributes.Abstract|TypeAttributes.Sealed))==(TypeAttributes.Abstract|TypeAttributes.Sealed))
                SetExtensionsRead(Reader,Definition,Namespace);

        }

    }
    // Notes the public types of a library.

    private void SetExtensionsRead(MetadataReader Reader,TypeDefinition Definition,string Namespace)
    {

        for(MethodDefinitionHandleCollection.Enumerator Handles=Definition.GetMethods().GetEnumerator();Handles.MoveNext();)
        {

            MethodDefinition Method=Reader.GetMethodDefinition(Handles.Current);

            if((Method.Attributes&MethodAttributes.MemberAccessMask)==MethodAttributes.Public&&IsExtension(Reader,Method))
                SetAdded(Extensions,Reader.GetString(Method.Name),Namespace);

        }

    }
    // Notes the extension methods of a static class.

    private static bool IsExtension(MetadataReader Reader,MethodDefinition Method)
    {

        for(CustomAttributeHandleCollection.Enumerator Handles=Method.GetCustomAttributes().GetEnumerator();Handles.MoveNext();)
        {

            EntityHandle Constructor=Reader.GetCustomAttribute(Handles.Current).Constructor;
            string Name="";

            if(Constructor.Kind==HandleKind.MethodDefinition)
                Name=Reader.GetString(Reader.GetTypeDefinition(Reader.GetMethodDefinition((MethodDefinitionHandle)Constructor).GetDeclaringType()).Name);

            if(Constructor.Kind==HandleKind.MemberReference)
            {

                EntityHandle Parent=Reader.GetMemberReference((MemberReferenceHandle)Constructor).Parent;

                if(Parent.Kind==HandleKind.TypeReference)
                    Name=Reader.GetString(Reader.GetTypeReference((TypeReferenceHandle)Parent).Name);

            }

            if(Name=="ExtensionAttribute")
                return true;

        }

        return false;

    }
    // Tells whether a method is an extension method, by its attribute.

    private static bool IsUseful(string Namespace)
    {

        return Namespace=="System"||Namespace=="Avalonia"||Namespace.StartsWith("System.",StringComparison.Ordinal)||Namespace.StartsWith("Avalonia.",StringComparison.Ordinal);

    }
    // Leaves out the internal namespaces of the libraries.

    private static void SetAdded(Dictionary<string,SortedSet<string>> Target,string Name,string Namespace)
    {

        if(!Target.TryGetValue(Name,out SortedSet<string>? Found))
        {

            Found=new SortedSet<string>(StringComparer.Ordinal);
            Target[Name]=Found;

        }

        Found.Add(Namespace);

    }
    // Adds a namespace to a name.

}
