using System.Buffers.Binary;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Cli;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

byte[] contracts = Compile("Microsoft.CodeAnalysis", """
    namespace Microsoft.CodeAnalysis { public interface ISourceGenerator { } public interface IIncrementalGenerator { } }
    namespace Microsoft.CodeAnalysis.Diagnostics { public abstract class DiagnosticAnalyzer { } }
    """);
var contractPin = Pin("Microsoft.CodeAnalysis.dll", contracts);

byte[] generator = Compile("GeneratorOnly", "namespace Arbitrary.Renamed { public sealed class ChangedName : Microsoft.CodeAnalysis.IIncrementalGenerator { } }", contracts);
Assert("renamed single generator", ["SourceGenerator"], "Complete", "ResolvedRoslynRoleSet",
    generator, [contractPin]);

byte[] analyzer = Compile("AnalyzerOnly", "namespace Different.Space { public sealed class AnyName : Microsoft.CodeAnalysis.Diagnostics.DiagnosticAnalyzer { } }", contracts);
Assert("renamed single analyzer", ["DiagnosticAnalyzer"], "Complete", "ResolvedRoslynRoleSet",
    analyzer, [contractPin]);

byte[] dualRole = Compile("DualRole", """
    namespace Arbitrary.Renamed {
      public sealed class NoRecognizableName : Microsoft.CodeAnalysis.Diagnostics.DiagnosticAnalyzer, Microsoft.CodeAnalysis.ISourceGenerator { }
    }
    """, contracts);
Assert("explicit dual role", ["DiagnosticAnalyzer", "SourceGenerator"], "Complete", "ResolvedRoslynRoleSet",
    dualRole, [contractPin]);

byte[] support = Compile("SupportOnly", "namespace Fake.Generator { public sealed class Support { } }");
Assert("support is never inferred from names", [], "Unknown", "NoRecognizedRoslynRole", support, []);

byte[] missingBase = Compile("Missing.Ancestor", "namespace Missing { public class Base { } }");
byte[] unresolved = Compile("UnresolvedCandidate", "public class Candidate : Missing.Base { }", missingBase);
Assert("unresolved ancestry stays unknown", [], "Unknown", "UnresolvedMetadataAncestry", unresolved, []);
CSharpHlsAnalyzerPeRoleSetClassificationV2 unresolvedResult = CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(
    "unresolved.dll", unresolved, Sha(unresolved), [], []);
Require(unresolvedResult.UnresolvedEdges.Count > 0 &&
        unresolvedResult.UnresolvedEdges.Any(edge => edge.Relation == "base" && edge.Reason == "MissingExactImage") &&
        !unresolvedResult.UnresolvedEdgesTruncated,
    "unresolved ancestry diagnostic did not identify exact missing base image");
Require(CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.MaximumUnresolvedEdges == 2048,
    "diagnostic unresolved-edge output bound must remain pinned at 2,048 for this versioned audit");
int unresolvedInterfaceCount = CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.MaximumUnresolvedEdges + 8;
string unresolvedInterfaces = string.Join(' ', Enumerable.Range(0, unresolvedInterfaceCount)
    .Select(index => $"public interface I{index} {{ }}"));
byte[] unresolvedInterfaceImage = Compile("ManyMissingInterfaces", $"namespace Missing {{ {unresolvedInterfaces} }}");
string implementedInterfaces = string.Join(", ", Enumerable.Range(0, unresolvedInterfaceCount)
    .Select(index => $"Missing.I{index}"));
byte[] manyUnresolvedEdges = Compile("ManyUnresolvedEdges", $"public sealed class Candidate : {implementedInterfaces} {{ }}",
    unresolvedInterfaceImage);
CSharpHlsAnalyzerPeRoleSetClassificationV2 boundedEdges = CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(
    "many-unresolved.dll", manyUnresolvedEdges, Sha(manyUnresolvedEdges), [], []);
Require(boundedEdges.Classification == "Unknown" && boundedEdges.UnresolvedEdges.Count ==
        CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.MaximumUnresolvedEdges && boundedEdges.UnresolvedEdgesTruncated,
    "unresolved-edge diagnostic cap did not truncate explicitly while preserving Unknown");

byte[] renamedDependency = Compile("RoleBase", "namespace Renamed { public abstract class ArbitraryBase : Microsoft.CodeAnalysis.IIncrementalGenerator { } }", contracts);
byte[] inherited = Compile("InheritedGenerator", "public sealed class X : Renamed.ArbitraryBase { }", renamedDependency);
Assert("resolved inherited generator", ["SourceGenerator"], "Complete", "ResolvedRoslynRoleSet", inherited,
    [contractPin, Pin("RoleBase.dll", renamedDependency)]);

byte[] genericRoleBase = Compile("GenericRoleBase", """
    namespace Renamed {
      public abstract class GeneratorBase<T> : Microsoft.CodeAnalysis.IIncrementalGenerator { }
      public interface GeneratorContract<T> : Microsoft.CodeAnalysis.ISourceGenerator { }
    }
    """, contracts);
byte[] genericRoleCandidate = Compile("GenericRoleCandidate", """
    public sealed class Candidate : Renamed.GeneratorBase<byte>, Renamed.GeneratorContract<byte> { }
    """, genericRoleBase, contracts);
Assert("generic TypeSpecification base and interface", ["SourceGenerator"], "Complete", "ResolvedRoslynRoleSet",
    genericRoleCandidate, [contractPin, Pin("GenericRoleBase.dll", genericRoleBase)]);
CSharpHlsAnalyzerPeRoleSetClassificationV2 genericRoleResult = CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(
    "generic-role-candidate.dll", genericRoleCandidate, Sha(genericRoleCandidate),
    [contractPin, Pin("GenericRoleBase.dll", genericRoleBase)], []);
Require(genericRoleResult.DecodedGenericTypeSpecificationCount >= 2,
    "generic base/interface TypeSpecifications were not both decoded through their exact generic definitions");
