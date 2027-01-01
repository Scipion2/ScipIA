// Knows the types of .NET and Avalonia with their members, by reading the libraries without loading them.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace ScipIA.Core.Compilers;

public class LibraryIndex
{

    // Their members exist on every object and explain nothing
    private static readonly string[] COMMON_PARENTS=["System.Object","System.ValueType","System.Enum"];

    private const MethodAttributes ACCESS=MethodAttributes.MemberAccessMask;

    private static readonly object CACHE_LOCK=new object();
    private static readonly Dictionary<string,LibraryIndex> KNOWN=new Dictionary<string,LibraryIndex>();
    private static readonly SignatureReader Signatures=new SignatureReader();

    private readonly Dictionary<string,LibraryType> FullNames=new Dictionary<string,LibraryType>(StringComparer.Ordinal);
    private readonly Dictionary<string,List<LibraryType>> Types=new Dictionary<string,List<LibraryType>>(StringComparer.Ordinal);
    private readonly Dictionary<string,List<LibraryType>> Holders=new Dictionary<string,List<LibraryType>>(StringComparer.Ordinal);
    private readonly Dictionary<string,SortedSet<string>> Extensions=new Dictionary<string,SortedSet<string>>(StringComparer.Ordinal);

    // True for a project with a window
    public bool HasInterface { get; }

    private LibraryIndex(string? LibraryFolder)
    {

        HasInterface=LibraryFolder is not null;

        // Avalonia first: its types are the most likely in a window
        SetFolderRead(LibraryFolder,"Avalonia*.dll");
        SetFolderRead(Path.GetDirectoryName(typeof(object).Assembly.Location),"System*.dll");

    }
    // Reads the libraries of .NET, and those of the interface for a project with a window.

    public static LibraryIndex GetIndex(string? LibraryFolder)
    {

        lock(CACHE_LOCK)
        {

            string Key=LibraryFolder??"";

            if(!KNOWN.TryGetValue(Key,out LibraryIndex? Index))
            {

                Index=new LibraryIndex(LibraryFolder);
                KNOWN[Key]=Index;

            }

            return Index;

        }

    }
    // Returns the index of a set of libraries, read only once.

    //[Section Questions]

    public List<LibraryType> GetTypes(string Name)
    {

        return Types.TryGetValue(Name,out List<LibraryType>? Found)?Found:new List<LibraryType>();

    }
    // Returns the types of this name, in any namespace.

    public List<string> GetTypeNamespaces(string Name)
    {

        List<LibraryType> Found=GetTypes(Name);
        SortedSet<string> Namespaces=new SortedSet<string>(StringComparer.Ordinal);

        for(int Index=0;Index<Found.Count;Index++)
            Namespaces.Add(Found[Index].Namespace);

        return new List<string>(Namespaces);

    }
    // Returns the namespaces that contain a type of this name.

    public List<string> GetExtensionNamespaces(string Name)
    {

        return Extensions.TryGetValue(Name,out SortedSet<string>? Found)?new List<string>(Found):new List<string>();

    }
    // Returns the namespaces that contain an extension method of this name.

    public List<LibraryType> GetHolders(string MemberName)
    {

        List<LibraryType> Found=new List<LibraryType>();

        if(!Holders.TryGetValue(MemberName,out List<LibraryType>? All))
            return Found;

        for(int Index=0;Index<All.Count;Index++)
        {

            // A class that only repeats the member of its interface brings nothing new
            if(!IsInherited(All[Index],MemberName))
                Found.Add(All[Index]);

        }

        return Found;

    }
    // Returns the types that declare a member of this name.

    public List<LibraryMember> GetMembers(LibraryType Type)
    {

        List<LibraryMember> Found=new List<LibraryMember>(Type.Members);
        List<LibraryType> Parents=GetParents(Type);

        for(int Index=0;Index<Parents.Count;Index++)
            Found.AddRange(Parents[Index].Members);

        return Found;

    }
    // Returns what can be used on a type, its own members first.

    private bool IsInherited(LibraryType Type,string MemberName)
    {

        List<LibraryType> Parents=GetParents(Type);

        for(int Index=0;Index<Parents.Count;Index++)
        {

            if(Parents[Index].IsHolding(MemberName))
                return true;

        }

        return false;

    }
    // Tells whether a parent already declares a member.

    private List<LibraryType> GetParents(LibraryType Type)
    {

        List<LibraryType> Found=new List<LibraryType>();
        HashSet<string> Seen=new HashSet<string>(StringComparer.Ordinal);
        Queue<LibraryType> Waiting=new Queue<LibraryType>([Type]);

        for(;Waiting.Count>0;)
        {

            LibraryType Current=Waiting.Dequeue();

            for(int Index=0;Index<Current.Parents.Count;Index++)
            {

                if(Array.IndexOf(COMMON_PARENTS,Current.Parents[Index])<0&&Seen.Add(Current.Parents[Index])&&FullNames.TryGetValue(Current.Parents[Index],out LibraryType? Parent))
                {

                    Found.Add(Parent);
                    Waiting.Enqueue(Parent);

                }

            }

        }

        return Found;

    }
    // Returns the base types and the interfaces, the closest first.

