using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;

namespace MSBuildGraphHelper;

/// <summary>
/// Hashes the public surface of a managed assembly: type shapes, non-private member signatures,
/// parameter names, generic constraints and constant values. Method bodies and attributes are ignored,
/// so a body-only change keeps the hash. This is the "public API surface" check that lets dependents
/// of an assembly stay up to date (see build_solution_project.md, up-to-date checks).
/// </summary>
public static class ApiSurfaceHasher
{
    public static ApiHashReportDto HashAll(IEnumerable<string> assemblyPaths)
    {
        var report = new ApiHashReportDto();
        foreach (var path in assemblyPaths)
        {
            report.Results.Add(Hash(path));
        }

        return report;
    }

    public static ApiHashResultDto Hash(string assemblyPath)
    {
        var result = new ApiHashResultDto { Path = Path.GetFullPath(assemblyPath) };
        try
        {
            if (!File.Exists(result.Path))
            {
                result.Error = "file not found";
                return result;
            }

            using var stream = File.OpenRead(result.Path);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata)
            {
                result.Error = "not a managed assembly";
                return result;
            }

            var reader = pe.GetMetadataReader();
            var renderer = new SignatureRenderer();
            var lines = new List<string>();
            foreach (var typeHandle in reader.TypeDefinitions)
            {
                AddType(reader, renderer, typeHandle, lines);
            }

            lines.Sort(StringComparer.Ordinal);
            var text = string.Join("\n", lines);
            result.Hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        }
        catch (Exception ex)
        {
            result.Hash = null;
            result.Error = ex.Message;
        }

