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

internal sealed record IdentityBoundStepMemoryContext(
    BehavioralFunctionBoundary Boundary, StepMemoryBirProjection Projection,
    CoreIdentityAdmission Identity, string StepExactSymbol, string StepSymbolDigest, string StepSourceDigest, string StepRawSourceSha256);

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Inspect the memory BIR of the normal, non-interrupting Step path for opcode 0x32.</summary>
    public StepMemoryBirProjection InspectStepMemoryBir(HardwareBindingSource stepSource,
        HardwareBindingSource processOpSource, HardwareBindingSource staSource, ushort programCounter,
        ReadOnlyMemory<byte> memory, CancellationToken token = default)
        => BuildIdentityBoundStepMemoryContext(stepSource, processOpSource, staSource,
            programCounter, memory, token).Projection;

    /// <summary>Builds the identity-bound boundary and projection used by Core readers.</summary>
    internal IdentityBoundStepMemoryContext BuildIdentityBoundStepMemoryContext(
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
                !string.Equals(captured.Sha256, expectedSha, StringComparison.OrdinalIgnoreCase))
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
        var pins = inputs.SourcePins();
        if (!pins.TryGetValue(stepSource.Path.Replace('\\', '/'), out string? stepRawSha))
            throw new InvalidDataException("Step captured source pin is absent.");
        var staBinding = StaSourceBinding.Bind(compilation, sta, pins, token);
        var declaration = (MethodDeclarationSyntax)process.DeclaringSyntaxReferences.Single().GetSyntax(token);
        var dispatch = compilation.GetSemanticModel(declaration.SyntaxTree)
            .GetOperation(declaration.ExpressionBody!.Expression, token);
        if (dispatch is not ISwitchExpressionOperation { Value: IPropertyReferenceOperation fetch } ||
            staBinding.Store is not ISimpleAssignmentOperation { Target: IPropertyReferenceOperation store } ||
            !SymbolEqualityComparer.Default.Equals(fetch.Property, store.Property))
            throw new InvalidDataException("Opcode fetch and STA store must use the same pinned Memory indexer.");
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

        BehavioralFunctionBoundary boundary = BuildSta(compilation, sta, pins,
            image.Select(value => (ulong)value).ToImmutableArray(), token);
        var region = boundary.MemoryTargets.Single();
        var block = boundary.Body.Blocks.Single();

        if (boundary.MemoryOperations is not [BehavioralMemoryReadOperation low,
                BehavioralMemoryReadOperation high, BehavioralMemoryWriteOperation write] ||
            region.Id != region.BackingRegionId ||
            boundary.MemoryOperations.Any(effect => effect.TargetId != region.Id || effect.BlockId != block.Id ||
                effect.InputVersion != region.CurrentVersion))
            throw new InvalidDataException("Expected two operand reads and a store consuming the same memory version.");

        var (immediateBoundary, immediateEvidence) = ImmediateReadProjection.BuildWithEvidence(
            compilation, staBinding.Immediate, pins, token,
            image.Select(value => (ulong)value).ToImmutableArray(), staBinding.Backing, staBinding.Identity);
        if (!ReferenceEquals(immediateEvidence.Compilation, compilation) ||
            immediateEvidence.MemoryId != staBinding.Identity.MemoryId ||
            !SymbolEqualityComparer.Default.Equals(immediateEvidence.BackingField, staBinding.Backing) ||
            immediateEvidence.Reads.Length != 2 || immediateBoundary.MemoryOperations.Count != 2 ||
            immediateBoundary.MemoryTargets.Single().Id != region.Id ||
            low.Origin != immediateBoundary.MemoryOperations[0].Origin ||
            high.Origin != immediateBoundary.MemoryOperations[1].Origin)
            throw new InvalidDataException("FG04-SOURCE-SEMANTICS: immediate evidence differs from the STA boundary.");

        var origin = new BehavioralMemoryOrigin(path, fetch.Syntax.SpanStart, fetch.Syntax.Span.Length, pin);
        boundary = ComposeProcessOp(boundary, process, origin);
        return new(boundary, ProjectStepMemoryBir(boundary, sourceRegion, programCounter, image), staBinding.Identity,
            stepSymbol, step.SymbolDigest, step.SourceDigest, stepRawSha);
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
        => ReadSemanticStepMemoryCore(boundary, projection, pins, null, token);

    internal static StepMemorySemanticReaderResult ReadSemanticStepMemory(
        BehavioralFunctionBoundary boundary, StepMemoryBirProjection projection,
        StepMemorySemanticReaderPins pins, IReadOnlyList<StepMemorySourceFilePin> sources,
        CancellationToken token = default)
        => ReadSemanticStepMemoryCore(boundary, projection, pins, sources, token);

    private static StepMemorySemanticReaderResult ReadSemanticStepMemoryCore(
        BehavioralFunctionBoundary boundary, StepMemoryBirProjection projection,
        StepMemorySemanticReaderPins pins, IReadOnlyList<StepMemorySourceFilePin>? sources, CancellationToken token)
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
            var mapping = MapSharedAddress(boundary, token);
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
            if (sources is null || !StepMemorySourceSyntaxPins.Matches(sources, projection.Effects, token))
                return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-PROVENANCE", "Source path and unique syntax provenance are required.");
            // Syntax pins do not carry the compilation or the independently bound
            // backing symbol needed to establish semantic identity.
            return StepMemorySemanticReaderResult.Refuse("FG04-SOURCE-SEMANTICS", "Pinned compilation and backing symbol evidence are required.");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentException or KeyNotFoundException or InvalidOperationException)
        {
            return StepMemorySemanticReaderResult.Refuse("FG04-REFUSED", "The typed semantic boundary was refused.");
        }
    }

    internal static StepMemorySemanticReaderResult ReadSemanticStepMemory(
        ProcessOpReaderSuccess success, BehavioralFunctionBoundary boundary,
        StepMemoryBirProjection projection, StepMemorySemanticReaderPins pins,
        CancellationToken token = default)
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
            var result = ReadSemanticStepMemory(boundary, projection, pins, token);
            if (!result.Accepted || result.Projection is null)
                return result;
            var address = MapSharedAddress(boundary, token);
            var joined = CreateReaderAddressMapping(boundary, result.Projection, address, token);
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
