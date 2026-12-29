using System.Collections.Immutable;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>One completed normal STA instruction. Other registers and bus state are held.</summary>
public sealed record StepRetirement(ushort NextPc, int Cycles, ImmutableArray<byte> NextMemory,
    ImmutableArray<(ushort Address, byte Value)> Reads, (ushort Address, byte Value) Write, StepMemoryBirProjection MemoryEffects);

/// <summary>Caller-held inputs for the version 1 fetch-only reader capability.</summary>
public sealed record NopStepReaderRequestV1(Guid AttemptId, ushort ProgramCounter, byte Accumulator,
    ImmutableArray<byte> InputImage, string SourceSha256, string CanonicalBirSha256, string ImageSha256)
{
    public ImmutableArray<byte> CanonicalBirBytes { get; init; }
    public ImmutableArray<byte> SourceBytes { get; init; }
    public HardwareBindingSource? StepSource { get; init; }
    public HardwareBindingSource? ProcessOpSource { get; init; }
    public HardwareBindingSource? NopSource { get; init; }
    /// <summary>Caller-supplied raw source pins; their provenance and contents require reader validation.</summary>
    public StepMemorySourceFilePin? StepSourceFile { get; init; }
    public StepMemorySourceFilePin? ProcessOpSourceFile { get; init; }
    public StepMemorySourceFilePin? NopSourceFile { get; init; }
}

/// <summary>Shape reserved for a validated version 1 reader result.</summary>
public sealed record NopStepReaderSuccessV1(Guid AttemptId, ushort InputProgramCounter, byte InputAccumulator,
    ushort NextPc, int Cycles, ImmutableArray<byte> NextMemory,
    ImmutableArray<(ushort Address, byte Value)> Reads, ImmutableArray<ProcessOpReaderEffect> Effects,
    (ushort Address, byte Value)? Write, string BoundaryIdentity, string SourceSha256,
    string CanonicalBirSha256, string ImageSha256);

/// <summary>Typed refusal from the version 1 reader capability.</summary>
public sealed record NopStepReaderRefusalV1(string Code, string Reason);

/// <summary>Versioned source-bound fetch-only semantic result. It carries no retirement or runtime observation.</summary>
public sealed record NopFetchOnlyBirV1(Guid AttemptId, ushort InputProgramCounter, int Opcode,
    int OpcodeFetchCount, int MemoryWriteCount, int ProgramCounterDelta, int Cycles,
    string StepSymbol, string ProcessOpSymbol, string NopSymbol, ImmutableArray<byte> CanonicalBytes,
    string CanonicalSha256);

/// <summary>Semantic admission for the fetch-only NOP capability. It carries no retirement or hardware schedule.</summary>
public sealed record NopFetchOnlyAdmissionV1(Guid AttemptId, NopFetchOnlyBirV1 Bir,
    string OperationIdentity, string CapabilitySignature)
{
    public bool CanScheduleSta => false;
    public bool CanMaterializeHwir => false;
    public string RefusalForEffectfulUse => "FG03-NOP-EFFECTFUL-CAPABILITY";
}

/// <summary>ReaderReady envelope over one existing pinned compilation and fetch-only admission.</summary>
public sealed record NopReaderReadyFacadeV1(Guid AttemptId, Compilation Compilation,
    string OwnerId, string CustodyId, NopFetchOnlyAdmissionV1 Admission,
    ImmutableArray<StepMemorySourceFilePin> SourcePins,
    ImmutableArray<byte> CanonicalBytes, string CanonicalSha256,
    bool CanScheduleSta = false, bool CanMaterializeHwir = false);

/// <summary>Serializable ReaderReady export that keeps compilation ownership outside the payload.</summary>
public sealed record NopReaderReadyExportV1(string SchemaVersion, Guid AttemptId, string OwnerId,
    string CustodyId, ImmutableArray<StepMemorySourceFilePin> SourcePins,
    ImmutableArray<byte> CanonicalBytes, string CanonicalSha256,
    bool CanScheduleSta, bool CanMaterializeHwir, string? RefusalCode = null,
    string? RefusalReason = null)
{
    public const string CurrentSchema = "cw.nop-reader-ready/v1";
}

public static class NopReaderReadyExportCodecV1
{
    public static byte[] Serialize(NopReaderReadyExportV1 value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Validate(value);
        return System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(value);
    }

    public static NopReaderReadyExportV1 Deserialize(ReadOnlySpan<byte> bytes)
    {
        NopReaderReadyExportV1 value = System.Text.Json.JsonSerializer.Deserialize<NopReaderReadyExportV1>(bytes)
            ?? throw new InvalidDataException("ReaderReady export is empty.");
        Validate(value);
        if (!bytes.SequenceEqual(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(value)))
            throw new InvalidDataException("ReaderReady export is not canonical.");
        return value;
    }