        return result;
    }

    private static void AddType(MetadataReader reader, SignatureRenderer renderer, TypeDefinitionHandle handle, List<string> lines)
    {
        var type = reader.GetTypeDefinition(handle);
        var simpleName = reader.GetString(type.Name);
        if (simpleName == "<Module>")
        {
            return;
        }

        if ((type.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.NestedPrivate)
        {
            return;
        }

        var typeName = renderer.DefinitionName(reader, handle);
        var kindFlags = type.Attributes & (TypeAttributes.VisibilityMask | TypeAttributes.Abstract | TypeAttributes.Sealed
            | TypeAttributes.Interface | TypeAttributes.SequentialLayout | TypeAttributes.ExplicitLayout);
        var baseType = type.BaseType.IsNil ? string.Empty : renderer.RenderEntity(reader, type.BaseType);
        var interfaces = type.GetInterfaceImplementations()
            .Select(h => renderer.RenderEntity(reader, reader.GetInterfaceImplementation(h).Interface))
            .OrderBy(s => s, StringComparer.Ordinal);

        lines.Add($"T|{typeName}|{(int)kindFlags}|base:{baseType}|ifaces:{string.Join(",", interfaces)}|gp:{renderer.GenericParameters(reader, type.GetGenericParameters())}");

        foreach (var methodHandle in type.GetMethods())
        {
            AddMethod(reader, renderer, typeName, methodHandle, lines);
        }

        foreach (var fieldHandle in type.GetFields())
        {
            AddField(reader, renderer, typeName, fieldHandle, lines);
        }

        foreach (var propertyHandle in type.GetProperties())
        {
            // Property types are covered by their accessor signatures; the name is kept for completeness.
            lines.Add($"P|{typeName}|{reader.GetString(reader.GetPropertyDefinition(propertyHandle).Name)}");
        }
    }

    private static void AddMethod(MetadataReader reader, SignatureRenderer renderer, string typeName, MethodDefinitionHandle handle, List<string> lines)
    {
        var method = reader.GetMethodDefinition(handle);
        var access = method.Attributes & MethodAttributes.MemberAccessMask;
        if (access == MethodAttributes.Private || access == MethodAttributes.PrivateScope)
        {
            return;
        }

        var name = reader.GetString(method.Name);
        var flags = method.Attributes & (MethodAttributes.Static | MethodAttributes.Virtual | MethodAttributes.Abstract
            | MethodAttributes.Final | MethodAttributes.NewSlot);
        var signature = method.DecodeSignature(renderer, null);
        var parameterNames = method.GetParameters()
            .Select(h => reader.GetParameter(h))
            .Where(p => p.SequenceNumber > 0)
            .OrderBy(p => p.SequenceNumber)
            .Select(p => reader.GetString(p.Name));

        lines.Add($"M|{typeName}|{(int)access}|{(int)flags}|{name}|gp:{renderer.GenericParameters(reader, method.GetGenericParameters())}|({string.Join(",", signature.ParameterTypes)})|ret:{signature.ReturnType}|pn:{string.Join(",", parameterNames)}");
    }

    private static void AddField(MetadataReader reader, SignatureRenderer renderer, string typeName, FieldDefinitionHandle handle, List<string> lines)
    {
        var field = reader.GetFieldDefinition(handle);
        var access = field.Attributes & FieldAttributes.FieldAccessMask;
        if (access == FieldAttributes.Private || access == FieldAttributes.PrivateScope)
        {
            return;
        }

        var name = reader.GetString(field.Name);
        var flags = field.Attributes & (FieldAttributes.Static | FieldAttributes.InitOnly | FieldAttributes.Literal);
        var fieldType = field.DecodeSignature(renderer, null);
        var constant = string.Empty;
        if ((field.Attributes & FieldAttributes.Literal) != 0)
        {
            var constantHandle = field.GetDefaultValue();
            if (!constantHandle.IsNil)
            {
                constant = Convert.ToHexString(reader.GetBlobBytes(reader.GetConstant(constantHandle).Value));
            }
        }

        lines.Add($"F|{typeName}|{(int)access}|{(int)flags}|{name}|{fieldType}|const:{constant}");
    }

    /// <summary>Renders signature types as stable strings (type names, arrays, generics, modifiers).</summary>
    private sealed class SignatureRenderer : ISignatureTypeProvider<string, object?>
    {
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
            => DefinitionName(reader, handle);

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
            => ReferenceName(reader, handle);

        public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
            => reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

        public string GetSZArrayType(string elementType) => elementType + "[]";

        public string GetArrayType(string elementType, ArrayShape shape)
            => elementType + "[" + new string(',', Math.Max(0, shape.Rank - 1)) + "]";

        public string GetByReferenceType(string elementType) => elementType + "&";

        public string GetPointerType(string elementType) => elementType + "*";

        public string GetPinnedType(string elementType) => elementType + "^pinned";

        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments)
            => genericType + "<" + string.Join(",", typeArguments) + ">";

        public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index;

        public string GetGenericTypeParameter(object? genericContext, int index) => "!" + index;

        public string GetFunctionPointerType(MethodSignature<string> signature)
            => "fnptr(" + string.Join(",", signature.ParameterTypes) + ")->" + signature.ReturnType;

        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired)
            => (isRequired ? "modreq(" : "modopt(") + modifier + ")" + unmodifiedType;

        public string RenderEntity(MetadataReader reader, EntityHandle handle)
        {
            switch (handle.Kind)
            {
                case HandleKind.TypeDefinition:
                    return DefinitionName(reader, (TypeDefinitionHandle)handle);
                case HandleKind.TypeReference:
                    return ReferenceName(reader, (TypeReferenceHandle)handle);
                case HandleKind.TypeSpecification:
                    return reader.GetTypeSpecification((TypeSpecificationHandle)handle).DecodeSignature(this, null);
                default:
                    return "?" + handle.Kind;
            }
        }

        public string GenericParameters(MetadataReader reader, GenericParameterHandleCollection handles)
        {
            return string.Join(";", handles.Select(h =>
            {
                var parameter = reader.GetGenericParameter(h);
                var constraints = parameter.GetConstraints()
                    .Select(c => RenderEntity(reader, reader.GetGenericParameterConstraint(c).Type))
                    .OrderBy(s => s, StringComparer.Ordinal);
                return $"{parameter.Index}:{reader.GetString(parameter.Name)}:{(int)parameter.Attributes}:[{string.Join(",", constraints)}]";
            }));
        }

        public string DefinitionName(MetadataReader reader, TypeDefinitionHandle handle)
        {
            var definition = reader.GetTypeDefinition(handle);
            var name = reader.GetString(definition.Name);
            var declaring = definition.GetDeclaringType();
            if (!declaring.IsNil)
            {
                return DefinitionName(reader, declaring) + "+" + name;
            }

            var ns = reader.GetString(definition.Namespace);
            return string.IsNullOrEmpty(ns) ? name : ns + "." + name;
        }

        public string ReferenceName(MetadataReader reader, TypeReferenceHandle handle)
        {
            var reference = reader.GetTypeReference(handle);
            var name = reader.GetString(reference.Name);
            if (reference.ResolutionScope.Kind == HandleKind.TypeReference)
            {
                var outer = MetadataTokens.TypeReferenceHandle(MetadataTokens.GetRowNumber(reference.ResolutionScope));
                return ReferenceName(reader, outer) + "+" + name;
            }

            var ns = reader.GetString(reference.Namespace);
            return string.IsNullOrEmpty(ns) ? name : ns + "." + name;
        }
    }
}
