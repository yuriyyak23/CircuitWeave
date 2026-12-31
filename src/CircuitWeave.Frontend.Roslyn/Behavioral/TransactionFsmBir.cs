using System.Collections.Immutable;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal sealed record TransactionBlock(int Ordinal, ImmutableArray<IOperation> Operations,
    IOperation? BranchValue, int? OnTrue, int? OnFalse, bool IsReturn);

internal sealed record TransactionMemoryRegion(IParameterSymbol Parameter,
    ReadOnlyMemory<byte> InitialBytes, SourceMemorySsaReportV1 Report);

internal sealed record TransactionFsmBir(ImmutableArray<TransactionBlock> Blocks, int Entry,
    int MaximumEdges, int IterationBound, ImmutableArray<TransactionMemoryRegion> Regions)
{
    internal ImmutableArray<(SyntaxTree Tree, Microsoft.CodeAnalysis.Text.TextSpan Span)> StepSites { get; init; }
    internal bool IsProvedInductionStep(IOperation op) => IterationBound is > 0 and <= RamLoopBound.IterationLimit &&
        StepSites.Any(site => op.Syntax.SyntaxTree == site.Tree && op.Syntax.Span == site.Span) &&
        StepTarget(op) is { } target && SignedStride(op, target.Local) != 0;

    internal static ILocalReferenceOperation? StepTarget(IOperation op) => op switch
    {
        IIncrementOrDecrementOperation inc => inc.Target as ILocalReferenceOperation,
        IAssignmentOperation assignment => assignment.Target as ILocalReferenceOperation,
        _ => null
    };
    // Normalize only the roles for range analysis. Preserve the actual C#
    // operand order in the projected operations and the executable BIR.
    internal static (IOperation Counter, IOperation Limit, bool Inclusive, bool Descending)? Comparison(IOperation? value)
    {
        if (value is not IBinaryOperation { IsLifted: false, OperatorMethod: null } op) return null;
        if (op.OperatorKind is not (BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual or
            BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual)) return null;
        (IOperation? left, IOperation? right) = op.OperatorKind is BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual
            ? (op.RightOperand, op.LeftOperand) : (op.LeftOperand, op.RightOperand);
        bool inclusive = op.OperatorKind is BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThanOrEqual;
        // Normalize to limit < counter only when the counter is
        // unambiguous. A local on each side keeps the existing SSA path.
        return left is not ILocalReferenceOperation && right is ILocalReferenceOperation
            ? (right, left, inclusive, true) : (left, right, inclusive, false);
    }

    internal static (IOperation Counter, IOperation Limit, bool Inclusive, bool Descending)? LoopComparison(
        BasicBlock? header)
    {
        if (header is null || Comparison(header.BranchValue) is not { } roles) return null;
        if (roles.Descending || roles.Counter is not ILocalReferenceOperation left ||
            roles.Limit is not ILocalReferenceOperation right) return roles;

        // Both locals are header phis. Use the latch direction only to choose
        // roles. The full induction and invariant checks still follow.
        bool descending = false;
        foreach (var edge in header.Predecessors)
        {
            if (edge.Source.Ordinal < header.Ordinal) continue;
            bool decremented = false;
            foreach (var operation in edge.Source.Operations)
            {
                if (operation is not IExpressionStatementOperation statement) continue;
                if (SignedStride(statement.Operation, left.Local) != 0) return roles;
                if (SignedStride(statement.Operation, right.Local) < 0) decremented = true;
            }
            if (!decremented) return roles;
            descending = true;
        }
        return descending ? (right, left, roles.Inclusive, true) : roles;
    }

    // Only the proved latch may lose its checked-overflow guard.
    internal static int SignedStride(IOperation op, ILocalSymbol induction)
    {
        if (StepTarget(op) is not { } target || !SymbolEqualityComparer.Default.Equals(target.Local, induction) ||
            induction.Type.SpecialType != SpecialType.System_Int32) return 0;
        static int Step(IOperation value) => value is { Type.SpecialType: SpecialType.System_Int32,
            ConstantValue: { HasValue: true, Value: int n } } && n != 0 &&
            Math.Abs((long)n) <= RamLoopBound.IterationLimit ? n : 0;
        return op switch
        {
            IIncrementOrDecrementOperation { Kind: OperationKind.Increment, OperatorMethod: null } => 1,
            IIncrementOrDecrementOperation { Kind: OperationKind.Decrement, OperatorMethod: null } => -1,
            ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.Subtract, IsLifted: false,
                OperatorMethod: null, InConversion.IsIdentity: true, OutConversion.IsIdentity: true } sub => -Step(sub.Value),
            ISimpleAssignmentOperation { IsRef: false, Value: IBinaryOperation { OperatorKind: BinaryOperatorKind.Subtract,
                IsLifted: false, OperatorMethod: null, LeftOperand: ILocalReferenceOperation z } sub }
                when SymbolEqualityComparer.Default.Equals(z.Local, induction) => -Step(sub.RightOperand),
            ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.Add, IsLifted: false,
                OperatorMethod: null, InConversion.IsIdentity: true, OutConversion.IsIdentity: true } add => Step(add.Value),
            ISimpleAssignmentOperation { IsRef: false, Value: IBinaryOperation { OperatorKind: BinaryOperatorKind.Add,
                IsLifted: false, OperatorMethod: null, LeftOperand: ILocalReferenceOperation x } sum }
                when SymbolEqualityComparer.Default.Equals(x.Local, induction) => Step(sum.RightOperand),
            ISimpleAssignmentOperation { IsRef: false, Value: IBinaryOperation { OperatorKind: BinaryOperatorKind.Add,
                IsLifted: false, OperatorMethod: null, RightOperand: ILocalReferenceOperation y } sum }
                when SymbolEqualityComparer.Default.Equals(y.Local, induction) => Step(sum.LeftOperand),
            _ => 0
        };
    }

    // C# promotes 8- and 16-bit integers to int before applying the mask.
    // Preserve the conversion in BIR. Only the range proof uses the mask.
    internal static bool TryMaskedBound(IOperation value, out int mask)
    {
        mask = 0;
        if (value is not IBinaryOperation { OperatorKind: BinaryOperatorKind.And,
            OperatorMethod: null, IsLifted: false, Type.SpecialType: SpecialType.System_Int32 } andOp) return false;
        IOperation source = andOp.LeftOperand;
        IOperation literal = andOp.RightOperand;
        if (source.ConstantValue.HasValue) (source, literal) = (literal, source);
        if (literal.ConstantValue is not { HasValue: true, Value: int n } || n < 0 ||
            source is not IParameterReferenceOperation { Parameter: { RefKind: RefKind.None,
                Type.SpecialType: SpecialType.System_Int32 } } && PromotedRange(source) is null)
            return false;
        mask = PromotedRange(source) is { Minimum: 0 } unsigned ? n & unsigned.Maximum : n;
        return true;
    }

    private static (int Minimum, int Maximum)? AffineFormalRange(IOperation value,
        Func<ILocalReferenceOperation, IOperation?> resolveLocal)
    {
        static IOperation Ungroup(IOperation operation)
        {
            while (operation is IParenthesizedOperation group) operation = group.Operand;
            return operation;
        }

        IParameterSymbol? formal = null;
        IParameterSymbol? other = null;
        bool Bind(IParameterSymbol parameter)
        {
            formal ??= parameter;
            if (SymbolEqualityComparer.Default.Equals(formal, parameter)) return true;
            // Narrow parameters reach Bind only through the exact Int32
            // promotion checked by PromotedRange, never through a user cast.
            if (formal.Ordinal == parameter.Ordinal ||
                !SymbolEqualityComparer.Default.Equals(formal.ContainingSymbol, parameter.ContainingSymbol))
                return false;
            other ??= parameter;
            return SymbolEqualityComparer.Default.Equals(other, parameter);
        }
        int remaining = 256;
        static uint PossibleBits(uint? mask, int maximum) => mask ?? (maximum == 0 ? 0u :
            uint.MaxValue >> System.Numerics.BitOperations.LeadingZeroCount((uint)maximum));

        (int Minimum, int Maximum, uint? MayBits)? Range(IOperation operation, int depth, bool allowFullSignedInput = false)
        {
            operation = Ungroup(operation);
            if (depth > 8 || --remaining < 0) return null;
            if (operation is ILocalReferenceOperation local)
                return resolveLocal(local) is { } definition ? Range(definition, depth + 1, allowFullSignedInput) : null;
            if (allowFullSignedInput && operation is IParameterReferenceOperation
                { Parameter: { RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Int32 } parameter })
            {
                if (!Bind(parameter)) return null;
                return (int.MinValue, int.MaxValue, null);
            }
            if (operation is IUnaryOperation { OperatorMethod: null, IsLifted: false,
                    OperatorKind: UnaryOperatorKind.Plus, Type.SpecialType: SpecialType.System_Int32,
                    Operand.Type.SpecialType: SpecialType.System_Int32 } plus)
                return Range(plus.Operand, depth + 1);
            if (operation is IUnaryOperation { OperatorMethod: null, IsLifted: false,
                    Type.SpecialType: SpecialType.System_Int32 } unary &&
                (!unary.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedNegation(unary)) &&
                unary.OperatorKind is UnaryOperatorKind.Minus or UnaryOperatorKind.BitwiseNegation)
            {
                if (Range(unary.Operand, depth + 1,
                        allowFullSignedInput: unary.OperatorKind == UnaryOperatorKind.BitwiseNegation) is not { } unarySource)
                    return null;
                if (unary.OperatorKind == UnaryOperatorKind.BitwiseNegation)
                    return (~unarySource.Maximum, ~unarySource.Minimum, null);
                return unarySource.Minimum == int.MinValue
                    ? null : (-unarySource.Maximum, -unarySource.Minimum, null);
            }
            if (operation is IBinaryOperation
                { OperatorKind: BinaryOperatorKind.RightShift or BinaryOperatorKind.LeftShift or BinaryOperatorKind.UnsignedRightShift,
                  OperatorMethod: null, IsLifted: false, Type.SpecialType: SpecialType.System_Int32 } shift)
            {
                IOperation count = Ungroup(shift.RightOperand);
                bool logical = shift.OperatorKind == BinaryOperatorKind.UnsignedRightShift;
                bool leftShift = shift.OperatorKind == BinaryOperatorKind.LeftShift;
                if (count.ConstantValue is not { HasValue: true, Value: int shiftCount })
                {
                    if (Range(shift.LeftOperand, depth + 1, allowFullSignedInput: true) is not { } dynamicValue ||
                        Range(count, depth + 1, allowFullSignedInput: true) is not { } dynamicCount) return null;
                    var bounds = TransactionLoopBound.DynamicShiftBounds(dynamicValue.Minimum, dynamicValue.Maximum,
                        dynamicCount.Minimum, dynamicCount.Maximum,
                        leftShift ? BehavioralOpcode.ShiftLeft : BehavioralOpcode.ShiftRight, logical);
                    return bounds is { } interval ? (interval.Minimum, interval.Maximum, null) : null;
                }
                int amount = shiftCount & 31;
                if (Range(shift.LeftOperand, depth + 1, allowFullSignedInput: true) is not { } shifted)
                    return null;
                if (amount == 0) return shifted;
                if (logical)
                {
                    uint logicalMinimum = unchecked((uint)shifted.Minimum), logicalMaximum = unchecked((uint)shifted.Maximum);
                    uint? logicalBits = shifted.MayBits >> amount;
                    if (shifted.Minimum < 0 && shifted.Maximum >= 0)
                        return (0, (int)(uint.MaxValue >> amount), logicalBits);
                    return ((int)(logicalMinimum >> amount), (int)(logicalMaximum >> amount), logicalBits);
                }
                uint? nonnegativeBits = shifted.MayBits is <= int.MaxValue ? shifted.MayBits : null;
                if (!leftShift)
                    return (shifted.Minimum >> amount, shifted.Maximum >> amount, nonnegativeBits >> amount);
                long minimum = (long)shifted.Minimum << amount;
                long maximum = (long)shifted.Maximum << amount;
                return minimum >= int.MinValue && maximum <= int.MaxValue
                    ? ((int)minimum, (int)maximum, nonnegativeBits << amount) : null;
            }
            if (operation is IBinaryOperation
                { OperatorKind: BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr,
                  OperatorMethod: null, IsLifted: false, Type.SpecialType: SpecialType.System_Int32 } bitwise &&
                (bitwise.OperatorKind != BinaryOperatorKind.And ||
                    (!Ungroup(bitwise.LeftOperand).ConstantValue.HasValue && !Ungroup(bitwise.RightOperand).ConstantValue.HasValue)))
            {
                IOperation bitwiseLeft = Ungroup(bitwise.LeftOperand), bitwiseRight = Ungroup(bitwise.RightOperand);
                bool bitwiseConstantLeft = bitwiseLeft.ConstantValue is { HasValue: true, Value: int };
                bool bitwiseConstantRight = bitwiseRight.ConstantValue is { HasValue: true, Value: int };
                if (!bitwiseConstantLeft && !bitwiseConstantRight)
                {
                    if (Range(bitwiseLeft, depth + 1) is not { } leftRange ||
                        Range(bitwiseRight, depth + 1) is not { } rightRange) return null;
                    if (bitwise.OperatorKind == BinaryOperatorKind.ExclusiveOr &&
                        leftRange.Maximum < 0 && rightRange.Maximum < 0)
                    {
                        // Complementing both operands preserves XOR. The signed
                        // minima give maxima for the complemented nonnegative intervals.
                        uint xorMask = PossibleBits(null, ~leftRange.Minimum) |
                            PossibleBits(null, ~rightRange.Minimum);
                        return (0, (int)xorMask, xorMask);
                    }
                    bool intersection = bitwise.OperatorKind == BinaryOperatorKind.And;
                    bool leftNonnegative = leftRange.Minimum >= 0, rightNonnegative = rightRange.Minimum >= 0;
                    if (intersection ? !leftNonnegative && !rightNonnegative : !leftNonnegative || !rightNonnegative)
                        return null;
                    uint leftBits = leftNonnegative ? PossibleBits(leftRange.MayBits, leftRange.Maximum) :
                        leftRange.MayBits ?? uint.MaxValue;
                    uint rightBits = rightNonnegative ? PossibleBits(rightRange.MayBits, rightRange.Maximum) :
                        rightRange.MayBits ?? uint.MaxValue;
                    uint combinedBits = intersection ? leftBits & rightBits : leftBits | rightBits;
                    if (combinedBits > int.MaxValue) return null;
                    int combinedUpper = intersection
                        ? Math.Min(Math.Min(leftNonnegative ? leftRange.Maximum : int.MaxValue,
                            rightNonnegative ? rightRange.Maximum : int.MaxValue), (int)combinedBits)
                        : (int)combinedBits;
                    int combinedLower = bitwise.OperatorKind == BinaryOperatorKind.Or
                        ? Math.Max(leftRange.Minimum, rightRange.Minimum) : 0;
                    return (combinedLower, combinedUpper, combinedBits);
                }
                IOperation bitwiseLiteral = bitwiseConstantLeft ? bitwiseLeft : bitwiseRight;
                IOperation bitwiseSource = bitwiseConstantLeft ? bitwiseRight : bitwiseLeft;
                if (bitwiseLiteral.ConstantValue is not { HasValue: true, Value: int bitwiseBits } ||
                    Range(bitwiseSource, depth + 1) is not { } sourceRange) return null;
                if (bitwiseBits < 0)
                {
                    if (bitwise.OperatorKind == BinaryOperatorKind.ExclusiveOr && sourceRange.Maximum < 0)
                    {
                        uint possible = PossibleBits(null, ~sourceRange.Minimum) | (uint)~bitwiseBits;
                        return (0, (int)possible, possible);
                    }
                    if (bitwise.OperatorKind == BinaryOperatorKind.Or && sourceRange.Minimum >= 0)
                        return (bitwiseBits, bitwiseBits | (int)PossibleBits(sourceRange.MayBits, sourceRange.Maximum), null);
                    return null;
                }
                if (sourceRange.Minimum < 0) return null;
                uint bitwiseUpper = PossibleBits(sourceRange.MayBits, sourceRange.Maximum) | (uint)bitwiseBits;
                return bitwiseUpper <= int.MaxValue
                    ? (bitwise.OperatorKind == BinaryOperatorKind.Or ? bitwiseBits : 0, (int)bitwiseUpper, bitwiseUpper) : null;
            }
            if (operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.And,
                    OperatorMethod: null, IsLifted: false, Type.SpecialType: SpecialType.System_Int32 } masked &&
                !TryMaskedBound(masked, out _))
            {
                IOperation operand = Ungroup(masked.LeftOperand), literalMask = Ungroup(masked.RightOperand);
                if (operand.ConstantValue.HasValue) (operand, literalMask) = (literalMask, operand);
                if (literalMask.ConstantValue is not { HasValue: true, Value: int bits }) return null;
                if (bits < 0)
                {
                    // Clearing bits is bounded only after proving the source
                    // nonnegative. Preserve the same formal through the proof.
                    if (Range(operand, depth + 1) is not { Minimum: >= 0 } source) return null;
                    uint mayBits = PossibleBits(source.MayBits, source.Maximum) & unchecked((uint)bits);
                    return (0, Math.Min(source.Maximum, (int)mayBits), mayBits);
                }
                if (Range(operand, depth + 1, allowFullSignedInput: true) is not { } inner) return null;
                if (inner.Minimum < 0) return (0, bits, (uint)bits);
                uint retained = PossibleBits(inner.MayBits, inner.Maximum) & (uint)bits;
                return (0, Math.Min(inner.Maximum, (int)retained), retained);
            }
            if (operation is not IBinaryOperation { OperatorMethod: null, IsLifted: false,
                    Type.SpecialType: SpecialType.System_Int32,
                    OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply } binary ||
                binary.IsChecked && !RoslynScalarOperationFacts.IsSafeCheckedPromotedArithmetic(binary))
            {
                bool hasMask = TryMaskedBound(operation, out int mask);
                if (FormalRange(operation) is not { } primitive ||
                    operation.DescendantsAndSelf().OfType<IParameterReferenceOperation>().SingleOrDefault() is not { } leaf ||
                    !Bind(leaf.Parameter)) return null;
                return (primitive.Minimum, primitive.Maximum, hasMask ? (uint)mask : null);
            }
            IOperation left = Ungroup(binary.LeftOperand), right = Ungroup(binary.RightOperand);
            bool constantLeft = left.ConstantValue is { HasValue: true, Value: int };
            IOperation literal = constantLeft ? left : right;
            if (literal.ConstantValue is not { HasValue: true, Value: int literalAmount })
            {
                if (Range(left, depth + 1) is not { } a || Range(right, depth + 1) is not { } b) return null;
                if (binary.OperatorKind == BinaryOperatorKind.Multiply)
                {
                    var (productMin, productMax) = TransactionLoopBound.ProductBounds(
                        a.Minimum, a.Maximum, b.Minimum, b.Maximum);
                    return productMin >= int.MinValue && productMax <= int.MaxValue
                        ? ((int)productMin, (int)productMax, null) : null;
                }
                long low = binary.OperatorKind == BinaryOperatorKind.Add
                    ? (long)a.Minimum + b.Minimum : (long)a.Minimum - b.Maximum;
                long high = binary.OperatorKind == BinaryOperatorKind.Add
                    ? (long)a.Maximum + b.Maximum : (long)a.Maximum - b.Minimum;
                return low >= int.MinValue && high <= int.MaxValue ? ((int)low, (int)high, null) : null;
            }
            var range = Range(constantLeft ? right : left, depth + 1);
            if (range is not { } operandRange) return null;
            long lo = operandRange.Minimum, hi = operandRange.Maximum;
            (long lower, long upper) = binary.OperatorKind switch
            {
                BinaryOperatorKind.Add => (lo + literalAmount, hi + literalAmount),
                BinaryOperatorKind.Subtract when constantLeft => (literalAmount - hi, literalAmount - lo),
                BinaryOperatorKind.Subtract => (lo - literalAmount, hi - literalAmount),
                BinaryOperatorKind.Multiply => (Math.Min(lo * literalAmount, hi * literalAmount), Math.Max(lo * literalAmount, hi * literalAmount)),
                _ => throw new InvalidOperationException()
            };
            return lower >= int.MinValue && upper <= int.MaxValue ? ((int)lower, (int)upper, null) : null;
        }

        var result = Range(value, 0);
        return result is { } rangeResult
            ? (rangeResult.Minimum, rangeResult.Maximum) : null;
    }

    internal static (int Minimum, int Maximum)? FormalRange(IOperation value)
    {
        if (TryMaskedBound(value, out int mask)) return (0, mask);
        return PromotedRange(value);
    }

    // Use the lowering rule for both implicit promotions and explicit casts.
    // Checked widening is valid only when the complete source domain fits.
    private static (int Minimum, int Maximum)? PromotedRange(IOperation value)
    {
        if (value is not IConversionOperation
                { Type.SpecialType: SpecialType.System_Int32,
                  Operand: IParameterReferenceOperation { Parameter.RefKind: RefKind.None } } conversion ||
            !BehavioralScalarOperationRules.TryGetBuiltInConversion(conversion, out var source, out _, out var kind) ||
            source.Width is not (8 or 16) ||
            kind != (source.IsSigned ? BehavioralConversionKind.SignExtend : BehavioralConversionKind.ZeroExtend))
            return null;
        int sign = source.IsSigned ? 1 << (source.Width - 1) : 0;
        return (-sign, (1 << source.Width) - 1 - sign);
    }

    internal static bool EscapesLocal(ILocalReferenceOperation reference) =>
        reference.Parent is IArgumentOperation { Parameter.RefKind: not RefKind.None } ||
        reference.Parent is ISimpleAssignmentOperation { IsRef: true } ||
        reference.Parent is IVariableInitializerOperation
            { Parent: IVariableDeclaratorOperation { Symbol.RefKind: not RefKind.None } } ||
        reference.Parent is IConditionalOperation { IsRef: true } or IAddressOfOperation ||
        reference.Syntax.Ancestors().Any(node => node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);

    internal static int SourceLimit(BasicBlock[] blocks, BasicBlock conditionBlock,
        CancellationToken cancellationToken)
    {
        if (LoopComparison(conditionBlock) is not { } comparison) return -1;
        // Roslyn stores branch and return expressions outside BasicBlock.Operations.
        // A write there cannot be a standalone latch step or a preheader definition.
        HashSet<ILocalSymbol> branchWrites = new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default);
        foreach (BasicBlock block in blocks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (block.BranchValue is not { } branch) continue;
            foreach (IOperation operation in branch.DescendantsAndSelf())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (StepTarget(operation) is { } target) branchWrites.Add(target.Local);
            }
        }
        if (comparison.Counter is ILocalReferenceOperation counter && branchWrites.Contains(counter.Local))
            return -1;
        IOperation limit = comparison.Limit;
        // Follow unique reaching definitions on the single-entry prefix only.
        // This is a source-side candidate. Derive independently proves every
        // incoming SSA edge (including the backedge) before materialization.
        ControlFlowBranch[] prefix = conditionBlock.Predecessors.Where(p => p.Source.Ordinal < conditionBlock.Ordinal).ToArray();
        HashSet<ILocalSymbol> visitedLimits = new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default);
        while (limit is ILocalReferenceOperation { Local: { RefKind: RefKind.None,
                   Type.SpecialType: SpecialType.System_Int32 } local } && visitedLimits.Add(local))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (branchWrites.Contains(local)) return -1;
            foreach (BasicBlock block in blocks)
            foreach (IOperation operation in block.Operations.SelectMany(op => op.DescendantsAndSelf())
                         .Concat(block.BranchValue?.DescendantsAndSelf() ?? []))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (operation is ILocalReferenceOperation reference &&
                    SymbolEqualityComparer.Default.Equals(reference.Local, local) && EscapesLocal(reference))
                    return -1;
            }
            // A compound update is also a definition, even when the initializer
            // is the only simple assignment in the loop's predecessor graph.
            if (blocks.Any(b => b.Operations.SelectMany(op => op.DescendantsAndSelf()).Any(op =>
                op is ICompoundAssignmentOperation { Target: ILocalReferenceOperation update } &&
                    SymbolEqualityComparer.Default.Equals(update.Local, local) ||
                op is IIncrementOrDecrementOperation { Target: ILocalReferenceOperation step } &&
                    SymbolEqualityComparer.Default.Equals(step.Local, local)))) return -1;
            (BasicBlock Block, IOperation Value)[] definitions = blocks.SelectMany(b => b.Operations.SelectMany(op => op.DescendantsAndSelf())
                .OfType<ISimpleAssignmentOperation>()
                .Where(a => a is { IsRef: false, Target: ILocalReferenceOperation target } &&
                    SymbolEqualityComparer.Default.Equals(target.Local, local))
                .Select(a => (Block: b, a.Value))).Take(2).ToArray();
            if (definitions is not [var definition]) break;
            // All paths reaching the loop must pass through the definition.
            // The only permitted cycle is the separately checked latch.
            if (prefix.Length != 1) return -1;
            Stack<BasicBlock> pending = new Stack<BasicBlock>();
            pending.Push(prefix[0].Source);
            HashSet<BasicBlock> visited = new HashSet<BasicBlock>();
            while (pending.TryPop(out BasicBlock? current))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (current == definition.Block || !visited.Add(current)) continue;
                if (current.Predecessors.IsEmpty) return -1;
                foreach (ControlFlowBranch edge in current.Predecessors)
                {
                    if (edge.Source.Ordinal >= current.Ordinal) return -1;
                    pending.Push(edge.Source);
                }
            }
            limit = definition.Value;
        }
        // Nested affine operands may refer to a local only when its sole
        // definition is an earlier standalone operation in the same block.
        // The independent BIR proof resolves operands within that owner block.
        IOperation? ResolveNestedLocal(ILocalReferenceOperation reference)
        {
            ILocalSymbol local = reference.Local;
            if (local.RefKind != RefKind.None || local.Type.SpecialType != SpecialType.System_Int32 ||
                branchWrites.Contains(local)) return null;
            (BasicBlock Block, int Index, ISimpleAssignmentOperation Assignment)? definition = null;
            (BasicBlock Block, int Index)? use = null;
            foreach (BasicBlock block in blocks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (int index = 0; index <= block.Operations.Length; index++)
                {
                    IOperation? root = index == block.Operations.Length ? block.BranchValue : block.Operations[index];
                    if (root is null) continue;
                    foreach (IOperation op in root.DescendantsAndSelf())
                    {
                        if (ReferenceEquals(op, reference)) use = (block, index);
                        if (op is ILocalReferenceOperation r && SymbolEqualityComparer.Default.Equals(r.Local, local) && EscapesLocal(r))
                            return null;
                        if (op is IAssignmentOperation assignmentTarget && assignmentTarget.Target.DescendantsAndSelf()
                            .OfType<ILocalReferenceOperation>().Any(r => SymbolEqualityComparer.Default.Equals(r.Local, local)) &&
                            StepTarget(op) is null) return null;
                        if (StepTarget(op) is not { } target || !SymbolEqualityComparer.Default.Equals(target.Local, local)) continue;
                        if (definition is not null || op is not ISimpleAssignmentOperation { IsRef: false } assignment ||
                            !(ReferenceEquals(root, op) || root is IExpressionStatementOperation statement &&
                                ReferenceEquals(statement.Operation, op)) || index == block.Operations.Length) return null;
                        definition = (block, index, assignment);
                    }
                }
            }
            return definition is { } d && use is { } u && d.Block == u.Block && d.Index < u.Index
                ? d.Assignment.Value : null;
        }

        // Bound the trip count, not the live comparison. For descending
        // loops even a large unsigned floor is safe if its minimum is known.
        if (limit.ConstantValue is { HasValue: true, Value: int literal })
            return literal is >= 0 and <= RamLoopBound.IterationLimit ? literal : -1;
        // A wide nonnegative mask may be narrowed later or supply a descending floor.
        var range = FormalRange(limit) ?? AffineFormalRange(limit, ResolveNestedLocal);
        if (range is not { } proven) return -1;
        int extremum = comparison.Descending ? proven.Minimum : proven.Maximum;
        return extremum is >= 0 and <= RamLoopBound.IterationLimit ? extremum : -1;
    }

    internal static TransactionFsmBir? Build(ControlFlowGraph graph, IMethodSymbol method,
        IReadOnlyList<TransactionMemoryRegion> regions, out string? refusal,
        CancellationToken cancellationToken, IReadOnlyDictionary<int, int>? memoryBackings = null)
    {
        refusal = null;
        if (graph is null || method is null || regions is null || regions.Count is < 1 or > 4)
        { refusal = "Transaction FSM requires one to four explicit memory regions."; return null; }
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            SyntaxNode? declaration = method.DeclaringSyntaxReferences.SingleOrDefault()?.GetSyntax(cancellationToken);
            if (declaration is not MethodDeclarationSyntax syntax || syntax.Body is null)
            { refusal = "A single ordinary method body is required."; return null; }
            BasicBlock[] blocks = graph.Blocks.Where(b => b.Kind == BasicBlockKind.Block).OrderBy(b => b.Ordinal).ToArray();
            if (blocks.Length is < 1 or > 64 || graph.Blocks.Any(b => b.Kind is not (BasicBlockKind.Entry or BasicBlockKind.Exit or BasicBlockKind.Block)))
            { refusal = "CFG exceeds the transaction BIR block limit or contains unsupported regions."; return null; }
            HashSet<BasicBlock> blockSet = blocks.ToHashSet();
            List<(BasicBlock Source, BasicBlock Target)> backEdges = new List<(BasicBlock Source, BasicBlock Target)>();
            foreach (BasicBlock b in blocks)
            foreach (ControlFlowBranch? edge in new[] { b.FallThroughSuccessor, b.ConditionalSuccessor })
                if (edge?.Destination is { } target && blockSet.Contains(target) && target.Ordinal <= b.Ordinal)
                {
                    if (edge.Semantics != ControlFlowBranchSemantics.Regular)
                    { refusal = "Only regular CFG backedges are supported."; return null; }
                    backEdges.Add((b, target));
                }
            if (backEdges.Count == 0 || backEdges.Any(e => e.Source == e.Target) ||
                backEdges.Select(e => e.Source).Distinct().Count() != backEdges.Count)
            { refusal = "Each bounded loop requires distinct non-self latches."; return null; }
            int entry = graph.Blocks.SingleOrDefault(b => b.Kind == BasicBlockKind.Entry)?
                .FallThroughSuccessor?.Destination?.Ordinal ?? -1;
            if (entry < 0 || !blockSet.Any(b => b.Ordinal == entry))
            { refusal = "CFG entry does not target an executable block."; return null; }
            string MemoryId(int ordinal) => ordinal == entry &&
                !regions[0].Report.Blocks.Any(b => b.Id == $"b{ordinal}") ? "entry" : $"b{ordinal}";
            List<IOperation> allSteps = new List<IOperation>();
            Dictionary<string, string[]> headers = new Dictionary<string, string[]>(StringComparer.Ordinal);
            HashSet<ILocalSymbol> counters = new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default);
            long segments = 1;
            foreach (IGrouping<BasicBlock, (BasicBlock Source, BasicBlock Target)>? group in backEdges.GroupBy(e => e.Target).OrderBy(g => g.Key.Ordinal))
            {
                BasicBlock conditionBlock = group.Key;
                if (LoopComparison(conditionBlock) is not { Counter: ILocalReferenceOperation counter })
                { refusal = "Backedge target must compare a local induction value."; return null; }
                ILocalSymbol inductionSymbol = counter.Local;
                int limit = SourceLimit(blocks, conditionBlock, cancellationToken);
                if (limit < 0)
                { refusal = $"Loop requires a proved nonnegative comparison extremum from a constant or one bounded input (at most {RamLoopBound.TripCapacity(blocks.Length)} trips across {blocks.Length} CFG blocks)."; return null; }
                ControlFlowBranch[] preheaders = conditionBlock.Predecessors.Where(p =>
                    p.Source.Kind == BasicBlockKind.Block && !group.Any(back =>
                        back.Source.Ordinal == p.Source.Ordinal && back.Target.Ordinal == conditionBlock.Ordinal)).ToArray();
                int InitialValue(IOperation op) => op switch
                {
                    IVariableDeclaratorOperation d when SymbolEqualityComparer.Default.Equals(d.Symbol, inductionSymbol) &&
                        d.Initializer?.Value.ConstantValue is { HasValue: true, Value: int n } => n,
                    ISimpleAssignmentOperation { IsRef: false,
                        Target: ILocalReferenceOperation target, Value.ConstantValue: { HasValue: true, Value: int n } }
                        when SymbolEqualityComparer.Default.Equals(target.Local, inductionSymbol) => n,
                    _ => -1
                };
                bool IsInitializer(IOperation op) => InitialValue(op) >= 0;
                if (preheaders.Length != 1 || conditionBlock.Predecessors.Length != preheaders.Length + group.Count())
                {
                    refusal = "RAM loop requires one executable preheader and only proved latch edges at the header.";
                    return null;
                }
                if (inductionSymbol is null || inductionSymbol.Type.SpecialType != SpecialType.System_Int32 ||
                    preheaders[0].Source.Operations.SelectMany(Flatten).Count(IsInitializer) != 1)
                { refusal = "Induction local must be an int initialized to a nonnegative constant on its preheader."; return null; }
                static IEnumerable<IOperation> Flatten(IOperation operation)
                { yield return operation; foreach (IOperation child in operation.ChildOperations) foreach (IOperation nested in Flatten(child)) yield return nested; }
                if (blocks.SelectMany(b => b.Operations.SelectMany(Flatten)
                    .Concat(b.BranchValue is { } branch ? Flatten(branch) : []))
                    .OfType<ILocalReferenceOperation>()
                    .Where(r => SymbolEqualityComparer.Default.Equals(r.Local, inductionSymbol))
                    .Any(EscapesLocal))
                { refusal = "Induction local escapes through a reference or capture."; return null; }
                bool AtStep(IOperation op) => op.Parent is IExpressionStatementOperation && SignedStride(op, inductionSymbol) != 0;
                if (blocks.Any(b => b.Operations.SelectMany(Flatten).Any(op =>
                    (op is ICompoundAssignmentOperation { Target: ILocalReferenceOperation update } &&
                        SymbolEqualityComparer.Default.Equals(update.Local, inductionSymbol) ||
                     op is ISimpleAssignmentOperation assignment && assignment.Target is ILocalReferenceOperation assigned &&
                        SymbolEqualityComparer.Default.Equals(assigned.Local, inductionSymbol) &&
                        (b.Ordinal != preheaders[0].Source.Ordinal || !IsInitializer(assignment)) ||
                     op is IIncrementOrDecrementOperation { Target: ILocalReferenceOperation incremented } &&
                        SymbolEqualityComparer.Default.Equals(incremented.Local, inductionSymbol)) &&
                    !(group.Any(e => e.Source == b) && AtStep(op)))))
                { refusal = "Induction local has an unsupported or additional mutation."; return null; }
                IOperation[][] steps = group.Select(e => e.Source.Operations.SelectMany(Flatten).Where(AtStep).ToArray()).ToArray();
                if (steps.Any(row => row.Length != 1) ||
                    steps.Select(row => SignedStride(row[0], inductionSymbol)).Distinct().Count() != 1)
                { refusal = "Each latch must perform the same standalone induction step."; return null; }
                IOperation step = steps[0][0];
                int start = InitialValue(preheaders[0].Source.Operations.SelectMany(Flatten).Single(IsInitializer));
                (IOperation Counter, IOperation Limit, bool Inclusive, bool Descending) comparison = LoopComparison(conditionBlock)!.Value;
                int stride = SignedStride(step, inductionSymbol);
                if ((stride < 0) != comparison.Descending)
                { refusal = "Induction step does not progress towards the proved limit."; return null; }
                int trips = RamInductionRange.FromComparison(start, stride, limit, comparison.Inclusive).Trips(blocks.Length);
                if (trips == 0)
                { refusal = "Induction range is empty or exceeds the transaction edge budget."; return null; }
                string headerId = MemoryId(conditionBlock.Ordinal);
                string[] latchIds = group.Select(e => MemoryId(e.Source.Ordinal)).ToArray();
                headers.Add(headerId, latchIds);
                if (!counters.Add(inductionSymbol))
                { refusal = "Loop headers must have independent induction locals."; return null; }
                segments *= trips + 1L;
                if (segments > RamLoopBound.TripCapacity(blocks.Length) + 1L)
                { refusal = "Combined loop bounds exceed the transaction edge budget."; return null; }
                allSteps.AddRange(steps.Select(row => row[0]));
            }
            int bound = (int)segments - 1;
            if (!ValidateRegions(graph, method, regions, entry, headers,
                    cancellationToken, memoryBackings, out refusal)) return null;
            ImmutableArray<TransactionBlock>.Builder result = ImmutableArray.CreateBuilder<TransactionBlock>(blocks.Length);
            foreach (BasicBlock b in blocks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int? targetId(ControlFlowBranch? edge) => edge?.Destination is { } d && blockSet.Contains(d) ? d.Ordinal : null;
                if (new[] { b.FallThroughSuccessor, b.ConditionalSuccessor }.Any(e => e is not null &&
                    e!.Semantics != ControlFlowBranchSemantics.Regular && e.Destination?.Kind != BasicBlockKind.Exit))
                { refusal = "Non-regular jumps are unsupported."; return null; }
                bool isReturn = b.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Return ||
                    b.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Return;
                result.Add(new(b.Ordinal, b.Operations.ToImmutableArray(), b.BranchValue,
                    b.ConditionKind == ControlFlowConditionKind.WhenTrue ? targetId(b.ConditionalSuccessor) : targetId(b.FallThroughSuccessor),
                    b.ConditionKind == ControlFlowConditionKind.WhenTrue ? targetId(b.FallThroughSuccessor) : targetId(b.ConditionalSuccessor), isReturn));
            }
            return new(result.MoveToImmutable(), entry, RamLoopBound.EdgeCeiling(bound, blocks.Length), bound,
                regions.ToImmutableArray()) { StepSites = [.. allSteps.Select(op => (op.Syntax.SyntaxTree, op.Syntax.Span))] };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException)
        { refusal = ex.Message; return null; }
    }

    private static bool ValidateRegions(ControlFlowGraph graph, IMethodSymbol method,
        IReadOnlyList<TransactionMemoryRegion> regions, int entryOrdinal, Dictionary<string, string[]> headers,
        CancellationToken cancellationToken, IReadOnlyDictionary<int, int>? memoryBackings, out string? refusal)
    {
        refusal = null;
        HashSet<IParameterSymbol> parameters = new HashSet<IParameterSymbol>(SymbolEqualityComparer.Default);
        HashSet<int> ordinals = new HashSet<int>();
        HashSet<string> regionIds = new HashSet<string>(StringComparer.Ordinal);
        string? symbolDigest = null;
        int[] memoryOrdinals = method.Parameters.Where(parameter => parameter.Type is IArrayTypeSymbol
            { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte }).Select(parameter => parameter.Ordinal).ToArray();
        if (memoryBackings is not null)
        {
            if (memoryOrdinals.Length is < 2 or > 4 || !memoryBackings.Keys.ToHashSet().SetEquals(memoryOrdinals) ||
                memoryBackings.Any(pair => pair.Value > pair.Key ||
                    !memoryBackings.TryGetValue(pair.Value, out int first) || first != pair.Value))
            { refusal = "Every shared array must map directly to its first backing formal."; return false; }
            memoryOrdinals = memoryOrdinals.Where(id => memoryBackings[id] == id).ToArray();
        }
        if (!memoryOrdinals.ToHashSet().SetEquals(regions.Select(region => region?.Parameter.Ordinal ?? -1)))
        { refusal = "Every byte-array state parameter must have exactly one explicit memory region."; return false; }
        foreach (TransactionMemoryRegion? region in regions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int imageLength = region?.InitialBytes.Length ?? 0;
            if (region is null || region.Parameter is null || region.Report is null || !RamAllocationPlan.SupportsBankDepth(imageLength) ||
                !parameters.Add(region.Parameter) || !ordinals.Add(region.Parameter.Ordinal) ||
                !SymbolEqualityComparer.Default.Equals(method.Parameters.ElementAtOrDefault(region.Parameter.Ordinal), region.Parameter) ||
                region.Parameter.Type is not IArrayTypeSymbol { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte } ||
                !region.Report.Analysis.Accepted || region.Report.ParameterOrdinal != region.Parameter.Ordinal ||
                !StringComparer.Ordinal.Equals(region.Report.ParameterSymbol,
                    region.Parameter.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)) ||
                string.IsNullOrWhiteSpace(region.Report.SymbolDigest) || string.IsNullOrWhiteSpace(region.Report.RegionId) ||
                symbolDigest is not null && !StringComparer.Ordinal.Equals(symbolDigest, region.Report.SymbolDigest) ||
                !regionIds.Add(region.Report.RegionId))
            { refusal = "Memory region pin, parameter ordinal, or accepted SSA report is invalid or duplicated."; return false; }

            SourceMemorySsaReportV1 report = region.Report;
            symbolDigest ??= report.SymbolDigest;
            BasicBlock[] sourceBlocks = graph.Blocks.Where(b => b.Kind == BasicBlockKind.Block).OrderBy(b => b.Ordinal).ToArray();
            BasicBlock? first = graph.Blocks.SingleOrDefault(b => b.Kind == BasicBlockKind.Entry)?.FallThroughSuccessor?.Destination;
            if (first is null || first.Kind != BasicBlockKind.Block)
            { refusal = "CFG has no executable entry for memory topology validation."; return false; }
            bool explicitEntry = first.Predecessors.Length > 1;
            Dictionary<BasicBlock, string> ids = sourceBlocks.ToDictionary(b => b, b => !explicitEntry && ReferenceEquals(b, first)
                ? "entry" : "b" + b.Ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Dictionary<string, HashSet<string>> expectedPred = ids.Values.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
            Dictionary<string, HashSet<string>> expectedSucc = ids.Values.ToDictionary(id => id, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
            HashSet<BasicBlock> exits = new HashSet<BasicBlock>();
            foreach (BasicBlock block in sourceBlocks)
            foreach (ControlFlowBranch? edge in new[] { block.FallThroughSuccessor, block.ConditionalSuccessor })
            {
                if (edge is null) continue;
                if (edge.Destination?.Kind == BasicBlockKind.Exit &&
                    (edge.Semantics == ControlFlowBranchSemantics.Return ||
                     method.ReturnsVoid && edge.Semantics == ControlFlowBranchSemantics.Regular)) exits.Add(block);
                else if (edge.Semantics == ControlFlowBranchSemantics.Regular && edge.Destination is { } target && ids.ContainsKey(target))
                { expectedSucc[ids[block]].Add(ids[target]); expectedPred[ids[target]].Add(ids[block]); }
                else
                { refusal = "Roslyn CFG contains an edge that memory analysis would refuse."; return false; }
            }
            if (entryOrdinal != first.Ordinal || graph.Blocks.SingleOrDefault(b => b.Kind == BasicBlockKind.Entry) is not { } cfgEntry ||
                cfgEntry.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
                cfgEntry.FallThroughSuccessor.Destination != first ||
                first.Predecessors.Count(edge => edge.Source == cfgEntry) != 1 ||
                sourceBlocks.Any(block => !block.Predecessors.Select(edge => edge.Source)
                    .Where(ids.ContainsKey).Select(source => ids[source]).ToHashSet(StringComparer.Ordinal)
                    .SetEquals(expectedPred[ids[block]])))
            { refusal = "Roslyn predecessor edges do not exactly match the analyzed memory topology."; return false; }
            bool explicitExit = exits.Any(b => expectedSucc[ids[b]].Count != 0);
            if (explicitEntry)
            {
                expectedPred.Add("entry", new(StringComparer.Ordinal));
                expectedSucc.Add("entry", new HashSet<string>(StringComparer.Ordinal) { ids[first] });
                expectedPred[ids[first]].Add("entry");
            }
            if (explicitExit)
            {
                expectedPred.Add("exit", exits.Where(b => expectedSucc[ids[b]].Count != 0)
                    .Select(b => ids[b]).ToHashSet(StringComparer.Ordinal));
                expectedSucc.Add("exit", new(StringComparer.Ordinal));
                foreach (BasicBlock block in exits.Where(b => expectedSucc[ids[b]].Count != 0))
                    expectedSucc[ids[block]].Add("exit");
            }
            Dictionary<string, HwMemoryEffectBlockV1> reportBlocks = report.Blocks.ToDictionary(b => b.Id, StringComparer.Ordinal);
            if (reportBlocks.Count != report.Blocks.Count || reportBlocks.Count != expectedPred.Count ||
                expectedPred.Keys.Any(id => !reportBlocks.ContainsKey(id)) ||
                expectedPred.Any(pair => !reportBlocks[pair.Key].Predecessors.ToHashSet(StringComparer.Ordinal).SetEquals(pair.Value)) ||
                expectedSucc.Any(pair => !reportBlocks[pair.Key].Successors.ToHashSet(StringComparer.Ordinal).SetEquals(pair.Value)) ||
                !report.Analysis.EntryVersions.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(expectedPred.Keys) ||
                !report.Analysis.ExitVersions.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(expectedPred.Keys))
            { refusal = "Memory SSA topology does not exactly match the Roslyn CFG, including synthetic entry and exit blocks."; return false; }

            Dictionary<string, HwMemoryVersionPhiV1> phis = report.Analysis.Phis.ToDictionary(phi => phi.BlockId, StringComparer.Ordinal);
            if (phis.Count != report.Analysis.Phis.Count || phis.Values.Any(phi => !reportBlocks.ContainsKey(phi.BlockId)))
            { refusal = "Memory SSA contains duplicate or orphan phi nodes."; return false; }
            foreach (string id in expectedPred.Keys)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string[] preds = expectedPred[id].ToArray();
                string[] incomingVersions = preds.Select(pred => report.Analysis.ExitVersions[pred]).Distinct(StringComparer.Ordinal).ToArray();
                bool isLoopHeader = headers.ContainsKey(id);
                bool needsPhi = isLoopHeader || incomingVersions.Length > 1;
                if (needsPhi)
                {
                    if (!phis.TryGetValue(id, out HwMemoryVersionPhiV1? phi) ||
                        !phi.IncomingByPredecessor.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(preds) ||
                        phi.IncomingByPredecessor.Any(pair => !report.Analysis.ExitVersions.TryGetValue(pair.Key, out string? actual) || actual != pair.Value) ||
                        !StringComparer.Ordinal.Equals(report.Analysis.EntryVersions[id], phi.Id))
                    { refusal = "A memory join phi does not bind exactly every predecessor's actual exit version."; return false; }
                }
                else
                {
                    if (phis.ContainsKey(id) || incomingVersions.Length == 1 && report.Analysis.EntryVersions[id] != incomingVersions[0] ||
                        preds.Length == 0 && id != "entry")
                    { refusal = "A memory join omits or invents a phi, or fails to inherit its identical incoming version."; return false; }
                }
            }
            if (report.Analysis.EntryVersions["entry"] != "mem_v0" ||
                phis.Values.Any(phi => phi.Id != "mem_phi_" + phi.BlockId))
            { refusal = "Memory SSA has an invalid initial or phi version."; return false; }

            Dictionary<string, HwMemorySsaAccessV1> versionsByAccess = report.Analysis.Accesses.ToDictionary(access => access.AccessId, StringComparer.Ordinal);
            foreach (HwMemoryEffectBlockV1 block in report.Blocks)
            {
                string current = report.Analysis.EntryVersions[block.Id];
                foreach (HwMemoryAccessV1? effect in block.Accesses.OrderBy(effect => effect.SequenceOrder))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    bool write = effect.Kind == HwMemoryAccessKind.Write;
                    string next = write ? "mem_write_" + effect.Id : current;
                    if (!versionsByAccess.Remove(effect.Id, out HwMemorySsaAccessV1? access) ||
                        access.BlockId != block.Id || access.VersionBefore != current || access.VersionAfter != next ||
                        access.ObservedVersion != (write ? null : current))
                    { refusal = "Memory SSA access versions do not match the ordered effects."; return false; }
                    current = next;
                }
                if (report.Analysis.ExitVersions[block.Id] != current)
                { refusal = "Memory SSA exit version does not match the final block effect."; return false; }
            }
            if (versionsByAccess.Count != 0)
            { refusal = "Memory SSA contains unbound effects."; return false; }
            foreach ((string? headerId, string[]? latchIds) in headers)
            if (!expectedPred.TryGetValue(headerId, out HashSet<string>? headerPreds) ||
                !phis.TryGetValue(headerId, out HwMemoryVersionPhiV1? loopPhi) ||
                latchIds.Any(latch => !headerPreds.Contains(latch) ||
                    !loopPhi.IncomingByPredecessor.TryGetValue(latch, out string? incoming) ||
                    !report.Analysis.ExitVersions.TryGetValue(latch, out string? version) || incoming != version))
            { refusal = "Loop header phi does not bind every exact latch exit version."; return false; }
        }
        return true;
    }
}
