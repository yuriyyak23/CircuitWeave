using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Collections.Immutable;
using CircuitWeave.Verification;
using CircuitWeave.Contracts;
using CircuitWeave.Orchestration;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    private static CSharpHlsCompileResponse FixedPointMulResult(FixedPointMultiplyAdmission admission,
        CompilationResult<HardwareVariantResult> result, HardwareSemanticGraph graph, string scheduleInputSha256,
        string producerImageSha256, string producerSourceSnapshotSha256, CancellationToken token,
        IReadOnlyDictionary<string, string>? inspectionOptions)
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
            return InspectFixedPoint(admission, result, scheduleInputSha256, profileBytes,
                hwir, rtl, bindings, inspectionOptions, token);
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

    private sealed record FixedPointVectors(string Schema, string RequestSha256, string SnapshotSha256,
        string ScheduleInputSha256, string ProfileSha256, string HwirSha256, string RtlSha256,
        ImmutableArray<FixedPointReplayRow> Rows);

    private static CSharpHlsCompileResponse InspectFixedPoint(FixedPointMultiplyAdmission admission,
        CompilationResult<HardwareVariantResult> result, string scheduleInputSha256, byte[] profileBytes,
        byte[] hwir, byte[] rtl, FixedBindingReport bindings, IReadOnlyDictionary<string, string> options,
        CancellationToken token)
    {
        string pin = options["--fixed-point-vectors-sha256"];
        byte[] input = CpuWindowInspectCommand.ReadPinnedJson(options["--fixed-point-vectors"], pin, 16 * 1024 * 1024, token);
        var reader = new Utf8JsonReader(input, new JsonReaderOptions { MaxDepth = 16 });
        int count = 0;
        while (reader.Read())
        {
            if ((++count & 4095) == 0) token.ThrowIfCancellationRequested();
            if (count > 1_100_000) throw new InvalidDataException("FG10-FIXED-POINT: Vector token budget exceeded.");
        }
        var vectors = JsonSerializer.Deserialize<FixedPointVectors>(input, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true,
            MaxDepth = 16
        }) ?? throw new InvalidDataException("FG10-FIXED-POINT: Missing independent vectors.");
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
        return new(CompilerOutcome.CandidateOnly, JsonSerializer.Serialize(new
        {
            schema = "cw.fixed-point-inspection/v1", status = "CandidateOnly", result.Invocation,
            result.RequestSha256, result.SnapshotSha256, scheduleInputSha256,
            profileSha256 = vectors.ProfileSha256, vectors.HwirSha256, vectors.RtlSha256, vectorsSha256 = pin,
            replay, observation = "Matched", rtlExecution = "NotRun", publication = "NotRun", qualification = "NotRun"
        }, JsonSerializerOptions.Web));
    }
}