    public static NopReaderReadyExportV1 FromFacade(NopReaderReadyFacadeV1 facade)
    {
        ArgumentNullException.ThrowIfNull(facade);
        return new(NopReaderReadyExportV1.CurrentSchema, facade.AttemptId, facade.OwnerId, facade.CustodyId,
            facade.SourcePins, facade.CanonicalBytes, facade.CanonicalSha256,
            facade.CanScheduleSta, facade.CanMaterializeHwir);
    }

    private static void Validate(NopReaderReadyExportV1 value)
    {
        if (value.SchemaVersion != NopReaderReadyExportV1.CurrentSchema || value.AttemptId == Guid.Empty ||
            string.IsNullOrWhiteSpace(value.OwnerId) || string.IsNullOrWhiteSpace(value.CustodyId) ||
            value.SourcePins.IsDefaultOrEmpty || value.SourcePins.Any(pin => pin is null || pin.Bytes.IsDefaultOrEmpty) ||
            value.CanonicalBytes.IsDefaultOrEmpty || value.CanScheduleSta || value.CanMaterializeHwir ||
            value.RefusalCode is not null && value.RefusalReason is null ||
            value.RefusalCode is null && value.RefusalReason is not null ||
            !Matches(value.CanonicalBytes, value.CanonicalSha256) ||
            value.SourcePins.Any(pin => !Matches(pin.Bytes, pin.Sha256)))
            throw new InvalidDataException("ReaderReady export failed its schema, custody, capability or digest checks.");
    }

    private static bool Matches(ImmutableArray<byte> bytes, string? digest) =>
        !bytes.IsDefaultOrEmpty && digest is { Length: 64 } &&
        string.Equals(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes.AsSpan())), digest, StringComparison.Ordinal);
}

/// <summary>Exclusive result of a version 1 NOP reader invocation.</summary>
public sealed class NopStepReaderResultV1
{
    public NopStepReaderSuccessV1? Success { get; }
    public NopFetchOnlyBirV1? FetchOnlyBir { get; }
    public NopFetchOnlyAdmissionV1? FetchOnlyAdmission { get; }
    public NopStepReaderRefusalV1? Refusal { get; }
    private NopStepReaderResultV1(NopStepReaderSuccessV1? success, NopFetchOnlyBirV1? fetchOnlyBir,
        NopFetchOnlyAdmissionV1? fetchOnlyAdmission, NopStepReaderRefusalV1? refusal)
    { Success = success; FetchOnlyBir = fetchOnlyBir; FetchOnlyAdmission = fetchOnlyAdmission; Refusal = refusal; }
    internal static NopStepReaderResultV1 Unavailable(NopStepReaderRefusalV1 refusal) => new(null, null, null, refusal);
    internal static NopStepReaderResultV1 FetchOnly(NopFetchOnlyBirV1 result)
    {
        string identity = $"nop.fetch-only.v1:{result.NopSymbol}";
        string signature = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"{identity}|{result.CanonicalSha256}|{result.AttemptId:D}")));
        return new(null, result, new NopFetchOnlyAdmissionV1(result.AttemptId, result, identity, signature), null);
    }
}

/// <summary>Immutable bytes and verified hashes from the admitted memory-boundary checkpoint and its inputs.</summary>
public sealed record AdmittedStepArtifactBundle(ImmutableArray<byte> MemoryBoundaryCheckpointBytes, string MemoryBoundaryCheckpointSha256,
    ImmutableArray<byte> SourceBytes, string SourceSha256, ImmutableArray<byte> EffectMapBytes, string EffectMapSha256,
    ImmutableArray<byte> InputImageBytes, string InputImageSha256);

