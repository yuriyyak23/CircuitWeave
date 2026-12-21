using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.HWIR;

/// <summary>Caller-pinned paths and byte identities for a bounded, research-only source-origin recheck.</summary>
public sealed record ResearchSourceOriginPinsV1(
    string SidecarSha256,
    string RunManifestSha256,
    string CscInputCaptureSha256,
    string ProjectSha256,
    string SourceSha256,
    string AssemblySha256,
    string RunId,
    string SourceRelativePath,
    string DeclaringType,
    string MethodName,
    string ParameterType,
    string ReturnType);

public sealed record ResearchSourceOriginEvidenceV1(
    string Status,
    string SourceRevision,
    string SidecarSha256,
    string RunManifestSha256,
    string CscInputCaptureSha256,
    string ProjectSha256,
    string SourceSha256,
    string AssemblySha256,
    string DeclaringType,
    string MethodSignature,
    string Disposition);

/// <summary>
/// Verifies the raw bytes and one exact managed method against independently supplied SHA-256 pins.
/// This deliberately reports research evidence only and cannot establish a source revision or canonical origin.
/// </summary>
public static class ResearchSourceOriginEvidenceVerifierV1
{
    public static ResearchSourceOriginEvidenceV1 Verify(
        string sidecarPath,
        string runManifestPath,
        string cscInputCapturePath,
        string projectPath,
        string sourceRoot,
        string assemblyPath,
        ResearchSourceOriginPinsV1 pins)
    {
        ArgumentNullException.ThrowIfNull(pins);
        CheckDigest(pins.SidecarSha256, nameof(pins.SidecarSha256));
        CheckDigest(pins.RunManifestSha256, nameof(pins.RunManifestSha256));
        CheckDigest(pins.CscInputCaptureSha256, nameof(pins.CscInputCaptureSha256));
        CheckDigest(pins.ProjectSha256, nameof(pins.ProjectSha256));
        CheckDigest(pins.SourceSha256, nameof(pins.SourceSha256));
        CheckDigest(pins.AssemblySha256, nameof(pins.AssemblySha256));

        byte[] sidecar = ReadPinned(sidecarPath, pins.SidecarSha256, "sidecar");
        JsonDocument binding = ParseCurrentResearchSidecar(sidecar, pins);
        byte[] manifest = ReadPinned(runManifestPath, pins.RunManifestSha256, "run manifest");
        byte[] cscCapture = ReadPinned(cscInputCapturePath, pins.CscInputCaptureSha256, "Csc input capture");
        byte[] project = ReadPinned(projectPath, pins.ProjectSha256, "project overlay");
        byte[] source = ReadPinned(ResolveUnder(sourceRoot, pins.SourceRelativePath), pins.SourceSha256, "source file");
        byte[] assembly = ReadPinned(assemblyPath, pins.AssemblySha256, "assembly");
        CheckCapturedRun(binding.RootElement, pins, manifest, cscCapture, project, source);
        string sourceSha = Sha256(source);
        string signature;
        using (MemoryStream stream = new MemoryStream(assembly, writable: false))
        using (PEReader pe = new PEReader(stream)) signature = VerifyAssemblyMethod(pe, pins);
        binding.Dispose();
        return new ResearchSourceOriginEvidenceV1(
            "ResearchOnly", "NotEstablished", pins.SidecarSha256, pins.RunManifestSha256,
            pins.CscInputCaptureSha256, pins.ProjectSha256, sourceSha, pins.AssemblySha256,
            pins.DeclaringType, signature, "DoNotPromoteSourceRevisionOrCandidateOnly");
    }