    //[Section Reading]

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
                using PEReader Library=new PEReader(Source,PEStreamOptions.PrefetchMetadata);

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

            string StoredName=Reader.GetString(Definition.Name);
            LibraryType Type=new LibraryType { Name=StoredName.Split('`')[0],Namespace=Namespace };

            if(!FullNames.TryAdd(Namespace+"."+StoredName,Type))
                continue;

            SetParentsRead(Reader,Definition,Type);
            SetMethodsRead(Reader,Definition,Type);
            SetPropertiesRead(Reader,Definition,Type);
            SetEventsRead(Reader,Definition,Type);
            SetFieldsRead(Reader,Definition,Type);
            SetAdded(Types,Type.Name,Type);

        }

    }
    // Notes the public types of a library.

    private static void SetParentsRead(MetadataReader Reader,TypeDefinition Definition,LibraryType Type)
    {

        SetParentAdded(Reader,Definition.BaseType,Type);

        for(InterfaceImplementationHandleCollection.Enumerator Handles=Definition.GetInterfaceImplementations().GetEnumerator();Handles.MoveNext();)
            SetParentAdded(Reader,Reader.GetInterfaceImplementation(Handles.Current).Interface,Type);

    }
    // Notes the base type and the interfaces.

    private static void SetParentAdded(MetadataReader Reader,EntityHandle Handle,LibraryType Type)
    {

        if(Handle.IsNil)
            return;

        if(Handle.Kind==HandleKind.TypeDefinition)
        {

            TypeDefinition Parent=Reader.GetTypeDefinition((TypeDefinitionHandle)Handle);
            Type.Parents.Add(Reader.GetString(Parent.Namespace)+"."+Reader.GetString(Parent.Name));

        }

        if(Handle.Kind==HandleKind.TypeReference)
        {

            TypeReference Parent=Reader.GetTypeReference((TypeReferenceHandle)Handle);
            Type.Parents.Add(Reader.GetString(Parent.Namespace)+"."+Reader.GetString(Parent.Name));

        }

    }
    // Notes one parent. The generic ones are left out, their members are rarely the ones missing.

    private void SetMethodsRead(MetadataReader Reader,TypeDefinition Definition,LibraryType Type)
    {

        for(MethodDefinitionHandleCollection.Enumerator Handles=Definition.GetMethods().GetEnumerator();Handles.MoveNext();)
        {

            MethodDefinition Method=Reader.GetMethodDefinition(Handles.Current);
            string Name=Reader.GetString(Method.Name);
            bool IsConstructor=Name==".ctor";

            // The special names are those of the properties and events, read elsewhere
            if((Method.Attributes&ACCESS)!=MethodAttributes.Public||(Method.Attributes&MethodAttributes.SpecialName)!=0&&!IsConstructor||IsMarked(Reader,Method.GetCustomAttributes(),"ObsoleteAttribute"))
                continue;

            MethodSignature<string> Signature=Method.DecodeSignature(Signatures,null);
            string Arguments="("+GetArguments(Reader,Method,Signature)+")";

            if(IsConstructor)
            {

                Type.Constructors.Add("new "+Type.Name+Arguments);
                continue;

            }

            bool IsStatic=(Method.Attributes&MethodAttributes.Static)!=0;
            SetMemberAdded(Type,Name,(IsStatic?"static ":"")+Signature.ReturnType+" "+Name+(Signature.GenericParameterCount>0?"<T>":"")+Arguments);

            if(IsStatic&&IsMarked(Reader,Method.GetCustomAttributes(),"ExtensionAttribute"))
            {

                if(!Extensions.TryGetValue(Name,out SortedSet<string>? Namespaces))
                {

                    Namespaces=new SortedSet<string>(StringComparer.Ordinal);
                    Extensions[Name]=Namespaces;

                }

                Namespaces.Add(Type.Namespace);

            }

        }

    }
    // Notes the functions, the constructors and the extension methods.

    private static string GetArguments(MetadataReader Reader,MethodDefinition Method,MethodSignature<string> Signature)
    {

        string[] Arguments=new string[Signature.ParameterTypes.Length];

        for(int Index=0;Index<Arguments.Length;Index++)
            Arguments[Index]=Signature.ParameterTypes[Index];

        for(ParameterHandleCollection.Enumerator Handles=Method.GetParameters().GetEnumerator();Handles.MoveNext();)
        {

            Parameter Current=Reader.GetParameter(Handles.Current);

            // Number 0 describes the returned value
            if(Current.SequenceNumber>0&&Current.SequenceNumber<=Arguments.Length)
                Arguments[Current.SequenceNumber-1]+=" "+Reader.GetString(Current.Name)+((Current.Attributes&ParameterAttributes.Optional)!=0?"=default":"");

        }

        return string.Join(", ",Arguments);

    }
    // Writes the parameters with their names.

    private void SetPropertiesRead(MetadataReader Reader,TypeDefinition Definition,LibraryType Type)
    {

        for(PropertyDefinitionHandleCollection.Enumerator Handles=Definition.GetProperties().GetEnumerator();Handles.MoveNext();)
        {

            PropertyDefinition Property=Reader.GetPropertyDefinition(Handles.Current);
            PropertyAccessors Accessors=Property.GetAccessors();
            string Name=Reader.GetString(Property.Name);

            // Item is the technical name of an access such as List[0]
            if(!IsPublic(Reader,Accessors.Getter)||Name.Contains('.')||Name=="Item")
                continue;

            bool IsStatic=(Reader.GetMethodDefinition(Accessors.Getter).Attributes&MethodAttributes.Static)!=0;
            SetMemberAdded(Type,Name,(IsStatic?"static ":"")+Property.DecodeSignature(Signatures,null).ReturnType+" "+Name+(IsPublic(Reader,Accessors.Setter)?" { get; set; }":" { get; }"));

        }

    }
    // Notes the properties, and whether they can be changed.

    private void SetEventsRead(MetadataReader Reader,TypeDefinition Definition,LibraryType Type)
    {

        for(EventDefinitionHandleCollection.Enumerator Handles=Definition.GetEvents().GetEnumerator();Handles.MoveNext();)
        {

            EventDefinition Event=Reader.GetEventDefinition(Handles.Current);
            string Name=Reader.GetString(Event.Name);

            if(!IsPublic(Reader,Event.GetAccessors().Adder)||Name.Contains('.'))
                continue;

            string Kind=Event.Type.Kind switch
            {

                HandleKind.TypeDefinition=>Signatures.GetTypeFromDefinition(Reader,(TypeDefinitionHandle)Event.Type,0),
                HandleKind.TypeReference=>Signatures.GetTypeFromReference(Reader,(TypeReferenceHandle)Event.Type,0),
                _=>Signatures.GetTypeFromSpecification(Reader,null,(TypeSpecificationHandle)Event.Type,0)

            };

            SetMemberAdded(Type,Name,"event "+Kind+" "+Name);

        }

    }
    // Notes the events with the type of their handler.

    private void SetFieldsRead(MetadataReader Reader,TypeDefinition Definition,LibraryType Type)
    {

        for(FieldDefinitionHandleCollection.Enumerator Handles=Definition.GetFields().GetEnumerator();Handles.MoveNext();)
        {

            FieldDefinition Field=Reader.GetFieldDefinition(Handles.Current);
            string Name=Reader.GetString(Field.Name);

            // The registration fields of Avalonia only repeat the properties
            if((Field.Attributes&FieldAttributes.FieldAccessMask)!=FieldAttributes.Public||(Field.Attributes&FieldAttributes.SpecialName)!=0||Name.EndsWith("Property",StringComparison.Ordinal)||Name.EndsWith("Event",StringComparison.Ordinal))
                continue;

            SetMemberAdded(Type,Name,((Field.Attributes&FieldAttributes.Static)!=0?"static ":"")+Field.DecodeSignature(Signatures,null)+" "+Name);

        }

    }
    // Notes the constants and the values of the enumerations.

    private void SetMemberAdded(LibraryType Type,string Name,string Signature)
    {

        // Several functions can share a name, the type is then a single holder
        if(!Type.IsHolding(Name))
            SetAdded(Holders,Name,Type);

        Type.Members.Add(new LibraryMember(Name,Signature));

    }
    // Adds a member to a type and to the search by name.

    private static void SetAdded(Dictionary<string,List<LibraryType>> Target,string Name,LibraryType Type)
    {

        if(!Target.TryGetValue(Name,out List<LibraryType>? Found))
        {

            Found=new List<LibraryType>();
            Target[Name]=Found;

        }

        Found.Add(Type);

    }
    // Adds a type under a name.

    private static bool IsPublic(MetadataReader Reader,MethodDefinitionHandle Handle)
    {

        return !Handle.IsNil&&(Reader.GetMethodDefinition(Handle).Attributes&ACCESS)==MethodAttributes.Public;

    }
    // Tells whether one side of a property or of an event can be used from outside.

    private static bool IsMarked(MetadataReader Reader,CustomAttributeHandleCollection Marks,string MarkName)
    {

        for(CustomAttributeHandleCollection.Enumerator Handles=Marks.GetEnumerator();Handles.MoveNext();)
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

            if(Name==MarkName)
                return true;

        }

        return false;

    }
    // Tells whether an attribute is present, by its name.

    private static bool IsUseful(string Namespace)
    {

        return Namespace=="System"||Namespace=="Avalonia"||Namespace.StartsWith("System.",StringComparison.Ordinal)||Namespace.StartsWith("Avalonia.",StringComparison.Ordinal);

    }
    // Leaves out the internal namespaces of the libraries.

}
