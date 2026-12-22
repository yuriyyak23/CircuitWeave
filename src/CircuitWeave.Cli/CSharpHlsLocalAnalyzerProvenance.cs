using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace CircuitWeave.Cli;

/// <summary>Reads declarations from the exact Analyzer bytes without loading or running an assembly.</summary>
internal static class CSharpHlsLocalAnalyzerProvenance
{
    internal sealed record Assessment(Analyzer[] Analyzers, GeneratedOutput[] Outputs);
    internal sealed record Analyzer(int Ordinal, string Path, string Sha256, string AssemblyName, Guid Mvid,
        DeclaredRole[] DeclaredRoles, AssemblyReference[] DeclaredReferences);
    internal sealed record DeclaredRole(string Type, string Role);
    internal sealed record AssemblyReference(string Name, string Version, string Culture, string PublicKeyOrToken,
        bool HasFullPublicKey);
    internal sealed record GeneratedOutput(string Path, string Sha256, string Attribution,
        string? GeneratorAssembly, string? GeneratorType, string? HintName, string? AnalyzerSha256);

    internal static Assessment Describe((string Path, string Sha256, byte[] Bytes)[] inputs,
        (string Path, string Sha256)[] outputs)
    {
        if (inputs.Length > 512 || outputs.Length > 4096)
            throw new InvalidDataException("Excessive Local Analyzer or generated output inventory.");
        Analyzer[] analyzers = inputs.Select((row, ordinal) => Inspect(row.Path, row.Sha256, row.Bytes, ordinal)).ToArray();
        var owners = analyzers
            .SelectMany(a => a.DeclaredRoles.Where(r => r.Role == "SourceGenerator").Select(r => (Analyzer: a, Role: r)))
            .ToLookup(x => (x.Analyzer.AssemblyName, x.Role.Type), x => x.Analyzer.Sha256);
        GeneratedOutput[] generated = outputs.Select(row =>
        {
            string[] parts = row.Path.Replace('\\', '/').Split('/', 3);
            if (parts.Length != 3 || parts.Any(string.IsNullOrEmpty))
                return new GeneratedOutput(row.Path, row.Sha256, "Unresolved", null, null, null, null);
            string[] pins = owners[(parts[0], parts[1])].Distinct(StringComparer.Ordinal).Take(2).ToArray();
            return new GeneratedOutput(row.Path, row.Sha256,
                pins.Length == 1 ? "MatchedDeclaredGenerator" : "Unresolved",
                parts[0], parts[1], parts[2], pins.Length == 1 ? pins[0] : null);
        }).ToArray();
        return new(analyzers, generated);
    }

    private static Analyzer Inspect(string path, string sha, byte[] bytes, int ordinal)
    {
        using var buffer = new MemoryStream(bytes, writable: false);
        using var pe = new PEReader(buffer);
        if (!pe.HasMetadata) throw new InvalidDataException("Analyzer item lacks managed metadata.");
        var metadata = pe.GetMetadataReader();
        if (!metadata.IsAssembly || metadata.TypeDefinitions.Count > 65536 ||
            metadata.AssemblyReferences.Count > 512 || metadata.CustomAttributes.Count > 131072)
            throw new InvalidDataException("Analyzer metadata exceeds the supported bounds.");
        string Name(StringHandle handle)
        {
            string value = metadata.GetString(handle);
            if (value.Length > 1024 || value.Any(char.IsControl))
                throw new InvalidDataException("Invalid Analyzer metadata name.");
            return value;
        }

        string TypeName(TypeDefinitionHandle handle)
        {
            var names = new List<string>();
            string ns = "";
            while (!handle.IsNil)
            {
                if (names.Count >= 16) throw new InvalidDataException("Analyzer type nesting exceeds the bound.");
                var type = metadata.GetTypeDefinition(handle);
                names.Add(Name(type.Name));
                ns = Name(type.Namespace);
                handle = type.GetDeclaringType();
            }
            names.Reverse();
            return (ns.Length == 0 ? "" : ns + ".") + string.Join('+', names);
        }

        List<DeclaredRole> roles = [];
        foreach (var handle in metadata.TypeDefinitions)
        {
            foreach (var attributeHandle in metadata.GetTypeDefinition(handle).GetCustomAttributes())
            {
                var attribute = metadata.GetCustomAttribute(attributeHandle);
                if (attribute.Constructor.Kind != HandleKind.MemberReference) continue;
                var member = metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
                if (member.Parent.Kind != HandleKind.TypeReference || !metadata.StringComparer.Equals(member.Name, ".ctor"))
                    continue;
                var type = metadata.GetTypeReference((TypeReferenceHandle)member.Parent);
                if (type.ResolutionScope.Kind != HandleKind.AssemblyReference ||
                    !metadata.StringComparer.Equals(metadata.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope).Name,
                        "Microsoft.CodeAnalysis"))
                    continue;
                string? role = (Name(type.Namespace), Name(type.Name)) switch
                {
                    ("Microsoft.CodeAnalysis", "GeneratorAttribute") => "SourceGenerator",
                    ("Microsoft.CodeAnalysis.Diagnostics", "DiagnosticAnalyzerAttribute") => "DiagnosticAnalyzer",
                    _ => null
                };
                if (role is null) continue;
                if (roles.Count >= 4096) throw new InvalidDataException("Analyzer role inventory exceeds the bound.");
                roles.Add(new(TypeName(handle), role));
            }
        }

        var references = metadata.AssemblyReferences.Select(handle =>
        {
            var reference = metadata.GetAssemblyReference(handle);
            if (metadata.GetBlobReader(reference.PublicKeyOrToken).Length > 1024)
                throw new InvalidDataException("Analyzer AssemblyRef key exceeds the bound.");
            return new AssemblyReference(Name(reference.Name), reference.Version.ToString(), Name(reference.Culture),
                Convert.ToHexStringLower(metadata.GetBlobBytes(reference.PublicKeyOrToken)),
                (reference.Flags & System.Reflection.AssemblyFlags.PublicKey) != 0);
        }).ToArray();
        return new(ordinal, path, sha, Name(metadata.GetAssemblyDefinition().Name),
            metadata.GetGuid(metadata.GetModuleDefinition().Mvid), roles.ToArray(), references);
    }
}