CSharpHlsAnalyzerPeRoleSetClassificationV2 unresolvedGenericRole = CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(
    "generic-role-candidate.dll", genericRoleCandidate, Sha(genericRoleCandidate), [], []);
Require(unresolvedGenericRole.Classification == "Unknown" &&
        unresolvedGenericRole.UnresolvedEdges.Any(edge => edge.Reason == "MissingExactImage" &&
            edge.TargetMetadata.Contains("GenericRoleBase", StringComparison.Ordinal)),
    "generic TypeSpecification target did not retain exact MissingExactImage refusal");
int wideGenericArity = 600;
string wideGenericParameters = string.Join(",", Enumerable.Range(0, wideGenericArity).Select(index => "T" + index));
string wideGenericArguments = string.Join(",", Enumerable.Repeat("byte", wideGenericArity));
byte[] wideGenericDefinition = Compile("WideGenericDefinition",
    $"namespace Limits {{ public interface IWide<{wideGenericParameters}> {{ }} }}");
byte[] wideGenericCandidate = Compile("WideGenericCandidate",
    $"public sealed class Candidate : Limits.IWide<{wideGenericArguments}> {{ }}", wideGenericDefinition);
CSharpHlsAnalyzerPeRoleSetClassificationV2 wideGenericResult = CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(
    "wide-generic-candidate.dll", wideGenericCandidate, Sha(wideGenericCandidate), [], []);
Require(wideGenericResult.Classification == "Unknown" &&
        wideGenericResult.UnresolvedEdges.Any(edge => edge.Reason == "TypeSpecificationSignatureLimit"),
    "TypeSpecification signature above the byte bound did not remain unresolved");

byte[] nestedRoleBases = Compile("NestedRoleBases", """
    namespace Nested {
      public class Container {
        public abstract class DirectGeneratorBase : Microsoft.CodeAnalysis.ISourceGenerator { }
        public abstract class GenericGeneratorBase<T> : Microsoft.CodeAnalysis.IIncrementalGenerator { }
      }
    }
    """, contracts);
byte[] nestedDirectCandidate = Compile("NestedDirectCandidate",
    "public sealed class Candidate : Nested.Container.DirectGeneratorBase { }", nestedRoleBases, contracts);
Assert("nested TypeReference base", ["SourceGenerator"], "Complete", "ResolvedRoslynRoleSet",
    nestedDirectCandidate, [contractPin, Pin("NestedRoleBases.dll", nestedRoleBases)]);
CSharpHlsAnalyzerPeRoleSetClassificationV2 unresolvedNestedBase = CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(
    "nested-direct-candidate.dll", nestedDirectCandidate, Sha(nestedDirectCandidate), [], []);
Require(unresolvedNestedBase.Classification == "Unknown" &&
        unresolvedNestedBase.UnresolvedEdges.Any(edge => edge.Reason == "MissingExactImage" &&
            edge.TargetMetadata.Contains("Container+DirectGeneratorBase", StringComparison.Ordinal)),
    "nested TypeReference without its exact image did not retain the fully qualified MissingExactImage edge");
byte[] nestedGenericCandidate = Compile("NestedGenericCandidate",
    "public sealed class Candidate : Nested.Container.GenericGeneratorBase<byte> { }", nestedRoleBases, contracts);
Assert("nested generic TypeSpecification base", ["SourceGenerator"], "Complete", "ResolvedRoslynRoleSet",
    nestedGenericCandidate, [contractPin, Pin("NestedRoleBases.dll", nestedRoleBases)]);

byte[] forwarderTarget = Compile("ForwardedContractTarget", "namespace Microsoft.CodeAnalysis { public interface ISourceGenerator { } }");
const string ForwardedRoleAttribute = "[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(Microsoft.CodeAnalysis.ISourceGenerator))]";
byte[] secondForwarder = Compile("ForwardedContractMiddle", ForwardedRoleAttribute, forwarderTarget);
byte[] firstForwarder = Compile("ForwardedContractFacade", ForwardedRoleAttribute, forwarderTarget);
firstForwarder = RewriteAssemblyReferenceName(firstForwarder, "ForwardedContractTarget", "ForwardedContractMiddle");
byte[] forwardedCandidate = Compile("ForwardedRoleCandidate",
    "public sealed class Candidate : Microsoft.CodeAnalysis.ISourceGenerator { }", forwarderTarget);
forwardedCandidate = RewriteAssemblyReferenceName(forwardedCandidate, "ForwardedContractTarget", "ForwardedContractFacade");
Require(AssemblyReferences(forwardedCandidate).Contains(Identity(firstForwarder), StringComparer.Ordinal),
    "synthetic candidate did not retain the facade assembly reference required to exercise forwarding");
Assert("multi-hop exact type forwarder", ["SourceGenerator"], "Complete", "ResolvedRoslynRoleSet",
    forwardedCandidate,
    [Pin("ForwardedContractFacade.dll", firstForwarder), Pin("ForwardedContractMiddle.dll", secondForwarder),
        Pin("ForwardedContractTarget.dll", forwarderTarget)]);
CSharpHlsAnalyzerPeRoleSetClassificationV2 missingForwardedImage =
    CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify("forwarded-candidate.dll", forwardedCandidate,
        Sha(forwardedCandidate), [Pin("ForwardedContractFacade.dll", firstForwarder)], []);
Require(missingForwardedImage.Classification == "Unknown" &&
        missingForwardedImage.UnresolvedEdges.Any(edge => edge.Reason == "MissingForwardedAssembly"),
    "a forwarder without its exact target image must remain unresolved");
CSharpHlsAnalyzerPeRoleSetClassificationV2 ambiguousForwarderTarget =
    CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify("forwarded-candidate.dll", forwardedCandidate,
        Sha(forwardedCandidate),
        [Pin("ForwardedContractFacade.dll", firstForwarder), Pin("ForwardedContractMiddle.dll", secondForwarder),
            Pin("ForwardedContractTarget.dll", forwarderTarget), Pin("ambiguous-duplicate.dll", forwarderTarget)], []);
