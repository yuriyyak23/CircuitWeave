using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Linear access order and versions for a straight-line method.</summary>
public sealed record SourceMemoryAccessReportV1(string? SymbolDigest,
    IReadOnlyList<HwMemoryAccessV1> Accesses, HwMemoryRegionAnalysisV1 Analysis);

/// <summary>Branch-sensitive access order and memory versions for one byte-array parameter.</summary>
public sealed record SourceMemorySsaReportV1(string? SymbolDigest,
    int? ParameterOrdinal, string? ParameterSymbol, string? RegionId,
    string BoundsBasis, IReadOnlyList<HwMemoryEffectBlockV1> Blocks, HwMemorySsaAnalysisV1 Analysis);

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Bind the source access graph to a declared RAM geometry before structural inspection.</summary>
    public HwBoundedRamPreflightResultV1 InspectBoundedRam(HardwareBindingSource source,
        int parameterOrdinal, HwDesign design, HwSequentialIntentV1 sequential, HwBoundedRamIntentV1 intent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(intent);
        ArgumentNullException.ThrowIfNull(sequential);
        ArgumentNullException.ThrowIfNull(source);
        if (intent.InitialBytes.Length is < 2 or > 4096 ||
            string.IsNullOrWhiteSpace(intent.MemoryNodeId) ||
            !string.Equals(source.SourceDigest, sequential.GoldenSourceSha256, StringComparison.OrdinalIgnoreCase) ||
            source.SourceDigest is not { Length: 64 })
            return new(HwBoundedRamPreflightStatus.Refused, 0, 0, 0, 0, 0, 0, [], null,
                [new("CW-RAM-010", HwDiagnosticSeverity.Error, "Missing source pin or bounded initial RAM image.")]);
        HwMemoryRegionV1 region = new HwMemoryRegionV1(intent.MemoryNodeId, (ulong)intent.InitialBytes.Length);
        SourceMemorySsaReportV1 report = AnalyzeMemorySsa(source, parameterOrdinal, region,
            new(region.Id + ".whole", region.Id, 0, region.Extent), cancellationToken);
        if (!report.Analysis.Accepted || report.SymbolDigest is null || report.ParameterSymbol is null)
            return new(HwBoundedRamPreflightStatus.Refused, 0, 0, 0, 0, 0, 0, [], null,
                report.Analysis.Diagnostics);
        return new HwBoundedRamProfilePreflightV1().Inspect(design, sequential, intent,
            new(region.Id, report.SymbolDigest, parameterOrdinal, report.ParameterSymbol,
                report.Analysis, report.Blocks), cancellationToken);
    }

    public SourceMemoryAccessReportV1 AnalyzeMemoryAccesses(HardwareBindingSource source,
        int parameterOrdinal, HwMemoryRegionV1 region, HwMemoryViewV1 view,
        CancellationToken cancellationToken = default)
    {
        SourceMemorySsaReportV1 report = AnalyzeMemorySsa(source, parameterOrdinal, region, view, cancellationToken);
        if (!report.Analysis.Accepted)
            return new(report.SymbolDigest, [], new([], report.Analysis.Diagnostics));
        if (report.Blocks is not [var block])
            return new(report.SymbolDigest, [], new([], [new("HWMEM0002", HwDiagnosticSeverity.Error,
                "A linear report cannot represent branch order. Use AnalyzeMemorySsa for CFGs.")]));
        return new(report.SymbolDigest, block.Accesses,
            HwMemoryRegionAnalyzerV1.AnalyzeOrderedAccesses(region, [view], block.Accesses));
    }

    /// <summary>
    /// Extracts bounded byte accesses and loop-carried memory versions from one pinned CFG.
    /// It reports memory versions and join phis while leaving hardware admission closed.
    /// </summary>
    public SourceMemorySsaReportV1 AnalyzeMemorySsa(HardwareBindingSource source,
        int parameterOrdinal, HwMemoryRegionV1 region, HwMemoryViewV1 view,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(view);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(region.Id) || string.IsNullOrWhiteSpace(view.Id) ||
            !StringComparer.Ordinal.Equals(view.RegionId, region.Id) || view.Offset != 0 ||
            view.Extent != region.Extent)
            return Refuse("Source analysis requires a whole-region view with matching explicit identities and extent.");

        try
        {
            RoslynProjectCompilationNode? owner = inputs.CompileSourceNodes(cancellationToken).SingleOrDefault(node =>
                node.Compilation.AssemblyName == source.Assembly && node.PinnedTrees.ContainsKey(source.Path));
            if (owner is null || owner.Compilation.GetDiagnostics(cancellationToken)
                .Any(d => d.Severity == DiagnosticSeverity.Error))
                return Refuse("Memory analysis requires one compilable pinned owner.");
            ExactRoslynMethodResolution exact = new RoslynHardwareSymbolResolver().ResolveWithEvidence(owner.Compilation, source);
            var validatedTrees = new HashSet<SyntaxTree>();
            var paths = new HashSet<string>(StringComparer.Ordinal);
            bool PinSource(SyntaxTree tree)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (validatedTrees.Contains(tree)) return true;
                string path = tree.FilePath.Replace('\\', '/');
                if (!owner.Compilation.ContainsSyntaxTree(tree) ||
                    !owner.PinnedTrees.TryGetValue(path, out string? pin) ||
                    !StringComparer.Ordinal.Equals(RoslynHardwareSymbolFingerprint.ComputeSourceDigest(tree), pin) ||
                    !paths.Add(path)) return false;
                validatedTrees.Add(tree);
                return true;
            }
            return AnalyzeResolvedMemory(exact, owner.Compilation, parameterOrdinal, region, view, cancellationToken,
                out _, admittedMemoryParameters: null, pinStandaloneHelperSource: PinSource);
        }
        catch (Exception exception) when (exception is RoslynHardwareResolutionException or
            Behavioral.BehavioralExpressionRefusalException or BoundedRoslynCandidateException or ArgumentException or
            InvalidOperationException or InvalidDataException or
            BadImageFormatException or OverflowException)
        {
            return Refuse(exception.Message);
        }

        static SourceMemorySsaReportV1 Refuse(string message) => RefuseMemory(message);
    }

    private static bool TryWrappedUshortAddress(IOperation operation, ulong extent,
        out ulong offset, out ulong length)
    {
        offset = 0;
        length = 0;
        // Array indices and int helper arguments can widen the wrapped address.
        // Strip only the built-in widening so the inner checked flag stays visible.
        if (operation is IConversionOperation
            {
                IsImplicit: true, OperatorMethod: null, Conversion: { Exists: true, IsNumeric: true, IsUserDefined: false },
                Type.SpecialType: SpecialType.System_Int32,
                Operand.Type.SpecialType: SpecialType.System_UInt16
            } widening)
            operation = widening.Operand;
        if (extent != ushort.MaxValue + 1UL || operation is not IConversionOperation
            {
                IsChecked: false,
                Conversion: { Exists: true, IsNumeric: true, IsUserDefined: false },
                Type.SpecialType: SpecialType.System_UInt16
            }) return false;
        if (operation.ConstantValue is { HasValue: true, Value: ushort constant })
        {
            offset = constant;
            length = 1;
            return true;
        }
        length = extent;
        return true;
    }

    private static bool TryInductionExtent(Compilation compilation, BasicBlock[] blocks, ILocalReferenceOperation address,
        CancellationToken token, out (int Lower, int End) bounds, IOperation? update = null,
        ILocalSymbol? primary = null)
    {
        bounds = default;
        ILocalSymbol local = primary ?? address.Local;
        if (local.Type.SpecialType != SpecialType.System_Int32 || local.RefKind != RefKind.None)
            return false;
        static IEnumerable<IOperation> Walk(IOperation op)
        {
            yield return op;
            foreach (IOperation child in op.ChildOperations)
                foreach (IOperation nested in Walk(child)) yield return nested;
        }
        (BasicBlock From, ControlFlowBranch Edge)[] edges = blocks.SelectMany(b => new[] { b.FallThroughSuccessor, b.ConditionalSuccessor }
            .Where(e => e?.Destination is { } d && d.Ordinal <= b.Ordinal)
            .Select(e => (From: b, Edge: e!)))
            .Where(e => Behavioral.TransactionFsmBir.LoopComparison(e.Edge.Destination)
                is { Counter: ILocalReferenceOperation induction } &&
                SymbolEqualityComparer.Default.Equals(induction.Local, local)).ToArray();
        if (edges.Length == 0 || edges.Any(e => e.Edge.Semantics != ControlFlowBranchSemantics.Regular ||
            e.Edge.Destination != edges[0].Edge.Destination ||
            new[] { e.From.FallThroughSuccessor, e.From.ConditionalSuccessor }
                .Count(s => s?.Destination == e.Edge.Destination) != 1) ||
            edges[0].Edge.Destination is not { } header ||
            Behavioral.TransactionFsmBir.LoopComparison(header) is not { Counter: ILocalReferenceOperation counter } roles ||
            !SymbolEqualityComparer.Default.Equals(counter.Local, local)) return false;
        ControlFlowBranch[] pre = header.Predecessors.Where(p => !edges.Any(e => e.From == p.Source)).ToArray();
        if (pre is not [var predecessor] || predecessor.Source.Kind != BasicBlockKind.Block ||
            header.Predecessors.Length != edges.Length + 1) return false;
        bool Same(IOperation op) => op is ILocalReferenceOperation r &&
            SymbolEqualityComparer.Default.Equals(r.Local, local);
        foreach (IOperation? reference in blocks.SelectMany(b => b.Operations.SelectMany(Walk)
            .Concat(b.BranchValue is { } branch ? Walk(branch) : [])).Where(Same))
        {
            token.ThrowIfCancellationRequested();
            if (reference is ILocalReferenceOperation localReference &&
                TransactionFsmBir.EscapesLocal(localReference)) return false;
        }
        (BasicBlock Block, IOperation Op)[] writes = blocks.SelectMany(b => b.Operations.SelectMany(Walk).Where(op =>
            op is IAssignmentOperation a && Same(a.Target) ||
            op is IIncrementOrDecrementOperation inc && Same(inc.Target) ||
            op is IVariableDeclaratorOperation decl && SymbolEqualityComparer.Default.Equals(decl.Symbol, local))
            .Select(op => (Block: b, Op: op))).ToArray();
        int Initial(IOperation op) => op switch
        {
            IVariableDeclaratorOperation d when d.Initializer?.Value.ConstantValue is { HasValue: true, Value: int n } => n,
            ISimpleAssignmentOperation a when a.Value.ConstantValue is { HasValue: true, Value: int n } => n,
            _ => -1
        };
        (BasicBlock Block, IOperation Op)[] init = writes.Where(w => w.Block == predecessor.Source && Initial(w.Op) >= 0).ToArray();
        (BasicBlock Block, IOperation Op)[][] steps = edges.Select(edge => writes.Where(w => w.Block == edge.From &&
            Behavioral.TransactionFsmBir.SignedStride(w.Op, local) != 0 &&
            w.Op.Parent is IExpressionStatementOperation).ToArray()).ToArray();
        if (init is not [var initial] || steps.Any(row => row.Length != 1) ||
            writes.Length != 1 + edges.Length ||
            steps.Select(row => Behavioral.TransactionFsmBir.SignedStride(row[0].Op, local)).Distinct().Count() != 1)
            return false;
        (BasicBlock Block, IOperation Op) step = steps[0][0];
        if (update is not null && !steps.Any(row => update.Syntax.SyntaxTree == row[0].Op.Syntax.SyntaxTree &&
            update.Syntax.Span == row[0].Op.Syntax.Span)) return false;
        BasicBlock? addressBlock = blocks.FirstOrDefault(b => b.Operations.SelectMany(Walk)
            .Concat(b.BranchValue is { } branch ? Walk(branch) : []).Any(op =>
                op.Syntax.SyntaxTree == address.Syntax.SyntaxTree && op.Syntax.Span == address.Syntax.Span));
        if (addressBlock is null) return false;
        // Roslyn may coalesce the body and the latch. A standalone update
        // is itself being checked here, or the address must precede it.
        (BasicBlock Block, IOperation Op)[] sameBlockStep = steps.Select(row => row[0]).Where(row => row.Block == addressBlock).ToArray();
        if (sameBlockStep is [var blockStep] && update is null &&
            !addressBlock.Operations.TakeWhile(op => !ReferenceEquals(op, blockStep.Op.Parent))
                .SelectMany(Walk).Any(op => ReferenceEquals(op, address))) return false;
        // The compared counter can equal the exclusive bound on the final
        // header visit. Prove the access is reachable only after the continuing
        // edge and before the latch, even through branches or early exits.
        if (header.BranchValue is not { } predicate ||
            Behavioral.TransactionFsmBir.Comparison(predicate) is null) return false;
        // Determine the comparison's true destination using Roslyn's condition polarity.
        ControlFlowBranch? trueEdge = header.ConditionKind == ControlFlowConditionKind.WhenTrue
            ? header.ConditionalSuccessor : header.FallThroughSuccessor;
        if (trueEdge?.Destination is not { } trueBlock ||
            trueBlock.Ordinal <= header.Ordinal || addressBlock.Ordinal <= header.Ordinal ||
            addressBlock.Ordinal > edges.Max(e => e.From.Ordinal)) return false;
        HashSet<BasicBlock> reachable = new HashSet<BasicBlock>();
        Stack<BasicBlock> pending = new Stack<BasicBlock>();
        pending.Push(blocks[0]);
        // The forward exit of a conditional latch sees the updated counter.
        // Its old in-body range becomes valid again only after the next test.
        foreach ((BasicBlock From, ControlFlowBranch Edge) edge in edges)
            foreach (ControlFlowBranch? successor in new[] { edge.From.FallThroughSuccessor, edge.From.ConditionalSuccessor })
                if (successor?.Destination is { Kind: BasicBlockKind.Block } exit && exit != header)
                    pending.Push(exit);
        while (pending.TryPop(out BasicBlock? current))
        {
            token.ThrowIfCancellationRequested();
            if (!reachable.Add(current)) continue;
            if (current == addressBlock) return false;
            foreach (ControlFlowBranch? successor in new[] { current.FallThroughSuccessor, current.ConditionalSuccessor })
            {
                if (successor is null || current == header && successor == trueEdge) continue;
                if (successor.Destination is { Kind: BasicBlockKind.Block } destination)
                    pending.Push(destination);
            }
        }
        // Every path to the latch must first pass the header's true edge;
        // addresses in the header or after the latch cannot use the range.
        int stride = Behavioral.TransactionFsmBir.SignedStride(step.Op, local);
        if ((stride < 0) != roles.Descending) return false;
        int limit = Behavioral.TransactionFsmBir.SourceLimit(blocks, header, token);
        if (limit < 0) return false;
        RamInductionRange range = RamInductionRange.FromComparison(Initial(initial.Op), stride, limit, roles.Inclusive);
        int trips = range.Trips(blocks.Length);
        if (trips == 0) return false;
        int last = checked(range.Start + (trips - 1) * stride);
        bounds = (Math.Min(range.Start, last), checked(Math.Max(range.Start, last) + 1));
        return true;
    }

    private sealed class SecondaryInductionBudget { internal int Remaining = 256; }

    private static bool TrySecondaryInductionExtent(Compilation compilation, BasicBlock[] blocks,
        ILocalReferenceOperation address, CancellationToken token, out (int Lower, int End) bounds,
        out long signedStride, out int firstAddress, out int tailFirstAddress, out int tailSecondAddress, out int tailThirdAddress,
        out int tailLastAddress, out int exceptionalPrefix, HashSet<ILocalSymbol> chain, int depth,
        SecondaryInductionBudget? budget = null)
    {
        bounds = default;
        signedStride = 0;
        firstAddress = tailFirstAddress = tailSecondAddress = tailThirdAddress = tailLastAddress = 0;
        exceptionalPrefix = 0;
        ILocalSymbol secondary = address.Local;
        budget ??= new SecondaryInductionBudget();
        if (--budget.Remaining < 0 || depth >= 8 || !chain.Add(secondary) || secondary.Type.SpecialType != SpecialType.System_Int32 ||
            secondary.RefKind != RefKind.None)
            return false;

        static IEnumerable<IOperation> Walk(IOperation operation)
        {
            yield return operation;
            foreach (IOperation child in operation.ChildOperations)
                foreach (IOperation nested in Walk(child)) yield return nested;
        }

        bool IsSecondary(IOperation operation) => operation is ILocalReferenceOperation reference &&
            SymbolEqualityComparer.Default.Equals(reference.Local, secondary);
        foreach (BasicBlock block in blocks)
        {
            token.ThrowIfCancellationRequested();
            IEnumerable<IOperation> operations = block.Operations.SelectMany(Walk)
                .Concat(block.BranchValue is { } branch ? Walk(branch) : []);
            if (operations.OfType<ILocalReferenceOperation>().Any(reference =>
                IsSecondary(reference) && Behavioral.TransactionFsmBir.EscapesLocal(reference))) return false;
        }

        var backEdges = blocks.SelectMany(block => new[] { block.FallThroughSuccessor, block.ConditionalSuccessor })
            .Where(edge => edge?.Destination is { } destination && destination.Ordinal <= edge.Source.Ordinal)
            .ToArray();
        if (backEdges.Length == 0 || backEdges[0]?.Destination is not { } header ||
            backEdges.Any(edge => edge is null || edge.Destination != header ||
                edge.Semantics != ControlFlowBranchSemantics.Regular || edge.Source == header ||
                edge.Source.ConditionKind != ControlFlowConditionKind.None ||
                edge.Source.FallThroughSuccessor?.Destination != header ||
                edge.Source.ConditionalSuccessor?.Destination is not null)) return false;

        token.ThrowIfCancellationRequested();
        if (Behavioral.TransactionFsmBir.LoopComparison(header) is not
            { Counter: ILocalReferenceOperation primary } ||
            SymbolEqualityComparer.Default.Equals(primary.Local, secondary)) return false;
        ControlFlowBranch[] back = header.Predecessors.Where(edge => edge.Source.Ordinal >= header.Ordinal).ToArray();
        ControlFlowBranch[] pre = header.Predecessors.Where(edge => edge.Source.Ordinal < header.Ordinal).ToArray();
        if (back.Length != backEdges.Length || pre is not [var predecessor] ||
            !TryInductionExtent(compilation, blocks, address, token, out var primaryBounds,
                primary: primary.Local)) return false;

        ControlFlowBranch? continuing = header.ConditionKind == ControlFlowConditionKind.WhenTrue
            ? header.ConditionalSuccessor : header.FallThroughSuccessor;
        ControlFlowBranch? exiting = header.ConditionKind == ControlFlowConditionKind.WhenTrue
            ? header.FallThroughSuccessor : header.ConditionalSuccessor;
        if (continuing?.Destination is not { } body || exiting?.Destination is not { } exit ||
            body == exit) return false;
        // Walk only the continuing region, stopping at the header and the exit.
        // The primary proof separately excludes paths to the use that bypass
        // the continuing edge, including paths after a latch.
        HashSet<BasicBlock> path = [header, exit, predecessor.Source];
        HashSet<BasicBlock> loopBody = new();
        Stack<BasicBlock> pending = new();
        pending.Push(body);
        while (pending.TryPop(out BasicBlock? current))
        {
            token.ThrowIfCancellationRequested();
            if (path.Contains(current) || !loopBody.Add(current)) continue;
            foreach (ControlFlowBranch? edge in new[] { current.FallThroughSuccessor, current.ConditionalSuccessor })
                if (edge?.Destination is { Kind: BasicBlockKind.Block } destination)
                    pending.Push(destination);
        }
        if (back.Any(edge => !loopBody.Contains(edge.Source))) return false;

        var writes = blocks.SelectMany(block => block.Operations.SelectMany(Walk)
            .Concat(block.BranchValue is { } branch ? Walk(branch) : [])
            .Where(operation => operation is IAssignmentOperation assignment && IsSecondary(assignment.Target) ||
                operation is IIncrementOrDecrementOperation increment && IsSecondary(increment.Target) ||
                operation is IVariableDeclaratorOperation declaration &&
                    SymbolEqualityComparer.Default.Equals(declaration.Symbol, secondary))
            .Select(operation => (Block: block, Operation: operation))).ToArray();
        if (writes.Length != 1 + back.Length) return false;
        var initial = writes.Where(write => write.Block == predecessor.Source).ToArray();
        if (initial is not [var init]) return false;
        int? start = init.Operation switch
        {
            IVariableDeclaratorOperation { Initializer.Value: { ConstantValue: { HasValue: true, Value: int n } } } => n,
            ISimpleAssignmentOperation { IsRef: false, Value.ConstantValue: { HasValue: true, Value: int n } } => n,
            _ => null
        };
        bool SupportedUpdate(IOperation operation) => operation switch
        {
            ICompoundAssignmentOperation compound => Behavioral.TransactionBoundaryProjector.LocalUpdate(compound)
                is Behavioral.BehavioralOpcode.Add or Behavioral.BehavioralOpcode.Subtract,
            ISimpleAssignmentOperation { IsRef: false, Value: IBinaryOperation
                { IsChecked: false, IsLifted: false, OperatorMethod: null,
                  OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract } } => true,
            _ => false
        };
        if (start is not int first) return false;
        int stride = 0;
        const int maxTransformSteps = 8;
        (List<ILocalSymbol> Sources, List<InductionTransformStep> Steps)? transform = null;
        bool self = false;
        (List<ILocalSymbol> Sources, List<InductionTransformStep> Steps)? DependentTransform(IOperation operation)
        {
            if (operation is not ISimpleAssignmentOperation { IsRef: false, Value: var value }) return null;
            List<ILocalSymbol> sources = [];
            List<InductionTransformStep> steps = [];
            int remaining = maxTransformSteps;
            if (!Read(value) || sources.Count == 0) return null;
            return (sources, steps);

            bool Read(IOperation expression)
            {
                token.ThrowIfCancellationRequested();
                expression = OwnedConstantLookup.Unwrap(expression);
                if (expression.Type?.SpecialType != SpecialType.System_Int32) return false;
                if (expression.ConstantValue is { HasValue: true, Value: int literal })
                {
                    steps.Add(new(BinaryOperatorKind.None, Constant: literal));
                    return true;
                }
                if (expression is ILocalReferenceOperation { Local.RefKind: RefKind.None } reference)
                {
                    if (SymbolEqualityComparer.Default.Equals(reference.Local, secondary)) return false;
                    int slot = sources.FindIndex(source => SymbolEqualityComparer.Default.Equals(source, reference.Local));
                    if (slot < 0)
                    {
                        if (sources.Count == 4) return false;
                        slot = sources.Count;
                        sources.Add(reference.Local);
                    }
                    steps.Add(new(BinaryOperatorKind.None, Dependency: slot));
                    return true;
                }
                if (expression is IUnaryOperation { IsLifted: false, OperatorMethod: null,
                    OperatorKind: UnaryOperatorKind.Minus or UnaryOperatorKind.BitwiseNegation } unary)
                {
                    if (unary.IsChecked && (unary.OperatorKind != UnaryOperatorKind.Minus ||
                        !RoslynScalarOperationFacts.IsSafeCheckedNegation(unary))) return false;
                    if (--remaining < 0) return false;
                    steps.Add(new(BinaryOperatorKind.None, Constant: unary.OperatorKind == UnaryOperatorKind.Minus ? 0 : -1));
                    if (!Read(unary.Operand)) return false;
                    steps.Add(new(BinaryOperatorKind.Subtract));
                    return true;
                }
                if (--remaining < 0 || expression is not IBinaryOperation
                    { IsChecked: false, IsLifted: false, OperatorMethod: null,
                      OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply } binary)
                    return false;
                IOperation left = binary.LeftOperand, right = binary.RightOperand;
                bool leftConstant = left.ConstantValue is { HasValue: true, Value: int };
                bool rightConstant = right.ConstantValue is { HasValue: true, Value: int };
                if (binary.OperatorKind == BinaryOperatorKind.Multiply &&
                    (leftConstant == rightConstant || (leftConstant ? left : right).ConstantValue.Value is 0)) return false;
                if (leftConstant && (binary.OperatorKind is BinaryOperatorKind.Add or BinaryOperatorKind.Multiply))
                    (left, right) = (right, left);
                if (!Read(left) || !Read(right)) return false;
                steps.Add(new(binary.OperatorKind));
                return true;
            }
        }
        foreach (ControlFlowBranch latch in back)
        {
            var updates = writes.Where(write => write.Block == latch.Source).ToArray();
            if (updates is not [var update] || update.Operation.Parent is not IExpressionStatementOperation) return false;
            int currentStride = Behavioral.TransactionFsmBir.SignedStride(update.Operation, secondary);
            if (SupportedUpdate(update.Operation) && currentStride != 0)
            {
                if (transform is not null || self && currentStride != stride) return false;
                self = true;
                stride = currentStride;
            }
            else
            {
                var currentTransform = DependentTransform(update.Operation);
                if (self || currentTransform is not { } current ||
                    (transform is { } prior &&
                        (!prior.Sources.SequenceEqual(current.Sources, SymbolEqualityComparer.Default) ||
                         !prior.Steps.SequenceEqual(current.Steps)))) return false;
                // Every operand reads its old header value on every latch.
                IOperation[] latchOperations = latch.Source.Operations.ToArray();
                int secondaryIndex = Array.FindIndex(latchOperations, op => ReferenceEquals(op, update.Operation.Parent));
                if (secondaryIndex < 0) return false;
                foreach (ILocalSymbol dependency in current.Sources)
                {
                    var dependencyUpdates = latchOperations.SelectMany(Walk)
                        .Concat(latch.Source.BranchValue is { } branch ? Walk(branch) : [])
                        .Where(operation => Behavioral.TransactionFsmBir.StepTarget(operation) is { } target &&
                            SymbolEqualityComparer.Default.Equals(target.Local, dependency)).ToArray();
                    if (dependencyUpdates is not [var dependencyUpdate] ||
                        dependencyUpdate.Parent is not IExpressionStatementOperation ||
                        Array.FindIndex(latchOperations, op => ReferenceEquals(op, dependencyUpdate.Parent)) <= secondaryIndex)
                        return false;
                }
                transform = currentTransform;
            }
        }

        BasicBlock? addressBlock = blocks.FirstOrDefault(block => block.Operations.SelectMany(Walk)
            .Concat(block.BranchValue is { } branch ? Walk(branch) : []).Any(operation =>
                operation.Syntax.SyntaxTree == address.Syntax.SyntaxTree && operation.Syntax.Span == address.Syntax.Span));
        if (addressBlock is null || !loopBody.Contains(addressBlock)) return false;
        foreach (var update in writes.Where(write => write.Block == addressBlock && write.Block != predecessor.Source))
            if (!addressBlock.Operations.TakeWhile(operation => !ReferenceEquals(operation, update.Operation.Parent))
                    .SelectMany(Walk).Any(operation => operation.Syntax.SyntaxTree == address.Syntax.SyntaxTree &&
                        operation.Syntax.Span == address.Syntax.Span)) return false;

        var primarySteps = blocks.SelectMany(block => block.Operations.SelectMany(Walk))
            .Where(operation => Behavioral.TransactionFsmBir.SignedStride(operation, primary.Local) != 0).ToArray();
        if (primarySteps.Length != back.Length) return false;
        IOperation primaryStep = primarySteps[0];
        int signedPrimaryStride = Behavioral.TransactionFsmBir.SignedStride(primaryStep, primary.Local);
        long primaryStride = Math.Abs((long)signedPrimaryStride);
        long trips = ((long)primaryBounds.End - 1 - primaryBounds.Lower) / primaryStride + 1;
        if (transform is { } mapping)
        {
            Span<long> firstInputs = stackalloc long[4];
            Span<long> secondInputs = stackalloc long[4];
            Span<long> thirdInputs = stackalloc long[4];
            Span<long> penultimateInputs = stackalloc long[4];
            Span<long> lastInputs = stackalloc long[4];
            Span<long> slopes = stackalloc long[4];
            int sourceExceptionalPrefix = 0;
            for (int slot = 0; slot < mapping.Sources.Count; slot++)
            {
                ILocalSymbol source = mapping.Sources[slot];
                long sourceStride = signedPrimaryStride;
                long sourceFirst = sourceStride > 0 ? primaryBounds.Lower : (long)primaryBounds.End - 1;
                long sourceSecond = trips > 1 ? sourceFirst + sourceStride : sourceFirst;
                long sourceThird = trips > 2 ? sourceFirst + 2 * sourceStride : sourceSecond;
                long sourceLast = sourceFirst + (trips - 1) * sourceStride;
                long sourcePenultimate = trips > 1 ? sourceLast - sourceStride : sourceFirst;
                int sourcePrefix = 0;
                if (!SymbolEqualityComparer.Default.Equals(source, primary.Local))
                {
                    ILocalReferenceOperation? reference = writes.Where(write => write.Block != predecessor.Source)
                        .SelectMany(write => Walk(write.Operation)).OfType<ILocalReferenceOperation>()
                        .FirstOrDefault(candidate => SymbolEqualityComparer.Default.Equals(candidate.Local, source));
                    if (reference is null || !TrySecondaryInductionExtent(compilation, blocks, reference,
                        token, out _, out sourceStride, out int sourceFirstAddress,
                        out int sourceSecondAddress, out int sourceThirdAddress, out _,
                        out int sourceLastAddress, out sourcePrefix,
                        new HashSet<ILocalSymbol>(chain, SymbolEqualityComparer.Default), depth + 1, budget) || sourcePrefix > 2)
                        return false;
                    sourceFirst = sourceFirstAddress;
                    sourceSecond = sourceSecondAddress;
                    sourceThird = sourceThirdAddress;
                    sourceLast = sourceLastAddress;
                    sourcePenultimate = trips switch
                    {
                        <= 1 => sourceFirst,
                        2 => sourceFirst,
                        3 => sourceSecond,
                        4 => sourceThird,
                        _ => sourceLast - sourceStride
                    };
                }
                sourceExceptionalPrefix = Math.Max(sourceExceptionalPrefix, sourcePrefix);
                firstInputs[slot] = sourceFirst;
                secondInputs[slot] = sourceSecond;
                thirdInputs[slot] = sourceThird;
                penultimateInputs[slot] = sourcePenultimate;
                lastInputs[slot] = sourceLast;
                slopes[slot] = sourceStride;
            }

            // After the source prefix, every intermediate is affine. Check the
            // prefix and the actual tail endpoints, including the final latch.
            if (!TryEvaluateInductionTransform(mapping.Steps, firstInputs, false, out long firstUpdate) ||
                !TryEvaluateInductionTransform(mapping.Steps, secondInputs, false, out long secondUpdate) ||
                !TryEvaluateInductionTransform(mapping.Steps, thirdInputs, false, out long thirdUpdate) ||
                !TryEvaluateInductionTransform(mapping.Steps, penultimateInputs, false, out long penultimateUpdate) ||
                !TryEvaluateInductionTransform(mapping.Steps, lastInputs, false, out _) ||
                !TryEvaluateInductionTransform(mapping.Steps, slopes, true, out long mappedStride)) return false;

            long tailFirstMapped = trips > 1 ? firstUpdate : first;
            long tailSecondMapped = trips > 2 ? secondUpdate : tailFirstMapped;
            long tailThirdMapped = trips > 3 ? thirdUpdate : tailSecondMapped;
            long tailLastMapped = trips > 1 ? penultimateUpdate : first;
            long low = Math.Min(Math.Min(first, tailFirstMapped), Math.Min(tailSecondMapped, Math.Min(tailThirdMapped, tailLastMapped)));
            long high = Math.Max(Math.Max(first, tailFirstMapped), Math.Max(tailSecondMapped, Math.Max(tailThirdMapped, tailLastMapped)));
            if (high == int.MaxValue) return false;
            firstAddress = first;
            tailFirstAddress = (int)tailFirstMapped;
            tailSecondAddress = (int)tailSecondMapped;
            tailThirdAddress = (int)tailThirdMapped;
            tailLastAddress = (int)tailLastMapped;
            exceptionalPrefix = trips <= 1 ? 0 : sourceExceptionalPrefix != 0 ?
                (int)Math.Min(trips - 1, sourceExceptionalPrefix + 1) :
                first == (Int128)firstUpdate - mappedStride ? 0 : 1;
            bounds = ((int)low, (int)high + 1);
            signedStride = mappedStride;
            return true;
        }
        long last = first + (trips - 1L) * stride;
        long next = first + (long)trips * stride;
        if (last < int.MinValue || last >= int.MaxValue || next < int.MinValue || next > int.MaxValue ||
            first == int.MaxValue) return false;
        bounds = (Math.Min(first, (int)last), checked(Math.Max(first, (int)last) + 1));
        signedStride = stride;
        firstAddress = first;
        tailFirstAddress = trips > 1 ? checked(first + stride) : first;
        tailSecondAddress = trips > 2 ? checked((int)(first + 2L * stride)) : tailFirstAddress;
        tailThirdAddress = trips > 3 ? checked((int)(first + 3L * stride)) : tailSecondAddress;
        tailLastAddress = trips > 1 ? checked((int)(first + (trips - 1L) * stride)) : first;
        return true;
    }

    private readonly record struct InductionTransformStep(
        BinaryOperatorKind Operator, int? Constant = null, int? Dependency = null);

    private static bool TryEvaluateInductionTransform(List<InductionTransformStep> steps,
        ReadOnlySpan<long> inputs, bool slope, out long result)
    {
        result = 0;
        Span<(Int128 Value, int Literal)> stack = stackalloc (Int128, int)[9];
        int count = 0;
        foreach (var step in steps)
        {
            if (step.Dependency is int slot)
            {
                stack[count++] = (inputs[slot], 0);
                continue;
            }
            if (step.Constant is int literal)
            {
                stack[count++] = (slope ? 0 : literal, literal);
                continue;
            }
            var right = stack[--count];
            var left = stack[--count];
            Int128 value = step.Operator switch
            {
                BinaryOperatorKind.Add => left.Value + right.Value,
                BinaryOperatorKind.Subtract => left.Value - right.Value,
                _ when !slope => left.Value * right.Value,
                _ => left.Value * right.Literal
            };
            long minimum = slope ? -(long)uint.MaxValue : int.MinValue;
            long maximum = slope ? uint.MaxValue : int.MaxValue;
            if (value < minimum || value > maximum) return false;
            stack[count++] = (value, 0);
        }
        result = (long)stack[0].Value;
        return true;
    }

    // Keep the original SSA operand and its evaluation site. Only the range is translated.
    private static bool TryInductionAddress(Compilation compilation, BasicBlock[] blocks, IOperation address,
        CancellationToken token, ulong extent, out ulong offset, out ulong length)
    {
        if (TrySingleInductionAddress(compilation, blocks, address, token, extent, out offset, out length))
            return true;

        offset = length = 0;
        // Correlation is valid only for a single loop header. The individual
        // extent proofs also establish initialization, updates and access order.
        var headers = blocks.SelectMany(b => new[] { b.FallThroughSuccessor, b.ConditionalSuccessor })
            .Where(e => e?.Destination is { } d && d.Ordinal <= e.Source.Ordinal)
            .Select(e => e!.Destination).Distinct().ToArray();
        if (headers is not [var header] || header is null ||
            Behavioral.TransactionFsmBir.LoopComparison(header) is not { Counter: ILocalReferenceOperation primary })
            return false;

        int remaining = 32;
        bool Evaluate(IOperation op, out long first, out long tailFirst, out long tailSecond, out long tailThird, out long tailLast)
        {
            first = tailFirst = tailSecond = tailThird = tailLast = 0;
            token.ThrowIfCancellationRequested();
            if (--remaining < 0 || op.Type?.SpecialType != SpecialType.System_Int32) return false;
            if (op is IParenthesizedOperation parens)
                return Evaluate(parens.Operand, out first, out tailFirst, out tailSecond, out tailThird, out tailLast);
            if (op is IUnaryOperation { OperatorKind: UnaryOperatorKind.Plus, OperatorMethod: null,
                    IsLifted: false, IsChecked: false } identity)
                return Evaluate(identity.Operand, out first, out tailFirst, out tailSecond, out tailThird, out tailLast);
            if (op.ConstantValue is { HasValue: true, Value: int constant })
            {
                first = tailFirst = tailSecond = tailThird = tailLast = constant;
                return true;
            }
            if (op is ILocalReferenceOperation local)
            {
                bool isPrimary = SymbolEqualityComparer.Default.Equals(local.Local, primary.Local);
                (int Lower, int End) bounds;
                long stride;
                if (isPrimary)
                {
                    if (!TryInductionExtent(compilation, blocks, local, token, out bounds)) return false;
                    stride = Behavioral.TransactionFsmBir.SignedStride(
                        blocks.SelectMany(b => b.Operations).SelectMany(Flatten)
                            .First(o => Behavioral.TransactionFsmBir.SignedStride(o, local.Local) != 0), local.Local);
                    first = stride > 0 ? bounds.Lower : bounds.End - 1L;
                    long trips = ((long)bounds.End - 1 - bounds.Lower) / Math.Abs(stride) + 1;
                    tailFirst = trips > 1 ? first + stride : first;
                    tailSecond = trips > 2 ? first + 2 * stride : tailFirst;
                    tailThird = trips > 3 ? first + 3 * stride : tailSecond;
                    tailLast = trips > 1 ? first + (trips - 1) * stride : first;
                }
                else if (!TrySecondaryInductionExtent(compilation, blocks, local, token, out bounds, out stride,
                    out int secondaryFirst, out int secondaryTailFirst, out int secondaryTailSecond, out int secondaryTailThird,
                    out int secondaryTailLast, out _, new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default), 0)) return false;
                else
                {
                    first = secondaryFirst;
                    tailFirst = secondaryTailFirst;
                    tailSecond = secondaryTailSecond;
                    tailThird = secondaryTailThird;
                    tailLast = secondaryTailLast;
                }
                return true;
            }
            if (op is not IBinaryOperation { OperatorMethod: null, IsLifted: false, IsChecked: false,
                OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply } binary)
                return false;
            if (binary.OperatorKind == BinaryOperatorKind.Multiply &&
                !binary.LeftOperand.ConstantValue.HasValue && !binary.RightOperand.ConstantValue.HasValue) return false;
            if (!Evaluate(binary.LeftOperand, out long lf, out long ltf, out long lts, out long ltt, out long ltl) ||
                !Evaluate(binary.RightOperand, out long rf, out long rtf, out long rts, out long rtt, out long rtl)) return false;
            // Preserve the exceptional prefix values independently from the affine tail.
            first = binary.OperatorKind switch { BinaryOperatorKind.Add => lf + rf,
                BinaryOperatorKind.Subtract => lf - rf, _ => lf * rf };
            tailFirst = binary.OperatorKind switch { BinaryOperatorKind.Add => ltf + rtf,
                BinaryOperatorKind.Subtract => ltf - rtf, _ => ltf * rtf };
            tailSecond = binary.OperatorKind switch { BinaryOperatorKind.Add => lts + rts,
                BinaryOperatorKind.Subtract => lts - rts, _ => lts * rts };
            tailThird = binary.OperatorKind switch { BinaryOperatorKind.Add => ltt + rtt,
                BinaryOperatorKind.Subtract => ltt - rtt, _ => ltt * rtt };
            tailLast = binary.OperatorKind switch { BinaryOperatorKind.Add => ltl + rtl,
                BinaryOperatorKind.Subtract => ltl - rtl, _ => ltl * rtl };
            return first >= int.MinValue && first <= int.MaxValue &&
                tailFirst >= int.MinValue && tailFirst <= int.MaxValue &&
                tailSecond >= int.MinValue && tailSecond <= int.MaxValue &&
                tailThird >= int.MinValue && tailThird <= int.MaxValue &&
                tailLast >= int.MinValue && tailLast <= int.MaxValue;
        }
        static IEnumerable<IOperation> Flatten(IOperation op)
        {
            yield return op;
            foreach (IOperation child in op.ChildOperations)
                foreach (IOperation nested in Flatten(child)) yield return nested;
        }
        if (!Evaluate(address, out long start, out long tailStart, out long tailSecond, out long tailThird, out long tailFinish)) return false;
        long lower = Math.Min(Math.Min(start, tailStart), Math.Min(tailSecond, Math.Min(tailThird, tailFinish)));
        long upper = Math.Max(Math.Max(start, tailStart), Math.Max(tailSecond, Math.Max(tailThird, tailFinish)));
        if (lower < 0 || (ulong)upper >= extent) return false;
        offset = (ulong)lower;
        length = (ulong)(upper - lower + 1);
        return true;
    }

    private static bool TrySingleInductionAddress(Compilation compilation, BasicBlock[] blocks, IOperation address,
        CancellationToken token, ulong extent, out ulong offset, out ulong length)
    {
        offset = length = 0;
        Span<(long Scale, long Offset)> steps = stackalloc (long, long)[32];
        int count = 0;
        IOperation counter = address;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (counter is IParenthesizedOperation parentheses)
            {
                counter = parentheses.Operand;
                continue;
            }
            if (counter is not IBinaryOperation { OperatorMethod: null, IsLifted: false, IsChecked: false,
                Type.SpecialType: SpecialType.System_Int32,
                OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply } op) break;
            if (count == steps.Length) return false;
            if (op.OperatorKind == BinaryOperatorKind.Multiply)
            {
                if (op.RightOperand.ConstantValue is { HasValue: true, Value: int rightFactor } && rightFactor != 0)
                {
                    counter = op.LeftOperand;
                    steps[count++] = (rightFactor, 0);
                }
                else if (op.LeftOperand.ConstantValue is { HasValue: true, Value: int leftFactor } && leftFactor != 0)
                {
                    counter = op.RightOperand;
                    steps[count++] = (leftFactor, 0);
                }
                else return false;
                continue;
            }
            if (op.RightOperand.ConstantValue is { HasValue: true, Value: int right })
            {
                counter = op.LeftOperand;
                steps[count++] = (1, op.OperatorKind == BinaryOperatorKind.Add ? right : -(long)right);
            }
            else if (op.LeftOperand.ConstantValue is { HasValue: true, Value: int left })
            {
                counter = op.RightOperand;
                steps[count++] = (op.OperatorKind == BinaryOperatorKind.Subtract ? -1 : 1, left);
            }
            else return false;
        }
        if (counter is not ILocalReferenceOperation local) return false;
        bool primary = TryInductionExtent(compilation, blocks, local, token, out var bounds);
        if (!primary && (!TrySecondaryInductionExtent(compilation, blocks, local, token, out bounds,
                out _, out _, out _, out _, out _, out _, out int exceptionalPrefix,
                new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default), 0) || exceptionalPrefix != 0)) return false;
        long first = bounds.Lower, last = bounds.End - 1L;
        while (count != 0)
        {
            var step = steps[--count];
            first = first * step.Scale + step.Offset;
            last = last * step.Scale + step.Offset;
            if (first < int.MinValue || first > int.MaxValue || last < int.MinValue || last > int.MaxValue)
                return false;
        }
        long lower = Math.Min(first, last), upper = Math.Max(first, last);
        if (lower < 0 || (ulong)upper >= extent) return false;
        offset = (ulong)lower;
        length = (ulong)(upper - lower + 1);
        return true;
    }

    private static SourceMemorySsaReportV1 RefuseMemory(string message) =>
        new(null, null, null, null, "Unavailable", [], new([], [], new Dictionary<string, string>(),
            new Dictionary<string, string>(), [new("HWMEM0002", HwDiagnosticSeverity.Error, message)]));

    private static IReadOnlyDictionary<IMethodSymbol, IOperation> CollectStandaloneMemoryHelpers(
        Compilation compilation, IMethodSymbol method, IMethodBodyOperation body,
        Func<SyntaxTree, bool> pinSource, CancellationToken token)
    {
        if (!pinSource(body.Syntax.SyntaxTree))
            throw new Behavioral.BehavioralExpressionRefusalException("Missing or stale memory source pin.");

        var helpers = Behavioral.OwnedScalarExpressions.Collect(compilation, body, pinSource, token,
            isHandledRootIntrinsic: call => TransactionArrayCopy.IsFrameworkCopy(call, compilation));
        var active = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        var depths = new Dictionary<IMethodSymbol, int>(SymbolEqualityComparer.Default);
        var preflight = new RoslynScalarEffectPreflight();

        foreach (var helper in helpers.Keys)
        {
            token.ThrowIfCancellationRequested();
            if (!SymbolEqualityComparer.Default.Equals(helper.ContainingType, method.ContainingType) ||
                helper.ContainingType.StaticConstructors.Any(constructor => !constructor.IsImplicitlyDeclared) ||
                helper.DeclaringSyntaxReferences.Single().GetSyntax(token) is not
                    Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax syntax)
                throw new Behavioral.BehavioralExpressionRefusalException(
                    "Memory helpers must be scalar methods of the same pinned type without an explicit static constructor.");

            // The memory visitor counts argument effects and does not visit scalar callees.
            var model = compilation.GetSemanticModel(syntax.SyntaxTree);
            if (!SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(syntax, token), helper) ||
                model.GetOperation(syntax, token) is not IMethodBodyOperation helperBody ||
                !preflight.AnalyzeCore(helper, helperBody, token, null, requireBehavioralCfg: true).SafeSubset)
                throw new Behavioral.BehavioralExpressionRefusalException("Unsupported effects in a pinned memory helper.");
            if (Depth(helper) > 8)
                throw new Behavioral.BehavioralExpressionRefusalException("Memory helper depth exceeds eight.");
        }
        foreach (var call in body.DescendantsAndSelf().OfType<IInvocationOperation>())
        {
            token.ThrowIfCancellationRequested();
            if (helpers.ContainsKey(call.TargetMethod)) RequireExactArguments(call);
        }
        return helpers;

        int Depth(IMethodSymbol helper)
        {
            token.ThrowIfCancellationRequested();
            if (depths.TryGetValue(helper, out int known)) return known;
            if (!active.Add(helper))
                throw new Behavioral.BehavioralExpressionRefusalException("Recursive memory helpers are unsupported.");
            int depth = 1;
            foreach (var call in helpers[helper].DescendantsAndSelf().OfType<IInvocationOperation>())
            {
                if (!helpers.ContainsKey(call.TargetMethod))
                    throw new Behavioral.BehavioralExpressionRefusalException("A memory helper call lacks a pinned scalar body.");
                RequireExactArguments(call);
                depth = Math.Max(depth, 1 + Depth(call.TargetMethod));
            }
            active.Remove(helper);
            depths.Add(helper, depth);
            return depth;
        }

        static void RequireExactArguments(IInvocationOperation call)
        {
            var parameters = call.TargetMethod.Parameters;
            var seen = new HashSet<IParameterSymbol>(SymbolEqualityComparer.Default);
            if (call.Instance is not null || call.Arguments.Length != parameters.Length)
                throw new Behavioral.BehavioralExpressionRefusalException("Expected exact by-value arguments in a memory helper call.");
            foreach (var argument in call.Arguments)
            {
                if (argument is not { ArgumentKind: ArgumentKind.Explicit, Parameter: { RefKind: RefKind.None } formal } ||
                    (uint)formal.Ordinal >= (uint)parameters.Length ||
                    !SymbolEqualityComparer.Default.Equals(parameters[formal.Ordinal], formal) ||
                    !SymbolEqualityComparer.Default.Equals(argument.Value.Type, formal.Type) || !seen.Add(formal))
                    throw new Behavioral.BehavioralExpressionRefusalException(
                        "Expected exact by-value arguments in a memory helper call.");
            }
        }
    }

    // Multi-image extraction runs the same source CFG once per explicitly declared
    // array image. Reads/writes through the other admitted formals are ignored in
    // this image's report; their RHS expressions are still traversed in source order.
    private static SourceMemorySsaReportV1 AnalyzeResolvedMemory(ExactRoslynMethodResolution exact,
        Compilation compilation, int parameterOrdinal, HwMemoryRegionV1 region, HwMemoryViewV1 view,
        CancellationToken cancellationToken, out ControlFlowGraph? analyzedGraph,
        IReadOnlySet<IParameterSymbol>? admittedMemoryParameters, ControlFlowGraph? sharedGraph = null,
        IReadOnlyDictionary<IMethodSymbol, IOperation>? helpers = null,
        Behavioral.TransactionLocalReceivers? receivers = null, IInvocationOperation? forwardedCall = null,
        Dictionary<IInvocationOperation, CopyBounds>? copyBounds = null,
        Func<SyntaxTree, bool>? pinStandaloneHelperSource = null,
        Func<IOperation, int?>? exactAddressMask = null)
    {
        analyzedGraph = null;
        static SourceMemorySsaReportV1 Refuse(string message) => RefuseMemory(message);
        try
        {
            IMethodSymbol method = forwardedCall?.TargetMethod ?? exact.Method;
            if (!method.IsStatic || method.IsAsync || method.IsExtern || method.IsGenericMethod ||
                method.IsVirtual || method.IsOverride || method.IsAbstract || method.ReturnsByRef || method.ReturnsByRefReadonly ||
                parameterOrdinal < 0 || parameterOrdinal >= method.Parameters.Length ||
                method.Parameters[parameterOrdinal].Type is not IArrayTypeSymbol
                    { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte } ||
                method.Parameters.Any(p => p.RefKind != RefKind.None || p.Ordinal != parameterOrdinal &&
                    (admittedMemoryParameters?.Contains(p) != true && receivers?.Locations.ContainsKey(p) != true &&
                     Behavioral.RoslynBehavioralScalarBuilder.ScalarType(p.Type) is null)) ||
                !method.ReturnsVoid && Behavioral.RoslynBehavioralScalarBuilder.ScalarType(method.ReturnType) is null)
                return Refuse("Expected one explicit byte-array parameter and ordinary scalar data.");

            IParameterSymbol memory = method.Parameters[parameterOrdinal];
            SyntaxNode declaration = method.DeclaringSyntaxReferences.Single().GetSyntax(cancellationToken);
            if (declaration is not Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax methodSyntax ||
                !SymbolEqualityComparer.Default.Equals(compilation.GetSemanticModel(declaration.SyntaxTree)
                    .GetDeclaredSymbol(methodSyntax, cancellationToken), method) ||
                compilation.GetSemanticModel(declaration.SyntaxTree)
                    .GetOperation(methodSyntax, cancellationToken) is not IMethodBodyOperation body)
                return Refuse("Memory access body is unavailable or not bound to the exact selected method.");

            if (pinStandaloneHelperSource is not null && body.DescendantsAndSelf().OfType<IInvocationOperation>()
                    .Any(call => !TransactionArrayCopy.IsFrameworkCopy(call, compilation)))
                helpers = CollectStandaloneMemoryHelpers(compilation, method, body, pinStandaloneHelperSource, cancellationToken);

            ControlFlowGraph graph = sharedGraph ?? ControlFlowGraph.Create(body, cancellationToken);
            BasicBlock entry = graph.Blocks.SingleOrDefault(block => block.Kind == BasicBlockKind.Entry)
                ?? throw new InvalidOperationException("Roslyn CFG entry is missing.");
            BasicBlock exit = graph.Blocks.SingleOrDefault(block => block.Kind == BasicBlockKind.Exit)
                ?? throw new InvalidOperationException("Roslyn CFG exit is missing.");
            BasicBlock[] sourceBlocks = graph.Blocks.Where(block => block.Kind == BasicBlockKind.Block)
                .OrderBy(block => block.Ordinal).ToArray();
            if (graph.Blocks.Length > 66 || sourceBlocks.Length is < 1 or > 64 ||
                graph.Blocks.Any(block => block.Kind is not (BasicBlockKind.Entry or BasicBlockKind.Exit or BasicBlockKind.Block)) ||
                entry.Operations.Length != 0 || entry.BranchValue is not null ||
                exit.Operations.Length != 0 || exit.BranchValue is not null)
                return Refuse("Memory access CFG exceeds the bound or contains unsupported regions.");
            if (entry.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
                entry.FallThroughSuccessor.Destination is not { Kind: BasicBlockKind.Block } first ||
                !sourceBlocks.Contains(first) || first.Predecessors.Count(edge => ReferenceEquals(edge.Source, entry)) != 1)
                return Refuse("Memory access CFG entry topology is unsupported.");

            // If the first executable block is a loop header, keep the real
            // entry edge distinct from the latch. Preserve existing DAG IDs.
            bool explicitEntry = first.Predecessors.Length > 1;
            HashSet<BasicBlock> exiting = new HashSet<BasicBlock>();
            Dictionary<BasicBlock, string> ids = sourceBlocks.ToDictionary(block => block,
                block => !explicitEntry && ReferenceEquals(block, first) ? "entry" : "b" + block.Ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Dictionary<BasicBlock, HashSet<BasicBlock>> predecessors = sourceBlocks.ToDictionary(block => block,
                _ => new HashSet<BasicBlock>());
            Dictionary<BasicBlock, HashSet<BasicBlock>> successors = sourceBlocks.ToDictionary(block => block,
                _ => new HashSet<BasicBlock>());
            foreach (BasicBlock block in sourceBlocks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                AddEdge(block, block.FallThroughSuccessor);
                AddEdge(block, block.ConditionalSuccessor);
            }
            void AddEdge(BasicBlock sourceBlock, ControlFlowBranch? edge)
            {
                if (edge is null) return;
                if (edge.Destination?.Kind == BasicBlockKind.Exit &&
                    (edge.Semantics == ControlFlowBranchSemantics.Return ||
                     method.ReturnsVoid && edge.Semantics == ControlFlowBranchSemantics.Regular))
                {
                    exiting.Add(sourceBlock);
                    return;
                }
                if (edge.Semantics != ControlFlowBranchSemantics.Regular || edge.Destination is not { } target ||
                    !successors.ContainsKey(target))
                    throw new InvalidOperationException("Memory access CFG contains an unsupported control-flow edge.");
                successors[sourceBlock].Add(target);
                predecessors[target].Add(sourceBlock);
            }

            List<HwMemoryEffectBlockV1> blocks = new(sourceBlocks.Length);
            // A loop's false edge can go straight to Roslyn Exit. Dropping
            // this edge would make a terminating loop appear closed.
            bool explicitExit = exiting.Any(block => successors[block].Count != 0);
            if (sourceBlocks.Length + (explicitEntry ? 1 : 0) + (explicitExit ? 1 : 0) > 64)
                return Refuse("The explicit memory CFG exceeds its block budget.");
            if (explicitEntry) blocks.Add(new("entry", [], [ids[first]], []));
            receivers?.BindArrayCaptures(sourceBlocks, compilation, cancellationToken);
            Dictionary<IOperation, uint> localMasks = LocalIndexMasks(sourceBlocks, first, successors,
                cancellationToken, compilation, helpers, out var localUpperBounds, out var localCells);
            int budget = 8192;
            foreach (BasicBlock block in sourceBlocks)
            {
                List<HwMemoryAccessV1> accesses = new List<HwMemoryAccessV1>();
                TransactionInvocationPath invocation = new Behavioral.TransactionInvocationPath();
                using IDisposable? tailFrame = forwardedCall is null ? null : invocation.Enter(forwardedCall);
                // A helper's array formals denote the caller's storage. In particular, two
                // formals may resolve to the same root parameter and must share its SSA bank.
                Dictionary<IParameterSymbol, IParameterSymbol> arrayBindings = new Dictionary<IParameterSymbol, IParameterSymbol>(SymbolEqualityComparer.Default);
                Dictionary<IParameterSymbol, IOperation> scalarActuals = new Dictionary<IParameterSymbol, IOperation>(SymbolEqualityComparer.Default);
                HashSet<IMethodSymbol> activeHelpers = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
                Dictionary<ILocalSymbol, IParameterSymbol> memoryLocals = new Dictionary<ILocalSymbol, IParameterSymbol>(SymbolEqualityComparer.Default);
                Dictionary<ISymbol, TransactionStorageIdentity.Choice> choices = new Dictionary<ISymbol, Behavioral.TransactionStorageIdentity.Choice>(SymbolEqualityComparer.Default);
                IParameterSymbol? RootArray(IOperation operation) =>
                    receivers?.IsArrayCapture(operation) == true ? receivers.Backing(operation) :
                    Behavioral.TransactionStorageIdentity.StripIdentity(operation) is ILocalReferenceOperation local && receivers?.IsView(local.Local) == true
                        ? receivers.Backing(local)
                        : Behavioral.TransactionStorageIdentity.ResolveByteArray(operation, memoryLocals, arrayBindings, method)
                            is { } root ? receivers?.Canonical(root) ?? root : null;
                Behavioral.TransactionStorageIdentity.Choice? ResolveView(IOperation reference) =>
                    Behavioral.TransactionStorageIdentity.Lookup(reference, choices) ??
                    (activeHelpers.Count == 0 ? null : Behavioral.TransactionStorageIdentity.ResolveChoice(reference, RootArray));
                bool Access(IOperation element, HwMemoryAccessKind kind)
                {
                    Behavioral.TransactionLocalReceivers.SpanView? span = null;
                    IOperation address, reference;
                    if (element is IArrayElementReferenceOperation { Indices: [var indexValue] } array)
                        (address, reference) = (indexValue, array.ArrayReference);
                    else if (element is IPropertyReferenceOperation { Instance: ILocalReferenceOperation instance } property &&
                        receivers?.IsSpanIndex(property) == true && receivers.SpanOf(instance.Local) is { } binding)
                    {
                        span = binding;
                        if (span.ReadOnly && kind == HwMemoryAccessKind.Write) return false;
                        (address, reference) = (property.Arguments[0].Value, binding.Array);
                    }
                    else return false;
                    IParameterSymbol? root = RootArray(reference);
                    if (root is null)
                    {
                        if (ResolveView(reference) is not { } choice)
                            return false;
                        TransactionStorageIdentity.Relation left = Behavioral.TransactionStorageIdentity.Compare(choice.Yes, memory, admittedMemoryParameters);
                        TransactionStorageIdentity.Relation right = Behavioral.TransactionStorageIdentity.Compare(choice.No, memory, admittedMemoryParameters);
                        if (left == Behavioral.TransactionStorageIdentity.Relation.MayAlias ||
                            right == Behavioral.TransactionStorageIdentity.Relation.MayAlias) return false;
                        if (left == Behavioral.TransactionStorageIdentity.Relation.Disjoint &&
                            right == Behavioral.TransactionStorageIdentity.Relation.Disjoint) return true;
                        root = memory;
                    }
                    switch (Behavioral.TransactionStorageIdentity.Compare(root, memory, admittedMemoryParameters))
                    {
                        case Behavioral.TransactionStorageIdentity.Relation.Disjoint:
                            return true;
                        case Behavioral.TransactionStorageIdentity.Relation.MayAlias:
                            return false;
                    }
                    // A by-value formal carries the range proven at its caller's evaluation site.
                    IOperation boundedAddress = address;
                    HashSet<IParameterSymbol> seen = new HashSet<IParameterSymbol>(SymbolEqualityComparer.Default);
                    while (boundedAddress is IParameterReferenceOperation parameter &&
                        seen.Add(parameter.Parameter) && scalarActuals.TryGetValue(parameter.Parameter, out IOperation? actual))
                        boundedAddress = actual;
                    if (accesses.Count >= 512) return false;
                    ulong offset = 0, length = 1;
                    // An unchecked UInt16 cast is the 8080 address-space
                    // boundary. A dynamic wrapped value is conservatively
                    // represented as the whole region because its wrapped
                    // range is not contiguous in the source integer domain.
                    if (TryWrappedUshortAddress(boundedAddress, view.Extent,
                            out ulong wrappedOffset, out ulong wrappedLength))
                    {
                        offset = wrappedOffset;
                        length = wrappedLength;
                    }
                    else if (boundedAddress.ConstantValue is { HasValue: true, Value: int index })
                    {
                        if (index < 0 || (ulong)index >= view.Extent) return false;
                        offset = (ulong)index;
                    }
                    else if (receivers is not null && boundedAddress is ILocalReferenceOperation counter &&
                             receivers.TryInductionRange(counter.Local, out (int First, int End) range))
                    {
                        if (range.First < 0 || (ulong)range.End > view.Extent) return false;
                        offset = (ulong)range.First;
                        length = (ulong)(range.End - range.First);
                    }
                    else if (receivers is not null && TrySliceRange(boundedAddress, receivers, view.Extent,
                                 out ulong sliceOffset, out ulong sliceLength))
                    {
                        offset = sliceOffset;
                        length = sliceLength;
                    }
                    else if (localCells.TryGetValue(boundedAddress, out ulong exactCells) && exactCells != 0)
                    {
                        int firstCell = System.Numerics.BitOperations.TrailingZeroCount(exactCells);
                        int lastCell = 63 - System.Numerics.BitOperations.LeadingZeroCount(exactCells);
                        if ((ulong)lastCell >= view.Extent) return false;
                        offset = (ulong)firstCell;
                        length = (ulong)(lastCell - firstCell + 1);
                    }
                    else if (localMasks.TryGetValue(boundedAddress, out uint possible) &&
                             possible <= int.MaxValue && possible < view.Extent)
                        length = (ulong)possible + 1;
                    else if (receivers is not null && TryInductionAddress(compilation, sourceBlocks, boundedAddress,
                                 cancellationToken, view.Extent, out ulong start, out ulong countInRange))
                    {
                        offset = start;
                        length = countInRange;
                    }
                    else if (TryMaskedAddress(boundedAddress, view.Extent, out _, out int mask, allowExpression: true))
                        length = (ulong)mask + 1;
                    else if (exactAddressMask?.Invoke(boundedAddress) is int exactMask && exactMask >= 0 &&
                             (ulong)exactMask < view.Extent)
                        length = (ulong)exactMask + 1;
                    else if (receivers is not null && TrySliceRange(boundedAddress, receivers, view.Extent,
                                 out ulong composedOffset, out ulong composedLength, composed: true))
                    {
                        offset = composedOffset;
                        length = composedLength;
                    }
                    else return false;
                    if (span is not null)
                    {
                        if (offset + length > (span.Length is int count ? (ulong)count : view.Extent)) return false;
                        offset += (ulong)span.Offset;
                        if (offset + length > view.Extent) return false;
                    }
                    string id = invocation.AccessId(exact.SymbolDigest!, ids[block], accesses.Count, element);
                    accesses.Add(new(id, view.Id, offset, length, accesses.Count, kind)
                        { IsPossibleRange = length > 1 });
                    return true;
                }
                bool ArrayCopy(IInvocationOperation call, TransactionArrayCopy copy)
                {
                    // This lowering is deliberately limited to transaction receiver
                    // storage. Bind the framework overload and prove the count and
                    // each offset at their original evaluation sites.
                    if (receivers is null || activeHelpers.Count != 0 ||
                        RootArray(copy.Source) is not { } source ||
                        RootArray(copy.Destination) is not { } destination)
                        throw new InvalidDataException("Array.Copy requires two resolved byte-array backings in the bounded transaction root.");
                    int? countUpperBound = null;
                    if (copy.CountExpression is { } expression)
                    {
                        if (localUpperBounds.TryGetValue(expression, out int upper))
                            countUpperBound = upper;
                        if (localMasks.TryGetValue(expression, out uint mask) && mask <= int.MaxValue)
                            countUpperBound = Math.Min(countUpperBound ?? int.MaxValue, (int)mask);
                    }
                    if (!copy.TryResolveCount(countUpperBound, out int count))
                        throw new InvalidDataException("Array.Copy count is not proven within the bounded transaction profile.");
                    CopyBounds bounds = copyBounds is not null && copyBounds.TryGetValue(call, out var prior)
                        ? prior : new(count);
                    if (bounds.Maximum != count)
                        throw new InvalidDataException("Array.Copy count proof disagrees across memory-bank analyses.");
                    TransactionStorageIdentity.Relation sourceRelation =
                        Behavioral.TransactionStorageIdentity.Compare(source, memory, admittedMemoryParameters);
                    TransactionStorageIdentity.Relation destinationRelation =
                        Behavioral.TransactionStorageIdentity.Compare(destination, memory, admittedMemoryParameters);
                    if (sourceRelation == Behavioral.TransactionStorageIdentity.Relation.MayAlias ||
                        destinationRelation == Behavioral.TransactionStorageIdentity.Relation.MayAlias)
                        throw new InvalidDataException("Array.Copy backing identity is ambiguous.");
                    bool readsHere = sourceRelation == Behavioral.TransactionStorageIdentity.Relation.MustAlias;
                    bool writesHere = destinationRelation == Behavioral.TransactionStorageIdentity.Relation.MustAlias;
                    if (accesses.Count + (readsHere ? count : 0L) + (writesHere ? count : 0L) > 512)
                        throw new InvalidDataException("Array.Copy exceeds the per-block memory effect limit.");
                    static bool TryNonnegativeMask(IOperation operand, out uint mask)
                    {
                        if (operand.ConstantValue is { HasValue: true, Value: int value } && value >= 0)
                        {
                            mask = (uint)value;
                            return true;
                        }
                        mask = 0;
                        return false;
                    }
                    bool OffsetRange(IOperation? index, out ulong low, out ulong high)
                    {
                        low = high = 0;
                        if (TransactionArrayCopy.TryConstantIndex(index, out int constant))
                        {
                            if (constant < 0) return false;
                            low = high = (ulong)constant;
                            return true;
                        }
                        // Use the range from this exact argument evaluation.
                        // A union of masks may be larger than any actual offset.
                        if (index is not null && localUpperBounds.TryGetValue(index, out int upper) &&
                            upper is >= 0 and <= 16)
                        {
                            high = (ulong)upper;
                            if (localMasks.TryGetValue(index, out uint bits)) high = Math.Min(high, (ulong)bits);
                            return true;
                        }
                        if (index is not null && localMasks.TryGetValue(index, out uint possible) && possible <= int.MaxValue)
                        {
                            high = possible;
                            return true;
                        }
                        // Visit has checked the operand effects in argument order.
                        // A built-in AND with a nonnegative literal bounds even
                        // an operand whose value depends on a memory read.
                        if (index is not null && OwnedConstantLookup.Unwrap(index) is IBinaryOperation
                                { OperatorKind: BinaryOperatorKind.And, OperatorMethod: null, IsLifted: false,
                                    Type.SpecialType: SpecialType.System_Int32 } bitwise &&
                            (TryNonnegativeMask(bitwise.RightOperand, out uint mask) ||
                             TryNonnegativeMask(bitwise.LeftOperand, out mask)))
                        {
                            high = mask;
                            return true;
                        }
                        return false;
                    }
                    if (!readsHere && !writesHere) return true;

                    CopyTail? CheckOffset(IOperation? index, out ulong low, out ulong high)
                    {
                        if (OffsetRange(index, out low, out high))
                        {
                            if (high + (ulong)count <= view.Extent) return null;
                            if (copy.ProveTail(index, high, count, view.Extent) is { } tail) return tail;
                        }
                        throw new InvalidDataException("Array.Copy offset is not proven nonnegative within the declared backing extent.");
                    }
                    ulong sourceLow = 0, sourceHigh = 0, destinationLow = 0, destinationHigh = 0;
                    if (readsHere)
                        bounds = bounds with { Source = CheckOffset(copy.SourceIndex, out sourceLow, out sourceHigh) };
                    if (writesHere)
                        bounds = bounds with { Destination = CheckOffset(copy.DestinationIndex, out destinationLow, out destinationHigh) };
                    if (copyBounds is not null) copyBounds[call] = bounds;

                    bool dynamicCount = copy.CountExpression is not null && count != 0;
                    void Add(ulong low, ulong high, int lane, HwMemoryAccessKind kind)
                    {
                        string id = invocation.AccessId(exact.SymbolDigest!, ids[block], accesses.Count, call);
                        CopyTail? tail = kind == HwMemoryAccessKind.Read ? bounds.Source : bounds.Destination;
                        accesses.Add(new(id, view.Id, low + (ulong)lane, tail?.Length(lane) ?? high - low + 1, accesses.Count, kind)
                            { IsPossibleRange = high != low || dynamicCount });
                    }
                    // Array.Copy has snapshot semantics for overlapping ranges.
                    // Keep the report's effect order identical to the projector.
                    if (readsHere)
                        for (int i = 0; i < count; i++) Add(sourceLow, sourceHigh, i, HwMemoryAccessKind.Read);
                    if (writesHere)
                        for (int i = 0; i < count; i++) Add(destinationLow, destinationHigh, i, HwMemoryAccessKind.Write);
                    return true;
                }
                bool Visit(IOperation operation, int depth)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (--budget < 0 || depth > 64) return false;
                    switch (operation)
                    {
                        case IVariableDeclaratorOperation declaration when receivers?.SpanOf(declaration.Symbol) is { } window:
                            // Validate construction against every possible backing, even
                            // when this call never dereferences the resulting span.
                            bool Fits(IParameterSymbol backingArray) =>
                                Behavioral.TransactionStorageIdentity.Compare(backingArray, memory, admittedMemoryParameters) switch
                            {
                                Behavioral.TransactionStorageIdentity.Relation.Disjoint => true,
                                Behavioral.TransactionStorageIdentity.Relation.MustAlias =>
                                    (ulong)window.Offset + (ulong)(window.Length ?? 0) <= view.Extent,
                                _ => false
                            };
                            return ResolveView(window.Array) is { } alternatives
                                ? Fits(alternatives.Yes) && Fits(alternatives.No)
                                : RootArray(window.Array) is { } direct && Fits(direct);
                        case ICompoundAssignmentOperation { Target: IPropertyReferenceOperation indexed } compound
                            when activeHelpers.Count != 0 && receivers?.IsSpanIndex(indexed) == true &&
                                Behavioral.TransactionBoundaryProjector.BankUpdate(compound) is not null:
                            return Visit(indexed.Arguments[0].Value, depth + 1) && Access(indexed, HwMemoryAccessKind.Read) &&
                                Visit(compound.Value, depth + 1) && Access(indexed, HwMemoryAccessKind.Write);
                        case ISimpleAssignmentOperation { IsRef: false, Target: IPropertyReferenceOperation indexed } store
                            when receivers?.IsSpanIndex(indexed) == true:
                            return Visit(indexed.Arguments[0].Value, depth + 1) && Visit(store.Value, depth + 1) &&
                                Access(indexed, HwMemoryAccessKind.Write);
                        case IPropertyReferenceOperation load when receivers?.IsSpanIndex(load) == true:
                            return Visit(load.Arguments[0].Value, depth + 1) && Access(load, HwMemoryAccessKind.Read);
                        case ICompoundAssignmentOperation { Target: IArrayElementReferenceOperation element } update
                            when receivers is not null && Behavioral.TransactionBoundaryProjector.BankUpdate(update) is not null:
                            return Visit(element.Indices[0], depth + 1) && Access(element, HwMemoryAccessKind.Read) &&
                                Visit(update.Value, depth + 1) && Access(element, HwMemoryAccessKind.Write);
                        case ISimpleAssignmentOperation { IsRef: false, Target: IArrayElementReferenceOperation target } write:
                            // Match C# evaluation order: the address precedes the value,
                            // and the write follows both. Bounds are checked by Access.
                            return target.Indices.All(index => Visit(index, depth + 1)) &&
                                Visit(write.Value, depth + 1) && Access(target, HwMemoryAccessKind.Write);
                        case IArrayElementReferenceOperation read:
                            return read.Indices.All(index => Visit(index, depth + 1)) &&
                                Access(read, HwMemoryAccessKind.Read);
                        case ISimpleAssignmentOperation viewBinding when receivers?.IsViewBinding(viewBinding) == true:
                            return true;
                        case ISimpleAssignmentOperation { IsImplicit: true, Target: ILocalReferenceOperation created,
                            Value: IObjectCreationOperation or ILocalReferenceOperation or IParameterReferenceOperation } when receivers?.Locations.ContainsKey(created.Local) == true:
                            return true;
                        case IFieldReferenceOperation field when receivers?.IsField(field) == true || activeHelpers.Count != 0:
                            return true;
                        case IInvocationOperation call when receivers?.Updates.ContainsKey(call.TargetMethod) == true:
                            return VisitHelper(call, depth + 1);
                        case IInvocationOperation call when TransactionArrayCopy.IsFrameworkCopy(call, compilation):
                            if (!TransactionArrayCopy.TryBind(call, compilation, out var copy))
                                throw new InvalidDataException("Array.Copy requires an Int32 overload, byte-array backings and a count proven within 0 to 16.");
                            foreach (var (_, expression) in copy.ScalarArguments(call))
                                if (!Visit(expression, depth + 1)) return false;
                            return ArrayCopy(call, copy);
                        case IInvocationOperation call when call.Instance is null && helpers?.ContainsKey(call.TargetMethod) == true:
                            return Behavioral.TransactionHelperFlow.Actuals(call).All(a =>
                                a.ArgumentKind == ArgumentKind.Explicit && a.Parameter?.RefKind == RefKind.None &&
                                Visit(a.Value, depth + 1));
                        case IConditionalOperation { WhenTrue: { } yes, WhenFalse: { } no } conditional when activeHelpers.Count != 0:
                            return Visit(conditional.Condition, depth + 1) && Visit(yes, depth + 1) && Visit(no, depth + 1);
                        case ISimpleAssignmentOperation { IsRef: false, Target: IFieldReferenceOperation field } assign
                            when activeHelpers.Count != 0:
                            return Visit(assign.Value, depth + 1);
                        case IOperation step when activeHelpers.Count == 0 &&
                            Behavioral.TransactionFsmBir.StepTarget(step) is { } counter &&
                            TryInductionExtent(compilation, sourceBlocks, counter, cancellationToken, out _, step):
                            // A proved induction update has no memory effects or observable faults.
                            return true;
                        case ICompoundAssignmentOperation localUpdate when receivers is not null &&
                            (Behavioral.TransactionBoundaryProjector.LocalUpdate(localUpdate) is not null ||
                             Behavioral.BehavioralScalarExpressionLowerer.SupportsUnsignedPowerOfTwoCompoundDivision(localUpdate) ||
                             Behavioral.BehavioralScalarExpressionLowerer.SupportsSignedPowerOfTwoCompoundDivision(localUpdate)):
                            return Visit(localUpdate.Value, depth + 1);
                        case ICompoundAssignmentOperation { Target: IFieldReferenceOperation } compound when activeHelpers.Count != 0:
                            return Visit(compound.Value, depth + 1);
                        case IIncrementOrDecrementOperation { Target: IFieldReferenceOperation } when activeHelpers.Count != 0:
                            return true;
                        case IBinaryOperation { OperatorMethod: null, IsLifted: false,
                            OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr } shortCircuit
                            when receivers is not null:
                            // Roslyn CFG normally expands root short-circuit control. Helper composition
                            // retains branch-local field effects and joins their SSA values explicitly.
                            return Visit(shortCircuit.LeftOperand, depth + 1) && Visit(shortCircuit.RightOperand, depth + 1);
                        case IFlowCaptureOperation capture:
                            return receivers?.IsArrayCapture(capture) == true || Visit(capture.Value, depth + 1);
                        case IFlowCaptureReferenceOperation:
                            // The definition was already visited at its ordered source point.
                            return true;
                        case IParameterReferenceOperation parameter:
                            return RootArray(parameter) is null &&
                                !SymbolEqualityComparer.Default.Equals(parameter.Parameter, memory);
                        case IVariableDeclaratorOperation { Symbol.RefKind: RefKind.None, Symbol.Type: IArrayTypeSymbol,
                            Initializer.Value: { } source } alias when activeHelpers.Count != 0:
                            if (Behavioral.TransactionStorageIdentity.Lookup(source, choices) is { } copied)
                            {
                                choices[alias.Symbol] = copied;
                                return true;
                            }
                            if (Behavioral.TransactionStorageIdentity.ResolveChoice(source, RootArray) is { } choice)
                            {
                                if (Behavioral.TransactionStorageIdentity.Compare(choice.Yes, choice.No, admittedMemoryParameters)
                                    == Behavioral.TransactionStorageIdentity.Relation.MayAlias) return false;
                                if (SymbolEqualityComparer.Default.Equals(choice.Yes, choice.No))
                                    memoryLocals[alias.Symbol] = choice.Yes;
                                else choices[alias.Symbol] = choice;
                                return true;
                            }
                            if (RootArray(source) is not { } backing) return false;
                            memoryLocals[alias.Symbol] = backing;
                            return true;
                        case IVariableDeclaratorOperation { Symbol.RefKind: RefKind.None, Symbol.Type.TypeKind: TypeKind.Class,
                            Initializer.Value: ILocalReferenceOperation or IParameterReferenceOperation or IInstanceReferenceOperation }
                            when activeHelpers.Count != 0:
                        case IEmptyOperation when activeHelpers.Count != 0:
                            return true;
                        case ILocalReferenceOperation { Local.Type: IArrayTypeSymbol }:
                            return false;
                        case IVariableDeclaratorOperation local when local.Symbol.RefKind == RefKind.None &&
                            Behavioral.RoslynBehavioralScalarBuilder.ScalarType(local.Symbol.Type) is not null:
                        case ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation }:
                        case ILocalReferenceOperation { Local.RefKind: RefKind.None }:
                        case IIncrementOrDecrementOperation localDecrement
                            when Behavioral.TransactionBoundaryProjector.IsStandaloneInt32Decrement(localDecrement):
                        case IIncrementOrDecrementOperation { OperatorMethod: null, IsChecked: false,
                            Target: ILocalReferenceOperation { Local.RefKind: RefKind.None } } increment
                            when (increment.Kind == OperationKind.Increment ||
                                activeHelpers.Count != 0 && increment.Kind == OperationKind.Decrement) &&
                                increment.Type?.SpecialType is (SpecialType.System_Int32 or SpecialType.System_UInt32):
                        case IVariableDeclarationGroupOperation or IVariableDeclarationOperation or IVariableInitializerOperation:
                        case IExpressionStatementOperation or IReturnOperation or IParenthesizedOperation or ILiteralOperation:
                        case IConversionOperation { OperatorMethod: null, Conversion.Exists: true } conversion
                            when (!conversion.IsChecked && conversion.Conversion.IsIdentity && !conversion.Conversion.IsUserDefined) ||
                                 RoslynScalarOperationFacts.IsScalarIdentityConversion(conversion) ||
                                 Behavioral.BehavioralScalarOperationRules.TryGetBuiltInConversion(conversion, out _, out _, out _) ||
                                 Behavioral.BehavioralScalarOperationRules.IsImplicitIntegerLiteral(conversion):
                        case IBinaryOperation division
                            when RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(division, out _) ||
                                 RoslynScalarOperationFacts.TrySignedPowerOfTwoOrNegativeDivisor(division, out _):
                        case IBinaryOperation checkedShift
                            when Behavioral.BehavioralScalarExpressionLowerer.SupportsShiftExpression(checkedShift):
                        case IBinaryOperation binary
                            when (!binary.IsChecked ||
                                  RoslynScalarOperationFacts.IsSafeCheckedBooleanBitwise(binary) ||
                                  RoslynScalarOperationFacts.IsSafeCheckedIntegralBitwise(binary) ||
                                  RoslynScalarOperationFacts.IsSafeCheckedPromotedArithmetic(binary) ||
                                  RoslynScalarOperationFacts.IsSafeCheckedComparison(binary)) &&
                                 binary.OperatorMethod is null && !binary.IsLifted &&
                                 Behavioral.BehavioralScalarOperationRules.TryGetBinaryOpcode(binary.OperatorKind, out _):
                        case IUnaryOperation unary
                            when (!unary.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedBooleanNot(unary) ||
                                  RoslynScalarOperationFacts.IsSafeCheckedNegation(unary) ||
                                  RoslynScalarOperationFacts.IsSafeCheckedUnaryIdentity(unary)) &&
                                 unary.OperatorMethod is null && !unary.IsLifted &&
                                 (Behavioral.BehavioralScalarOperationRules.TryGetUnaryOpcode(unary.OperatorKind, out _) ||
                                  RoslynScalarOperationFacts.IsSafeCheckedUnaryIdentity(unary)):
                            return operation.ChildOperations.All(child => Visit(child, depth + 1));
                        default:
                            return false;
                    }
                }

                bool VisitHelper(IInvocationOperation call, int depth)
                {
                    if (receivers is null || depth > 64 || activeHelpers.Count >= 8 ||
                        activeHelpers.Contains(call.TargetMethod))
                        return false;
                    TransactionHelperFlow.CallEdge bindingEdge = receivers.BindCall(call);
                    List<IParameterSymbol> arrays = new List<IParameterSymbol>();
                    List<IParameterSymbol> scalars = new List<IParameterSymbol>();
                    Dictionary<ISymbol, TransactionStorageIdentity.Choice> pendingChoices = new Dictionary<ISymbol, Behavioral.TransactionStorageIdentity.Choice>(SymbolEqualityComparer.Default);
                    List<(IParameterSymbol Formal, IParameterSymbol Root)> pendingArrays = new List<(IParameterSymbol Formal, IParameterSymbol Root)>();
                    List<(IParameterSymbol Formal, IOperation Value)> pendingScalars = new List<(IParameterSymbol Formal, IOperation Value)>();
                    try
                    {
                        // Resolve actuals before entering the callee. Object references carry
                        // storage identity and have no evaluation effects in this profile.
                        foreach (IArgumentOperation actual in bindingEdge.Arguments)
                        {
                            if (actual.ArgumentKind != ArgumentKind.Explicit || actual.Parameter is not { RefKind: RefKind.None } formal)
                                return false;
                            if (formal.Type is IArrayTypeSymbol { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte })
                            {
                                if (ResolveView(actual.Value) is { } selected)
                                {
                                    switch (Behavioral.TransactionStorageIdentity.Compare(selected.Yes, selected.No, admittedMemoryParameters))
                                    {
                                        case Behavioral.TransactionStorageIdentity.Relation.MayAlias: return false;
                                        case Behavioral.TransactionStorageIdentity.Relation.MustAlias:
                                            pendingArrays.Add((formal, selected.Yes));
                                            break;
                                        default: pendingChoices.Add(formal, selected); break;
                                    }
                                    continue;
                                }
                                if (RootArray(actual.Value) is not { } root ||
                                    !SymbolEqualityComparer.Default.Equals(root, memory) && admittedMemoryParameters?.Contains(root) != true)
                                    return false;
                                pendingArrays.Add((formal, root));
                            }
                            else if (formal.Type.TypeKind == TypeKind.Class)
                            {
                                if (Behavioral.TransactionLocalReceivers.Symbol(actual.Value) is null &&
                                    actual.Value is not IInstanceReferenceOperation) return false;
                            }
                            else
                            {
                                if (!Visit(actual.Value, depth + 1)) return false;
                                pendingScalars.Add((formal, actual.Value));
                            }
                        }
                        foreach ((IParameterSymbol Formal, IParameterSymbol Root) binding in pendingArrays)
                        {
                            arrayBindings.Add(binding.Formal, binding.Root);
                            arrays.Add(binding.Formal);
                        }
                        foreach ((IParameterSymbol Formal, IOperation Value) binding in pendingScalars)
                        {
                            scalarActuals.Add(binding.Formal, binding.Value);
                            scalars.Add(binding.Formal);
                        }
                        activeHelpers.Add(call.TargetMethod);
                        using IDisposable frame = invocation.Enter(call);
                        Dictionary<ISymbol, TransactionStorageIdentity.Choice> callerChoices = choices;
                        choices = pendingChoices;
                        Dictionary<ILocalSymbol, IParameterSymbol> callerLocals = memoryLocals;
                        memoryLocals = new(SymbolEqualityComparer.Default);
                        try { return Execute(bindingEdge.Body, depth + 1); }
                        finally
                        {
                            choices = callerChoices;
                            memoryLocals = callerLocals;
                            activeHelpers.Remove(call.TargetMethod);
                        }
                    }
                    finally
                    {
                        foreach (IParameterSymbol formal in arrays) arrayBindings.Remove(formal);
                        foreach (IParameterSymbol formal in scalars) scalarActuals.Remove(formal);
                    }
                }


                bool Execute(Behavioral.TransactionHelperFlow plan, int depth)
                {
                    if (depth > 64 || --budget < 0) return false;
                    bool Leaf(IOperation statement, int level)
                    {
                        if (level > 64 || --budget < 0) return false;
                        return statement is IReturnOperation ret
                            ? ret.ReturnedValue is null || Visit(ret.ReturnedValue, level + 1)
                            : Visit(statement, level + 1);
                    }
                    bool Split(IOperation branch, int level, Func<bool> yes, Func<bool> no)
                    {
                        if (level >= 64 || --budget < 0 || !Visit(Behavioral.TransactionHelperFlow.Predicate(branch), level + 1)) return false;
                        Dictionary<ILocalSymbol, IParameterSymbol> outer = memoryLocals;
                        Dictionary<ISymbol, TransactionStorageIdentity.Choice> outerChoices = choices;
                        try
                        {
                            memoryLocals = new(outer, SymbolEqualityComparer.Default);
                            choices = new(outerChoices, SymbolEqualityComparer.Default);
                            if (--budget < 0 || !yes()) return false;
                            memoryLocals = new(outer, SymbolEqualityComparer.Default);
                            choices = new(outerChoices, SymbolEqualityComparer.Default);
                            return --budget >= 0 && no();
                        }
                        finally { memoryLocals = outer; choices = outerChoices; }
                    }
                    return plan.Project(true, depth, Leaf, Split, ok => !ok, cancellationToken);
                }

                foreach (IOperation operation in block.Operations)
                    if (!Visit(operation, 0))
                        return Refuse("Unbounded index, alias, unsupported effect, or unsupported operation in memory CFG.");
                if (block.BranchValue is { } branchValue && !Visit(branchValue, 0))
                    return Refuse("Memory branch condition uses an unsupported operation or memory alias.");

                // CFG predecessor information must agree exactly with the edges used to make
                // memory phi nodes. A disagreement refuses the projection.
                BasicBlock[] expectedPredecessors = block.Predecessors.Select(edge => edge.Source)
                    .Where(sourceBlock => sourceBlock is not null && sourceBlock.Kind != BasicBlockKind.Entry)
                    .Cast<BasicBlock>().OrderBy(sourceBlock => sourceBlock.Ordinal).ToArray();
                if (!expectedPredecessors.SequenceEqual(predecessors[block].OrderBy(sourceBlock => sourceBlock.Ordinal)))
                    return Refuse("Roslyn predecessor edges do not match the bounded memory CFG.");

                IEnumerable<string> incoming = predecessors[block].Select(p => ids[p]);
                IEnumerable<string> outgoing = successors[block].Select(s => ids[s]);
                if (explicitEntry && ReferenceEquals(block, first)) incoming = incoming.Append("entry");
                if (explicitExit && exiting.Contains(block)) outgoing = outgoing.Append("exit");
                blocks.Add(new(ids[block], incoming.Order(StringComparer.Ordinal).ToArray(),
                    outgoing.Order(StringComparer.Ordinal).ToArray(), accesses.AsReadOnly()));
            }
            if (explicitExit)
                blocks.Add(new("exit", exiting.Select(block => ids[block]).Order(StringComparer.Ordinal).ToArray(), [], []));
            if (exit.Predecessors.Length == 0)
                return Refuse("Memory CFG has no returning or exiting source path.");

            HwMemorySsaAnalysisV1 analysis = HwMemoryRegionAnalyzerV1.AnalyzeControlFlow(
                region, [view], blocks.AsReadOnly(), "entry", cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            analyzedGraph = graph;
            return new(exact.SymbolDigest, memory.Ordinal,
                memory.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), region.Id,
                "ExternallyDeclaredRegionExtent",
                blocks.AsReadOnly(), analysis);
        }
        catch (Exception exception) when (exception is RoslynHardwareResolutionException or
            BoundedRoslynCandidateException or ArgumentException or InvalidOperationException or InvalidDataException or
            BadImageFormatException or OverflowException)
        {
            return Refuse(exception.Message);
        }
    }
    // A dynamic window is a range on the original backing, never a separate
    // version chain. Preserve the original addition in executable SSA.
    private static bool TrySliceRange(IOperation address, Behavioral.TransactionLocalReceivers receivers,
        ulong extent, out ulong offset, out ulong length, bool composed = false)
    {
        offset = length = 0;
        bool Range(IOperation expression, int depth, out long low, out long high)
        {
            low = high = 0;
            if (depth > 4 || expression.Type?.SpecialType != SpecialType.System_Int32) return false;
            if (expression.ConstantValue is { HasValue: true, Value: int constant } && constant >= 0)
            {
                low = high = constant;
                return true;
            }
            if (expression is ILocalReferenceOperation local &&
                receivers.TryInductionRange(local.Local, out (int First, int End) counter) && counter.First >= 0)
            {
                low = counter.First;
                high = counter.End - 1L;
                return true;
            }
            if (TryMaskedAddress(expression, extent, out _, out int mask, allowExpression: true))
            {
                high = mask;
                return true;
            }
            // Only derive an envelope. Both branches retain their original
            // evaluation guards, and the executable SSA is checked separately.
            if (composed && expression is IConditionalOperation
                { IsRef: false, WhenTrue: { } yes, WhenFalse: { } no })
            {
                if (!Range(yes, depth + 1, out long yesLow, out long yesHigh) ||
                    !Range(no, depth + 1, out long noLow, out long noHigh)) return false;
                low = Math.Min(yesLow, noLow);
                high = Math.Max(yesHigh, noHigh);
                return true;
            }
            if (expression is not IBinaryOperation
                { OperatorMethod: null, IsChecked: false, IsLifted: false } binary ||
                !Range(binary.LeftOperand, depth + 1, out long a, out long b) ||
                !Range(binary.RightOperand, depth + 1, out long c, out long d)) return false;
            (low, high) = binary.OperatorKind switch
            {
                BinaryOperatorKind.Add => (a + c, b + d),
                BinaryOperatorKind.Subtract when composed => (a - d, b - c),
                BinaryOperatorKind.Multiply when composed => (a * c, b * d),
                _ => (-1L, -1L)
            };
            return low >= 0 && high >= low && high <= int.MaxValue;
        }
        if (!composed && address is not IBinaryOperation { OperatorKind: BinaryOperatorKind.Add } ||
            !Range(address, 0, out long first, out long last) || (ulong)last >= extent) return false;
        offset = (ulong)first;
        length = (ulong)(last - first + 1);
        return true;
    }

    private static bool TryMaskedAddress(IOperation index, ulong extent, out IParameterSymbol? address, out int mask,
        bool allowExpression = false)
    {
        address = null;
        mask = -1;
        if (!TryStripAddressMasks(ref index, out int bits)) return false;
        if (index is IParameterReferenceOperation { Parameter: { RefKind: RefKind.None,
                Type.SpecialType: SpecialType.System_Int32 } formal } && bits >= 0 && (ulong)bits < extent)
        {
            address = formal;
            mask = bits;
            return true;
        }
        if (bits < 0 || (ulong)bits >= extent)
            return false;
        if (index is not ILocalReferenceOperation { Local: { RefKind: RefKind.None,
                Type.SpecialType: SpecialType.System_Int32 } } &&
            !(allowExpression && IsPureIntExpression(index))) return false;
        mask = bits;
        return true;
    }

    private static bool TryStripAddressMasks(ref IOperation index, out int bits)
    {
        // Fold built-in int masks around one formal. A sparse mask is a safe
        // range bound for SSA and is materialized as an exact HWIR AND operation.
        bits = -1;
        while (true)
        {
            if (index is IParenthesizedOperation group) { index = group.Operand; continue; }
            if (index is IConversionOperation { OperatorMethod: null, Conversion.IsIdentity: true } identity)
            {
                index = identity.Operand;
                continue;
            }
            if (index is not IBinaryOperation { OperatorKind: BinaryOperatorKind.And, OperatorMethod: null,
                IsLifted: false, Type.SpecialType: SpecialType.System_Int32 } bitwise) break;
            if (bitwise.RightOperand.ConstantValue is { HasValue: true, Value: int right })
            {
                bits &= right;
                index = bitwise.LeftOperand;
            }
            else if (bitwise.LeftOperand.ConstantValue is { HasValue: true, Value: int left })
            {
                bits &= left;
                index = bitwise.RightOperand;
            }
            else return false;
        }
        return true;
    }

    // The mask bounds the result independently of intermediate unchecked
    // arithmetic. Preserve the expression itself in BIR; this proves only its
    // address range. Only built-in widening of simple narrow values may
    // change the input width. Exclude calls, mutable references and faults.
    private static bool IsPureIntExpression(IOperation operation)
    {
        int budget = 64;
        bool Visit(IOperation value, int depth)
        {
            if (--budget < 0 || depth > 16 ||
                value.Type?.SpecialType != SpecialType.System_Int32) return false;
            return value switch
            {
                ILiteralOperation => true,
                ILocalReferenceOperation { Local.RefKind: RefKind.None } => true,
                IParameterReferenceOperation { Parameter.RefKind: RefKind.None } => true,
                IParenthesizedOperation group => Visit(group.Operand, depth + 1),
                IConversionOperation { OperatorMethod: null, IsChecked: false, Conversion: { Exists: true, IsIdentity: true, IsUserDefined: false } } copy =>
                    Visit(copy.Operand, depth + 1),
                IConditionalOperation { IsRef: false, WhenTrue: { } yes, WhenFalse: { } no,
                    Condition: IParameterReferenceOperation { Parameter: { RefKind: RefKind.None,
                        Type.SpecialType: SpecialType.System_Boolean } } or
                        ILocalReferenceOperation { Local: { RefKind: RefKind.None,
                            Type.SpecialType: SpecialType.System_Boolean } } } =>
                    --budget >= 0 && Visit(yes, depth + 1) && Visit(no, depth + 1),
                IConversionOperation promotion when
                    promotion.Operand is IParameterReferenceOperation { Parameter.RefKind: RefKind.None } or
                        ILocalReferenceOperation { Local.RefKind: RefKind.None } &&
                    BehavioralScalarOperationRules.TryGetBuiltInConversion(promotion, out var source, out _, out var kind) &&
                    source.Width is 8 or 16 &&
                    kind == (source.IsSigned ? BehavioralConversionKind.SignExtend : BehavioralConversionKind.ZeroExtend) => true,
                IUnaryOperation { OperatorMethod: null, IsLifted: false,
                    OperatorKind: UnaryOperatorKind.Plus or UnaryOperatorKind.Minus or UnaryOperatorKind.BitwiseNegation } unary
                    when !unary.IsChecked || (unary.OperatorKind == UnaryOperatorKind.Minus
                        ? RoslynScalarOperationFacts.IsSafeCheckedNegation(unary)
                        : RoslynScalarOperationFacts.IsSafeCheckedUnaryIdentity(unary)) =>
                    Visit(unary.Operand, depth + 1),
                IBinaryOperation shift when
                    Behavioral.BehavioralScalarExpressionLowerer.SupportsShiftExpression(shift) =>
                    Visit(shift.LeftOperand, depth + 1) && Visit(shift.RightOperand, depth + 1),
                IBinaryOperation { OperatorMethod: null, IsLifted: false,
                    OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply or
                        BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr } binary
                    when !binary.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedPromotedArithmetic(binary) =>
                    Visit(binary.LeftOperand, depth + 1) && Visit(binary.RightOperand, depth + 1),
                _ => false
            };
        }
        return Visit(operation, 0);
    }
}
