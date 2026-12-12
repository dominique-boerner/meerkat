using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Meerkat.Platform.Plugins;

/// <summary>What an assembly says about itself in its metadata. Nothing of it is loaded or run.</summary>
/// <param name="Version">The version the assembly states.</param>
/// <param name="References">The assemblies it was built against, by name.</param>
/// <param name="Calls">What it refers to outside itself, as "Namespace.Type" or "Namespace.Type.Member".</param>
/// <param name="NativeImports">The functions of native libraries it declares, as "library!function".</param>
public sealed record AssemblyFacts(
    string Name,
    Version Version,
    IReadOnlyDictionary<string, Version> References,
    IReadOnlySet<string> Calls,
    IReadOnlySet<string> NativeImports);

public static class AssemblyInspection
{
    /// <summary>The facts of a managed assembly; null for a file that is none, such as a native library.</summary>
    public static AssemblyFacts? Read(byte[] file)
    {
        try
        {
            using var pe = new PEReader(new MemoryStream(file));
            if (!pe.HasMetadata)
            {
                return null;
            }

            var reader = pe.GetMetadataReader();
            if (!reader.IsAssembly)
            {
                return null;
            }

            var definition = reader.GetAssemblyDefinition();
            var references = new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase);
            foreach (var handle in reader.AssemblyReferences)
            {
                var reference = reader.GetAssemblyReference(handle);
                references[reader.GetString(reference.Name)] = reference.Version;
            }

            var calls = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var handle in reader.TypeReferences)
            {
                calls.Add(TypeName(reader, handle));
            }

            foreach (var handle in reader.MemberReferences)
            {
                var member = reader.GetMemberReference(handle);
                if (member.Parent.Kind == HandleKind.TypeReference)
                {
                    calls.Add($"{TypeName(reader, (TypeReferenceHandle)member.Parent)}.{reader.GetString(member.Name)}");
                }
            }

            var imports = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var handle in reader.MethodDefinitions)
            {
                var import = reader.GetMethodDefinition(handle).GetImport();
                if (!import.Module.IsNil)
                {
                    imports.Add($"{reader.GetString(reader.GetModuleReference(import.Module).Name)}!{reader.GetString(import.Name)}");
                }
            }

            return new AssemblyFacts(reader.GetString(definition.Name), definition.Version, references, calls, imports);
        }
        catch (BadImageFormatException)
        {
            return null;
        }
    }

    private static string TypeName(MetadataReader reader, TypeReferenceHandle handle)
    {
        var type = reader.GetTypeReference(handle);
        var name = reader.GetString(type.Name);

        // A nested type is named after the type it lies in.
        if (type.ResolutionScope.Kind == HandleKind.TypeReference)
        {
            return $"{TypeName(reader, (TypeReferenceHandle)type.ResolutionScope)}.{name}";
        }

        var space = reader.GetString(type.Namespace);
        return space.Length == 0 ? name : $"{space}.{name}";
    }
}