Require(ambiguousForwarderTarget.Classification == "Refused",
    "duplicate full-identity forwarder targets must be refused as ambiguous pinned closure images");

byte[] placeholderCycleImage = Compile("ForwarderCycleP",
    "namespace Cycle.Role { public interface ISourceGenerator { } }");
byte[] cycleB = Compile("ForwarderCycleB", "[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(Cycle.Role.ISourceGenerator))]",
    placeholderCycleImage);
cycleB = RewriteAssemblyReferenceName(cycleB, "ForwarderCycleP", "ForwarderCycleA");
byte[] cycleA = Compile("ForwarderCycleA",
    "[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(Cycle.Role.ISourceGenerator))]", placeholderCycleImage);
cycleA = RewriteAssemblyReferenceName(cycleA, "ForwarderCycleP", "ForwarderCycleB");
Require(Identity(cycleA) != Identity(cycleB), "cycle fixture assembly identities collapsed: " + Identity(cycleA));
byte[] cycleCandidate = Compile("ForwarderCycleCandidate",
    "public sealed class Candidate : Cycle.Role.ISourceGenerator { }", placeholderCycleImage);
cycleCandidate = RewriteAssemblyReferenceName(cycleCandidate, "ForwarderCycleP", "ForwarderCycleA");
CSharpHlsAnalyzerPeRoleSetClassificationV2 forwarderCycle =
    CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify("forwarder-cycle-candidate.dll", cycleCandidate,
        Sha(cycleCandidate), [Pin("ForwarderCycleA.dll", cycleA), Pin("ForwarderCycleB.dll", cycleB)], []);
Require(forwarderCycle.Classification == "Unknown" &&
        forwarderCycle.UnresolvedEdges.Any(edge => edge.Reason == "TypeForwarderCycle"),
    "cyclic exact type forwarders must refuse closed ancestry; got " + forwarderCycle.Classification + "/" + forwarderCycle.Reason + "/" +
    string.Join(',', forwarderCycle.UnresolvedEdges.Select(edge => edge.Reason + ":" + edge.TargetMetadata)));

byte[] v414Contracts = Compile("Microsoft.CodeAnalysis", """
    [assembly: System.Reflection.AssemblyVersion("4.14.0.0")]
    namespace Microsoft.CodeAnalysis { public interface ISourceGenerator { } }
    """);
byte[] v512Contracts = Compile("Microsoft.CodeAnalysis", """
    [assembly: System.Reflection.AssemblyVersion("5.12.0.0")]
    namespace Microsoft.CodeAnalysis { public interface ISourceGenerator { } }
    """);
byte[] aliasCandidate = Compile("AliasCandidate", "public class Candidate : Microsoft.CodeAnalysis.ISourceGenerator { }", v414Contracts);
var exactAlias = new CSharpHlsAnalyzerPeReferenceAlias(
    EventId: 291, Success: true,
    RequestingAssemblyIdentity: AddDisplayWhitespace(Identity(aliasCandidate)),
    RequestedAssemblyIdentity: AddDisplayWhitespace(Identity(v414Contracts)),
    TargetAssemblyIdentity: AddDisplayWhitespace(Identity(v512Contracts)),
    ResultPath: Path.GetFullPath(Path.Combine("captured", "sdk", "Microsoft.CodeAnalysis.dll")),
    ResultByteLength: v512Contracts.LongLength,
    TargetSha256: Sha(v512Contracts));
Assert("requester-bound exact alias", ["SourceGenerator"], "Complete", "ResolvedRoslynRoleSet", aliasCandidate,
    [Pin("Microsoft.CodeAnalysis.v5_12.dll", v512Contracts)], [exactAlias]);
Assert("alias cannot cross requester", [], "Unknown", "UnresolvedMetadataAncestry", aliasCandidate,
    [Pin("Microsoft.CodeAnalysis.v5_12.dll", v512Contracts)],
    [exactAlias with { RequestingAssemblyIdentity = "Other,Version=1.0.0.0,Culture=neutral,PublicKeyToken=null" }]);

CSharpHlsAnalyzerPeRoleSetClassificationV2 changedRootPin = CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(
    "generator.dll", generator, new string('0', 64), [contractPin], []);
Require(changedRootPin.Classification == "Refused" && changedRootPin.Reason == "InputShaMismatch" && changedRootPin.Admission == "NotAdmitted",
    "root byte mutation did not refuse");

CSharpHlsAnalyzerPeRoleSetClassificationV2 changedClosurePin = CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(
    "generator.dll", generator, Sha(generator), [contractPin with { Sha256 = new string('0', 64) }], []);
Require(changedClosurePin.Classification == "Refused" && changedClosurePin.Reason.StartsWith("MalformedOrUnresolvedMetadata:", StringComparison.Ordinal),
    "dependency byte mutation did not refuse");

CSharpHlsAnalyzerPeRoleSetClassificationV2 duplicateClosure = CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(
    "generator.dll", generator, Sha(generator), [contractPin, contractPin with { Name = "alias-name" }], []);
Require(duplicateClosure.Classification == "Refused", "duplicate assembly identity did not refuse");

CSharpHlsAnalyzerPeRoleSetClassificationV2 duplicateAlias = CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(
    "generator.dll", generator, Sha(generator), [contractPin], [exactAlias, exactAlias]);
Require(duplicateAlias.Classification == "Refused", "duplicate requester alias did not refuse");
CSharpHlsAnalyzerPeRoleSetClassificationV2 excessiveAliases = CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(
    "generator.dll", generator, Sha(generator), [contractPin],
    Enumerable.Repeat(exactAlias, CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.MaximumAliases + 1).ToArray());
Require(excessiveAliases.Classification == "Refused" && excessiveAliases.Reason == "ImageOrClosureLimitExceeded",
    "alias inventory above its revised bound did not refuse");