/// <summary>One attempt's admitted result or bounded refusal; no live snapshot authority is implied.</summary>
/// <param name="CanonicalBirSha256">Legacy name for the memory-boundary checkpoint digest, not a general BIR digest. Use <see cref="BoundaryCheckpointSha256"/>.</param>
public sealed record AdmittedStepAttemptResult(Guid AttemptId, StepRetirement? Retirement,
    [property: Obsolete("Legacy checkpoint digest name; use BoundaryCheckpointSha256.")] string? CanonicalBirSha256, string? SourceSha256, string? ImageSha256,
    string? RefusalCode, string? RefusalReason)
{
    public AdmittedStepArtifactBundle? Artifacts { get; init; }
    public ushort? InputProgramCounter { get; init; }
    public byte? InputAccumulator { get; init; }
    /// <summary>SHA-256 of the MemoryBoundaryCheckpointCodec bytes in <see cref="Artifacts"/>.</summary>
#pragma warning disable CS0618 // The legacy positional property retains its public API.
    public string? BoundaryCheckpointSha256 => CanonicalBirSha256;
#pragma warning restore CS0618
}

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Runs the fetch-only reader and packages its result with caller-owned ReaderReady custody.</summary>
    public bool TryReadAndCreateNopReaderReadyV1(NopStepReaderRequestV1? request,
        Compilation? compilation, string? ownerId, string? custodyId,
        out NopReaderReadyFacadeV1? facade, out NopStepReaderRefusalV1? refusal,
        CancellationToken token = default)
    {
        facade = null;
        refusal = null;
        token.ThrowIfCancellationRequested();
        if (request is null || request.AttemptId == Guid.Empty || compilation is null ||
            string.IsNullOrWhiteSpace(ownerId) || string.IsNullOrWhiteSpace(custodyId))
        {
            refusal = new NopStepReaderRefusalV1("FG03-NOP-READERREADY-CALLER",
                "The ReaderReady caller requires one attempt, compilation, owner and custody.");
            return false;
        }
        NopStepReaderResultV1 result = ReadNopStepV1(request, token);
        if (!TryAdmitNopFetchOnly(result, out NopFetchOnlyAdmissionV1? admission,
                out NopStepReaderRefusalV1? readerRefusal))
        {
            refusal = readerRefusal;
            return false;
        }
        return TryCreateNopReaderReadyFacadeV1(request, compilation, ownerId, custodyId,
            admission, out facade, out refusal, token);
    }

    /// <summary>Builds a ReaderReady envelope from caller-owned approved inputs.</summary>
    public bool TryCreateNopReaderReadyFacadeV1(NopStepReaderRequestV1? request,
        Compilation? compilation, string? ownerId, string? custodyId,
        NopFetchOnlyAdmissionV1? admission, out NopReaderReadyFacadeV1? facade,
        out NopStepReaderRefusalV1? refusal, CancellationToken token = default)
    {
        facade = null;
        refusal = null;
        token.ThrowIfCancellationRequested();
        if (request is null || compilation is null || admission is null ||
            request.AttemptId == Guid.Empty || admission.AttemptId != request.AttemptId ||
            string.IsNullOrWhiteSpace(ownerId) || string.IsNullOrWhiteSpace(custodyId) ||
            request.CanonicalBirBytes.IsDefaultOrEmpty ||
            request.SourceBytes.IsDefaultOrEmpty || !Matches(request.SourceBytes, request.SourceSha256) ||
            request.StepSourceFile is null || request.ProcessOpSourceFile is null || request.NopSourceFile is null)
        {
            refusal = new NopStepReaderRefusalV1("FG03-NOP-READERREADY-INPUT",
                "ReaderReady requires one admitted attempt, compilation, owner, custody and pinned source artifacts.");
            return false;
        }
        StepMemorySourceFilePin[] sourcePins = [request.StepSourceFile, request.ProcessOpSourceFile, request.NopSourceFile];
        if (sourcePins.Any(pin => pin is null || pin.Bytes.IsDefaultOrEmpty || !Matches(pin.Bytes, pin.Sha256)))
        {
            refusal = new NopStepReaderRefusalV1("FG03-NOP-READERREADY-SOURCE",
                "A ReaderReady source pin is absent or its bytes do not match its SHA.");
            return false;
        }
        if (!string.Equals(admission.Bir.CanonicalSha256, request.CanonicalBirSha256, StringComparison.Ordinal) ||
            !request.CanonicalBirBytes.AsSpan().SequenceEqual(admission.Bir.CanonicalBytes.AsSpan()))
        {
            refusal = new NopStepReaderRefusalV1("FG03-NOP-READERREADY-PIN",
                "The admitted fetch-only canonical bytes do not match the caller pins.");
            return false;
        }
        token.ThrowIfCancellationRequested();
        facade = new NopReaderReadyFacadeV1(request.AttemptId, compilation, ownerId.Trim(), custodyId.Trim(),
            admission, ImmutableArray.CreateRange(sourcePins),
            request.CanonicalBirBytes, request.CanonicalBirSha256);
        return true;
    }

    private static bool Matches(ImmutableArray<byte> bytes, string? digest) =>
        !bytes.IsDefaultOrEmpty && digest is { Length: 64 } &&
        string.Equals(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes.AsSpan())), digest, StringComparison.Ordinal);

    /// <summary>Consumes a source-bound NOP reader result at the semantic stage boundary.</summary>
    public bool TryAdmitNopFetchOnly(NopStepReaderResultV1? result,
        out NopFetchOnlyAdmissionV1? admission, out NopStepReaderRefusalV1? refusal)
    {
        admission = result?.FetchOnlyAdmission;
        refusal = admission is null
            ? result?.Refusal ?? new NopStepReaderRefusalV1("FG03-NOP-ADMISSION", "The fetch-only NOP result is unavailable.")
            : null;
        return admission is not null;
    }

    /// <summary>Reads and admits one source-bound fetch-only NOP through the frontend entrypoint.</summary>
    public bool TryReadAndAdmitNopFetchOnly(NopStepReaderRequestV1? request,
        out NopFetchOnlyAdmissionV1? admission, out NopStepReaderRefusalV1? refusal,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        NopStepReaderResultV1 result = ReadNopStepV1(request, token);
        return TryAdmitNopFetchOnly(result, out admission, out refusal);
    }

    /// <summary>Invokes the version 1 NOP reader when it becomes available.</summary>
    public NopStepReaderResultV1 ReadNopStepV1(NopStepReaderRequestV1? request, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        static NopStepReaderResultV1 Refuse(string code, string reason) =>
            NopStepReaderResultV1.Unavailable(new NopStepReaderRefusalV1(code, reason));
        static bool Matches(ImmutableArray<byte> bytes, string? digest) =>
            !bytes.IsDefaultOrEmpty && digest is { Length: 64 } &&
            string.Equals(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes.AsSpan())), digest, StringComparison.Ordinal);
        if (request is null || request.AttemptId == Guid.Empty || request.InputImage.IsDefault ||
            request.InputImage.Length != 65_536 || request.CanonicalBirBytes.IsDefaultOrEmpty ||
            request.CanonicalBirBytes.Length > 16 * 1024 * 1024 || request.SourceBytes.IsDefaultOrEmpty ||
            request.SourceBytes.Length > 16 * 1024 * 1024 || request.StepSource is null ||
            request.ProcessOpSource is null || request.NopSource is null)
            return Refuse("FG03-NOP-INPUT", "The NOP reader inputs are incomplete or exceed their limits.");
        if (!Matches(request.InputImage, request.ImageSha256) ||
            !Matches(request.SourceBytes, request.SourceSha256) ||
            !Matches(request.CanonicalBirBytes, request.CanonicalBirSha256))
            return Refuse("FG03-NOP-PIN", "The NOP reader bytes do not match their pins.");
        var files = new[] { request.StepSourceFile, request.ProcessOpSourceFile, request.NopSourceFile };
        var bindings = new[] { request.StepSource, request.ProcessOpSource, request.NopSource };
        var captured = new Dictionary<string, StepMemorySourceFilePin>(StringComparer.Ordinal);
        for (int i = 0; i < files.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var file = files[i];
            if (file is null || string.IsNullOrEmpty(file.Path) || file.Path.Contains('\\') ||
                file.Path != bindings[i]!.Path?.Replace('\\', '/') || file.Bytes.IsDefaultOrEmpty ||
                file.Bytes.Length > 16 * 1024 * 1024 || !Matches(file.Bytes, file.Sha256))
                return Refuse("FG03-NOP-SOURCE-PIN", "A NOP source file or its pin is invalid.");
            try
            {
                var bytes = file.Bytes.AsSpan();
                if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf)
                    bytes = bytes[3..];
                _ = new System.Text.UTF8Encoding(false, true).GetString(bytes);
            }
            catch (System.Text.DecoderFallbackException)
            { return Refuse("FG03-NOP-SOURCE-PIN", "A NOP source file is not strict UTF-8."); }
            if (captured.TryGetValue(file.Path, out var previous))
            {
                if (previous.Sha256 != file.Sha256 || !previous.Bytes.AsSpan().SequenceEqual(file.Bytes.AsSpan()))
                    return Refuse("FG03-NOP-SOURCE-PIN", "A source path has conflicting captured bytes.");
            }
            else captured.Add(file.Path, file);
        }
        token.ThrowIfCancellationRequested();
        try
        {
            var owners = inputs.CompileSourceNodes(token).Where(node =>
                node.Compilation.AssemblyName == request.StepSource.Assembly &&
                bindings.All(binding => binding!.Assembly == request.StepSource.Assembly &&
                    binding.Repository == request.StepSource.Repository && binding.Commit == request.StepSource.Commit &&
                    node.PinnedTrees.ContainsKey(binding.Path))).Take(2).ToArray();
            if (owners.Length != 1 || owners[0].Compilation.GetDiagnostics(token).Any(d => d.Severity == DiagnosticSeverity.Error))
                return Refuse("FG03-NOP-COMPILATION", "The NOP sources do not have one compilable owner.");
            var compilation = owners[0].Compilation;
            foreach (var file in captured.Values)
            {
                token.ThrowIfCancellationRequested();
                var trees = compilation.SyntaxTrees.Where(tree => tree.FilePath.Replace('\\', '/') == file.Path).Take(2).ToArray();
                if (trees.Length != 1 || !owners[0].PinnedTrees.TryGetValue(file.Path, out var sha) ||
                    !string.Equals(sha, file.Sha256, StringComparison.OrdinalIgnoreCase))
                    return Refuse("FG03-NOP-SOURCE-TREE", "A NOP source pin does not match one compilation tree.");
                var bytes = file.Bytes.AsSpan();
                if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf) bytes = bytes[3..];
                if (!string.Equals(new System.Text.UTF8Encoding(false, true).GetString(bytes), trees[0].GetText(token).ToString(), StringComparison.Ordinal))
                    return Refuse("FG03-NOP-SOURCE-TREE", "A NOP source tree differs from its pinned bytes.");
            }
            var resolver = new RoslynHardwareSymbolResolver();
            var step = resolver.ResolveExactMethod(compilation, request.StepSource);
            var process = resolver.ResolveExactMethod(compilation, request.ProcessOpSource);
            var nop = resolver.ResolveExactMethod(compilation, request.NopSource);
            if (step.DeclaringSyntaxReferences is not [var stepSite] ||
                stepSite.GetSyntax(token) is not Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax stepSyntax)
                return Refuse("FG03-NOP-STEP-EDGE", "The pinned Step method has no semantic body.");
            var stepModel = compilation.GetSemanticModel(stepSyntax.SyntaxTree);
            var stepCalls = stepSyntax.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax>()
                .Select(node => stepModel.GetOperation(node, token))
                .OfType<Microsoft.CodeAnalysis.Operations.IInvocationOperation>()
                .Where(call => SymbolEqualityComparer.Default.Equals(call.TargetMethod, process) &&
                    call.Instance is Microsoft.CodeAnalysis.Operations.IInstanceReferenceOperation &&
                    call.Arguments.Length == 2 &&
                    call.Arguments[0].Value is Microsoft.CodeAnalysis.Operations.IParameterReferenceOperation memory &&
                    SymbolEqualityComparer.Default.Equals(memory.Parameter, step.Parameters[0]))
                .ToArray();
            if (stepCalls.Length != 1)
                return Refuse("FG03-NOP-STEP-EDGE", "The pinned Step to ProcessOp edge is missing or ambiguous.");
            _ = ProcessOpSourceBinding.BindNopCandidate(compilation, process, nop,
                captured.ToDictionary(pair => pair.Key, pair => pair.Value.Sha256, StringComparer.Ordinal), token);
            if (nop.DeclaringSyntaxReferences is not [var nopSite] ||
                nopSite.GetSyntax(token) is not Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax nopSyntax ||
                nopSyntax.Body?.Statements is not [var incrementStatement, var returnStatement])
                return Refuse("FG03-NOP-BODY", "The pinned NOP body is not the supported two-statement form.");
            var nopModel = compilation.GetSemanticModel(nopSyntax.SyntaxTree);
            if (nopModel.GetOperation(incrementStatement, token) is not Microsoft.CodeAnalysis.Operations.IExpressionStatementOperation
                { Operation: Microsoft.CodeAnalysis.Operations.IIncrementOrDecrementOperation { Target: Microsoft.CodeAnalysis.Operations.IPropertyReferenceOperation property } } ||
                property.Property.Name != "ProgramCounter" ||
                nopModel.GetOperation(returnStatement, token) is not Microsoft.CodeAnalysis.Operations.IReturnOperation
                { ReturnedValue.ConstantValue: { HasValue: true, Value: 4 } })
                return Refuse("FG03-NOP-BODY", "The pinned NOP body does not increment ProgramCounter and return four cycles.");
            string stepId = step.GetDocumentationCommentId() ?? string.Empty;
            string processId = process.GetDocumentationCommentId() ?? string.Empty;
            string nopId = nop.GetDocumentationCommentId() ?? string.Empty;
            byte[] canonical = System.Text.Encoding.UTF8.GetBytes($"circuitweave.fetch-only-bir/v1\nopcode=0\nfetch=1\nwrite=0\npc_delta=1\ncycles=4\nstep={stepId}\nprocess={processId}\nnop={nopId}\nsource={request.SourceSha256.ToLowerInvariant()}\n");
            if (!request.CanonicalBirBytes.AsSpan().SequenceEqual(canonical))
                return Refuse("FG03-NOP-BIR-PIN", "The supplied canonical fetch-only BIR does not match the pinned semantic result.");
            return NopStepReaderResultV1.FetchOnly(new NopFetchOnlyBirV1(request.AttemptId, request.ProgramCounter, 0,
                1, 0, 1, 4, stepId, processId, nopId, ImmutableArray.CreateRange(canonical),
                Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(canonical))));
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (exception is RoslynHardwareResolutionException or InvalidDataException or ArgumentException or InvalidOperationException or KeyNotFoundException)
        { return Refuse("FG03-NOP-SOURCE-BINDING", "The pinned NOP source binding was refused."); }
        return NopStepReaderResultV1.Unavailable(InspectNopStepReaderV1(request, token));
    }

    /// <summary>Reports the availability of the version 1 fetch-only semantic reader.</summary>
    public NopStepReaderRefusalV1 InspectNopStepReaderV1(NopStepReaderRequestV1? request,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        return new NopStepReaderRefusalV1("FG03-NOP-READER-UNAVAILABLE",
            "The admitted fetch-only semantic reader is not available.");
    }

    /// <summary>Compare an admitted Step with a caller-supplied expectation; its provenance is the caller's responsibility.</summary>
    public (AdmittedStepAttemptResult Attempt, AdmittedStepOracleBridgeResult? Comparison) EvaluateAdmittedStepAndCompare(
        CircuitWeave.Verification.IndependentLadder.PinnedStaOracleResult? expected,
        Guid attemptId, HardwareBindingSource stepSource, HardwareBindingSource processOpSource,
        HardwareBindingSource staSource, ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
        bool interruptEnabled, bool interruptPending, bool isHalted, int interruptEnableDelay,
        CancellationToken token = default)
    {
        var attempt = EvaluateAdmittedStepAttempt(attemptId, stepSource, processOpSource, staSource,
            programCounter, accumulator, memory, interruptEnabled, interruptPending, isHalted, interruptEnableDelay, token);
        if (attempt.Retirement is null || attempt.RefusalCode is not null || attempt.RefusalReason is not null)
            return (attempt, null);
        return (attempt, AdmittedStepOracleBridge.Compare(expected, attempt, token));
    }

    /// <summary>Admit one Step and compare its retirement with the pinned STA oracle.</summary>
    public (AdmittedStepAttemptResult Attempt, AdmittedStepOracleBridgeResult? Comparison) EvaluateAdmittedStepAndCompare(
        Guid attemptId, HardwareBindingSource stepSource, HardwareBindingSource processOpSource,
        HardwareBindingSource staSource, ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
        bool interruptEnabled, bool interruptPending, bool isHalted, int interruptEnableDelay,
        CancellationToken token = default)
    {
        var attempt = EvaluateAdmittedStepAttempt(attemptId, stepSource, processOpSource, staSource,
            programCounter, accumulator, memory, interruptEnabled, interruptPending, isHalted, interruptEnableDelay, token);
        if (attempt.Retirement is null || attempt.RefusalCode is not null || attempt.RefusalReason is not null)
            return (attempt, null);
        return (attempt, AdmittedStepOracleBridge.Compare(attemptId, attempt, token));
    }

    /// <summary>Admit a caller-supplied normal Step snapshot and retain its attempt identity.</summary>
    public AdmittedStepAttemptResult EvaluateAdmittedStepAttempt(Guid attemptId,
        HardwareBindingSource stepSource, HardwareBindingSource processOpSource, HardwareBindingSource staSource,
        ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
        bool interruptEnabled, bool interruptPending, bool isHalted, int interruptEnableDelay,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        AdmittedStepAttemptResult Refuse(string code, string reason) => new(attemptId, null, null, null, null, code, reason);
        if (interruptEnabled && interruptPending)
            return Refuse("FG03-INTERRUPT", "Interrupt delivery requires queue and restart effects.");
        if (isHalted)
            return Refuse("FG03-HALT", "The halted path does not retire an instruction.");
        if (interruptEnableDelay != 0)
            return Refuse("FG03-DELAY", "Delayed interrupt enable requires additional CPU and bus state.");
        if (memory.Length != 65_536)
            return Refuse("FG03-IMAGE", "Step requires a 65536-byte image.");
        byte[] image = memory.ToArray();
        token.ThrowIfCancellationRequested();
        var admission = AdmitStepStage(attemptId, stepSource, processOpSource, staSource,
            programCounter, accumulator, image, out var stage, token);
        if (!admission.Accepted || stage is null)
            return Refuse(admission.RefusalCode ?? "FG04-ADMISSION-STAGE",
                admission.RefusalReason ?? "No admitted Step stage was produced.");
        if (stage.AttemptId != attemptId)
            return Refuse("FG03-ATTEMPT", "The admitted stage belongs to a different attempt.");
        if (stage.ProgramCounter != programCounter || stage.Accumulator != accumulator)
            return Refuse("FG03-INPUT-MISMATCH", "The admitted stage does not match the caller's PC and accumulator.");
        token.ThrowIfCancellationRequested();
        return new(stage.AttemptId, stage.Retirement, stage.BoundaryCheckpointSha256,
            stage.SourceSha256, stage.ImageSha256, null, null)
        { Artifacts = stage.Artifacts, InputProgramCounter = stage.ProgramCounter, InputAccumulator = stage.Accumulator };
    }

    /// <summary>Admit one Step against caller-supplied artifact bytes and reader pins.</summary>
    public AdmittedStepAttemptResult EvaluateAdmittedStepAttempt(Guid attemptId,
        HardwareBindingSource stepSource, HardwareBindingSource processOpSource, HardwareBindingSource staSource,
        ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
        bool interruptEnabled, bool interruptPending, bool isHalted, int interruptEnableDelay,
        ReadOnlyMemory<byte> canonicalBirBytes, ReadOnlyMemory<byte> sourceBytes,
        ReadOnlyMemory<byte> effectMapBytes, StepMemorySemanticReaderPins pins, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        AdmittedStepAttemptResult Refuse(string code, string reason) => new(attemptId, null, null, null, null, code, reason);
        if (interruptEnabled && interruptPending)
            return Refuse("FG03-INTERRUPT", "Interrupt delivery requires queue and restart effects.");
        if (isHalted)
            return Refuse("FG03-HALT", "The halted path does not retire an instruction.");
        if (interruptEnableDelay != 0)
            return Refuse("FG03-DELAY", "Delayed interrupt enable requires additional CPU and bus state.");
        if (memory.Length != 65_536)
            return Refuse("FG03-IMAGE", "Step requires a 65536-byte image.");
        byte[] image = memory.ToArray();
        token.ThrowIfCancellationRequested();
        var admission = AdmitStepStage(attemptId, stepSource, processOpSource, staSource,
            programCounter, accumulator, image, canonicalBirBytes, sourceBytes, effectMapBytes, pins, out var stage, token);
        if (!admission.Accepted || stage is null)
            return Refuse(admission.RefusalCode ?? "FG04-ADMISSION-STAGE",
                admission.RefusalReason ?? "No admitted Step stage was produced.");
        if (stage.AttemptId != attemptId)
            return Refuse("FG03-ATTEMPT", "The admitted stage belongs to a different attempt.");
        if (stage.ProgramCounter != programCounter || stage.Accumulator != accumulator)
            return Refuse("FG03-INPUT-MISMATCH", "The admitted stage does not match the caller's PC and accumulator.");
        token.ThrowIfCancellationRequested();
        return new(stage.AttemptId, stage.Retirement, stage.BoundaryCheckpointSha256,
            stage.SourceSha256, stage.ImageSha256, null, null)
        { Artifacts = stage.Artifacts, InputProgramCounter = stage.ProgramCounter, InputAccumulator = stage.Accumulator };
    }

    /// <summary>Evaluate one normal Step through compiler-prepared semantic admission.</summary>
    public bool TryEvaluateAdmittedStep(Guid attemptId, HardwareBindingSource stepSource,
        HardwareBindingSource processOpSource, HardwareBindingSource staSource,
        ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
        bool interruptEnabled, bool interruptPending, bool isHalted, int interruptEnableDelay,
        out StepRetirement? retirement, out string? refusal, CancellationToken token = default)
    {
        retirement = null;
        token.ThrowIfCancellationRequested();
        if (interruptEnabled && interruptPending)
        { refusal = "FG-03 Step: Interrupt delivery requires queue and restart effects."; return false; }
        if (isHalted)
        { refusal = "FG-03 Step: The halted path returns 4 without retiring an instruction."; return false; }
        if (interruptEnableDelay != 0)
        { refusal = "FG-03 Step: Delayed interrupt enable requires additional CPU and bus state."; return false; }
        if (memory.Length != 65_536)
        { refusal = "FG-03 Step: Step requires a 65536-byte image."; return false; }
        byte[] image = memory.ToArray();
        token.ThrowIfCancellationRequested();
        var admission = AdmitStepStage(attemptId, stepSource, processOpSource, staSource,
            programCounter, accumulator, image, out var stage, token);
        if (!admission.Accepted || stage is null)
        {
            refusal = $"{admission.RefusalCode ?? "FG04-ADMISSION-STAGE"}: {admission.RefusalReason ?? "No admitted Step stage was produced."}";
            return false;
        }
        if (stage.AttemptId != attemptId || stage.ProgramCounter != programCounter || stage.Accumulator != accumulator)
        { refusal = "FG03-INPUT-MISMATCH: The admitted stage does not match the caller's attempt, PC and accumulator."; return false; }
        token.ThrowIfCancellationRequested();
        retirement = stage.Retirement;
        refusal = null;
        return true;
    }

    /// <summary>Evaluate one normal Step from a caller-owned CPU snapshot and a private memory image.</summary>
    public bool TryEvaluateStep(HardwareBindingSource stepSource, HardwareBindingSource processOpSource,
        HardwareBindingSource staSource, ushort programCounter, byte accumulator, ReadOnlyMemory<byte> memory,
        bool interruptEnabled, bool interruptPending, bool isHalted, int interruptEnableDelay,
        out StepRetirement? retirement, out string? refusal, CancellationToken token = default)
    {
        retirement = null;
        token.ThrowIfCancellationRequested();
        try
        {
            if (interruptEnabled && interruptPending)
                throw new InvalidDataException("Interrupt delivery requires queue and restart effects.");
            if (isHalted)
                throw new InvalidDataException("The halted path returns 4 without retiring an instruction.");
            if (interruptEnableDelay != 0)
                throw new InvalidDataException("Delayed interrupt enable requires additional CPU and bus state.");
            if (memory.Length != 65_536)
                throw new InvalidDataException("Step requires a 65536-byte image.");

            ArgumentNullException.ThrowIfNull(stepSource);
            ArgumentNullException.ThrowIfNull(processOpSource);
            ArgumentNullException.ThrowIfNull(staSource);
            byte[] image = memory.ToArray();
            var context = BuildIdentityBoundStepMemoryContext(stepSource, processOpSource, staSource,
                programCounter, image, token);
            var compilation = context.CallEvidence.Compilation;
            if (DocumentationCommentId.GetFirstSymbolForDeclarationId(context.StepExactSymbol, compilation) is not IMethodSymbol step)
                throw new InvalidDataException("FG-03 source candidate Step symbol is unavailable in the pinned compilation.");
            var candidate = StepSourceBinding.Bind(compilation, step, context.CallEvidence.ProcessOp,
                context.CallEvidence.Sta, token);
            var source = context.SourceFiles.Where(file => file.Path == candidate.SourcePath).ToArray();
            var trees = compilation.SyntaxTrees.Where(tree => tree.FilePath.Replace('\\', '/') == candidate.SourcePath).ToArray();
            if (source.Length != 1 || trees.Length != 1 || candidate.StepSymbol != context.StepExactSymbol ||
                !string.Equals(source[0].Sha256, context.StepRawSourceSha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(source[0].Bytes.AsSpan())), source[0].Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("FG-03 source candidate does not match the captured Step source pin.");
            var bytes = source[0].Bytes.AsSpan();
            if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf)
                bytes = bytes[3..];
            string text = new System.Text.UTF8Encoding(false, true).GetString(bytes);
            var treeText = trees[0].GetText(token).ToString();
            if (!string.Equals(text, treeText, StringComparison.Ordinal) || candidate.CallStart < 0 ||
                candidate.CallLength <= 0 || candidate.CallStart > treeText.Length - candidate.CallLength)
                throw new InvalidDataException("FG-03 source candidate call span differs from the captured Step tree.");
            var boundary = context.Boundary;
            var effects = context.Projection;
            var result = BehavioralStateSnapshotTransitionInterpreter.EvaluateProcessOp(boundary, programCounter, accumulator);
            var checkedRetirement = new StepRetirement(result.NextPc, result.Cycles, result.NextMemory, result.Reads, result.Write, effects);
            if (ValidateStaRetirement(checkedRetirement, programCounter, accumulator, image, token) is { } reason)
                throw new InvalidDataException(reason);
            string[] operations = ["step.fetch-opcode", "sta.read-low", "sta.read-high", "sta.write-accumulator"];
            if (effects.Effects.IsDefault || effects.Effects.Length != operations.Length)
                throw new InvalidDataException("ProcessOp retirement has incomplete memory effects.");
            for (int i = 0; i < operations.Length; i++)
            {
                var effect = effects.Effects[i];
                if (effect.OperationId != operations[i] || effect.InputVersion != "mem_v0" ||
                    (i == 3 ? effect.OutputVersion != "mem_v1" : effect.OutputVersion is not null) ||
                    (i > 0 && effect.EffectOrder <= effects.Effects[i - 1].EffectOrder))
                    throw new InvalidDataException("ProcessOp retirement has unexpected memory effect ordering or versions.");
            }
            token.ThrowIfCancellationRequested();
            retirement = checkedRetirement;
            refusal = null;
            return true;
        }
        catch (Exception error) when (error is RoslynHardwareResolutionException or InvalidDataException
            or ArgumentException or InvalidOperationException or OverflowException or BoundedRoslynCandidateException)
        {
            refusal = "FG-03 Step: " + error.Message;
            return false;
        }
    }

    private static string? ValidateStaRetirement(StepRetirement result, ushort programCounter,
        byte accumulator, ReadOnlySpan<byte> image, CancellationToken token)
    {
        if (result.Reads.IsDefault || result.Reads.Length != 3 || result.NextMemory.IsDefault || result.NextMemory.Length != image.Length)
            return "Incomplete ProcessOp retirement.";
        ushort lowAddress = unchecked((ushort)(programCounter + 1));
        ushort highAddress = unchecked((ushort)(programCounter + 2));
        if (result.NextPc != unchecked((ushort)(programCounter + 3)) || result.Cycles != 13 ||
            result.Reads[0] != (programCounter, image[programCounter]) || image[programCounter] != 0x32 ||
            result.Reads[1] != (lowAddress, image[lowAddress]) ||
            result.Reads[2] != (highAddress, image[highAddress]))
            return "ProcessOp retirement has an unexpected PC, cycle count, or read trace.";
        ushort target = (ushort)(result.Reads[1].Value | (result.Reads[2].Value << 8));
        if (result.Write != (target, accumulator))
            return "ProcessOp retirement has an unexpected write.";
        for (int i = 0; i < image.Length; i++)
        {
            if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
            if (result.NextMemory[i] != (i == target ? accumulator : image[i]))
                return "ProcessOp retirement has an unexpected memory image.";
        }
        return null;
    }
}
