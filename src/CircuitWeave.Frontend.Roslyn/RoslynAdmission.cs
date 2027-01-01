using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.FlowAnalysis;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Separate hardware admission. NoHeap/attributes alone never establish RTL semantics.</summary>
public interface IRoslynHardwareBodyInspector
{
    HardwareAdmissionReport AnalyzeBody(IMethodSymbol method, IOperation body,
        ControlFlowGraph? cfg, HardwareBindingEntry binding,
        CancellationToken cancellationToken = default);
}

public interface IRoslynHardwareSymbolResolver
{
    IMethodSymbol ResolveExactMethod(Compilation compilation,
        HardwareBindingSource source);
}

public static class RoslynCfgDiagnosticCodes
{
    public const string UnownedBody = "HWR0501";
    public const string InvalidCompilation = "HWR0502";
    public const string CfgUnavailable = "HWR0503";
    public const string UnreachableCode = "HWR0504";
    public const string UnprovenControlFlow = "HWR0505";
    public const string DefiniteAssignment = "HWR0506";
    public const string Budget = "HWR0507";
    public const string UnpinnedInputs = "HWR0510";
    public const string InvalidRequest = "HWR0511";
    public const string ExtractRefused = "HWR0512";
}

/// <summary>
/// CFG and operation effect gate for bounded scalar functions.
/// A positive report is not a provenance or equivalence verdict.
/// </summary>
public sealed class RoslynHardwareBodyInspector : IRoslynHardwareBodyInspector
{
    public HardwareAdmissionReport AnalyzeBody(IMethodSymbol method, IOperation body,
        ControlFlowGraph? cfg, HardwareBindingEntry binding,
        CancellationToken cancellationToken = default)
        => AnalyzeBodyWithProjectGraph(method, body, cfg, binding, null, cancellationToken);

    public HardwareAdmissionReport AnalyzeBodyWithProjectGraph(IMethodSymbol method, IOperation body,
        ControlFlowGraph? cfg, HardwareBindingEntry binding,
        IReadOnlyList<RoslynProjectCompilationNode>? projectGraph,
        CancellationToken cancellationToken = default)
        => AnalyzeOwnedBody(method, body, cfg, binding, projectGraph, cancellationToken, out _);

    internal HardwareAdmissionReport AnalyzeOwnedBody(IMethodSymbol method, IOperation body,
        ControlFlowGraph? cfg, HardwareBindingEntry binding,
        IReadOnlyList<RoslynProjectCompilationNode>? projectGraph,
        CancellationToken cancellationToken, out BehavioralFunctionBoundary? function, BehavioralFunctionBoundary? checkpoint = null)
    {
        function = null;
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(binding);
        cancellationToken.ThrowIfCancellationRequested();
        if (binding.Policy is null || binding.Hardware is null ||
            binding.Policy.LanguageProfile != "hwp-scalar-v1" ||
            (!string.IsNullOrEmpty(binding.Hardware.Kind) &&
                binding.Hardware.Kind != "combinational") ||
            binding.Hardware.Clock is not null ||
            binding.Hardware.Reset is not null ||
            binding.Hardware.Overflow is not null and not "wrap" ||
            binding.Hardware.LatencyCycles is not null and not 0 ||
            binding.Hardware.InitiationInterval is not null and not 1)
            return new HardwareAdmissionReport(HwAdmissionVerdict.Refused,
                [new HwDiagnostic(RoslynCfgDiagnosticCodes.InvalidRequest,
                    HwDiagnosticSeverity.Error,
                    "Only the explicitly combinational hwp-scalar-v1 wrap/zero-latency hardware profile is admitted.")],
                null, binding.Policy?.LanguageProfile ?? "");
        List<HwDiagnostic> errors = new List<HwDiagnostic>();
        void Error(string code, string message) =>
            errors.Add(new HwDiagnostic(code, HwDiagnosticSeverity.Error, message,
                body.Syntax.SyntaxTree.FilePath, body.Syntax.SpanStart, body.Syntax.Span.Length));

        MethodDeclarationSyntax[] declarations = method.DeclaringSyntaxReferences
            .Select(x => x.GetSyntax(cancellationToken)).OfType<MethodDeclarationSyntax>().ToArray();
        if (declarations.Length != 1 ||
            declarations[0].SyntaxTree != body.Syntax.SyntaxTree ||
            (declarations[0].Body is null && declarations[0].ExpressionBody is null) ||
            !declarations[0].Span.Contains(body.Syntax.Span) ||
            !method.IsStatic || method.IsAsync || method.IsGenericMethod ||
            method.IsVirtual || method.IsOverride || method.IsAbstract || method.IsExtern)
            Error(RoslynCfgDiagnosticCodes.UnownedBody,
                "Exactly one ordinary source-owned static method body is required.");

        // Passing ANY descendant IBlockOperation is not sufficient. In
        // particular, a nested block may contain an innocent return while
        // operations before it have checked, throwing, or heap effects. Require
        // the exact semantic body root of the selected owned declaration before
        // checking effects/CFG. The caller cannot shrink the inspected source.
        if (errors.Count == 0)
        {
            MethodDeclarationSyntax ownedDeclaration = declarations[0];
            SemanticModel? ownedModel = body.SemanticModel;
            if (ownedModel is null ||
                ownedModel.SyntaxTree != ownedDeclaration.SyntaxTree ||
                !SymbolEqualityComparer.Default.Equals(
                    ownedModel.GetDeclaredSymbol(ownedDeclaration, cancellationToken), method))
            {
                Error(RoslynCfgDiagnosticCodes.UnownedBody,
                    "The supplied IOperation is not bound to the exact owned method.");
            }
            else
            {
                IOperation? expectedBody = ownedDeclaration.Body is not null
                    ? ownedModel.GetOperation(ownedDeclaration.Body, cancellationToken)
                    : (ownedModel.GetOperation(ownedDeclaration, cancellationToken)
                        as IMethodBodyOperation)?.ExpressionBody;
                if (expectedBody is null ||
                    expectedBody.Kind != body.Kind ||
                    expectedBody.Syntax.SyntaxTree != body.Syntax.SyntaxTree ||
                    expectedBody.Syntax.Span != body.Syntax.Span ||
                    expectedBody.Syntax.RawKind != body.Syntax.RawKind)
                    Error(RoslynCfgDiagnosticCodes.UnownedBody,
                        "Only the complete owned method-body operation root may be inspected.");
            }
        }
        // Preserve effect-specific HWR040x diagnostics even when structural
        // method ownership has already failed. Neither check can make the
        // result Admitted unless both independently succeed.
        IMethodSymbol? ResolveProjectSource(IMethodSymbol referenced)
        {
            if (projectGraph is null)
                return SymbolEqualityComparer.Default.Equals(referenced.ContainingAssembly, method.ContainingAssembly)
                    ? referenced : null;
            string assembly = referenced.ContainingAssembly.Identity.ToString();
            RoslynProjectCompilationNode? ownerNode = projectGraph.SingleOrDefault(node =>
                node.Compilation.Assembly.Identity.ToString() == assembly);
            if (ownerNode is null) return null;
            // Local functions have no documentation declaration ID. Resolve only
            // the exact source symbol in its owning compilation.
            if (referenced.MethodKind == MethodKind.LocalFunction)
            {
                if (referenced.DeclaringSyntaxReferences is not [var site] ||
                    !ownerNode.Compilation.ContainsSyntaxTree(site.SyntaxTree) ||
                    site.GetSyntax(cancellationToken) is not LocalFunctionStatementSyntax local ||
                    !SymbolEqualityComparer.Default.Equals(ownerNode.Compilation.GetSemanticModel(site.SyntaxTree)
                        .GetDeclaredSymbol(local, cancellationToken), referenced)) return null;
                return referenced;
            }
            string? declarationId = DocumentationCommentId.CreateDeclarationId(referenced.OriginalDefinition);
            IMethodSymbol[] matches = declarationId is null ? [] :
                DocumentationCommentId.GetSymbolsForDeclarationId(declarationId, ownerNode.Compilation)
                    .OfType<IMethodSymbol>().Where(candidate =>
                        candidate.ContainingAssembly.Identity.ToString() == assembly &&
                        candidate.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) ==
                        referenced.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
                    .Distinct<IMethodSymbol>(SymbolEqualityComparer.Default).ToArray();
            return matches.Length == 1 ? matches[0].OriginalDefinition : null;
        }

        bool tupleProjection = RoslynScalarOperationFacts.TryGetScalarTupleLocalCopy(body, method, out _);
        bool sourceSwitch = tupleProjection || RequiresSourceSwitch(body, method);
        bool useBehavioral = tupleProjection || !RequiresDirectLowering(body, cancellationToken, retainSwitchTree: sourceSwitch);
        Dictionary<IMethodSymbol, IOperation> ownedExpressions = new Dictionary<IMethodSymbol, IOperation>(SymbolEqualityComparer.Default);
        RoslynScalarEffectResult effects = new RoslynScalarEffectPreflight()
            .AnalyzeCore(method, body, cancellationToken, ResolveProjectSource, useBehavioral);
        errors.AddRange(effects.Diagnostics);
        if (errors.Count != 0)
            return Report(errors, binding);

        // A semantic model belonging to the REAL method declaration is mandatory.
        // Do not accept an arbitrary caller-supplied CFG as proof of method identity.
        MethodDeclarationSyntax declaration = declarations[0];
        SemanticModel? model = body.SemanticModel;
        if (model is null || model.SyntaxTree != declaration.SyntaxTree ||
            !SymbolEqualityComparer.Default.Equals(model.GetDeclaredSymbol(declaration, cancellationToken), method))
        {
            Error(RoslynCfgDiagnosticCodes.UnownedBody,
                "The operation does not carry the owned method's semantic model.");
            return Report(errors, binding);
        }
        if (model.Compilation.GetDiagnostics(cancellationToken)
            .Any(x => x.Severity == DiagnosticSeverity.Error))
            Error(RoslynCfgDiagnosticCodes.InvalidCompilation,
                "Compiler errors prevent C# definite-assignment or type reasoning.");

        // The caller's direct IOperation effects are NOT enough: even a pure
        // syntactic invocation can hide a throwing, checked or heap-using helper.
        // Inventory the entire bounded source-owned graph, detecting recursion,
        // and preflight every helper's OWN operation body. These pins are internal
        // to semantic analysis; external provenance is still checked by Extract.
        if (errors.Count == 0)
        {
            try
            {
                if (projectGraph is not null)
                    new RoslynProjectGraphOwnedClosureAnalyzer().Analyze(model.Compilation, method,
                        projectGraph, maxMethods: 16, cancellationToken: cancellationToken);
                else
                {
                    SyntaxTree[] trees = model.Compilation.SyntaxTrees.ToArray();
                    string[] paths = trees.Select(t => t.FilePath.Replace('\\', '/')).ToArray();
                    if (paths.Distinct(StringComparer.Ordinal).Count() != paths.Length)
                        Error(RoslynCfgDiagnosticCodes.UnownedBody,
                            "Duplicate source tree paths prevent unambiguous owned-body closure.");
                    else
                    {
                        Dictionary<string, string> pins = trees.ToDictionary(t => t.FilePath.Replace('\\', '/'),
                            RoslynHardwareSymbolFingerprint.ComputeSourceDigest, StringComparer.Ordinal);
                        new RoslynOwnedBodyClosureAnalyzer().Analyze(model.Compilation, method, pins,
                            maxMethods: 16, cancellationToken: cancellationToken);
                    }
                }
            }
            catch (RoslynOwnedClosureException ex) { Error(ex.Code, ex.Message); }

            if (errors.Count == 0)
            {
                Queue<IMethodSymbol> pending = new Queue<IMethodSymbol>();
                HashSet<IMethodSymbol> visited = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
                // A later helper can force the entire closure back to direct lowering.
                // Preserve original diagnostics for any expression that needed substitution.
                List<HwDiagnostic> directHelperRefusals = [];
                pending.Enqueue(method);
                while (pending.Count > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    IMethodSymbol? ownedCurrent = ResolveProjectSource(pending.Dequeue());
                    if (ownedCurrent is null)
                    {
                        Error(RoslynOwnedClosureDiagnosticCodes.ExternalCall,
                            "Helper call is outside the captured project graph.");
                        break;
                    }
                    IMethodSymbol current = ownedCurrent.OriginalDefinition;
                    if (!visited.Add(current)) continue;
                    if (visited.Count > 16)
                    {
                        Error(RoslynCfgDiagnosticCodes.Budget, "Helper effect traversal budget exceeded.");
                        break;
                    }
                    SyntaxNode declarationOfCall = current.DeclaringSyntaxReferences.Single()
                        .GetSyntax(cancellationToken);
                    CSharpCompilation helperCompilation = projectGraph?.SingleOrDefault(node =>
                        node.Compilation.Assembly.Identity.Equals(current.ContainingAssembly.Identity))?.Compilation as CSharpCompilation
                        ?? (CSharpCompilation)model.Compilation;
                    SemanticModel helperModel = helperCompilation.GetSemanticModel(declarationOfCall.SyntaxTree);
                    IOperation? helperBody = ImmediateStaticDelegate.GetOwnedBody(
                        helperModel, declarationOfCall, cancellationToken);
                    if (helperBody is null)
                    {
                        Error(RoslynCfgDiagnosticCodes.UnownedBody, "Owned helper has no semantic body.");
                        break;
                    }
                    if (!SymbolEqualityComparer.Default.Equals(current, method))
                    {
                        // Only exact, same-compilation scalar expressions can be substituted.
                        // Other helper bodies retain the bounded call-aware direct route.
                        if (helperCompilation == model.Compilation)
                        {
                            IOperation? expression = OwnedScalarExpressions.SubstitutionBody(helperBody, current, cancellationToken);
                            if (expression is not null &&
                                RoslynBehavioralScalarBuilder.ScalarType(current.ReturnType) is not null &&
                                !RequiresDirectLowering(expression, cancellationToken, retainSwitchTree: true))
                                ownedExpressions.Add(current, expression);
                            else if (useBehavioral)
                            {
                                useBehavioral = false;
                                errors.AddRange(new RoslynScalarEffectPreflight()
                                    .Analyze(method, body, cancellationToken, ResolveProjectSource).Diagnostics);
                            }
                        }
                        else if (useBehavioral)
                        {
                            useBehavioral = false;
                            errors.AddRange(new RoslynScalarEffectPreflight()
                                .Analyze(method, body, cancellationToken, ResolveProjectSource).Diagnostics);
                        }
                        var helperPreflight = new RoslynScalarEffectPreflight();
                        RoslynScalarEffectResult helperEffects = helperPreflight.Analyze(
                            current, helperBody, cancellationToken, ResolveProjectSource);
                        if (!helperEffects.SafeSubset && useBehavioral && ownedExpressions.ContainsKey(current))
                        {
                            directHelperRefusals.AddRange(helperEffects.Diagnostics);
                            helperEffects = helperPreflight.AnalyzeCore(current, helperBody,
                                cancellationToken, ResolveProjectSource, requireBehavioralCfg: true);
                        }
                        errors.AddRange(helperEffects.Diagnostics);
                    }
                    void VisitCalls(IOperation operation)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        // A declaration is visited through its admitted invocation.
                        if (operation is ILocalFunctionOperation) return;
                        if (operation is IInvocationOperation invocation &&
                            !OwnedConstantLookup.IsOwnedDimensionCall(invocation, cancellationToken))
                            pending.Enqueue((useBehavioral &&
                                ImmediateStaticDelegate.TryResolve(invocation, out var target) &&
                                SymbolEqualityComparer.Default.Equals(target.ContainingAssembly, current.ContainingAssembly)
                                ? target : invocation.TargetMethod).OriginalDefinition);
                        foreach (IOperation child in operation.ChildOperations)
                            VisitCalls(child);
                    }
                    VisitCalls(helperBody);
                }
                if (!useBehavioral)
                    errors.AddRange(directHelperRefusals);
            }
        }

        ControlFlowGraph? graph = null;
        try
        {
            IOperation? rootOperation = model.GetOperation(declaration, cancellationToken);
            graph = rootOperation switch
            {
                IMethodBodyOperation m when m.Parent is null =>
                    ControlFlowGraph.Create(m, cancellationToken),
                IBlockOperation b when b.Parent is null =>
                    ControlFlowGraph.Create(b, cancellationToken),
                _ => ControlFlowGraph.Create(declaration, model, cancellationToken)
            };
        }
        catch (ArgumentException)
        {
            // Fail closed; some syntax roots cannot be used to form a CFG.
        }
        catch (InvalidOperationException)
        {
            // No speculative lowering when Roslyn has no valid CFG root.
        }
        if (graph is null)
            Error(RoslynCfgDiagnosticCodes.CfgUnavailable, "Roslyn could not construct an owned CFG.");
        if (graph is not null && cfg is not null &&
            (cfg.OriginalOperation.Syntax.SyntaxTree != graph.OriginalOperation.Syntax.SyntaxTree ||
             cfg.OriginalOperation.Syntax.Span != graph.OriginalOperation.Syntax.Span))
            Error(RoslynCfgDiagnosticCodes.CfgUnavailable, "Supplied CFG does not identify the owned method.");