using (JsonDocument wrongAliasImage = JsonDocument.Parse(JsonSerializer.Serialize(new[]
{
    new { identity = Identity(v512Contracts), observedPath = exactAlias.ResultPath + ".changed",
        byteLength = v512Contracts.LongLength, sha256 = Sha(v512Contracts), byteHashVerified = true,
        metadataIdentityVerified = true, failure = (string?)null }
})))
{
    bool wrongAliasPathRefused = false;
    try { AddExactObservedAlias(new(StringComparer.OrdinalIgnoreCase), exactAlias, wrongAliasImage.RootElement); }
    catch (InvalidDataException) { wrongAliasPathRefused = true; }
    Require(wrongAliasPathRefused, "observed alias builder accepted a path that did not match the pinned image");
}

CSharpHlsAnalyzerPeRoleSetClassificationV2 malformed = CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(
    "malformed.dll", new byte[512], Sha(new byte[512]), [], []);
Require(malformed.Classification == "Unknown" && malformed.Reason == "MalformedOrNonManagedPE", "malformed PE handling changed");

Require(CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Schema.EndsWith("/v2", StringComparison.Ordinal), "schema is not versioned v2");
Require(CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Qualification == "DiagnosticOnly" &&
        CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Admission == "NotAdmitted", "classifier promotion invariant changed");

if (args.Length != 0)
{
    if (args.Length == 2 && args[0] == "--exact-run")
        RunExact8080Run(Path.GetFullPath(args[1]));
    else if (args.Length == 4 && args[0] == "--exact-run-v7-role-report")
        ExactRunV7RoleSetDiagnostic.Run(Path.GetFullPath(args[1]), Path.GetFullPath(args[2]), Path.GetFullPath(args[3]));
    else if (args.Length == 5 && args[0] == "--exact-current-run-v7-role-report")
        ExactRunV7RoleSetDiagnostic.RunCurrent(Path.GetFullPath(args[1]), Path.GetFullPath(args[2]), Path.GetFullPath(args[3]), Path.GetFullPath(args[4]));
    else if (args.Length == 10 && args[0] == "--exact-run-v7-role-set-diagnostic")
        ExactRunV7RoleSetDiagnostic.RunExternal(Path.GetFullPath(args[1]), args[2], Path.GetFullPath(args[3]), args[4],
            Path.GetFullPath(args[5]), args[6], Path.GetFullPath(args[7]), args[8], Path.GetFullPath(args[9]));
    else
        throw new InvalidDataException("Optional usage: --exact-run <fresh run directory> | --exact-run-v7-role-report <run directory> <pinned role report> <pinned closure report> | --exact-current-run-v7-role-report <run directory> <pinned role report> <pinned closure report> <pinned target inventory> | --exact-run-v7-role-set-diagnostic <run directory> <manifest SHA-256> <target inventory> <inventory SHA-256> <role report> <role SHA-256> <runtime closure> <closure SHA-256> <output path>.");
}
else
{
    Console.WriteLine("PASS multi-role PE classifier v2: single, dual, inherited, alias, unknown and refusal vectors; unresolved-edge cap=2048, overflow retained Unknown and explicit truncation");
}

static void Assert(string label, string[] roles, string classification, string reason, byte[] image,
    IReadOnlyList<CSharpHlsAnalyzerPeClosureImage> closure,
    IReadOnlyList<CSharpHlsAnalyzerPeReferenceAlias>? aliases = null)
{
    CSharpHlsAnalyzerPeRoleSetClassificationV2 result = CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(
        label + ".dll", image, Sha(image), closure, aliases ?? []);
    Require(result.Schema == CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Schema &&
        result.Roles.SequenceEqual(roles, StringComparer.Ordinal) && result.Classification == classification &&
        result.Reason == reason && result.Qualification == "DiagnosticOnly" && result.Admission == "NotAdmitted",
        $"{label}: expected [{string.Join(',', roles)}]/{classification}/{reason}; got [{string.Join(',', result.Roles)}]/{result.Classification}/{result.Reason}");
}

static CSharpHlsAnalyzerPeClosureImage Pin(string name, byte[] bytes) => new(name, bytes, Sha(bytes));
static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

static void AddExactObservedAlias(Dictionary<string, CSharpHlsAnalyzerPeReferenceAlias> aliases,
    CSharpHlsAnalyzerPeReferenceAlias alias, JsonElement loadedImages)
{
    Require(alias.EventId == 291 && alias.Success && Path.IsPathFullyQualified(alias.ResultPath),
        "Alias is not a successful absolute-path AssemblyLoadStop observation.");
    JsonElement[] matches = loadedImages.EnumerateArray().Where(loaded =>
        IdentityKey(GetText(loaded, "identity")) == IdentityKey(alias.TargetAssemblyIdentity) &&
        string.Equals(GetText(loaded, "observedPath"), alias.ResultPath, StringComparison.OrdinalIgnoreCase) &&
        GetNumber(loaded, "byteLength") == alias.ResultByteLength &&
        string.Equals(GetText(loaded, "sha256"), alias.TargetSha256, StringComparison.OrdinalIgnoreCase) &&
        loaded.GetProperty("byteHashVerified").ValueKind == JsonValueKind.True &&
        loaded.GetProperty("metadataIdentityVerified").ValueKind == JsonValueKind.True &&
        loaded.GetProperty("failure").ValueKind == JsonValueKind.Null).ToArray();
    Require(matches.Length == 1, "Alias target path/identity/length/SHA is not uniquely joined to a re-read closure image.");

    string key = IdentityKey(alias.RequestingAssemblyIdentity) + "\0" + IdentityKey(alias.RequestedAssemblyIdentity);
    if (aliases.TryGetValue(key, out CSharpHlsAnalyzerPeReferenceAlias? existing))
    {
        Require(IdentityKey(existing.TargetAssemblyIdentity) == IdentityKey(alias.TargetAssemblyIdentity) &&
            string.Equals(existing.ResultPath, alias.ResultPath, StringComparison.OrdinalIgnoreCase) &&
            existing.ResultByteLength == alias.ResultByteLength &&
            string.Equals(existing.TargetSha256, alias.TargetSha256, StringComparison.OrdinalIgnoreCase),
            "Conflicting observed alias results share the same requester/request identity.");
        return;
    }
    aliases.Add(key, alias);
}

