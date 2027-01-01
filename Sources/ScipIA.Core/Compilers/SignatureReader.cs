// Writes the types found in the metadata of a library the way they appear in C# code.

using System;
using System.Collections.Immutable;
using System.Reflection.Metadata;

namespace ScipIA.Core.Compilers;

public class SignatureReader : ISignatureTypeProvider<string,object?>
{

    public string GetPrimitiveType(PrimitiveTypeCode Code)
    {

        return Code switch
        {

            PrimitiveTypeCode.Void=>"void",
            PrimitiveTypeCode.Boolean=>"bool",
            PrimitiveTypeCode.Int32=>"int",
            PrimitiveTypeCode.Int64=>"long",
            PrimitiveTypeCode.Double=>"double",
            PrimitiveTypeCode.Single=>"float",
            PrimitiveTypeCode.String=>"string",
            PrimitiveTypeCode.Object=>"object",
            PrimitiveTypeCode.Byte=>"byte",
            PrimitiveTypeCode.Char=>"char",
            _=>Code.ToString()

        };

    }
    // Returns the C# keyword of a basic type.

    public string GetTypeFromDefinition(MetadataReader Reader,TypeDefinitionHandle Handle,byte RawKind)
    {

        return GetShortName(Reader.GetString(Reader.GetTypeDefinition(Handle).Name));

    }
    // Returns the name of a type of the same library.

    public string GetTypeFromReference(MetadataReader Reader,TypeReferenceHandle Handle,byte RawKind)
    {

        return GetShortName(Reader.GetString(Reader.GetTypeReference(Handle).Name));

    }
    // Returns the name of a type of another library.

    public string GetTypeFromSpecification(MetadataReader Reader,object? Context,TypeSpecificationHandle Handle,byte RawKind)
    {

        return Reader.GetTypeSpecification(Handle).DecodeSignature(this,Context);

    }
    // Returns the name of a built type, such as a list of texts.

    public string GetGenericInstantiation(string GenericType,ImmutableArray<string> Arguments)
    {

        return GenericType=="Nullable"?Arguments[0]+"?":GenericType+"<"+string.Join(",",Arguments)+">";

    }
    // Writes List<string>, or int? for an optional value.

    public string GetSZArrayType(string Element)
    {

        return Element+"[]";

    }
    // Writes a simple array.

    public string GetArrayType(string Element,ArrayShape Shape)
    {

        return Element+"["+new string(',',Shape.Rank-1)+"]";

    }
    // Writes an array with several dimensions.

    public string GetByReferenceType(string Element)
    {

        return "ref "+Element;

    }
    // Writes a parameter given by reference.

    public string GetPointerType(string Element)
    {

        return Element+"*";

    }
    // Writes a pointer.

    public string GetGenericMethodParameter(object? Context,int Index)
    {

        return Index==0?"T":"T"+Index;

    }
    // Writes the free type of a function.

    public string GetGenericTypeParameter(object? Context,int Index)
    {

        return Index==0?"T":"T"+Index;

    }
    // Writes the free type of a class.

    public string GetModifiedType(string Modifier,string Unmodified,bool IsRequired)
    {

        return Unmodified;

    }
    // Ignores the technical marks that C# does not show.

    public string GetPinnedType(string Element)
    {

        return Element;

    }
    // Ignores a technical mark that C# does not show.

    public string GetFunctionPointerType(MethodSignature<string> Signature)
    {

        return "delegate*";

    }
    // Writes a pointer to a function, never used in generated code.

    private static string GetShortName(string Name)
    {

        return Name.Split('`')[0];

    }
    // List<T> is stored as List`1.

}
