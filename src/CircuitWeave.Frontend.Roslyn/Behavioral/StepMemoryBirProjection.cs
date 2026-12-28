using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Maps a scheduler operation to one source-pinned memory effect and its SSA versions.</summary>
public sealed record StepMemoryBirEffect(string OperationId, string SourceEffectId, string BlockId, int EffectOrder,
    string IndexValueId, string DataValueId, string InputVersion, string? OutputVersion,
    string SourcePath, int SourceStart, int SourceLength, string SourceSha256);

/// <summary>Diagnostic input for the normal STA calendar on one frozen memory image.</summary>
public sealed record StepMemoryBirProjection(string RegionId, string BackingRegionId, string SourceRegionId, int ElementCount,
    string ImageSha256, ushort ProgramCounter, ImmutableArray<StepMemoryBirEffect> Effects);

public sealed record StepMemorySemanticReaderPins(string BoundarySha256, string ImageSha256,
    string EffectMapSha256, string SourceSha256, string SourceText, ReadOnlyMemory<byte> EffectMapBytes,
    int MaximumSourceBytes = 65_536, ReadOnlyMemory<byte> SourceBytes = default,
    string? CanonicalBirSha256 = null);

public sealed record StepMemorySourceFilePin(string Path, ImmutableArray<byte> Bytes, string Sha256);

public sealed record StepMemorySemanticReaderResult(bool Accepted, string? RefusalCode,
    string? RefusalReason, StepMemoryBirProjection? Projection)
{
    public static StepMemorySemanticReaderResult Refuse(string code, string reason) =>
        new(false, code, reason, null);
}

public sealed partial class BoundedRoslynHardwareFrontend
{
    private static StepMemorySemanticReaderResult RefuseAddressMapping(Exception exception)
    {
        string code = exception is InvalidDataException ? exception.Message switch
        {
            "Reader mapping source provenance is inconsistent." => "FG04-MAPPING-SOURCE",
            "Reader mapping does not match the selected memory boundary." => "FG04-MAPPING-BOUNDARY",
            "Reader mapping boundary digest differs from the address mapping." => "FG04-MAPPING-DIGEST",
            "Reader mapping contains an unsupported memory operation." => "FG04-MAPPING-OPERATION",
            "Reader mapping effect order or memory version chain is unsupported." => "FG04-MAPPING-EFFECTS",
            "Reader mapping SSA IDs differ from the address mapping." => "FG04-MAPPING-SSA",
            "Shared BIR must contain fetch, two reads and one store." => "FG04-MAPPING-OPERATIONS",
            "Shared BIR memory identity, versions or ordering are unsupported." => "FG04-MAPPING-IDENTITY",
            "Shared BIR SSA identities or memory version identities are invalid." => "FG04-MAPPING-SSA-IDENTITY",
            "Shared BIR address computation is unsupported." => "FG04-MAPPING-COMPUTATION",
            "Shared BIR shift constant must be eight." => "FG04-MAPPING-SHIFT",
            "Shared BIR address computation order is unsupported." => "FG04-MAPPING-ORDER",
            _ => "FG04-ADDRESS-MAPPING"
        } : "FG04-ADDRESS-MAPPING";
        return StepMemorySemanticReaderResult.Refuse(code, "The reader address mapping was refused.");
    }
    private sealed class ProcessOpContextRefusalException(ProcessOpBindRefusal refusal) : InvalidOperationException("ProcessOp source binding refused: " + refusal)
    {
        internal ProcessOpBindRefusal Refusal { get; } = refusal;
    }
    internal sealed record StepSourceCandidate(string StepSymbol, string ProcessSymbol, string StaSymbol,
        string CallPath, int CallStart, int CallLength, string CallSourceSha256,
        string MemoryId, string BackingSymbol, bool CandidateOnly,
        ImmediateReadSourceEvidence ReadEvidence);

    internal enum StepSourceCandidateRefusal { MissingOwnerCompilation, AmbiguousOwnerCompilation, InvalidSourceSnapshot, UnsupportedReadEvidence }
    internal sealed record StepSourceCandidateResult(StepSourceCandidate? Candidate, StepSourceCandidateRefusal? Refusal,
        ImmediateReadSourceRefusal? ReadRefusal = null);

