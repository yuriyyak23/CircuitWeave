using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    private readonly record struct CopyCountRange(int Minimum, int Maximum)
    {
        internal static CopyCountRange Hull(CopyCountRange left, CopyCountRange right) =>
            new(Math.Min(left.Minimum, right.Minimum), Math.Max(left.Maximum, right.Maximum));

        internal static CopyCountRange? Join(CopyCountRange? left, CopyCountRange? right) =>
            left is { } a && right is { } b ? Hull(a, b) : left ?? right;
    }

    private sealed class CopyCountFrame
    {
        internal Dictionary<ISymbol, int> Maximums { get; }
        internal Dictionary<ISymbol, int> Minimums { get; }

        internal CopyCountFrame() : this(new(SymbolEqualityComparer.Default), new(SymbolEqualityComparer.Default)) { }

        internal CopyCountFrame(Dictionary<ISymbol, int> maximums, Dictionary<ISymbol, int> minimums)
        {
            Maximums = maximums;
            Minimums = minimums;
        }

        internal CopyCountFrame(CopyCountFrame source) :
            this(new(source.Maximums, SymbolEqualityComparer.Default), new(source.Minimums, SymbolEqualityComparer.Default)) { }

        internal bool TryGetValue(ISymbol symbol, out CopyCountRange range)
        {
            range = default;
            if (!Maximums.TryGetValue(symbol, out int maximum)) return false;
            range = new(Minimums.GetValueOrDefault(symbol), maximum);
            return true;
        }

        internal void Set(ISymbol symbol, CopyCountRange range)
        {
            Maximums[symbol] = range.Maximum;
            Minimums[symbol] = range.Minimum;
        }

        internal void Remove(ISymbol symbol)
        {
            Maximums.Remove(symbol);
            Minimums.Remove(symbol);
        }
    }

    private static bool IsRegionAncestor(ControlFlowRegion ancestor, ControlFlowRegion region)
    {
        for (ControlFlowRegion? current = region; current is not null; current = current.EnclosingRegion)
            if (ReferenceEquals(current, ancestor)) return true;
        return false;
    }

    private static bool TryIntegralShape(ITypeSymbol? type, out int width, out bool signed)
    {
        (width, signed) = type?.SpecialType switch
        {
            SpecialType.System_Byte => (8, false),
            SpecialType.System_SByte => (8, true),
            SpecialType.System_Int16 => (16, true),
            SpecialType.System_UInt16 or SpecialType.System_Char => (16, false),
            SpecialType.System_Int32 => (32, true),
            SpecialType.System_UInt32 => (32, false),
            _ => (0, false)
        };
        return width != 0;
    }

    // Facts are represented as possible one-bits after conversion to Int32.
    // Narrow stores truncate, then extend the possible sign bit when signed.
    private static uint NormalizeIntegralMask(uint bits, ITypeSymbol? type)
    {
        if (!TryIntegralShape(type, out int width, out bool signed)) return uint.MaxValue;
        if (width == 32) return bits;
        uint lowMask = (1u << width) - 1;
        bits &= lowMask;
        if (signed && (bits & (1u << (width - 1))) != 0)
            bits |= ~lowMask;
        return bits;
    }

    private static bool TryConstantMask(IOperation value, out uint bits)
    {
        bits = 0;
        if (!value.ConstantValue.HasValue || value.ConstantValue.Value is null ||
            !TryIntegralShape(value.Type, out _, out _)) return false;
        bits = value.ConstantValue.Value switch
        {
            sbyte n => unchecked((uint)n),
            byte n => n,
            short n => unchecked((uint)n),
            ushort n => n,
            char n => n,
            int n => unchecked((uint)n),
            uint n => n,
            _ => uint.MaxValue
        };
        return value.ConstantValue.Value is sbyte or byte or short or ushort or char or int or uint;
    }

    // A bitwise union can exceed the numeric bound (for example 8 | 16).
    // Keep independently proved count bounds across the same capture edges.
    private readonly record struct IndexCaptureFact(uint Bits, int? Upper, int? Lower, ulong? Cells, uint Counts)
    {
        internal IndexCaptureFact Merge(IndexCaptureFact other) => new(Bits | other.Bits,
            Upper is int a && other.Upper is int b ? Math.Max(a, b) : null,
            Lower is int c && other.Lower is int d ? Math.Min(c, d) : null,
            Cells is ulong left && other.Cells is ulong right ? left | right : null, Counts | other.Counts);
    }

    // Re-evaluating an expression from the post-scan facts is valid only when
    // none of its operands can change a local during evaluation.
    private static bool PureIndexValue(IOperation? value, Func<IInvocationOperation, bool>? pureCall = null,
        Func<CaptureId, bool>? captured = null) => value switch
    {
        { ConstantValue: { HasValue: true, Value: sbyte or byte or short or ushort or char or int or uint } } => true,
        ILiteralOperation => true,
        IFlowCaptureReferenceOperation { Type.SpecialType: SpecialType.System_Int32 or SpecialType.System_UInt32 } reference =>
            captured?.Invoke(reference.Id) == true,
        ILocalReferenceOperation { Local.RefKind: RefKind.None } => true,
        IParameterReferenceOperation { Parameter.RefKind: RefKind.None } => true,
        IFieldReferenceOperation { Field.IsConst: true, Instance: null } => true,
        IParenthesizedOperation group => PureIndexValue(group.Operand, pureCall, captured),
        IConversionOperation { OperatorMethod: null } conversion
            when conversion.Conversion.Exists && TryIntegralShape(conversion.Type, out _, out _) &&
                         TryIntegralShape(conversion.Operand.Type, out _, out _) &&
                 (conversion.Conversion.IsIdentity || conversion.Conversion.IsNumeric) &&
                 (!conversion.IsChecked || RoslynScalarOperationFacts.IsScalarIdentityConversion(conversion) ||
                     Behavioral.BehavioralScalarOperationRules.TryGetBuiltInConversion(
                     conversion, out _, out _, out _)) =>
            PureIndexValue(conversion.Operand, pureCall, captured),
        IUnaryOperation { OperatorMethod: null, IsLifted: false,
            OperatorKind: UnaryOperatorKind.Plus or UnaryOperatorKind.BitwiseNegation } unary
            when (!unary.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedUnaryIdentity(unary)) &&
                 TryIntegralShape(unary.Type, out _, out _) &&
                 SymbolEqualityComparer.Default.Equals(unary.Operand.Type, unary.Type) =>
            PureIndexValue(unary.Operand, pureCall, captured),
        IUnaryOperation { OperatorMethod: null, IsLifted: false,
            OperatorKind: UnaryOperatorKind.Minus, Type.SpecialType: SpecialType.System_Int32 } negate
            when SymbolEqualityComparer.Default.Equals(negate.Operand.Type, negate.Type) &&
                 (!negate.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedNegation(negate)) =>
            PureIndexValue(negate.Operand, pureCall, captured),
        IBinaryOperation checkedIdentity
            when RoslynScalarOperationFacts.TryGetSafeCheckedArithmeticIdentity(checkedIdentity, out _) =>
            PureIndexValue(checkedIdentity.LeftOperand, pureCall, captured),
        IBinaryOperation nonnegativeDivision
            when RoslynScalarOperationFacts.TryNonnegativePowerOfTwoDivisor(nonnegativeDivision, out _) =>
            PureIndexValue(nonnegativeDivision.LeftOperand, pureCall, captured) &&
            PureIndexValue(nonnegativeDivision.RightOperand, pureCall, captured),
        IBinaryOperation checkedDivision
            when RoslynScalarOperationFacts.IsSafeCheckedConstantDivisionOrRemainder(checkedDivision) =>
            PureIndexValue(checkedDivision.LeftOperand, pureCall, captured),
        IBinaryOperation checkedShift
            when Behavioral.BehavioralScalarExpressionLowerer.SupportsShiftExpression(checkedShift) =>
            PureIndexValue(checkedShift.LeftOperand, pureCall, captured) && PureIndexValue(checkedShift.RightOperand, pureCall, captured),
        IBinaryOperation finiteDivision
            when finiteDivision.OperatorMethod is null && !finiteDivision.IsChecked && !finiteDivision.IsLifted &&
                 finiteDivision.OperatorKind is (BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder) &&
                 finiteDivision.Type?.SpecialType is (SpecialType.System_Int32 or SpecialType.System_UInt32) &&
                 SymbolEqualityComparer.Default.Equals(finiteDivision.LeftOperand.Type, finiteDivision.Type) &&
                 SymbolEqualityComparer.Default.Equals(finiteDivision.RightOperand.Type, finiteDivision.Type) =>
            PureIndexValue(finiteDivision.LeftOperand, pureCall, captured) &&
            PureIndexValue(finiteDivision.RightOperand, pureCall, captured),
        IBinaryOperation { OperatorMethod: null, IsLifted: false,
            Type.SpecialType: SpecialType.System_Int32 or SpecialType.System_UInt32,
            OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply or
                BinaryOperatorKind.And or
                BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr } binary
            when !binary.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedIntegralBitwise(binary) ||
                 RoslynScalarOperationFacts.IsSafeCheckedPromotedArithmetic(binary) =>
            PureIndexValue(binary.LeftOperand, pureCall, captured) && PureIndexValue(binary.RightOperand, pureCall, captured),
        IInvocationOperation call when pureCall?.Invoke(call) == true =>
            call.Arguments.All(argument => PureIndexValue(argument.Value, pureCall, captured)),
        IConditionalOperation { IsRef: false, WhenTrue: { } yes, WhenFalse: { } no } choice
            when Behavioral.BehavioralScalarExpressionLowerer.ConditionalArmsMatch(choice) &&
                 Behavioral.OwnedScalarExpressions.Total(choice.Condition) =>
            PureIndexValue(yes, pureCall, captured) && PureIndexValue(no, pureCall, captured),
        _ => false
    };

    // Resolve the value reaching a local index, not the first assignment to its name.
    // Each bit in a fact may be one. OR joins all incoming paths, including the latch.
    private static Dictionary<IOperation, uint> LocalIndexMasks(BasicBlock[] blocks, BasicBlock entry,
        Dictionary<BasicBlock, HashSet<BasicBlock>> successors, CancellationToken token, Compilation compilation,
        IReadOnlyDictionary<IMethodSymbol, IOperation>? helpers,
        out Dictionary<IOperation, int> upperBounds, out Dictionary<IOperation, ulong> finiteCells)
    {
        IOperation? HelperBody(IInvocationOperation call) =>
            call.Instance is null && call.TargetMethod is { IsStatic: true, IsGenericMethod: false } method &&
            SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, compilation.Assembly) &&
            SymbolEqualityComparer.Default.Equals(call.Type, method.ReturnType) &&
            helpers is not null && helpers.TryGetValue(method, out var body) &&
            (body is IBlockOperation || SymbolEqualityComparer.Default.Equals(body.Type, method.ReturnType))
                ? body : null;
        bool IsOwnedHelper(IInvocationOperation call) => HelperBody(call) is not null;

        Dictionary<IOperation, uint> uses = new Dictionary<IOperation, uint>(ReferenceEqualityComparer.Instance);
        // A selector must retain its value throughout the graph. Locals also
        // require an acyclic graph so their initializers cannot run again.
        Dictionary<CaptureId, (ISymbol Selector, ulong TrueCells, ulong FalseCells)> correlatedCaptures = new();
        HashSet<ISymbol> unstableSelectors = new(SymbolEqualityComparer.Default);
        bool acyclicSelectors = true;
        bool safeSelectors = true;
        int selectorBudget = 8192;
        Dictionary<CaptureId, int> captureDefinitions = new();
        foreach (BasicBlock block in blocks)
        {
            token.ThrowIfCancellationRequested();
            if (new[] { block.FallThroughSuccessor, block.ConditionalSuccessor }
                .Any(edge => edge?.Destination is { } destination && destination.Ordinal <= block.Ordinal)) acyclicSelectors = false;
            IEnumerable<IOperation> roots = block.Operations;
            if (block.BranchValue is { } branchValue) roots = roots.Append(branchValue);
            foreach (IOperation root in roots)
            foreach (IOperation operation in root.DescendantsAndSelf())
            {
                token.ThrowIfCancellationRequested();
                if (--selectorBudget < 0) { safeSelectors = false; break; }
                if (operation is IFlowCaptureOperation capture)
                    captureDefinitions[capture.Id] = captureDefinitions.GetValueOrDefault(capture.Id) + 1;
                if (operation is IAnonymousFunctionOperation or ILocalFunctionOperation or IDelegateCreationOperation or
                    IAddressOfOperation or IDynamicInvocationOperation or IDynamicIndexerAccessOperation or
                    IDynamicMemberReferenceOperation or IDynamicObjectCreationOperation or IFunctionPointerInvocationOperation or
                    ISimpleAssignmentOperation { IsRef: true } or IConditionalOperation { IsRef: true } or
                    IVariableDeclaratorOperation { Symbol.RefKind: not RefKind.None } or
                    IInvocationOperation { TargetMethod.MethodKind: MethodKind.LocalFunction or MethodKind.DelegateInvoke }) safeSelectors = false;
                IOperation? written = operation switch
                {
                    IAssignmentOperation assignment => assignment.Target,
                    IIncrementOrDecrementOperation update => update.Target,
                    IArgumentOperation { Parameter.RefKind: not RefKind.None } argument => argument.Value,
                    _ => null
                };
                void MarkWrite(IOperation location, int depth)
                {
                    if (--selectorBudget < 0 || depth > 32) { safeSelectors = false; return; }
                    switch (location)
                    {
                        case ILocalReferenceOperation local: unstableSelectors.Add(local.Local); break;
                        case IParameterReferenceOperation parameter: unstableSelectors.Add(parameter.Parameter); break;
                        case IFlowCaptureReferenceOperation: safeSelectors = false; break;
                        case IParenthesizedOperation group: MarkWrite(group.Operand, depth + 1); break;
                        case IConversionOperation conversion: MarkWrite(conversion.Operand, depth + 1); break;
                        case ITupleOperation tuple:
                            foreach (IOperation element in tuple.Elements) MarkWrite(element, depth + 1);
                            break;
                        case IDeclarationExpressionOperation declaration: MarkWrite(declaration.Expression, depth + 1); break;
                    }
                }
                if (written is not null) MarkWrite(written, 0);
            }
        }
        (ISymbol Symbol, bool Inverted)? Selector(IOperation? value)
        {
            if (!safeSelectors) return null;
            bool inverted = false;
            while (value is IParenthesizedOperation or IUnaryOperation)
            {
                if (--selectorBudget < 0) return null;
                if (value is IParenthesizedOperation group) value = group.Operand;
                else if (value is IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null,
                             IsLifted: false, Type.SpecialType: SpecialType.System_Boolean } negatedSelector)
                { inverted = !inverted; value = negatedSelector.Operand; }
                else return null;
            }
            ISymbol? symbol = value switch
            {
                ILocalReferenceOperation { Local: { RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Boolean } } local => local.Local,
                IParameterReferenceOperation { Parameter: { RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Boolean } } parameter => parameter.Parameter,
                _ => null
            };
            return symbol is not null && (acyclicSelectors || symbol is IParameterSymbol) &&
                !unstableSelectors.Contains(symbol) ? (symbol, inverted) : null;
        }
        if (safeSelectors)
        foreach (BasicBlock block in blocks)
        {
            token.ThrowIfCancellationRequested();
            if (Selector(block.BranchValue) is not { } selector || block.ConditionKind == ControlFlowConditionKind.None ||
                block.ConditionalSuccessor?.Destination is not { } conditional || block.FallThroughSuccessor?.Destination is not { } fall ||
                conditional == fall || conditional.Predecessors.Length != 1 || fall.Predecessors.Length != 1 ||
                conditional.BranchValue is not null || fall.BranchValue is not null ||
                conditional.Operations is not [IFlowCaptureOperation first] || fall.Operations is not [IFlowCaptureOperation second] ||
                !first.Id.Equals(second.Id) || captureDefinitions.GetValueOrDefault(first.Id) != 2 ||
                conditional.FallThroughSuccessor?.Destination is not { } join || fall.FallThroughSuccessor?.Destination != join ||
                !TryConstantMask(first.Value, out uint firstBits) || firstBits >= 64 ||
                !TryConstantMask(second.Value, out uint secondBits) || secondBits >= 64) continue;
            bool conditionalTrue = block.ConditionKind == ControlFlowConditionKind.WhenTrue;
            if (selector.Inverted) conditionalTrue = !conditionalTrue;
            correlatedCaptures[first.Id] = (selector.Symbol, 1UL << (int)(conditionalTrue ? firstBits : secondBits),
                1UL << (int)(conditionalTrue ? secondBits : firstBits));
        }
        finiteCells = new Dictionary<IOperation, ulong>(ReferenceEqualityComparer.Instance);
        HashSet<IOperation> helperIndexRoots = new(ReferenceEqualityComparer.Instance);
        upperBounds = new Dictionary<IOperation, int>(ReferenceEqualityComparer.Instance);
        Dictionary<BasicBlock, List<(ILocalSymbol? Local, IOperation? Value, bool Read, bool Update)>> transfers = new();
        Dictionary<CaptureId, ControlFlowRegion> captureRegions = new();
        Dictionary<CaptureId, HashSet<CaptureId>> dependencies = new();
        int collectionBudget = 8192;
        HashSet<CaptureId> unsafeCaptures = new();
        HashSet<IOperation> indexReferences = new(ReferenceEqualityComparer.Instance);
        bool BoundCapture(CaptureId id) => captureRegions.ContainsKey(id) && !unsafeCaptures.Contains(id);
        bool IsByValueIntInitializer(IOperation reference)
        {
            IOperation value = reference;
            while (value.Parent is { } parent && parent is not (ISimpleAssignmentOperation or IVariableInitializerOperation))
                value = parent;
            ILocalSymbol? target = value.Parent switch
            {
                ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation assignment } write
                    when ReferenceEquals(write.Value, value) => assignment.Local,
                IVariableInitializerOperation { Parent: IVariableDeclaratorOperation declarator } initializer
                    when ReferenceEquals(initializer.Value, value) => declarator.Symbol,
                _ => null
            };
            return target is { RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Int32 or SpecialType.System_UInt32 } &&
                PureIndexValue(value, captured: static _ => true);
        }
        foreach (BasicBlock block in blocks)
        {
            token.ThrowIfCancellationRequested();
            void Collect(IOperation operation, int depth)
            {
                if (--collectionBudget < 0 || depth > 64)
                    throw new InvalidOperationException("Memory index capture analysis exceeded the CFG operation budget.");
                if (operation is IFlowCaptureOperation capture &&
                    capture.Value.Type?.SpecialType is SpecialType.System_Int32 or SpecialType.System_UInt32)
                {
                    ControlFlowRegion? region = block.EnclosingRegion;
                    while (region is not null && !region.CaptureIds.Contains(capture.Id)) region = region.EnclosingRegion;
                    if (region is null ||
                        captureRegions.TryGetValue(capture.Id, out var prior) && !ReferenceEquals(prior, region))
                        unsafeCaptures.Add(capture.Id);
                    else captureRegions[capture.Id] = region;
                    if (!dependencies.TryGetValue(capture.Id, out var inputsForCapture))
                        dependencies.Add(capture.Id, inputsForCapture = []);
                    if (!PureIndexValue(capture.Value, captured: static _ => true))
                        unsafeCaptures.Add(capture.Id);
                    else
                        foreach (var nested in capture.Value.DescendantsAndSelf().OfType<IFlowCaptureReferenceOperation>())
                        {
                            indexReferences.Add(nested);
                            inputsForCapture.Add(nested.Id);
                        }
                }
                // A reference must occur in a pure index or a pure by-value
                // capture or local initializer. Other uses invalidate its identity.
                if (operation is IArrayElementReferenceOperation { Indices: [var index] } &&
                    PureIndexValue(index, captured: static _ => true))
                    foreach (var use in index.DescendantsAndSelf().OfType<IFlowCaptureReferenceOperation>())
                        indexReferences.Add(use);
                // Only scalar arguments of the exact framework overload are
                // by-value consumers. Array backing captures remain excluded.
                if (operation is IInvocationOperation call &&
                    Behavioral.TransactionArrayCopy.TryBind(call, compilation, out var copy))
                {
                    foreach (var (_, scalar) in copy.ScalarArguments(call))
                        if (PureIndexValue(scalar, captured: static _ => true))
                            foreach (var use in scalar.DescendantsAndSelf().OfType<IFlowCaptureReferenceOperation>())
                                indexReferences.Add(use);
                }
                if (operation is IFlowCaptureReferenceOperation reference &&
                    !indexReferences.Contains(reference) && IsByValueIntInitializer(reference))
                    indexReferences.Add(reference);
                else if (operation is IFlowCaptureReferenceOperation unsafeReference && !indexReferences.Contains(unsafeReference))
                    unsafeCaptures.Add(unsafeReference.Id);
                foreach (IOperation child in operation.ChildOperations)
                    Collect(child, depth + 1);
            }
            foreach (IOperation operation in block.Operations) Collect(operation, 0);
            if (block.BranchValue is { } branch) Collect(branch, 0);
        }
        // Discharge definitions from leaves to roots. Cycles, missing inputs
        // and all transitive users of unsafe snapshots remain unresolved.
        var usersByInput = dependencies.SelectMany(pair => pair.Value.Select(id => (Input: id, User: pair.Key)))
            .ToLookup(edge => edge.Input, edge => edge.User);
        Queue<CaptureId> ready = new(dependencies.Keys.Where(id => BoundCapture(id) && dependencies[id].Count == 0));
        while (ready.TryDequeue(out var resolved))
        {
            token.ThrowIfCancellationRequested();
            foreach (var user in usersByInput[resolved])
                if (dependencies[user].Remove(resolved) && dependencies[user].Count == 0 && BoundCapture(user))
                    ready.Enqueue(user);
        }
        foreach (var pair in dependencies)
            if (pair.Value.Count != 0) unsafeCaptures.Add(pair.Key);
        int budget = 8192;
        bool needsNumericCopyBounds = false;
        foreach (BasicBlock block in blocks)
        {
            token.ThrowIfCancellationRequested();
            List<(ILocalSymbol? Local, IOperation? Value, bool Read, bool Update)> actions = transfers[block] = [];
            void Scan(IOperation operation, int depth)
            {
                if (--budget < 0 || depth > 64)
                    throw new InvalidOperationException("Memory index analysis exceeded the CFG operation budget.");
                switch (operation)
                {
                    case IFlowCaptureOperation capture:
                        Scan(capture.Value, depth + 1);
                        if (captureRegions.ContainsKey(capture.Id) && !unsafeCaptures.Contains(capture.Id))
                            actions.Add((null, capture, false, false));
                        break;
                    case ISimpleAssignmentOperation { Target: ILocalReferenceOperation target } assignment:
                        Scan(assignment.Value, depth + 1);
                        actions.Add((target.Local, assignment.Value, false, false));
                        break;
                    case IVariableDeclaratorOperation variable:
                        if (variable.Initializer is { } initializer) Scan(initializer.Value, depth + 1);
                        actions.Add((variable.Symbol, variable.Initializer?.Value, false, false));
                        break;
                    case IIncrementOrDecrementOperation
                    {
                        Parent: IExpressionStatementOperation,
                        Kind: OperationKind.Increment,
                        OperatorMethod: null,
                        IsChecked: false,
                        IsLifted: false,
                        Type.SpecialType: SpecialType.System_Int32 or SpecialType.System_UInt32,
                        Target: ILocalReferenceOperation
                        {
                            Local: { RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Int32 or SpecialType.System_UInt32 } incrementLocal
                        } incrementTarget
                    } increment
                        when SymbolEqualityComparer.Default.Equals(increment.Type, incrementTarget.Type):
                        // Keep the possible-bit fact conservative. The numeric count
                        // transfer separately proves whether the increment stays <= 16.
                        actions.Add((incrementLocal, increment, false, true));
                        break;
                    case IIncrementOrDecrementOperation { Target: ILocalReferenceOperation decrementTarget } decrement
                        when Behavioral.TransactionBoundaryProjector.IsStandaloneInt32Decrement(decrement):
                        actions.Add((decrementTarget.Local, decrement, false, true));
                        break;
                    case IIncrementOrDecrementOperation { OperatorMethod: null, IsLifted: false, IsChecked: false,
                        Target: ILocalReferenceOperation { Local.RefKind: RefKind.None } indexedTarget,
                        Type.SpecialType: SpecialType.System_Int32 or SpecialType.System_UInt32 } indexedUpdate
                        when indexedUpdate.Parent is IArrayElementReferenceOperation &&
                             SymbolEqualityComparer.Default.Equals(indexedTarget.Type, indexedUpdate.Type):
                        actions.Add((indexedTarget.Local, indexedUpdate, false, true));
                        break;
                    case IIncrementOrDecrementOperation { Target: ILocalReferenceOperation increment }:
                        actions.Add((increment.Local, null, false, false));
                        break;
                    case ICompoundAssignmentOperation { Target: ILocalReferenceOperation target } compound:
                        Scan(compound.Value, depth + 1);
                        // The old target value is read before the RHS. Only retain a
                        // transfer when the RHS cannot modify it or another local.
                        actions.Add((target.Local, PureIndexValue(compound.Value) ? compound : null, false, true));
                        break;
                    case IArgumentOperation { Parameter.RefKind: not RefKind.None,
                        Value: ILocalReferenceOperation argument }:
                        actions.Add((argument.Local, null, false, false));
                        break;
                    case IInvocationOperation copyCall when Behavioral.TransactionArrayCopy.TryBind(copyCall, compilation, out var copy):
                        needsNumericCopyBounds |= copy.Count < 0 ||
                            !Behavioral.TransactionArrayCopy.TryConstantIndex(copy.SourceIndex, out _) ||
                            !Behavioral.TransactionArrayCopy.TryConstantIndex(copy.DestinationIndex, out _);
                        foreach (var (_, index) in copy.ScalarArguments(copyCall))
                        {
                            Scan(index, depth + 1);
                            // Count controls which lanes execute but is not an address.
                            // Snapshot its reaching local mask at this exact argument
                            // position, after earlier actuals and before later actuals.
                            if (PureIndexValue(index, IsOwnedHelper, BoundCapture)) actions.Add((null, index, true, false));
                        }
                        actions.Add((null, null, false, true));
                        break;
                    case IInvocationOperation invocation:
                        foreach (IOperation child in invocation.ChildOperations) Scan(child, depth + 1);
                        // A later argument may assign the local before the call writes through its alias.
                        foreach (var actual in invocation.Arguments)
                            if (actual.Parameter is { RefKind: not RefKind.None } &&
                                actual.Value is ILocalReferenceOperation aliased)
                                actions.Add((aliased.Local, null, false, false));
                        actions.Add((null, null, false, true));
                        break;
                    case IArrayElementReferenceOperation { Indices: [var index] } access:
                    {
                        Scan(access.ArrayReference, depth + 1);
                        // A postfix increment yields the old value to the array
                        // index even though it updates the local afterward. Prefix
                        // forms update first and yield the new value.
                        bool directUpdateIndex = index is IIncrementOrDecrementOperation;
                        if (directUpdateIndex) RecordIndexRead(index);
                        Scan(index, depth + 1);
                        if (!directUpdateIndex) RecordIndexRead(index);

                        void RecordIndexRead(IOperation indexedValue)
                        {
                            if (indexedValue.Type?.SpecialType is (SpecialType.System_Int32 or SpecialType.System_UInt32) &&
                                (PureIndexValue(indexedValue, IsOwnedHelper, BoundCapture) ||
                                 indexedValue is IIncrementOrDecrementOperation { OperatorMethod: null, IsChecked: false,
                                     IsLifted: false, Target: ILocalReferenceOperation { Local.RefKind: RefKind.None } } ||
                                 indexedValue.DescendantsAndSelf().All(op => op is ILocalReferenceOperation or
                                    IParameterReferenceOperation or ILiteralOperation or IParenthesizedOperation or
                                    IBinaryOperation { OperatorMethod: null, IsChecked: false, IsLifted: false } ||
                                    op is IConversionOperation { OperatorMethod: null } conversion &&
                                        conversion.Conversion.Exists &&
                                        (RoslynScalarOperationFacts.IsScalarIdentityConversion(conversion) ||
                                         Behavioral.BehavioralScalarOperationRules.TryGetBuiltInConversion(
                                             conversion, out _, out _, out _)))))
                            {
                                actions.Add((null, indexedValue, true, false));
                                if (indexedValue.DescendantsAndSelf().OfType<IInvocationOperation>().Any(IsOwnedHelper))
                                    helperIndexRoots.Add(indexedValue);
                            }
                        }
                        break;
                    }
                    case IAssignmentOperation otherAssignment:
                        foreach (IOperation child in otherAssignment.ChildOperations) Scan(child, depth + 1);
                        actions.Add((null, null, false, true));
                        break;
                    case IIncrementOrDecrementOperation otherIncrement:
                        foreach (IOperation child in otherIncrement.ChildOperations) Scan(child, depth + 1);
                        actions.Add((null, null, false, true));
                        break;
                    default:
                        foreach (IOperation child in operation.ChildOperations) Scan(child, depth + 1);
                        break;
                }
            }
            foreach (IOperation operation in block.Operations) Scan(operation, 0);
            if (block.BranchValue is { } branch) Scan(branch, 0);
        }
        if (!transfers.Values.Any(rows => rows.Any(row => row.Read))) return uses;

        // Missing means unknown, including an uninitialized local at method entry.
        Dictionary<BasicBlock, Dictionary<ILocalSymbol, uint>> inputs = new Dictionary<BasicBlock, Dictionary<ILocalSymbol, uint>>
        {
            [entry] = new(SymbolEqualityComparer.Default)
        };
        Dictionary<BasicBlock, Dictionary<ILocalSymbol, ulong>> cellInputs = new()
        {
            [entry] = new(SymbolEqualityComparer.Default)
        };
        Dictionary<BasicBlock, Dictionary<ILocalSymbol, uint>> countInputs = new()
        {
            [entry] = new(SymbolEqualityComparer.Default)
        };
        Dictionary<BasicBlock, Dictionary<ILocalSymbol, int>> upperInputs = new Dictionary<BasicBlock, Dictionary<ILocalSymbol, int>>
        {
            [entry] = new(SymbolEqualityComparer.Default)
        };
        Dictionary<BasicBlock, Dictionary<ILocalSymbol, int>> lowerInputs = new Dictionary<BasicBlock, Dictionary<ILocalSymbol, int>>
        {
            [entry] = new(SymbolEqualityComparer.Default)
        };
        Dictionary<BasicBlock, Dictionary<CaptureId, IndexCaptureFact>> captureInputs = new() { [entry] = new() };
        Queue<BasicBlock> pending = new Queue<BasicBlock>();
        HashSet<BasicBlock> queued = new HashSet<BasicBlock> { entry };
        pending.Enqueue(entry);
        int remaining = 1_048_576;
        while (pending.TryDequeue(out BasicBlock? block))
        {
            token.ThrowIfCancellationRequested();
            queued.Remove(block);
            Dictionary<ILocalSymbol, uint> facts = new Dictionary<ILocalSymbol, uint>(inputs[block], SymbolEqualityComparer.Default);
            Dictionary<ILocalSymbol, ulong> cellFacts = new(cellInputs[block], SymbolEqualityComparer.Default);
            Dictionary<ILocalSymbol, uint> countFacts = new(countInputs[block], SymbolEqualityComparer.Default);
            Dictionary<ILocalSymbol, int> numericFacts = new Dictionary<ILocalSymbol, int>(upperInputs[block], SymbolEqualityComparer.Default);
            Dictionary<ILocalSymbol, int> numericMinimums = new Dictionary<ILocalSymbol, int>(lowerInputs[block], SymbolEqualityComparer.Default);
            Dictionary<CaptureId, IndexCaptureFact> captureFacts = new(captureInputs[block]);
            // This domain represents only the low five bits, never an address.
            // A full mask means unknown. Captures retain the value at definition.
            uint CountCells(IOperation? value, int depth = 0)
            {
                if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                if (value is null || depth > 12 || !PureIndexValue(value, IsOwnedHelper, BoundCapture)) return uint.MaxValue;
                if (TryConstantMask(value, out uint constantBits)) return 1u << (int)(constantBits & 31);
                if (value is IFlowCaptureReferenceOperation capture)
                    return captureFacts.TryGetValue(capture.Id, out var savedCount) ? savedCount.Counts : uint.MaxValue;
                if (value is ILocalReferenceOperation { Local.RefKind: RefKind.None } local &&
                    countFacts.TryGetValue(local.Local, out uint savedLocalCount)) return savedLocalCount;
                if (value is ILocalReferenceOperation { Local.RefKind: RefKind.None } boundedLocal &&
                    cellFacts.TryGetValue(boundedLocal.Local, out ulong boundedValues))
                {
                    uint residues = 0;
                    for (ulong bits = boundedValues; bits != 0; bits &= bits - 1)
                        residues |= 1u << (System.Numerics.BitOperations.TrailingZeroCount(bits) & 31);
                    return residues == 0 ? uint.MaxValue : residues;
                }
                if (value is IParenthesizedOperation group) return CountCells(group.Operand, depth + 1);
                if (value is IConditionalOperation { IsRef: false, WhenTrue: { } yes, WhenFalse: { } no })
                    return CountCells(yes, depth + 1) | CountCells(no, depth + 1);
                if (value is IConversionOperation { OperatorMethod: null } conversion &&
                    TryIntegralShape(conversion.Type, out _, out _) && TryIntegralShape(conversion.Operand.Type, out _, out _) &&
                    (conversion.Conversion.IsIdentity || conversion.Conversion.IsNumeric))
                    return CountCells(conversion.Operand, depth + 1);
                if (value is IUnaryOperation { OperatorMethod: null, IsLifted: false } unary &&
                    SymbolEqualityComparer.Default.Equals(unary.Type, unary.Operand.Type) &&
                    unary.OperatorKind is (UnaryOperatorKind.Plus or UnaryOperatorKind.Minus or UnaryOperatorKind.BitwiseNegation))
                {
                    uint source = CountCells(unary.Operand, depth + 1), result = 0;
                    for (int i = 0; i < 32; i++)
                        if ((source & (1u << i)) != 0)
                            result |= 1u << ((unary.OperatorKind == UnaryOperatorKind.Minus ? -i :
                                unary.OperatorKind == UnaryOperatorKind.BitwiseNegation ? ~i : i) & 31);
                    return result;
                }
                if (value is IBinaryOperation { OperatorMethod: null, IsLifted: false } binary &&
                    SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, binary.Type) &&
                    (binary.OperatorKind == BinaryOperatorKind.LeftShift
                        ? binary.Type?.SpecialType is (SpecialType.System_Int32 or SpecialType.System_UInt32) &&
                          Behavioral.BehavioralScalarExpressionLowerer.SupportsShiftExpression(binary)
                        : binary.OperatorKind is (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or
                              BinaryOperatorKind.Multiply or BinaryOperatorKind.And or BinaryOperatorKind.Or or
                              BinaryOperatorKind.ExclusiveOr) &&
                          SymbolEqualityComparer.Default.Equals(binary.RightOperand.Type, binary.Type)))
                    return CombineCounts(binary.OperatorKind, CountCells(binary.LeftOperand, depth + 1),
                        CountCells(binary.RightOperand, depth + 1));
                uint may = Mask(value), must = MustMask(value), possible = 0;
                for (int i = 0; i < 32; i++)
                    if (((uint)i & ~may) == 0 && ((uint)i & must & 31) == (must & 31)) possible |= 1u << i;
                return possible == 0 ? uint.MaxValue : possible;
            }
            uint UpdatedCounts(IOperation value)
            {
                if (value is IIncrementOrDecrementOperation { OperatorMethod: null, IsLifted: false, IsChecked: false,
                        Target: ILocalReferenceOperation { Local.RefKind: RefKind.None } target } increment &&
                    target.Type?.SpecialType is (SpecialType.System_Int32 or SpecialType.System_UInt32) &&
                    SymbolEqualityComparer.Default.Equals(target.Type, increment.Type))
                {
                    uint prior = CountCells(target), result = 0;
                    int delta = increment.Kind == OperationKind.Increment ? 1 : -1;
                    for (int i = 0; i < 32; i++)
                        if ((prior & (1u << i)) != 0) result |= 1u << ((i + delta) & 31);
                    return result;
                }
                if (value is not ICompoundAssignmentOperation compound ||
                    Behavioral.TransactionBoundaryProjector.LocalUpdate(compound) is null ||
                    compound.Target is not ILocalReferenceOperation localTarget ||
                    compound.OperatorKind is not (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply or
                        BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr or BinaryOperatorKind.LeftShift) ||
                    !PureIndexValue(compound.Value, IsOwnedHelper, BoundCapture)) return uint.MaxValue;
                return CombineCounts(compound.OperatorKind, CountCells(localTarget), CountCells(compound.Value));
            }
            uint CombineCounts(BinaryOperatorKind kind, uint left, uint right)
            {
                uint combined = 0;
                if (left == uint.MaxValue && right == uint.MaxValue) return uint.MaxValue;
                for (int i = 0; i < 32; i++)
                {
                    if ((left & (1u << i)) == 0) continue;
                    for (int j = 0; j < 32; j++)
                    {
                        if ((right & (1u << j)) == 0) continue;
                        if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                        int residue = kind switch
                        {
                            BinaryOperatorKind.Add => i + j, BinaryOperatorKind.Subtract => i - j,
                            BinaryOperatorKind.Multiply => i * j, BinaryOperatorKind.And => i & j,
                            BinaryOperatorKind.Or => i | j, BinaryOperatorKind.ExclusiveOr => i ^ j,
                            BinaryOperatorKind.LeftShift => i << j,
                            _ => throw new InvalidOperationException("Unsupported shift-count transfer.")
                        };
                        combined |= 1u << (residue & 31);
                        if (combined == uint.MaxValue) return combined;
                    }
                }
                return combined;
            }
            ulong? FiniteCells(IOperation? value, int depth = 0, int budget = 96, bool rootUpdate = false)
            {
                bool directUpdate = rootUpdate && depth == 0 && (value switch
                {
                    IIncrementOrDecrementOperation { OperatorMethod: null, IsLifted: false, IsChecked: false,
                        Target: ILocalReferenceOperation { Local.RefKind: RefKind.None } } increment
                        when increment.Type?.SpecialType is (SpecialType.System_Int32 or SpecialType.System_UInt32) &&
                             SymbolEqualityComparer.Default.Equals(increment.Target.Type, increment.Type) => true,
                    ICompoundAssignmentOperation directCompound when
                        directCompound.OperatorMethod is null && !directCompound.IsLifted &&
                        (!directCompound.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedIntegralCompoundBitwise(directCompound) ||
                         Behavioral.BehavioralScalarExpressionLowerer.SupportsCompoundShift(directCompound)) &&
                        directCompound.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None } &&
                        directCompound.Type?.SpecialType is (SpecialType.System_Int32 or SpecialType.System_UInt32) &&
                        directCompound.InConversion.IsIdentity && directCompound.OutConversion.IsIdentity &&
                        SymbolEqualityComparer.Default.Equals(directCompound.Target.Type, directCompound.Type) &&
                        (SymbolEqualityComparer.Default.Equals(directCompound.Value.Type, directCompound.Type) ||
                         directCompound.OperatorKind is (BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
                             BinaryOperatorKind.UnsignedRightShift) && directCompound.Value.Type?.SpecialType == SpecialType.System_Int32) &&
                        PureIndexValue(directCompound.Value, IsOwnedHelper, BoundCapture) => true,
                    _ => false
                });
                if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                if (value is null || depth > 12 || --budget < 0 ||
                    !directUpdate && !PureIndexValue(value, IsOwnedHelper, BoundCapture))
                    return null;
                if (value is IFlowCaptureReferenceOperation reference)
                    return captureFacts.TryGetValue(reference.Id, out var savedCapture) ? savedCapture.Cells : null;
                if (value.ConstantValue is { HasValue: true, Value: not null } constant)
                {
                    long number = constant.Value switch
                    {
                        sbyte n => n, byte n => n, short n => n, ushort n => n, char n => n,
                        int n => n, uint n => n, _ => -1
                    };
                    return number is >= 0 and < 64 ? 1UL << (int)number : null;
                }
                if (value is ILocalReferenceOperation { Local.RefKind: RefKind.None } local)
                    return cellFacts.TryGetValue(local.Local, out ulong savedLocal) ? savedLocal : null;
                if (value is IParenthesizedOperation group) return FiniteCells(group.Operand, depth + 1, budget);
                if (value is ICompoundAssignmentOperation compound &&
                    compound.OperatorMethod is null && (!compound.IsChecked ||
                        RoslynScalarOperationFacts.IsSafeCheckedIntegralCompoundBitwise(compound) ||
                        Behavioral.BehavioralScalarExpressionLowerer.SupportsCompoundShift(compound)) && !compound.IsLifted &&
                    compound.InConversion.IsIdentity && compound.OutConversion.IsIdentity &&
                    compound.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None } compoundTarget &&
                    compound.Type?.SpecialType is (SpecialType.System_Int32 or SpecialType.System_UInt32) &&
                    SymbolEqualityComparer.Default.Equals(compoundTarget.Type, compound.Type) &&
                    cellFacts.TryGetValue(compoundTarget.Local, out ulong compoundPrior))
                {
                    ulong? rhs = compound.OperatorKind is BinaryOperatorKind.LeftShift or
                        BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift
                        ? CountCells(compound.Value) : FiniteCells(compound.Value, depth + 1, budget);
                    if (rhs is not ulong rightValues) return null;
                    ulong result = 0;
                    for (ulong leftBits = compoundPrior; leftBits != 0; leftBits &= leftBits - 1)
                    for (ulong rightBits = rightValues; rightBits != 0; rightBits &= rightBits - 1)
                    {
                        if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                        int left = System.Numerics.BitOperations.TrailingZeroCount(leftBits);
                        int right = System.Numerics.BitOperations.TrailingZeroCount(rightBits);
                        int cell = compound.OperatorKind switch
                        {
                            BinaryOperatorKind.Add => left + right,
                            BinaryOperatorKind.Subtract => left - right,
                            BinaryOperatorKind.Multiply => left * right,
                            BinaryOperatorKind.Divide => right == 0 ? -1 : left / right,
                            BinaryOperatorKind.Remainder => right == 0 ? -1 : left % right,
                            BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift =>
                                Behavioral.BehavioralScalarOperationRules.ShiftAddressCell(left, right,
                                    compound.OperatorKind == BinaryOperatorKind.LeftShift),
                            BinaryOperatorKind.And => left & right,
                            BinaryOperatorKind.Or => left | right,
                            BinaryOperatorKind.ExclusiveOr => left ^ right,
                            _ => -1
                        };
                        if (cell is < 0 or >= 64) return null;
                        result |= 1UL << cell;
                    }
                    return result == 0 ? null : result;
                }
                if (value is IIncrementOrDecrementOperation { OperatorMethod: null, IsLifted: false,
                        IsChecked: false, Target: ILocalReferenceOperation incrementTarget } update &&
                    cellFacts.TryGetValue(incrementTarget.Local, out ulong incrementPrior))
                {
                    int delta = update.Kind == OperationKind.Increment ? 1 : -1;
                    ulong result = 0;
                    for (ulong bits = incrementPrior; bits != 0; bits &= bits - 1)
                    {
                        int cell = System.Numerics.BitOperations.TrailingZeroCount(bits) + delta;
                        if (cell < 0 || cell >= 64) return null;
                        result |= 1UL << cell;
                    }
                    if (update.IsPostfix) return incrementPrior;
                    return result == 0 ? null : result;
                }
                if (value is IConditionalOperation { IsRef: false, WhenTrue: { } yes, WhenFalse: { } no })
                {
                    ulong? left = FiniteCells(yes, depth + 1, budget);
                    ulong? right = FiniteCells(no, depth + 1, budget);
                    return left is ulong a && right is ulong b ? a | b : null;
                }
                if (value is IConversionOperation { OperatorMethod: null } conversion &&
                    conversion.Conversion.Exists && TryIntegralShape(conversion.Type, out _, out _) &&
                    TryIntegralShape(conversion.Operand.Type, out _, out _) &&
                    (conversion.Conversion.IsIdentity || conversion.Conversion.IsNumeric))
                    return FiniteCells(conversion.Operand, depth + 1, budget);
                if (value is IUnaryOperation { OperatorMethod: null, IsLifted: false,
                        OperatorKind: UnaryOperatorKind.Plus } plus &&
                    SymbolEqualityComparer.Default.Equals(plus.Type, plus.Operand.Type))
                    return FiniteCells(plus.Operand, depth + 1, budget);
                if (value is IUnaryOperation { OperatorMethod: null, IsLifted: false,
                        OperatorKind: UnaryOperatorKind.Minus } minus &&
                    (!minus.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedNegation(minus)) &&
                    minus.Type.SpecialType is (SpecialType.System_Int32 or SpecialType.System_UInt32) &&
                    minus.Operand.Type?.SpecialType == minus.Type.SpecialType)
                {
                    ulong? source = FiniteCells(minus.Operand, depth + 1, budget);
                    if (source is not ulong values) return null;
                    ulong result = 0;
                    for (ulong bits = values; bits != 0; bits &= bits - 1)
                    {
                        int cell = -System.Numerics.BitOperations.TrailingZeroCount(bits);
                        if (cell < 0) return null;
                        result |= 1UL << cell;
                    }
                    return result == 0 ? null : result;
                }
                if (value is IBinaryOperation { OperatorMethod: null, IsLifted: false,
                        OperatorKind: BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
                            BinaryOperatorKind.UnsignedRightShift } shift &&
                    shift.LeftOperand.Type?.SpecialType is (SpecialType.System_Int32 or SpecialType.System_UInt32) &&
                    shift.RightOperand.Type?.SpecialType == SpecialType.System_Int32)
                {
                    ulong? source = FiniteCells(shift.LeftOperand, depth + 1, budget);
                    ulong? counts = CountCells(shift.RightOperand);
                    if (source is not ulong values || counts is not ulong countValues) return null;
                    ulong result = 0;
                    for (ulong bits = values; bits != 0; bits &= bits - 1)
                    {
                        int cell = System.Numerics.BitOperations.TrailingZeroCount(bits);
                        for (ulong countBits = countValues; countBits != 0; countBits &= countBits - 1)
                        {
                            int amount = System.Numerics.BitOperations.TrailingZeroCount(countBits);
                            if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                            int shifted = Behavioral.BehavioralScalarOperationRules.ShiftAddressCell(cell, amount,
                                shift.OperatorKind == BinaryOperatorKind.LeftShift);
                            if (shifted is < 0 or >= 64) return null;
                            result |= 1UL << shifted;
                        }
                    }
                    return result == 0 ? null : result;
                }
                if (value is not IBinaryOperation { OperatorMethod: null, IsLifted: false,
                        Type.SpecialType: SpecialType.System_Int32 or SpecialType.System_UInt32 } binary ||
                    binary.OperatorKind is not (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or
                        BinaryOperatorKind.Multiply or BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder or
                        BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr) ||
                    !SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, binary.Type) ||
                    !SymbolEqualityComparer.Default.Equals(binary.RightOperand.Type, binary.Type)) return null;
                (ISymbol Selector, ulong TrueCells, ulong FalseCells)? CorrelatedOperand(IOperation operand)
                {
                    while (operand is IParenthesizedOperation or IConversionOperation)
                    {
                        if (--selectorBudget < 0) return null;
                        if (operand is IParenthesizedOperation operandGroup) operand = operandGroup.Operand;
                        else if (operand is IConversionOperation { OperatorMethod: null, Conversion.IsIdentity: true } operandCopy &&
                                 SymbolEqualityComparer.Default.Equals(operandCopy.Type, operandCopy.Operand.Type)) operand = operandCopy.Operand;
                        else return null;
                    }
                    if (operand is IFlowCaptureReferenceOperation operandReference &&
                        correlatedCaptures.TryGetValue(operandReference.Id, out var capture) &&
                        captureFacts.TryGetValue(operandReference.Id, out var fact) &&
                        fact.Cells == (capture.TrueCells | capture.FalseCells)) return capture;
                    if (operand is not IConditionalOperation { IsRef: false, WhenTrue: { } operandYes, WhenFalse: { } operandNo } choice ||
                        Selector(choice.Condition) is not { } selector ||
                        !PureIndexValue(operandYes, captured: BoundCapture) || !PureIndexValue(operandNo, captured: BoundCapture)) return null;
                    ulong? yesCells = FiniteCells(operandYes, depth + 1, budget), noCells = FiniteCells(operandNo, depth + 1, budget);
                    if (yesCells is not ulong yesSet || noCells is not ulong noSet) return null;
                    return selector.Inverted ? (selector.Symbol, noSet, yesSet) : (selector.Symbol, yesSet, noSet);
                }
                var leftChoice = CorrelatedOperand(binary.LeftOperand);
                var rightChoice = CorrelatedOperand(binary.RightOperand);
                bool correlated = binary.OperatorKind is (BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or BinaryOperatorKind.Multiply or
                    BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr) &&
                    leftChoice is { } lc && rightChoice is { } rc &&
                    SymbolEqualityComparer.Default.Equals(lc.Selector, rc.Selector);
                ulong? leftSet = FiniteCells(binary.LeftOperand, depth + 1, budget);
                ulong? rightSet = FiniteCells(binary.RightOperand, depth + 1, budget);
                if (leftSet is not ulong leftValues || rightSet is not ulong binaryRightValues) return null;
                ulong binaryResult = 0;
                for (ulong xs = leftValues; xs != 0; xs &= xs - 1)
                {
                    int x = System.Numerics.BitOperations.TrailingZeroCount(xs);
                    for (ulong ys = binaryRightValues; ys != 0; ys &= ys - 1)
                    {
                        if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                        int y = System.Numerics.BitOperations.TrailingZeroCount(ys);
                        if (correlated && leftChoice is { } leftArm && rightChoice is { } rightArm)
                        {
                            bool sameTrue = (leftArm.TrueCells & (1UL << x)) != 0 && (rightArm.TrueCells & (1UL << y)) != 0;
                            bool sameFalse = (leftArm.FalseCells & (1UL << x)) != 0 && (rightArm.FalseCells & (1UL << y)) != 0;
                            if (!sameTrue && !sameFalse) continue;
                        }
                        int cell = binary.OperatorKind switch
                        {
                            BinaryOperatorKind.Add => x + y,
                            BinaryOperatorKind.Subtract => x - y,
                            BinaryOperatorKind.Multiply => x * y,
                            BinaryOperatorKind.Divide => y == 0 ? -1 : x / y,
                            BinaryOperatorKind.Remainder => y == 0 ? -1 : x % y,
                            BinaryOperatorKind.And => x & y,
                            BinaryOperatorKind.Or => x | y,
                            _ => x ^ y
                        };
                        if (cell is < 0 or >= 64) return null;
                        binaryResult |= 1UL << cell;
                    }
                }
                return binaryResult == 0 ? null : binaryResult;
            }
            ulong? UpdatedCells(IOperation value)
            {
                if (value is not IIncrementOrDecrementOperation { Target: ILocalReferenceOperation target } update ||
                    !cellFacts.TryGetValue(target.Local, out ulong prior)) return FiniteCells(value, rootUpdate: true);
                int delta = update.Kind == OperationKind.Increment ? 1 : -1;
                ulong result = 0;
                for (ulong bits = prior; bits != 0; bits &= bits - 1)
                {
                    int cell = System.Numerics.BitOperations.TrailingZeroCount(bits) + delta;
                    if (cell < 0 || cell >= 64) return null;
                    result |= 1UL << cell;
                }
                return result == 0 ? null : result;
            }
            uint Mask(IOperation? value) =>
                value is IFlowCaptureReferenceOperation reference ? (captureFacts.TryGetValue(reference.Id, out var saved) ? saved.Bits : uint.MaxValue) :
                value is ICompoundAssignmentOperation rootCompound &&
                    !PureIndexValue(rootCompound.Value, captured: BoundCapture) ||
                value is not ICompoundAssignmentOperation && !PureIndexValue(value, captured: BoundCapture) ? uint.MaxValue : value switch
            {
                IOperation constant when TryConstantMask(constant, out uint bits) =>
                    NormalizeIntegralMask(bits, constant.Type),
                ILocalReferenceOperation { Local.RefKind: RefKind.None } local =>
                    facts.GetValueOrDefault(local.Local, uint.MaxValue),
                IParenthesizedOperation group => Mask(group.Operand),
                // The selected value may come from either arm. Retain the union of
                // possible bits so masks and other enclosing index operations can
                // still prove the final address range.
                IConditionalOperation { IsRef: false, WhenTrue: { } yes, WhenFalse: { } no } =>
                    Mask(yes) | Mask(no),
                IConversionOperation { OperatorMethod: null } conversion
                    when conversion.Conversion.Exists && TryIntegralShape(conversion.Type, out _, out _) &&
                         TryIntegralShape(conversion.Operand.Type, out _, out _) &&
                         (conversion.Conversion.IsIdentity || conversion.Conversion.IsNumeric) &&
                         (!conversion.IsChecked || RoslynScalarOperationFacts.IsScalarIdentityConversion(conversion) ||
                             Behavioral.BehavioralScalarOperationRules.TryGetBuiltInConversion(
                                 conversion, out _, out _, out _)) =>
                    NormalizeIntegralMask(NormalizeIntegralMask(Mask(conversion.Operand), conversion.Operand.Type),
                        conversion.Type),
                IUnaryOperation { OperatorKind: UnaryOperatorKind.Plus, OperatorMethod: null,
                    IsLifted: false } plus
                    when (!plus.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedUnaryIdentity(plus)) &&
                         TryIntegralShape(plus.Type, out _, out _) &&
                         SymbolEqualityComparer.Default.Equals(plus.Operand.Type, plus.Type) =>
                    NormalizeIntegralMask(Mask(plus.Operand), plus.Type),
                IUnaryOperation { OperatorKind: UnaryOperatorKind.BitwiseNegation, OperatorMethod: null,
                    IsLifted: false } complement
                    when (!complement.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedUnaryIdentity(complement)) &&
                         TryIntegralShape(complement.Type, out _, out _) &&
                         SymbolEqualityComparer.Default.Equals(complement.Operand.Type, complement.Type) =>
                    NormalizeIntegralMask(~MustMask(complement.Operand), complement.Type),
                IUnaryOperation { OperatorKind: UnaryOperatorKind.Minus, OperatorMethod: null,
                    IsLifted: false, Type.SpecialType: SpecialType.System_Int32 } negate
                    when SymbolEqualityComparer.Default.Equals(negate.Operand.Type, negate.Type) &&
                         (!negate.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedNegation(negate)) =>
                    NormalizeIntegralMask(AddAbstractMasks(~MustMask(negate.Operand), ~Mask(negate.Operand), 1, 1, 32).May,
                        negate.Type),
                IBinaryOperation checkedIdentity
                    when RoslynScalarOperationFacts.TryGetSafeCheckedArithmeticIdentity(checkedIdentity,
                        out bool checkedIdentityZero) &&
                         TryIntegralShape(checkedIdentity.Type, out _, out _) =>
                    NormalizeIntegralMask(checkedIdentityZero
                        ? 0u : Mask(checkedIdentity.LeftOperand), checkedIdentity.Type),
                IBinaryOperation nonnegativeDivision
                    when RoslynScalarOperationFacts.TryNonnegativePowerOfTwoDivisor(nonnegativeDivision,
                             out int divisorExponent) &&
                         TryIntegralShape(nonnegativeDivision.Type, out _, out _) =>
                    NormalizeIntegralMask(nonnegativeDivision.OperatorKind == BinaryOperatorKind.Divide
                        ? Mask(nonnegativeDivision.LeftOperand) >> divisorExponent
                        : Mask(nonnegativeDivision.LeftOperand) & ((1u << divisorExponent) - 1),
                        nonnegativeDivision.Type),
                IBinaryOperation checkedDivision
                    when RoslynScalarOperationFacts.IsSafeCheckedConstantDivisionOrRemainder(checkedDivision) &&
                         TryIntegralShape(checkedDivision.Type, out _, out _) =>
                    NormalizeIntegralMask(checkedDivision.OperatorKind == BinaryOperatorKind.Remainder
                        ? 0u : Mask(checkedDivision.LeftOperand), checkedDivision.Type),
                ICompoundAssignmentOperation checkedIdentity
                    when RoslynScalarOperationFacts.TryGetSafeCheckedCompoundArithmeticIdentity(checkedIdentity,
                        out bool checkedCompoundZero) &&
                         checkedIdentity.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None } &&
                         TryIntegralShape(checkedIdentity.Type, out _, out _) =>
                    NormalizeIntegralMask(checkedCompoundZero
                        ? 0u : Mask(checkedIdentity.Target), checkedIdentity.Type),
                ICompoundAssignmentOperation unsignedPowerOfTwoDivisionCompound
                    when RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(
                             unsignedPowerOfTwoDivisionCompound, out int unsignedCompoundShift) &&
                         unsignedPowerOfTwoDivisionCompound.Target is ILocalReferenceOperation
                             { Local.RefKind: RefKind.None } compoundTarget &&
                         TryIntegralShape(unsignedPowerOfTwoDivisionCompound.Type, out _, out bool compoundSigned) &&
                         !compoundSigned =>
                    NormalizeIntegralMask(
                        unsignedPowerOfTwoDivisionCompound.OperatorKind == BinaryOperatorKind.Divide
                            ? Mask(compoundTarget) >> unsignedCompoundShift
                            : Mask(compoundTarget) & ((1u << unsignedCompoundShift) - 1),
                        unsignedPowerOfTwoDivisionCompound.Type),
                ICompoundAssignmentOperation checkedDivisionCompound
                    when RoslynScalarOperationFacts.IsSafeCheckedConstantCompoundDivisionOrRemainder(
                        checkedDivisionCompound) &&
                         checkedDivisionCompound.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None } &&
                         TryIntegralShape(checkedDivisionCompound.Type, out _, out _) =>
                    NormalizeIntegralMask(checkedDivisionCompound.OperatorKind == BinaryOperatorKind.Remainder
                        ? 0u : Mask(checkedDivisionCompound.Target), checkedDivisionCompound.Type),
                IBinaryOperation checkedBitwise
                    when RoslynScalarOperationFacts.IsSafeCheckedIntegralBitwise(checkedBitwise) =>
                    NormalizeIntegralMask(checkedBitwise.OperatorKind == BinaryOperatorKind.And
                        ? Mask(checkedBitwise.LeftOperand) & Mask(checkedBitwise.RightOperand)
                        : Mask(checkedBitwise.LeftOperand) | Mask(checkedBitwise.RightOperand), checkedBitwise.Type),
                IBinaryOperation { OperatorKind: BinaryOperatorKind.And, OperatorMethod: null, IsLifted: false,
                    IsChecked: false } andOp when TryIntegralShape(andOp.Type, out _, out _) =>
                    NormalizeIntegralMask(Mask(andOp.LeftOperand) & Mask(andOp.RightOperand), andOp.Type),
                IBinaryOperation { OperatorKind: BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr,
                    OperatorMethod: null, IsChecked: false, IsLifted: false } union
                    when TryIntegralShape(union.Type, out _, out _) =>
                    NormalizeIntegralMask(Mask(union.LeftOperand) | Mask(union.RightOperand), union.Type),
                IBinaryOperation { OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract,
                    OperatorMethod: null, IsLifted: false } arithmetic
                    when TryIntegralShape(arithmetic.Type, out int width, out _) &&
                         arithmetic.LeftOperand.Type?.SpecialType == arithmetic.Type.SpecialType &&
                         arithmetic.RightOperand.Type?.SpecialType == arithmetic.Type.SpecialType &&
                         (!arithmetic.IsChecked ||
                          RoslynScalarOperationFacts.IsSafeCheckedPromotedArithmetic(arithmetic)) =>
                    NormalizeIntegralMask(ArithmeticMask(arithmetic.LeftOperand, arithmetic.RightOperand,
                        arithmetic.OperatorKind == BinaryOperatorKind.Subtract, width), arithmetic.Type),
                IBinaryOperation { OperatorKind: BinaryOperatorKind.Multiply, OperatorMethod: null,
                    IsLifted: false } product
                    when TryIntegralShape(product.Type, out int productWidth, out _) &&
                         SymbolEqualityComparer.Default.Equals(product.Type, product.LeftOperand.Type) &&
                         SymbolEqualityComparer.Default.Equals(product.Type, product.RightOperand.Type) &&
                         (!product.IsChecked ||
                          RoslynScalarOperationFacts.IsSafeCheckedPromotedArithmetic(product)) =>
                    NormalizeIntegralMask(ProductMask(product.LeftOperand, product.RightOperand, productWidth),
                        product.Type),
                IBinaryOperation { OperatorKind: BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
                    BinaryOperatorKind.UnsignedRightShift, OperatorMethod: null, IsLifted: false } shift
                    when TryIntegralShape(shift.Type, out _, out _) &&
                         SymbolEqualityComparer.Default.Equals(shift.Type, shift.LeftOperand.Type) &&
                         TryIntegralShape(shift.RightOperand.Type, out _, out _) =>
                    NormalizeIntegralMask(ShiftMask(shift.LeftOperand, shift.RightOperand, shift.OperatorKind),
                        shift.Type),
                ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract,
                    OperatorMethod: null, IsChecked: false, IsLifted: false,
                    InConversion.IsIdentity: true, OutConversion.IsIdentity: true,
                    Target: ILocalReferenceOperation { Local: { RefKind: RefKind.None } } target,
                    Value: { } updateValue } update when PureIndexValue(update.Value) &&
                        TryIntegralShape(target.Type, out int updateWidth, out _) &&
                        SymbolEqualityComparer.Default.Equals(target.Type, update.Type) &&
                        SymbolEqualityComparer.Default.Equals(target.Type, updateValue.Type) =>
                    NormalizeIntegralMask(ArithmeticMask(target, update.Value,
                        update.OperatorKind == BinaryOperatorKind.Subtract, updateWidth), target.Type),
                ICompoundAssignmentOperation checkedBits
                    when RoslynScalarOperationFacts.IsSafeCheckedIntegralCompoundBitwise(checkedBits) &&
                         checkedBits.Target is ILocalReferenceOperation { Local.RefKind: RefKind.None } &&
                         PureIndexValue(checkedBits.Value, captured: BoundCapture) =>
                    NormalizeIntegralMask(checkedBits.OperatorKind == BinaryOperatorKind.And
                        ? Mask(checkedBits.Target) & Mask(checkedBits.Value)
                        : Mask(checkedBits.Target) | Mask(checkedBits.Value), checkedBits.Type),
                ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.Multiply,
                    OperatorMethod: null, IsChecked: false, IsLifted: false,
                    InConversion.IsIdentity: true, OutConversion.IsIdentity: true,
                    Target: ILocalReferenceOperation { Local: { RefKind: RefKind.None } } multiplyTarget,
                    Value: { } multiplyValue } multiply
                    when PureIndexValue(multiply.Value) &&
                         TryIntegralShape(multiplyTarget.Type, out int multiplyWidth, out _) &&
                         SymbolEqualityComparer.Default.Equals(multiplyTarget.Type, multiply.Type) &&
                         SymbolEqualityComparer.Default.Equals(multiplyTarget.Type, multiplyValue.Type) =>
                    NormalizeIntegralMask(ProductMask(multiplyTarget, multiply.Value, multiplyWidth),
                        multiplyTarget.Type),
                ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or
                    BinaryOperatorKind.Multiply or BinaryOperatorKind.And or BinaryOperatorKind.Or or
                    BinaryOperatorKind.ExclusiveOr,
                    Target: ILocalReferenceOperation { Local: { RefKind: RefKind.None } } narrowTarget } narrow
                    when Behavioral.BehavioralScalarExpressionLowerer.SupportsNarrowCompoundAssignment(narrow) &&
                         PureIndexValue(narrow.Value) =>
                    NormalizeIntegralMask(narrow.OperatorKind switch
                    {
                        BinaryOperatorKind.Add => ArithmeticMask(narrowTarget, narrow.Value, subtract: false),
                        BinaryOperatorKind.Subtract => ArithmeticMask(narrowTarget, narrow.Value, subtract: true),
                        BinaryOperatorKind.Multiply => ProductMask(narrowTarget, narrow.Value),
                        BinaryOperatorKind.And => Mask(narrowTarget) & Mask(narrow.Value),
                        BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr =>
                            Mask(narrowTarget) | Mask(narrow.Value),
                        _ => uint.MaxValue
                    }, narrowTarget.Type),
                ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
                    BinaryOperatorKind.UnsignedRightShift, OperatorMethod: null, IsLifted: false,
                    InConversion.IsIdentity: true, OutConversion.IsIdentity: true,
                    Target: ILocalReferenceOperation { Local: { RefKind: RefKind.None } } target,
                    Value: { } updateValue } update when PureIndexValue(update.Value) &&
                        TryIntegralShape(target.Type, out _, out _) &&
                        SymbolEqualityComparer.Default.Equals(target.Type, update.Type) &&
                        TryIntegralShape(updateValue.Type, out _, out _) =>
                    NormalizeIntegralMask(ShiftMask(target, update.Value, update.OperatorKind), target.Type),
                ICompoundAssignmentOperation { OperatorKind: BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or
                    BinaryOperatorKind.UnsignedRightShift,
                    Target: ILocalReferenceOperation { Local: { RefKind: RefKind.None } } narrowTarget } narrowShift
                    when Behavioral.BehavioralScalarExpressionLowerer.SupportsCompoundShift(narrowShift) &&
                         PureIndexValue(narrowShift.Value) =>
                    NormalizeIntegralMask(ShiftMask(narrowTarget, narrowShift.Value, narrowShift.OperatorKind),
                        narrowTarget.Type),
                _ => uint.MaxValue
            };
            static int? BinaryUpperBound(BinaryOperatorKind kind, int? left, int? right)
            {
                if (kind == BinaryOperatorKind.And && (left.HasValue || right.HasValue))
                    return Math.Min(left ?? int.MaxValue, right ?? int.MaxValue);
                if (kind is BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr &&
                    left is int leftUpper && right is int rightUpper)
                {
                    // A bound is a numeric interval, so include all lower bits.
                    uint envelope = System.Numerics.BitOperations.RoundUpToPowerOf2(
                        (uint)Math.Max(leftUpper, rightUpper) + 1) - 1;
                    return envelope <= 16 ? (int)envelope : null;
                }
                if (kind is not (BinaryOperatorKind.Add or BinaryOperatorKind.Multiply) ||
                    left is not int a || right is not int b) return null;
                // Both operands lie in 0..16, so neither operation can wrap.
                int upper = kind == BinaryOperatorKind.Add ? a + b : a * b;
                return upper <= 16 ? upper : null;
            }

            static int? PowerOfTwoUpperBound(BinaryOperatorKind kind, int shift, int? operand)
            {
                if (kind == BinaryOperatorKind.Divide)
                    return operand is int upper ? upper >> shift : null;
                uint remainder = (1u << shift) - 1;
                uint maximum = operand is int bound ? Math.Min((uint)bound, remainder) : remainder;
                return maximum <= 16 ? (int)maximum : null;
            }

            // Missing means the value may be outside the bounded copy profile.
            HashSet<IMethodSymbol> activeHelpers = new(SymbolEqualityComparer.Default);
            CopyCountRange? HelperBlockBounds(IBlockOperation block, IMethodSymbol method, int depth,
                CopyCountFrame frame)
            {
                HashSet<ILocalSymbol> declared = new(SymbolEqualityComparer.Default);
                for (int i = 0; i < block.Operations.Length; i++)
                {
                    IOperation statement = block.Operations[i];
                    if (statement is IReturnOperation { ReturnedValue: { } result })
                        return i == block.Operations.Length - 1 &&
                            SymbolEqualityComparer.Default.Equals(result.Type, method.ReturnType)
                            ? Evaluate(result, frame) : null;

                    int planBudget = Behavioral.OwnedScalarExpressions.MaxLocalSteps;
                    if ((statement is IConditionalOperation guard && Behavioral.OwnedScalarExpressions.IsReturnGuard(guard)) ||
                        (statement is IBlockOperation scope && Behavioral.OwnedScalarExpressions.IsScopedReturnGuard(scope)) ||
                        (statement is ISwitchOperation dispatch && Behavioral.OwnedScalarExpressions.HasSwitchReturn(dispatch)))
                    {
                        var plan = Behavioral.OwnedScalarExpressions.PlanGuardSequence(block, i, method,
                            new(declared, SymbolEqualityComparer.Default), ref planBudget);
                        return plan is null ? null : ReturnBounds(plan, frame, declared);
                    }
                    if (statement is IConditionalOperation branch)
                    {
                        if (Behavioral.OwnedScalarExpressions.PlanChoice(branch, method, ref planBudget) is not { } choice ||
                            !ApplyChoice(choice, frame, declared)) return null;
                    }
                    else if (statement is ISwitchOperation selection)
                    {
                        if (Behavioral.OwnedScalarExpressions.PlanSwitch(selection, method, declared, ref planBudget, 1)
                                is not { IsTerminal: false } switchPlan ||
                            !ApplySwitch(switchPlan, frame, declared, out _)) return null;
                    }
                    else if (statement is IBlockOperation lexical)
                    {
                        if (Behavioral.OwnedScalarExpressions.PlanLocalScope(lexical, method, declared, ref planBudget)
                                is not { } steps ||
                            !ApplyLocalScope(steps, frame, declared)) return null;
                    }
                    else if (!ApplyLocal(statement is IExpressionStatementOperation expression ? expression.Operation : statement,
                                 frame, declared)) return null;
                }
                return null;

                CopyCountRange? ReturnBounds(Behavioral.OwnedScalarExpressions.ReturnTree node,
                    CopyCountFrame incoming, HashSet<ILocalSymbol> incomingLocals)
                {
                    token.ThrowIfCancellationRequested();
                    if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                    CopyCountFrame values = new(incoming);
                    HashSet<ILocalSymbol> locals = new(incomingLocals, SymbolEqualityComparer.Default);
                    CopyCountRange? early = null;
                    if (node.ContinuingArm is { } continuing && !ApplyScopedArm(continuing, values, locals, out early) ||
                        node.AfterBranch is { } after && !ApplySteps(after, values, locals) ||
                        node.Prefix is { } prefix && !ApplySteps(prefix, values, locals)) return null;

                    CopyCountRange? body;
                    if (node.Switch is { } dispatch)
                    {
                        if (!ApplySwitch(dispatch.Plan, values, locals, out CopyCountRange? exit) ||
                            dispatch.Plan.IsTerminal != (dispatch.Suffix is null)) return null;
                        early = CopyCountRange.Join(early, exit);
                        body = dispatch.Suffix is { } suffix ? ReturnBounds(suffix, values, locals) : exit;
                    }
                    else if (node.ScopedContinuation is { } continuation)
                    {
                        if (!ApplyScopedArm(continuation.Body, values, locals, out CopyCountRange? exit) ||
                            !ApplySteps(continuation.AfterBlock, values, locals)) return null;
                        early = CopyCountRange.Join(early, exit);
                        body = ReturnBounds(continuation.Suffix, values, locals);
                    }
                    else if (node.ScopedReturn is { } scoped)
                        body = ReturnBounds(scoped, values, locals);
                    else if (node.Join is { } join)
                    {
                        if (node.Value is not IConditionalOperation guard ||
                            !Behavioral.OwnedScalarExpressions.Total(guard.Condition) ||
                            !ApplyJoinedArms(join.Left, join.Right, values, locals, out CopyCountRange? exit)) return null;
                        early = CopyCountRange.Join(early, exit);
                        body = ReturnBounds(join.Suffix, values, locals);
                    }
                    else if (node.Yes is null && node.No is null)
                        body = Evaluate(node.Value, values);
                    else if (node.Yes is { } yes && node.No is { } no &&
                             node.Value is IConditionalOperation choice &&
                             Behavioral.OwnedScalarExpressions.Total(choice.Condition) &&
                             ReturnBounds(yes, values, locals) is CopyCountRange onTrue &&
                             ReturnBounds(no, values, locals) is CopyCountRange onFalse)
                        body = CopyCountRange.Join(onTrue, onFalse);
                    else return null;
                    return body is { } bound ? CopyCountRange.Join(early, bound) : null;
                }

                bool ApplyScopedArm(Behavioral.OwnedScalarExpressions.PartialArm arm,
                    CopyCountFrame values, HashSet<ILocalSymbol> locals, out CopyCountRange? early)
                {
                    CopyCountFrame scoped = new(values);
                    if (!ApplyPartialArm(arm, scoped, new(locals, SymbolEqualityComparer.Default), out early))
                        return false;
                    ProjectLocals(scoped, values, locals);
                    return true;
                }

                bool ApplyJoinedArms(Behavioral.OwnedScalarExpressions.PartialArm left,
                    Behavioral.OwnedScalarExpressions.PartialArm right, CopyCountFrame values,
                    HashSet<ILocalSymbol> locals, out CopyCountRange? early)
                {
                    early = null;
                    CopyCountFrame yes = new(values);
                    CopyCountFrame no = new(values);
                    if (!ApplyPartialArm(left, yes, new(locals, SymbolEqualityComparer.Default), out CopyCountRange? leftExit) ||
                        !ApplyPartialArm(right, no, new(locals, SymbolEqualityComparer.Default), out CopyCountRange? rightExit))
                        return false;
                    early = CopyCountRange.Join(leftExit, rightExit);
                    MergeLocals(yes, no, values, locals);
                    return true;
                }

                // Keep the continuing frame separate from early return results.
                // Null represents no early returns. An unproved return aborts the plan.
                bool ApplyPartialArm(Behavioral.OwnedScalarExpressions.PartialArm arm,
                    CopyCountFrame values, HashSet<ILocalSymbol> locals, out CopyCountRange? early)
                {
                    early = null;
                    foreach (var branch in arm.Exits)
                    {
                        token.ThrowIfCancellationRequested();
                        if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                        if (!ApplySteps(branch.Before, values, locals)) return false;
                        CopyCountRange? exit;
                        switch (branch)
                        {
                            case Behavioral.OwnedScalarExpressions.PartialScope scope:
                                if (!ApplyScopedArm(scope.Body, values, locals, out exit)) return false;
                                break;
                            case Behavioral.OwnedScalarExpressions.PartialSwitch dispatch:
                                if (dispatch.Plan.IsTerminal || !ApplySwitch(dispatch.Plan, values, locals, out exit))
                                    return false;
                                break;
                            case Behavioral.OwnedScalarExpressions.NestedJoin join:
                                if (!Behavioral.OwnedScalarExpressions.Total(join.Guard.Condition) ||
                                    !ApplyJoinedArms(join.Left, join.Right, values, locals, out exit)) return false;
                                break;
                            case Behavioral.OwnedScalarExpressions.PartialExit returning:
                                if (!Behavioral.OwnedScalarExpressions.Total(returning.Guard.Condition) ||
                                    ReturnBounds(returning.Result, values, locals) is not CopyCountRange returned ||
                                    !ApplyScopedArm(returning.Continuing, values, locals, out CopyCountRange? nestedExit)) return false;
                                exit = CopyCountRange.Join(returned, nestedExit);
                                break;
                            default: return false;
                        }
                        early = CopyCountRange.Join(early, exit);
                    }
                    return ApplySteps(arm.Tail, values, locals);
                }

                static void ProjectLocals(CopyCountFrame source, CopyCountFrame destination,
                    HashSet<ILocalSymbol> locals)
                {
                    foreach (ILocalSymbol local in locals)
                    {
                        if (source.TryGetValue(local, out CopyCountRange bound)) destination.Set(local, bound);
                        else destination.Remove(local);
                    }
                }

                static void RefineCaseSelector(IOperation selector, Behavioral.OwnedScalarExpressions.SwitchSection section,
                    CopyCountFrame selected)
                {
                    // A shared default or pattern can enter with a value outside the literal labels.
                    if (section.HasDefault || section.Labels.Count == 0) return;
                    while (selector is IParenthesizedOperation group) selector = group.Operand;
                    ISymbol? symbol = selector switch
                    {
                        IParameterReferenceOperation { Parameter: { RefKind: RefKind.None,
                            Type.SpecialType: SpecialType.System_Int32 } parameter } => parameter,
                        ILocalReferenceOperation { Local: { RefKind: RefKind.None,
                            Type.SpecialType: SpecialType.System_Int32 } local } => local,
                        _ => null
                    };
                    if (symbol is null) return;
                    int minimum = 16, maximum = 0;
                    foreach (var label in section.Labels)
                    {
                        if (label is not ISingleValueCaseClauseOperation
                            { Value.ConstantValue: { HasValue: true, Value: int value } } || value is < 0 or > 16)
                            return;
                        minimum = Math.Min(minimum, value);
                        maximum = Math.Max(maximum, value);
                    }
                    // Keep tighter caller bounds. An inconsistent arm still follows
                    // the original conservative analysis rather than being dropped.
                    minimum = Math.Max(minimum, selected.Minimums.GetValueOrDefault(symbol));
                    maximum = Math.Min(maximum, selected.Maximums.GetValueOrDefault(symbol, 16));
                    if (minimum <= maximum) selected.Set(symbol, new(minimum, maximum));
                }

                bool ApplySwitch(Behavioral.OwnedScalarExpressions.LocalSwitch plan,
                    CopyCountFrame values, HashSet<ILocalSymbol> locals, out CopyCountRange? early)
                {
                    early = null;
                    CopyCountRange? returned = null;
                    // A missing default leaves the incoming frame available on no-match.
                    CopyCountFrame? continuation = null;
                    if (!plan.Arms.Any(arm => arm.Section.HasDefault)) RecordBreak(values);
                    foreach (var (section, body) in plan.Arms)
                    {
                        token.ThrowIfCancellationRequested();
                        if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                        CopyCountFrame selected = new(values);
                        // The planner expands goto case into the originating arm.
                        // Refine only on entry, never at the transferred-to label.
                        RefineCaseSelector(plan.Selection.Value, section, selected);
                        if (!ApplySection(body, selected, new(locals, SymbolEqualityComparer.Default))) return false;
                        if (!body.CanContinue) continue;
                        if (section.Exit is IBranchOperation { BranchKind: BranchKind.Break })
                            RecordBreak(selected);
                        else if (section.Exit is IReturnOperation { ReturnedValue: { } result })
                        {
                            if (!RecordReturn(result, selected)) return false;
                        }
                        else return false;
                    }
                    if (plan.IsTerminal != (continuation is null)) return false;
                    if (continuation is not null) ProjectLocals(continuation, values, locals);
                    early = returned;
                    return true;

                    void RecordBreak(CopyCountFrame from)
                    {
                        if (continuation is null)
                        {
                            continuation = new();
                            ProjectLocals(from, continuation, locals);
                        }
                        else MergeLocals(continuation, from, continuation, locals);
                    }

                    bool RecordReturn(IOperation value, CopyCountFrame from)
                    {
                        if (Evaluate(value, from) is not CopyCountRange bound) return false;
                        returned = CopyCountRange.Join(returned, bound);
                        return true;
                    }

                    bool ApplySection(Behavioral.OwnedScalarExpressions.SectionBody body,
                        CopyCountFrame current, HashSet<ILocalSymbol> declaredInSection)
                    {
                        foreach (var point in body.Breaks)
                        {
                            token.ThrowIfCancellationRequested();
                            if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                            if (!ApplySegment(point.Prefix)) return false;
                            switch (point)
                            {
                                case Behavioral.OwnedScalarExpressions.BreakPoint direct:
                                    CopyCountFrame taken = new(current);
                                    CopyCountFrame next = new(current);
                                    if (!ApplySteps(direct.Taken, taken, new(declaredInSection, SymbolEqualityComparer.Default)) ||
                                        !ApplySteps(direct.Continuing, next, new(declaredInSection, SymbolEqualityComparer.Default)))
                                        return false;
                                    RecordBreak(taken);
                                    ProjectLocals(next, current, declaredInSection);
                                    break;
                                case Behavioral.OwnedScalarExpressions.NestedBreakPoint nested:
                                    CopyCountFrame yes = new(current);
                                    CopyCountFrame no = new(current);
                                    if (!ApplySection(nested.Yes, yes, new(declaredInSection, SymbolEqualityComparer.Default)) ||
                                        !ApplySection(nested.No, no, new(declaredInSection, SymbolEqualityComparer.Default)))
                                        return false;
                                    if (!nested.Yes.CanContinue && !nested.No.CanContinue) return true;
                                    if (nested.Yes.CanContinue && nested.No.CanContinue)
                                        MergeLocals(yes, no, current, declaredInSection);
                                    else ProjectLocals(nested.Yes.CanContinue ? yes : no, current, declaredInSection);
                                    break;
                                case Behavioral.OwnedScalarExpressions.ScopedSectionPoint scoped:
                                    CopyCountFrame child = new(current);
                                    if (!ApplySection(scoped.Body, child, new(declaredInSection, SymbolEqualityComparer.Default)))
                                        return false;
                                    if (!scoped.Body.CanContinue) return true;
                                    ProjectLocals(child, current, declaredInSection);
                                    break;
                                case Behavioral.OwnedScalarExpressions.NestedSwitchPoint innerSwitch:
                                    if (!ApplySwitch(innerSwitch.Plan, current, declaredInSection, out CopyCountRange? nestedReturn))
                                        return false;
                                    returned = CopyCountRange.Join(returned, nestedReturn);
                                    if (innerSwitch.Plan.IsTerminal) return true;
                                    break;
                                default: return false;
                            }
                        }
                        if (!ApplySegment(body.Tail)) return false;
                        if (body.EndsInBreak) RecordBreak(current);
                        return body.ReturnedValue is not { } result || RecordReturn(result, current);

                        bool ApplySegment(Behavioral.OwnedScalarExpressions.PartialArm segment)
                        {
                            if (!ApplyPartialArm(segment, current, declaredInSection, out CopyCountRange? exit)) return false;
                            returned = CopyCountRange.Join(returned, exit);
                            return true;
                        }
                    }
                }

                bool ApplyChoice(Behavioral.OwnedScalarExpressions.LocalChoice choice,
                    CopyCountFrame values, HashSet<ILocalSymbol> locals)
                {
                    if (!Behavioral.OwnedScalarExpressions.Total(choice.Branch.Condition) ||
                        choice.Targets.Any(local => !locals.Contains(local))) return false;
                    CopyCountFrame yes = new(values);
                    CopyCountFrame no = new(values);
                    if (!ApplySteps(choice.Yes, yes, new(locals, SymbolEqualityComparer.Default)) ||
                        !ApplySteps(choice.No, no, new(locals, SymbolEqualityComparer.Default))) return false;

                    MergeLocals(yes, no, values, choice.Targets);
                    return true;
                }

                static void MergeLocals(CopyCountFrame yes, CopyCountFrame no,
                    CopyCountFrame values, IEnumerable<ILocalSymbol> locals)
                {
                    foreach (ILocalSymbol local in locals)
                    {
                        if (yes.TryGetValue(local, out CopyCountRange onTrue) && no.TryGetValue(local, out CopyCountRange onFalse))
                            values.Set(local, CopyCountRange.Hull(onTrue, onFalse));
                        else values.Remove(local);
                    }
                }

                bool ApplySteps(IReadOnlyList<Behavioral.OwnedScalarExpressions.LocalStep> steps,
                    CopyCountFrame values, HashSet<ILocalSymbol> locals)
                {
                    foreach (var step in steps)
                    {
                        token.ThrowIfCancellationRequested();
                        if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                        if (step.Switch is { } dispatch)
                        {
                            // LocalStep switches are planned with returns disabled.
                            if (dispatch.IsTerminal || !ApplySwitch(dispatch, values, locals, out _)) return false;
                        }
                        else if (step.Nested is { } nested)
                        {
                            if (!ApplyChoice(nested, values, locals)) return false;
                        }
                        else if (step.Scope is { } scope)
                        {
                            if (!ApplyLocalScope(scope, values, locals)) return false;
                        }
                        else if (!ApplyLocal(step.Operation, values, locals)) return false;
                    }
                    return true;
                }

                bool ApplyLocalScope(IReadOnlyList<Behavioral.OwnedScalarExpressions.LocalStep> steps,
                    CopyCountFrame values, HashSet<ILocalSymbol> locals)
                {
                    CopyCountFrame scoped = new(values);
                    if (!ApplySteps(steps, scoped, new(locals, SymbolEqualityComparer.Default))) return false;
                    ProjectLocals(scoped, values, locals);
                    return true;
                }

                bool ApplyLocal(IOperation statement, CopyCountFrame values, HashSet<ILocalSymbol> locals)
                {
                    if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                    if (statement is IVariableDeclarationGroupOperation
                        { Declarations: [{ Initializer: null, Declarators: var variables }] })
                    {
                        foreach (IVariableDeclaratorOperation variable in variables)
                        {
                            ILocalSymbol local = variable.Symbol;
                            if (local.RefKind != RefKind.None || local.IsConst ||
                                !SymbolEqualityComparer.Default.Equals(local.ContainingSymbol, method) ||
                                !locals.Add(local))
                                return false;
                            if (variable.Initializer?.Value is not { } initializer) continue;
                            if (!SetBound(local, initializer, values)) return false;
                        }
                        return true;
                    }
                    if (Behavioral.OwnedScalarExpressions.UpdateTarget(statement) is not { } target ||
                        target.Local.RefKind != RefKind.None || target.Local.IsConst ||
                        !locals.Contains(target.Local)) return false;
                    if (statement is ISimpleAssignmentOperation { IsRef: false, Value: var rhs })
                        return SetBound(target.Local, rhs, values);
                    if (statement is ICompoundAssignmentOperation compound &&
                        !PureIndexValue(compound.Value, IsOwnedHelper)) return false;
                    if (statement is not (ICompoundAssignmentOperation or IIncrementOrDecrementOperation))
                        return false;

                    // The update reads the old local before evaluating its pure RHS.
                    // Analyze against the old frame before replacing the local fact.
                    if (Evaluate(statement, values, update: true) is { } range) values.Set(target.Local, range);
                    else values.Remove(target.Local);
                    return true;
                }

                bool SetBound(ILocalSymbol local, IOperation rhs, CopyCountFrame values)
                {
                    if (!SymbolEqualityComparer.Default.Equals(rhs.Type, local.Type) ||
                        !PureIndexValue(rhs, IsOwnedHelper)) return false;
                    if (Evaluate(rhs, values) is { } range) values.Set(local, range);
                    else values.Remove(local);
                    return true;
                }
                CopyCountRange? Evaluate(IOperation value, CopyCountFrame values, bool update = false)
                {
                    if (UpperBound(value, depth + 1, values.Maximums, update, values.Minimums) is not int maximum)
                        return null;
                    int minimum = LowerBound(value, depth + 1, values.Maximums, values.Minimums, update) ?? 0;
                    return new(minimum <= maximum ? minimum : 0, maximum);
                }
            }

            int? UpperBound(IOperation? value, int depth = 0, IReadOnlyDictionary<ISymbol, int>? frame = null,
                bool update = false, IReadOnlyDictionary<ISymbol, int>? frameLower = null)
            {
                if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                if (value is null || depth >= 32) return null;
                int? Bound(IOperation operand) => UpperBound(operand, depth + 1, frame, frameLower: frameLower);
                if (update && value is IIncrementOrDecrementOperation increment &&
                    Behavioral.OwnedScalarExpressions.UpdateTarget(increment) is { } incrementTarget &&
                    incrementTarget.Type?.SpecialType is SpecialType.System_Int32 or SpecialType.System_UInt32 &&
                    SymbolEqualityComparer.Default.Equals(increment.Type, incrementTarget.Type))
                {
                    int? prior = Bound(incrementTarget);
                    if (increment.Kind == OperationKind.Increment) return prior is int upper && upper < 16 ? upper + 1 : null;
                    if (!Behavioral.TransactionBoundaryProjector.IsStandaloneInt32Decrement(increment)) return null;
                    int? minimum = LowerBound(incrementTarget, depth + 1, frame, frameLower);
                    return minimum is int lower && lower >= 1 && prior is int upperBound && lower <= upperBound
                        ? upperBound - 1 : null;
                }
                if (update && value is ICompoundAssignmentOperation divisionUpdate &&
                    divisionUpdate.Type?.SpecialType == SpecialType.System_UInt32 &&
                    Behavioral.BehavioralScalarExpressionLowerer.SupportsUnsignedPowerOfTwoCompoundDivision(divisionUpdate) &&
                    RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(divisionUpdate, out int updateShift))
                    return PowerOfTwoUpperBound(divisionUpdate.OperatorKind, updateShift,
                        Bound(divisionUpdate.Target));
                if (update && value is ICompoundAssignmentOperation compoundUpdate && PureIndexValue(compoundUpdate.Value, IsOwnedHelper) &&
                    Behavioral.TransactionBoundaryProjector.LocalUpdate(compoundUpdate) is not null &&
                    compoundUpdate.OperatorKind is BinaryOperatorKind.Add or BinaryOperatorKind.Subtract or
                        BinaryOperatorKind.Multiply or BinaryOperatorKind.And or BinaryOperatorKind.Or or
                        BinaryOperatorKind.ExclusiveOr)
                {
                    if (compoundUpdate.OperatorKind == BinaryOperatorKind.Subtract)
                        return TryConstantMask(compoundUpdate.Value, out uint subtrahend) && subtrahend == 0
                            ? Bound(compoundUpdate.Target) : null;
                    return BinaryUpperBound(compoundUpdate.OperatorKind, Bound(compoundUpdate.Target), Bound(compoundUpdate.Value));
                }
                if (update && value is ICompoundAssignmentOperation shiftUpdate &&
                    Behavioral.BehavioralScalarExpressionLowerer.SupportsCompoundShift(shiftUpdate) &&
                    PureIndexValue(shiftUpdate.Value, IsOwnedHelper) &&
                    Bound(shiftUpdate.Target) is int shiftInput)
                {
                    if (TryConstantMask(shiftUpdate.Value, out uint rawCount))
                    {
                        int amount = (int)(rawCount & 31);
                        if (shiftUpdate.OperatorKind != BinaryOperatorKind.LeftShift) return shiftInput >> amount;
                        long maximum = (long)shiftInput << amount;
                        return maximum <= 16 ? (int)maximum : null;
                    }
                    return shiftUpdate.OperatorKind != BinaryOperatorKind.LeftShift ? shiftInput : null;
                }
                if (frame is null && value is IFlowCaptureReferenceOperation reference)
                    return captureFacts.TryGetValue(reference.Id, out var snapshot) ? snapshot.Upper : null;
                if (!PureIndexValue(value, IsOwnedHelper, BoundCapture)) return null;
                if (value is IConditionalOperation { WhenTrue: { } yes, WhenFalse: { } no })
                    return Bound(yes) is int onTrue && Bound(no) is int onFalse ? Math.Max(onTrue, onFalse) : null;
                if (value is IParameterReferenceOperation parameter && frame is not null &&
                    frame.TryGetValue(parameter.Parameter, out int parameterUpper))
                    return parameterUpper;
                if (value is IInvocationOperation call && HelperBody(call) is { } expression)
                {
                    IMethodSymbol method = call.TargetMethod;
                    if (call.Arguments.Length != method.Parameters.Length || activeHelpers.Count >= 8) return null;
                    Dictionary<ISymbol, int> arguments = new(SymbolEqualityComparer.Default);
                    Dictionary<ISymbol, int> lowerArguments = new(SymbolEqualityComparer.Default);
                    HashSet<IParameterSymbol> seen = new(SymbolEqualityComparer.Default);
                    foreach (IArgumentOperation actual in Behavioral.TransactionHelperFlow.Actuals(call))
                    {
                        if (actual is not { ArgumentKind: ArgumentKind.Explicit,
                                Parameter: { RefKind: RefKind.None } formal } ||
                            (uint)formal.Ordinal >= (uint)method.Parameters.Length ||
                            !SymbolEqualityComparer.Default.Equals(method.Parameters[formal.Ordinal], formal) ||
                            !SymbolEqualityComparer.Default.Equals(actual.Value.Type, formal.Type) ||
                            !seen.Add(formal)) return null;
                        if (Bound(actual.Value) is int bound) arguments.Add(formal, bound);
                        if (LowerBound(actual.Value, depth + 1, frame, frameLower) is int minimum)
                            lowerArguments.Add(formal, minimum);
                    }
                    // Bound actuals in the caller's frame, then analyze the result
                    // using only the callee's exact formal symbols.
                    if (!activeHelpers.Add(method)) return null;
                    try
                    {
                        if (expression is IBlockOperation block)
                            return HelperBlockBounds(block, method, depth + 1, new(arguments, lowerArguments))?.Maximum;
                        return UpperBound(expression, depth + 1, arguments, frameLower: lowerArguments);
                    }
                    finally { activeHelpers.Remove(method); }
                }
                if (value is ILocalReferenceOperation { Local.RefKind: RefKind.None } local)
                {
                    if (frame is not null)
                        return frame.TryGetValue(local.Local, out int helperUpper) ? helperUpper : null;
                    if (numericFacts.TryGetValue(local.Local, out int localUpper)) return localUpper;
                }
                if (value is IParenthesizedOperation group) return Bound(group.Operand);
                if (value is IConversionOperation { OperatorMethod: null,
                        Conversion: { Exists: true, IsUserDefined: false } } conversion &&
                    (conversion.Conversion.IsIdentity || conversion.Conversion.IsNumeric) &&
                    TryIntegralShape(conversion.Type, out _, out _) &&
                    TryIntegralShape(conversion.Operand.Type, out _, out _) &&
                    Bound(conversion.Operand) is int converted)
                    return converted; // Every supported integral destination represents 0..16.

                if (value is IBinaryOperation division && division.Type?.SpecialType is SpecialType.System_UInt32 or SpecialType.System_Int32 &&
                    RoslynScalarOperationFacts.TryNonnegativePowerOfTwoDivisor(division, out int divisorShift) &&
                    PowerOfTwoUpperBound(division.OperatorKind, divisorShift,
                        Bound(division.LeftOperand)) is int divisionBound)
                    return divisionBound;

                if (value is IBinaryOperation shift &&
                    shift.Type?.SpecialType is SpecialType.System_Int32 or SpecialType.System_UInt32 &&
                    Behavioral.BehavioralScalarExpressionLowerer.SupportsShiftExpression(shift) &&
                    Bound(shift.LeftOperand) is int shiftedUpper)
                {
                    if (TryConstantMask(shift.RightOperand, out uint rawCount))
                    {
                        int amount = (int)(rawCount & 31);
                        if (shift.OperatorKind != BinaryOperatorKind.LeftShift) return shiftedUpper >> amount;
                        long maximum = (long)shiftedUpper << amount;
                        if (maximum <= 16) return (int)maximum;
                    }
                    else if (shift.OperatorKind != BinaryOperatorKind.LeftShift)
                        return shiftedUpper; // The effective count may be zero.
                }

                if (value is IBinaryOperation { OperatorMethod: null, IsLifted: false,
                        Type.SpecialType: SpecialType.System_Int32 or SpecialType.System_UInt32,
                        OperatorKind: BinaryOperatorKind.Subtract } subtraction &&
                    (!subtraction.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedPromotedArithmetic(subtraction)) &&
                    SymbolEqualityComparer.Default.Equals(subtraction.LeftOperand.Type, subtraction.Type) &&
                    SymbolEqualityComparer.Default.Equals(subtraction.RightOperand.Type, subtraction.Type) &&
                    Bound(subtraction.LeftOperand) is int leftUpper &&
                    Bound(subtraction.RightOperand) is int rightUpper &&
                    LowerBound(subtraction.LeftOperand, depth + 1, frame, frameLower) is int leftLower &&
                    LowerBound(subtraction.RightOperand, depth + 1, frame, frameLower) is int rightLower &&
                    0 <= rightLower && rightLower <= rightUpper && rightUpper <= leftLower &&
                    leftLower <= leftUpper && leftUpper <= 16)
                    // Both operands are nonnegative and ordered, so subtraction
                    // cannot wrap. Analyze operands at their original evaluation sites.
                    return leftUpper - rightLower;

                if (value is IBinaryOperation { OperatorMethod: null, IsLifted: false,
                        Type.SpecialType: SpecialType.System_Int32 or SpecialType.System_UInt32,
                        OperatorKind: BinaryOperatorKind.Add or BinaryOperatorKind.Multiply or BinaryOperatorKind.And } binary &&
                    (!binary.IsChecked || RoslynScalarOperationFacts.IsSafeCheckedPromotedArithmetic(binary)) &&
                    SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, binary.Type) &&
                    SymbolEqualityComparer.Default.Equals(binary.RightOperand.Type, binary.Type))
                {
                    if (BinaryUpperBound(binary.OperatorKind, Bound(binary.LeftOperand),
                            Bound(binary.RightOperand)) is int upper)
                        return upper;
                }
                // MayBits is a conservative envelope. A clear sign bit proves every
                // represented signed value nonnegative; the mask itself bounds its maximum.
                uint possible = Mask(value);
                return possible <= 16 ? (int)possible : null;
            }

            int? LowerBound(IOperation? value, int depth = 0,
                IReadOnlyDictionary<ISymbol, int>? frame = null,
                IReadOnlyDictionary<ISymbol, int>? frameLower = null, bool update = false)
            {
                if (--remaining < 0) throw new InvalidOperationException("Memory index analysis exceeded the CFG operation budget.");
                if (value is null || depth >= 32) return null;
                if (update && value is IIncrementOrDecrementOperation increment &&
                    Behavioral.OwnedScalarExpressions.UpdateTarget(increment) is { } target &&
                    target.Type?.SpecialType == SpecialType.System_Int32 &&
                    SymbolEqualityComparer.Default.Equals(increment.Type, target.Type))
                {
                    int? priorMinimum = LowerBound(target, depth + 1, frame, frameLower);
                    int? priorMaximum = UpperBound(target, depth + 1, frame, frameLower: frameLower);
                    if (increment.Kind == OperationKind.Increment && priorMinimum is int beforeIncrement &&
                        priorMaximum is int upper && upper < 16) return beforeIncrement + 1;
                    if (increment.Kind == OperationKind.Decrement && priorMinimum is int beforeDecrement &&
                        beforeDecrement >= 1 && priorMaximum is int decrementUpper && decrementUpper <= 16)
                        return beforeDecrement - 1;
                    return null;
                }
                if (frame is null && value is IFlowCaptureReferenceOperation reference)
                    return captureFacts.TryGetValue(reference.Id, out var snapshot) ? snapshot.Lower : null;
                if (!PureIndexValue(value, IsOwnedHelper, BoundCapture)) return null;
                int? Minimum(IOperation operand) => LowerBound(operand, depth + 1, frame, frameLower);
                int? Maximum(IOperation operand) => UpperBound(operand, depth + 1, frame, frameLower: frameLower);
                if (value.ConstantValue is { HasValue: true, Value: int constant } && constant >= 0 && constant <= 16)
                    return constant;
                if (value is ILocalReferenceOperation { Local.RefKind: RefKind.None } local)
                {
                    if (frameLower is not null)
                        return frameLower.TryGetValue(local.Local, out int helperMinimum) ? helperMinimum : null;
                    return numericMinimums.TryGetValue(local.Local, out int localMinimum) ? localMinimum : null;
                }
                if (value is IParameterReferenceOperation parameter && frameLower is not null &&
                    frameLower.TryGetValue(parameter.Parameter, out int parameterMinimum))
                    return parameterMinimum;
                if (value is IInvocationOperation call && HelperBody(call) is { } expression)
                {
                    IMethodSymbol method = call.TargetMethod;
                    if (call.Arguments.Length != method.Parameters.Length || activeHelpers.Count >= 8) return null;
                    Dictionary<ISymbol, int> minimums = new(SymbolEqualityComparer.Default);
                    Dictionary<ISymbol, int> maximums = new(SymbolEqualityComparer.Default);
                    HashSet<IParameterSymbol> seen = new(SymbolEqualityComparer.Default);
                    foreach (IArgumentOperation actual in Behavioral.TransactionHelperFlow.Actuals(call))
                    {
                        if (actual is not { ArgumentKind: ArgumentKind.Explicit, Parameter: { RefKind: RefKind.None } formal } ||
                            (uint)formal.Ordinal >= (uint)method.Parameters.Length ||
                            !SymbolEqualityComparer.Default.Equals(method.Parameters[formal.Ordinal], formal) ||
                            !SymbolEqualityComparer.Default.Equals(actual.Value.Type, formal.Type) || !seen.Add(formal)) return null;
                        if (UpperBound(actual.Value, depth + 1, frame, frameLower: frameLower) is int max) maximums.Add(formal, max);
                        if (LowerBound(actual.Value, depth + 1, frame, frameLower) is int min) minimums.Add(formal, min);
                    }
                    if (!activeHelpers.Add(method)) return null;
                    try
                    {
                        if (expression is IBlockOperation block)
                            return HelperBlockBounds(block, method, depth + 1, new(maximums, minimums))?.Minimum;
                        return LowerBound(expression, depth + 1, maximums, minimums);
                    }
                    finally { activeHelpers.Remove(method); }
                }
                if (value is IParenthesizedOperation group) return Minimum(group.Operand);
                if (value is IConditionalOperation { WhenTrue: { } yes, WhenFalse: { } no })
                    return Minimum(yes) is int onTrue && Minimum(no) is int onFalse ? Math.Min(onTrue, onFalse) : null;
                if (value is IConversionOperation { OperatorMethod: null } conversion &&
                    conversion.Conversion.Exists && (conversion.Conversion.IsIdentity || conversion.Conversion.IsNumeric) &&
                    SymbolEqualityComparer.Default.Equals(conversion.Type, conversion.Operand.Type))
                    return Minimum(conversion.Operand);
                if (value is IBinaryOperation binary && binary.OperatorMethod is null && !binary.IsLifted &&
                    !binary.IsChecked && binary.Type?.SpecialType is SpecialType.System_Int32 or SpecialType.System_UInt32 &&
                    SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, binary.Type) &&
                    SymbolEqualityComparer.Default.Equals(binary.RightOperand.Type, binary.Type))
                {
                    if (binary.OperatorKind == BinaryOperatorKind.And &&
                        (TryConstantMask(binary.LeftOperand, out uint leftMask) && leftMask <= 16 ||
                         TryConstantMask(binary.RightOperand, out uint rightMask) && rightMask <= 16) &&
                        Maximum(binary) is <= 16)
                        return 0;
                    if (binary.OperatorKind is BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr)
                    {
                        bool constantLeft = TryConstantMask(binary.LeftOperand, out uint leftBits) && leftBits <= 16;
                        bool constantRight = TryConstantMask(binary.RightOperand, out uint rightBits) && rightBits <= 16;
                        int? sourceMinimum = constantLeft ? Minimum(binary.RightOperand) :
                            constantRight ? Minimum(binary.LeftOperand) : null;
                        if (sourceMinimum is int nonnegative && nonnegative >= 0 && Maximum(binary) is <= 16)
                            return binary.OperatorKind == BinaryOperatorKind.Or
                                ? (int)(constantLeft ? leftBits : rightBits) : 0;
                    }
                    int? leftMinimum = Minimum(binary.LeftOperand), rightMinimum = Minimum(binary.RightOperand);
                    if (leftMinimum is int leftLow && rightMinimum is int rightLow &&
                        Maximum(binary.LeftOperand) is int leftHigh && Maximum(binary.RightOperand) is int rightHigh &&
                        leftLow <= leftHigh && rightLow <= rightHigh)
                        return binary.OperatorKind switch
                        {
                            BinaryOperatorKind.Add when leftHigh + rightHigh <= 16 => leftLow + rightLow,
                            BinaryOperatorKind.Subtract when leftLow >= rightHigh => leftLow - rightHigh,
                            BinaryOperatorKind.Multiply when leftHigh * rightHigh <= 16 => leftLow * rightLow,
                            _ => null
                        };
                }
                if (value is IBinaryOperation shift &&
                    Behavioral.BehavioralScalarExpressionLowerer.SupportsShiftExpression(shift) &&
                    Minimum(shift.LeftOperand) is int shiftMinimum &&
                    TryConstantMask(shift.RightOperand, out uint rawCount))
                {
                    int amount = (int)(rawCount & 31);
                    if (shift.OperatorKind is BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift)
                        return shiftMinimum >> amount;
                    if (shift.OperatorKind == BinaryOperatorKind.LeftShift && Maximum(shift.LeftOperand) is int shiftMaximum &&
                        shiftMinimum <= shiftMaximum && ((long)shiftMaximum << amount) <= 16)
                        return shiftMinimum << amount;
                }
                return null;
            }
            uint ShiftMask(IOperation left, IOperation right, BinaryOperatorKind kind)
            {
                uint value = Mask(left), count = Mask(right);
                int? exact = TryConstantMask(right, out uint rawCount) ? (int)(rawCount & 31) : null;
                uint CountMust(IOperation operand, int depth)
                {
                    if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                    if (TryConstantMask(operand, out uint constant)) return constant;
                    if (depth >= 8) return 0;
                    if (operand is IParenthesizedOperation group) return CountMust(group.Operand, depth + 1);
                    if (operand is not IBinaryOperation
                        { OperatorMethod: null, IsLifted: false, Type.SpecialType: SpecialType.System_Int32 } binary ||
                        binary.OperatorKind is not (BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr))
                        return 0;
                    IOperation variable = binary.LeftOperand;
                    if (!TryConstantMask(binary.RightOperand, out uint literal))
                    {
                        if (!TryConstantMask(binary.LeftOperand, out literal)) return 0;
                        variable = binary.RightOperand;
                    }
                    uint required = CountMust(variable, depth + 1);
                    return binary.OperatorKind switch
                    {
                        BinaryOperatorKind.And => required & literal,
                        BinaryOperatorKind.Or => required | literal,
                        _ => (required & ~literal) | (~Mask(variable) & literal)
                    };
                }
                uint countMust = exact.HasValue ? 0 : CountMust(right, 0) & 31;
                uint result = 0;
                // CLR masks Int32 shift counts to five bits. Enumerate every
                // low-bit combination consistent with both bit bounds.
                for (int amount = 0; amount < 32; amount++)
                {
                    if (exact is { } known ? amount != known : ((uint)amount & ~count) != 0 || ((uint)amount & countMust) != countMust)
                        continue;
                    result |= kind switch
                    {
                        BinaryOperatorKind.LeftShift => value << amount,
                        BinaryOperatorKind.RightShift => left.Type?.SpecialType == SpecialType.System_UInt32
                            ? value >> amount : unchecked((uint)(unchecked((int)value) >> amount)),
                        BinaryOperatorKind.UnsignedRightShift => value >> amount,
                        _ => uint.MaxValue
                    };
                }
                return result;
            }
            // Guaranteed one-bits complement Mask's possible one-bits. Restrict
            // nonconstant transfers to full-width values so sign extension cannot
            // turn a possible sign bit into a guaranteed one.
            uint MustMask(IOperation value, int depth = 0)
            {
                if (--remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                if (TryConstantMask(value, out uint constant)) return constant;
                if (depth >= 16 || value.Type?.SpecialType is not (SpecialType.System_Int32 or SpecialType.System_UInt32)) return 0;
                if (value is IParenthesizedOperation group) return MustMask(group.Operand, depth + 1);
                if (value is IConditionalOperation { IsRef: false, WhenTrue: { } yes, WhenFalse: { } no })
                    return MustMask(yes, depth + 1) & MustMask(no, depth + 1);
                if (value is IUnaryOperation { OperatorMethod: null, IsLifted: false } unary &&
                    SymbolEqualityComparer.Default.Equals(unary.Operand.Type, unary.Type))
                {
                    if (unary.OperatorKind == UnaryOperatorKind.BitwiseNegation)
                        return ~Mask(unary.Operand);
                    if (unary is { OperatorKind: UnaryOperatorKind.Minus, IsChecked: false })
                        return AddAbstractMasks(~MustMask(unary.Operand, depth + 1), ~Mask(unary.Operand), 1, 1, 32).Must;
                }
                if (value is not IBinaryOperation { OperatorMethod: null, IsLifted: false, IsChecked: false } binary ||
                    binary.OperatorKind is not (BinaryOperatorKind.And or BinaryOperatorKind.Or or BinaryOperatorKind.ExclusiveOr) ||
                    !SymbolEqualityComparer.Default.Equals(binary.LeftOperand.Type, binary.Type) ||
                    !SymbolEqualityComparer.Default.Equals(binary.RightOperand.Type, binary.Type)) return 0;
                uint left = MustMask(binary.LeftOperand, depth + 1), right = MustMask(binary.RightOperand, depth + 1);
                return binary.OperatorKind switch
                {
                    BinaryOperatorKind.And => left & right,
                    BinaryOperatorKind.Or => left | right,
                    BinaryOperatorKind.ExclusiveOr => (left & ~Mask(binary.RightOperand)) | (right & ~Mask(binary.LeftOperand)),
                    _ => 0
                };
            }
            uint ProductMask(IOperation left, IOperation right, int width = 32)
            {
                uint leftMay = Mask(left), rightMay = Mask(right);
                uint leftMust = MustMask(left), rightMust = MustMask(right);
                if (width < 32)
                {
                    uint widthMask = (1u << width) - 1;
                    leftMay &= widthMask;
                    rightMay &= widthMask;
                    leftMust &= widthMask;
                    rightMust &= widthMask;
                }

                uint resultMay = 0, resultMust = 0;
                for (int shift = 0; shift < width; shift++)
                {
                    uint flag = 1u << shift;
                    if ((rightMay & flag) == 0) continue;
                    remaining -= width;
                    if (remaining < 0)
                        throw new InvalidOperationException("Memory index dataflow budget exhausted.");
                    uint rowMay = leftMay << shift;
                    uint rowMust = (rightMust & flag) != 0 ? leftMust << shift : 0;
                    (resultMay, resultMust) = AddAbstractMasks(resultMay, resultMust, rowMay, rowMust, width);
                }
                // When both operands are definitely non-negative, their possible-bit
                // masks provide unsigned upper bounds. Intersect with the dense bit
                // envelope through the product bound when it does not wrap.
                bool leftSigned = TryIntegralShape(left.Type, out _, out bool leftIsSigned) && leftIsSigned;
                bool rightSigned = TryIntegralShape(right.Type, out _, out bool rightIsSigned) && rightIsSigned;
                if ((!leftSigned || (leftMay & 0x80000000u) == 0) &&
                    (!rightSigned || (rightMay & 0x80000000u) == 0))
                {
                    ulong upper = (ulong)leftMay * rightMay;
                    ulong limit = width == 32 ? uint.MaxValue : (1UL << width) - 1;
                    if (upper <= limit)
                    {
                        int highest = -1;
                        for (int bit = 0; bit < 32; bit++)
                            if ((upper & (1UL << bit)) != 0) highest = bit;
                        uint envelope = highest < 0 ? 0u : highest == 31 ? uint.MaxValue :
                            (1u << (highest + 1)) - 1;
                        resultMay &= envelope;
                    }
                }
                return resultMay;
            }
            (uint May, uint Must) AddAbstractMasks(uint leftMay, uint leftMust,
                uint rightMay, uint rightMust, int width)
            {
                int carries = 1;
                uint may = 0, must = 0;
                for (int bit = 0; bit < width; bit++)
                {
                    uint flag = 1u << bit;
                    int nextCarries = 0, sumValues = 0;
                    for (int x = 0; x <= 1; x++)
                    for (int y = 0; y <= 1; y++)
                    for (int carry = 0; carry <= 1; carry++)
                    {
                        if ((carries & (1 << carry)) == 0 ||
                            x == 0 && (leftMust & flag) != 0 || x == 1 && (leftMay & flag) == 0 ||
                            y == 0 && (rightMust & flag) != 0 || y == 1 && (rightMay & flag) == 0)
                            continue;
                        int value = x + y + carry;
                        sumValues |= 1 << (value & 1);
                        nextCarries |= 1 << (value >> 1);
                    }
                    if ((sumValues & 2) != 0) may |= flag;
                    if (sumValues == 2) must |= flag;
                    carries = nextCarries;
                }
                return (may, must);
            }
            uint ArithmeticMask(IOperation left, IOperation right, bool subtract, int width = 32)
            {
                uint leftMay = Mask(left), rightMay = Mask(right);
                uint leftMust = MustMask(left), rightMust = MustMask(right);
                // Track both possible carry values. Unknown bits may be zero or one.
                // Discard the final carry, matching unchecked Int32 arithmetic.
                int carries = 1;
                uint result = 0;
                for (int bit = 0; bit < width; bit++)
                {
                    uint flag = 1u << bit;
                    int next = 0;
                    for (int x = 0; x <= 1; x++)
                    for (int y = 0; y <= 1; y++)
                    for (int carry = 0; carry <= 1; carry++)
                    {
                        if ((carries & (1 << carry)) == 0 ||
                            x == 0 && (leftMust & flag) != 0 || x == 1 && (leftMay & flag) == 0 ||
                            y == 0 && (rightMust & flag) != 0 || y == 1 && (rightMay & flag) == 0)
                            continue;
                        int value = subtract ? x - y - carry : x + y + carry;
                        if ((value & 1) != 0) result |= flag;
                        int outgoing = subtract ? (value < 0 ? 1 : 0) : (value >> 1);
                        next |= 1 << outgoing;
                    }
                    carries = next;
                }
                return NormalizeIntegralMask(result, left.Type);
            }
            remaining -= transfers[block].Count + facts.Count + cellFacts.Count + countFacts.Count +
                numericFacts.Count + numericMinimums.Count + captureFacts.Count + 1;
            if (remaining < 0) throw new InvalidOperationException("Memory index dataflow budget exhausted.");
            foreach ((ILocalSymbol? local, IOperation? value, bool read, bool update) in transfers[block])
            {
                if (value is IFlowCaptureOperation capture)
                {
                    // Snapshot at the definition, without re-evaluating the source
                    // after control flow reaches the array index.
                    uint bits = Mask(capture.Value);
                    ulong? cells = FiniteCells(capture.Value);
                    uint counts = CountCells(capture.Value);
                    int? maximum = needsNumericCopyBounds ? UpperBound(capture.Value) : null;
                    int? minimum = maximum.HasValue ? LowerBound(capture.Value) : null;
                    if (bits == uint.MaxValue && !maximum.HasValue && !cells.HasValue && counts == uint.MaxValue) captureFacts.Remove(capture.Id);
                    else captureFacts[capture.Id] = new(bits, maximum, minimum, cells, counts);
                }
                else if (read)
                {
                    uint useMask = Mask(value);
                    if (FiniteCells(value, rootUpdate: true) is ulong exactCells) finiteCells[value!] = exactCells;
                    else finiteCells.Remove(value!);
                    if (value is not null && helperIndexRoots.Contains(value) && value.Type?.SpecialType == SpecialType.System_Int32 &&
                        PureIndexValue(value, IsOwnedHelper) && UpperBound(value) is int indexUpper &&
                        indexUpper is >= 0 and <= 16 && LowerBound(value) is int indexLower && indexLower >= 0 && indexLower <= indexUpper)
                    {
                        // Numeric bounds describe an interval. Include every lower bit
                        // that can occur anywhere in that interval.
                        useMask &= System.Numerics.BitOperations.RoundUpToPowerOf2((uint)indexUpper + 1) - 1;
                    }
                    uses[value!] = useMask;
                    if (needsNumericCopyBounds)
                    {
                        if (UpperBound(value) is { } upper) upperBounds[value!] = upper;
                        else upperBounds.Remove(value!);
                    }
                }
                else if (local is { RefKind: RefKind.None } && TryIntegralShape(local.Type, out _, out _))
                {
                    // Resolve the initializer before invalidating capture snapshots.
                    // The local receives this value even though later uses cannot
                    // depend on the capture id itself.
                    bool available = value is not null &&
                        (update || PureIndexValue(value, IsOwnedHelper, BoundCapture));
                    uint bits = !available ? uint.MaxValue : NormalizeIntegralMask(Mask(value), local.Type);
                    ulong? cells = available ? UpdatedCells(value!) : null;
                    uint counts = !available ? uint.MaxValue : update ? UpdatedCounts(value!) : CountCells(value);
                    if (update && cells is ulong updated)
                    {
                        counts = 0;
                        for (ulong b = updated; b != 0; b &= b - 1)
                            counts |= 1u << (System.Numerics.BitOperations.TrailingZeroCount(b) & 31);
                    }
                    int? upper = needsNumericCopyBounds && available && value is not null &&
                        SymbolEqualityComparer.Default.Equals(local.Type, value.Type)
                        ? UpperBound(value, update: update) : null;
                    int? lower = upper.HasValue
                        ? LowerBound(value, update: update) : null;
                    // Resolve all facts at the same point before the write.
                    captureFacts.Clear();
                    if (bits == uint.MaxValue) facts.Remove(local);
                    else facts[local] = bits;
                    if (cells is ulong possibleCells) cellFacts[local] = possibleCells;
                    else cellFacts.Remove(local);
                    if (counts == uint.MaxValue) countFacts.Remove(local);
                    else countFacts[local] = counts;
                    if (upper is { } knownUpper) numericFacts[local] = knownUpper;
                    else numericFacts.Remove(local);
                    if (lower is { } knownLower && upper is { } maximum && knownLower <= maximum)
                        numericMinimums[local] = knownLower;
                    else numericMinimums.Remove(local);
                }
                else if (update || local is not null) captureFacts.Clear();
            }
            foreach (BasicBlock next in successors[block])
            {
                bool changed = false;
                if (!inputs.TryGetValue(next, out Dictionary<ILocalSymbol, uint>? merged))
                {
                    inputs.Add(next, new(facts, SymbolEqualityComparer.Default));
                    cellInputs.Add(next, new(cellFacts, SymbolEqualityComparer.Default));
                    countInputs.Add(next, new(countFacts, SymbolEqualityComparer.Default));
                    upperInputs.Add(next, new(numericFacts, SymbolEqualityComparer.Default));
                    lowerInputs.Add(next, new(numericMinimums, SymbolEqualityComparer.Default));
                    captureInputs.Add(next, captureFacts.Where(pair => captureRegions.TryGetValue(pair.Key, out var region) &&
                        IsRegionAncestor(region, next.EnclosingRegion)).ToDictionary(pair => pair.Key, pair => pair.Value));
                    changed = true;
                }
                else
                {
                    foreach ((ILocalSymbol? local, uint prior) in merged.ToArray())
                    {
                        uint union = prior | facts.GetValueOrDefault(local, uint.MaxValue);
                        if (union == prior) continue;
                        if (union == uint.MaxValue) merged.Remove(local);
                        else merged[local] = union;
                        changed = true;
                    }
                    Dictionary<ILocalSymbol, ulong> cellsMerged = cellInputs[next];
                    foreach ((ILocalSymbol local, ulong prior) in cellsMerged.ToArray())
                    {
                        if (!cellFacts.TryGetValue(local, out ulong incoming))
                        {
                            cellsMerged.Remove(local);
                            changed = true;
                            continue;
                        }
                        ulong union = prior | incoming;
                        if (union == prior) continue;
                        cellsMerged[local] = union;
                        changed = true;
                    }
                    Dictionary<ILocalSymbol, uint> countsMerged = countInputs[next];
                    foreach ((ILocalSymbol local, uint prior) in countsMerged.ToArray())
                    {
                        uint union = prior | countFacts.GetValueOrDefault(local, uint.MaxValue);
                        if (union == prior) continue;
                        if (union == uint.MaxValue) countsMerged.Remove(local);
                        else countsMerged[local] = union;
                        changed = true;
                    }
                    Dictionary<ILocalSymbol, int> numericMerged = upperInputs[next];
                    // A numeric upper bound is a must fact: all incoming paths must
                    // carry one. Join surviving bounds with Max, and never resurrect
                    // a key after an unknown predecessor removed it.
                    foreach ((ILocalSymbol? local, int prior) in numericMerged.ToArray())
                    {
                        if (!numericFacts.TryGetValue(local, out int incoming))
                        {
                            numericMerged.Remove(local);
                            changed = true;
                            continue;
                        }
                        int maximum = Math.Max(prior, incoming);
                        if (maximum == prior) continue;
                        numericMerged[local] = maximum;
                        changed = true;
                    }
                    Dictionary<ILocalSymbol, int> lowerMerged = lowerInputs[next];
                    // A lower bound is also a must fact. Join with Min across all
                    // predecessors and drop it as soon as one path is unknown.
                    foreach ((ILocalSymbol? local, int prior) in lowerMerged.ToArray())
                    {
                        if (!numericMinimums.TryGetValue(local, out int incoming))
                        {
                            lowerMerged.Remove(local);
                            changed = true;
                            continue;
                        }
                        int minimum = Math.Min(prior, incoming);
                        if (minimum == prior) continue;
                        lowerMerged[local] = minimum;
                        changed = true;
                    }
                    // Every reachable predecessor must supply the capture in its
                    // declaring region. Missing and unknown snapshots are dropped.
                    Dictionary<CaptureId, IndexCaptureFact> captureMerged = captureInputs[next];
                    foreach ((CaptureId id, IndexCaptureFact prior) in captureMerged.ToArray())
                    {
                        if (!captureFacts.TryGetValue(id, out var incoming) ||
                            !captureRegions.TryGetValue(id, out var region) || !IsRegionAncestor(region, next.EnclosingRegion))
                        {
                            captureMerged.Remove(id);
                            changed = true;
                            continue;
                        }
                        var union = prior.Merge(incoming);
                        if (union == prior) continue;
                        if (union.Bits == uint.MaxValue && !union.Upper.HasValue && !union.Cells.HasValue && union.Counts == uint.MaxValue) captureMerged.Remove(id);
                        else captureMerged[id] = union;
                        changed = true;
                    }
                }
                if (changed && queued.Add(next)) pending.Enqueue(next);
            }
        }
        return uses;
    }
}
