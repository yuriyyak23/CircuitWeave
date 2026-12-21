using System.Security.Cryptography;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using CircuitWeave.Cli;
using Microsoft.CodeAnalysis.Emit;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class CscAnalyzerPeRoleClassifierDiagnosticV1Fixtures
{
    public static void Run()
    {
        byte[] contracts = Compile("Microsoft.CodeAnalysis", """
            namespace Microsoft.CodeAnalysis { public interface ISourceGenerator { } public interface IIncrementalGenerator { } }
            namespace Microsoft.CodeAnalysis.Diagnostics { public abstract class DiagnosticAnalyzer { } }
            """);
        CSharpHlsAnalyzerPeClosureImage contractPin = Pin("Microsoft.CodeAnalysis.dll", contracts);

        AssertRole("direct generator", "public class Candidate : Microsoft.CodeAnalysis.ISourceGenerator { }",
            [contractPin], "SourceGenerator");
        byte[] generatorBase = Compile("GeneratorBase", "public class Base : Microsoft.CodeAnalysis.IIncrementalGenerator { }", contracts);
        AssertRole("inherited generator interface", "public class Candidate : Base { }",
            [contractPin, Pin("GeneratorBase.dll", generatorBase)], "SourceGenerator");
        AssertRole("direct analyzer", "public class Candidate : Microsoft.CodeAnalysis.Diagnostics.DiagnosticAnalyzer { }",
            [contractPin], "DiagnosticAnalyzer");
        byte[] analyzerBase = Compile("AnalyzerBase", "public class Base : Microsoft.CodeAnalysis.Diagnostics.DiagnosticAnalyzer { }", contracts);
        AssertRole("inherited analyzer base", "public class Candidate : Base { }",
            [contractPin, Pin("AnalyzerBase.dll", analyzerBase)], "DiagnosticAnalyzer");

        byte[] missingBase = Compile("Missing.Ancestor", "namespace Missing { public class Base { } }");
        byte[] unresolved = Compile("UnresolvedCandidate", "public class Candidate : Missing.Base { }", missingBase);
        Assert("unresolved base", "Unknown", "UnresolvedMetadataAncestry",
            CSharpHlsAnalyzerPeRoleClassifierDiagnosticV1.Classify("candidate.dll", unresolved, Sha(unresolved), []));
        byte[] noClosure = Compile("NoClosure", "public class Candidate : Microsoft.CodeAnalysis.ISourceGenerator { }", contracts);
        Assert("missing Roslyn dependency", "Unknown", "UnresolvedMetadataAncestry",
            CSharpHlsAnalyzerPeRoleClassifierDiagnosticV1.Classify("candidate.dll", noClosure, Sha(noClosure), []));

        byte[] v414Contracts = Compile("Microsoft.CodeAnalysis", """
            [assembly: System.Reflection.AssemblyVersion("4.14.0.0")]
            namespace Microsoft.CodeAnalysis { public interface ISourceGenerator { } }
            """);
        byte[] v512Contracts = Compile("Microsoft.CodeAnalysis", """
            [assembly: System.Reflection.AssemblyVersion("5.12.0.0")]
            namespace Microsoft.CodeAnalysis { public interface ISourceGenerator { } }
            """);
        byte[] aliasCandidate = Compile("AliasCandidate", """
            [assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
            public class Candidate : Microsoft.CodeAnalysis.ISourceGenerator { }
            """, v414Contracts);
        string requesterIdentity = Identity(aliasCandidate);
        string requestedV414Identity = Identity(v414Contracts);
        string targetV512Identity = Identity(v512Contracts);
        CSharpHlsAnalyzerPeClosureImage targetV512Pin = Pin("Microsoft.CodeAnalysis.v5_12.dll", v512Contracts);
        CSharpHlsAnalyzerPeReferenceAlias exactObservedAlias = new CSharpHlsAnalyzerPeReferenceAlias(
            EventId: 291,
            Success: true,
            RequestingAssemblyIdentity: requesterIdentity,
            RequestedAssemblyIdentity: requestedV414Identity,
            TargetAssemblyIdentity: targetV512Identity,
            ResultPath: Path.Combine("sdk", "Roslyn", "bincore", "Microsoft.CodeAnalysis.dll"),
            ResultByteLength: v512Contracts.LongLength,
            TargetSha256: targetV512Pin.Sha256);
        Assert("run-bound exact AssemblyRef alias", "SourceGenerator", "ResolvedSourceGeneratorInterfaceAncestry",
            CSharpHlsAnalyzerPeRoleClassifierDiagnosticV1.Classify("AliasCandidate.dll", aliasCandidate, Sha(aliasCandidate),
                [targetV512Pin], [exactObservedAlias]));
        Assert("wrong alias requester does not fall back", "Unknown", "UnresolvedMetadataAncestry",
            CSharpHlsAnalyzerPeRoleClassifierDiagnosticV1.Classify("AliasCandidate.dll", aliasCandidate, Sha(aliasCandidate),
                [targetV512Pin], [exactObservedAlias with { RequestingAssemblyIdentity = "OtherAnalyzer,Version=1.0.0.0,Culture=neutral,PublicKeyToken=null" }]));
        Assert("wrong requested identity does not fall back", "Unknown", "UnresolvedMetadataAncestry",
            CSharpHlsAnalyzerPeRoleClassifierDiagnosticV1.Classify("AliasCandidate.dll", aliasCandidate, Sha(aliasCandidate),
                [targetV512Pin], [exactObservedAlias with { RequestedAssemblyIdentity = "Microsoft.CodeAnalysis,Version=4.15.0.0,Culture=neutral,PublicKeyToken=null" }]));
        Assert("wrong observed target pin refuses alias", "Unknown", "MalformedOrUnresolvedMetadata",
            CSharpHlsAnalyzerPeRoleClassifierDiagnosticV1.Classify("AliasCandidate.dll", aliasCandidate, Sha(aliasCandidate),
                [targetV512Pin], [exactObservedAlias with { TargetSha256 = new string('0', 64) }]));

        byte[] supportOnly = Compile("SupportOnly", "public class Support { }");
        Assert("support is never inferred", "Unknown", "NoRecognizedRoslynRole",
            CSharpHlsAnalyzerPeRoleClassifierDiagnosticV1.Classify("support.dll", supportOnly, Sha(supportOnly), []));
        Assert("bad dependency pin", "Unknown", "MalformedOrUnresolvedMetadata",
            CSharpHlsAnalyzerPeRoleClassifierDiagnosticV1.Classify("candidate.dll", noClosure, Sha(noClosure),
                [new CSharpHlsAnalyzerPeClosureImage("Microsoft.CodeAnalysis.dll", contracts, new string('0', 64))]));

        byte[] malformed = new byte[512];
        Assert("malformed PE", "Unknown", "MalformedOrNonManagedPE",
            CSharpHlsAnalyzerPeRoleClassifierDiagnosticV1.Classify("bad.dll", malformed, Sha(malformed), []));
        byte[] validCandidate = Compile("Mutation", "public class Candidate : Microsoft.CodeAnalysis.ISourceGenerator { }", contracts);
        byte[] changed = (byte[])validCandidate.Clone(); changed[^1] ^= 0x5a;
        CSharpHlsAnalyzerPeRoleResult mutation = CSharpHlsAnalyzerPeRoleClassifierDiagnosticV1.Classify(
            "mutated.dll", changed, Sha(validCandidate), [contractPin]);
        Assert("role input SHA mutation", "Unknown", "InputShaMismatch", mutation);
    }

    private static void AssertRole(string label, string source, CSharpHlsAnalyzerPeClosureImage[] closure, string expected)
    {
        byte[][] dependencyImages = closure.Select(item => item.Bytes.ToArray()).Distinct(ByteArrayComparer.Instance).ToArray();
        byte[] candidate = Compile("Candidate_" + label.Replace(' ', '_'), source, dependencyImages);
        Assert(label, expected, expected == "SourceGenerator" ? "ResolvedSourceGeneratorInterfaceAncestry" : "ResolvedDiagnosticAnalyzerAncestry",
            CSharpHlsAnalyzerPeRoleClassifierDiagnosticV1.Classify(label + ".dll", candidate, Sha(candidate), closure));
    }

    private static void Assert(string label, string role, string reason, CSharpHlsAnalyzerPeRoleResult result)
    {
        if (result.Role != role || result.Reason != reason || result.Qualification != "DiagnosticOnly" || result.Admission != "NotAdmitted" ||
            result.Sha256.Length != 64)
            throw new InvalidDataException($"{label}: expected {role}/{reason}/DiagnosticOnly/NotAdmitted; got {result.Role}/{result.Reason}/{result.Qualification}/{result.Admission}.");
    }

    private static byte[] Compile(string name, string source, params byte[][] extraReferences)
    {
        string trusted = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        List<MetadataReference> references = trusted.Split(Path.PathSeparator)
            .Where(path => !Path.GetFileName(path).StartsWith("Microsoft.CodeAnalysis", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => MetadataReference.CreateFromFile(path)).Cast<MetadataReference>().ToList();
        references.AddRange(extraReferences.Select(image => MetadataReference.CreateFromImage(image)));
        CSharpCompilation compilation = CSharpCompilation.Create(name,
            [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true));
        using MemoryStream output = new MemoryStream();
        EmitResult emit = compilation.Emit(output);
        if (!emit.Success)
            throw new InvalidDataException($"Synthetic PE compilation failed ({name}): {string.Join("; ", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error))}");
        return output.ToArray();
    }

    private static CSharpHlsAnalyzerPeClosureImage Pin(string name, byte[] bytes) => new(name, bytes, Sha(bytes));
    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static string Identity(byte[] image)
    {
        using PEReader pe = new(new MemoryStream(image, writable: false));
        MetadataReader metadata = pe.GetMetadataReader();
        AssemblyDefinition definition = metadata.GetAssemblyDefinition();
        string name = metadata.GetString(definition.Name);
        string culture = definition.Culture.IsNil ? "neutral" : metadata.GetString(definition.Culture);
        string token = metadata.GetBlobBytes(definition.PublicKey).Length == 0 ? "null" : "unsupported-public-key-token";
        return $"{name},Version={definition.Version},Culture={culture},PublicKeyToken={token}";
    }

    private sealed class ByteArrayComparer : IEqualityComparer<byte[]>
    {
        public static readonly ByteArrayComparer Instance = new();
        public bool Equals(byte[]? x, byte[]? y) => ReferenceEquals(x, y) || x is not null && y is not null && x.AsSpan().SequenceEqual(y);
        public int GetHashCode(byte[] obj) => obj.Length;
    }
}
