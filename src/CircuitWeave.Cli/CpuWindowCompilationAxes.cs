using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

/// <summary>Classify independently admitted compiler snapshots for a single RW-47 input axis.</summary>
internal static class CpuWindowCompilationAxes
{
    internal static object Compare(string axis, byte[] baselineRequest, byte[] candidateRequest,
        CpuWindowCheckpointSnapshot baseline, CpuWindowCheckpointSnapshot candidate, CancellationToken token)
    {
        static void Require(bool condition, string reason)
        {
            if (!condition) throw new VerificationRefusal("RW47-COMPILATION-AXIS", reason);
        }
        static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        static string ShapeHash(JsonNode node) => Hash(Encoding.UTF8.GetBytes(node.ToJsonString()));
        Require(axis is "source" or "reference" or "options", "Unsupported axis.");
        ArgumentNullException.ThrowIfNull(baselineRequest);
        ArgumentNullException.ThrowIfNull(candidateRequest);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(candidate);

        (JsonObject FixedInputs, JsonArray Axis, string Snapshot, string Commit) Open(byte[] bytes,
            CpuWindowCheckpointSnapshot checkpoint)
        {
            token.ThrowIfCancellationRequested();
            var pins = checkpoint.Handle.Pins;
            Require(pins.AttemptId != Guid.Empty && Hash(bytes) == pins.RequestSha256, "Request pin differs.");
            var result = CSharpHlsRequestReaderV2.ReadForProduction(bytes, pins.RequestSha256, out var transition, token);
            Require(result is { Status: "Ready", Request: not null, Inputs: not null, SelectedRoot: not null } &&
                transition is null && result.PackedTransition is null && result.RamTransition is null &&
                result.SnapshotDigest == pins.SnapshotSha256, "Expected an ordinary pinned CPU compilation request.");
            var request = result.Request!;
            var snapshot = request.Snapshot;
            // Generator and framework-reference attestations bind additional inputs. Their changes
            // need a separately specified comparison contract.
            Require(snapshot.GeneratedSources is not { Count: > 0 } && snapshot.GeneratorInputs is null &&
                snapshot.GeneratorObservation is null && snapshot.GeneratorAttestation is null &&
                snapshot.InternalFrameworkReferenceProfile is null, "Root generator or framework authority is unsupported.");
            static CSharpHlsSnapshotFileV1 WithoutBytes(CSharpHlsSnapshotFileV1 file) => file with { Base64 = "" };
            static CSharpHlsProjectNodeSnapshotV1 NormalizeProject(CSharpHlsProjectNodeSnapshotV1 project) => project with
            {
                Sources = project.Sources.Select(WithoutBytes).ToArray(),
                MetadataReferences = project.MetadataReferences.Select(WithoutBytes).ToArray(),
                ProjectReferences = project.ProjectReferences.Select(NormalizeProject).ToArray()
            };
            var normalizedSnapshot = snapshot with
            {
                Sources = snapshot.Sources.Select(WithoutBytes).ToArray(),
                MetadataReferences = snapshot.MetadataReferences.Select(WithoutBytes).ToArray(),
                ProjectReferences = snapshot.ProjectReferences?.Select(NormalizeProject).ToArray()
            };
            var normalizedRequest = request with { Snapshot = normalizedSnapshot,
                Companion = request.Companion with { Base64 = "" } };
            var rest = JsonSerializer.SerializeToNode(normalizedRequest)!.AsObject();
            rest.Remove("Companion");
            rest.Remove("CaptureSha256");
            // Companion snapshot and source declaration pins are derived from the admitted input.
            // Preserve all selectors and intent fields, including roots not selected by this request.
            var companion = result.Companions ?? throw new InvalidDataException("Missing admitted companion.");
            var normalizedCompanion = companion with
            {
                SnapshotSha256 = "",
                Roots = companion.Roots.Select(entry => axis == "source" ? entry with
                { SourceSha256 = "", DeclarationStart = 0, DeclarationLength = 0 } : entry).ToArray()
            };
            rest["CompanionContract"] = JsonSerializer.SerializeToNode(normalizedCompanion);
            if (axis == "source") rest["SourceIdentity"]!.AsObject().Remove("Commit");
            var root = rest["Snapshot"]!.AsObject();
            var selected = new JsonArray();
            if (axis == "options")
            {
                selected.Add(new JsonObject { ["Configuration"] = rest["Configuration"]?.DeepClone() });
                rest.Remove("Configuration");
            }
            void Project(JsonObject project, string location, bool isRoot)
            {
                token.ThrowIfCancellationRequested();
                if (!isRoot)
                    Require(project["GeneratedSources"] is not JsonArray { Count: > 0 } &&
                        project["GeneratorInputs"] is null && project["GeneratorObservation"] is null &&
                        project["GeneratorAttestation"] is null && project["FrameworkReferenceProfile"] is null,
                        "Nested generator or framework authority is unsupported.");
                string? field = axis switch { "source" => "Sources", "reference" => "MetadataReferences", _ => null };
                if (field is not null)
                {
                    var files = project[field] as JsonArray ?? throw new InvalidDataException("Missing compiler file list.");
                    var identities = new JsonArray();
                    foreach (var file in files)
                    {
                        var entry = file!.AsObject();
                        identities.Add(new JsonObject { ["Path"] = entry["Path"]?.DeepClone(),
                            ["Sha256"] = entry["Sha256"]?.DeepClone() });
                    }
                    selected.Add(new JsonObject { ["Project"] = location, [field] = identities });
                    project.Remove(field);
                }
                else
                {
                    var options = new JsonObject { ["Project"] = location };
                    foreach (string key in new[] { "Defines", "NullableMode", "ImplicitUsingsMode", "LanguageVersion", "OutputType" }
                        .Concat(isRoot ? Array.Empty<string>() : new[] { "Configuration" }))
                    {
                        if (project.TryGetPropertyValue(key, out JsonNode? value))
                        {
                            options[key] = value?.DeepClone();
                            project.Remove(key);
                        }
                    }
                    selected.Add(options);
                }
                if (project["ProjectReferences"] is JsonArray children)
                    for (int i = 0; i < children.Count; i++)
                        Project(children[i]!.AsObject(), location + "/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), false);
            }
            Project(root, "root", true);
            RequireStepBinding(result, request, checkpoint);
            return (rest, selected, result.SnapshotDigest!, request.SourceIdentity.Commit);
        }

        void RequireStepBinding(CSharpHlsRequestResultV2 result, CSharpHlsRequestV2 request,
            CpuWindowCheckpointSnapshot checkpoint)
        {
            var root = result.SelectedRoot!;
            // The companion pins raw file bytes. The exact symbol fingerprint is
            // resolved from the compiler snapshot and carried by the STA calendar.
            Require(string.Equals(root.SourceSha256, Hash(checkpoint.StepSource.AsSpan()), StringComparison.OrdinalIgnoreCase),
                "Companion Step source bytes differ from the retained checkpoint.");
            Require(request.Toolchain.RoslynVersion == typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.GetName().Version?.ToString(),
                "The loaded Roslyn version differs from the request.");
            var toolchain = new HwToolchainIdentity(request.Toolchain.SdkVersion, request.Toolchain.LanguageVersion,
                request.ProfileId, request.Toolchain.BackendId, request.Toolchain.RoslynVersion);
            var resolved = CSharpHlsCompanionResolverV1.Resolve(Convert.FromBase64String(request.Companion.Base64),
                checkpoint.Handle.Pins.SnapshotSha256, request.SourceIdentity.Repository, request.SourceIdentity.Commit,
                result.Inputs!, toolchain, token);
            var step = resolved.Bindings.SingleOrDefault(binding => binding.BindingId == root.RootId)?.Source;
            Require(step is not null, $"The selected Step companion did not resolve ({resolved.Code}).");
            string exactSymbol;
            try
            {
                exactSymbol = result.Inputs!.ResolveMethodDocumentationId(step!, token);
            }
            catch (Exception ex) when (ex is RoslynHardwareResolutionException or InvalidDataException or ArgumentException)
            {
                throw new VerificationRefusal("RW47-COMPILATION-AXIS", "Cannot resolve the selected Step identity: " + ex.Message);
            }

            foreach (var plan in new[] { checkpoint.Dedicated.Plan, checkpoint.Shared.Plan })
            {
                foreach (var schedule in plan.Schedules)
                {
                    token.ThrowIfCancellationRequested();
                    if (schedule is null) continue;
                    Require(schedule.Problem.BirIntent is { } intent &&
                        intent.SymbolDigest == step!.SymbolDigest && intent.ExactSymbol == exactSymbol,
                        "The selected Step symbol differs from a retained STA calendar.");
                }
            }
        }

        var a = Open(baselineRequest, baseline);
        var b = Open(candidateRequest, candidate);
        var baselinePins = baseline.Handle.Pins;
        var candidatePins = candidate.Handle.Pins;
        Require(baselinePins.InitialImageSha256 == candidatePins.InitialImageSha256, "CPU image changed.");
        Require(JsonNode.DeepEquals(a.FixedInputs, b.FixedInputs), "Unrelated request, authority or compiler input changed.");
        string aHash = ShapeHash(a.Axis), bHash = ShapeHash(b.Axis);
        Require(aHash != bHash && a.Snapshot != b.Snapshot, "Selected axis or compiler snapshot did not change.");
        token.ThrowIfCancellationRequested();
        return new { schema = "circuitweave.cpu-compilation-axes/v1", status = "CandidateOnly", verification = "NotRun",
            classified = axis, baseline = new { axisSha256 = aHash, snapshotSha256 = a.Snapshot,
                baselinePins.RequestSha256, sourceCommit = a.Commit },
            candidate = new { axisSha256 = bHash, snapshotSha256 = b.Snapshot,
                candidatePins.RequestSha256, sourceCommit = b.Commit },
            sourceProvenanceChanged = a.Commit != b.Commit };
    }
}