static string IdentityKey(string value) => string.Join(',', value.Split(',').Select(part => part.Trim()));

static byte[] Compile(string name, string source, params byte[][] extraReferences)
{
    string trusted = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
    var references = trusted.Split(Path.PathSeparator)
        .Where(path => !Path.GetFileName(path).StartsWith("Microsoft.CodeAnalysis", StringComparison.OrdinalIgnoreCase))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Select(path => MetadataReference.CreateFromFile(path)).Cast<MetadataReference>().ToList();
    references.AddRange(extraReferences.Select(image => MetadataReference.CreateFromImage(image)));
    CSharpCompilation compilation = CSharpCompilation.Create(name,
        [CSharpSyntaxTree.ParseText(source)], references,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true));
    using var output = new MemoryStream();
    EmitResult emit = compilation.Emit(output);
    if (!emit.Success)
        throw new InvalidDataException($"Synthetic PE compilation failed ({name}): {string.Join("; ", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error))}");
    return output.ToArray();
}

static string Identity(byte[] image)
{
    using PEReader pe = new(new MemoryStream(image, writable: false));
    MetadataReader metadata = pe.GetMetadataReader();
    AssemblyDefinition def = metadata.GetAssemblyDefinition();
    string name = metadata.GetString(def.Name);
    string culture = def.Culture.IsNil ? "neutral" : metadata.GetString(def.Culture);
    byte[] publicKey = metadata.GetBlobBytes(def.PublicKey);
    string token = publicKey.Length == 0 ? "null" : "unsupported-public-key-token";
    return $"{name},Version={def.Version},Culture={culture},PublicKeyToken={token}";
}

static string[] AssemblyReferences(byte[] image)
{
    using PEReader pe = new(new MemoryStream(image, writable: false));
    MetadataReader metadata = pe.GetMetadataReader();
    return metadata.AssemblyReferences.Select(handle =>
    {
        AssemblyReference reference = metadata.GetAssemblyReference(handle);
        string name = metadata.GetString(reference.Name);
        string culture = reference.Culture.IsNil ? "neutral" : metadata.GetString(reference.Culture);
        byte[] keyOrToken = metadata.GetBlobBytes(reference.PublicKeyOrToken);
        string token = keyOrToken.Length == 0 ? "null" : "unsupported-public-key-token";
        return $"{name},Version={reference.Version},Culture={culture},PublicKeyToken={token}";
    }).ToArray();
}

static byte[] RewriteAssemblyReferenceName(byte[] image, string oldName, string newName)
{
    byte[] oldBytes = System.Text.Encoding.UTF8.GetBytes(oldName);
    byte[] newBytes = System.Text.Encoding.UTF8.GetBytes(newName);
    Require(oldBytes.Length == newBytes.Length, "Synthetic assembly identity rewrite must preserve string-heap length.");
    byte[] rewritten = image.ToArray();
    using PEReader pe = new(new MemoryStream(image, writable: false));
    MetadataReader metadata = pe.GetMetadataReader();
    StringHandle[] matchingReferences = metadata.AssemblyReferences
        .Where(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name) == oldName)
        .Select(handle => metadata.GetAssemblyReference(handle).Name).ToArray();
    Require(matchingReferences.Length == 1, "Synthetic PE must contain one exact target AssemblyRef string.");
    int heapOffset = MetadataTokens.GetHeapOffset(matchingReferences[0]);
    int stringsHeapOffset = FindMetadataStringsHeapOffset(image, pe);
    int imageOffset = checked(stringsHeapOffset + heapOffset);
    Require(imageOffset >= 0 && imageOffset <= rewritten.Length - oldBytes.Length &&
        rewritten.AsSpan(imageOffset, oldBytes.Length).SequenceEqual(oldBytes),
        "AssemblyRef name heap offset did not resolve to the requested string.");
    newBytes.CopyTo(rewritten.AsSpan(imageOffset, newBytes.Length));
    return rewritten;
}

static int FindMetadataStringsHeapOffset(byte[] image, PEReader pe)
{
    int metadataRva = pe.PEHeaders.CorHeader!.MetadataDirectory.RelativeVirtualAddress;
    SectionHeader section = pe.PEHeaders.SectionHeaders.Single(s =>
        metadataRva >= s.VirtualAddress && metadataRva < s.VirtualAddress + Math.Max(s.VirtualSize, s.SizeOfRawData));
    int root = checked(section.PointerToRawData + metadataRva - section.VirtualAddress);
    ReadOnlySpan<byte> bytes = image;
    if (BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(root, 4)) != 0x424a5342)
        throw new InvalidDataException("Synthetic PE metadata root signature is invalid.");
    int versionLength = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(root + 12, 4)));
    int position = checked(root + 16 + versionLength);
    position = (position + 3) & ~3;
    ushort streamCount = BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(position + 2, 2));
    position += 4;
    for (int i = 0; i < streamCount; i++)
    {
        int streamOffset = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(position, 4)));
        position += 8;
        int nameStart = position;
        while (position < bytes.Length && bytes[position] != 0) position++;
        if (position == bytes.Length) throw new InvalidDataException("Synthetic PE metadata stream name is unterminated.");
        string name = System.Text.Encoding.ASCII.GetString(bytes.Slice(nameStart, position - nameStart));
        position = (position + 4) & ~3;
        if (name == "#Strings") return checked(root + streamOffset);
    }
    throw new InvalidDataException("Synthetic PE metadata has no #Strings heap.");
}

