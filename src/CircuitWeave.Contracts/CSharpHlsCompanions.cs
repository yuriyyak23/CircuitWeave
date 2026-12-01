namespace CircuitWeave.Contracts;

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text;

/// <summary>CircuitWeave-owned metadata kept separate from imported Golden C# source.</summary>
public sealed record CSharpHlsCompanionSetV1(
    string SchemaVersion,
    string ProfileId,
    string SnapshotSha256,
    IReadOnlyList<CSharpHlsCompanionRootV1> Roots);

/// <summary>Exact source symbol selector and explicit scalar hardware intent.</summary>
public sealed record CSharpHlsCompanionRootV1(
    string RootId,
    string AssemblyName,
    string SourcePath,
    string SourceSha256,
    int DeclarationStart,
    int DeclarationLength,
    string MetadataType,
    string Member,
    string MemberKind,
    int GenericArity,
    IReadOnlyList<string> ParameterTypes,
    string ReturnType,
    string ModuleName,
    string SemanticId,
    int ResultWidth,
    string Signedness,
    string Overflow,
    int LatencyCycles,
    int InitiationInterval);

/// <summary>Marks a CircuitWeave-owned sealed class as a versioned C# companion document.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class CSharpHlsCompanionSetAttribute(string schemaVersion, string profileId,
    string snapshotSha256) : Attribute
{
    public string SchemaVersion { get; } = schemaVersion;
    public string ProfileId { get; } = profileId;
    public string SnapshotSha256 { get; } = snapshotSha256;
}

/// <summary>Exact compiler-symbol identity and scalar contract for one companion root declaration.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class CSharpHlsCompanionRootAttribute(string rootId, string assemblyName,
    string sourcePath, string sourceSha256, int declarationStart, int declarationLength,
    string metadataType, string member, string memberKind, int genericArity,
    string[] parameterTypes, string returnType, string moduleName, string semanticId,
    int resultWidth, string signedness, string overflow, int latencyCycles,
    int initiationInterval) : Attribute
{
    public string RootId { get; } = rootId;
    public string AssemblyName { get; } = assemblyName;
    public string SourcePath { get; } = sourcePath;
    public string SourceSha256 { get; } = sourceSha256;
    public int DeclarationStart { get; } = declarationStart;
    public int DeclarationLength { get; } = declarationLength;
    public string MetadataType { get; } = metadataType;
    public string Member { get; } = member;
    public string MemberKind { get; } = memberKind;
    public int GenericArity { get; } = genericArity;
    public string[] ParameterTypes { get; } = (string[])parameterTypes.Clone();
    public string ReturnType { get; } = returnType;
    public string ModuleName { get; } = moduleName;
    public string SemanticId { get; } = semanticId;
    public int ResultWidth { get; } = resultWidth;
    public string Signedness { get; } = signedness;
    public string Overflow { get; } = overflow;
    public int LatencyCycles { get; } = latencyCycles;
    public int InitiationInterval { get; } = initiationInterval;
}

/// <summary>Deterministically renders a separate sealed companion source file; imported C# remains untouched.</summary>
public static class CSharpHlsCompanionCSharpSourceV1
{
    public static byte[] Generate(CSharpHlsCompanionSetV1 value, string className = "HardwareCompanions")
    {
        CSharpHlsCompanionSchemas.ValidateCanonical(value);
        if (!Identifier(className)) throw new ArgumentException("Companion type name must be a C# identifier.", nameof(className));
        static string Q(string x) => JsonSerializer.Serialize(x);
        StringBuilder text = new();
        text.AppendLine("// Generated CircuitWeave-owned companion metadata. Do not edit imported source files.");
        text.AppendLine("using CircuitWeave.Contracts;");
        text.AppendLine("namespace CircuitWeave.GeneratedCompanions;");
        text.Append("[CSharpHlsCompanionSetAttribute(").Append(Q(value.SchemaVersion)).Append(", ")
            .Append(Q(value.ProfileId)).Append(", ").Append(Q(value.SnapshotSha256)).AppendLine(")]");
        text.Append("public sealed class ").Append(className).AppendLine(" {");
        text.Append("    public const string CanonicalJson = ").Append(Q(Encoding.UTF8.GetString(
            CSharpHlsCompanionSchemas.SerializeCanonical(value)))).AppendLine(";");
        int index = 0;
        foreach (CSharpHlsCompanionRootV1 root in value.Roots.OrderBy(r => r.RootId, StringComparer.Ordinal))
        {
            text.Append("    [HwModule(").Append(Q(root.ModuleName)).AppendLine(")] ");
            text.AppendLine("    [HwCombinational]");
            text.Append("    [HwLatencyAttribute(").Append(root.LatencyCycles).AppendLine(")] ");
            text.Append("    [HwPipelineAttribute(").Append(root.InitiationInterval).AppendLine(")] ");
            text.Append("    [CSharpHlsCompanionRootAttribute(")
                .Append(Q(root.RootId)).Append(", ").Append(Q(root.AssemblyName)).Append(", ")
                .Append(Q(root.SourcePath)).Append(", ").Append(Q(root.SourceSha256)).Append(", ")
                .Append(root.DeclarationStart).Append(", ").Append(root.DeclarationLength).Append(", ")
                .Append(Q(root.MetadataType)).Append(", ").Append(Q(root.Member)).Append(", ")
                .Append(Q(root.MemberKind)).Append(", ").Append(root.GenericArity).Append(", new string[] { ")
                .Append(string.Join(", ", root.ParameterTypes.Select(Q))).Append(" }, ")
                .Append(Q(root.ReturnType)).Append(", ").Append(Q(root.ModuleName)).Append(", ")
                .Append(Q(root.SemanticId)).Append(", ").Append(root.ResultWidth).Append(", ")
                .Append(Q(root.Signedness)).Append(", ").Append(Q(root.Overflow)).Append(", ")
                .Append(root.LatencyCycles).Append(", ").Append(root.InitiationInterval).AppendLine(")]");
            text.Append("    public sealed class Root_").Append(index++).AppendLine(" { }");
        }
        text.AppendLine("}");
        // Canonical companion sources must round-trip identically on Windows and Linux.
        string canonical = text.ToString().Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');
        return new UTF8Encoding(false).GetBytes(canonical);
    }