        if (graph is not null && useBehavioral && errors.Count == 0)
        {
            if (graph.Blocks.Any(b => !b.IsReachable && (b.Operations.Length != 0 || b.BranchValue is not null)))
                Error(RoslynCfgDiagnosticCodes.UnreachableCode, "The scalar CFG contains unreachable operations.");
            else
            {
                BehavioralFunctionBoundaryBuildResult built = sourceSwitch
                    ? BuildSourceSwitchBoundary(model.Compilation, method, body, graph, ownedExpressions, cancellationToken)
                    : new RoslynBehavioralScalarControlFlowBuilder()
                        .BuildPureAssignmentCfgCore(model.Compilation, method, false, cancellationToken, graph,
                            ownedExpressions);
                if (built.Boundary is null)
                    Error(RoslynCfgDiagnosticCodes.UnprovenControlFlow,
                        $"{built.RefusalCode}: {built.RefusalReason}");
                else if (checkpoint is not null)
                {
                    // A stage SHA pins the retained bytes; source and snapshot
                    // pins identify the compilation. Neither proves that the
                    // retained BIR represents that compilation. Re-project the
                    // admitted source and require the complete canonical typed
                    // boundary to match before using the portable checkpoint.
                    // Export uses the documentation ID, not the builder's display string.
                    byte[] projected = MemoryBoundaryCheckpointCodec.Encode(built.Boundary with
                        { ExactSymbol = ScalarExportSymbol(method) }, cancellationToken);
                    byte[] retained = MemoryBoundaryCheckpointCodec.Encode(checkpoint, cancellationToken);
                    if (!projected.AsSpan().SequenceEqual(retained))
                        Error(RoslynCfgDiagnosticCodes.InvalidRequest,
                            "Retained scalar BIR differs from the canonical projection of its pinned source.");
                    else
                        function = checkpoint;
                }
                else
                    function = built.Boundary;
            }
        }
        else if (checkpoint is not null && !useBehavioral)
            Error(RoslynCfgDiagnosticCodes.InvalidRequest, "Retained scalar BIR is incompatible with direct lowering.");
        else if (graph is not null && !useBehavioral)
        {
            if (graph.Blocks.Length > 128)
                Error(RoslynCfgDiagnosticCodes.Budget, "CFG exceeds the 128-block budget.");
            IConditionalOperation? directIfReturn = body switch
            {
                IMethodBodyOperation { BlockBody: IBlockOperation { Operations.Length: 1, Operations: [IConditionalOperation conditional] } } => conditional,
                IBlockOperation { Operations.Length: 1, Operations: [IConditionalOperation conditional] } => conditional,
                _ => null
            };
            ISwitchOperation? directSwitchReturn = body switch
            {
                IMethodBodyOperation { BlockBody: IBlockOperation { Operations.Length: 1, Operations: [ISwitchOperation switchOperation] } } => switchOperation,
                IBlockOperation { Operations.Length: 1, Operations: [ISwitchOperation switchOperation] } => switchOperation,
                _ => null
            };
            bool onlyProvenConstantDeadArm = false;
            bool onlyProvenConstantDeadShortCircuitRhs = false;
            int constantTreeReachableReturns = 0;
            if (directIfReturn is not null && directIfReturn.WhenFalse is not null &&
                RoslynScalarOperationFacts.TryGetDirectIfReturnTree(directIfReturn, method.ReturnType,
                    out int constantTreeConditionalCount, out int constantTreeReturnCount))
                onlyProvenConstantDeadArm = IsSingleConstantDirectIfReturnTree(graph.Blocks,
                    directIfReturn, constantTreeConditionalCount, constantTreeReturnCount,
                    out constantTreeReachableReturns);
            IOperation? returnedShortCircuit = body switch
            {
                IMethodBodyOperation { ExpressionBody: IBlockOperation { Operations: [IReturnOperation { ReturnedValue: { } value }] } } => value,
                IBlockOperation { Operations: [IReturnOperation { ReturnedValue: { } value }] } => value,
                _ => null
            };
            bool hasPrunedShortCircuit = returnedShortCircuit is not null &&
                RoslynScalarOperationFacts.TryGetPrunedConstantShortCircuit(returnedShortCircuit,
                    out IBinaryOperation prunedShortCircuit, out _) &&
                ReferenceEquals(prunedShortCircuit, returnedShortCircuit) &&
                IsPrunedConstantShortCircuitCfg(graph.Blocks, prunedShortCircuit);
            onlyProvenConstantDeadShortCircuitRhs = hasPrunedShortCircuit;
            if (graph.Blocks.Any(b => !b.IsReachable &&
                (b.Operations.Length != 0 || b.BranchValue is not null)) &&
                !onlyProvenConstantDeadArm && !onlyProvenConstantDeadShortCircuitRhs)
                Error(RoslynCfgDiagnosticCodes.UnreachableCode,
                    "Unreachable executable blocks may not masquerade as admitted behavior.");

            BasicBlock[] reached = graph.Blocks.Where(b => b.IsReachable).ToArray();
            int returns = reached.Count(b =>
                b.FallThroughSuccessor?.Semantics == ControlFlowBranchSemantics.Return ||
                b.ConditionalSuccessor?.Semantics == ControlFlowBranchSemantics.Return);
            IConditionalOperation? conditionalReturn = body switch
            {
                IMethodBodyOperation { ExpressionBody: IBlockOperation { Operations.Length: 1, Operations: [IReturnOperation { ReturnedValue: IConditionalOperation expression }] } } => expression,
                IBlockOperation { Operations.Length: 1, Operations: [IReturnOperation { ReturnedValue: IConditionalOperation expression }] } => expression,
                _ => null
            };
            IOperation? singleReturnedExpression = body switch
            {
                IMethodBodyOperation { ExpressionBody: IBlockOperation { Operations.Length: 1,
                    Operations: [IReturnOperation { ReturnedValue: { } expression }] } } => expression,
                IBlockOperation { Operations.Length: 1,
                    Operations: [IReturnOperation { ReturnedValue: { } expression }] } => expression,
                _ => null
            };
            bool pureShortCircuitExpression =
                RoslynScalarOperationFacts.IsPureShortCircuitBoolean(singleReturnedExpression);
            bool prunedShortCircuitExpression = hasPrunedShortCircuit && returns == 1;
            bool scalarConditionalExpression = singleReturnedExpression is IConditionalOperation returnConditional &&
                returnConditional.WhenFalse is not null &&
                RoslynScalarOperationFacts.IsConditionalSelector(returnConditional.Condition);
            ISwitchExpressionOperation? integralSwitchExpression = singleReturnedExpression as ISwitchExpressionOperation;
            bool scalarSwitchExpression = integralSwitchExpression is not null &&
                RoslynScalarOperationFacts.TryGetBoundedIntegralConstantSwitch(integralSwitchExpression,
                    method.ReturnType, out _) && returns == 1 &&
                IsBoundedIntegralConstantSwitchTree(graph.Blocks, integralSwitchExpression);
            int switchStatementCaseCount = 0;
            bool scalarSwitchStatement = directSwitchReturn is not null &&
                RoslynScalarOperationFacts.TryGetBoundedIntegralConstantSwitchStatement(directSwitchReturn,
                    method.ReturnType, out _, out switchStatementCaseCount) &&
                returns == switchStatementCaseCount + 1 &&
                IsBoundedIntegralConstantSwitchStatementTree(graph.Blocks, directSwitchReturn,
                    switchStatementCaseCount);
            bool assignedLocalSwitchMerge = RoslynScalarOperationFacts.TryGetAssignedLocalSwitchMerge(body,
                    method.ReturnType, out _, out ISwitchOperation? assignedSwitch,
                    out ILocalSymbol? assignedSwitchTarget,
                    out IReadOnlyList<ISimpleAssignmentOperation>? assignedSwitchValues,
                    out IOperation? assignedSwitchReturn) &&
                returns == 1 && IsAssignedLocalSwitchMergeCfg(graph.Blocks, assignedSwitch!,
                    assignedSwitchTarget!, assignedSwitchValues!, assignedSwitchReturn!);
            bool assignedLocalBranchMerge = IsAssignedLocalBranchMerge(body, method.ReturnType, graph.Blocks);
            bool checkedLocalArithmeticMerge = useBehavioral &&
                RoslynScalarOperationFacts.TryGetCheckedLocalArithmeticMerge(body, out _, out _);
            bool twoLocalAssignedBranchMerge = IsTwoLocalAssignedBranchMerge(body, method.ReturnType, graph.Blocks);
            bool assignedLocalConditionalUpdate = IsAssignedLocalConditionalUpdate(body, method.ReturnType) &&
                IsSingleAssignedLocalConditionalUpdate(graph.Blocks, body);
            bool earlyReturnGuardSequence = RoslynScalarOperationFacts.TryGetEarlyReturnGuardSequence(body,
                    method.ReturnType, out IReadOnlyList<(IConditionalOperation Guard, IOperation ReturnValue)>? guards,
                    out IOperation? fallthroughReturnValue) && guards is not null &&
                returns == guards.Count + 1 && IsSingleEarlyReturnGuardSequence(graph.Blocks,
                    guards, fallthroughReturnValue!);
            bool guardedWordDivision = RoslynScalarOperationFacts.TryGetGuardedWordDivision(body, method,
                    out RoslynScalarOperationFacts.GuardedWordDivisionShape? guardedWordDivisionShape) &&
                returns == 3 && graph.Blocks.All(block => block.IsReachable);
            bool guardedSignedInt32Division = RoslynScalarOperationFacts.TryGetGuardedSignedInt32Division(body, method,
                    out _) && returns == 3 && graph.Blocks.All(block => block.IsReachable);
            bool guardedUnsignedWordDivision = RoslynScalarOperationFacts.TryGetGuardedUnsignedWordDivision(body,
                    method, out _) &&
                returns == 2 && graph.Blocks.All(block => block.IsReachable);
            bool guardedWordRemainder = RoslynScalarOperationFacts.TryGetGuardedWordRemainder(body, method,
                    out _) &&
                returns == 3 && graph.Blocks.All(block => block.IsReachable);
            bool guardedUnsignedWordRemainder = RoslynScalarOperationFacts.TryGetGuardedUnsignedWordRemainder(body,
                    method, out _) &&
                returns == 2 && graph.Blocks.All(block => block.IsReachable);
            bool boundedScalarForLoop = RoslynScalarOperationFacts.TryGetBoundedScalarForLoop(body,
                    method.ReturnType, out ILocalSymbol? accumulator, out IOperation? accumulatorInitializer,
                    out IForLoopOperation? forLoop, out ILocalSymbol? induction,
                    out IIncrementOrDecrementOperation? loopIncrement,
                    out ISimpleAssignmentOperation? loopUpdate, out _) && returns == 1 &&
                IsSingleBoundedScalarForLoop(graph.Blocks, body, accumulator!, accumulatorInitializer!,
                    forLoop!, induction!, loopIncrement!, loopUpdate!);
            bool boundedScalarForLoopWithTwoRecurrences =
                RoslynScalarOperationFacts.TryGetBoundedScalarForLoopWithTwoRecurrences(body,
                    method.ReturnType, out ILocalSymbol? firstAccumulator, out IOperation? firstInitializer,
                    out ILocalSymbol? secondAccumulator, out IOperation? secondInitializer,
                    out IOperation? returnedValue,
                    out IForLoopOperation? twoRecurrenceLoop, out ILocalSymbol? twoRecurrenceInduction,
                    out IIncrementOrDecrementOperation? twoRecurrenceIncrement,
                    out ISimpleAssignmentOperation? firstUpdate, out ISimpleAssignmentOperation? secondUpdate,
                    out _) && returns == 1 &&
                IsTwoRecurrenceBoundedScalarForLoop(graph.Blocks, body, firstAccumulator!, firstInitializer!,
                    secondAccumulator!, secondInitializer!, returnedValue!, twoRecurrenceLoop!, twoRecurrenceInduction!,
                    twoRecurrenceIncrement!, firstUpdate!, secondUpdate!);
            bool straightLine = returns == 1 && reached.All(b => b.ConditionKind == ControlFlowConditionKind.None) &&
                reached.Any(b => b.FallThroughSuccessor?.Destination is { } next &&
                    next.Ordinal <= b.Ordinal && next.Kind != BasicBlockKind.Exit) == false;
            bool conditionalDiamond = conditionalReturn is not null && returns == 1 &&
                IsSingleConditionalDiamond(graph.Blocks, conditionalReturn);
            bool directIfReturnTree = directIfReturn is not null &&
                RoslynScalarOperationFacts.TryGetDirectIfReturnTree(directIfReturn,
                    method.ReturnType, out int conditionalCount, out int returnCount) &&
                (returns == returnCount && IsSingleDirectIfReturnTree(graph.Blocks,
                    directIfReturn, conditionalCount, returnCount) ||
                 returns == returnCount && IsSingleShortCircuitIfReturnTree(graph.Blocks,
                    directIfReturn, conditionalCount, returnCount) ||
                 onlyProvenConstantDeadArm && returns == constantTreeReachableReturns);
            if (!straightLine && !conditionalDiamond && !directIfReturnTree &&
                !pureShortCircuitExpression && !prunedShortCircuitExpression &&
                !scalarConditionalExpression && !scalarSwitchExpression &&
                !scalarSwitchStatement && !assignedLocalSwitchMerge &&
                !assignedLocalBranchMerge && !checkedLocalArithmeticMerge &&
                !twoLocalAssignedBranchMerge && !assignedLocalConditionalUpdate &&
                !earlyReturnGuardSequence && !guardedWordDivision && !guardedSignedInt32Division && !guardedUnsignedWordDivision &&
                !guardedWordRemainder && !guardedUnsignedWordRemainder &&
                !boundedScalarForLoop &&
                !boundedScalarForLoopWithTwoRecurrences)
                Error(RoslynCfgDiagnosticCodes.UnprovenControlFlow,
                    "Only straight-line returns, scalar conditional-expression returns, one or two exact assigned-local scalar branch merges, an initialized-local conditional update, up to four top-level early-return guards with a scalar fallthrough return, or exact guarded signed/unsigned word division and remainder profiles, a single statically bounded scalar for-loop recurrence, or one exact two-local recurrence under the same static loop bounds, a bounded depth-five direct if/else return tree, an exact bounded integral switch with one to four distinct direct-return or assigned-local cases and a final default, a switch expression with up to four distinct exact integral constants and a final discard, or a pure Boolean short-circuit expression are admitted.");

            // The legacy recognizer and exact seven-block topology above establish a finite
            // induction domain. Lower that domain into straight-line BIR and keep refusal final.
            if (errors.Count == 0 && (boundedScalarForLoop || boundedScalarForLoopWithTwoRecurrences))
            {
                BehavioralFunctionBoundaryBuildResult built = new RoslynBehavioralLoopBuilder()
                    .BuildBoundedScalarForLoop(model.Compilation, method, ownedExpressions, cancellationToken);
                if (built.Boundary is null)
                    Error(RoslynCfgDiagnosticCodes.UnprovenControlFlow,
                        $"{built.RefusalCode}: {built.RefusalReason}");
                else
                    function = built.Boundary;
            }

        }
        if (graph is not null && declaration.Body is not null)
        {
            ControlFlowAnalysis? flow = model.AnalyzeControlFlow(declaration.Body);
            DataFlowAnalysis? data = model.AnalyzeDataFlow(declaration.Body);
            if (!flow.Succeeded || flow.EndPointIsReachable)
                Error(RoslynCfgDiagnosticCodes.UnprovenControlFlow,
                    "Not all source control-flow paths return.");
            if (!data.Succeeded)
                Error(RoslynCfgDiagnosticCodes.DefiniteAssignment,
                    "C# definite assignment could not be established.");
        }
        return Report(errors, binding);
    }

    internal static string ScalarExportSymbol(IMethodSymbol method) =>
        method.GetDocumentationCommentId() ?? method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);

    internal static bool RequiresSourceSwitch(IOperation body, IMethodSymbol method)
    {
        // Roslyn's enclosing CFG does not contain a local function's body.
        // Keep the declaration on the source path and substitute its exact target.
        if (RoslynScalarOperationFacts.TryGetScalarTupleLocalCopy(body, method, out _))
            return true;
        if (body is IBlockOperation block && block.Operations.Any(op => op is ILocalFunctionOperation))
            return true;
        // Keep linear table bodies on the source projection. An if statement
        // needs edge-specific table bindings alongside the scalar SSA map.
        if (body.DescendantsAndSelf().Any(op => op is IArrayCreationOperation) &&
            !body.DescendantsAndSelf().Any(op => op is IConditionalOperation { Syntax: IfStatementSyntax }))
            return true;
        // Keep only the original single-switch return on its direct topology.
        // Nested switches require their own selector and cannot share that topology.
        var single = OwnedScalarExpressions.ReturnedValue(body);
        // A pure returned expression can retain nested conditional arms in the
        // source projection. CFG capture references would otherwise hide the
        // proven arm ranges from a surrounding checked conversion or operator.
        if (single is not null && single is not IConditionalOperation &&
            !method.ReturnsByRef && !method.ReturnsByRefReadonly &&
            SymbolEqualityComparer.Default.Equals(single.Type, method.ReturnType) &&
            OwnedScalarExpressions.Total(single) &&
            single.DescendantsAndSelf().OfType<IConditionalOperation>().ToArray() is { Length: > 0 } choices &&
            choices.All(choice => !choice.IsRef &&
                BehavioralScalarExpressionLowerer.ConditionalArmsMatch(choice) &&
                RoslynScalarOperationFacts.IsConditionalSelector(choice.Condition, behavioral: true)))
            return true;
        foreach (var selection in body.DescendantsAndSelf().OfType<ISwitchExpressionOperation>())
            if (!ReferenceEquals(single, selection) ||
                !RoslynScalarOperationFacts.TryGetBoundedIntegralConstantSwitch(selection, method.ReturnType, out _))
                return true;
        // Preserve the established direct-return and single-target CFG profiles.
        if (body is IBlockOperation { Operations: [ISwitchOperation direct] } &&
            RoslynScalarOperationFacts.TryGetBoundedIntegralConstantSwitchStatement(direct, method.ReturnType,
                out _, out _)) return false;
        return body.DescendantsAndSelf().OfType<ISwitchOperation>().Any(statement =>
            OwnedScalarExpressions.SwitchSections(statement) is not null) &&
            !RoslynScalarOperationFacts.TryGetAssignedLocalSwitchMerge(body, method.ReturnType,
                out _, out _, out _, out _, out _);
    }

    // Called only after owned closure, effects, compilation and reachability checks.
    private static BehavioralFunctionBoundaryBuildResult BuildSourceSwitchBoundary(Compilation compilation,
        IMethodSymbol method, IOperation body, ControlFlowGraph graph,
        IReadOnlyDictionary<IMethodSymbol, IOperation> ownedExpressions, CancellationToken token)
    {
        if (graph.Blocks.Length > 66 || method.ReturnsByRef || method.ReturnsByRefReadonly ||
            body is not IBlockOperation ||
            (!RoslynScalarOperationFacts.TryGetScalarTupleLocalCopy(body, method, out _) &&
                OwnedScalarExpressions.SubstitutionBody(body, method, token) is null))
            return BehavioralFunctionBoundaryBuildResult.Refuse("BIRCFG0001",
                "Expected a bounded scalar source body with typed returns.");
        var built = new RoslynBehavioralScalarBuilder().Build(compilation, method, token, ownedExpressions);
        if (built.Function is not { } scalar)
            return new(null, built.RefusalCode, built.RefusalReason);
        foreach (var instruction in scalar.Instructions)
        {
            token.ThrowIfCancellationRequested();
            if (!BehavioralScalarOperationRules.TryGetProperties(instruction.Opcode, out var properties) ||
                properties is not { Effects: BehavioralScalarEffectKind.None, Faults: BehavioralScalarFaultSemantics.None } ||
                properties.OperandCount != instruction.Operands.Count)
                return BehavioralFunctionBoundaryBuildResult.Refuse("BIRCFG0001",
                    "Source expression projection requires pure fault-free scalar instructions.");
        }
        var boundary = BehavioralFunctionBoundaryAdapter.FromScalarExpression(scalar);
        return new(boundary with { Body = boundary.Body with
            { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure } }, null, null);
    }

    // Choose the legacy profiles before lowering. A BIR refusal is always final.
    private static bool RequiresDirectLowering(IOperation body, CancellationToken cancellationToken,
        bool retainSwitchTree = false)
    {
        foreach (IOperation op in body.DescendantsAndSelf())
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Source projections and substituted helpers retain the original pattern tree.
            if (retainSwitchTree && op is ISwitchExpressionOperation selection &&
                BehavioralScalarExpressionLowerer.SupportsScalarSwitch(selection)) continue;
            if (op is IBinaryOperation division &&
                (RoslynScalarOperationFacts.TryUnsignedPowerOfTwoDivisor(division, out _) ||
                 RoslynScalarOperationFacts.TrySignedPowerOfTwoOrNegativeDivisor(division, out _) ||
                 RoslynScalarOperationFacts.IsSafeConstantDivisionOrRemainder(division) ||
                 RoslynScalarOperationFacts.IsSafeCheckedConstantDivisionOrRemainder(division))) continue;
            // Unsigned operands already use the logical ShiftRight BIR
            // signature. The direct profile keeps its existing signed >>> path.
            if (op is IBinaryOperation { OperatorKind: BinaryOperatorKind.UnsignedRightShift,
                    Type.SpecialType: SpecialType.System_UInt32 or SpecialType.System_UInt64 } logicalShift &&
                BehavioralScalarExpressionLowerer.SupportsShiftExpression(logicalShift))
                continue;
            if (op is ILoopOperation or ITupleOperation or IFieldReferenceOperation
                or ISwitchExpressionOperation or IVariableDeclaratorOperation { Symbol.IsConst: true }
                or IBinaryOperation { OperatorKind: BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder
                    or BinaryOperatorKind.UnsignedRightShift }
                or IConditionalOperation { Condition.ConstantValue.HasValue: true }
                or IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr,
                    IsLifted: false,
                    LeftOperand.ConstantValue.HasValue: true })
                return true;
        }
        return false;
    }

    private static bool IsAssignedLocalBranchMerge(IOperation? body, ITypeSymbol returnType,
        IReadOnlyList<BasicBlock> blocks)
    {
        if (body is not IBlockOperation block || block.Operations.Length is not (3 or 4 or 5) ||
            block.Operations[0] is not IVariableDeclarationGroupOperation declarations ||
            declarations.Declarations.Length != 1 || declarations.Declarations[0].Declarators.Length != 1 ||
            declarations.Declarations[0].Declarators[0] is not { } declarator ||
            !SymbolEqualityComparer.Default.Equals(declarator.Symbol.Type, returnType))
            return false;

        if (block.Operations.Length == 3 &&
            block.Operations[1] is IConditionalOperation singleConditional &&
            RoslynScalarOperationFacts.IsConditionalSelector(singleConditional.Condition) &&
            RoslynScalarOperationFacts.TryGetAssignedLocalBranchMerge(singleConditional,
                out ILocalSymbol? singleTarget, out _, out _) &&
            SymbolEqualityComparer.Default.Equals(declarator.Symbol, singleTarget) &&
            (declarator.Initializer is not { Value.Type: { } singleInitializerType } ||
                SymbolEqualityComparer.Default.Equals(singleInitializerType, returnType)) &&
            block.Operations[2] is IReturnOperation { ReturnedValue: { } singleReturn } &&
            SymbolEqualityComparer.Default.Equals(singleReturn.Type, returnType) &&
            RoslynScalarOperationFacts.ReferencesLocal(singleReturn, singleTarget!))
            return true;

        if (block.Operations.Length == 5)
        {
            if (block.Operations[1] is not IConditionalOperation first ||
                block.Operations[2] is not IConditionalOperation second ||
                block.Operations[3] is not IConditionalOperation third ||
                !TryMerge(first, out ILocalSymbol? thirdFirstTarget, out IReadOnlyList<ISimpleAssignmentOperation>? thirdFirstTrue, out IReadOnlyList<ISimpleAssignmentOperation>? thirdFirstFalse) ||
                !TryMerge(second, out ILocalSymbol? thirdSecondTarget, out IReadOnlyList<ISimpleAssignmentOperation>? thirdSecondTrue, out IReadOnlyList<ISimpleAssignmentOperation>? thirdSecondFalse) ||
                !TryMerge(third, out ILocalSymbol? thirdThirdTarget, out IReadOnlyList<ISimpleAssignmentOperation>? thirdThirdTrue, out IReadOnlyList<ISimpleAssignmentOperation>? thirdThirdFalse) ||
                !SymbolEqualityComparer.Default.Equals(declarator.Symbol, thirdFirstTarget) ||
                !SymbolEqualityComparer.Default.Equals(thirdFirstTarget, thirdSecondTarget) ||
                !SymbolEqualityComparer.Default.Equals(thirdFirstTarget, thirdThirdTarget) ||
                (declarator.Initializer is { Value.Type: { } thirdInitializerType } &&
                    !SymbolEqualityComparer.Default.Equals(thirdInitializerType, returnType)) ||
                block.Operations[4] is not IReturnOperation { ReturnedValue: { } thirdReturned } ||
                !SymbolEqualityComparer.Default.Equals(thirdReturned.Type, returnType) ||
                !RoslynScalarOperationFacts.ReferencesLocal(thirdReturned, thirdFirstTarget!) ||
                !AssignmentsHaveExactType(thirdFirstTrue!, returnType) ||
                !AssignmentsHaveExactType(thirdFirstFalse!, returnType) ||
                !AssignmentsHaveExactType(thirdSecondTrue!, returnType) ||
                !AssignmentsHaveExactType(thirdSecondFalse!, returnType) ||
                !AssignmentsHaveExactType(thirdThirdTrue!, returnType) ||
                !AssignmentsHaveExactType(thirdThirdFalse!, returnType))
                return false;

            return IsThreeSequentialAssignedLocalBranchMergeCfg(blocks, declarator,
                [first, second, third],
                [thirdFirstTrue!, thirdSecondTrue!, thirdThirdTrue!],
                [thirdFirstFalse!, thirdSecondFalse!, thirdThirdFalse!], thirdReturned);
        }

        if (block.Operations.Length != 4 ||
            block.Operations[1] is not IConditionalOperation firstConditional ||
            block.Operations[2] is not IConditionalOperation secondConditional ||
            !RoslynScalarOperationFacts.IsConditionalSelector(firstConditional.Condition) ||
            !RoslynScalarOperationFacts.IsConditionalSelector(secondConditional.Condition) ||
            !RoslynScalarOperationFacts.TryGetAssignedLocalBranchMerge(firstConditional,
                out ILocalSymbol? firstTarget,
                out IReadOnlyList<ISimpleAssignmentOperation>? firstTrue,
                out IReadOnlyList<ISimpleAssignmentOperation>? firstFalse) ||
            !RoslynScalarOperationFacts.TryGetAssignedLocalBranchMerge(secondConditional,
                out ILocalSymbol? secondTarget,
                out IReadOnlyList<ISimpleAssignmentOperation>? secondTrue,
                out IReadOnlyList<ISimpleAssignmentOperation>? secondFalse) ||
            !SymbolEqualityComparer.Default.Equals(declarator.Symbol, firstTarget) ||
            !SymbolEqualityComparer.Default.Equals(firstTarget, secondTarget) ||
            (declarator.Initializer is { Value.Type: { } initializerType } &&
                !SymbolEqualityComparer.Default.Equals(initializerType, returnType)) ||
            block.Operations[3] is not IReturnOperation { ReturnedValue: { } returned } ||
            !SymbolEqualityComparer.Default.Equals(returned.Type, returnType) ||
            !RoslynScalarOperationFacts.ReferencesLocal(returned, firstTarget!) ||
            !AssignmentsHaveExactType(firstTrue!, returnType) ||
            !AssignmentsHaveExactType(firstFalse!, returnType) ||
            !AssignmentsHaveExactType(secondTrue!, returnType) ||
            !AssignmentsHaveExactType(secondFalse!, returnType))
            return false;

        return IsTwoSequentialAssignedLocalBranchMergeCfg(blocks, declarator, firstConditional,
            firstTrue!, firstFalse!, secondConditional, secondTrue!, secondFalse!, returned);
    }

    private static bool IsTwoLocalAssignedBranchMerge(IOperation? body, ITypeSymbol returnType,
        IReadOnlyList<BasicBlock> blocks)
    {
        if (body is not IBlockOperation { Operations.Length: 3 } block ||
            block.Operations[0] is not IVariableDeclarationGroupOperation declarations ||
            declarations.Declarations.Length != 1 || declarations.Declarations[0].Declarators.Length != 2 ||
            declarations.Declarations[0].Declarators.Any(declarator => declarator.Initializer is not null) ||
            block.Operations[1] is not IConditionalOperation conditional ||
            conditional.WhenFalse is null ||
            !RoslynScalarOperationFacts.IsConditionalSelector(conditional.Condition) ||
            !RoslynScalarOperationFacts.TryGetTwoLocalAssignedBranchMerges(conditional, out IReadOnlyList<(ILocalSymbol Target, ISimpleAssignmentOperation WhenTrue, ISimpleAssignmentOperation WhenFalse)>? merges) ||
            merges is null ||
            block.Operations[2] is not IReturnOperation { ReturnedValue: { } returned } ||
            !SymbolEqualityComparer.Default.Equals(returned.Type, returnType))
            return false;

        ILocalSymbol first = declarations.Declarations[0].Declarators[0].Symbol;
        ILocalSymbol second = declarations.Declarations[0].Declarators[1].Symbol;
        if (SymbolEqualityComparer.Default.Equals(first, second) ||
            !SymbolEqualityComparer.Default.Equals(first.Type, returnType) ||
            !SymbolEqualityComparer.Default.Equals(second.Type, returnType) ||
            !merges.Any(merge => SymbolEqualityComparer.Default.Equals(merge.Target, first)) ||
            !merges.Any(merge => SymbolEqualityComparer.Default.Equals(merge.Target, second)) ||
            !RoslynScalarOperationFacts.ReferencesLocal(returned, first) ||
            !RoslynScalarOperationFacts.ReferencesLocal(returned, second) ||
            !HasOnlyTheseLocalReferences(returned, first, second))
            return false;

        return IsTwoLocalAssignedBranchMergeCfg(blocks, conditional, merges, returned);
    }

    private static bool HasOnlyTheseLocalReferences(IOperation operation, ILocalSymbol first, ILocalSymbol second)
    {
        if (operation is ILocalReferenceOperation local &&
            !SymbolEqualityComparer.Default.Equals(local.Local, first) &&
            !SymbolEqualityComparer.Default.Equals(local.Local, second))
            return false;
        return operation.ChildOperations.All(child => HasOnlyTheseLocalReferences(child, first, second));
    }

    private static bool IsTwoLocalAssignedBranchMergeCfg(IReadOnlyList<BasicBlock> blocks,
        IConditionalOperation conditional,
        IReadOnlyList<(ILocalSymbol Target, ISimpleAssignmentOperation WhenTrue,
            ISimpleAssignmentOperation WhenFalse)> merges, IOperation returned)
    {
        if (blocks.Count != 6 || blocks.Any(block => !block.IsReachable) || merges.Count != 2) return false;
        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation? left, IOperation? right) => left is not null && right is not null &&
            left.Syntax.SyntaxTree == right.Syntax.SyntaxTree && left.Syntax.Span == right.Syntax.Span;
        static ISimpleAssignmentOperation? AssignmentOperation(IOperation operation) => operation switch
        {
            IExpressionStatementOperation { Operation: ISimpleAssignmentOperation assignment } => assignment,
            ISimpleAssignmentOperation assignment => assignment,
            _ => null
        };
        static bool HasAssignments(BasicBlock block,
            IReadOnlyList<ISimpleAssignmentOperation> expected, IReadOnlyList<ILocalSymbol> targets) =>
            block.Kind == BasicBlockKind.Block && block.Operations.Length == expected.Count &&
            block.BranchValue is null && block.ConditionKind == ControlFlowConditionKind.None &&
            block.ConditionalSuccessor is null && block.Operations.Select(AssignmentOperation)
                .Where((assignment, index) => assignment is null ||
                    !SameSyntax(assignment, expected[index]) ||
                    assignment.Target is not ILocalReferenceOperation localTarget ||
                    !targets.Any(target => SymbolEqualityComparer.Default.Equals(localTarget.Local, target)))
                .Any() == false;

        BasicBlock entry = blocks[0], test = blocks[1], whenTrue = blocks[2],
            whenFalse = blocks[3], result = blocks[4], exit = blocks[5];
        IReadOnlyList<ISimpleAssignmentOperation> trueAssignments = merges.Select(merge => merge.WhenTrue).ToArray();
        IReadOnlyList<ISimpleAssignmentOperation> falseAssignments = merges.Select(merge => merge.WhenFalse).ToArray();
        IReadOnlyList<ILocalSymbol> targets = merges.Select(merge => merge.Target).ToArray();
        if (entry.Kind != BasicBlockKind.Entry || entry.Operations.Length != 0 || entry.BranchValue is not null ||
            Destination(entry.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != test ||
            test.Kind != BasicBlockKind.Block || test.Operations.Length != 0 ||
            test.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            !SameSyntax(test.BranchValue, conditional.Condition) ||
            !HasAssignments(whenTrue, trueAssignments, targets) || !HasAssignments(whenFalse, falseAssignments, targets) ||
            !SameSyntax(result.BranchValue, returned) || result.Operations.Length != 0 ||
            result.ConditionalSuccessor is not null || exit.Kind != BasicBlockKind.Exit ||
            exit.Operations.Length != 0 || exit.BranchValue is not null)
            return false;

        return Destination(test.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == whenTrue &&
            Destination(test.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) == whenFalse &&
            Destination(whenTrue.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == result &&
            Destination(whenFalse.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == result &&
            Destination(result.FallThroughSuccessor, ControlFlowBranchSemantics.Return) == exit;
    }

    private static bool TryMerge(IConditionalOperation conditional,
        out ILocalSymbol? target, out IReadOnlyList<ISimpleAssignmentOperation>? whenTrue,
        out IReadOnlyList<ISimpleAssignmentOperation>? whenFalse)
    {
        target = null; whenTrue = null; whenFalse = null;
        return RoslynScalarOperationFacts.IsConditionalSelector(conditional.Condition) &&
            RoslynScalarOperationFacts.TryGetAssignedLocalBranchMerge(conditional,
                out target, out whenTrue, out whenFalse);
    }

    private static bool IsThreeSequentialAssignedLocalBranchMergeCfg(IReadOnlyList<BasicBlock> blocks,
        IVariableDeclaratorOperation declarator, IReadOnlyList<IConditionalOperation> conditionals,
        IReadOnlyList<IReadOnlyList<ISimpleAssignmentOperation>> trueAssignments,
        IReadOnlyList<IReadOnlyList<ISimpleAssignmentOperation>> falseAssignments, IOperation returned)
    {
        if (blocks.Count != 12 || blocks.Any(block => !block.IsReachable)) return false;
        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation? left, IOperation? right) => left is not null && right is not null &&
            left.Syntax.SyntaxTree == right.Syntax.SyntaxTree && left.Syntax.Span == right.Syntax.Span;
        static ISimpleAssignmentOperation? AssignmentOperation(IOperation operation) => operation switch
        {
            IExpressionStatementOperation { Operation: ISimpleAssignmentOperation assignment } => assignment,
            ISimpleAssignmentOperation assignment => assignment,
            _ => null
        };
        static bool HasAssignments(BasicBlock block,
            IReadOnlyList<ISimpleAssignmentOperation> expected, ILocalSymbol target) =>
            block.Kind == BasicBlockKind.Block && block.Operations.Length == expected.Count &&
            block.BranchValue is null && block.ConditionKind == ControlFlowConditionKind.None &&
            block.ConditionalSuccessor is null && block.Operations.Select(AssignmentOperation)
                .Where((assignment, index) => assignment is null ||
                    !SameSyntax(assignment, expected[index]) ||
                    assignment.Target is not ILocalReferenceOperation localTarget ||
                    !SymbolEqualityComparer.Default.Equals(localTarget.Local, target)).Any() == false;

        ILocalSymbol target = declarator.Symbol;
        BasicBlock entry = blocks[0], result = blocks[10], exit = blocks[11];
        if (entry.Kind != BasicBlockKind.Entry || entry.Operations.Length != 0 || entry.BranchValue is not null ||
            Destination(entry.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != blocks[1] ||
            result.Kind != BasicBlockKind.Block || result.Operations.Length != 0 ||
            !SameSyntax(result.BranchValue, returned) || result.ConditionalSuccessor is not null ||
            exit.Kind != BasicBlockKind.Exit || exit.Operations.Length != 0 || exit.BranchValue is not null)
            return false;

        for (int merge = 0; merge < 3; merge++)
        {
            int testIndex = 1 + merge * 3;
            BasicBlock test = blocks[testIndex], whenTrue = blocks[testIndex + 1], whenFalse = blocks[testIndex + 2];
            if (test.Kind != BasicBlockKind.Block || test.ConditionKind != ControlFlowConditionKind.WhenFalse ||
                !SameSyntax(test.BranchValue, conditionals[merge].Condition) ||
                test.Operations.Length != (merge == 0 && declarator.Initializer is not null ? 1 : 0) ||
                (merge == 0 && declarator.Initializer is not null &&
                    (AssignmentOperation(test.Operations[0]) is not { } initAssignment ||
                     initAssignment.Target is not ILocalReferenceOperation initTarget ||
                     !SymbolEqualityComparer.Default.Equals(initTarget.Local, target) ||
                     !SameSyntax(initAssignment.Value, declarator.Initializer.Value))) ||
                !HasAssignments(whenTrue, trueAssignments[merge], target) ||
                !HasAssignments(whenFalse, falseAssignments[merge], target)) return false;

            BasicBlock join = merge == 2 ? result : blocks[testIndex + 3];
            if (Destination(test.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != whenTrue ||
                Destination(test.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != whenFalse ||
                Destination(whenTrue.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != join ||
                Destination(whenFalse.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != join)
                return false;
        }
        return Destination(result.FallThroughSuccessor, ControlFlowBranchSemantics.Return) == exit;
    }

    private static bool AssignmentsHaveExactType(IReadOnlyList<ISimpleAssignmentOperation> assignments,
        ITypeSymbol type) => assignments.Count is >= 1 and <= RoslynScalarOperationFacts.MaxAssignedLocalBranchStatements &&
        assignments.All(assignment => SymbolEqualityComparer.Default.Equals(assignment.Value.Type, type));

    private static bool IsTwoSequentialAssignedLocalBranchMergeCfg(IReadOnlyList<BasicBlock> blocks,
        IVariableDeclaratorOperation declarator, IConditionalOperation firstConditional,
        IReadOnlyList<ISimpleAssignmentOperation> firstTrue, IReadOnlyList<ISimpleAssignmentOperation> firstFalse,
        IConditionalOperation secondConditional, IReadOnlyList<ISimpleAssignmentOperation> secondTrue,
        IReadOnlyList<ISimpleAssignmentOperation> secondFalse, IOperation returned)
    {
        if (blocks.Count != 9 || blocks.Any(block => !block.IsReachable)) return false;

        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation? left, IOperation? right) => left is not null && right is not null &&
            left.Syntax.SyntaxTree == right.Syntax.SyntaxTree && left.Syntax.Span == right.Syntax.Span;
        static ISimpleAssignmentOperation? AssignmentOperation(IOperation operation) => operation switch
        {
            IExpressionStatementOperation { Operation: ISimpleAssignmentOperation assignment } => assignment,
            ISimpleAssignmentOperation assignment => assignment,
            _ => null
        };
        static bool HasAssignments(BasicBlock block,
            IReadOnlyList<ISimpleAssignmentOperation> expected, ILocalSymbol target) =>
            block.Kind == BasicBlockKind.Block && block.Operations.Length == expected.Count &&
            block.BranchValue is null && block.ConditionKind == ControlFlowConditionKind.None &&
            block.ConditionalSuccessor is null && block.Operations.Select(AssignmentOperation)
                .Where((assignment, index) => assignment is null ||
                    !SameSyntax(assignment, expected[index]) ||
                    assignment.Target is not ILocalReferenceOperation localTarget ||
                    !SymbolEqualityComparer.Default.Equals(localTarget.Local, target)).Any() == false;

        BasicBlock entry = blocks[0], firstTest = blocks[1], firstTrueBlock = blocks[2],
            firstFalseBlock = blocks[3], secondTest = blocks[4], secondTrueBlock = blocks[5],
            secondFalseBlock = blocks[6], result = blocks[7], exit = blocks[8];
        ILocalSymbol target = declarator.Symbol;
        if (entry.Kind != BasicBlockKind.Entry || entry.Operations.Length != 0 || entry.BranchValue is not null ||
            firstTest.Kind != BasicBlockKind.Block || firstTest.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            !SameSyntax(firstTest.BranchValue, firstConditional.Condition) ||
            firstTest.Operations.Length != (declarator.Initializer is null ? 0 : 1) ||
            (declarator.Initializer is not null &&
                (AssignmentOperation(firstTest.Operations[0]) is not { } initializerAssignment ||
                 initializerAssignment.Target is not ILocalReferenceOperation initializedTarget ||
                 !SymbolEqualityComparer.Default.Equals(initializedTarget.Local, target) ||
                 !SameSyntax(initializerAssignment.Value, declarator.Initializer.Value))) ||
            !HasAssignments(firstTrueBlock, firstTrue, target) ||
            !HasAssignments(firstFalseBlock, firstFalse, target) ||
            secondTest.Kind != BasicBlockKind.Block || secondTest.Operations.Length != 0 ||
            secondTest.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            !SameSyntax(secondTest.BranchValue, secondConditional.Condition) ||
            !HasAssignments(secondTrueBlock, secondTrue, target) ||
            !HasAssignments(secondFalseBlock, secondFalse, target) ||
            result.Kind != BasicBlockKind.Block || result.Operations.Length != 0 ||
            !SameSyntax(result.BranchValue, returned) || result.ConditionalSuccessor is not null ||
            exit.Kind != BasicBlockKind.Exit || exit.Operations.Length != 0 || exit.BranchValue is not null)
            return false;

        return Destination(entry.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == firstTest &&
            Destination(firstTest.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == firstTrueBlock &&
            Destination(firstTest.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) == firstFalseBlock &&
            Destination(firstTrueBlock.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == secondTest &&
            Destination(firstFalseBlock.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == secondTest &&
            Destination(secondTest.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == secondTrueBlock &&
            Destination(secondTest.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) == secondFalseBlock &&
            Destination(secondTrueBlock.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == result &&
            Destination(secondFalseBlock.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == result &&
            Destination(result.FallThroughSuccessor, ControlFlowBranchSemantics.Return) == exit;
    }

    private static bool IsAssignedLocalConditionalUpdate(IOperation? body, ITypeSymbol returnType)
    {
        if (body is not IBlockOperation { Operations.Length: 3 } block ||
            block.Operations[0] is not IVariableDeclarationGroupOperation declarations ||
            declarations.Declarations.Length != 1 || declarations.Declarations[0].Declarators.Length != 1 ||
            declarations.Declarations[0].Declarators[0] is not { Initializer.Value: { } initializer } declarator ||
            block.Operations[1] is not IConditionalOperation conditional ||
            !RoslynScalarOperationFacts.IsConditionalSelector(conditional.Condition) ||
            !RoslynScalarOperationFacts.TryGetAssignedLocalConditionalUpdate(conditional,
                out ILocalSymbol? target, out IReadOnlyList<ISimpleAssignmentOperation>? assignments) ||
            !SymbolEqualityComparer.Default.Equals(declarator.Symbol, target) ||
            !SymbolEqualityComparer.Default.Equals(target!.Type, returnType) ||
            !SymbolEqualityComparer.Default.Equals(initializer.Type, returnType) ||
            assignments!.Any(assignment =>
                !SymbolEqualityComparer.Default.Equals(assignment.Value.Type, returnType)) ||
            block.Operations[2] is not IReturnOperation { ReturnedValue: ILocalReferenceOperation returned } ||
            !SymbolEqualityComparer.Default.Equals(returned.Local, target) ||
            !SymbolEqualityComparer.Default.Equals(returned.Type, returnType))
            return false;
        return true;
    }

    private static bool IsSingleAssignedLocalConditionalUpdate(IReadOnlyList<BasicBlock> blocks, IOperation? body)
    {
        if (body is not IBlockOperation { Operations.Length: 3 } sourceBlock ||
            sourceBlock.Operations[0] is not IVariableDeclarationGroupOperation declarations ||
            declarations.Declarations.Length != 1 || declarations.Declarations[0].Declarators.Length != 1 ||
            declarations.Declarations[0].Declarators[0] is not { Initializer.Value: { } initializer } declarator ||
            sourceBlock.Operations[1] is not IConditionalOperation conditional ||
            !RoslynScalarOperationFacts.TryGetAssignedLocalConditionalUpdate(conditional,
                out ILocalSymbol? target, out IReadOnlyList<ISimpleAssignmentOperation>? assignments) ||
            sourceBlock.Operations[2] is not IReturnOperation { ReturnedValue: ILocalReferenceOperation returned } ||
            !SymbolEqualityComparer.Default.Equals(declarator.Symbol, target) ||
            !SymbolEqualityComparer.Default.Equals(returned.Local, target) ||
            assignments is null ||
            blocks.Count != 5 || blocks.Any(block => !block.IsReachable))
            return false;

        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation? left, IOperation? right) => left is not null && right is not null &&
            left.Syntax.SyntaxTree == right.Syntax.SyntaxTree && left.Syntax.Span == right.Syntax.Span;

        BasicBlock entry = blocks[0], test = blocks[1], update = blocks[2], result = blocks[3], exit = blocks[4];
        ISimpleAssignmentOperation?[] updateOperations = update.Operations.Select(operation => operation switch
        {
            IExpressionStatementOperation { Operation: ISimpleAssignmentOperation simple } => simple,
            ISimpleAssignmentOperation simple => simple,
            _ => null
        }).ToArray();
        if (entry.Kind != BasicBlockKind.Entry || entry.Operations.Length != 0 || entry.BranchValue is not null ||
            test.Kind != BasicBlockKind.Block || test.Operations.Length != 1 ||
            test.ConditionKind != ControlFlowConditionKind.WhenFalse || test.BranchValue is not { } condition ||
            !SameSyntax(condition, conditional.Condition) ||
            test.Operations[0] is not ISimpleAssignmentOperation { Target: ILocalReferenceOperation initTarget,
                Value: { } initValue } || !SymbolEqualityComparer.Default.Equals(initTarget.Local, target) ||
            !SameSyntax(initValue, initializer) || update.Kind != BasicBlockKind.Block ||
            updateOperations.Length != assignments.Count || update.BranchValue is not null ||
            updateOperations.Where((operation, index) => operation is null ||
                !SameSyntax(operation, assignments[index]) ||
                operation.Target is not ILocalReferenceOperation assignedTarget ||
                !SymbolEqualityComparer.Default.Equals(assignedTarget.Local, target)).Any() ||
            result.Kind != BasicBlockKind.Block ||
            result.Operations.Length != 0 || !SameSyntax(result.BranchValue, returned) ||
            exit.Kind != BasicBlockKind.Exit || exit.Operations.Length != 0 || exit.BranchValue is not null)
            return false;

        return Destination(entry.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == test &&
            Destination(test.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == update &&
            Destination(test.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) == result &&
            Destination(update.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == result &&
            Destination(result.FallThroughSuccessor, ControlFlowBranchSemantics.Return) == exit;
    }

    private static bool IsSingleConditionalDiamond(IReadOnlyList<BasicBlock> blocks, IConditionalOperation conditional)
    {
        if (blocks.Count != 6 || blocks.Any(b => !b.IsReachable) || conditional.WhenFalse is null ||
            !RoslynScalarOperationFacts.IsConditionalSelector(conditional.Condition))
            return false;

        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool IsFlowCaptureFor(BasicBlock block, IOperation value) =>
            block.Operations.Length == 1 && block.Operations[0] is IFlowCaptureOperation capture &&
            capture.Value.Syntax.SyntaxTree == value.Syntax.SyntaxTree && capture.Value.Syntax.Span == value.Syntax.Span &&
            block.BranchValue is null && block.ConditionalSuccessor is null;

        BasicBlock entry = blocks[0], test = blocks[1], whenTrue = blocks[2], whenFalse = blocks[3],
            merge = blocks[4], exit = blocks[5];
        if (entry.Kind != BasicBlockKind.Entry || entry.Operations.Length != 0 || entry.BranchValue is not null ||
            Destination(entry.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != test ||
            test.Kind != BasicBlockKind.Block || test.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            test.BranchValue?.Syntax.SyntaxTree != conditional.Condition.Syntax.SyntaxTree ||
            test.BranchValue.Syntax.Span != conditional.Condition.Syntax.Span || test.Operations.Length != 0 ||
            Destination(test.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != whenTrue ||
            Destination(test.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != whenFalse ||
            !IsFlowCaptureFor(whenTrue, conditional.WhenTrue) || !IsFlowCaptureFor(whenFalse, conditional.WhenFalse) ||
            Destination(whenTrue.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != merge ||
            Destination(whenFalse.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != merge ||
            merge.Kind != BasicBlockKind.Block || merge.Operations.Length != 0 ||
            merge.BranchValue is not IFlowCaptureReferenceOperation result || merge.ConditionalSuccessor is not null ||
            Destination(merge.FallThroughSuccessor, ControlFlowBranchSemantics.Return) != exit ||
            exit.Kind != BasicBlockKind.Exit || exit.Operations.Length != 0 || exit.BranchValue is not null)
            return false;

        object trueCapture = ((IFlowCaptureOperation)whenTrue.Operations[0]).Id;
        object falseCapture = ((IFlowCaptureOperation)whenFalse.Operations[0]).Id;
        return Equals(trueCapture, falseCapture) &&
            Equals(result.Id, trueCapture);
    }

    private static bool IsPrunedConstantShortCircuitCfg(IReadOnlyList<BasicBlock> blocks,
        IBinaryOperation expression)
    {
        if (blocks.Count != 6 || expression.Type?.SpecialType != SpecialType.System_Boolean ||
            !RoslynScalarOperationFacts.TryGetPrunedConstantShortCircuit(expression,
                out IBinaryOperation admitted, out bool result) || !ReferenceEquals(admitted, expression))
            return false;

        static BasicBlock? To(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation left, IOperation right) =>
            left.Syntax.SyntaxTree == right.Syntax.SyntaxTree && left.Syntax.Span == right.Syntax.Span;
        static bool Inside(IOperation operation, IOperation parent) =>
            operation.Syntax.SyntaxTree == parent.Syntax.SyntaxTree &&
            parent.Syntax.Span.Contains(operation.Syntax.Span);

        BasicBlock entry = blocks[0], test = blocks[1], deadRhs = blocks[2], liveConstant = blocks[3],
            resultBlock = blocks[4], exit = blocks[5];
        bool isAnd = expression.OperatorKind == BinaryOperatorKind.ConditionalAnd;
        if (entry.Kind != BasicBlockKind.Entry || !entry.IsReachable || entry.Operations.Length != 0 ||
            entry.BranchValue is not null || To(entry.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != test ||
            test.Kind != BasicBlockKind.Block || !test.IsReachable || test.Operations.Length != 0 ||
            test.ConditionKind != (isAnd ? ControlFlowConditionKind.WhenFalse : ControlFlowConditionKind.WhenTrue) ||
            test.BranchValue is not { } condition || !SameSyntax(condition, expression.LeftOperand) ||
            To(test.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != deadRhs ||
            To(test.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != liveConstant ||
            deadRhs.Kind != BasicBlockKind.Block || deadRhs.IsReachable || deadRhs.BranchValue is not null ||
            deadRhs.Operations.Length == 0 || deadRhs.Operations.Any(operation => !Inside(operation, expression.RightOperand)) ||
            deadRhs.ConditionalSuccessor is not null ||
            To(deadRhs.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != resultBlock ||
            liveConstant.Kind != BasicBlockKind.Block || !liveConstant.IsReachable ||
            liveConstant.Operations.Length != 1 ||
            liveConstant.Operations[0] is not IFlowCaptureOperation { Value: { } captured } ||
            !SameSyntax(captured, expression.LeftOperand) || liveConstant.BranchValue is not null ||
            liveConstant.ConditionalSuccessor is not null ||
            To(liveConstant.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != resultBlock ||
            resultBlock.Kind != BasicBlockKind.Block || !resultBlock.IsReachable || resultBlock.Operations.Length != 0 ||
            resultBlock.BranchValue is not IFlowCaptureReferenceOperation resultReference ||
            !SameSyntax(resultReference, expression) || resultBlock.ConditionalSuccessor is not null ||
            To(resultBlock.FallThroughSuccessor, ControlFlowBranchSemantics.Return) != exit ||
            exit.Kind != BasicBlockKind.Exit || !exit.IsReachable || exit.Operations.Length != 0 ||
            exit.BranchValue is not null || blocks.Any(block => !block.IsReachable && block != deadRhs) ||
            blocks.Any(block => block.IsReachable && block.Kind == BasicBlockKind.Block &&
                block != test && block != liveConstant && block != resultBlock) ||
            result != !isAnd)
            return false;
        return true;
    }

    private static bool IsBoundedIntegralConstantSwitchStatementTree(IReadOnlyList<BasicBlock> blocks,
        ISwitchOperation switchStatement, int constantCaseCount)
    {
        int returnCount = constantCaseCount + 1;
        if (constantCaseCount is < 1 or > 4 || blocks.Count != 2 * constantCaseCount + 3 ||
            blocks.Any(block => !block.IsReachable))
            return false;

        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation left, IOperation right) =>
            left.Syntax.SyntaxTree == right.Syntax.SyntaxTree && left.Syntax.Span == right.Syntax.Span;

        BasicBlock entry = blocks[0], exit = blocks[^1];
        if (entry.Kind != BasicBlockKind.Entry || entry.Operations.Length != 0 || entry.BranchValue is not null ||
            Destination(entry.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != blocks[1] ||
            entry.ConditionalSuccessor is not null || exit.Kind != BasicBlockKind.Exit ||
            exit.Operations.Length != 0 || exit.BranchValue is not null ||
            exit.FallThroughSuccessor is not null || exit.ConditionalSuccessor is not null)
            return false;

        if (blocks[1] is not { Kind: BasicBlockKind.Block, ConditionKind: ControlFlowConditionKind.WhenFalse,
                Operations.Length: 1, Operations: [IFlowCaptureOperation selectorCapture], BranchValue: { } firstTest } ||
            !SameSyntax(selectorCapture.Value, switchStatement.Value) ||
            firstTest is not IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals, IsLifted: false,
                OperatorMethod: null, Type.SpecialType: SpecialType.System_Boolean,
                LeftOperand: IFlowCaptureReferenceOperation selectorReference } ||
            !Equals(selectorCapture.Id, selectorReference.Id))
            return false;

        for (int i = 0; i < constantCaseCount; i++)
        {
            BasicBlock test = blocks[1 + 2 * i];
            BasicBlock arm = blocks[2 + 2 * i];
            ISingleValueCaseClauseOperation clause = (ISingleValueCaseClauseOperation)switchStatement.Cases[i].Clauses[0];
            IReturnOperation returnOperation = (IReturnOperation)switchStatement.Cases[i].Body[0];
            if (test.Kind != BasicBlockKind.Block || test.ConditionKind != ControlFlowConditionKind.WhenFalse ||
                (i != 0 && test.Operations.Length != 0) ||
                (i == 0 && (test.Operations.Length != 1 || !ReferenceEquals(test.Operations[0], selectorCapture))) ||
                test.BranchValue is not IBinaryOperation
                {
                    OperatorKind: BinaryOperatorKind.Equals,
                    IsLifted: false,
                    OperatorMethod: null,
                    Type.SpecialType: SpecialType.System_Boolean,
                    LeftOperand: IFlowCaptureReferenceOperation left,
                    RightOperand: { } right
                } || !Equals(selectorCapture.Id, left.Id) ||
                !SymbolEqualityComparer.Default.Equals(right.Type, switchStatement.Value.Type) ||
                !right.ConstantValue.HasValue || !Equals(right.ConstantValue.Value, clause.Value.ConstantValue.Value) ||
                !SameSyntax(right, clause.Value) ||
                Destination(test.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != arm ||
                Destination(test.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != blocks[3 + 2 * i] ||
                arm.Kind != BasicBlockKind.Block || arm.ConditionKind != ControlFlowConditionKind.None ||
                arm.Operations.Length != 0 || arm.BranchValue is not { } returnValue ||
                !SameSyntax(returnValue, returnOperation.ReturnedValue!) ||
                Destination(arm.FallThroughSuccessor, ControlFlowBranchSemantics.Return) != exit ||
                arm.ConditionalSuccessor is not null)
                return false;
        }

        BasicBlock defaultArm = blocks[1 + 2 * constantCaseCount];
        IReturnOperation defaultReturn = (IReturnOperation)switchStatement.Cases[^1].Body[0];
        return defaultArm.Kind == BasicBlockKind.Block &&
            defaultArm.ConditionKind == ControlFlowConditionKind.None && defaultArm.Operations.Length == 0 &&
            defaultArm.BranchValue is { } defaultValue && SameSyntax(defaultValue, defaultReturn.ReturnedValue!) &&
            Destination(defaultArm.FallThroughSuccessor, ControlFlowBranchSemantics.Return) == exit &&
            defaultArm.ConditionalSuccessor is null &&
            blocks.Select((block, ordinal) => block.Ordinal == ordinal).All(matches => matches) &&
            returnCount == switchStatement.Cases.Length;
    }

    private static bool IsAssignedLocalSwitchMergeCfg(IReadOnlyList<BasicBlock> blocks,
        ISwitchOperation switchStatement, ILocalSymbol target,
        IReadOnlyList<ISimpleAssignmentOperation> assignments, IOperation returned)
    {
        int constantCount = switchStatement.Cases.Length - 1;
        if (constantCount is < 1 or > 4 || assignments.Count != constantCount + 1 ||
            blocks.Count != 2 * constantCount + 4 || blocks.Any(block => !block.IsReachable))
            return false;

        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation? left, IOperation? right) => left is not null && right is not null &&
            left.Syntax.SyntaxTree == right.Syntax.SyntaxTree && left.Syntax.Span == right.Syntax.Span;
        static ISimpleAssignmentOperation? AssignmentOperation(IOperation operation) => operation switch
        {
            IExpressionStatementOperation { Operation: ISimpleAssignmentOperation assignment } => assignment,
            ISimpleAssignmentOperation assignment => assignment,
            _ => null
        };

        BasicBlock entry = blocks[0], merge = blocks[^2], exit = blocks[^1];
        if (entry.Kind != BasicBlockKind.Entry || entry.Operations.Length != 0 || entry.BranchValue is not null ||
            entry.ConditionalSuccessor is not null ||
            Destination(entry.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != blocks[1] ||
            exit.Kind != BasicBlockKind.Exit || exit.Operations.Length != 0 || exit.BranchValue is not null ||
            exit.FallThroughSuccessor is not null || exit.ConditionalSuccessor is not null ||
            merge.Kind != BasicBlockKind.Block || merge.Operations.Length != 0 ||
            !SameSyntax(merge.BranchValue, returned) || merge.ConditionalSuccessor is not null ||
            Destination(merge.FallThroughSuccessor, ControlFlowBranchSemantics.Return) != exit)
            return false;

        IFlowCaptureOperation? selectorCapture = null;
        for (int i = 0; i < constantCount; i++)
        {
            BasicBlock test = blocks[1 + 2 * i];
            BasicBlock arm = blocks[2 + 2 * i];
            ISingleValueCaseClauseOperation clause =
                (ISingleValueCaseClauseOperation)switchStatement.Cases[i].Clauses[0];
            ISimpleAssignmentOperation expectedAssignment = assignments[i];
            if (test.Kind != BasicBlockKind.Block || test.ConditionKind != ControlFlowConditionKind.WhenFalse ||
                test.Operations.Length != (i == 0 ? 1 : 0) ||
                (i == 0 && test.Operations[0] is not IFlowCaptureOperation) ||
                test.BranchValue is not IBinaryOperation
                {
                    OperatorKind: BinaryOperatorKind.Equals, IsLifted: false, OperatorMethod: null,
                    Type.SpecialType: SpecialType.System_Boolean,
                    LeftOperand: IFlowCaptureReferenceOperation left, RightOperand: { } right
                } || right.ConstantValue.HasValue != true ||
                !SymbolEqualityComparer.Default.Equals(right.Type, switchStatement.Value.Type) ||
                !Equals(right.ConstantValue.Value, clause.Value.ConstantValue.Value) ||
                !SameSyntax(right, clause.Value) || arm.Kind != BasicBlockKind.Block ||
                arm.ConditionKind != ControlFlowConditionKind.None || arm.Operations.Length != 1 ||
                arm.BranchValue is not null || arm.ConditionalSuccessor is not null ||
                !SameSyntax(AssignmentOperation(arm.Operations[0]), expectedAssignment) ||
                AssignmentOperation(arm.Operations[0])?.Target is not ILocalReferenceOperation localTarget ||
                !SymbolEqualityComparer.Default.Equals(localTarget.Local, target) ||
                Destination(arm.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != merge ||
                test.ConditionalSuccessor?.Semantics != ControlFlowBranchSemantics.Regular ||
                test.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Regular)
                return false;

            if (i == 0)
            {
                selectorCapture = test.Operations[0] as IFlowCaptureOperation;
                if (selectorCapture is null || !SameSyntax(selectorCapture.Value, switchStatement.Value) ||
                    !Equals(selectorCapture.Id, left.Id)) return false;
            }
            else if (!Equals(selectorCapture?.Id, left.Id)) return false;

            BasicBlock next = blocks[3 + 2 * i];
            if (Destination(test.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != arm ||
                Destination(test.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != next)
                return false;
        }

        int defaultIndex = 1 + 2 * constantCount;
        BasicBlock defaultArm = blocks[defaultIndex];
        ISimpleAssignmentOperation defaultAssignment = assignments[^1];
        if (defaultArm.Kind != BasicBlockKind.Block || defaultArm.ConditionKind != ControlFlowConditionKind.None ||
            defaultArm.Operations.Length != 1 || defaultArm.BranchValue is not null ||
            defaultArm.ConditionalSuccessor is not null ||
            !SameSyntax(AssignmentOperation(defaultArm.Operations[0]), defaultAssignment) ||
            AssignmentOperation(defaultArm.Operations[0])?.Target is not ILocalReferenceOperation defaultTarget ||
            !SymbolEqualityComparer.Default.Equals(defaultTarget.Local, target) ||
            Destination(defaultArm.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != merge)
            return false;

        BasicBlock lastTest = blocks[1 + 2 * (constantCount - 1)];
        return Destination(lastTest.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) == defaultArm &&
            blocks.Select((block, ordinal) => block.Ordinal == ordinal).All(matchesOrdinal => matchesOrdinal);
    }

    private static bool IsBoundedIntegralConstantSwitchTree(IReadOnlyList<BasicBlock> blocks,
        ISwitchExpressionOperation switchExpression)
    {
        int constantCount = RoslynScalarOperationFacts.IntegralConstantArmCount(switchExpression);
        int expectedBlocks = constantCount * 2 + 6;
        if (blocks.Count != expectedBlocks || blocks.Any(b => !b.IsReachable) ||
            !RoslynScalarOperationFacts.TryGetBoundedIntegralConstantSwitch(switchExpression,
                switchExpression.Type!, out _))
            return false;
        if (constantCount == 2)
            return IsTwoConstantSwitchTree(blocks, switchExpression);
        if (constantCount == 3)
            return IsThreeConstantSwitchTree(blocks, switchExpression);
        if (constantCount == 4)
            return IsFourConstantSwitchTree(blocks, switchExpression);

        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation left, IOperation right) =>
            left.Syntax.SyntaxTree == right.Syntax.SyntaxTree && left.Syntax.Span == right.Syntax.Span;
        static bool IsFlowCaptureFor(BasicBlock block, IOperation value) =>
            block.Operations.Length == 1 && block.Operations[0] is IFlowCaptureOperation capture &&
            SameSyntax(capture.Value, value) && block.BranchValue is null && block.ConditionalSuccessor is null;

        BasicBlock entry = blocks[0], constantTest = blocks[1], constantArm = blocks[2],
            discardTest = blocks[3], discardArm = blocks[4], throwArm = blocks[5], merge = blocks[6], exit = blocks[7];
        if (entry.Kind != BasicBlockKind.Entry || entry.Operations.Length != 0 || entry.BranchValue is not null ||
            Destination(entry.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != constantTest ||
            constantTest.Kind != BasicBlockKind.Block || !constantTest.IsReachable ||
            constantTest.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            constantTest.Operations.Length != 1 || constantTest.Operations[0] is not IFlowCaptureOperation selectorCapture ||
            !SameSyntax(selectorCapture.Value, switchExpression.Value) ||
            constantTest.BranchValue is not IIsPatternOperation constantIsPattern ||
            constantIsPattern.Value is not IFlowCaptureReferenceOperation constantSelector ||
            !Equals(selectorCapture.Id, constantSelector.Id) ||
            !SameSyntax(constantIsPattern, switchExpression.Arms[0]) ||
            constantIsPattern.Pattern is not IConstantPatternOperation { Value.ConstantValue.HasValue: true } pattern ||
            !SameSyntax(pattern.Value, ((IConstantPatternOperation)switchExpression.Arms[0].Pattern).Value) ||
            Destination(constantTest.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != constantArm ||
            Destination(constantTest.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != discardTest ||
            !IsFlowCaptureFor(constantArm, switchExpression.Arms[0].Value) ||
            Destination(constantArm.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != merge ||
            discardTest.Kind != BasicBlockKind.Block || !discardTest.IsReachable ||
            discardTest.ConditionKind != ControlFlowConditionKind.WhenFalse || discardTest.Operations.Length != 0 ||
            discardTest.BranchValue is not IIsPatternOperation discardIsPattern ||
            discardIsPattern.Value is not IFlowCaptureReferenceOperation discardSelector ||
            !Equals(selectorCapture.Id, discardSelector.Id) ||
            !SameSyntax(discardIsPattern, switchExpression.Arms[1]) ||
            discardIsPattern.Pattern is not IDiscardPatternOperation ||
            Destination(discardTest.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != discardArm ||
            Destination(discardTest.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != throwArm ||
            !IsFlowCaptureFor(discardArm, switchExpression.Arms[1].Value) ||
            Destination(discardArm.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != merge ||
            throwArm.Kind != BasicBlockKind.Block || !throwArm.IsReachable || throwArm.Operations.Length != 0 ||
            throwArm.ConditionalSuccessor is not null ||
            throwArm.BranchValue is not IObjectCreationOperation exceptionCreation ||
            exceptionCreation.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) !=
                "System.Runtime.CompilerServices.SwitchExpressionException" ||
            !SameSyntax(exceptionCreation, switchExpression) ||
            throwArm.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Throw ||
            throwArm.FallThroughSuccessor.Destination is not null ||
            merge.Kind != BasicBlockKind.Block || merge.Operations.Length != 0 ||
            merge.BranchValue is not IFlowCaptureReferenceOperation result || merge.ConditionalSuccessor is not null ||
            Destination(merge.FallThroughSuccessor, ControlFlowBranchSemantics.Return) != exit ||
            exit.Kind != BasicBlockKind.Exit || exit.Operations.Length != 0 || exit.BranchValue is not null)
            return false;

        object constantCapture = ((IFlowCaptureOperation)constantArm.Operations[0]).Id;
        object discardCapture = ((IFlowCaptureOperation)discardArm.Operations[0]).Id;
        return Equals(constantCapture, discardCapture) && Equals(result.Id, constantCapture) &&
            switchExpression.Arms[1].Pattern is IDiscardPatternOperation;
    }

    private static bool IsTwoConstantSwitchTree(IReadOnlyList<BasicBlock> blocks,
        ISwitchExpressionOperation switchExpression)
    {
        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation left, IOperation right) =>
            left.Syntax.SyntaxTree == right.Syntax.SyntaxTree && left.Syntax.Span == right.Syntax.Span;
        static bool IsFlowCaptureFor(BasicBlock block, IOperation value) =>
            block.Operations.Length == 1 && block.Operations[0] is IFlowCaptureOperation capture &&
            SameSyntax(capture.Value, value) && block.BranchValue is null && block.ConditionalSuccessor is null;

        if (blocks.Count != 10) return false;
        BasicBlock entry = blocks[0], test1 = blocks[1], arm1 = blocks[2], test2 = blocks[3], arm2 = blocks[4],
            discardTest = blocks[5], discardArm = blocks[6], throwArm = blocks[7], merge = blocks[8], exit = blocks[9];
        if (entry.Kind != BasicBlockKind.Entry || entry.Operations.Length != 0 || entry.BranchValue is not null ||
            Destination(entry.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != test1 ||
            test1.Kind != BasicBlockKind.Block || test1.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            test1.Operations.Length != 1 || test1.Operations[0] is not IFlowCaptureOperation selectorCapture ||
            !SameSyntax(selectorCapture.Value, switchExpression.Value) ||
            test1.BranchValue is not IIsPatternOperation firstPattern ||
            firstPattern.Value is not IFlowCaptureReferenceOperation firstSelector ||
            !Equals(selectorCapture.Id, firstSelector.Id) || !SameSyntax(firstPattern, switchExpression.Arms[0]) ||
            firstPattern.Pattern is not IConstantPatternOperation { Value.ConstantValue.HasValue: true } firstConstant ||
            !SameSyntax(firstConstant.Value, ((IConstantPatternOperation)switchExpression.Arms[0].Pattern).Value) ||
            Destination(test1.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != arm1 ||
            Destination(test1.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != test2 ||
            !IsFlowCaptureFor(arm1, switchExpression.Arms[0].Value) ||
            Destination(arm1.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != merge ||
            test2.Kind != BasicBlockKind.Block || test2.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            test2.Operations.Length != 0 ||
            test2.BranchValue is not IIsPatternOperation secondPattern ||
            secondPattern.Value is not IFlowCaptureReferenceOperation secondSelector ||
            !Equals(selectorCapture.Id, secondSelector.Id) || !SameSyntax(secondPattern, switchExpression.Arms[1]) ||
            secondPattern.Pattern is not IConstantPatternOperation { Value.ConstantValue.HasValue: true } secondConstant ||
            !SameSyntax(secondConstant.Value, ((IConstantPatternOperation)switchExpression.Arms[1].Pattern).Value) ||
            Destination(test2.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != arm2 ||
            Destination(test2.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != discardTest ||
            !IsFlowCaptureFor(arm2, switchExpression.Arms[1].Value) ||
            Destination(arm2.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != merge ||
            discardTest.Kind != BasicBlockKind.Block || discardTest.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            discardTest.Operations.Length != 0 || discardTest.BranchValue is not IIsPatternOperation discardPattern ||
            discardPattern.Value is not IFlowCaptureReferenceOperation discardSelector ||
            !Equals(selectorCapture.Id, discardSelector.Id) || !SameSyntax(discardPattern, switchExpression.Arms[2]) ||
            discardPattern.Pattern is not IDiscardPatternOperation ||
            Destination(discardTest.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != discardArm ||
            Destination(discardTest.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != throwArm ||
            !IsFlowCaptureFor(discardArm, switchExpression.Arms[2].Value) ||
            Destination(discardArm.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != merge ||
            throwArm.Kind != BasicBlockKind.Block || throwArm.Operations.Length != 0 || throwArm.ConditionalSuccessor is not null ||
            throwArm.BranchValue is not IObjectCreationOperation exceptionCreation ||
            exceptionCreation.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) !=
                "System.Runtime.CompilerServices.SwitchExpressionException" ||
            !SameSyntax(exceptionCreation, switchExpression) ||
            throwArm.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Throw ||
            throwArm.FallThroughSuccessor.Destination is not null ||
            merge.Kind != BasicBlockKind.Block || merge.Operations.Length != 0 ||
            merge.BranchValue is not IFlowCaptureReferenceOperation result || merge.ConditionalSuccessor is not null ||
            Destination(merge.FallThroughSuccessor, ControlFlowBranchSemantics.Return) != exit ||
            exit.Kind != BasicBlockKind.Exit || exit.Operations.Length != 0 || exit.BranchValue is not null)
            return false;
        object id = ((IFlowCaptureOperation)arm1.Operations[0]).Id;
        return Equals(id, ((IFlowCaptureOperation)arm2.Operations[0]).Id) &&
            Equals(id, ((IFlowCaptureOperation)discardArm.Operations[0]).Id) && Equals(id, result.Id);
    }

    private static bool IsThreeConstantSwitchTree(IReadOnlyList<BasicBlock> blocks,
        ISwitchExpressionOperation switchExpression)
    {
        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation left, IOperation right) =>
            left.Syntax.SyntaxTree == right.Syntax.SyntaxTree && left.Syntax.Span == right.Syntax.Span;
        static bool IsFlowCaptureFor(BasicBlock block, IOperation value) =>
            block.Operations.Length == 1 && block.Operations[0] is IFlowCaptureOperation capture &&
            SameSyntax(capture.Value, value) && block.BranchValue is null && block.ConditionalSuccessor is null;

        if (blocks.Count != 12 || blocks.Any(block => !block.IsReachable)) return false;
        BasicBlock entry = blocks[0], test1 = blocks[1], arm1 = blocks[2], test2 = blocks[3], arm2 = blocks[4],
            test3 = blocks[5], arm3 = blocks[6], discardTest = blocks[7], discardArm = blocks[8],
            throwArm = blocks[9], merge = blocks[10], exit = blocks[11];
        if (entry.Kind != BasicBlockKind.Entry || entry.Operations.Length != 0 || entry.BranchValue is not null ||
            Destination(entry.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != test1 ||
            test1.Kind != BasicBlockKind.Block || test1.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            test1.Operations.Length != 1 || test1.Operations[0] is not IFlowCaptureOperation selectorCapture ||
            !SameSyntax(selectorCapture.Value, switchExpression.Value) ||
            test1.BranchValue is not IIsPatternOperation firstPattern ||
            firstPattern.Value is not IFlowCaptureReferenceOperation firstSelector ||
            !Equals(selectorCapture.Id, firstSelector.Id) || !SameSyntax(firstPattern, switchExpression.Arms[0]) ||
            firstPattern.Pattern is not IConstantPatternOperation { Value.ConstantValue.HasValue: true } firstConstant ||
            !SameSyntax(firstConstant.Value, ((IConstantPatternOperation)switchExpression.Arms[0].Pattern).Value) ||
            Destination(test1.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != arm1 ||
            Destination(test1.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != test2 ||
            !IsFlowCaptureFor(arm1, switchExpression.Arms[0].Value) ||
            Destination(arm1.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != merge ||
            test2.Kind != BasicBlockKind.Block || test2.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            test2.Operations.Length != 0 || test2.BranchValue is not IIsPatternOperation secondPattern ||
            secondPattern.Value is not IFlowCaptureReferenceOperation secondSelector ||
            !Equals(selectorCapture.Id, secondSelector.Id) || !SameSyntax(secondPattern, switchExpression.Arms[1]) ||
            secondPattern.Pattern is not IConstantPatternOperation { Value.ConstantValue.HasValue: true } secondConstant ||
            !SameSyntax(secondConstant.Value, ((IConstantPatternOperation)switchExpression.Arms[1].Pattern).Value) ||
            Destination(test2.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != arm2 ||
            Destination(test2.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != test3 ||
            !IsFlowCaptureFor(arm2, switchExpression.Arms[1].Value) ||
            Destination(arm2.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != merge ||
            test3.Kind != BasicBlockKind.Block || test3.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            test3.Operations.Length != 0 || test3.BranchValue is not IIsPatternOperation thirdPattern ||
            thirdPattern.Value is not IFlowCaptureReferenceOperation thirdSelector ||
            !Equals(selectorCapture.Id, thirdSelector.Id) || !SameSyntax(thirdPattern, switchExpression.Arms[2]) ||
            thirdPattern.Pattern is not IConstantPatternOperation { Value.ConstantValue.HasValue: true } thirdConstant ||
            !SameSyntax(thirdConstant.Value, ((IConstantPatternOperation)switchExpression.Arms[2].Pattern).Value) ||
            Destination(test3.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != arm3 ||
            Destination(test3.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != discardTest ||
            !IsFlowCaptureFor(arm3, switchExpression.Arms[2].Value) ||
            Destination(arm3.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != merge ||
            discardTest.Kind != BasicBlockKind.Block || discardTest.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            discardTest.Operations.Length != 0 || discardTest.BranchValue is not IIsPatternOperation discardPattern ||
            discardPattern.Value is not IFlowCaptureReferenceOperation discardSelector ||
            !Equals(selectorCapture.Id, discardSelector.Id) || !SameSyntax(discardPattern, switchExpression.Arms[3]) ||
            discardPattern.Pattern is not IDiscardPatternOperation ||
            Destination(discardTest.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != discardArm ||
            Destination(discardTest.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != throwArm ||
            !IsFlowCaptureFor(discardArm, switchExpression.Arms[3].Value) ||
            Destination(discardArm.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != merge ||
            throwArm.Kind != BasicBlockKind.Block || throwArm.Operations.Length != 0 ||
            throwArm.ConditionalSuccessor is not null || throwArm.BranchValue is not IObjectCreationOperation exceptionCreation ||
            exceptionCreation.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) !=
                "System.Runtime.CompilerServices.SwitchExpressionException" || !SameSyntax(exceptionCreation, switchExpression) ||
            throwArm.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Throw ||
            throwArm.FallThroughSuccessor.Destination is not null ||
            merge.Kind != BasicBlockKind.Block || merge.Operations.Length != 0 ||
            merge.BranchValue is not IFlowCaptureReferenceOperation result || merge.ConditionalSuccessor is not null ||
            Destination(merge.FallThroughSuccessor, ControlFlowBranchSemantics.Return) != exit ||
            exit.Kind != BasicBlockKind.Exit || exit.Operations.Length != 0 || exit.BranchValue is not null)
            return false;
        object id = ((IFlowCaptureOperation)arm1.Operations[0]).Id;
        return Equals(id, ((IFlowCaptureOperation)arm2.Operations[0]).Id) &&
            Equals(id, ((IFlowCaptureOperation)arm3.Operations[0]).Id) &&
            Equals(id, ((IFlowCaptureOperation)discardArm.Operations[0]).Id) && Equals(id, result.Id);
    }

    private static bool IsFourConstantSwitchTree(IReadOnlyList<BasicBlock> blocks,
        ISwitchExpressionOperation switchExpression)
    {
        const int constantCount = 4;
        if (blocks.Count != constantCount * 2 + 6 || blocks.Any(block => !block.IsReachable)) return false;

        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation left, IOperation right) =>
            left.Syntax.SyntaxTree == right.Syntax.SyntaxTree && left.Syntax.Span == right.Syntax.Span;
        static bool IsFlowCaptureFor(BasicBlock block, IOperation value) =>
            block.Operations.Length == 1 && block.Operations[0] is IFlowCaptureOperation capture &&
            SameSyntax(capture.Value, value) && block.BranchValue is null && block.ConditionalSuccessor is null;

        if (blocks[0].Kind != BasicBlockKind.Entry || blocks[0].Operations.Length != 0 ||
            blocks[0].BranchValue is not null || blocks[^1].Kind != BasicBlockKind.Exit ||
            blocks[^1].Operations.Length != 0 || blocks[^1].BranchValue is not null ||
            Destination(blocks[0].FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != blocks[1])
            return false;

        object? selectorCaptureId = null;
        object? resultCaptureId = null;
        for (int armIndex = 0; armIndex < constantCount; armIndex++)
        {
            int testIndex = armIndex == 0 ? 1 : armIndex * 2 + 1;
            int armBlockIndex = testIndex + 1;
            BasicBlock test = blocks[testIndex];
            BasicBlock arm = blocks[armBlockIndex];
            bool firstTest = armIndex == 0;
            if (test.Kind != BasicBlockKind.Block || test.ConditionKind != ControlFlowConditionKind.WhenFalse ||
                test.Operations.Length != (firstTest ? 1 : 0) ||
                (firstTest && test.Operations[0] is not IFlowCaptureOperation) ||
                test.BranchValue is not IIsPatternOperation pattern ||
                pattern.Value is not IFlowCaptureReferenceOperation selector ||
                !SameSyntax(pattern, switchExpression.Arms[armIndex]) ||
                pattern.Pattern is not IConstantPatternOperation { Value.ConstantValue.HasValue: true } constant ||
                !SameSyntax(constant.Value, ((IConstantPatternOperation)switchExpression.Arms[armIndex].Pattern).Value))
                return false;

            if (firstTest)
            {
                IFlowCaptureOperation capture = (IFlowCaptureOperation)test.Operations[0];
                if (!SameSyntax(capture.Value, switchExpression.Value) || !Equals(capture.Id, selector.Id)) return false;
                selectorCaptureId = capture.Id;
            }
            else if (!Equals(selectorCaptureId, selector.Id)) return false;

            BasicBlock nextTest = blocks[testIndex + 2];
            if (Destination(test.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != arm ||
                Destination(test.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != nextTest ||
                !IsFlowCaptureFor(arm, switchExpression.Arms[armIndex].Value) ||
                Destination(arm.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != blocks[^2])
                return false;
            object armCaptureId = ((IFlowCaptureOperation)arm.Operations[0]).Id;
            if (resultCaptureId is null) resultCaptureId = armCaptureId;
            else if (!Equals(resultCaptureId, armCaptureId)) return false;
        }

        int discardTestIndex = constantCount * 2 + 1;
        BasicBlock discardTest = blocks[discardTestIndex];
        BasicBlock discardArm = blocks[discardTestIndex + 1];
        BasicBlock throwArm = blocks[discardTestIndex + 2];
        BasicBlock merge = blocks[discardTestIndex + 3];
        if (discardTest.Kind != BasicBlockKind.Block ||
            discardTest.ConditionKind != ControlFlowConditionKind.WhenFalse || discardTest.Operations.Length != 0 ||
            discardTest.BranchValue is not IIsPatternOperation discardPattern ||
            discardPattern.Value is not IFlowCaptureReferenceOperation discardSelector ||
            !Equals(selectorCaptureId, discardSelector.Id) ||
            !SameSyntax(discardPattern, switchExpression.Arms[constantCount]) ||
            discardPattern.Pattern is not IDiscardPatternOperation ||
            Destination(discardTest.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != discardArm ||
            Destination(discardTest.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != throwArm ||
            !IsFlowCaptureFor(discardArm, switchExpression.Arms[constantCount].Value) ||
            Destination(discardArm.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != merge ||
            throwArm.Kind != BasicBlockKind.Block || throwArm.Operations.Length != 0 ||
            throwArm.ConditionalSuccessor is not null || throwArm.BranchValue is not IObjectCreationOperation exceptionCreation ||
            exceptionCreation.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) !=
                "System.Runtime.CompilerServices.SwitchExpressionException" || !SameSyntax(exceptionCreation, switchExpression) ||
            throwArm.FallThroughSuccessor?.Semantics != ControlFlowBranchSemantics.Throw ||
            throwArm.FallThroughSuccessor.Destination is not null || merge.Kind != BasicBlockKind.Block ||
            merge.Operations.Length != 0 || merge.BranchValue is not IFlowCaptureReferenceOperation result ||
            merge.ConditionalSuccessor is not null ||
            Destination(merge.FallThroughSuccessor, ControlFlowBranchSemantics.Return) != blocks[^1])
            return false;

        object discardCaptureId = ((IFlowCaptureOperation)discardArm.Operations[0]).Id;
        return Equals(resultCaptureId, discardCaptureId) && Equals(resultCaptureId, result.Id);
    }

    private static bool IsSingleShortCircuitIfReturnTree(IReadOnlyList<BasicBlock> blocks,
        IConditionalOperation conditional, int conditionalCount, int returnCount)
    {
        if (conditionalCount != 1 || returnCount != 2 || conditional.WhenFalse is null ||
            !RoslynScalarOperationFacts.IsPureShortCircuitBoolean(conditional.Condition) ||
            !HasBoundedShortCircuitShape(conditional.Condition, 0, out int leafCount) ||
            leafCount is < 2 or > 3 || blocks.Count != leafCount + 4 || blocks.Any(b => !b.IsReachable))
            return false;

        IOperation? trueStatement = RoslynScalarOperationFacts.SingleIfBranchStatement(conditional.WhenTrue);
        IOperation? falseStatement = RoslynScalarOperationFacts.SingleIfBranchStatement(conditional.WhenFalse);
        if (trueStatement is not IReturnOperation { ReturnedValue: { } trueValue } ||
            falseStatement is not IReturnOperation { ReturnedValue: { } falseValue } ||
            !SymbolEqualityComparer.Default.Equals(trueValue.Type, falseValue.Type))
            return false;

        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation left, IOperation right) =>
            left.Syntax.SyntaxTree == right.Syntax.SyntaxTree && left.Syntax.Span == right.Syntax.Span;

        BasicBlock entry = blocks[0], exit = blocks[^1];
        if (entry.Kind != BasicBlockKind.Entry || entry.Operations.Length != 0 || entry.BranchValue is not null ||
            exit.Kind != BasicBlockKind.Exit || exit.Operations.Length != 0 || exit.BranchValue is not null)
            return false;
        BasicBlock? trueReturn = FindReturn(trueValue), falseReturn = FindReturn(falseValue);
        BasicBlock? firstTest = FindStart(conditional.Condition);
        if (trueReturn is null || falseReturn is null || trueReturn == falseReturn || firstTest is null ||
            Destination(entry.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != firstTest)
            return false;

        HashSet<BasicBlock> visited = [entry, exit, trueReturn, falseReturn];
        if (!MatchCondition(conditional.Condition, firstTest, trueReturn, falseReturn) ||
            visited.Count != blocks.Count || !blocks.All(visited.Contains))
            return false;
        return true;

        BasicBlock? FindReturn(IOperation value)
        {
            BasicBlock[] matches = blocks.Where(block => block.Kind == BasicBlockKind.Block &&
                block.Operations.Length == 0 && block.BranchValue is { } branchValue &&
                SameSyntax(branchValue, value) && block.ConditionalSuccessor is null &&
                Destination(block.FallThroughSuccessor, ControlFlowBranchSemantics.Return) == exit).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        BasicBlock? FindStart(IOperation operation)
        {
            while (operation is IParenthesizedOperation parenthesized) operation = parenthesized.Operand;
            if (operation is IUnaryOperation { OperatorKind: UnaryOperatorKind.Not,
                OperatorMethod: null, IsLifted: false, IsChecked: false, Operand: { } operand })
                return FindStart(operand);
            if (operation is IBinaryOperation binary && binary.OperatorMethod is null &&
                !binary.IsChecked && !binary.IsLifted && binary.OperatorKind is
                BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr)
                return FindStart(binary.LeftOperand);
            BasicBlock[] matches = blocks.Where(block => block.Kind == BasicBlockKind.Block &&
                block.ConditionKind is ControlFlowConditionKind.WhenFalse or ControlFlowConditionKind.WhenTrue &&
                block.Operations.Length == 0 &&
                block.BranchValue is { } branchValue && SameSyntax(branchValue, operation)).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        bool MatchCondition(IOperation operation, BasicBlock start, BasicBlock whenTrue, BasicBlock whenFalse)
        {
            while (operation is IParenthesizedOperation parenthesized) operation = parenthesized.Operand;
            if (operation is IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null,
                    IsLifted: false,
                    IsChecked: false, Operand: { } operand })
                return MatchCondition(operand, start, whenFalse, whenTrue);

            if (operation is IBinaryOperation binary && binary.OperatorMethod is null &&
                !binary.IsChecked && !binary.IsLifted &&
                binary.OperatorKind is BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr)
            {
                BasicBlock? rightStart = FindStart(binary.RightOperand);
                if (rightStart is null) return false;
                bool isAnd = binary.OperatorKind == BinaryOperatorKind.ConditionalAnd;
                return MatchCondition(binary.LeftOperand, start,
                        isAnd ? rightStart : whenTrue, isAnd ? whenFalse : rightStart) &&
                    MatchCondition(binary.RightOperand, rightStart, whenTrue, whenFalse);
            }

            BasicBlock? fallthrough = Destination(start.FallThroughSuccessor, ControlFlowBranchSemantics.Regular);
            BasicBlock? conditional = Destination(start.ConditionalSuccessor, ControlFlowBranchSemantics.Regular);
            BasicBlock? observedTrue = start.ConditionKind == ControlFlowConditionKind.WhenFalse
                ? fallthrough : start.ConditionKind == ControlFlowConditionKind.WhenTrue ? conditional : null;
            BasicBlock? observedFalse = start.ConditionKind == ControlFlowConditionKind.WhenFalse
                ? conditional : start.ConditionKind == ControlFlowConditionKind.WhenTrue ? fallthrough : null;
            return start.Kind == BasicBlockKind.Block && start.Operations.Length == 0 &&
                start.ConditionKind is ControlFlowConditionKind.WhenFalse or ControlFlowConditionKind.WhenTrue &&
                start.BranchValue is { } branchValue && SameSyntax(branchValue, operation) &&
                observedTrue == whenTrue && observedFalse == whenFalse && visited.Add(start);
        }

        static bool HasBoundedShortCircuitShape(IOperation operation, int depth, out int leaves)
        {
            leaves = 0;
            if (depth > 4) return false;
            while (operation is IParenthesizedOperation parenthesized) operation = parenthesized.Operand;
            if (operation is IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null,
                    IsChecked: false, IsLifted: false, Type.SpecialType: SpecialType.System_Boolean, Operand: { } operand })
                return HasBoundedShortCircuitShape(operand, depth + 1, out leaves);
            if (operation is IBinaryOperation binary && binary.OperatorMethod is null &&
                !binary.IsChecked && !binary.IsLifted &&
                binary.Type?.SpecialType == SpecialType.System_Boolean &&
                binary.OperatorKind is BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr)
            {
                bool leftValid = HasBoundedShortCircuitShape(binary.LeftOperand, depth + 1, out int leftLeaves);
                bool rightValid = HasBoundedShortCircuitShape(binary.RightOperand, depth + 1, out int rightLeaves);
                leaves = leftLeaves + rightLeaves;
                return leftValid && rightValid && leaves <= 3;
            }
            if (operation.Type?.SpecialType != SpecialType.System_Boolean) return false;
            leaves = 1;
            return operation is IParameterReferenceOperation or ILocalReferenceOperation or ILiteralOperation or
                IFieldReferenceOperation or IBinaryOperation { OperatorMethod: null, IsChecked: false, IsLifted: false,
                    OperatorKind: BinaryOperatorKind.Equals or
                    BinaryOperatorKind.NotEquals or BinaryOperatorKind.LessThan or
                    BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThan or
                    BinaryOperatorKind.GreaterThanOrEqual };
        }
    }

    private static bool IsSingleDirectIfReturnTree(IReadOnlyList<BasicBlock> blocks,
        IConditionalOperation conditional, int conditionalCount, int returnCount)
    {
        int expectedBlocks = 2 + conditionalCount + returnCount;
        if (conditionalCount is < 1 or > RoslynScalarOperationFacts.MaxDirectIfReturnConditionals ||
            returnCount != conditionalCount + 1 ||
            blocks.Count != expectedBlocks || blocks.Any(b => !b.IsReachable))
            return false;

        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation left, IOperation right) =>
            left.Syntax.SyntaxTree == right.Syntax.SyntaxTree && left.Syntax.Span == right.Syntax.Span;

        BasicBlock entry = blocks[0], exit = blocks[^1];
        if (entry.Kind != BasicBlockKind.Entry || entry.Operations.Length != 0 || entry.BranchValue is not null ||
            exit.Kind != BasicBlockKind.Exit || exit.Operations.Length != 0 || exit.BranchValue is not null)
            return false;
        BasicBlock? rootTest = FindTest(conditional);
        if (rootTest is null || Destination(entry.FallThroughSuccessor,
                ControlFlowBranchSemantics.Regular) != rootTest)
            return false;

        HashSet<BasicBlock> visited = [entry, exit];
        int observedTests = 0, observedReturns = 0;
        if (!VisitConditional(conditional, rootTest) ||
            observedTests != conditionalCount || observedReturns != returnCount)
            return false;
        return visited.Count == blocks.Count && blocks.All(visited.Contains);

        BasicBlock? FindTest(IConditionalOperation node)
        {
            BasicBlock[] matches = blocks.Where(block => block.Kind == BasicBlockKind.Block &&
                block.ConditionKind == ControlFlowConditionKind.WhenFalse &&
                block.BranchValue is { } value && SameSyntax(value, node.Condition)).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        bool VisitConditional(IConditionalOperation node, BasicBlock test)
        {
            if (node.Syntax is not IfStatementSyntax || node.WhenFalse is null ||
                !RoslynScalarOperationFacts.IsConditionalSelector(node.Condition) ||
                test.Kind != BasicBlockKind.Block || test.Operations.Length != 0 ||
                test.ConditionKind != ControlFlowConditionKind.WhenFalse ||
                test.BranchValue is not { } branchValue || !SameSyntax(branchValue, node.Condition) ||
                !visited.Add(test))
                return false;
            observedTests++;
            BasicBlock? trueTarget = Destination(test.FallThroughSuccessor,
                ControlFlowBranchSemantics.Regular);
            BasicBlock? falseTarget = Destination(test.ConditionalSuccessor,
                ControlFlowBranchSemantics.Regular);
            if (trueTarget is null || falseTarget is null) return false;
            return VisitBranch(node.WhenTrue, trueTarget) && VisitBranch(node.WhenFalse, falseTarget);
        }

        bool VisitBranch(IOperation operation, BasicBlock target)
        {
            IOperation? statement = RoslynScalarOperationFacts.SingleIfBranchStatement(operation);
            if (statement is IConditionalOperation nested)
            {
                BasicBlock? nestedTest = FindTest(nested);
                return nestedTest == target && VisitConditional(nested, target);
            }
            if (statement is not IReturnOperation { ReturnedValue: { } value } ||
                target.Kind != BasicBlockKind.Block || target.Operations.Length != 0 ||
                target.BranchValue is not { } returnValue || !SameSyntax(returnValue, value) ||
                target.ConditionalSuccessor is not null ||
                Destination(target.FallThroughSuccessor, ControlFlowBranchSemantics.Return) != exit ||
                !visited.Add(target))
                return false;
            observedReturns++;
            return true;
        }
    }

    private static bool IsSingleConstantDirectIfReturnTree(IReadOnlyList<BasicBlock> blocks,
        IConditionalOperation conditional, int conditionalCount, int returnCount,
        out int reachableReturnCount)
    {
        reachableReturnCount = 0;
        int expectedBlocks = 2 + conditionalCount + returnCount;
        if (conditionalCount is < 1 or > RoslynScalarOperationFacts.MaxDirectIfReturnConditionals ||
            returnCount != conditionalCount + 1 || blocks.Count != expectedBlocks)
            return false;

        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation left, IOperation right) =>
            left.Syntax.SyntaxTree == right.Syntax.SyntaxTree && left.Syntax.Span == right.Syntax.Span;
        static bool IsInside(IOperation operation, IOperation owner) =>
            operation.Syntax.SyntaxTree == owner.Syntax.SyntaxTree &&
            owner.Syntax.Span.Contains(operation.Syntax.Span);

        BasicBlock entry = blocks[0], exit = blocks[^1];
        if (entry.Kind != BasicBlockKind.Entry || !entry.IsReachable || entry.Operations.Length != 0 ||
            entry.BranchValue is not null || exit.Kind != BasicBlockKind.Exit || !exit.IsReachable ||
            exit.Operations.Length != 0 || exit.BranchValue is not null)
            return false;

        BasicBlock? rootTest = FindTest(conditional);
        if (rootTest is null || Destination(entry.FallThroughSuccessor,
                ControlFlowBranchSemantics.Regular) != rootTest)
            return false;

        HashSet<BasicBlock> visited = [entry, exit];
        int observedConditionals = 0, observedReturns = 0;
        int localReachableReturnCount = 0;
        bool observedReachableConstantPruning = false;
        if (!VisitConditional(conditional, rootTest, reachable: true) ||
            observedConditionals != conditionalCount || observedReturns != returnCount ||
            localReachableReturnCount < 1 || !observedReachableConstantPruning ||
            visited.Count != blocks.Count || blocks.Any(block => !visited.Contains(block)))
            return false;
        reachableReturnCount = localReachableReturnCount;
        return true;

        BasicBlock? FindTest(IConditionalOperation node)
        {
            BasicBlock[] matches = blocks.Where(block => block.Kind == BasicBlockKind.Block &&
                block.ConditionKind == ControlFlowConditionKind.WhenFalse &&
                block.BranchValue is { } value && SameSyntax(value, node.Condition)).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        bool VisitConditional(IConditionalOperation node, BasicBlock test, bool reachable)
        {
            if (node.Syntax is not IfStatementSyntax || node.WhenFalse is null ||
                (!reachable && node.Condition.ConstantValue is not
                    { HasValue: true, Value: bool }) ||
                !RoslynScalarOperationFacts.IsConditionalSelector(node.Condition) ||
                test.Kind != BasicBlockKind.Block || test.IsReachable != reachable ||
                test.Operations.Length != 0 || test.ConditionKind != ControlFlowConditionKind.WhenFalse ||
                test.BranchValue is not { } branchValue || !SameSyntax(branchValue, node.Condition) ||
                !visited.Add(test))
                return false;

            observedConditionals++;
            BasicBlock? trueTarget = Destination(test.FallThroughSuccessor,
                ControlFlowBranchSemantics.Regular);
            BasicBlock? falseTarget = Destination(test.ConditionalSuccessor,
                ControlFlowBranchSemantics.Regular);
            if (trueTarget is null || falseTarget is null)
                return false;

            bool trueReachable = reachable, falseReachable = reachable;
            if (reachable && node.Condition.ConstantValue is { HasValue: true, Value: bool constant })
            {
                observedReachableConstantPruning = true;
                trueReachable = constant;
                falseReachable = !constant;
            }
            return trueTarget.IsReachable == trueReachable && falseTarget.IsReachable == falseReachable &&
                VisitBranch(node.WhenTrue, trueTarget, trueReachable) &&
                VisitBranch(node.WhenFalse, falseTarget, falseReachable);
        }

        bool VisitBranch(IOperation operation, BasicBlock target, bool reachable)
        {
            IOperation? statement = RoslynScalarOperationFacts.SingleIfBranchStatement(operation);
            if (statement is IConditionalOperation nested)
            {
                BasicBlock? nestedTest = FindTest(nested);
                return nestedTest == target && VisitConditional(nested, target, reachable);
            }

            if (statement is not IReturnOperation { ReturnedValue: { } value } ||
                target.Kind != BasicBlockKind.Block || target.IsReachable != reachable ||
                target.ConditionalSuccessor is not null ||
                Destination(target.FallThroughSuccessor, ControlFlowBranchSemantics.Return) != exit ||
                !visited.Add(target))
                return false;

            if (reachable)
            {
                if (target.Operations.Length != 0 || target.BranchValue is not { } branchValue ||
                    !SameSyntax(branchValue, value))
                    return false;
                localReachableReturnCount++;
            }
            else if (!target.Operations.All(operation => IsInside(operation, value)) ||
                (target.BranchValue is { } branchValue && !IsInside(branchValue, value)))
                return false;

            observedReturns++;
            return true;
        }
    }

    private static bool IsSingleEarlyReturnGuardSequence(IReadOnlyList<BasicBlock> blocks,
        IReadOnlyList<(IConditionalOperation Guard, IOperation ReturnValue)> guards,
        IOperation fallthroughValue)
    {
        if (guards.Count is < 1 or > RoslynScalarOperationFacts.MaxEarlyReturnGuards ||
            blocks.Count != 2 * guards.Count + 3 ||
            blocks.Any(block => !block.IsReachable))
            return false;

        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation? left, IOperation? right)
        {
            if (left is null || right is null) return false;
            SyntaxNode leftSyntax = left.Syntax;
            SyntaxNode rightSyntax = right.Syntax;
            return leftSyntax?.SyntaxTree is { } leftTree && rightSyntax?.SyntaxTree is { } rightTree &&
                leftTree == rightTree && leftSyntax.Span == rightSyntax.Span;
        }
        BasicBlock entry = blocks[0], exit = blocks[^1];
        if (entry.Kind != BasicBlockKind.Entry || entry.Operations.Length != 0 ||
            entry.BranchValue is not null || exit.Kind != BasicBlockKind.Exit ||
            exit.Operations.Length != 0 || exit.BranchValue is not null)
            return false;

        HashSet<BasicBlock> visited = [entry, exit];
        BasicBlock? FindTest(IConditionalOperation guard)
        {
            BasicBlock[] matches = blocks.Where(block => block.Kind == BasicBlockKind.Block &&
                block.ConditionKind == ControlFlowConditionKind.WhenFalse &&
                block.BranchValue is { } value && SameSyntax(value, guard.Condition)).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }
        BasicBlock? FindReturn(IOperation value)
        {
            BasicBlock[] matches = blocks.Where(block => block.Kind == BasicBlockKind.Block &&
                block.BranchValue is { } branchValue && SameSyntax(branchValue, value) &&
                block.ConditionalSuccessor is null &&
                Destination(block.FallThroughSuccessor, ControlFlowBranchSemantics.Return) == exit).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        BasicBlock? firstTest = FindTest(guards[0].Guard);
        if (firstTest is null || Destination(entry.FallThroughSuccessor,
                ControlFlowBranchSemantics.Regular) != firstTest)
            return false;
        for (int i = 0; i < guards.Count; i++)
        {
            (IConditionalOperation guard, IOperation value) = guards[i];
            BasicBlock? test = FindTest(guard), trueReturn = FindReturn(value);
            BasicBlock? next = i + 1 == guards.Count
                ? FindReturn(fallthroughValue)
                : FindTest(guards[i + 1].Guard);
            if (guard.WhenFalse is not null || guard.Syntax is not IfStatementSyntax ||
                !RoslynScalarOperationFacts.IsConditionalSelector(guard.Condition) ||
                test is null || trueReturn is null || next is null || !visited.Add(test) ||
                test.Operations.Length != 0 || test.ConditionKind != ControlFlowConditionKind.WhenFalse ||
                test.BranchValue is not { } condition || !SameSyntax(condition, guard.Condition) ||
                Destination(test.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) != trueReturn ||
                Destination(test.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) != next ||
                trueReturn.Operations.Length != 0 || trueReturn.BranchValue is not { } trueValue ||
                !SameSyntax(trueValue, value) || !visited.Add(trueReturn))
                return false;
        }
        BasicBlock? finalReturn = FindReturn(fallthroughValue);
        if (finalReturn is null || finalReturn.Operations.Length != 0 ||
            finalReturn.BranchValue is not { } finalValue || !SameSyntax(finalValue, fallthroughValue) ||
            !visited.Add(finalReturn))
            return false;
        return visited.Count == blocks.Count && blocks.All(visited.Contains);
    }

    private static bool IsSingleBoundedScalarForLoop(IReadOnlyList<BasicBlock> blocks, IOperation body,
        ILocalSymbol accumulator, IOperation accumulatorInitializer, IForLoopOperation loop,
        ILocalSymbol induction, IIncrementOrDecrementOperation increment, ISimpleAssignmentOperation update)
    {
        if (body is not IBlockOperation { Operations.Length: 3 } sourceBlock ||
            sourceBlock.Operations[2] is not IReturnOperation { ReturnedValue: ILocalReferenceOperation returned } ||
            !SymbolEqualityComparer.Default.Equals(returned.Local, accumulator) ||
            blocks.Count != 7 || blocks.Any(block => !block.IsReachable) || loop.Before.Length != 1 ||
            loop.Before[0] is not IVariableDeclarationGroupOperation inductionDeclaration ||
            inductionDeclaration.Declarations.Length != 1 || inductionDeclaration.Declarations[0].Declarators.Length != 1 ||
            inductionDeclaration.Declarations[0].Declarators[0].Initializer is not { } inductionInitializer)
            return false;

        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation? left, IOperation? right)
        {
            if (left is null || right is null) return false;
            SyntaxNode leftSyntax = left.Syntax;
            SyntaxNode rightSyntax = right.Syntax;
            return leftSyntax?.SyntaxTree is { } leftTree && rightSyntax?.SyntaxTree is { } rightTree &&
                leftTree == rightTree && leftSyntax.Span == rightSyntax.Span;
        }
        static ISimpleAssignmentOperation? Assignment(IOperation operation) => operation switch
        {
            IExpressionStatementOperation { Operation: ISimpleAssignmentOperation assignment } => assignment,
            ISimpleAssignmentOperation assignment => assignment,
            _ => null
        };
        static IIncrementOrDecrementOperation? Increment(IOperation operation) => operation switch
        {
            IExpressionStatementOperation { Operation: IIncrementOrDecrementOperation increment } => increment,
            IIncrementOrDecrementOperation increment => increment,
            _ => null
        };

        BasicBlock entry = blocks[0], accumulatorInit = blocks[1], inductionInit = blocks[2],
            condition = blocks[3], iteration = blocks[4], result = blocks[5], exit = blocks[6];
        if (entry.Kind != BasicBlockKind.Entry || entry.Operations.Length != 0 || entry.BranchValue is not null ||
            accumulatorInit.Kind != BasicBlockKind.Block || accumulatorInit.Operations.Length != 1 ||
            accumulatorInit.BranchValue is not null ||
            Assignment(accumulatorInit.Operations[0]) is not { Target: ILocalReferenceOperation accTarget,
                Value: { } accValue } ||
            !SymbolEqualityComparer.Default.Equals(accTarget.Local, accumulator) ||
            !SameSyntax(accValue, accumulatorInitializer) ||
            inductionInit.Kind != BasicBlockKind.Block || inductionInit.Operations.Length != 1 ||
            inductionInit.BranchValue is not null ||
            Assignment(inductionInit.Operations[0]) is not { Target: ILocalReferenceOperation inductionTarget,
                Value: { } inductionValue } ||
            !SymbolEqualityComparer.Default.Equals(inductionTarget.Local, induction) ||
            !SameSyntax(inductionValue, inductionInitializer.Value) ||
            condition.Kind != BasicBlockKind.Block || condition.Operations.Length != 0 ||
            condition.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            condition.BranchValue is not { } conditionValue || !SameSyntax(conditionValue, loop.Condition) ||
            iteration.Kind != BasicBlockKind.Block || iteration.Operations.Length != 2 ||
            iteration.BranchValue is not null ||
            Assignment(iteration.Operations[0]) is not { } blockUpdate ||
            !SameSyntax(blockUpdate, update) ||
            Increment(iteration.Operations[1]) is not { } blockIncrement ||
            !SameSyntax(blockIncrement, increment) ||
            result.Kind != BasicBlockKind.Block || result.Operations.Length != 0 ||
            result.BranchValue is not { } resultValue || !SameSyntax(resultValue, returned) ||
            exit.Kind != BasicBlockKind.Exit || exit.Operations.Length != 0 || exit.BranchValue is not null)
            return false;

        return Destination(entry.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == accumulatorInit &&
            Destination(accumulatorInit.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == inductionInit &&
            Destination(inductionInit.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == condition &&
            Destination(condition.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == iteration &&
            Destination(condition.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) == result &&
            Destination(iteration.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == condition &&
            Destination(result.FallThroughSuccessor, ControlFlowBranchSemantics.Return) == exit;
    }

    private static bool IsTwoRecurrenceBoundedScalarForLoop(IReadOnlyList<BasicBlock> blocks, IOperation body,
        ILocalSymbol firstAccumulator, IOperation firstInitializer,
        ILocalSymbol secondAccumulator, IOperation secondInitializer,
        IOperation returnedValue,
        IForLoopOperation loop, ILocalSymbol induction, IIncrementOrDecrementOperation increment,
        ISimpleAssignmentOperation firstUpdate, ISimpleAssignmentOperation secondUpdate)
    {
        if (body is not IBlockOperation { Operations.Length: 3 } sourceBlock ||
            sourceBlock.Operations[2] is not IReturnOperation { ReturnedValue: { } returned } ||
            !SameSyntax(returned, returnedValue) ||
            blocks.Count != 7 || blocks.Any(block => !block.IsReachable) || loop.Before.Length != 1 ||
            loop.Before[0] is not IVariableDeclarationGroupOperation inductionDeclaration ||
            inductionDeclaration.Declarations.Length != 1 || inductionDeclaration.Declarations[0].Declarators.Length != 1 ||
            inductionDeclaration.Declarations[0].Declarators[0].Initializer is not { } inductionInitializer)
            return false;

        static BasicBlock? Destination(ControlFlowBranch? branch, ControlFlowBranchSemantics semantics) =>
            branch?.Semantics == semantics ? branch.Destination : null;
        static bool SameSyntax(IOperation? left, IOperation? right)
        {
            if (left is null || right is null) return false;
            SyntaxNode leftSyntax = left.Syntax;
            SyntaxNode rightSyntax = right.Syntax;
            return leftSyntax?.SyntaxTree is { } leftTree && rightSyntax?.SyntaxTree is { } rightTree &&
                leftTree == rightTree && leftSyntax.Span == rightSyntax.Span;
        }
        static ISimpleAssignmentOperation? Assignment(IOperation operation) => operation switch
        {
            IExpressionStatementOperation { Operation: ISimpleAssignmentOperation assignment } => assignment,
            ISimpleAssignmentOperation assignment => assignment,
            _ => null
        };
        static IIncrementOrDecrementOperation? Increment(IOperation operation) => operation switch
        {
            IExpressionStatementOperation { Operation: IIncrementOrDecrementOperation increment } => increment,
            IIncrementOrDecrementOperation increment => increment,
            _ => null
        };

        BasicBlock entry = blocks[0], recurrenceInit = blocks[1], inductionInit = blocks[2],
            condition = blocks[3], iteration = blocks[4], result = blocks[5], exit = blocks[6];
        if (entry.Kind != BasicBlockKind.Entry || entry.Operations.Length != 0 || entry.BranchValue is not null ||
            recurrenceInit.Kind != BasicBlockKind.Block || recurrenceInit.Operations.Length != 2 ||
            recurrenceInit.BranchValue is not null ||
            Assignment(recurrenceInit.Operations[0]) is not { Target: ILocalReferenceOperation firstTarget,
                Value: { } firstValue } ||
            !SymbolEqualityComparer.Default.Equals(firstTarget.Local, firstAccumulator) ||
            !SameSyntax(firstValue, firstInitializer) ||
            Assignment(recurrenceInit.Operations[1]) is not { Target: ILocalReferenceOperation secondTarget,
                Value: { } secondValue } ||
            !SymbolEqualityComparer.Default.Equals(secondTarget.Local, secondAccumulator) ||
            !SameSyntax(secondValue, secondInitializer) ||
            inductionInit.Kind != BasicBlockKind.Block || inductionInit.Operations.Length != 1 ||
            inductionInit.BranchValue is not null ||
            Assignment(inductionInit.Operations[0]) is not { Target: ILocalReferenceOperation inductionTarget,
                Value: { } inductionValue } ||
            !SymbolEqualityComparer.Default.Equals(inductionTarget.Local, induction) ||
            !SameSyntax(inductionValue, inductionInitializer.Value) ||
            condition.Kind != BasicBlockKind.Block || condition.Operations.Length != 0 ||
            condition.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            condition.BranchValue is not { } conditionValue || !SameSyntax(conditionValue, loop.Condition) ||
            iteration.Kind != BasicBlockKind.Block || iteration.Operations.Length != 3 ||
            iteration.BranchValue is not null ||
            Assignment(iteration.Operations[0]) is not { } blockFirstUpdate ||
            !SameSyntax(blockFirstUpdate, firstUpdate) ||
            Assignment(iteration.Operations[1]) is not { } blockSecondUpdate ||
            !SameSyntax(blockSecondUpdate, secondUpdate) ||
            Increment(iteration.Operations[2]) is not { } blockIncrement ||
            !SameSyntax(blockIncrement, increment) ||
            result.Kind != BasicBlockKind.Block || result.Operations.Length != 0 ||
            result.BranchValue is not { } resultValue || !SameSyntax(resultValue, returnedValue) ||
            exit.Kind != BasicBlockKind.Exit || exit.Operations.Length != 0 || exit.BranchValue is not null)
            return false;

        return Destination(entry.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == recurrenceInit &&
            Destination(recurrenceInit.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == inductionInit &&
            Destination(inductionInit.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == condition &&
            Destination(condition.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == iteration &&
            Destination(condition.ConditionalSuccessor, ControlFlowBranchSemantics.Regular) == result &&
            Destination(iteration.FallThroughSuccessor, ControlFlowBranchSemantics.Regular) == condition &&
            Destination(result.FallThroughSuccessor, ControlFlowBranchSemantics.Return) == exit;
    }

    private static HardwareAdmissionReport Report(List<HwDiagnostic> errors,
        HardwareBindingEntry binding)
    {
        HwDiagnostic[] stable = errors.OrderBy(x => x.SourcePath, StringComparer.Ordinal)
            .ThenBy(x => x.Start).ThenBy(x => x.Code, StringComparer.Ordinal)
            .ThenBy(x => x.Message, StringComparer.Ordinal).ToArray();
        return new HardwareAdmissionReport(stable.Length == 0 ?
            HwAdmissionVerdict.Admitted : HwAdmissionVerdict.Refused, stable, null,
            binding.Policy.LanguageProfile);
    }
}

/// <summary>
/// Immutable input snapshot for the ONLY extractable v1 profile: the known pinned
/// original Golden AddWord file, projected without rewriting the two method ASTs.
/// Metadata is supplied as bytes, not a path to a mutable assembly.
/// </summary>
public sealed class PinnedGoldenRoslynInputs
{
    private readonly byte[] _source;
    private readonly byte[] _coreLibrary;

    public PinnedGoldenRoslynInputs(byte[] originalSource, byte[] coreLibraryImage)
    {
        ArgumentNullException.ThrowIfNull(originalSource);
        ArgumentNullException.ThrowIfNull(coreLibraryImage);
        _source = (byte[])originalSource.Clone();
        _coreLibrary = (byte[])coreLibraryImage.Clone();
        if (_source.Length == 0 || _source.Length > 8_000_000 ||
            _coreLibrary.Length == 0 || _coreLibrary.Length > 32_000_000)
            throw new ArgumentException("Pinned input byte budgets exceeded.");
        SourceSha256 = Hex(_source);
        MetadataSha256 = Hex(_coreLibrary);
    }

    public string SourceSha256 { get; }
    public string MetadataSha256 { get; }

    public string ComputeInputsDigest(HwToolchainIdentity toolchain)
    {
        ArgumentNullException.ThrowIfNull(toolchain);
        return Hex(Encoding.UTF8.GetBytes(
            "CircuitWeave/roslyn-p05-compiler-inputs/v1\n" +
            GoldenAddWordCandidateCompiler.GoldenRepository + "\n" +
            GoldenAddWordCandidateCompiler.GoldenCommit + "\n" +
            GoldenAddWordCandidateCompiler.GoldenPath + "\n" +
            SourceSha256 + "\n" + MetadataSha256 + "\n" +
            GoldenAddWordCandidateCompiler.ProjectionAssembly + "\n" +
            "CSharpParseOptions:Preview;Release;unchecked;safe;deterministic;DLL\n" +
            toolchain.SdkVersion + "\n" + toolchain.LanguageVersion + "\n" +
            toolchain.HardwareLanguageProfile + "\n" + toolchain.BackendId + "\n" +
            toolchain.RoslynVersion + "\n"));
    }

    public HardwareSourceRequest CreateRequest(HwToolchainIdentity toolchain) => new(
        [GoldenAddWordCandidateCompiler.GoldenPath],
        [GoldenAddWordCandidateCompiler.GoldenType + ".AddWord",
            GoldenAddWordCandidateCompiler.GoldenType + ".SignExtendWord"],
        ["sha256:" + MetadataSha256],
        [GoldenAddWordCandidateCompiler.GoldenType +
            ".AddWord(System.UInt64,System.UInt64):System.UInt64"],
        toolchain, ComputeInputsDigest(toolchain));

    internal byte[] SourceCopy() => (byte[])_source.Clone();
    internal byte[] CoreLibraryCopy() => (byte[])_coreLibrary.Clone();

    private static string Hex(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}

/// <summary>
/// Compatibility adapter for historical pinned Golden AddWord/SignExtendWord consumers.
/// New exact-symbol bounded scalar candidates use BoundedRoslynHardwareFrontend;
/// this adapter deliberately preserves all previous P05 request and pin checks.
/// Never reads request paths. The caller provides snapshotted original bytes
/// and metadata bytes. Extract means candidate HWIR, not accepted RTL.
/// </summary>
public sealed class RoslynHardwareFrontend(PinnedGoldenRoslynInputs? inputs = null) : IHardwareFrontend
{
    public HardwareFrontendResult Extract(HardwareSourceRequest request,
        HardwareBindingEntry binding, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(binding);
        cancellationToken.ThrowIfCancellationRequested();

        HardwareFrontendResult Refuse(string code, string message) =>
            new(new HardwareAdmissionReport(HwAdmissionVerdict.Refused,
                [new HwDiagnostic(code, HwDiagnosticSeverity.Error, message)],
                null, binding.Policy?.LanguageProfile ?? ""), null, []);

        if (binding.Source is null || binding.Hardware is null ||
            binding.Implementation is null || binding.Policy is null || binding.Evidence is null)
            return Refuse(RoslynCfgDiagnosticCodes.InvalidRequest,
                "Malformed hardware binding entry: nested source/contract/policy/evidence is absent.");
        if (inputs is null)
            return Refuse(RoslynCfgDiagnosticCodes.UnpinnedInputs,
                "No byte-pinned original Golden source and metadata reference image were provided.");
        if (request.Toolchain is null ||
            request.SourcePaths is null || request.OwnedBodyReferences is null ||
            request.MetadataOnlyReferences is null || request.RootSelectors is null ||
            request.SourceInputsDigest != inputs.ComputeInputsDigest(request.Toolchain) ||
            !request.SourcePaths.SequenceEqual([GoldenAddWordCandidateCompiler.GoldenPath]) ||
            !request.OwnedBodyReferences.SequenceEqual(
                [GoldenAddWordCandidateCompiler.GoldenType + ".AddWord",
                    GoldenAddWordCandidateCompiler.GoldenType + ".SignExtendWord"]) ||
            !request.MetadataOnlyReferences.SequenceEqual(["sha256:" + inputs.MetadataSha256]) ||
            !request.RootSelectors.SequenceEqual([GoldenAddWordCandidateCompiler.GoldenType +
                ".AddWord(System.UInt64,System.UInt64):System.UInt64"]) ||
            request.Toolchain.BackendId != "circt" ||
            request.Toolchain.HardwareLanguageProfile != "hwp-scalar-v1" ||
            // These are the specifically qualified P05 Golden projection pins,
            // not freely chosen labels that merely match a self-generated digest.
            request.Toolchain.SdkVersion != "11.0.100-rc.2.26504.105" ||
            request.Toolchain.LanguageVersion != "15.0" ||
            request.Toolchain.RoslynVersion !=
                typeof(CSharpCompilation).Assembly.GetName().Version?.ToString() ||
            string.IsNullOrWhiteSpace(request.Toolchain.SdkVersion) ||
            string.IsNullOrWhiteSpace(request.Toolchain.LanguageVersion))
            return Refuse(RoslynCfgDiagnosticCodes.InvalidRequest,
                "Root, closure, source/compiler digest, Roslyn version or metadata pins disagree.");

        // The exact image used for Roslyn binding must be the currently loaded
        // core library. A path or a matching assembly name alone is insufficient.
        byte[] activeCoreLibrary;
        try
        {
            activeCoreLibrary = File.ReadAllBytes(typeof(object).Assembly.Location);
        }
        catch (IOException)
        {
            return Refuse(RoslynCfgDiagnosticCodes.UnpinnedInputs,
                "Current core library image cannot be independently snapshotted.");
        }
        if (!string.Equals(
            Convert.ToHexString(SHA256.HashData(activeCoreLibrary)).ToLowerInvariant(),
            inputs.MetadataSha256, StringComparison.Ordinal))
            return Refuse(RoslynCfgDiagnosticCodes.UnpinnedInputs,
                "Metadata reference bytes differ from the compiler runtime's core library.");

        try
        {
            GoldenAddWordCandidate candidate = new GoldenAddWordCandidateCompiler().Compile(
                inputs.SourceCopy(), binding, new HardwareBindingsToolchain
                {
                    SdkPin = request.Toolchain.SdkVersion,
                    LanguageVersion = request.Toolchain.LanguageVersion,
                    HardwareLanguageProfile = request.Toolchain.HardwareLanguageProfile,
                    Backend = request.Toolchain.BackendId
                }, cancellationToken, inputs.CoreLibraryCopy());
            HardwareBindingSource source = binding.Source;
            HwSourceSymbolIdentity symbol = new HwSourceSymbolIdentity(source.Repository, source.Commit,
                source.Path, GoldenAddWordCandidateCompiler.ProjectionAssembly,
                source.Type, source.Member, source.MemberKind,
                source.ParameterTypes, source.ReturnType, source.GenericArity,
                candidate.ProjectionSourceSha256, candidate.SelectedSymbolSha256);
            HardwareAdmissionReport admission = new HardwareAdmissionReport(HwAdmissionVerdict.Admitted, [],
                symbol, binding.Policy.LanguageProfile, candidate.ValidatedHwir.CanonicalDigest);
            return new(admission, candidate.ValidatedHwir.Design,
                [candidate.ValidatedHwir.Design.Modules.Single().Origin!]);
        }
        catch (GoldenAddWordCandidateException ex)
        {
            return Refuse(ex.Code, ex.Message);
        }
    }
}