    internal StepSourceCandidateResult PrepareStepSourceCandidate(HardwareBindingSource stepSource,
        HardwareBindingSource processSource, HardwareBindingSource staSource, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(stepSource);
        ArgumentNullException.ThrowIfNull(processSource);
        ArgumentNullException.ThrowIfNull(staSource);
        token.ThrowIfCancellationRequested();
        string path = stepSource.Path.Replace('\\', '/');
        var owners = inputs.CompileSourceNodes(token).Where(node =>
            node.Compilation.AssemblyName == stepSource.Assembly && node.PinnedTrees.ContainsKey(path)).Take(2).ToArray();
        if (owners.Length == 0) return new(null, StepSourceCandidateRefusal.MissingOwnerCompilation);
        if (owners.Length != 1) return new(null, StepSourceCandidateRefusal.AmbiguousOwnerCompilation);
        var owner = owners[0];
        var sourceFiles = inputs.SourceFilePins();
        var sourceFilesByPath = sourceFiles.ToDictionary(file => file.Path, StringComparer.Ordinal);
        foreach (var tree in owner.Compilation.SyntaxTrees)
        {
            token.ThrowIfCancellationRequested();
            string treePath = tree.FilePath.Replace('\\', '/');
            if (!sourceFilesByPath.TryGetValue(treePath, out var file) ||
                Convert.ToHexStringLower(SHA256.HashData(file.Bytes.AsSpan())) != file.Sha256)
                return new(null, StepSourceCandidateRefusal.InvalidSourceSnapshot);
            var bytes = file.Bytes.AsSpan();
            if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf)
                bytes = bytes[3..];
            try
            {
                if (!string.Equals(new System.Text.UTF8Encoding(false, true).GetString(bytes), tree.GetText(token).ToString(), StringComparison.Ordinal))
                    return new(null, StepSourceCandidateRefusal.InvalidSourceSnapshot);
            }
            catch (System.Text.DecoderFallbackException)
            {
                return new(null, StepSourceCandidateRefusal.InvalidSourceSnapshot);
            }
        }
        if (owner.Compilation.GetDiagnostics(token).Any(d => d.Severity == DiagnosticSeverity.Error))
            throw new InvalidDataException("FG04-CANDIDATE: source compilation contains errors.");
        if (processSource.Assembly != stepSource.Assembly || staSource.Assembly != stepSource.Assembly ||
            processSource.Repository != stepSource.Repository || staSource.Repository != stepSource.Repository ||
            processSource.Commit != stepSource.Commit || staSource.Commit != stepSource.Commit ||
            !owner.PinnedTrees.ContainsKey(processSource.Path.Replace('\\', '/')) || !owner.PinnedTrees.ContainsKey(staSource.Path.Replace('\\', '/')))
            throw new InvalidDataException("FG04-CANDIDATE: source bindings do not share one pinned owner.");
        var resolver = new RoslynHardwareSymbolResolver();
        var step = resolver.ResolveWithEvidence(owner.Compilation, stepSource).Method;
        var process = resolver.ResolveExactMethod(owner.Compilation, processSource);
        var sta = resolver.ResolveExactMethod(owner.Compilation, staSource);
        StepSourceBinding.Bind(owner.Compilation, step, process, sta, token);
        var pins = sourceFiles.ToDictionary(file => file.Path, file => file.Sha256, StringComparer.Ordinal);
        var staEvidence = StaSourceBinding.Bind(owner.Compilation, sta, pins, token);
        var readEvidence = ImmediateReadSourceEvidence.Bind(owner.Compilation, staEvidence.Immediate,
            pins, staEvidence.Backing, staEvidence.Identity, token);
        if (!readEvidence.Accepted || readEvidence.Evidence is null)
            return new(null, StepSourceCandidateRefusal.UnsupportedReadEvidence, readEvidence.Refusal);
        var edge = ProcessOpSourceBinding.BindEvidence(owner.Compilation, process, sta, pins, token);
        return new(new(step.GetDocumentationCommentId() ?? throw new InvalidDataException("Missing Step symbol."),
            process.GetDocumentationCommentId() ?? throw new InvalidDataException("Missing ProcessOp symbol."),
            sta.GetDocumentationCommentId() ?? throw new InvalidDataException("Missing STA symbol."),
            edge.Path, edge.Start, edge.Length, edge.SourceSha256, staEvidence.Identity.MemoryId,
            staEvidence.Backing.GetDocumentationCommentId() ?? throw new InvalidDataException("Missing memory backing symbol."), true,
            readEvidence.Evidence), null);
    }

    private sealed record IdentityBoundStepMemoryContext(
        BehavioralFunctionBoundary Boundary, StepMemoryBirProjection Projection,
        CoreIdentityAdmission Identity, string StepExactSymbol, string StepSymbolDigest, string StepSourceDigest, string StepRawSourceSha256,
        ImmediateReadSemanticEvidence ImmediateEvidence, ImmutableArray<StepMemorySourceFilePin> SourceFiles,
        ProcessOpCallEdgeEvidence CallEvidence);

    private sealed class StepMemorySourceSemanticProof
    {
        internal StepMemorySourceSemanticProof(IdentityBoundStepMemoryContext context,
            ProcessOpCallEdgeEvidence callEvidence, Compilation compilation,
            BehavioralFunctionBoundary boundary, StepMemoryBirProjection projection)
        {
            Context = context;
            CallEvidence = callEvidence;
            Compilation = compilation;
            Boundary = boundary;
            Projection = projection;
            Effects = projection.Effects;
        }

        internal IdentityBoundStepMemoryContext Context { get; }
        internal ProcessOpCallEdgeEvidence CallEvidence { get; }
        internal Compilation Compilation { get; }
        internal BehavioralFunctionBoundary Boundary { get; }
        internal StepMemoryBirProjection Projection { get; }
        internal ImmutableArray<StepMemoryBirEffect> Effects { get; }

        internal bool Matches(IdentityBoundStepMemoryContext context, BehavioralFunctionBoundary boundary, StepMemoryBirProjection projection) =>
            ReferenceEquals(Context, context) && ReferenceEquals(CallEvidence, context.CallEvidence) &&
            ReferenceEquals(Compilation, context.ImmediateEvidence.Compilation) &&
            ReferenceEquals(Boundary, boundary) && ReferenceEquals(Projection, projection) &&
            !Effects.IsDefault && Effects.SequenceEqual(projection.Effects);
    }
    /// <summary>Inspect the memory BIR of the normal, non-interrupting Step path for opcode 0x32.</summary>
    public StepMemoryBirProjection InspectStepMemoryBir(HardwareBindingSource stepSource,
        HardwareBindingSource processOpSource, HardwareBindingSource staSource, ushort programCounter,
        ReadOnlyMemory<byte> memory, CancellationToken token = default)
        => BuildIdentityBoundStepMemoryContext(stepSource, processOpSource, staSource,
            programCounter, memory, token).Projection;

    /// <summary>Builds the identity-bound boundary and projection used by Core readers.</summary>
    private IdentityBoundStepMemoryContext BuildIdentityBoundStepMemoryContext(
        HardwareBindingSource stepSource, HardwareBindingSource processOpSource,
        HardwareBindingSource staSource, ushort programCounter, ReadOnlyMemory<byte> memory,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(stepSource);
        ArgumentNullException.ThrowIfNull(processOpSource);
        ArgumentNullException.ThrowIfNull(staSource);
        token.ThrowIfCancellationRequested();
        if (memory.Length != 65_536)
            throw new InvalidDataException("Step memory BIR requires a 65536-byte image.");
        byte[] image = memory.ToArray();
        if (image[programCounter] != 0x32)
            throw new InvalidDataException("Step memory BIR requires the STA opcode at the input PC.");

        var owner = inputs.CompileSourceNodes(token).SingleOrDefault(node =>
            node.Compilation.AssemblyName == stepSource.Assembly && node.PinnedTrees.ContainsKey(stepSource.Path));
        if (owner is null || owner.Compilation.GetDiagnostics(token).Any(d => d.Severity == DiagnosticSeverity.Error))
            throw new InvalidDataException("Step memory BIR requires one compilable pinned owner.");
        var resolver = new RoslynHardwareSymbolResolver();
        IMethodSymbol Resolve(HardwareBindingSource source)
        {
            if (source.Assembly != stepSource.Assembly || source.Repository != stepSource.Repository ||
                source.Commit != stepSource.Commit || !owner.PinnedTrees.ContainsKey(source.Path))
                throw new InvalidDataException("Step, ProcessOp and STA must share one pinned compilation and revision.");
            return resolver.ResolveExactMethod(owner.Compilation, source);
        }

        Compilation compilation = owner.Compilation;
        var sourceSnapshot = inputs.SourceFilePins();
        var sourceByPath = sourceSnapshot.ToDictionary(item => item.Path, StringComparer.Ordinal);
        var seenTrees = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tree in compilation.SyntaxTrees)
        {
            token.ThrowIfCancellationRequested();
            string treePath = tree.FilePath.Replace('\\', '/');
            if (!seenTrees.Add(treePath) || !owner.PinnedTrees.TryGetValue(treePath, out var expectedSha) ||
                !sourceByPath.TryGetValue(treePath, out var captured) ||
                !string.Equals(captured.Sha256, expectedSha, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Convert.ToHexStringLower(SHA256.HashData(captured.Bytes.AsSpan())),
                    captured.Sha256, StringComparison.Ordinal))
                throw new InvalidDataException("FG04-SOURCE-TREE: source tree does not match the pinned compilation.");
            var bytes = captured.Bytes.AsSpan();
            if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf)
                bytes = bytes[3..];
            string decoded;
            try { decoded = new System.Text.UTF8Encoding(false, true).GetString(bytes); }
            catch (System.Text.DecoderFallbackException) { throw new InvalidDataException("FG04-SOURCE-TREE: invalid UTF-8 source."); }
            if (!string.Equals(decoded, tree.GetText(token).ToString(), StringComparison.Ordinal))
                throw new InvalidDataException("FG04-SOURCE-TREE: source tree text differs from the pinned bytes.");
        }
        if (seenTrees.Count != owner.PinnedTrees.Count)
            throw new InvalidDataException("FG04-SOURCE-TREE: pinned source tree is missing.");
        IMethodSymbol process = Resolve(processOpSource);
        IMethodSymbol sta = Resolve(staSource);
        var step = resolver.ResolveWithEvidence(compilation, stepSource);
        string stepSymbol = step.Method.GetDocumentationCommentId()
            ?? throw new InvalidDataException("Step exact symbol is unavailable.");
        StepSourceBinding.Bind(compilation, step.Method, process, sta, token);
        var pins = sourceSnapshot.ToDictionary(item => item.Path, item => item.Sha256, StringComparer.Ordinal);
        if (!pins.TryGetValue(stepSource.Path.Replace('\\', '/'), out string? stepRawSha))
            throw new InvalidDataException("Step captured source pin is absent.");
        var staBinding = StaSourceBinding.Bind(compilation, sta, pins, token);
        if (!ProcessOpSourceBinding.TryBindEvidence(compilation, process, sta, pins, token,
                out var callEvidence, out var processRefusal) || callEvidence is null)
            throw new ProcessOpContextRefusalException(processRefusal);
        var declaration = (MethodDeclarationSyntax)process.DeclaringSyntaxReferences.Single().GetSyntax(token);
        var dispatch = compilation.GetSemanticModel(declaration.SyntaxTree)
            .GetOperation(declaration.ExpressionBody!.Expression, token);
        if (dispatch is not ISwitchExpressionOperation { Value: IPropertyReferenceOperation fetch } ||
            staBinding.Store is not ISimpleAssignmentOperation { Target: IPropertyReferenceOperation store } ||
            !SymbolEqualityComparer.Default.Equals(fetch.Property, store.Property))
            throw new InvalidDataException("Opcode fetch and STA store must use the same pinned Memory indexer.");
        var selection = (ISwitchExpressionOperation)dispatch;
        var staArms = selection.Arms.Where(arm => arm.Guard is null &&
            arm.Pattern is IConstantPatternOperation pattern &&
            pattern.Value.ConstantValue.HasValue && Convert.ToInt32(pattern.Value.ConstantValue.Value) == 0x32).ToArray();
        if (staArms.Length != 1 || staArms[0].Value is not IInvocationOperation invocation ||
            !SymbolEqualityComparer.Default.Equals(invocation.TargetMethod, sta) ||
            invocation.Arguments.Length != 2 || fetch.Instance is not IParameterReferenceOperation fetchMemory ||
            invocation.Arguments[0].Value is not IParameterReferenceOperation forwarded ||
            !SymbolEqualityComparer.Default.Equals(forwarded.Parameter, fetchMemory.Parameter) ||
            !SymbolEqualityComparer.Default.Equals(invocation.Arguments[0].Parameter, sta.Parameters[0]) ||
            store.Instance is not IParameterReferenceOperation storeMemory ||
            !SymbolEqualityComparer.Default.Equals(storeMemory.Parameter, sta.Parameters[0]))
            throw new InvalidDataException("FG04-PROOF-CALL: STA memory argument does not match the opcode fetch receiver.");
        if (!ReferenceEquals(callEvidence.Compilation, compilation) ||
            !SymbolEqualityComparer.Default.Equals(callEvidence.ProcessOp, process) ||
            !SymbolEqualityComparer.Default.Equals(callEvidence.Sta, sta) ||
            !SymbolEqualityComparer.Default.Equals(callEvidence.MemoryParameter, fetchMemory.Parameter) ||
            !SymbolEqualityComparer.Default.Equals(callEvidence.StaMemoryParameter, storeMemory.Parameter) ||
            callEvidence.Invocation.Syntax.SyntaxTree != invocation.Syntax.SyntaxTree ||
            callEvidence.Invocation.Syntax.Span != invocation.Syntax.Span ||
            !sourceByPath.TryGetValue(callEvidence.Path, out var callSource) ||
            !string.Equals(callEvidence.SourceSha256, callSource.Sha256, StringComparison.OrdinalIgnoreCase) ||
            callEvidence.Start != invocation.Syntax.SpanStart || callEvidence.Length != invocation.Syntax.Span.Length)
            throw new InvalidDataException("FG04-PROOF-CALL: producer call-edge evidence differs from the pinned dispatch.");
        var callTrees = compilation.SyntaxTrees.Where(tree => tree.FilePath.Replace('\\', '/') == callEvidence.Path).ToArray();
        if (callTrees.Length != 1 || !ReferenceEquals(callTrees[0], invocation.Syntax.SyntaxTree) ||
            !string.Equals(Convert.ToHexStringLower(SHA256.HashData(callSource.Bytes.AsSpan())), callEvidence.SourceSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("FG04-PROOF-CALL: call source tree or raw digest differs from its pin.");
        var callBytes = callSource.Bytes.AsSpan();
        if (callBytes.Length >= 3 && callBytes[0] == 0xef && callBytes[1] == 0xbb && callBytes[2] == 0xbf)
            callBytes = callBytes[3..];
        string callText;
        try { callText = new System.Text.UTF8Encoding(false, true).GetString(callBytes); }
        catch (System.Text.DecoderFallbackException)
        { throw new InvalidDataException("FG04-PROOF-CALL: call source is not strict UTF-8."); }
        var callTreeText = callTrees[0].GetText(token);
        if (!string.Equals(callText, callTreeText.ToString(), StringComparison.Ordinal) ||
            callEvidence.Start < 0 || callEvidence.Length <= 0 || callEvidence.Length > callTreeText.Length ||
            callEvidence.Start > callTreeText.Length - callEvidence.Length)
            throw new InvalidDataException("FG04-PROOF-CALL: call source text or UTF-16 span differs.");
        var callNodes = callTrees[0].GetRoot(token).DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .Where(node => node.SpanStart == callEvidence.Start && node.Span.Length == callEvidence.Length)
            .ToArray();
        if (callNodes.Length != 1 ||
            compilation.GetSemanticModel(callTrees[0]).GetOperation(callNodes[0], token) is not IInvocationOperation pinnedCall ||
            !SymbolEqualityComparer.Default.Equals(pinnedCall.TargetMethod, sta) ||
            pinnedCall.Arguments.Length != 2 ||
            pinnedCall.Arguments[0].Value is not IParameterReferenceOperation pinnedMemory ||
            !SymbolEqualityComparer.Default.Equals(pinnedMemory.Parameter, fetchMemory.Parameter) ||
            !SymbolEqualityComparer.Default.Equals(pinnedCall.Arguments[0].Parameter, sta.Parameters[0]))
            throw new InvalidDataException("FG04-PROOF-CALL: pinned invocation does not resolve to the selected memory call.");
        // STA admission already checks the complete getter and setter declaration.
        var field = store.Property.ContainingType.GetMembers("_bytes").OfType<IFieldSymbol>().Single();
        var fieldSite = field.DeclaringSyntaxReferences.Single();
        if (field.GetDocumentationCommentId() is not { } fieldId ||
            !pins.TryGetValue(fieldSite.SyntaxTree.FilePath.Replace('\\', '/'), out string? fieldPin))
            throw new InvalidDataException("Memory backing requires a pinned field declaration.");
        string sourceRegion = $"{fieldId}@{fieldPin.ToLowerInvariant()}";
        string path = fetch.Syntax.SyntaxTree.FilePath.Replace('\\', '/');
        if (!pins.TryGetValue(path, out string? pin))
            throw new InvalidDataException("Opcode fetch source pin is absent.");

        var (boundary, immediateEvidence) = BuildStaWithEvidence(compilation, sta, pins,
            image.Select(value => (ulong)value).ToImmutableArray(), token);
        var region = boundary.MemoryTargets.Single();
        var block = boundary.Body.Blocks.Single();

        if (boundary.MemoryOperations is not [BehavioralMemoryReadOperation low,
                BehavioralMemoryReadOperation high, BehavioralMemoryWriteOperation write] ||
            region.Id != region.BackingRegionId ||
            boundary.MemoryOperations.Any(effect => effect.TargetId != region.Id || effect.BlockId != block.Id ||
                effect.InputVersion != region.CurrentVersion))
            throw new InvalidDataException("Expected two operand reads and a store consuming the same memory version.");

        if (!ReferenceEquals(immediateEvidence.Compilation, compilation) ||
            immediateEvidence.MemoryId != staBinding.Identity.MemoryId ||
            !SymbolEqualityComparer.Default.Equals(immediateEvidence.BackingField, staBinding.Backing) ||
            immediateEvidence.Reads.Length != 2)
            throw new InvalidDataException("FG04-SOURCE-SEMANTICS: immediate evidence differs from the STA boundary.");
        var immediateOrigins = new[] { low.Origin, high.Origin };
        for (int i = 0; i < immediateOrigins.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var read = immediateEvidence.Reads[i];
            var source = immediateOrigins[i];
            if (source is null || source.Path != read.Syntax.SyntaxTree.FilePath.Replace('\\', '/') ||
                source.Start != read.Syntax.SpanStart || source.Length != read.Syntax.Span.Length ||
                !sourceByPath.TryGetValue(source.Path, out var file) || file.Sha256 != source.SourceSha256 ||
                source.Start < 0 || source.Length <= 0 ||
                source.Start > read.Syntax.SyntaxTree.GetText(token).Length - source.Length ||
                compilation.GetSemanticModel(read.Syntax.SyntaxTree).GetOperation(read.Syntax, token)
                    is not IArrayElementReferenceOperation resolved ||
                resolved.ArrayReference is not IFieldReferenceOperation fieldRead ||
                !SymbolEqualityComparer.Default.Equals(fieldRead.Field, immediateEvidence.BackingField))
                throw new InvalidDataException("FG04-SOURCE-SEMANTICS: immediate read origin is not bound to the proven backing.");
        }

        var origin = new BehavioralMemoryOrigin(path, fetch.Syntax.SpanStart, fetch.Syntax.Span.Length, pin);
        boundary = ComposeProcessOp(boundary, process, origin);
        return new(boundary, ProjectStepMemoryBir(boundary, sourceRegion, programCounter, image), staBinding.Identity,
            stepSymbol, step.SymbolDigest, step.SourceDigest, stepRawSha, immediateEvidence, sourceSnapshot, callEvidence);
    }

    // The caller must pass the same admitted boundary to the interpreter and this reader.
    internal static StepMemoryBirProjection ProjectStepMemoryBir(BehavioralFunctionBoundary boundary,
        string sourceRegion, ushort programCounter, ReadOnlyMemory<byte> frozenImage)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        if (string.IsNullOrWhiteSpace(sourceRegion) || frozenImage.Length != 65_536 ||
            frozenImage.Span[programCounter] != 0x32)
            throw new InvalidDataException("A pinned backing and STA input image are required.");
        var region = boundary.MemoryTargets.Single();
        var block = boundary.Body.Blocks.Single();
        if (region.Id != region.BackingRegionId || region.ElementCount != frozenImage.Length ||
            region.InitialElements.Length != frozenImage.Length || region.CurrentVersion != 0 ||
            boundary.MemoryOperations is not [BehavioralMemoryReadOperation fetch,
                BehavioralMemoryReadOperation low, BehavioralMemoryReadOperation high,
                BehavioralMemoryWriteOperation write] ||
            boundary.MemoryOperations.Any(effect => effect.TargetId != region.Id || effect.BlockId != block.Id ||
                effect.InputVersion != region.CurrentVersion) ||
            fetch.Order != 1 || low.Order <= 2 || high.Order <= low.Order || write.Order <= high.Order ||
            write.OutputVersion != 1 ||
            fetch.GuardValueId is not null || low.GuardValueId is not null ||
            high.GuardValueId is not null || write.GuardValueId is not null ||
            fetch.HoldValueId is not null || low.HoldValueId is not null || high.HoldValueId is not null ||
            !region.InitialElements.SequenceEqual(frozenImage.ToArray().Select(value => (ulong)value)))
            throw new InvalidDataException("The executed boundary does not match the pinned memory image and effect chain.");
        var pcRead = boundary.StateCommits.Single().Reads.Single(read => read.EffectOrder == 0);
        if (fetch.IndexValueId != pcRead.Value ||
            !block.Instructions.Any(instruction => instruction.Result == "step.sta" &&
                instruction.Opcode == BehavioralOpcode.Constant && instruction.Type == region.ElementType &&
                instruction.ConstantBits == 0x32) ||
            !block.Instructions.Any(instruction => instruction.Result == "step.accept" &&
                instruction.Opcode == BehavioralOpcode.Equal && instruction.EffectOrder == 2 &&
                instruction.Type is { Width: 1, IsBoolean: true } &&
                instruction.Operands.SequenceEqual(new[] { fetch.ResultValueId, "step.sta" })))
            throw new InvalidDataException("The ProcessOp opcode guard is absent from the memory boundary.");
        var versions = boundary.MemoryVersionIdentities.ToDictionary(row => (row.TargetId, row.Version), row => row.SourceVersionId);
        if (boundary.MemoryVersionIdentities.Count(row => row.TargetId == region.Id) != 2 ||
            !versions.TryGetValue((region.Id, region.CurrentVersion), out string? initialVersion) ||
            initialVersion != "mem_v0" ||
            !versions.TryGetValue((region.Id, write.OutputVersion), out string? writtenVersion) ||
            writtenVersion != "mem_v1")
            throw new InvalidDataException("Expected memory versions mem_v0 and mem_v1 at the STA boundary.");
        StepMemoryBirEffect Project(string id, BehavioralMemoryOperation effect)
        {
            var origin = effect.Origin ?? throw new InvalidDataException("Memory effect source origin is absent.");
            var storeEffect = effect as BehavioralMemoryWriteOperation;
            string data = storeEffect?.ValueId ?? ((BehavioralMemoryReadOperation)effect).ResultValueId;
            string sourceId = FormattableString.Invariant(
                $"{sourceRegion}/{origin.SourceSha256}/{origin.Start}/{origin.Length}/{(storeEffect is null ? "read" : "write")}");
            return new(id, sourceId, effect.BlockId, effect.Order, effect.IndexValueId, data,
                versions[(effect.TargetId, effect.InputVersion)],
                storeEffect is null ? null : versions[(effect.TargetId, storeEffect.OutputVersion)],
                origin.Path, origin.Start, origin.Length, origin.SourceSha256);
        }

        return new(region.Id, region.BackingRegionId, sourceRegion, region.ElementCount,
            Convert.ToHexStringLower(SHA256.HashData(frozenImage.Span)), programCounter,
            [
                Project("step.fetch-opcode", boundary.MemoryOperations[0]),
                Project("sta.read-low", boundary.MemoryOperations[1]),
                Project("sta.read-high", boundary.MemoryOperations[2]),
                Project("sta.write-accumulator", boundary.MemoryOperations[3])
            ]);
    }

    internal static StepMemorySemanticReaderResult ReadSemanticStepMemory(
        BehavioralFunctionBoundary boundary, StepMemoryBirProjection projection,
        StepMemorySemanticReaderPins pins, CancellationToken token = default)
        => ReadSemanticStepMemoryCore(boundary, projection, pins, null, null, null, token);

    internal static StepMemorySemanticReaderResult ReadSemanticStepMemory(
        BehavioralFunctionBoundary boundary, StepMemoryBirProjection projection,
        StepMemorySemanticReaderPins pins, IReadOnlyList<StepMemorySourceFilePin> sources,
        CancellationToken token = default)
        => ReadSemanticStepMemoryCore(boundary, projection, pins, sources, null, null, token);

    private static StepMemorySemanticReaderResult ReadSemanticStepMemoryCore(
        BehavioralFunctionBoundary boundary, StepMemoryBirProjection projection,
        StepMemorySemanticReaderPins pins, IReadOnlyList<StepMemorySourceFilePin>? sources,
        IdentityBoundStepMemoryContext? context, StepMemorySourceSemanticProof? sourceProof,
        CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(boundary);
            ArgumentNullException.ThrowIfNull(projection);
            ArgumentNullException.ThrowIfNull(pins);
            static bool Hash(string? value) => value is { Length: 64 } && value.All(c =>
                c is >= '0' and <= '9' or >= 'a' and <= 'f');
            static bool Identity(string? value) => !string.IsNullOrEmpty(value) && !value.Contains('\0');
            if (!Hash(pins.BoundarySha256) || !Hash(pins.CanonicalBirSha256 ?? string.Empty) ||
                !Hash(pins.ImageSha256) || !Hash(pins.EffectMapSha256) ||
                !Hash(pins.SourceSha256) || string.IsNullOrEmpty(pins.SourceText) || pins.MaximumSourceBytes <= 0 ||
                System.Text.Encoding.UTF8.GetByteCount(pins.SourceText) > pins.MaximumSourceBytes ||
                pins.SourceBytes.IsEmpty || pins.SourceBytes.Length > pins.MaximumSourceBytes ||
                pins.EffectMapBytes.IsEmpty || pins.EffectMapBytes.Length > 65_536 ||
                Convert.ToHexStringLower(SHA256.HashData(pins.EffectMapBytes.Span)) != pins.EffectMapSha256 ||
                Convert.ToHexStringLower(SHA256.HashData(pins.SourceBytes.Span)) != pins.SourceSha256)
                return StepMemorySemanticReaderResult.Refuse("FG04-PIN", "Artifact or source pins are invalid.");
            string decodedSource;
            try
            {
                ReadOnlySpan<byte> sourceBytes = pins.SourceBytes.Span;
                if (sourceBytes.Length >= 3 && sourceBytes[..3].SequenceEqual(new byte[] { 0xef, 0xbb, 0xbf }))
                    sourceBytes = sourceBytes[3..];
                decodedSource = new System.Text.UTF8Encoding(false, true).GetString(sourceBytes);
            }
            catch (System.Text.DecoderFallbackException)
            {
                return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-UTF8", "Source bytes are not strict UTF-8.");
            }
            if (!string.Equals(decodedSource, pins.SourceText, StringComparison.Ordinal))
                return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-TEXT", "Decoded source text differs from the pinned source text.");
            if (projection.Effects.IsDefault || projection.Effects.Length != 4 || !Identity(projection.RegionId) ||
                !Identity(projection.BackingRegionId) || !Identity(projection.SourceRegionId) ||
                projection.RegionId != projection.BackingRegionId)
                return StepMemorySemanticReaderResult.Refuse("FG04-IDENTITY", "Memory region identity is invalid.");
            string computedImage = Convert.ToHexStringLower(SHA256.HashData(
                boundary.MemoryTargets.Single().InitialElements.Select(value => (byte)value).ToArray()));
            if (!string.Equals(computedImage, pins.ImageSha256, StringComparison.Ordinal) ||
                !string.Equals(projection.ImageSha256, pins.ImageSha256, StringComparison.Ordinal))
                return StepMemorySemanticReaderResult.Refuse("FG04-IMAGE", "Image digest does not match the admitted boundary.");
            // Reconstruct from the actual boundary, rather than trusting a caller-supplied
            // projection or matching source identifiers alone.
            var actual = ProjectStepMemoryBir(boundary, projection.SourceRegionId, projection.ProgramCounter,
                boundary.MemoryTargets.Single().InitialElements.Select(value => (byte)value).ToArray());
            if (actual.RegionId != projection.RegionId || actual.BackingRegionId != projection.BackingRegionId ||
                actual.ElementCount != projection.ElementCount || actual.ImageSha256 != projection.ImageSha256 ||
                !actual.Effects.SequenceEqual(projection.Effects))
                return StepMemorySemanticReaderResult.Refuse("FG04-ORIGIN-BINDING", "Effect projection does not match the admitted boundary.");
            Cpu8080P0SharedAddressMapping mapping;
            try { mapping = MapSharedAddress(boundary, token); }
            catch (Exception exception) when (exception is ArgumentException or InvalidDataException or InvalidOperationException or KeyNotFoundException)
            { return RefuseAddressMapping(exception); }
            if (!string.Equals(mapping.BirSha256, pins.BoundarySha256, StringComparison.Ordinal))
                return StepMemorySemanticReaderResult.Refuse("FG04-BOUNDARY", "Boundary digest does not match the admitted BIR.");
            var expectedAliases = new[] { "step.fetch-opcode", "sta.read-low", "sta.read-high", "sta.write-accumulator" };
            int previousOrder = int.MinValue;
            foreach (var (effect, ordinal) in projection.Effects.Select((value, index) => (value, index)))
            {
                token.ThrowIfCancellationRequested();
                if (effect is null || !Identity(effect.SourcePath) || !Identity(effect.SourceEffectId) ||
                    !Identity(effect.BlockId) || !Identity(effect.IndexValueId) || !Identity(effect.DataValueId) ||
                    effect.SourcePath.Contains('\0') || effect.SourceStart < 0 || effect.SourceLength <= 0 ||
                    effect.EffectOrder <= previousOrder ||
                    effect.InputVersion != "mem_v0" || (ordinal == 3 ? effect.OutputVersion != "mem_v1" : effect.OutputVersion is not null) ||
                    effect.OperationId != expectedAliases[ordinal] || !Hash(effect.SourceSha256))
                    return StepMemorySemanticReaderResult.Refuse("FG04-EFFECT", "Effect occurrence or provenance is invalid.");
                if (sources is null && (effect.SourceStart > pins.SourceText.Length - effect.SourceLength || effect.SourceSha256 != pins.SourceSha256))
                    return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE", "Effect source digest is not pinned to the source artifact.");
                previousOrder = effect.EffectOrder;
            }
            if (mapping.Mapping.LowRead != projection.Effects[1].DataValueId ||
                mapping.Mapping.HighRead != projection.Effects[2].DataValueId ||
                mapping.Mapping.Truncation != projection.Effects[3].IndexValueId)
                return StepMemorySemanticReaderResult.Refuse("FG04-SSA", "Address SSA mapping does not match the effects.");
            var originPaths = projection.Effects.Select(effect => effect.SourcePath).ToHashSet(StringComparer.Ordinal);
            var originSources = sources?.Where(source => source is not null && originPaths.Contains(source.Path)).ToArray();
            if (originSources is null || !StepMemorySourceSyntaxPins.Matches(originSources, projection.Effects, token))
                return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-PROVENANCE", "Source path and unique syntax provenance are required.");
            if (context is null || sourceProof is null || !sourceProof.Matches(context, boundary, projection))
                return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-SEMANTICS", "A same-compilation semantic source proof is required.");
            return new StepMemorySemanticReaderResult(true, null, null, projection);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentException or KeyNotFoundException or InvalidOperationException)
        {
            return StepMemorySemanticReaderResult.Refuse("FG04-REFUSED", "The typed semantic boundary was refused.");
        }
    }

    private static StepMemorySemanticReaderResult ReadSemanticStepMemory(
        ProcessOpReaderSuccess success, BehavioralFunctionBoundary boundary,
        StepMemoryBirProjection projection, StepMemorySemanticReaderPins pins,
        IdentityBoundStepMemoryContext context, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (context is null || projection is null || projection.Effects.IsDefault || projection.Effects.Length != 4 ||
            context.SourceFiles.IsDefault || context.ImmediateEvidence.Reads.Length != 2)
            return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-SEMANTICS", "Source evidence is incomplete.");
        var seen = new HashSet<(string, int, int)>();
        IPropertySymbol? indexer = null;
        if (context.Identity.MemoryId != context.ImmediateEvidence.MemoryId)
            return StepMemorySemanticReaderResult.Refuse("FG04-PROOF-IDENTITY", "Memory identity differs from the read evidence.");
        if (context.CallEvidence is null || !ReferenceEquals(context.CallEvidence.Compilation, context.ImmediateEvidence.Compilation))
            return StepMemorySemanticReaderResult.Refuse("FG04-PROOF-CALL", "Call evidence does not belong to the source compilation.");
        int ordinal = 0;
        foreach (var effect in projection.Effects)
        {
            token.ThrowIfCancellationRequested();
            if (effect is null || effect.SourceStart < 0 || effect.SourceLength <= 0 ||
                !seen.Add((effect.SourcePath, effect.SourceStart, effect.SourceLength)))
                return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-SPAN", "Source span is invalid or duplicated.");
            var matches = context.SourceFiles.Where(file => file.Path == effect.SourcePath).ToArray();
            var trees = context.ImmediateEvidence.Compilation.SyntaxTrees
                .Where(tree => tree.FilePath.Replace('\\', '/') == effect.SourcePath).ToArray();
            if (matches.Length != 1 || trees.Length != 1 || matches[0].Sha256 != effect.SourceSha256 ||
                Convert.ToHexStringLower(SHA256.HashData(matches[0].Bytes.AsSpan())) != matches[0].Sha256)
                return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-SPAN", "Source pin or span does not match.");
            var bytes = matches[0].Bytes.AsSpan();
            if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf)
                bytes = bytes[3..];
            string decoded;
            try { decoded = new System.Text.UTF8Encoding(false, true).GetString(bytes); }
            catch (System.Text.DecoderFallbackException)
            { return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-UTF8", "Source bytes are not strict UTF-8."); }
            var text = trees[0].GetText(token);
            if (!string.Equals(decoded, text.ToString(), StringComparison.Ordinal) ||
                effect.SourceLength > text.Length || effect.SourceStart > text.Length - effect.SourceLength)
                return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-SPAN", "Source text or UTF-16 span does not match.");
            if (ordinal is 1 or 2)
            {
                var expectedRead = context.ImmediateEvidence.Reads[ordinal - 1];
                if (!ReferenceEquals(expectedRead.Syntax.SyntaxTree, trees[0]) ||
                    expectedRead.Syntax.SpanStart != effect.SourceStart || expectedRead.Syntax.Span.Length != effect.SourceLength ||
                    context.ImmediateEvidence.Compilation.GetSemanticModel(trees[0]).GetOperation(expectedRead.Syntax, token)
                        is not IArrayElementReferenceOperation actualRead ||
                    actualRead.ArrayReference is not IFieldReferenceOperation backing ||
                    !SymbolEqualityComparer.Default.Equals(backing.Field, context.ImmediateEvidence.BackingField))
                    return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-READ", "Operand read does not match ordered backing evidence.");
            }
            if (ordinal == 0 || ordinal == 3)
            {
                var nodes = trees[0].GetRoot(token).DescendantNodesAndSelf()
                    .Where(node => node.SpanStart == effect.SourceStart && node.Span.Length == effect.SourceLength)
                    .ToArray();
                if (nodes.Length != 1)
                    return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-NODE", "Source operation is absent or ambiguous.");
                var operation = context.ImmediateEvidence.Compilation.GetSemanticModel(trees[0]).GetOperation(nodes[0], token);
                if (ordinal == 0 && operation is not IPropertyReferenceOperation ||
                    ordinal == 3 && operation is not ISimpleAssignmentOperation { Target: IPropertyReferenceOperation })
                    return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-OPERATION", "Fetch or store operation has an unsupported shape.");
                var property = ordinal == 0 ? ((IPropertyReferenceOperation)operation!).Property
                    : ((IPropertyReferenceOperation)((ISimpleAssignmentOperation)operation!).Target).Property;
                var receiver = ordinal == 0 ? ((IPropertyReferenceOperation)operation!).Instance
                    : ((IPropertyReferenceOperation)((ISimpleAssignmentOperation)operation!).Target).Instance;
                var expectedParameter = ordinal == 0 ? context.CallEvidence.MemoryParameter : context.CallEvidence.StaMemoryParameter;
                if (receiver is not IParameterReferenceOperation parameter ||
                    !SymbolEqualityComparer.Default.Equals(parameter.Parameter, expectedParameter))
                    return StepMemorySemanticReaderResult.Refuse("FG04-PROOF-CALL", "Memory receiver differs from the call edge.");
                if (!property.IsIndexer || property.GetMethod is null || property.SetMethod is null ||
                    !SymbolEqualityComparer.Default.Equals(property.ContainingType, context.ImmediateEvidence.BackingField.ContainingType) ||
                    (ordinal == 3 && !SymbolEqualityComparer.Default.Equals(indexer, property)))
                    return StepMemorySemanticReaderResult.Refuse("FG04-PROOF-IDENTITY", "Indexer or backing type differs from the read evidence.");
                if (ordinal == 0) indexer = property;
            }
            ordinal++;
        }
        var sourceProof = new StepMemorySourceSemanticProof(context, context.CallEvidence,
            context.ImmediateEvidence.Compilation, boundary, projection);
        return ReadSemanticStepMemoryWithProof(success, boundary, projection, pins, context, sourceProof, token);
    }

    internal static StepMemorySemanticReaderResult ReadSemanticStepMemory(
        ProcessOpReaderSuccess success, BehavioralFunctionBoundary boundary,
        StepMemoryBirProjection projection, StepMemorySemanticReaderPins pins,
        CancellationToken token = default)
        => ReadSemanticStepMemoryProcessCore(success, boundary, projection, pins, null, null, token);

    private static StepMemorySemanticReaderResult ReadSemanticStepMemoryWithProof(
        ProcessOpReaderSuccess success, BehavioralFunctionBoundary boundary,
        StepMemoryBirProjection projection, StepMemorySemanticReaderPins pins,
        IdentityBoundStepMemoryContext context, StepMemorySourceSemanticProof sourceProof,
        CancellationToken token)
        => ReadSemanticStepMemoryProcessCore(success, boundary, projection, pins, context, sourceProof, token);

    private static StepMemorySemanticReaderResult ReadSemanticStepMemoryProcessCore(
        ProcessOpReaderSuccess success, BehavioralFunctionBoundary boundary,
        StepMemoryBirProjection projection, StepMemorySemanticReaderPins pins,
        IdentityBoundStepMemoryContext? context, StepMemorySourceSemanticProof? sourceProof,
        CancellationToken token)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(success);
            token.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(pins);
            if (success.Opcode != 0x32 || success.InputMemoryVersion != "mem_v0" ||
                success.OutputMemoryVersion != "mem_v1" || success.Effects.IsDefault || success.Effects.Length != 4 ||
                success.Effects.Any(effect => effect is null) ||
                success.Effects[0].Kind != "fetch" || success.Effects[1].Kind != "read-low" ||
                success.Effects[2].Kind != "read-high" || success.Effects[3].Kind != "write-accumulator" ||
                success.Effects.Select((effect, index) => (effect, index)).Any(row => row.effect.InputVersion != "mem_v0" ||
                    (row.index == 3 ? row.effect.OutputVersion != "mem_v1" : row.effect.OutputVersion is not null)))
                return StepMemorySemanticReaderResult.Refuse("FG04-PROCESSOP", "ProcessOp reader success does not match the admitted memory contract.");
            if (string.IsNullOrEmpty(success.BoundaryIdentity) ||
                success.CanonicalBirSha256 is null ||
                !string.Equals(success.CanonicalBirSha256, pins.CanonicalBirSha256, StringComparison.Ordinal) ||
                !string.Equals(success.FrozenImageSha256, pins.ImageSha256, StringComparison.Ordinal))
                return StepMemorySemanticReaderResult.Refuse("FG04-CANONICAL-BIR", "Approved canonical BIR SHA or image pin is absent or mismatched.");
            if (projection is null || projection.Effects.IsDefault || projection.Effects.Length != 4 ||
                success.SourceEffects.IsDefault || success.SourceEffects.Length != 4)
                return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-PROVENANCE", "Prepared source effects are required.");
            string[] roles = ["fetch", "read-low", "read-high", "write-accumulator"];
            for (int i = 0; i < 4; i++)
            {
                token.ThrowIfCancellationRequested();
                var source = success.SourceEffects[i];
                var effect = projection.Effects[i];
                if (source is null || effect is null || source.Role != roles[i] ||
                    source.OperationId != effect.OperationId || source.Order != effect.EffectOrder ||
                    source.Path != effect.SourcePath || source.Start != effect.SourceStart ||
                    source.Length != effect.SourceLength || source.SourceSha256 != effect.SourceSha256)
                    return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-PROVENANCE", "Prepared source effects do not match the boundary projection.");
            }
            StepMemorySemanticReaderResult result;
            if (context is null || sourceProof is null)
                result = ReadSemanticStepMemory(boundary, projection, pins, token);
            else
                result = ReadSemanticStepMemoryCore(boundary, projection, pins, context.SourceFiles,
                    context, sourceProof, token);
            if (!result.Accepted || result.Projection is null)
                return result;
            Cpu8080P0ReaderAddressMapping joined;
            try
            {
                var address = MapSharedAddress(boundary, token);
                joined = CreateReaderAddressMapping(boundary, result.Projection, address, token);
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidDataException or InvalidOperationException or KeyNotFoundException)
            {
                return RefuseAddressMapping(exception);
            }
            if (joined.Effects.Length != 4 || joined.AddressMapping.LowRead != result.Projection.Effects[1].DataValueId ||
                joined.AddressMapping.HighRead != result.Projection.Effects[2].DataValueId ||
                joined.AddressMapping.Truncation != result.Projection.Effects[3].IndexValueId)
                return StepMemorySemanticReaderResult.Refuse("FG04-JOIN", "Reader address mapping does not match the semantic projection.");
            return result;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (exception is ArgumentException or InvalidDataException or InvalidOperationException or KeyNotFoundException)
        {
            return StepMemorySemanticReaderResult.Refuse("FG04-PROCESSOP-REFUSED", "The ProcessOp reader envelope was refused.");
        }
    }
}