    private static bool Identifier(string value) => value.Length is > 0 and <= 128 &&
        (char.IsLetter(value[0]) || value[0] == '_') && value.Skip(1).All(c => char.IsLetterOrDigit(c) || c == '_');
}

public static class CSharpHlsCompanionSchemas
{
    public const string V1 = "circuitweave.csharp-hls-companions/v1";
    public const string ScalarProfileV1 = "hwp-scalar-v1";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = false,
        MaxDepth = 16
    };

    public static byte[] SerializeCanonical(CSharpHlsCompanionSetV1 value)
    {
        ValidateCanonical(value);
        return JsonSerializer.SerializeToUtf8Bytes(value, Json);
    }

    public static CSharpHlsCompanionSetV1 Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is < 1 or > 1024 * 1024) throw new InvalidDataException("Companion JSON size out of bounds.");
        CSharpHlsCompanionSetV1 value = JsonSerializer.Deserialize<CSharpHlsCompanionSetV1>(bytes, Json)
            ?? throw new InvalidDataException("Empty companion JSON.");
        ValidateCanonical(value);
        if (!bytes.SequenceEqual(SerializeCanonical(value))) throw new InvalidDataException("Companion JSON is not canonical.");
        return value;
    }

    public static string Sha256(CSharpHlsCompanionSetV1 value) =>
        Convert.ToHexString(SHA256.HashData(SerializeCanonical(value))).ToLowerInvariant();

    public static void ValidateCanonical(CSharpHlsCompanionSetV1 value)
    {
        if (value.SchemaVersion != V1 || value.ProfileId != ScalarProfileV1 || !Digest(value.SnapshotSha256) ||
            value.Roots is null || value.Roots.Count is < 1 or > 256 ||
            value.Roots.Any(r => r is null || string.IsNullOrWhiteSpace(r.RootId) || r.RootId.Length > 128 ||
                string.IsNullOrWhiteSpace(r.AssemblyName) || !SafePath(r.SourcePath) || !Digest(r.SourceSha256) ||
                r.DeclarationStart < 0 || r.DeclarationLength is < 1 or > 4 * 1024 * 1024 ||
                string.IsNullOrWhiteSpace(r.MetadataType) || string.IsNullOrWhiteSpace(r.Member) ||
                r.MemberKind != "method" || r.GenericArity != 0 || r.ParameterTypes is null || r.ParameterTypes.Count > 16 ||
                r.ParameterTypes.Any(string.IsNullOrWhiteSpace) || string.IsNullOrWhiteSpace(r.ReturnType) ||
                string.IsNullOrWhiteSpace(r.ModuleName) || string.IsNullOrWhiteSpace(r.SemanticId) ||
                r.ResultWidth is not (1 or 8 or 16 or 32 or 64) || r.Signedness is not ("signed" or "unsigned") ||
                r.Overflow != "wrap" || r.LatencyCycles != 0 || r.InitiationInterval != 1) ||
            value.Roots.Select(r => r.RootId).Distinct(StringComparer.OrdinalIgnoreCase).Count() != value.Roots.Count ||
            value.Roots.Select(r => r.ModuleName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != value.Roots.Count)
            throw new InvalidDataException("Companion schema, scalar contract, identity or uniqueness validation failed.");
    }

    private static bool Digest(string value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool SafePath(string value) => !string.IsNullOrWhiteSpace(value) && !value.StartsWith('/') &&
        !value.Contains('\\') && !value.Contains(':') && value.Split('/').All(p => p is not ("" or "." or ".."));
}