static string AddDisplayWhitespace(string identity) => identity.Replace(",", ", ", StringComparison.Ordinal);

static void RunExact8080Run(string runDirectory)
{
    const string runId = "20261208T135056703Z-3108c7684ad5480b90d37dff18d60730";
    const string runManifestSha = "4d74ac7a5fb30224ed8e72a811ffc9e740d94930bf8602e5c325d790986ded01";
    const string cscInputsSha = "c54fe6c272888df020bee50269374af8cf45cb05d0c427c4631fb52232a3c557";
    const string loadSha = "c3e969de8b4186a634d73ef3fe9436f2f855b81079c0f376af28ba3dabbf7c1d";
    const string roleReportSha = "93da4a6f99fc4e03e20b7022b6b01e255e379ed9d8c154e8534f06fd34f8ae6a";
    const string closureReportSha = "48d7b513465e033ec30f91823ebd391b943d891537ce5ee13164e3dd5a269c0d";
    const string unresolvedEdgeSeedSha = "e357c3c81c996268ff36649a4eb6e82d3de0940f0ae988d044ec620171378d3f";
    Require(Path.GetFileName(runDirectory).Equals(runId, StringComparison.Ordinal), "Only the exact pinned 8080 run is enabled.");

    string verificationDirectory = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(runDirectory))!, "capture-verifications", runId);
    string manifestPath = Path.Combine(runDirectory, "run-manifest.json");
    string cscInputsPath = Path.Combine(runDirectory, "csc-inputs", "csc-input-capture.json");
    string loadPath = Path.Combine(runDirectory, "csc-managed-assembly-load-observation.json");
    string rolePath = Path.Combine(verificationDirectory, "analyzer-pe-role-classification-researchonly-launch-join-v2.json");
    string closurePath = Path.Combine(verificationDirectory, "csc-runtime-binding-closure-diagnostic-v1-r3.json");
    string unresolvedEdgeSeedPath = Path.Combine(verificationDirectory, "analyzer-role-set-v3", "edge-seed-report-v3.json");

    byte[] manifestBytes = ReadPinned(manifestPath, 8 * 1024 * 1024, runManifestSha, "run manifest");
    byte[] cscInputsBytes = ReadPinned(cscInputsPath, 32 * 1024 * 1024, cscInputsSha, "Csc input capture");
    byte[] loadBytes = ReadPinned(loadPath, 32 * 1024 * 1024, loadSha, "managed load observation");
    byte[] roleBytes = ReadPinned(rolePath, 32 * 1024 * 1024, roleReportSha, "role report");
    byte[] closureBytes = ReadPinned(closurePath, 32 * 1024 * 1024, closureReportSha, "runtime closure report");
    byte[] unresolvedEdgeSeedBytes = ReadPinned(unresolvedEdgeSeedPath, 8 * 1024 * 1024, unresolvedEdgeSeedSha,
        "pinned prior unresolved-edge seed report");

    using JsonDocument manifestDoc = JsonDocument.Parse(manifestBytes);
    using JsonDocument cscInputsDoc = JsonDocument.Parse(cscInputsBytes);
    using JsonDocument loadDoc = JsonDocument.Parse(loadBytes);
    using JsonDocument roleDoc = JsonDocument.Parse(roleBytes);
    using JsonDocument closureDoc = JsonDocument.Parse(closureBytes);
    using JsonDocument unresolvedEdgeSeedDoc = JsonDocument.Parse(unresolvedEdgeSeedBytes);
    JsonElement manifest = manifestDoc.RootElement;
    JsonElement cscInputs = cscInputsDoc.RootElement;
    JsonElement load = loadDoc.RootElement;
    JsonElement role = roleDoc.RootElement;
    JsonElement closureReport = closureDoc.RootElement;
    JsonElement unresolvedEdgeSeed = unresolvedEdgeSeedDoc.RootElement;

    Require(GetText(manifest, "runId") == runId, "Run manifest ID mismatch.");
    Require(GetText(role, "runId") == runId && GetText(role, "runManifestSha256") == runManifestSha,
        "Role report is not bound to the exact run manifest.");
    Require(GetText(unresolvedEdgeSeed, "runId") == runId &&
        GetText(unresolvedEdgeSeed, "runManifestSha256") == runManifestSha &&
        GetText(unresolvedEdgeSeed, "cscInputCaptureSha256") == cscInputsSha &&
        GetText(unresolvedEdgeSeed, "runtimeBindingClosureSha256") == closureReportSha,
        "Prior unresolved-edge seed report is not bound to the same exact run inputs.");
    Require(GetText(role, "cscInputCaptureSha256") == cscInputsSha && GetText(role, "managedLoadObservationSha256") == loadSha,
        "Role report does not bind exact Csc/load inputs.");
    Require(GetText(closureReport, "runId") == runId && GetText(closureReport, "runManifestSha256") == runManifestSha &&
        GetText(closureReport, "cscInputCaptureSha256") == cscInputsSha &&
        GetText(closureReport, "managedLoadObservationSha256") == loadSha &&
        GetText(closureReport, "roleReportSha256") == roleReportSha &&
        closureReport.GetProperty("sdkClosureComplete").ValueKind == JsonValueKind.False &&
        closureReport.GetProperty("closureComplete").ValueKind == JsonValueKind.False,
        "Runtime closure report pin/scope mismatch.");
    Require(GetText(load, "schema") == "circuitweave.csc-managed-assembly-load-observation/v2" &&
        load.GetProperty("truncated").ValueKind == JsonValueKind.False,
        "Managed load report schema is wrong or truncated.");

    JsonElement loadedImages = closureReport.GetProperty("loadedImages");
    Require(loadedImages.ValueKind == JsonValueKind.Array && loadedImages.GetArrayLength() == 49 &&
        GetNumber(closureReport, "rehashedLoadedImageCount") == 49,
        "Expected exact 49-image diagnostic runtime bundle.");
    var closureImages = new List<CSharpHlsAnalyzerPeClosureImage>(loadedImages.GetArrayLength());
    long aggregateBytes = 0;
    foreach (JsonElement loaded in loadedImages.EnumerateArray())
    {
        Require(loaded.GetProperty("byteHashVerified").ValueKind == JsonValueKind.True &&
            loaded.GetProperty("metadataIdentityVerified").ValueKind == JsonValueKind.True &&
            loaded.GetProperty("failure").ValueKind == JsonValueKind.Null,
            "Runtime closure row is not a successful exact-image readback.");
        string imagePath = GetText(loaded, "rehashedPath");
        Require(Path.IsPathFullyQualified(imagePath), "Runtime image path is not absolute.");
        int byteLength = checked((int)GetNumber(loaded, "byteLength"));
        Require(byteLength is >= 128 and <= CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.MaximumImageBytes,
            "Runtime image length outside classifier bounds.");
        aggregateBytes = checked(aggregateBytes + byteLength);
        Require(aggregateBytes <= CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.MaximumClosureBytes,
            "Runtime image aggregate exceeds classifier bounds.");
        string sha = GetText(loaded, "sha256");
        byte[] imageBytes = ReadPinned(imagePath, CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.MaximumImageBytes, sha,
            "runtime image " + GetText(loaded, "identity"));
        Require(imageBytes.Length == byteLength, "Runtime image length mismatch.");
        closureImages.Add(new(GetText(loaded, "identity"), imageBytes, sha));
    }

    JsonElement rows = role.GetProperty("rows");
    Require(rows.ValueKind == JsonValueKind.Array && rows.GetArrayLength() == 10, "Expected ten exact-run analyzer role rows.");
    var aliasInventory = new Dictionary<string, CSharpHlsAnalyzerPeReferenceAlias>(StringComparer.OrdinalIgnoreCase);
    int roleReportAliasCount = 0;
    foreach (JsonElement row in rows.EnumerateArray())
    {
        JsonElement rowAliases = row.GetProperty("observedRoslynBindingEdges");
        foreach (JsonElement edge in rowAliases.EnumerateArray())
        {
            Require(GetText(edge, "eventName") == "AssemblyLoadStop" && edge.GetProperty("success").ValueKind == JsonValueKind.True,
                "Role alias is not a successful AssemblyLoadStop observation.");
            AddExactObservedAlias(aliasInventory, new(
                checked((int)GetNumber(edge, "eventId")),
                edge.GetProperty("success").ValueKind == JsonValueKind.True,
                GetText(edge, "requestingAssembly"),
                GetText(edge, "requestedIdentity"),
                GetText(edge, "resultIdentity"),
                GetText(edge, "resultPath"),
                GetNumber(edge, "resultByteLength"),
                GetText(edge, "resultSha256")), loadedImages);
            roleReportAliasCount++;
        }
    }
    var unresolvedMissingPairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (JsonElement row in unresolvedEdgeSeed.GetProperty("rows").EnumerateArray())
    {
        foreach (JsonElement unresolvedEdge in row.GetProperty("UnresolvedEdges").EnumerateArray())
        {
            if (GetText(unresolvedEdge, "Reason") != "MissingExactImage") continue;
            string target = GetText(unresolvedEdge, "TargetMetadata");
            const string typeReferencePrefix = "TypeReference:";
            if (!target.StartsWith(typeReferencePrefix, StringComparison.Ordinal)) continue;
            string targetIdentity = target[typeReferencePrefix.Length..].Split(':', 2)[0];
            unresolvedMissingPairs.Add(IdentityKey(GetText(unresolvedEdge, "SourceAssemblyIdentity")) + "\0" + IdentityKey(targetIdentity));
        }
    }
    int closureGraphAliasCount = 0;
    foreach (JsonElement edge in closureReport.GetProperty("edges").EnumerateArray())
    {
        if (GetNumber(edge, "SuccessfulEventCount") <= 0 ||
            edge.GetProperty("RequesterContextMatched").ValueKind != JsonValueKind.True)
            continue;
        string aliasKey = IdentityKey(GetText(edge, "RequesterIdentity")) + "\0" + IdentityKey(GetText(edge, "RequestedIdentity"));
        if (!unresolvedMissingPairs.Contains(aliasKey)) continue;
        AddExactObservedAlias(aliasInventory, new(
            EventId: 291, Success: true,
            RequestingAssemblyIdentity: GetText(edge, "RequesterIdentity"),
            RequestedAssemblyIdentity: GetText(edge, "RequestedIdentity"),
            TargetAssemblyIdentity: GetText(edge, "ResolvedImageIdentity"),
            ResultPath: GetText(edge, "ResolvedImagePath"),
            ResultByteLength: GetNumber(edge, "ResolvedByteLength"),
            TargetSha256: GetText(edge, "ResolvedSha256")), loadedImages);
        closureGraphAliasCount++;
    }
    List<CSharpHlsAnalyzerPeReferenceAlias> aliases = aliasInventory.Values.ToList();
    Require(aliases.Count > 0 && aliases.Count <= CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.MaximumAliases,
        "Observed alias inventory is empty or outside its bound.");
    Require(roleReportAliasCount == 18 && closureGraphAliasCount == 10 && aliases.Count == 28,
        "Exact-run focused event alias sources/counts changed or failed to deduplicate by requester/request.");

    JsonElement analyzerRows = cscInputs.GetProperty("analyzers");
    Require(analyzerRows.ValueKind == JsonValueKind.Array && analyzerRows.GetArrayLength() == 10,
        "Expected ten exact Csc analyzer rows.");
    string cscInputRoot = Path.GetFullPath(Path.Combine(runDirectory, "csc-inputs")) + Path.DirectorySeparatorChar;
    var classifications = new List<CSharpHlsAnalyzerPeRoleSetClassificationV2>(analyzerRows.GetArrayLength());
    foreach (JsonElement analyzer in analyzerRows.EnumerateArray())
    {
        string relative = GetText(analyzer, "Path");
        Require(!Path.IsPathRooted(relative) && !relative.Contains('\\') &&
            !relative.Split('/').Any(s => s.Length == 0 || s is "." or ".."), "Unsafe analyzer input path.");
        string analyzerPath = Path.GetFullPath(Path.Combine(cscInputRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        Require(analyzerPath.StartsWith(cscInputRoot, StringComparison.OrdinalIgnoreCase), "Analyzer escaped the captured input root.");
        string sha = GetText(analyzer, "Sha256");
        int bytes = checked((int)GetNumber(analyzer, "bytes"));
        byte[] image = ReadPinned(analyzerPath, CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.MaximumImageBytes, sha,
            "Csc analyzer " + relative);
        Require(image.Length == bytes, "Csc analyzer row length mismatch.");
        classifications.Add(CSharpHlsAnalyzerPeRoleSetClassifierDiagnosticV2.Classify(
            relative, image, sha, closureImages, aliases));
    }

    var report = new
    {
        schema = "circuitweave.csharp-hls-analyzer-pe-role-set-run-diagnostic/v1",
        qualification = "DiagnosticOnly",
        admission = "NotAdmitted",
        runId,
        runManifestSha256 = runManifestSha,
        cscInputCaptureSha256 = cscInputsSha,
        runtimeBindingClosureSha256 = closureReportSha,
        roleReportSha256 = roleReportSha,
        managedLoadObservationSha256 = loadSha,
        unresolvedEdgeSeedReportSha256 = unresolvedEdgeSeedSha,
        pinnedRuntimeImages = closureImages.Count,
        observedAliasCount = aliases.Count,
        roleReportAliasCount,
        closureGraphAliasCount,
        unresolvedMissingAliasPairCount = unresolvedMissingPairs.Count,
        rows = classifications,
        completeRoleCount = classifications.Count(x => x.Classification == "Complete"),
        partialRoleCount = classifications.Count(x => x.Classification == "Partial"),
        unknownRoleCount = classifications.Count(x => x.Classification == "Unknown"),
        refusedCount = classifications.Count(x => x.Classification == "Refused"),
        claimLimits = new[]
        {
            "This version resolves only DiagnosticAnalyzer and SourceGenerator role ancestry from exact pinned PE metadata.",
            "No SDK/support role is inferred from paths, names, project inputs or role labels.",
            "The merged alias set adds only closure graph event-291 requester/request pairs present in unresolved MissingExactImage metadata edges; each target path, identity, byte length and SHA-256 must match one exact re-read closure image.",
            "The missing-edge candidate keys came from a separately pinned prior diagnostic report for the same run and upstream inputs; this report does not recursively seed itself.",
            "Unresolved metadata edges are bounded to 2,048 per root row; truncation is explicit and never clears unresolved status.",
            "Only generic-instantiation TypeSpecifications with an exact TypeDef/TypeRef generic definition are lowered; signatures are capped at 512 bytes and all other forms remain unresolved.",
            "Exact ExportedType forwarders are followed only through explicitly pinned full-identity images; malformed, ambiguous, missing-target, cyclic and over-limit chains remain unresolved or refused.",
            "Nested TypeReference scopes are followed only through a bounded parent chain ending at an exact AssemblyReference; unsupported scopes, namespace forms, cycles and depth overflow remain unresolved.",
            "All 49 runtime image bytes were re-read and SHA-256 checked against the exact run closure report; this remains DiagnosticOnly/NotAdmitted.",
            "The runtime closure report itself remains incomplete and does not establish generator callbacks or accepted zero-output."
        }
    };

    byte[] reportBytes = JsonSerializer.SerializeToUtf8Bytes(report, new JsonSerializerOptions { WriteIndented = true });
    string outputPath = Path.Combine(Path.GetTempPath(), "cw-analyzer-pe-role-set-v2-8080-exact-run.json");
    File.WriteAllBytes(outputPath, reportBytes);
    Console.WriteLine($"PASS exact-run role-set diagnostic run={runId} images={closureImages.Count} aliases={aliases.Count} complete={report.completeRoleCount} partial={report.partialRoleCount} unknown={report.unknownRoleCount} refused={report.refusedCount}");
    Console.WriteLine($"Report {outputPath} {reportBytes.Length} bytes SHA-256={Sha(reportBytes)}");
    foreach (CSharpHlsAnalyzerPeRoleSetClassificationV2 row in classifications)
        Console.WriteLine($"{row.Classification} roles=[{string.Join(',', row.Roles)}] reason={row.Reason} path={row.Path}");
}

static byte[] ReadPinned(string path, int maximumBytes, string expectedSha, string label)
{
    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
    if (stream.Length is < 1 || stream.Length > maximumBytes) throw new InvalidDataException(label + " exceeds its byte limit.");
    using var output = new MemoryStream(checked((int)stream.Length));
    byte[] buffer = new byte[32 * 1024];
    while (true)
    {
        int read = stream.Read(buffer, 0, buffer.Length);
        if (read == 0) break;
        if (output.Length + read > maximumBytes) throw new InvalidDataException(label + " grew beyond its byte limit.");
        output.Write(buffer, 0, read);
    }
    if (stream.Length != output.Length || Sha(output.GetBuffer().AsSpan(0, checked((int)output.Length))) != expectedSha)
        throw new InvalidDataException(label + " length/SHA-256 mismatch.");
    return output.ToArray();
}

static string GetText(JsonElement element, string property) =>
    element.GetProperty(property).ValueKind == JsonValueKind.String && element.GetProperty(property).GetString() is { } value
        ? value : throw new InvalidDataException("Invalid text property " + property);

static long GetNumber(JsonElement element, string property) =>
    element.GetProperty(property).TryGetInt64(out long value) ? value : throw new InvalidDataException("Invalid number property " + property);