    private static string VerifyAssemblyMethod(PEReader pe, ResearchSourceOriginPinsV1 pins)
    {
        try
        {
            if (!pe.HasMetadata) throw Refuse("Pinned assembly has no CLI metadata.");
            MetadataReader reader = pe.GetMetadataReader();
            List<MethodDefinitionHandle> matches = new List<MethodDefinitionHandle>();
            foreach (TypeDefinitionHandle typeHandle in reader.TypeDefinitions)
            {
                TypeDefinition type = reader.GetTypeDefinition(typeHandle);
                string ns = reader.GetString(type.Namespace);
                string name = reader.GetString(type.Name);
                string fullName = string.IsNullOrEmpty(ns) ? name : ns + "." + name;
                if (!StringComparer.Ordinal.Equals(fullName, pins.DeclaringType)) continue;
                foreach (MethodDefinitionHandle methodHandle in type.GetMethods())
                {
                    MethodDefinition method = reader.GetMethodDefinition(methodHandle);
                    if (!StringComparer.Ordinal.Equals(reader.GetString(method.Name), pins.MethodName)) continue;
                    MethodSignature<string> signature = method.DecodeSignature(new MetadataTypeNameProvider(reader), null);
                    if (signature.GenericParameterCount == 0 && signature.ParameterTypes.SequenceEqual([pins.ParameterType], StringComparer.Ordinal) &&
                        signature.ReturnType == pins.ReturnType) matches.Add(methodHandle);
                }
            }
            if (matches.Count != 1) throw Refuse("Pinned method signature is absent or ambiguous in the pinned assembly.");
            return $"{pins.MethodName}({pins.ParameterType}):{pins.ReturnType}";
        }
        catch (HwCanonicalException) { throw; }
        catch (Exception ex) when (ex is BadImageFormatException or ArgumentException or InvalidOperationException)
        { throw Refuse("Pinned assembly could not be inspected: " + ex.GetType().Name); }
    }

