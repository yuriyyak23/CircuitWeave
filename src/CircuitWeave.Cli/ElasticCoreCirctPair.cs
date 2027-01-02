using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Contracts;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Pairs the same validated handshake wrapper with two pinned core implementations.</summary>
internal static class ElasticCoreCirctPair
{
    private const string WrapperPrefix =
        "// Candidate only. Global stall preserves all pipeline stages.\n// core-rtl-sha256: ";

    internal static string Build(ElasticHandshakePlan plan, byte[] nativeCore, byte[] nativeWrapper,
        string checkedSvReceipt, string reportSha256, string svReceiptSha256, Guid originalInvocation,
        string handshakeSha256, CancellationToken token, IReadOnlyDictionary<string, string> options)
    {
        token.ThrowIfCancellationRequested();
        // The caller has already reopened the audited core receipt against the
        // exact source, schedule, MLIR and native wrapper.
        var receipt = JsonSerializer.Deserialize<JsonElement>(checkedSvReceipt, ClockedParityCommand.Strict);
        string circtText = receipt.GetProperty("systemVerilogText").GetString()!;
        string circtCoreSha = receipt.GetProperty("systemVerilogSha256").GetString()!;
        var utf8 = new UTF8Encoding(false, true);
        byte[] circtCore = utf8.GetBytes(circtText);

        if (Sha(nativeCore) != plan.RtlSha256 || Sha(nativeWrapper) != plan.WrapperSha256 ||
            Sha(circtCore) != circtCoreSha || receipt.GetProperty("top").GetString() != plan.CoreModule ||
            receipt.GetProperty("wrapperSha256").GetString() != plan.WrapperSha256 ||
            plan.CoreModule == plan.WrapperModule)
            throw Refuse("Core and wrapper identities differ.");

        // Wrap emits this exact provenance line. Change only the digest,
        // keeping all declarations, connections and sequential logic identical.
        string wrapper = utf8.GetString(nativeWrapper);
        string expected = WrapperPrefix + plan.RtlSha256 + "\n";
        if (!wrapper.StartsWith(expected, StringComparison.Ordinal) ||
            wrapper.IndexOf("// core-rtl-sha256:", WrapperPrefix.Length, StringComparison.Ordinal) >= 0)
            throw Refuse("Native wrapper provenance marker differs.");
        byte[] circtWrapper = utf8.GetBytes(WrapperPrefix + circtCoreSha + "\n" + wrapper[expected.Length..]);

        const int limit = CSharpHlsProducerReceiptContractV1.MaximumBytes - 2;
        long total = (long)nativeCore.Length + nativeWrapper.Length + circtCore.Length + circtWrapper.Length + 2;
        if (total > limit * 3L / 4)
            throw Refuse("Combined wrapper pair exceeds the response budget.");

        byte[] native = [.. nativeCore, (byte)'\n', .. nativeWrapper];
        byte[] circt = [.. circtCore, (byte)'\n', .. circtWrapper];
        var payload = new
        {
            schema = "circuitweave.elastic-core-circt-wrapper-pair/v1", status = "CandidateOnly",
            reportSha256, svReceiptSha256, originalInvocation, currentInvocation = plan.Invocation,
            plan.RequestSha256, plan.SnapshotSha256, plan.HwirSha256, plan.CanonicalHwirDigest,
            plan.ArchitectureSha256, handshakeSha256, top = plan.WrapperModule, coreTop = plan.CoreModule,
            plan.Ports, plan.OutputStages, plan.MaximumInflight, unstalledEdges = plan.LatencyEnabledEdges,
            native = new { coreRtlSha256 = plan.RtlSha256, wrapperSha256 = plan.WrapperSha256,
                rtlSha256 = Sha(native), rtlBytes = native },
            circt = new { coreRtlSha256 = circtCoreSha, wrapperSha256 = Sha(circtWrapper),
                rtlSha256 = Sha(circt), rtlBytes = circt },
            rtlSimulation = "NotRun", publication = "NotRun"
        };
        using var buffer = new BoundedCaptureStream(limit, token);
        if (options.TryGetValue("--elastic-core-pair-expectations", out string? expectationPath))
        {
            string expectationPin = options["--elastic-core-pair-expectations-sha256"];
            var prepared = ElasticCoreCirctScenario.Prepare(plan, originalInvocation, reportSha256,
                svReceiptSha256, expectationPath, expectationPin, token);
            var document = JsonSerializer.SerializeToNode(payload, JsonSerializerOptions.Web)!.AsObject();
            bool compact = options.GetValueOrDefault("--elastic-core-compact-plan") == "true";
            document["schema"] = compact ? "circuitweave.elastic-core-circt-ext03-plan/v2" :
                "circuitweave.elastic-core-circt-ext03-plan/v1";
            document["expectationsSha256"] = expectationPin;
            if (compact)
            {
                document["scenarioContract"] = JsonSerializer.SerializeToNode(new
                {
                    prepared.Scenario.Ports, prepared.Scenario.Clocked, prepared.Scenario.ClockContractText,
                    prepared.Scenario.ClockedPair
                }, JsonSerializerOptions.Web);
                document["vectorCount"] = prepared.Scenario.Vectors.Count;
            }
            else
                document["scenario"] = JsonSerializer.SerializeToNode(prepared.Scenario, JsonSerializerOptions.Web);
            document["planSha256"] = prepared.PlanSha256;
            document["clockSha256"] = prepared.ClockSha256;
            document["harnessSha256"] = prepared.HarnessSha256;
            document["driverSha256"] = prepared.DriverSha256;
            document["transfers"] = JsonSerializer.SerializeToNode(prepared.Transfers, JsonSerializerOptions.Web);
            JsonSerializer.Serialize(buffer, document, JsonSerializerOptions.Web);
        }
        else
            JsonSerializer.Serialize(buffer, payload, JsonSerializerOptions.Web);
        token.ThrowIfCancellationRequested();
        return utf8.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length));
    }

    internal static void RequireMatchedWrappers(byte[] native, string nativeCore, string nativeWrapper,
        byte[] circt, string circtCore, string circtWrapper, string top,
        IReadOnlyList<HwPortContract> ports)
    {
        var nativeBody = ReadWrapperBody(native, nativeCore, nativeWrapper);
        var circtBody = ReadWrapperBody(circt, circtCore, circtWrapper);
        if (!nativeBody.SequenceEqual(circtBody))
            throw Refuse("Native and CIRCT wrapper bodies differ.");

        // The wrapper emitter always emits escaped ANSI declarations in port
        // order. Bind offsets and signed payload widths to those actual bytes.
        static string Escape(string id) => "\\" + id + " ";
        var declarations = ports.Select(port =>
            $"{(port.Direction == HwPortDirection.Input ? "input" : "output")} logic " +
            $"{(port.Type.Signedness == HwSignedness.Signed ? "signed " : "")}" +
            $"{(port.Type.Width == 1 ? "" : $"[{port.Type.Width - 1}:0] ")}{Escape(port.Name)}");
        byte[] expected = Encoding.UTF8.GetBytes($"module {Escape(top)}({string.Join(", ", declarations)});\n");
        if (!nativeBody.StartsWith(expected))
            throw Refuse("Embedded wrapper header differs from the declared top and ordered typed ports.");
    }

    private static ReadOnlySpan<byte> ReadWrapperBody(byte[] combined, string coreSha, string wrapperSha)
    {
        if (!ExternalSimulationDigests.IsSha256(coreSha) || !ExternalSimulationDigests.IsSha256(wrapperSha))
            throw Refuse("Missing core or wrapper pin.");
        byte[] boundary = Encoding.ASCII.GetBytes("\n" + WrapperPrefix);
        int split = combined.AsSpan().IndexOf(boundary);
        if (split <= 0 || combined.AsSpan(split + 1).IndexOf(boundary) >= 0)
            throw Refuse("Expected one boundary between the core and its wrapper.");

        ReadOnlySpan<byte> wrapper = combined.AsSpan(split + 1);
        byte[] header = Encoding.ASCII.GetBytes(WrapperPrefix + coreSha + "\n");
        if (wrapper.Length <= header.Length || !wrapper.StartsWith(header) ||
            Sha(combined.AsSpan(0, split)) != coreSha || Sha(wrapper) != wrapperSha)
            throw Refuse("Embedded core or wrapper bytes differ from their pins.");
        return wrapper[header.Length..];
    }

    private static string Sha(ReadOnlySpan<byte> value) => Convert.ToHexStringLower(SHA256.HashData(value));
    private static InvalidDataException Refuse(string reason) => new("FG14-ELASTIC-CIRCT-PAIR: " + reason);
}
