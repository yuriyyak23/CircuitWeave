using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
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
/// CFG plus IOperation effect gate for a deliberately SMALL, straight-line scalar
/// language. Branches, loops (including constant-bounded loops), and phi/merges
/// are refused until a differential interpreter can qualify their lowering.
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
    {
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

        RoslynScalarEffectResult effects = new RoslynScalarEffectPreflight()
            .Analyze(method, body, cancellationToken, ResolveProjectSource);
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
                    MethodDeclarationSyntax declarationOfCall = current.DeclaringSyntaxReferences
                        .Select(x => x.GetSyntax(cancellationToken))
                        .OfType<MethodDeclarationSyntax>().Single();
                    CSharpCompilation helperCompilation = projectGraph?.SingleOrDefault(node =>
                        node.Compilation.Assembly.Identity.Equals(current.ContainingAssembly.Identity))?.Compilation as CSharpCompilation
                        ?? (CSharpCompilation)model.Compilation;
                    SemanticModel helperModel = helperCompilation.GetSemanticModel(declarationOfCall.SyntaxTree);
                    IOperation? helperBody = declarationOfCall.Body is not null
                        ? helperModel.GetOperation(declarationOfCall.Body, cancellationToken)
                        : (helperModel.GetOperation(declarationOfCall, cancellationToken)
                            as IMethodBodyOperation)?.ExpressionBody;
                    if (helperBody is null)
                    {
                        Error(RoslynCfgDiagnosticCodes.UnownedBody, "Owned helper has no semantic body.");
                        break;
                    }
                    if (!SymbolEqualityComparer.Default.Equals(current, method))
                    {
                        RoslynScalarEffectResult helperEffects = new RoslynScalarEffectPreflight()
                            .Analyze(current, helperBody, cancellationToken, ResolveProjectSource);
                        errors.AddRange(helperEffects.Diagnostics);
                    }
                    void VisitCalls(IOperation operation)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (operation is IInvocationOperation invocation)
                            pending.Enqueue(invocation.TargetMethod.OriginalDefinition);
                        foreach (IOperation child in operation.ChildOperations)
                            VisitCalls(child);
                    }
                    VisitCalls(helperBody);
                }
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

        if (graph is not null)
        {
            if (graph.Blocks.Length > 128)
                Error(RoslynCfgDiagnosticCodes.Budget, "CFG exceeds the 128-block budget.");
            if (graph.Blocks.Any(b => !b.IsReachable &&
                (b.Operations.Length != 0 || b.BranchValue is not null)))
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
            bool scalarConditionalExpression = singleReturnedExpression is IConditionalOperation returnConditional &&
                returnConditional.WhenFalse is not null &&
                RoslynScalarOperationFacts.IsConditionalSelector(returnConditional.Condition);
            bool straightLine = returns == 1 && reached.All(b => b.ConditionKind == ControlFlowConditionKind.None) &&
                reached.Any(b => b.FallThroughSuccessor?.Destination is { } next &&
                    next.Ordinal <= b.Ordinal && next.Kind != BasicBlockKind.Exit) == false;
            bool conditionalDiamond = conditionalReturn is not null && returns == 1 &&
                IsSingleConditionalDiamond(graph.Blocks, conditionalReturn);
            if (!straightLine && !conditionalDiamond && !pureShortCircuitExpression && !scalarConditionalExpression)
                Error(RoslynCfgDiagnosticCodes.UnprovenControlFlow,
                    "Only straight-line returns, a scalar conditional-expression return or a pure Boolean short-circuit expression are admitted.");

            if (declaration.Body is not null)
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
        }
        return Report(errors, binding);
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
