using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

internal static partial class CSharpHlsExactCaptureBindingV1
{
    // The caller has already authenticated the request and its generator attestations,
    // and bound the receipt to the compiler invocation for this node.
    private static void CheckGeneratedOutputs(CSharpHlsSnapshotV1 snapshot, JsonElement bindingNode,
        JsonElement generatedReceipt, JsonElement observedInputs, CompilerWitnessReader? witness)
    {
        string? projectId = bindingNode.GetProperty("projectId").GetString();
        if (projectId == "")
            throw new InvalidDataException("Invalid generator receipt project identity.");
        string projectSha = bindingNode.GetProperty("projectSha256").GetString() ?? "";
        IReadOnlyList<CSharpHlsGeneratedSourceV1>? outputs;
        IReadOnlyList<CSharpHlsSnapshotFileV1> sources;
        IReadOnlyList<CSharpHlsSnapshotFileV1> references;
        CSharpHlsGeneratorInputCaptureV1? generatorInputs;
        if (projectId is null)
        {
            if (snapshot.ProjectSha256 != projectSha)
                throw new InvalidDataException("Generator receipt root project differs from the request.");
            outputs = snapshot.GeneratedSources;
            sources = snapshot.Sources;
            references = snapshot.MetadataReferences;
            generatorInputs = snapshot.GeneratorInputs;
        }
        else
        {
            List<CSharpHlsProjectNodeSnapshotV1> matches = [];
            void Visit(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes)
            {
                if (nodes is null) return;
                foreach (CSharpHlsProjectNodeSnapshotV1 node in nodes)
                {
                    if (node.ProjectId == projectId && node.ProjectSha256 == projectSha) matches.Add(node);
                    Visit(node.ProjectReferences);
                }
            }
            Visit(snapshot.ProjectReferences);
            if (matches.Count != 1)
                throw new InvalidDataException("Generator receipt project identity is ambiguous or missing.");
            outputs = matches[0].GeneratedSources;
            sources = matches[0].Sources;
            references = matches[0].MetadataReferences;
            generatorInputs = matches[0].GeneratorInputs;
        }

        Dictionary<(string Kind, string Path), (string Sha256, long Length)> expectedInputs = [];
        HashSet<string> generatedPaths = (outputs ?? []).Select(output => output.Path).ToHashSet(StringComparer.Ordinal);
        void AddInputs(string kind, IReadOnlyList<CSharpHlsSnapshotFileV1>? files)
        {
            foreach (CSharpHlsSnapshotFileV1 file in files ?? [])
            {
                string path = file.Path.Replace('\\', '/');
                if (kind == "source" && generatedPaths.Contains(file.Path)) continue;
                byte[] bytes = Convert.FromBase64String(file.Base64);
                if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != file.Sha256 ||
                    !expectedInputs.TryAdd((kind, path), (file.Sha256, bytes.LongLength)))
                    throw new InvalidDataException("Invalid authenticated compiler input inventory.");
            }
        }
        AddInputs("source", sources);
        AddInputs("metadataReference", references);
        AddInputs("analyzer", generatorInputs?.Analyzers);
        AddInputs("additionalFile", generatorInputs?.AdditionalFiles);
        AddInputs("analyzerConfig", generatorInputs?.AnalyzerConfigs);
        AddInputs("embeddedFile", generatorInputs?.EmbeddedFiles);
        AddInputs("analyzerDependency", generatorInputs?.AnalyzerDependencies);
        foreach (JsonElement input in observedInputs.EnumerateArray())
        {
            string kind = input.GetProperty("kind").GetString() ?? "";
            if (kind == "responseFile") continue;
            string path = input.GetProperty("relativePath").GetString()?.Replace('\\', '/') ?? "";
            if (!expectedInputs.Remove((kind, path), out var expectedInput) ||
                expectedInput.Sha256 != input.GetProperty("sha256").GetString() ||
                expectedInput.Length != input.GetProperty("byteLength").GetInt64())
                throw new InvalidDataException("Observed compiler input differs from the authenticated snapshot.");
        }
        if (expectedInputs.Count != 0)
            throw new InvalidDataException("Observed compiler inputs omit authenticated snapshot files.");

        Dictionary<string, CSharpHlsGeneratedSourceV1> expected = new(StringComparer.Ordinal);
        foreach (CSharpHlsGeneratedSourceV1 output in outputs ?? [])
        {
            witness?.CheckGenerator(output.GeneratorTypeIdentity, output.AnalyzerSha256);
            int split = output.GeneratorTypeIdentity.IndexOf("::", StringComparison.Ordinal);
            if (split <= 0 || split + 2 >= output.GeneratorTypeIdentity.Length ||
                output.GeneratorTypeIdentity.IndexOfAny(['/', '\\']) >= 0)
                throw new InvalidDataException("Invalid generator output identity.");
            string path = output.GeneratorTypeIdentity[..split] + "/" +
                output.GeneratorTypeIdentity[(split + 2)..] + "/" + output.HintName;
            if (!expected.TryAdd(path, output))
                throw new InvalidDataException("Duplicate generator output identity.");
        }
        foreach (JsonElement file in generatedReceipt.GetProperty("files").EnumerateArray())
        {
            string path = file.GetProperty("path").GetString()?.Replace('\\', '/') ?? "";
            string sha = file.GetProperty("sha256").GetString() ?? "";
            if (!expected.Remove(path, out CSharpHlsGeneratedSourceV1? output) || output.Sha256 != sha ||
                !SnapshotFileLength(output.Path, sha, file.GetProperty("bytes").GetInt64()))
                throw new InvalidDataException("Generated receipt differs from the authenticated source inventory.");
        }
        if (expected.Count != 0)
            throw new InvalidDataException("Generated receipt omits authenticated source outputs.");

        bool SnapshotFileLength(string path, string sha, long length)
        {
            CSharpHlsSnapshotFileV1[] matches = sources.Where(file => file.Path == path && file.Sha256 == sha).Take(2).ToArray();
            if (matches.Length != 1 || matches[0].Base64 is not { } encoded) return false;
            byte[] bytes = Convert.FromBase64String(encoded);
            return bytes.LongLength == length && Convert.ToHexStringLower(SHA256.HashData(bytes)) == sha;
        }

    }
}
