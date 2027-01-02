using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Collections.Immutable;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Verification;
using CircuitWeave.Contracts;
using CircuitWeave.Orchestration;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    private static async Task<CSharpHlsCompileResponse> FixedPointMulResultAsync(FixedPointMultiplyAdmission admission,
        CompilationResult<HardwareVariantResult> result, HardwareSemanticGraph graph, string scheduleInputSha256,
        string producerImageSha256, string producerSourceSnapshotSha256, CancellationToken token,
        IReadOnlyDictionary<string, string>? inspectionOptions, bool emitMlir, bool exportSv, bool preparePair,
        CSharpHlsToolchainV1 toolchain, string workspace)
    {
        FixedBindingReport bindings = FixedPointMultiplyProfile.CheckPhysical(admission, result, token);
        var candidate = result.Profile.Candidate ?? throw new InvalidDataException("FG10-FIXED-POINT: Missing RTL candidate.");
        byte[] hwir = candidate.CopyHwir();
        byte[] rtl = candidate.CopyRtl() ?? throw new InvalidDataException("FG10-FIXED-POINT: Missing RTL.");
        byte[] profileBytes = JsonSerializer.SerializeToUtf8Bytes(admission, JsonSerializerOptions.Web);
        const int limit = CSharpHlsProducerReceiptContractV1.MaximumBytes - 2;
        if ((long)hwir.Length + rtl.Length + profileBytes.Length > limit * 3 / 4 ||
            Sha(hwir) != candidate.HwirSha256 || Sha(rtl) != candidate.RtlSha256)
            throw new InvalidDataException("FG10-FIXED-POINT: Candidate pins or response budget differ.");
        token.ThrowIfCancellationRequested();
        if (inspectionOptions is not null)
            return await InspectFixedPointAsync(admission, result, scheduleInputSha256, profileBytes, hwir, rtl,
                bindings, inspectionOptions, emitMlir, exportSv, preparePair, producerImageSha256, producerSourceSnapshotSha256,
                toolchain, workspace, token).ConfigureAwait(false);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "cw.fixed-point-mul-result/v1", status = "CandidateOnly",
            result.Invocation, result.RequestSha256, result.SnapshotSha256, graph.SemanticId, graph.BirId,
            scheduleInputSha256, producerImageSha256, producerSourceSnapshotSha256,
            profileSha256 = Sha(profileBytes), profile = admission, profileBase64 = profileBytes,
            operandWidth = 16, productWidth = 32, resultWidth = 16,
            rounding = admission.Profile switch
            {
                FixedPointMultiplyProfiles.SignedTowardZeroWrap => "TowardZero",
                FixedPointMultiplyProfiles.SignedNearestTiesPositiveWrap => "NearestTiesPositive",
                FixedPointMultiplyProfiles.SignedNearestTiesEvenWrap or
                    FixedPointMultiplyProfiles.UnsignedNearestTiesEvenWrap => "NearestTiesEven",
                FixedPointMultiplyProfiles.SignedCeilingWrap or FixedPointMultiplyProfiles.UnsignedCeilingWrap => "Ceiling",
                FixedPointMultiplyProfiles.UnsignedNearestHalfUpWrap => "NearestHalfUp",
                _ => "Floor"
            },
            overflow = FixedPointMultiplyProfiles.IsSaturating(admission.Profile) ? "Saturate" : "Wrap",
            result.Profile.Stages, physicalBindings = bindings, roots = bindings.Roots,
            hwirSha256 = candidate.HwirSha256, hwirBase64 = hwir,
            rtlSha256 = candidate.RtlSha256, rtlBase64 = rtl,
            publication = "NotRun", verification = "NotRun", qualification = "NotRun"
        }, JsonSerializerOptions.Web);
        if (bytes.Length > limit)
            throw new InvalidDataException("FG10-FIXED-POINT: Result exceeds the producer response budget.");
        token.ThrowIfCancellationRequested();
        return new(CompilerOutcome.CandidateOnly, Encoding.UTF8.GetString(bytes));
    }

    internal sealed record FixedPointVectors(string Schema, string RequestSha256, string SnapshotSha256,
        string ScheduleInputSha256, string ProfileSha256, string HwirSha256, string RtlSha256,
        ImmutableArray<FixedPointReplayRow> Rows);

    internal static FixedPointVectors DecodeFixedPointVectors(byte[] input, CancellationToken token)
    {
        var reader = new Utf8JsonReader(input, new JsonReaderOptions { MaxDepth = 16 });
        int count = 0;
        while (reader.Read())
        {
            if ((++count & 4095) == 0) token.ThrowIfCancellationRequested();
            if (count > 1_100_000) throw new InvalidDataException("FG10-FIXED-POINT: Vector token budget exceeded.");
        }
        return JsonSerializer.Deserialize<FixedPointVectors>(input, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true,
            MaxDepth = 16
        }) ?? throw new InvalidDataException("FG10-FIXED-POINT: Missing independent vectors.");
    }

    private static async Task<CSharpHlsCompileResponse> InspectFixedPointAsync(FixedPointMultiplyAdmission admission,
        CompilationResult<HardwareVariantResult> result, string scheduleInputSha256, byte[] profileBytes,
        byte[] hwir, byte[] rtl, FixedBindingReport bindings, IReadOnlyDictionary<string, string> options,
        bool emitMlir, bool exportSv, bool preparePair, string producerImageSha256, string producerSourceSnapshotSha256,
        CSharpHlsToolchainV1 toolchain, string workspace, CancellationToken token)
    {
        string pin = options["--fixed-point-vectors-sha256"];
        byte[] input = CpuWindowInspectCommand.ReadPinnedJson(options["--fixed-point-vectors"], pin, 16 * 1024 * 1024, token);
        var vectors = DecodeFixedPointVectors(input, token);
        if (vectors.Schema != "cw.fixed-point-vectors/v1" || vectors.RequestSha256 != result.RequestSha256 ||
            vectors.SnapshotSha256 != result.SnapshotSha256 || vectors.ScheduleInputSha256 != scheduleInputSha256 ||
            vectors.ProfileSha256 != Sha(profileBytes) || vectors.HwirSha256 != Sha(hwir) || vectors.RtlSha256 != Sha(rtl) ||
            vectors.Rows.IsDefaultOrEmpty || vectors.Rows.Length > 65_536)
            throw new InvalidDataException("FG10-FIXED-POINT: Independent vectors differ from the issued profile or artifacts.");
        var root = bindings.Roots.Single();
        var replay = FixedPointPipelineReplay.Replay(hwir, vectors.HwirSha256, admission.Profile, admission.Fraction,
            root.Interface.Inputs[0].Name, root.Interface.Inputs[1].Name, root.Interface.Output.Name, vectors.Rows, token);
        if (replay.Retired == 0)
            throw new InvalidDataException("FG10-FIXED-REPLAY: Independent observations must include a retired transaction.");
        token.ThrowIfCancellationRequested();
        if (emitMlir)
        {
            var design = result.RequireCandidateDesign(v => v.Candidate);
            var mlir = new CirctMlirLowerer().LowerToMlir(design,
                new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>()), token);
            if (Sha(Encoding.UTF8.GetBytes(mlir.Text)) != mlir.ContentDigest)
                throw new InvalidDataException("FG10-FIXED-POINT: CIRCT MLIR pin differs.");
            if (exportSv)
            {
                var context = new FixedPointCirctSv.Context(result.RequestSha256, result.SnapshotSha256,
                    scheduleInputSha256, producerImageSha256, producerSourceSnapshotSha256,
                    vectors.ProfileSha256, pin, vectors.HwirSha256, design.CanonicalDigest,
                    vectors.RtlSha256, mlir.ContentDigest, replay);
                if (preparePair)
                {
                    string executable = FixedPointCirctSv.RequirePins(mlir, context, toolchain, options);
                    byte[] retained = CpuWindowInspectCommand.ReadPinnedJson(options["--fixed-point-check-sv"],
                        options["--fixed-point-check-sv-sha256"], FixedPointCirctSv.MaximumReceiptBytes, token);
                    string pair = FixedPointParity.Prepare(design, context, executable, retained, profileBytes,
                        hwir, rtl, input, root.Interface.Inputs[0].Name, root.Interface.Inputs[1].Name,
                        root.Interface.Output.Name, token);
                    return new(CompilerOutcome.CandidateOnly, pair);
                }
                string receipt = await FixedPointCirctSv.RunAsync(design, mlir, context, result.Invocation,
                    toolchain, workspace, options, token).ConfigureAwait(false);
                return new(CompilerOutcome.CandidateOnly, receipt);
            }
            using var buffer = new BoundedCaptureStream(CSharpHlsProducerReceiptContractV1.MaximumBytes - 2, token);
            JsonSerializer.Serialize(buffer, new
            {
                schema = "cw.fixed-point-circt-mlir/v1", status = "CandidateOnly", result.Invocation,
                result.RequestSha256, result.SnapshotSha256, scheduleInputSha256,
                producerImageSha256, producerSourceSnapshotSha256,
                profileSha256 = vectors.ProfileSha256, profileBase64 = profileBytes,
                vectorsSha256 = pin, replay, observation = "Matched",
                vectors.HwirSha256, hwirBase64 = hwir, hwirCanonicalDigest = design.CanonicalDigest,
                nativeRtlSha256 = vectors.RtlSha256, nativeRtlBase64 = rtl,
                mlirText = mlir.Text, mlirSha256 = mlir.ContentDigest,
                circtSv = "NotRun", rtlExecution = "NotRun", publication = "NotRun", qualification = "NotRun"
            }, JsonSerializerOptions.Web);
            token.ThrowIfCancellationRequested();
            return new(CompilerOutcome.CandidateOnly, Encoding.UTF8.GetString(buffer.ToArray()));
        }
        return new(CompilerOutcome.CandidateOnly, JsonSerializer.Serialize(new
        {
            schema = "cw.fixed-point-inspection/v1", status = "CandidateOnly", result.Invocation,
            result.RequestSha256, result.SnapshotSha256, scheduleInputSha256,
            profileSha256 = vectors.ProfileSha256, vectors.HwirSha256, vectors.RtlSha256, vectorsSha256 = pin,
            replay, observation = "Matched", rtlExecution = "NotRun", publication = "NotRun", qualification = "NotRun"
        }, JsonSerializerOptions.Web));
    }
}