    private sealed class MetadataTypeNameProvider(MetadataReader reader) : ISignatureTypeProvider<string, object?>
    {
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
        {
            PrimitiveTypeCode.Byte => "System.Byte",
            PrimitiveTypeCode.UInt16 => "System.UInt16",
            PrimitiveTypeCode.Void => "System.Void",
            _ => typeCode.ToString()
        };
        public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte rawTypeKind) => FullName(r.GetTypeDefinition(h).Namespace, r.GetTypeDefinition(h).Name);
        public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte rawTypeKind) => FullName(r.GetTypeReference(h).Namespace, r.GetTypeReference(h).Name);
        public string GetTypeFromSpecification(MetadataReader r, object? c, TypeSpecificationHandle h, byte rawTypeKind) => r.GetTypeSpecification(h).DecodeSignature(this, c);
        public string GetSZArrayType(string elementType) => elementType + "[]";
        public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[*]";
        public string GetByReferenceType(string elementType) => elementType + "&";
        public string GetPointerType(string elementType) => elementType + "*";
        public string GetGenericInstantiation(string genericType, System.Collections.Immutable.ImmutableArray<string> typeArguments) => genericType;
        public string GetGenericMethodParameter(object? c, int index) => "!!" + index;
        public string GetGenericTypeParameter(object? c, int index) => "!" + index;
        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
        public string GetPinnedType(string elementType) => elementType;
        public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";
        private string FullName(StringHandle ns, StringHandle name) { string n = reader.GetString(ns), t = reader.GetString(name); return n.Length == 0 ? t : n + "." + t; }
    }

    private static JsonDocument ParseCurrentResearchSidecar(byte[] bytes, ResearchSourceOriginPinsV1 pins)
    {
        try
        {
            JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
            JsonElement root = doc.RootElement;
            if (Text(root, "schema") != "circuitweave.local-source-origin-recheck/v1" || Text(root, "status") != "ResearchOnly" ||
                Text(root, "sourceRevision") != "NotEstablished" || Text(root, "runId") != pins.RunId ||
                Text(root, "textComparison") != "CRLF to LF only") throw Refuse("Sidecar is not the pinned current research recheck.");
            return doc;
        }
        catch (JsonException ex) { throw Refuse("Malformed research sidecar: " + ex.Message); }
    }

    private static void CheckCapturedRun(JsonElement root, ResearchSourceOriginPinsV1 pins, byte[] manifest, byte[] csc, byte[] project, byte[] source)
    {
        using JsonDocument manifestDoc = JsonDocument.Parse(manifest, new JsonDocumentOptions { MaxDepth = 32 });
        using JsonDocument cscDoc = JsonDocument.Parse(csc, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement run = manifestDoc.RootElement;
        JsonElement compilerInputs = cscDoc.RootElement;
        if (Text(run, "schema") != "circuitweave.8080-captured-run/v5" || Text(run, "runId") != pins.RunId ||
            Text(compilerInputs, "schema") != "circuitweave.8080-csc-input-capture/v1")
            throw Refuse("Pinned artifacts are not the captured run and Csc-input schemas.");
        JsonElement cscRef = run.GetProperty("cscInputs");
        if (Text(cscRef, "sha256") != Sha256(csc) || Text(cscRef, "path") != "csc-inputs/csc-input-capture.json")
            throw Refuse("Run manifest does not reference the pinned Csc input capture.");
        JsonElement projectRef = run.GetProperty("project");
        if (Text(projectRef, "sha256") != Sha256(project) || Text(compilerInputs, "projectSha256") != Sha256(project))
            throw Refuse("Captured Csc inputs do not reference the pinned project bytes.");
        JsonElement capturedInput = compilerInputs.GetProperty("sourceInputs").EnumerateArray()
            .SingleOrDefault(e => Text(e, "Path") == pins.SourceRelativePath);
        if (capturedInput.ValueKind == JsonValueKind.Undefined ||
            capturedInput.GetProperty("bytes").GetInt64() != source.Length || Text(capturedInput, "Sha256") != Sha256(source))
            throw Refuse("Csc input capture does not contain the pinned source bytes.");
        JsonElement m = root.GetProperty("runManifest");
        JsonElement c = root.GetProperty("cscInputManifest");
        if (m.GetProperty("byteLength").GetInt64() != manifest.Length || Text(m, "sha256") != Sha256(manifest) ||
            c.GetProperty("byteLength").GetInt64() != csc.Length || Text(c, "sha256") != Sha256(csc))
            throw Refuse("Pinned run or Csc capture bytes disagree with the sidecar.");
        if (Text(root, "runId") != pins.RunId) throw Refuse("Run identifier mismatch.");
        JsonElement overlay = root.GetProperty("projectOverlay").GetProperty("capture");
        if (overlay.GetProperty("byteLength").GetInt64() != project.Length || Text(overlay, "sha256") != Sha256(project))
            throw Refuse("Pinned project bytes disagree with the project overlay capture.");
        JsonElement sourceRow = root.GetProperty("authoredSources").EnumerateArray().SingleOrDefault(e => Text(e, "path") == pins.SourceRelativePath);
        if (sourceRow.ValueKind == JsonValueKind.Undefined) throw Refuse("Pinned source path is absent from the sidecar.");
        JsonElement captured = sourceRow.GetProperty("captured");
        if (captured.GetProperty("byteLength").GetInt64() != source.Length || Text(captured, "sha256") != Sha256(source))
            throw Refuse("Pinned source bytes disagree with the sidecar capture.");
        if (Text(root, "sourceRevision") != "NotEstablished") throw Refuse("Research evidence cannot establish source revision.");
    }

    private static string Text(JsonElement element, string property) => element.GetProperty(property).GetString() ?? throw Refuse($"Missing text property {property}.");

    private static byte[] ReadPinned(string path, string digest, string label)
    {
        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { throw Refuse($"Cannot read pinned {label}: {ex.GetType().Name}."); }
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(digest), Convert.FromHexString(Sha256(bytes))))
            throw Refuse($"Pinned {label} bytes failed SHA-256 verification.");
        return bytes;
    }

    private static string ResolveUnder(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains('\\'))
            throw Refuse("Source path must be a safe relative path.");
        string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(fullRoot, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw Refuse("Source path escapes the pinned source root.");
        return full;
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static void CheckDigest(string value, string name)
    {
        if (value is null || value.Length != 64 || value.Any(c => c is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))
            throw Refuse($"{name} must be a lowercase SHA-256 pin.");
    }
    private static HwCanonicalException Refuse(string message) => new("HWI0424", message);
}
