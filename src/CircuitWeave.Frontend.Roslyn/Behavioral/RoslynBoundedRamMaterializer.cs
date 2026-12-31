using System.Collections.Immutable;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Extracts a deliberately bounded, source-pinned 1R/1W RAM transition.</summary>
public sealed partial class BoundedRoslynHardwareFrontend : IHardwareRamAnalysisFrontend
{
    /// <summary>
    /// Materializes a single byte-array state parameter as executable synchronous RAM.
    /// Accepted bodies spell one guarded write and one read/hold result directly; addresses
    /// are explicitly masked to the complete power-of-two range.
    /// </summary>
    public HwValidationResult ExtractBoundedRam(HardwareBindingSource source, string moduleName,
        string semanticId, string clockPort, string readDataPort, ReadOnlyMemory<byte> initialBytes,
        HwToolchainIdentity toolchain, CancellationToken cancellationToken = default) =>
        ExtractBoundedRam(source, moduleName, semanticId, clockPort, readDataPort, initialBytes,
            toolchain, out _, cancellationToken);

    public HwValidationResult ExtractBoundedRam(HardwareBindingSource source, string moduleName,
        string semanticId, string clockPort, string readDataPort, ReadOnlyMemory<byte> initialBytes,
        IReadOnlyDictionary<int, ReadOnlyMemory<byte>> additionalImages, HardwareMemoryAliasing aliasing, HwToolchainIdentity toolchain,
        CancellationToken cancellationToken = default) =>
        ExtractBoundedRam(source, moduleName, semanticId, clockPort, readDataPort, initialBytes,
            additionalImages, aliasing, toolchain, out _, cancellationToken);

    internal HwValidationResult ExtractBoundedRam(HardwareBindingSource source, string moduleName,
        string semanticId, string clockPort, string readDataPort, ReadOnlyMemory<byte> initialBytes,
        HwToolchainIdentity toolchain, out BehavioralFunctionBoundary? projectedBoundary,
        CancellationToken cancellationToken = default) =>
        ExtractBoundedRam(source, moduleName, semanticId, clockPort, readDataPort, initialBytes,
            new Dictionary<int, ReadOnlyMemory<byte>>(), HardwareMemoryAliasing.Unspecified, toolchain, out projectedBoundary, cancellationToken);

    internal HwValidationResult ExtractBoundedRam(HardwareBindingSource source, string moduleName,
        string semanticId, string clockPort, string readDataPort, ReadOnlyMemory<byte> initialBytes,
        IReadOnlyDictionary<int, ReadOnlyMemory<byte>> additionalImages, HardwareMemoryAliasing aliasing, HwToolchainIdentity toolchain,
        out BehavioralFunctionBoundary? projectedBoundary, CancellationToken cancellationToken = default)
    {
        HwValidationResult result = ExtractBoundedRamCore(source, moduleName, semanticId, clockPort,
            readDataPort, initialBytes, additionalImages, aliasing, toolchain,
            out projectedBoundary, out HardwareRamFsmPlan? plan, out _, deferFsm: false,
            cancellationToken: cancellationToken);
        return plan is null ? result : plan.Materialize(cancellationToken);
    }

    public HardwareRamAnalysis AnalyzeBoundedRam(HardwareBindingSource source, string moduleName,
        string semanticId, string clockPort, string readDataPort, ReadOnlyMemory<byte> initialBytes,
        IReadOnlyDictionary<int, ReadOnlyMemory<byte>> additionalImages, HardwareMemoryAliasing aliasing,
        HwToolchainIdentity toolchain, CancellationToken cancellationToken = default)
    {
        HwValidationResult result = ExtractBoundedRamCore(source, moduleName, semanticId, clockPort,
            readDataPort, initialBytes, additionalImages, aliasing, toolchain,
            out _, out HardwareRamFsmPlan? plan, out _, deferFsm: true,
            cancellationToken: cancellationToken);
        return new(result, plan);
    }

    private sealed record CyclicRamBirCapture(BehavioralFunctionBoundary Boundary,
        string[] OrderedInputPorts, int? MaximumEnabledEdges, HwSourceOrigin Origin);

