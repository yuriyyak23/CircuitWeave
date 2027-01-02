using System.Globalization;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

internal static class FixedPointParity
{
    private const string Schema = "cw.fixed-point-circt-pair/v1";
    private const int MaximumExportBytes = 8 * 1024 * 1024;
    private static JsonSerializerOptions Wire => ClockedParityCommand.Strict;

    private sealed record Export(string Schema, string Status, Guid Invocation, FixedPointCirctSv.Context Context,
        string LeftPort, string RightPort, string ResultPort, string[] PortOrder, string FirtoolPath,
        byte[] ProfileBase64, byte[] HwirBytes, byte[] NativeRtlBytes, byte[] CirctRtlBytes,
        string RtlSha256, string SystemVerilogSha256, byte[] SvReceiptBase64, string SvReceiptSha256,
        string Publication, string Qualification);

    private sealed record ProfileWire(string Profile, int Fraction, string ExactSymbol,
        string TypedBodyDigest, string BehavioralDigest, string[] OperationIds);

    private static InvalidDataException Refuse(string reason) => new("FG10-FIXED-PAIR: " + reason);

    internal static bool IsExport(JsonElement export) =>
        export.ValueKind == JsonValueKind.Object && export.TryGetProperty("schema", out var schema) &&
        schema.ValueKind == JsonValueKind.String && schema.GetString() == Schema;

    private static ProfileWire ReadProfile(byte[] raw)
    {
        ProfileWire profile;
        try
        {
            profile = JsonSerializer.Deserialize<ProfileWire>(raw, Wire) ?? throw Refuse("Missing fixed-point profile.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("FG10-FIXED-PAIR: Invalid fixed-point profile shape.", ex);
        }
        if (!FixedPointMultiplyProfiles.IsSupported(profile.Profile, profile.Fraction) ||
            string.IsNullOrWhiteSpace(profile.ExactSymbol) ||
            !ExternalSimulationDigests.IsSha256(profile.TypedBodyDigest) ||
            !ExternalSimulationDigests.IsSha256(profile.BehavioralDigest) ||
            profile.OperationIds is not { } operationIds ||
            operationIds.Length != FixedPointMultiplyProfiles.TypedOperationCount(profile.Profile) ||
            operationIds[0] is not { Length: 72 } first ||
            !first.StartsWith("op_", StringComparison.Ordinal) || first[67] != '_' ||
            !ExternalSimulationDigests.IsSha256(first[3..67]))
            throw Refuse("Unsupported fixed-point profile or operation identities.");
        string prefix = first[..68];
        for (int i = 0; i < operationIds.Length; i++)
            if (operationIds[i] != prefix + i.ToString("D4", CultureInfo.InvariantCulture))
                throw Refuse("Fixed-point operation identities are not in issued order.");
        if (!raw.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(profile, JsonSerializerOptions.Web)))
            throw Refuse("Fixed-point profile is not canonical.");
        return profile;
    }

    internal static string Prepare(HwValidatedDesign design, FixedPointCirctSv.Context context, string executable,
        byte[] retained, byte[] profile, byte[] hwir, byte[] native, byte[] expectations,
        string left, string right, string output, CancellationToken token)
    {
        var (receipt, _) = FixedPointCirctSv.Read(retained, design, context, executable, token);
        var export = new Export(Schema, "CandidateOnly", receipt.Invocation, context, left, right, output,
            design.Design.Modules.Single().Ports.Select(p => p.Name).ToArray(), executable, profile, hwir, native,
            Encoding.UTF8.GetBytes(receipt.SystemVerilogText), context.NativeRtlSha256, receipt.SystemVerilogSha256,
            retained, ExternalSimulationDigests.Sha256(retained), "NotRun", "NotRun");
        using var buffer = new BoundedCaptureStream(MaximumExportBytes - 2, token);
        JsonSerializer.Serialize(buffer, export, Wire);
        byte[] bytes = buffer.ToArray();
        string exportPin = ExternalSimulationDigests.Sha256(bytes);
        var pair = Open(JsonSerializer.Deserialize<JsonElement>(bytes, Wire), expectations, token);
        _ = ClockedParityExecution.Prepare(pair, exportPin, context.VectorsSha256);
        token.ThrowIfCancellationRequested();
        return Encoding.UTF8.GetString(bytes);
    }

