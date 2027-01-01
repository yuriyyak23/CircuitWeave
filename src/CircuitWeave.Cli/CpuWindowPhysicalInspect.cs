using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

internal static partial class CpuWindowInspectCommand
{
    // One file per side. Bound the raw bytes before decoding any base64, and
    // the number of JSON tokens separately to bound collection allocations.
    private const int PhysicalInputLimit = 256 * 1024 * 1024;

    internal static JsonSerializerOptions PhysicalInputOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(type =>
        {
            // Audit digests are computed from the receipt, never supplied by a file.
            if (type.Type != typeof(CircuitWeave.ToolBridge.ToolAuditRecord)) return;
            foreach (var member in type.Properties.Where(p => p.Name == "DeterministicDigest").ToArray())
                type.Properties.Remove(member);
        });
        return new()
        {
            TypeInfoResolver = resolver,
            AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true,
            MaxDepth = 32
        };
    }

    internal static CpuWindowPhysicalReportInput ReadPhysical(string path, string digest, CancellationToken token)
    {
        var bytes = ReadPinnedJson(path, digest, PhysicalInputLimit, token);
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 32 });
        int count = 0;
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            if (++count > 16_384)
                throw new InvalidDataException("CPU physical report exceeds the JSON token budget.");
        }
        var input = JsonSerializer.Deserialize<CpuWindowPhysicalReportInput>(bytes, PhysicalInputOptions());
        token.ThrowIfCancellationRequested();
        if (input is not { Target: { Descriptor: not null, Sky130HdProfile: not null },
                Pins: not null, Report: not null, Chain: not null })
            throw new InvalidDataException("Expected target, pins, raw physical reports and a complete stage chain.");
        return input;
    }

    internal static int RunPhysical(string[] args)
    {
        var optionNames = args.Where((_, i) => i >= 2 && i % 2 == 0).ToHashSet(StringComparer.Ordinal);
        bool mapping = optionNames.Contains("--mapping-capture") || optionNames.Contains("--mapping-capture-sha256");
        bool mappingTools = optionNames.Contains("--mapping-tools") || optionNames.Contains("--mapping-tools-sha256");
        string[] files = ["--dedicated-physical", "--shared-physical"];
        if (mapping) files = [.. files, "--mapping-capture"];
        if (mappingTools) files = [.. files, "--mapping-tools"];
        var options = CaptureOptions(args, files);
        using var cancellation = new CancellationTokenSource();
        void Cancel(object? _, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            cancellation.Cancel();
        }

        Console.CancelKeyPress += Cancel;
        try
        {
            var token = cancellation.Token;
            if (mappingTools && !mapping)
                throw new VerificationRefusal("FG-CPU-WINDOW-PHYSICAL-MAPPING", "Independent mapping tools require a mapping capture.");
            var expected = ReadPins(options["--pins"], options["--pins-sha256"], token);
            string root = HardwareBuildSessionFactory.RequireCanonicalDirectory(options["--stage-root"]);
            var store = new CompilerStageStore(root);
            string address = options["--manifest-sha256"];
            var dedicated = ReadPhysical(options["--dedicated-physical"], options["--dedicated-physical-sha256"], token);
            var shared = ReadPhysical(options["--shared-physical"], options["--shared-physical-sha256"], token);
            var comparison = CSharpHlsCompileService.CompareRetainedCpuWindowPhysicalReports(
                store, address, expected, dedicated, shared, token);
            static object Describe(CpuWindowPhysicalVariantReport side, CpuWindowPhysicalReportInput input) => new
            {
                compilerInvocation = side.Variant.Invocation,
                rtlSha256 = side.Variant.RtlSha256,
                mappedNetlistSha256 = input.Target.NetlistDigest,
                profilePlanSha256 = side.Result.Receipt.PlanDigest,
                stageChainSha256 = side.Result.StageChainDigest,
                toolInvocationSha256 = side.Result.Receipt.ToolInvocationDigest,
                status = side.Result.Receipt.Status.ToString(),
                diagnosticCode = side.Result.Receipt.DiagnosticCode,
                signoff = side.Result.Signoff.Status.ToString(),
                metrics = side.Metrics
            };
            var profile = dedicated.Target.Sky130HdProfile!;
            var target = dedicated.Target.Descriptor!;
            object? mappingEvidence = null;
            if (mapping)
            {
                string capturePin = options["--mapping-capture-sha256"];
                byte[] capture = ReadPinnedJson(options["--mapping-capture"], capturePin, PhysicalMappingLimit, token);
                string? toolsPin = options.GetValueOrDefault("--mapping-tools-sha256");
                byte[]? tools = toolsPin is null ? null :
                    ReadPinnedJson(options["--mapping-tools"], toolsPin, PhysicalMappingToolsLimit, token);
                mappingEvidence = CheckPhysicalMapping(capture, capturePin, comparison, dedicated,
                    options["--dedicated-physical-sha256"], shared, options["--shared-physical-sha256"], token,
                    tools, toolsPin);
            }
            var report = new
            {
                schemaVersion = mappingTools ? "cw.cpu-window-physical-inspection/v3" :
                    mapping ? "cw.cpu-window-physical-inspection/v2" : "cw.cpu-window-physical-inspection/v1",
                manifestSha256 = address, attemptId = expected.AttemptId,
                scope = comparison.SharedMinusDedicated is null ? "Blocked" : "ReportOnly",
                rtlToMappedNetlist = mapping ? "PinnedMappingCaptureMatched" : "Unverified", qualification = "NotRun", tapeoutReady = false,
                conditions = new
                {
                    target.Part, target.ClockPeriodNs, profile.Corner, profile.PdkRevision,
                    profile.VoltageVolts, profile.TemperatureC, dedicated.Target.ConstraintDigest,
                    dedicated.Target.TechnologyLibraryDigest
                },
                dedicatedCaptureSha256 = options["--dedicated-physical-sha256"],
                sharedCaptureSha256 = options["--shared-physical-sha256"],
                dedicated = Describe(comparison.Dedicated, dedicated),
                shared = Describe(comparison.Shared, shared),
                sharedMinusDedicated = comparison.SharedMinusDedicated
            };
            string json;
            if (mapping)
            {
                var document = JsonSerializer.SerializeToNode(report)!.AsObject();
                document["mappingEvidence"] = JsonSerializer.SerializeToNode(mappingEvidence);
                if (mappingTools)
                {
                    document["mappingToolsSha256"] = options["--mapping-tools-sha256"];
                    document["mappingToolIdentity"] = "PinnedToolDeclarationMatched";
                }
                json = document.ToJsonString();
            }
            else
                json = JsonSerializer.Serialize(report);
            CpuWindowCheckpointStore.Recheck(store, address, token);
            token.ThrowIfCancellationRequested();
            Console.WriteLine(json);
            return comparison.SharedMinusDedicated is null ? 2 : 0;
        }
        catch (VerificationRefusal refusal)
        {
            Console.Error.WriteLine($"{refusal.Code}: {refusal.Message}");
            return 2;
        }
        finally
        {
            Console.CancelKeyPress -= Cancel;
        }
    }
}
