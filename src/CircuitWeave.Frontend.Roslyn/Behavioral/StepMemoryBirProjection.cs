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

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Inspect the memory BIR of the normal, non-interrupting Step path for opcode 0x32.</summary>
    public StepMemoryBirProjection InspectStepMemoryBir(HardwareBindingSource stepSource,
        HardwareBindingSource processOpSource, HardwareBindingSource staSource, ushort programCounter,
        ReadOnlyMemory<byte> memory, CancellationToken token = default)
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
        IMethodSymbol process = Resolve(processOpSource);
        IMethodSymbol sta = Resolve(staSource);
        StepSourceBinding.Bind(compilation, Resolve(stepSource), process, sta, token);
        var pins = inputs.SourcePins();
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
        var pc = block.Instructions.Single(instruction => instruction.ArgumentOrdinal == 0).Result;
        if (boundary.MemoryOperations is not [BehavioralMemoryReadOperation low,
                BehavioralMemoryReadOperation high, BehavioralMemoryWriteOperation write] ||
            region.Id != region.BackingRegionId ||
            boundary.MemoryOperations.Any(effect => effect.TargetId != region.Id || effect.BlockId != block.Id ||
                effect.InputVersion != region.CurrentVersion))
            throw new InvalidDataException("Expected two operand reads and a store consuming the same memory version.");

        // PC is event zero in STA. Insert fetch after PC and shift the STA effects once.
        var opcode = new BehavioralMemoryReadOperation(1, block.Id, region.Id, pc,
            region.CurrentVersion, "step.opcode")
        { Origin = new(path, fetch.Syntax.SpanStart, fetch.Syntax.Span.Length, pin.ToLowerInvariant()) };
        var versions = boundary.MemoryVersionIdentities.ToDictionary(row => (row.TargetId, row.Version), row => row.SourceVersionId);
        if (versions[(region.Id, region.CurrentVersion)] != "mem_v0" ||
            versions[(region.Id, write.OutputVersion)] != "mem_v1")
            throw new InvalidDataException("Expected memory versions mem_v0 and mem_v1 at the STA boundary.");

        var commit = boundary.StateCommits.Single();
        var next = commit.Write.Incoming.Single();
        var shifted = next with { EffectOrder = next.EffectOrder + 1 };
        boundary = boundary with
        {
            Body = boundary.Body with { Blocks = [block with
            {
                Instructions = block.Instructions.Select(i => i with { EffectOrder = i.EffectOrder + 1 }).ToImmutableArray()
            }] },
            StateCommits = [commit with
            {
                Reads = commit.Reads.Select(r => r.EffectOrder == 0 ? r : r with { EffectOrder = r.EffectOrder + 1 }).ToImmutableArray(),
                Write = commit.Write with { Incoming = [shifted] }
            }],
            Selectors = boundary.Selectors.Select(s => s == next ? shifted : s).ToImmutableArray(),
            MemoryOperations = [opcode, low with { Order = low.Order + 1 }, high with { Order = high.Order + 1 },
                write with { Order = write.Order + 1 }]
        };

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
            Convert.ToHexStringLower(SHA256.HashData(image)), programCounter,
            [
                Project("step.fetch-opcode", boundary.MemoryOperations[0]),
                Project("sta.read-low", boundary.MemoryOperations[1]),
                Project("sta.read-high", boundary.MemoryOperations[2]),
                Project("sta.write-accumulator", boundary.MemoryOperations[3])
            ]);
    }
}