    internal static ClockedParityCommand.Inputs Open(JsonElement document, byte[] expectations,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var export = document.Deserialize<Export>(Wire) ?? throw Refuse("Missing paired export.");
        var context = export.Context;
        if (export.Schema != Schema || export.Status != "CandidateOnly" || export.Invocation == Guid.Empty ||
            export.Publication != "NotRun" || export.Qualification != "NotRun" ||
            expectations.Length is < 1 or > MaximumExportBytes ||
            export.ProfileBase64 is not { Length: > 0 and <= 65536 } ||
            export.HwirBytes is not { Length: > 0 and <= MaximumExportBytes } ||
            export.NativeRtlBytes is not { Length: > 0 and <= MaximumExportBytes } ||
            export.CirctRtlBytes is not { Length: > 0 and <= 1048576 } ||
            export.SvReceiptBase64 is not { Length: > 0 and <= FixedPointCirctSv.MaximumReceiptBytes } ||
            export.RtlSha256 != context.NativeRtlSha256 || export.RtlSha256 == export.SystemVerilogSha256 ||
            !ClockedParityObservation.CanonicalLinuxPath(export.FirtoolPath) || export.FirtoolPath == "/" ||
            ExternalSimulationDigests.Sha256(export.ProfileBase64) != context.ProfileSha256 ||
            ExternalSimulationDigests.Sha256(expectations) != context.VectorsSha256 ||
            ExternalSimulationDigests.Sha256(export.HwirBytes) != context.HwirSha256 ||
            ExternalSimulationDigests.Sha256(export.NativeRtlBytes) != export.RtlSha256 ||
            ExternalSimulationDigests.Sha256(export.CirctRtlBytes) != export.SystemVerilogSha256 ||
            ExternalSimulationDigests.Sha256(export.SvReceiptBase64) != export.SvReceiptSha256)
            throw Refuse("Paired RTL, receipt, vectors or numeric identity differs.");

        var profile = ReadProfile(export.ProfileBase64);
        var serializer = new CanonicalHwirSerializer();
        var check = new FailClosedHardwareIrValidator().Validate(serializer.Deserialize(export.HwirBytes), token);
        if (!check.Accepted || check.Validated is not { FixedPipeline: { } pipeline } validated ||
            validated.CanonicalDigest != context.HwirCanonicalDigest ||
            !serializer.Serialize(validated).AsSpan().SequenceEqual(export.HwirBytes) ||
            validated.Design.Modules is not [var original] ||
            export.PortOrder.Length != original.Ports.Count ||
            export.PortOrder.Distinct(StringComparer.Ordinal).Count() != original.Ports.Count)
            throw Refuse("Expected the pinned canonical fixed pipeline and its ordered interface.");
        var portsByName = original.Ports.ToDictionary(port => port.Name, StringComparer.Ordinal);
        var ports = new List<HwPortContract>(export.PortOrder.Length);
        foreach (string name in export.PortOrder)
        {
            if (string.IsNullOrEmpty(name) || !portsByName.TryGetValue(name, out var port))
                throw Refuse("Ordered module interface differs.");
            ports.Add(port);
        }
        var operands = ports.Where(port => port.Direction == HwPortDirection.Input && port.Kind == HwSignalKind.Data &&
            port.Name != pipeline.EnablePort && port.Name != HwClockedProfiles.ValidInput).ToArray();
        if (operands is not [var left, var right] || left.Name != export.LeftPort || right.Name != export.RightPort)
            throw Refuse("Numeric operand ordinals differ from the issued native interface.");
        var module = original with { Ports = ports, Contract = original.Contract! with { Ports = ports } };
        var design = validated with { Design = validated.Design with { Modules = [module] } };
        var mlir = new CirctMlirLowerer().LowerToMlir(design,
            new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>()), token);
        string native = new ClockedRegisterSystemVerilogEmitter().Emit(design);
        var (receipt, _) = FixedPointCirctSv.Read(export.SvReceiptBase64, design, context, export.FirtoolPath, token);
        if (receipt.Invocation != export.Invocation || mlir.ContentDigest != context.MlirSha256 ||
            !Encoding.UTF8.GetBytes(native).AsSpan().SequenceEqual(export.NativeRtlBytes) ||
            !Encoding.UTF8.GetBytes(receipt.SystemVerilogText).AsSpan().SequenceEqual(export.CirctRtlBytes))
            throw Refuse("Recomputed native RTL, MLIR or CIRCT receipt differs.");

        var vectors = CSharpHlsCompileService.DecodeFixedPointVectors(expectations, token);
        if (vectors.Schema != "cw.fixed-point-vectors/v1" || vectors.RequestSha256 != context.RequestSha256 ||
            vectors.SnapshotSha256 != context.SnapshotSha256 || vectors.ScheduleInputSha256 != context.ScheduleInputSha256 ||
            vectors.ProfileSha256 != context.ProfileSha256 || vectors.HwirSha256 != context.HwirSha256 ||
            vectors.RtlSha256 != context.NativeRtlSha256 || vectors.Rows.IsDefault ||
            vectors.Rows.Length is < 5 or > 4096)
            throw Refuse("Expected 5–4096 independent rows pinned to the same fixed-point result.");
        var replay = FixedPointPipelineReplay.Replay(export.HwirBytes, context.HwirSha256,
            profile.Profile, profile.Fraction,
            export.LeftPort, export.RightPort, export.ResultPort, vectors.Rows, token);
        if (replay.Retired == 0 || replay != context.Replay)
            throw Refuse("Independent retirement replay differs from the issued SV context.");

        var registers = module.Nodes.OfType<HwRegisterNode>().ToDictionary(r => r.Id, StringComparer.Ordinal);
        string clock = module.Ports.Single(p => p.Kind == HwSignalKind.Clock).Name;
        string reset = module.Ports.Single(p => p.Kind == HwSignalKind.Reset).Name;
        string enable = pipeline.EnablePort;
        var outputs = module.Nodes.OfType<HwOutputDriveNode>().Select(drive =>
        {
            var register = registers[drive.Value];
            return new ClockedParityRegister(drive.OutputPort, register.Type.Width, register.Reset!.Value, enable);
        }).ToArray();
        var widths = module.Ports.Where(p => p.Direction == HwPortDirection.Input && p.Name != clock)
            .ToDictionary(p => p.Name, p => p.Type.Width, StringComparer.Ordinal);
        static string Bit(bool value) => value ? "1" : "0";
        static string Word(ushort value) => Convert.ToString(value, 2).PadLeft(16, '0');
        var edges = vectors.Rows.Select(row => new ClockedParityEdges.Edge(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [reset] = Bit(row.Reset), [enable] = Bit(row.Enable),
                [HwClockedProfiles.ValidInput] = Bit(row.InValid),
                [export.LeftPort] = Word(row.Left), [export.RightPort] = Word(row.Right)
            },
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [HwClockedProfiles.ValidOutput] = Bit(row.ExpectedValid), [export.ResultPort] = Word(row.ExpectedResult)
            })).ToArray();
        token.ThrowIfCancellationRequested();
        return new(document, export.Invocation, module, clock, reset, JsonSerializer.SerializeToElement(edges, Wire),
            widths, outputs);
    }
}