    private HwValidationResult ExtractBoundedRamCore(HardwareBindingSource source, string moduleName,
        string semanticId, string clockPort, string readDataPort, ReadOnlyMemory<byte> initialBytes,
        IReadOnlyDictionary<int, ReadOnlyMemory<byte>> additionalImages, HardwareMemoryAliasing aliasing,
        HwToolchainIdentity toolchain, out BehavioralFunctionBoundary? projectedBoundary,
        out HardwareRamFsmPlan? fsmPlan, out CyclicRamBirCapture? cyclicCapture, bool deferFsm,
        bool deferMaterialization = false, CancellationToken cancellationToken = default,
        System.Collections.Immutable.ImmutableArray<RamReceiverImage> receiverImages = default,
        IReadOnlyDictionary<int, int>? memoryBackings = null)
    {
        projectedBoundary = null;
        fsmPlan = null;
        cyclicCapture = null;
        static HwValidationResult Refuse(string message, string? path = null, int? start = null, int? length = null) =>
            new(false, null, [new("CW-RAM-FE-001", HwDiagnosticSeverity.Error, message, path, start, length)]);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (source is null || toolchain is null || string.IsNullOrWhiteSpace(moduleName) ||
                string.IsNullOrWhiteSpace(semanticId) || string.IsNullOrWhiteSpace(clockPort) ||
                string.IsNullOrWhiteSpace(readDataPort) ||
                string.IsNullOrWhiteSpace(source.Repository) || string.IsNullOrWhiteSpace(source.Commit) ||
                source.SourceDigest is not { Length: 64 } || source.SymbolDigest is not { Length: 64 })
                return Refuse("RAM extraction requires a pinned source, explicit bounded initial image, identities and the bounded RAM profile.", source?.Path);

            RoslynProjectCompilationNode? owner = inputs.CompileSourceNodes(cancellationToken).SingleOrDefault(node =>
                node.Compilation.AssemblyName == source.Assembly && node.PinnedTrees.ContainsKey(source.Path));
            if (owner is null || owner.Compilation.GetDiagnostics(cancellationToken)
                .Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
                return Refuse("RAM extraction requires one compilable pinned Roslyn owner.", source.Path);
            ExactRoslynMethodResolution exact = new RoslynHardwareSymbolResolver()
                .ResolveWithEvidence(owner.Compilation, source);
            IMethodSymbol method = exact.Method;
            if (additionalImages is null || additionalImages.Count > 3 ||
                additionalImages.Keys.Any(ordinal => ordinal < 0 || ordinal >= method.Parameters.Length))
                return Refuse("Additional RAM images must name at most three exact formal ordinals.", source.Path);
            bool sharedRoot = aliasing == HardwareMemoryAliasing.AllSameStorage && additionalImages.Count == 0;
            bool grouped = aliasing == HardwareMemoryAliasing.ExplicitGroups;
            if (grouped != (memoryBackings is not null))
                return Refuse("Explicit RAM groups require a complete formal-to-backing mapping.", source.Path);
            if (!grouped && !sharedRoot && aliasing != (additionalImages.Count == 0 ? HardwareMemoryAliasing.Unspecified : HardwareMemoryAliasing.Disjoint))
                return Refuse("Multiple RAM images require explicit disjoint memory semantics.", source.Path);
            SyntaxNode exactDeclaration = method.DeclaringSyntaxReferences.Single().GetSyntax(cancellationToken);
            IMethodBodyOperation? rootBody = exactDeclaration is MethodDeclarationSyntax
                ? owner.Compilation.GetSemanticModel(exactDeclaration.SyntaxTree)
                    .GetOperation(exactDeclaration, cancellationToken) as IMethodBodyOperation : null;
            ControlFlowGraph? rootGraph = rootBody is null ? null : ControlFlowGraph.Create(rootBody, cancellationToken);
            IInvocationOperation? forwardedCall = null;
            IOperation? continuationStart = null;
            // Peel pure scalar continuations. Keep the call as the first evaluated
            // operand and replay each operation at the unique BIR return.
            static (IInvocationOperation Call, IOperation Start)? Forwarded(IBlockOperation? body)
            {
                if (body?.Operations is not [.., IReturnOperation { ReturnedValue: { } value }] ||
                    body.Operations.Length > 2) return null;
                int depth = 0;
                while (value is IBinaryOperation { IsChecked: false, IsLifted: false, OperatorMethod: null,
                    Type.SpecialType: SpecialType.System_Int32, LeftOperand.Type.SpecialType: SpecialType.System_Int32,
                    RightOperand.Type.SpecialType: SpecialType.System_Int32 } op &&
                    TransactionBoundaryProjector.UpdateOpcode(op.OperatorKind) is not null &&
                    (op.RightOperand is IParameterReferenceOperation ||
                     op.RightOperand.ConstantValue is { HasValue: true, Value: int }))
                {
                    if (++depth > 64) return null;
                    value = op.LeftOperand;
                }
                if (body.Operations.Length == 1)
                    return value is IInvocationOperation direct ? (direct, direct) : null;
                // A sole by-value result temporary needs no second call or state slot.
                if (body.Operations[0] is IVariableDeclarationGroupOperation
                    { Declarations: [{ Declarators: [{ Symbol: { RefKind: RefKind.None } result,
                        Initializer.Value: IInvocationOperation call }] }] } &&
                    value is ILocalReferenceOperation reference &&
                    SymbolEqualityComparer.Default.Equals(reference.Local, result) &&
                    SymbolEqualityComparer.Default.Equals(result.Type, call.Type))
                    return (call, reference);
                return null;
            }
            // Keep the selected root as the external symbol and port contract.
            if (rootBody is not null && receiverImages.IsDefaultOrEmpty &&
                Forwarded(rootBody.BlockBody ?? rootBody.ExpressionBody) is { Call: var tailCall, Start: var startValue } &&
                method is { IsStatic: true, IsAsync: false, IsGenericMethod: false, IsVararg: false,
                    ReturnsByRef: false, ReturnsByRefReadonly: false, MethodKind: MethodKind.Ordinary } &&
                !method.GetAttributes().Any(a => a.AttributeClass?.Name is "HwIgnoreAttribute" or "HardwareIgnoreAttribute") &&
                tailCall is { Instance: null, IsVirtual: false, TargetMethod: { IsStatic: true, IsVararg: false,
                    MethodKind: MethodKind.Ordinary, IsGenericMethod: false } tailMethod } &&
                SymbolEqualityComparer.Default.Equals(method.ContainingType, tailMethod.ContainingType) &&
                SymbolEqualityComparer.Default.Equals(method.ReturnType, tailMethod.ReturnType) &&
                !method.ContainingType.StaticConstructors.Any(c => !c.IsImplicitlyDeclared) &&
                tailMethod.Parameters.Length == method.Parameters.Length && tailCall.Arguments.Length == method.Parameters.Length &&
                tailCall.Arguments.Select((a, i) => a is { ArgumentKind: ArgumentKind.Explicit,
                    Value: IParameterReferenceOperation reference, Parameter: { } formal } &&
                    formal.Ordinal == i && formal.RefKind == RefKind.None && method.Parameters[i].RefKind == RefKind.None &&
                    SymbolEqualityComparer.Default.Equals(reference.Parameter, method.Parameters[i]) &&
                    SymbolEqualityComparer.Default.Equals(formal.Type, method.Parameters[i].Type)).All(ok => ok) &&
                tailMethod.DeclaringSyntaxReferences is [var declarationRef] &&
                declarationRef.GetSyntax(cancellationToken) is MethodDeclarationSyntax { Body: not null } callee &&
                owner.Compilation.GetSemanticModel(callee.SyntaxTree).GetOperation(callee, cancellationToken)
                    is IMethodBodyOperation calleeBody)
            {
                ControlFlowGraph tailGraph = ControlFlowGraph.Create(calleeBody, cancellationToken);
                if (tailGraph.Blocks.Any(b => b.FallThroughSuccessor?.Destination?.Ordinal <= b.Ordinal ||
                    b.ConditionalSuccessor?.Destination?.Ordinal <= b.Ordinal))
                {
                    method = tailMethod;
                    forwardedCall = tailCall;
                    continuationStart = startValue;
                    rootBody = calleeBody;
                    rootGraph = tailGraph;
                }
            }
            bool cyclic = rootGraph?.Blocks.Any(b =>
                b.FallThroughSuccessor?.Destination?.Ordinal <= b.Ordinal ||
                b.ConditionalSuccessor?.Destination?.Ordinal <= b.Ordinal) == true;
            if (!receiverImages.IsDefaultOrEmpty && !cyclic)
                return Refuse("Persistent receivers require an admitted cyclic method.", source.Path);
            if (cyclic && exactDeclaration is MethodDeclarationSyntax cyclicSyntax && rootBody is not null)
            {
                IParameterSymbol[] cyclicMemories = method.Parameters.Where(parameter => parameter.Type is IArrayTypeSymbol
                    { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte }).OrderBy(parameter => parameter.Ordinal).ToArray();
                if (grouped && !memoryBackings!.Keys.SequenceEqual(cyclicMemories.Select(p => p.Ordinal)))
                    return Refuse("The RAM backing contract must cover exactly the byte-array formals.", source.Path);
                if (sharedRoot && cyclicMemories.Length >= 2)
                    memoryBackings = cyclicMemories.ToDictionary(p => p.Ordinal, _ => cyclicMemories[0].Ordinal);
                IParameterSymbol[] representatives = cyclicMemories.Where(p =>
                    memoryBackings is null || memoryBackings[p.Ordinal] == p.Ordinal).ToArray();
                HashSet<IParameterSymbol> admittedMemoryParameters = new HashSet<IParameterSymbol>(cyclicMemories, SymbolEqualityComparer.Default);
                if (!method.IsStatic || method.IsAsync || method.IsGenericMethod || method.IsAbstract ||
                    method.IsVirtual || method.IsOverride || method.ReturnsByRef || method.ReturnsByRefReadonly ||
                    method.MethodKind != MethodKind.Ordinary || method.ReturnType.SpecialType is not (SpecialType.System_Byte or SpecialType.System_Int32) ||
                    method.Parameters.Any(parameter => parameter.RefKind != RefKind.None) ||
                    cyclicMemories.Length is < 1 or > 4 ||
                    (sharedRoot ? cyclicMemories.Length < 2 :
                        !additionalImages.Keys.ToHashSet().SetEquals(representatives.Skip(1).Select(parameter => parameter.Ordinal))) ||
                    method.Parameters.Where(parameter => parameter.Type is not IArrayTypeSymbol
                        { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte })
                        .Any(parameter => Behavioral.RoslynBehavioralScalarBuilder.ScalarType(parameter.Type) is null &&
                            (receiverImages.IsDefaultOrEmpty || !receiverImages.Any(r => r?.ParameterOrdinal == parameter.Ordinal))) ||
                    !RamAllocationPlan.SupportsBankDepth(initialBytes.Length) ||
                    additionalImages.Values.Any(image => !RamAllocationPlan.SupportsBankDepth(image.Length)) ||
                    toolchain.HardwareLanguageProfile is not (HwClockedProfiles.BoundedRam1R1W or HwClockedProfiles.TransactionFsm) ||
                    method.GetAttributes().Concat(method.ContainingType.GetAttributes())
                        .Concat(method.ContainingAssembly.GetAttributes()).Any(attribute =>
                            attribute.AttributeClass?.Name is "HwIgnoreAttribute" or "HardwareIgnoreAttribute"))
                    return Refuse("Cyclic RAM requires one to four exact byte-array images and an ordinary byte- or int-returning method with by-value scalar controls.", source.Path);
                SortedDictionary<string, string> sources = new SortedDictionary<string, string>(StringComparer.Ordinal);
                HashSet<SyntaxTree> validatedTrees = new HashSet<SyntaxTree>();
                bool PinSource(SyntaxTree tree)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (validatedTrees.Contains(tree)) return true;
                    string path = tree.FilePath.Replace('\\', '/');
                    if (!owner.Compilation.ContainsSyntaxTree(tree) || sources.ContainsKey(path) ||
                        !owner.PinnedTrees.TryGetValue(path, out string? pin) ||
                        RoslynHardwareSymbolFingerprint.ComputeSourceDigest(tree) != pin) return false;
                    validatedTrees.Add(tree);
                    sources.Add(path, pin);
                    return true;
                }
                if (!PinSource(cyclicSyntax.SyntaxTree) || !PinSource(rootBody.Syntax.SyntaxTree))
                    return Refuse("Missing or stale RAM root or tail helper source pin.", source.Path);
                TransactionLocalReceivers receivers = Behavioral.TransactionLocalReceivers.Collect(owner.Compilation, method, rootBody,
                    receiverImages, PinSource, cancellationToken, memoryBackings);
                IReadOnlyDictionary<IMethodSymbol, IOperation> helpers = Behavioral.OwnedScalarExpressions.Collect(owner.Compilation, rootBody,
                    PinSource, cancellationToken, receivers.Updates.Keys.ToHashSet<IMethodSymbol>(SymbolEqualityComparer.Default),
                    call => TransactionArrayCopy.IsFrameworkCopy(call, owner.Compilation));
                if (helpers.Keys.Any(helper => !SymbolEqualityComparer.Default.Equals(helper.ContainingType,
                        method.ContainingType) || helper.ContainingType.StaticConstructors.Any(c => !c.IsImplicitlyDeclared)))
                    return Refuse("RAM helpers must be pure scalar methods of the same pinned type.", source.Path);
                List<TransactionMemoryRegion> cyclicRegions = new List<Behavioral.TransactionMemoryRegion>(cyclicMemories.Length);
                // Every bank analysis and the projector reuse the same Roslyn CFG.
                // Two calls sharing a target or source span do not share a proof.
                Dictionary<IInvocationOperation, int> copyBounds = new(ReferenceEqualityComparer.Instance);
                ControlFlowGraph? cyclicGraph = rootGraph;
                for (int index = 0; index < representatives.Length; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    IParameterSymbol cyclicMemory = representatives[index];
                    ReadOnlyMemory<byte> image = index == 0 ? initialBytes : additionalImages[cyclicMemory.Ordinal];
                    HwMemoryRegionV1 cyclicRegion = new HwMemoryRegionV1(cyclicMemory.Name, (ulong)image.Length,
                        representatives.Where(other => !SymbolEqualityComparer.Default.Equals(other, cyclicMemory))
                            .Select(other => other.Name).ToHashSet(StringComparer.Ordinal));
                    HwMemoryViewV1 cyclicView = new HwMemoryViewV1(cyclicMemory.Name + ".view", cyclicRegion.Id, 0, cyclicRegion.Extent);
                    SourceMemorySsaReportV1 cyclicReport = AnalyzeResolvedMemory(exact, owner.Compilation,
                        cyclicMemory.Ordinal, cyclicRegion, cyclicView, cancellationToken, out ControlFlowGraph? regionGraph,
                        admittedMemoryParameters, cyclicGraph, helpers, receivers, forwardedCall, copyBounds);
                    if (!cyclicReport.Analysis.Accepted || regionGraph is null)
                        return new(false, null, cyclicReport.Analysis.Diagnostics);
                    if (cyclicGraph is not null && !SameCfgShape(cyclicGraph, regionGraph))
                        return Refuse("Per-image memory analyses did not retain the same exact source CFG.", source.Path);
                    cyclicGraph ??= regionGraph;
                    cyclicRegions.Add(new(cyclicMemory, image, cyclicReport));
                }
                Behavioral.TransactionFsmBir? bir = Behavioral.TransactionFsmBir.Build(cyclicGraph!,
                    method, cyclicRegions, out string? refusal, cancellationToken, memoryBackings);
                if (bir is null) return Refuse(refusal ?? "Cyclic RAM control flow is unsupported.", source.Path);
                LinePosition cyclicLine = cyclicSyntax.GetLocation().GetLineSpan().StartLinePosition;
                HwSourceOrigin cyclicOrigin = new(source.Repository, source.Commit, source.Path.Replace('\\', '/'),
                    source.Assembly ?? inputs.AssemblyName,
                    method.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat), method.Name,
                    exact.SymbolDigest, HwSourceRole.Primary, cyclicLine.Line + 1, cyclicLine.Character + 1,
                    cyclicSyntax.SpanStart, cyclicSyntax.Span.Length);
                BehavioralFunctionBoundary cyclicBoundary = Behavioral.TransactionBoundaryProjector.Build(
                    bir, method, owner.Compilation, cancellationToken, helpers, receivers, sources, exact.Method,
                    forwardedCall, continuationStart, copyBounds);
                int maximumEdges = RamLoopBound.EdgeCeiling(bir.IterationBound, cyclicBoundary.Body.Blocks.Count);
                string[] orderedInputPorts = method.Parameters
                    .Where(parameter => !admittedMemoryParameters.Contains(parameter) && !receivers.Locations.ContainsKey(parameter))
                    .OrderBy(parameter => parameter.Ordinal)
                    .Select(parameter => exact.Method.Parameters[parameter.Ordinal].Name)
                    .ToArray();
                if (deferMaterialization)
                {
                    cyclicCapture = new(cyclicBoundary, orderedInputPorts, maximumEdges, cyclicOrigin);
                    projectedBoundary = cyclicBoundary;
                    return new(true, null, []);
                }
                if (deferFsm)
                {
                    cyclicCapture = new(cyclicBoundary, orderedInputPorts, maximumEdges, cyclicOrigin);
                    string birPin = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
                        MemoryBoundaryCheckpointCodec.Encode(cyclicBoundary, cancellationToken)));
                    fsmPlan = BindTransaction(cyclicBoundary, birPin, orderedInputPorts.ToArray(), maximumEdges,
                        moduleName, semanticId, clockPort, readDataPort, toolchain, cyclicOrigin, cancellationToken);
                    return new(true, null, []);
                }
                HwDesign cyclicDesign = Behavioral.TransactionFsmMaterializer.Build(cyclicBoundary,
                    orderedInputPorts, maximumEdges, moduleName, semanticId, clockPort, readDataPort,
                    toolchain, cyclicOrigin, cancellationToken);
                HwValidationResult cyclicValidation = new FailClosedHardwareIrValidator()
                    .Validate(cyclicDesign, cancellationToken);
                if (cyclicValidation.Accepted) projectedBoundary = cyclicBoundary;
                return cyclicValidation;
            }
            if (sharedRoot || grouped || additionalImages.Count != 0)
                return Refuse("Additional RAM images are admitted only by the bounded cyclic route.", source.Path);
            if (initialBytes.Length is < 2 or > 4096 || (initialBytes.Length & (initialBytes.Length - 1)) != 0 ||
                toolchain.HardwareLanguageProfile != HwClockedProfiles.BoundedRam1R1W ||
                !method.IsStatic || method.IsAsync || method.IsGenericMethod || method.IsAbstract ||
                method.IsVirtual || method.IsOverride || method.ReturnsByRef || method.ReturnsByRefReadonly ||
                method.MethodKind != MethodKind.Ordinary || method.Parameters.Length != 7 ||
                method.Parameters.Any(parameter => parameter.RefKind != RefKind.None) ||
                method.ReturnType.SpecialType != SpecialType.System_Byte ||
                method.GetAttributes().Concat(method.ContainingType.GetAttributes())
                    .Concat(method.ContainingAssembly.GetAttributes()).Any(attribute =>
                        attribute.AttributeClass?.Name is "HwIgnoreAttribute" or "HardwareIgnoreAttribute"))
                return Refuse("RAM source must be a static ordinary byte- or int-returning method with seven by-value formals.", source.Path);

            IParameterSymbol[] memories = method.Parameters.Where(parameter => parameter.Type is IArrayTypeSymbol
                { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte }).ToArray();
            IParameterSymbol[] integers = method.Parameters.Where(parameter => parameter.Type.SpecialType == SpecialType.System_Int32).ToArray();
            IParameterSymbol[] booleans = method.Parameters.Where(parameter => parameter.Type.SpecialType == SpecialType.System_Boolean).ToArray();
            IParameterSymbol[] bytes = method.Parameters.Where(parameter => parameter.Type.SpecialType == SpecialType.System_Byte).ToArray();
            if (memories is not [var memory] || integers.Length != 2 || booleans.Length != 2 || bytes.Length != 2)
                return Refuse("RAM formals must contain one byte array, two signed int addresses, two enables and two byte values.", source.Path);

            SyntaxNode declaration = method.DeclaringSyntaxReferences.Single().GetSyntax(cancellationToken);
            if (declaration is not MethodDeclarationSyntax syntax || syntax.Body is null || syntax.Body.Statements.Count is < 2 or > 4 ||
                syntax.Body.Span.Length > 16_384 ||
                !SymbolEqualityComparer.Default.Equals(owner.Compilation.GetSemanticModel(syntax.SyntaxTree)
                    .GetDeclaredSymbol(syntax, cancellationToken), method))
                return Refuse("RAM body must contain one guarded write and one bounded read/hold result.", source.Path);
            SemanticModel model = owner.Compilation.GetSemanticModel(syntax.SyntaxTree);

            SyntaxList<StatementSyntax> statements = syntax.Body.Statements;
            bool localMerge = statements.Count == 4;
            IfStatementSyntax? writeIf = localMerge
                ? statements[2] as IfStatementSyntax
                : statements.OfType<IfStatementSyntax>().FirstOrDefault();
            if (writeIf is null || writeIf.Else is not null ||
                model.GetOperation(writeIf, cancellationToken) is not IConditionalOperation writeConditional ||
                writeConditional.Condition is not IParameterReferenceOperation writeEnableRef ||
                !booleans.Contains(writeEnableRef.Parameter, SymbolEqualityComparer.Default) ||
                writeConditional.WhenFalse is not null ||
                GetWrite(writeConditional.WhenTrue) is not { IsRef: false } writeAssignment ||
                writeAssignment.Target is not IArrayElementReferenceOperation writeElement ||
                writeElement.ArrayReference is not IParameterReferenceOperation writeArray ||
                !SymbolEqualityComparer.Default.Equals(writeArray.Parameter, memory) ||
                writeAssignment.Value is not IParameterReferenceOperation writeValueRef ||
                !bytes.Contains(writeValueRef.Parameter, SymbolEqualityComparer.Default))
                return Refuse("RAM write must be one `if (enable) array[address] = byteFormal` operation with no else branch.", source.Path,
                    writeIf?.SpanStart, writeIf?.Span.Length);

            int depth = initialBytes.Length;
            HwMemoryRegionV1 region = new HwMemoryRegionV1(memory.Name, (ulong)depth);
            HwMemoryViewV1 view = new HwMemoryViewV1("array", region.Id, 0, region.Extent);
            IReadOnlyDictionary<IMethodSymbol, IOperation>? addressHelpers = null;
            if (rootBody is not null && rootBody.DescendantsAndSelf().OfType<IInvocationOperation>().Any())
            {
                // A straight-line checkpoint binds one primary source digest.
                // Keep all folded helper bodies inside that same pinned tree.
                bool InPrimarySource(SyntaxTree tree) => ReferenceEquals(tree, syntax.SyntaxTree) &&
                    owner.PinnedTrees.TryGetValue(source.Path, out string? pin) &&
                    StringComparer.Ordinal.Equals(pin, exact.SourceDigest);
                addressHelpers = CollectStandaloneMemoryHelpers(owner.Compilation, method, rootBody,
                    InPrimarySource, cancellationToken);
            }
            SourceMemorySsaReportV1 report = AnalyzeResolvedMemory(exact, owner.Compilation, memory.Ordinal, region, view,
                cancellationToken, out ControlFlowGraph? graph, null, rootGraph, helpers: addressHelpers);
            if (!report.Analysis.Accepted || graph is null)
                return new(false, null, report.Analysis.Diagnostics);
            IParameterSymbol? readEnable = null, previousValue = null, writeValue = writeValueRef.Parameter;
            IArrayElementReferenceOperation? readElement = null;
            bool readPrecedesWrite = syntax.Body.Statements.IndexOf(writeIf) > 0;
            if (!readPrecedesWrite)
            {
                if (syntax.Body.Statements[1] is IfStatementSyntax)
                {
                    if (!TryReturnSelection(graph, writeAssignment, out IOperation? predicate, out IOperation? onTrue, out IOperation? onFalse) ||
                        !BindSelection(predicate, onTrue, onFalse, out readEnable, out readElement, out previousValue))
                        return Refuse("RAM return paths must select one array read or the unchanged hold value.", source.Path);
                }
                else if (syntax.Body.Statements.Count != 2 ||
                    syntax.Body.Statements[1] is not ReturnStatementSyntax { Expression: { } expression } ||
                    model.GetOperation(expression, cancellationToken) is not IConditionalOperation read ||
                    !BindRead(read, out readEnable, out readElement, out previousValue))
                    return Refuse("RAM result must select between a guarded read and the previous byte.", source.Path);
            }
            else if (localMerge)
            {
                // The bypass value is the reaching definition of the local when the read is disabled.
                if (statements[0] is not LocalDeclarationStatementSyntax { Declaration.Variables: [var variable] } ||
                    variable.Initializer is not { } initial ||
                    model.GetDeclaredSymbol(variable, cancellationToken) is not ILocalSymbol
                        { RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Byte } result ||
                    model.GetOperation(initial.Value, cancellationToken) is not IParameterReferenceOperation hold ||
                    statements[1] is not IfStatementSyntax { Else: null } readIf ||
                    model.GetOperation(readIf, cancellationToken) is not IConditionalOperation readBranch ||
                    GetWrite(readBranch.WhenTrue) is not { IsRef: false, Target: ILocalReferenceOperation target } guardedLoad ||
                    !SymbolEqualityComparer.Default.Equals(target.Local, result) ||
                    statements[3] is not ReturnStatementSyntax { Expression: IdentifierNameSyntax returned } ||
                    !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(returned, cancellationToken).Symbol, result) ||
                    !IsGuardedLocalFlow(graph, guardedLoad, writeAssignment, result) ||
                    !BindSelection(readBranch.Condition, guardedLoad.Value, hold, out readEnable, out readElement, out previousValue))
                    return Refuse("Read-before-write requires a byte hold local, a guarded load and an unchanged return.", source.Path);
            }
            else
            {
                if (syntax.Body.Statements.Count != 3 || syntax.Body.Statements[0] is not LocalDeclarationStatementSyntax local ||
                    local.Declaration.Variables.Count != 1 || local.Declaration.Variables[0].Initializer is not { } initializer ||
                    model.GetOperation(initializer.Value, cancellationToken) is not IConditionalOperation read ||
                    !BindRead(read, out readEnable, out readElement, out previousValue) ||
                    syntax.Body.Statements[2] is not ReturnStatementSyntax returned || returned.Expression is not IdentifierNameSyntax returnedName ||
                    syntax.Body.Statements[1] != writeIf ||
                    model.GetSymbolInfo(returnedName, cancellationToken).Symbol is not ILocalSymbol resultLocal ||
                    !SymbolEqualityComparer.Default.Equals(resultLocal, model.GetDeclaredSymbol(local.Declaration.Variables[0], cancellationToken)) ||
                    model.GetTypeInfo(local.Declaration.Type, cancellationToken).Type?.SpecialType != SpecialType.System_Byte)
                    return Refuse("Read-before-write must be captured in one byte local, followed by the guarded write and returned unchanged.", source.Path);
            }

            bool BindRead(IConditionalOperation candidate, out IParameterSymbol? enable,
                out IArrayElementReferenceOperation? element, out IParameterSymbol? previous)
                => BindSelection(candidate.Condition, candidate.WhenTrue, candidate.WhenFalse,
                    out enable, out element, out previous);

            bool BindSelection(IOperation predicate, IOperation? readArm, IOperation? holdArm,
                out IParameterSymbol? enable, out IArrayElementReferenceOperation? element, out IParameterSymbol? previous)
            {
                enable = null; element = null; previous = null;
                if (predicate is IUnaryOperation { OperatorKind: UnaryOperatorKind.Not,
                    OperatorMethod: null, IsLifted: false } negation)
                {
                    predicate = negation.Operand;
                    (readArm, holdArm) = (holdArm, readArm);
                }
                if (predicate is not IParameterReferenceOperation condition ||
                    !booleans.Contains(condition.Parameter, SymbolEqualityComparer.Default) ||
                    readArm is not IArrayElementReferenceOperation arrayRead ||
                    arrayRead.ArrayReference is not IParameterReferenceOperation arrayRef ||
                    !SymbolEqualityComparer.Default.Equals(arrayRef.Parameter, memory) ||
                    holdArm is not IParameterReferenceOperation fallback ||
                    !bytes.Contains(fallback.Parameter, SymbolEqualityComparer.Default) ||
                    SymbolEqualityComparer.Default.Equals(fallback.Parameter, writeValueRef.Parameter)) return false;
                enable = condition.Parameter; element = arrayRead; previous = fallback.Parameter; return true;
            }

            IParameterSymbol writeEnableSymbol = writeEnableRef.Parameter;
            if (readEnable is null || readElement is null || previousValue is null ||
                SymbolEqualityComparer.Default.Equals(readEnable, writeEnableSymbol) ||
                SymbolEqualityComparer.Default.Equals(writeValue, previousValue) ||
                readElement.Type?.SpecialType != SpecialType.System_Byte ||
                writeElement.Type?.SpecialType != SpecialType.System_Byte ||
                !TryBindAddress(readElement.Indices, integers, (int)initialBytes.Length, out IParameterSymbol? readAddress, out int readMask) ||
                !TryBindAddress(writeElement.Indices, integers, (int)initialBytes.Length, out IParameterSymbol? writeAddress, out int writeMask) ||
                SymbolEqualityComparer.Default.Equals(readAddress, writeAddress))
                return Refuse("RAM controls or addresses are ambiguous, unbounded, or do not preserve byte values.", source.Path);
            if (source.Path is null || source.Path.Length == 0)
                return Refuse("RAM source path is absent.");

            HashSet<string> reserved = new HashSet<string>(StringComparer.Ordinal) { clockPort, readDataPort };
            if (reserved.Count != 2) return Refuse("Clock and read-data port names must be distinct.", source.Path);
            IParameterSymbol[] dataParameters = method.Parameters.Where(parameter =>
                !SymbolEqualityComparer.Default.Equals(parameter, memory) &&
                !SymbolEqualityComparer.Default.Equals(parameter, previousValue)).ToArray();
            if (dataParameters.Length != 5 || !dataParameters.ToHashSet(SymbolEqualityComparer.Default).SetEquals(
                    [readAddress, writeAddress, readEnable, writeEnableSymbol, writeValue]) ||
                dataParameters.Any(parameter => !reserved.Add(parameter.Name)))
                return Refuse("RAM input names collide with controls or the five bound data inputs.", source.Path);

            int addressWidth = System.Numerics.BitOperations.Log2((uint)depth);
            List<HwPortContract> ports = dataParameters.Select(parameter => new HwPortContract(parameter.Name,
                HwPortDirection.Input,
                SymbolEqualityComparer.Default.Equals(parameter, readAddress) ||
                SymbolEqualityComparer.Default.Equals(parameter, writeAddress)
                    ? (SymbolEqualityComparer.Default.Equals(parameter, readAddress) && readMask != depth - 1 ||
                       SymbolEqualityComparer.Default.Equals(parameter, writeAddress) && writeMask != depth - 1
                        ? new HwBitVectorType(32, HwSignedness.Signed)
                        : new HwBitVectorType(addressWidth)) : Type(parameter.Type),
                HwSignalKind.Data, clockPort)).ToList();
            ports.Insert(0, new(clockPort, HwPortDirection.Input, new(1), HwSignalKind.Clock, clockPort));
            ports.Add(new(readDataPort, HwPortDirection.Output, new(8), HwSignalKind.Data, clockPort));

            List<HwNode> nodes = [];
            string identityDigest = exact.SymbolDigest;
            LinePosition line = syntax.GetLocation().GetLineSpan().StartLinePosition;
            HwSourceOrigin origin = new(source.Repository, source.Commit, source.Path.Replace('\\', '/'),
                source.Assembly ?? inputs.AssemblyName,
                method.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat), method.Name,
                identityDigest, HwSourceRole.Primary, line.Line + 1, line.Character + 1,
                syntax.SpanStart, syntax.Span.Length);
            HwMemoryAccessV1[] effects = report.Blocks.SelectMany(block => block.Accesses).ToArray();
            if (effects.Length != 2 || effects.Count(access => access.Kind == HwMemoryAccessKind.Read) != 1)
                return Refuse("The executable RAM graph requires one guarded write and one read.", source.Path);
            string readId = effects.Single(access => access.Kind == HwMemoryAccessKind.Read).Id;
            string writeId = effects.Single(access => access.Kind == HwMemoryAccessKind.Write).Id;
            HwMemorySsaAccessV1 load = report.Analysis.Accesses.Single(access => access.AccessId == readId);
            HwMemorySsaAccessV1 store = report.Analysis.Accesses.Single(access => access.AccessId == writeId);
            bool readAfterWrite = load.DependencePredecessorAccessIds.Contains(writeId, StringComparer.Ordinal);
            bool writeAfterRead = store.DependencePredecessorAccessIds.Contains(readId, StringComparer.Ordinal);
            HwReadDuringWrite collision = readAfterWrite
                ? HwReadDuringWrite.NewData : HwReadDuringWrite.OldData;
            if (readAfterWrite == writeAfterRead ||
                readAfterWrite != load.ReachingWriteAccessIds.Contains(writeId, StringComparer.Ordinal) ||
                readPrecedesWrite != writeAfterRead)
                return Refuse("RAM source order and memory SSA disagree on collision behavior.", source.Path);
            BehavioralScalarType intType = new BehavioralScalarType("int", 32, true, false);
            BehavioralScalarType byteType = new BehavioralScalarType("byte", 8, false, false);
            BehavioralScalarType boolType = new BehavioralScalarType("bool", 1, false, true);
            BehavioralOrigin birOrigin = new BehavioralOrigin(source.Path, syntax.SpanStart, syntax.Span.Length);
            IParameterSymbol[] parameters = method.Parameters.Where(parameter => parameter.Ordinal != memory.Ordinal).ToArray();
            List<BehavioralInstruction> instructions = new List<BehavioralInstruction>();
            Dictionary<IParameterSymbol, string> argumentIds = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
            int order = 0;
            for (int i = 0; i < parameters.Length; i++)
            {
                IParameterSymbol parameter = parameters[i];
                BehavioralScalarType type = parameter.Type.SpecialType == SpecialType.System_Int32 ? intType :
                    parameter.Type.SpecialType == SpecialType.System_Boolean ? boolType : byteType;
                string id = "ram_arg_" + i;
                argumentIds.Add(parameter, id);
                instructions.Add(new(id, BehavioralOpcode.Argument, [], type, null, birOrigin, i));
            }
            string Address(IParameterSymbol parameter, int mask, string role)
            {
                string literal = role + "_mask";
                string address = role + "_address";
                instructions.Add(new(literal, BehavioralOpcode.Constant, [], intType, mask, birOrigin));
                instructions.Add(new(address, BehavioralOpcode.BitwiseAnd,
                    [argumentIds[parameter], literal], intType, null, birOrigin) { EffectOrder = order++ });
                return address;
            }
            string readIndex = Address(readAddress!, readMask, "read");
            string writeIndex = Address(writeAddress!, writeMask, "write");
            BehavioralMemoryRegionTarget memoryTarget = new BehavioralMemoryRegionTarget(view.Id, region.Id, byteType, depth, 0, 0)
            {
                InitialElements = initialBytes.ToArray().Select(value => (ulong)value).ToImmutableArray(),
                ReadDuringWrite = collision
            };
            BehavioralMemoryWriteOperation writeEffect = new BehavioralMemoryWriteOperation(readAfterWrite ? order : order + 1,
                "entry", memoryTarget.Id, writeIndex, 0, 1, argumentIds[writeValue])
                { GuardValueId = argumentIds[writeEnableSymbol] };
            BehavioralMemoryReadOperation readEffect = new BehavioralMemoryReadOperation(readAfterWrite ? order + 1 : order,
                "entry", memoryTarget.Id, readIndex, readAfterWrite ? 1 : 0, "ram_read_result")
                { GuardValueId = argumentIds[readEnable], HoldValueId = argumentIds[previousValue] };
            BehavioralFunctionBoundary boundary = new BehavioralFunctionBoundary(exact.SymbolDigest, source.SourceDigest!,
                parameters.Select((parameter, i) => new BehavioralFunctionParameter(i,
                    instructions[i].Type)).ToArray(),
                [new(0, readDataPort, byteType)], [new(0, "entry", readEffect.ResultValueId)],
                new("entry", [new("entry", instructions.AsReadOnly(), BehavioralTerminatorKind.Return,
                    null, null, null, [readEffect.ResultValueId])], [],
                    BehavioralFunctionEffectStatus.ExplicitStateTransition))
            {
                MemoryTargets = [memoryTarget],
                MemoryOperations = readAfterWrite ? [writeEffect, readEffect] : [readEffect, writeEffect]
            };
            // For an explicit read/hold branch keep the guarded store and its
            // bypass as CFG edges. The join consumes either the input image or
            // the updated image. Both paths then execute the same guarded read.
            if (readAfterWrite && statements[1] is IfStatementSyntax)
            {
                // Preserve the actual store and join identities from the source
                // CFG. The BIR version numbers name these exact definitions.
                HwMemoryVersionPhiV1? sourcePhi = report.Analysis.Phis.SingleOrDefault(item => item.Id == load.VersionBefore);
                string storeBlock = store.BlockId;
                if (sourcePhi is null || sourcePhi.IncomingByPredecessor.Count != 2 ||
                    !sourcePhi.IncomingByPredecessor.TryGetValue(storeBlock, out string? updated) ||
                    updated != store.VersionAfter ||
                    !sourcePhi.IncomingByPredecessor.TryGetValue("entry", out string? bypass) ||
                    bypass != store.VersionBefore || bypass != report.Analysis.EntryVersions["entry"])
                    return Refuse("Guarded RAM load requires a join of the exact store and bypass versions.", source.Path);
                string join = sourcePhi.BlockId;
                BehavioralMemoryPhi phi = new BehavioralMemoryPhi(join, memoryTarget.Id, 2,
                    ImmutableDictionary<string, int>.Empty.Add("entry", 0).Add(storeBlock, 1));
                boundary = boundary with
                {
                    Body = boundary.Body with
                    {
                        Blocks = [
                            new("entry", instructions.AsReadOnly(), BehavioralTerminatorKind.ConditionalBranch,
                                writeEffect.GuardValueId, storeBlock, join, []),
                            new(storeBlock, [], BehavioralTerminatorKind.Branch, null, join, null, []),
                            new(join, [], BehavioralTerminatorKind.Return, null, null, null, [readEffect.ResultValueId])]
                    },
                    Selectors = [new(0, join, readEffect.ResultValueId)],
                    MemoryPhis = [phi],
                    MemoryOperations = [writeEffect with { BlockId = storeBlock },
                        readEffect with { BlockId = join, InputVersion = phi.OutputVersion }]
                };
            }
            BehavioralStateTransitionProjectionResult projected = BehavioralStateTransitionEventProjector.Project(boundary);
            if (!projected.Accepted) return Refuse(projected.Refusal ?? "Memory BIR validation refused.", source.Path);
            // Physical 1R/1W is a restriction of this backend, not of the interpreter.
            BehavioralMemoryOperation[] ordered = projected.Blocks.SelectMany(block => projected.MemoryEffects(block.BlockId)).ToArray();
            if (ordered.Length != 2 ||
                (ordered[0] is BehavioralMemoryReadOperation) != (collision == HwReadDuringWrite.OldData) ||
                ordered.OfType<BehavioralMemoryReadOperation>().ToArray() is not [var physicalRead] ||
                ordered.OfType<BehavioralMemoryWriteOperation>().ToArray() is not [var physicalWrite] ||
                physicalRead.TargetId != memoryTarget.Id || physicalWrite.TargetId != memoryTarget.Id)
                return Refuse("The RAM backend requires one ordered read/write pair on one logical target.", source.Path);
            projectedBoundary = boundary;

            if (deferMaterialization)
            {
                string[] orderedInputPorts = parameters
                    .Select((parameter, ordinal) => ordinal == HoldOrdinal(boundary) ? "" : parameter.Name)
                    .ToArray();
                cyclicCapture = new(boundary, orderedInputPorts, null, origin);
                return new(true, null, []);
            }

            // Materialize the same validated memory effects and SSA address expressions.
            Dictionary<string, BehavioralInstruction> definitions = boundary.Body.Blocks.SelectMany(block => block.Instructions).ToDictionary(item => item.Result, StringComparer.Ordinal);
            string ArgumentPort(string id)
            {
                BehavioralInstruction argument = definitions[id];
                if (argument.Opcode != BehavioralOpcode.Argument || argument.ArgumentOrdinal is not int ordinal)
                    throw new InvalidOperationException("Memory BIR port must bind an exact source formal.");
                return parameters[ordinal].Name;
            }
            string Fresh(string basis)
            {
                while (!reserved.Add(basis)) basis += "_";
                return basis;
            }
            string BindMaskedAddress(string id, string role)
            {
                BehavioralInstruction operation = definitions[id];
                BehavioralInstruction constant = definitions[operation.Operands[1]];
                int mask = checked((int)constant.ConstantBits!.Value);
                string port = ArgumentPort(operation.Operands[0]);
                if (mask == depth - 1) return port;
                string constantId = Fresh(role + "_mask_constant");
                string operationId = Fresh(role + "_masked_address");
                nodes.Add(new HwConstantNode(constantId, new(32, HwSignedness.Signed),
                    Convert.ToString(mask, 2).PadLeft(32, '0'), origin));
                nodes.Add(new HwOperationNode(operationId, "and", [port, constantId],
                    new(32, HwSignedness.Signed), Origin: origin));
                return operationId;
            }
            HwMemoryContract memoryContract = new(memoryTarget.ElementCount, memoryTarget.ElementType.Width,
                1, 1, 1, memoryTarget.ReadDuringWrite, clockPort, false);
            string readAddressSignal = BindMaskedAddress(physicalRead.IndexValueId, "ram_read");
            string writeAddressSignal = BindMaskedAddress(physicalWrite.IndexValueId, "ram_write");
            string ramId = Fresh("ram_state");
            HwRam1R1WNode ram = new(ramId, memoryContract, clockPort,
                readAddressSignal, ArgumentPort(physicalRead.GuardValueId!), writeAddressSignal, ArgumentPort(physicalWrite.ValueId),
                ArgumentPort(physicalWrite.GuardValueId!), memoryTarget.InitialElements.Select(value => (byte)value).ToImmutableArray(), origin);
            nodes.Add(ram);
            nodes.Add(new HwOutputDriveNode(Fresh("ram_read_output"), readDataPort, ramId, origin));
            HwHardwareContract contract = new(semanticId, HwModuleKind.Memory, ports,
                new(1, 1, clockPort), Memory: memoryContract);
            HwModule module = new(moduleName, moduleName, ports, nodes, [], contract, origin,
                ClockDomains: [new(clockPort, HwClockEdge.Rising, null)]);
            HwDesign design = new("hwir/v0.1", module.Id, [module], toolchain, []);
            return new FailClosedHardwareIrValidator().Validate(design, cancellationToken);

            bool TryBindAddress(ImmutableArray<IOperation> indices, IParameterSymbol[] addressFormals,
                int extent, out IParameterSymbol? address, out int mask)
            {
                address = null;
                mask = -1;
                if (indices is not [var index]) return false;
                if (TryMaskedAddress(index, (ulong)extent, out address, out mask) &&
                    addressFormals.Contains(address, SymbolEqualityComparer.Default)) return true;
                if (addressHelpers is null) return false;

                int remaining = 128;
                return Summarize(index, 0, out address, out mask) && mask >= 0 && mask < extent &&
                    addressFormals.Contains(address, SymbolEqualityComparer.Default);

                bool Summarize(IOperation value, int nesting, out IParameterSymbol? parameter, out int bits)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    parameter = null;
                    bits = -1;
                    if (--remaining < 0 || nesting > 8 ||
                        !TryStripAddressMasks(ref value, out bits, IsLiteralMask))
                        return false;
                    if (value is IParameterReferenceOperation { Parameter: { RefKind: RefKind.None,
                            Type.SpecialType: SpecialType.System_Int32 } direct })
                    {
                        parameter = direct;
                        return true;
                    }
                    if (value is not IInvocationOperation { Instance: null, Type.SpecialType: SpecialType.System_Int32,
                            Arguments: [{ ArgumentKind: ArgumentKind.Explicit, Parameter: { } formal, Value: var actual }] } call ||
                        call.TargetMethod.Parameters is not [{ RefKind: RefKind.None, Type.SpecialType: SpecialType.System_Int32 } expected] ||
                        !SymbolEqualityComparer.Default.Equals(formal, expected) ||
                        !SymbolEqualityComparer.Default.Equals(actual.Type, expected.Type) ||
                        !addressHelpers.TryGetValue(call.TargetMethod, out var expression) ||
                        expression.Type?.SpecialType != SpecialType.System_Int32 ||
                        !Summarize(expression, nesting + 1, out var returnedFormal, out int helperBits) ||
                        !SymbolEqualityComparer.Default.Equals(returnedFormal, expected) ||
                        !Summarize(actual, nesting + 1, out parameter, out int actualBits))
                        return false;
                    // This is an equality of Int32 words, independent of the address range proof.
                    bits &= helperBits & actualBits;
                    return true;
                }

                // Fold only literal-derived constants so the helper proof does not
                // depend on a constant declaration outside the primary source pin.
                static bool IsLiteralMask(IOperation value) => value.DescendantsAndSelf().All(operation =>
                    operation is ILiteralOperation or IParenthesizedOperation or
                    IUnaryOperation { OperatorMethod: null } or IBinaryOperation { OperatorMethod: null } or
                    IConversionOperation { OperatorMethod: null, Conversion.IsUserDefined: false });
            }

            static ISimpleAssignmentOperation? GetWrite(IOperation? operation) => operation switch
            {
                IExpressionStatementOperation { Operation: ISimpleAssignmentOperation direct } => direct,
                IBlockOperation { Operations: [IExpressionStatementOperation
                    { Operation: ISimpleAssignmentOperation nested }] } => nested,
                _ => null
            };

            static HwBitVectorType Type(ITypeSymbol type) => type.SpecialType switch
            {
                SpecialType.System_Int32 => new(32, HwSignedness.Signed),
                SpecialType.System_Boolean => new(1),
                SpecialType.System_Byte => new(8),
                _ => throw new InvalidOperationException("Unsupported RAM input type.")
            };
        }
        catch (Exception exception) when (exception is RoslynHardwareResolutionException or
            BoundedRoslynCandidateException or ArgumentException or InvalidOperationException or
            BadImageFormatException or OverflowException or InvalidDataException or Behavioral.BehavioralExpressionRefusalException)
        {
            return Refuse(exception.Message, source?.Path);
        }
    }

    private static bool SameCfgShape(ControlFlowGraph left, ControlFlowGraph right)
    {
        if (left.Blocks.Length != right.Blocks.Length) return false;
        for (int i = 0; i < left.Blocks.Length; i++)
        {
            BasicBlock a = left.Blocks[i], b = right.Blocks[i];
            if (a.Ordinal != b.Ordinal || a.Kind != b.Kind || a.ConditionKind != b.ConditionKind ||
                a.Predecessors.Length != b.Predecessors.Length) return false;
            static int? Dest(ControlFlowBranch? edge) => edge?.Destination?.Ordinal;
            if (Dest(a.FallThroughSuccessor) != Dest(b.FallThroughSuccessor) ||
                Dest(a.ConditionalSuccessor) != Dest(b.ConditionalSuccessor) ||
                a.FallThroughSuccessor?.Semantics != b.FallThroughSuccessor?.Semantics ||
                a.ConditionalSuccessor?.Semantics != b.ConditionalSuccessor?.Semantics) return false;
        }
        return true;
    }

    private static bool IsGuardedLocalFlow(ControlFlowGraph graph, ISimpleAssignmentOperation load,
        ISimpleAssignmentOperation store, ILocalSymbol result)
    {
        // Local lifetime regions may put initialization in a separate block.
        ImmutableArray<BasicBlock> blocks = graph.Blocks;
        if (blocks.Length is not (7 or 8) || blocks.Any(block => !block.IsReachable) ||
            blocks[0].FallThroughSuccessor?.Destination is not { } init ||
            init.Operations is not [ISimpleAssignmentOperation { Target: ILocalReferenceOperation local }] ||
            !SymbolEqualityComparer.Default.Equals(local.Local, result)) return false;
        BasicBlock? readGuard = init.ConditionKind == ControlFlowConditionKind.None ? init.FallThroughSuccessor?.Destination : init;
        return readGuard is { ConditionKind: ControlFlowConditionKind.WhenFalse } &&
            (readGuard == init || readGuard.Operations.IsEmpty) &&
            readGuard.FallThroughSuccessor?.Destination is { } loadBlock &&
            IsSingleEffect(loadBlock, load) &&
            readGuard.ConditionalSuccessor?.Destination is
                { ConditionKind: ControlFlowConditionKind.WhenFalse, Operations.IsEmpty: true } writeGuard &&
            loadBlock.FallThroughSuccessor?.Destination == writeGuard &&
            writeGuard.FallThroughSuccessor?.Destination is { } storeBlock &&
            IsSingleEffect(storeBlock, store) &&
            writeGuard.ConditionalSuccessor?.Destination is
                { Operations.IsEmpty: true, BranchValue: ILocalReferenceOperation returned } join &&
            SymbolEqualityComparer.Default.Equals(returned.Local, result) &&
            storeBlock.FallThroughSuccessor?.Destination == join &&
            join.FallThroughSuccessor is { Semantics: ControlFlowBranchSemantics.Return, Destination.Kind: BasicBlockKind.Exit };

        static bool IsSingleEffect(BasicBlock block, ISimpleAssignmentOperation expected) =>
            block.ConditionKind == ControlFlowConditionKind.None &&
            block.Operations is [IExpressionStatementOperation { Operation: ISimpleAssignmentOperation actual }] &&
            actual.Syntax.Span == expected.Syntax.Span;
    }
    // Use the exact graph that established Memory SSA. Both return edges must
    // belong to the same decision after the write and its bypass have joined.
    private static bool TryReturnSelection(ControlFlowGraph graph, ISimpleAssignmentOperation write,
        out IOperation predicate, out IOperation onTrue, out IOperation onFalse)
    {
        predicate = onTrue = onFalse = null!;
        BasicBlock exit = graph.Blocks[^1];
        if (graph.Blocks.Length != 7 || graph.Blocks.Any(block => !block.IsReachable) ||
            graph.Blocks[0].FallThroughSuccessor?.Destination is not { } writeGuard ||
            writeGuard.ConditionKind != ControlFlowConditionKind.WhenFalse ||
            writeGuard.FallThroughSuccessor?.Destination is not { } writeBlock ||
            exit.Predecessors is not [var left, var right] ||
            left.Semantics != ControlFlowBranchSemantics.Return || right.Semantics != ControlFlowBranchSemantics.Return ||
            left.Source.Operations.Length != 0 || right.Source.Operations.Length != 0 ||
            left.Source.Predecessors is not [var a] || right.Source.Predecessors is not [var b] ||
            a.Source != b.Source || a.Source is not { BranchValue: { } condition } decision ||
            decision.ConditionKind is not (ControlFlowConditionKind.WhenTrue or ControlFlowConditionKind.WhenFalse) ||
            decision.ConditionalSuccessor?.Destination?.BranchValue is not { } taken ||
            decision.FallThroughSuccessor?.Destination?.BranchValue is not { } other ||
            writeGuard.ConditionalSuccessor?.Destination != decision ||
            writeBlock.FallThroughSuccessor?.Destination != decision ||
            writeBlock.ConditionKind != ControlFlowConditionKind.None ||
            decision.Predecessors.Length != 2 || writeBlock.Operations.Length != 1 ||
            graph.Blocks.SelectMany(block => block.Operations).ToArray() is not
                [IExpressionStatementOperation { Operation: ISimpleAssignmentOperation assignment }] ||
            assignment.Syntax.Span != write.Syntax.Span)
            return false;
        predicate = condition;
        (onTrue, onFalse) = decision.ConditionKind == ControlFlowConditionKind.WhenTrue
            ? (taken, other) : (other, taken);
        return true;
    }
}
