using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.Actual8080AdcPrototype;

/// <summary>
/// Diagnostic-only Roslyn probe over the byte-pinned 8080 source fixture.
/// It does not observe the emulator's production Csc invocation or establish admission.
/// </summary>
public static class RoslynAdcCfgProbe
{
    private const string ExpectedContainingType = "emu8080.Core.Ops";
    private const string ExpectedMethodName = "ADC";
    private const int MaxOperations = 512;
    private const int MaxSyntaxTextLength = 512;
    private const int MaxMethodBodyTextLength = 8192;
    private const int MaxReportBytes = 256 * 1024;
    private static readonly string FlagsOwner = "emu8080.Core.Flags";
    private static readonly string UtilsOwner = "emu8080.Core.Utils";

    private static readonly MethodSpec[] RequiredHelpers =
    [
        new("ac2", FlagsOwner, "CalcAuxCarryFlag", ["byte", "byte"], "void", IsStatic: false),
        new("ac3", FlagsOwner, "CalcAuxCarryFlag", ["byte", "byte", "byte"], "void", IsStatic: false),
        new("szpcU16", FlagsOwner, "CalcSZPC", ["ushort"], "void", IsStatic: false),
        new("zeroU16", FlagsOwner, "CalcZeroFlag", ["ushort"], "void", IsStatic: false),
        new("signU16", FlagsOwner, "CalcSignFlag", ["ushort"], "void", IsStatic: false),
        new("parityU8", FlagsOwner, "CalcParityFlag", ["byte"], "void", IsStatic: false),
        new("carryU16", FlagsOwner, "CalcCarryFlag", ["ushort"], "void", IsStatic: false),
        new("getParityU8", UtilsOwner, "GetParity", ["byte"], "bool", IsStatic: true)
    ];

    /// <summary>
    /// Validates every manifest pin, compiles the pinned C# files with locally available
    /// runtime references, binds the unique owned ADC/helper symbols, and returns bounded,
    /// deterministic JSON describing their CFG closure. Throws on any pin, binding, diagnostic,
    /// or CFG failure. Runtime references are diagnostic conveniences, not a closed SDK
    /// or actual-Csc input capture.
    /// </summary>
    public static string CreateReport(string snapshotRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotRoot);
        string root = Path.GetFullPath(snapshotRoot);
        var sourceFiles = ReadAndVerifyPinnedSources(root);
        ImmutableReferences references = CreateReferences();
        CSharpCompilation compilation = CreateCompilation("Actual8080AdcDiagnostic", sourceFiles, references.Items);

        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        if (errors.Length != 0)
            throw new InvalidOperationException("Diagnostic Roslyn compilation has errors: " + FormatDiagnostics(errors));

        IMethodSymbol adc = BindExactMethod(compilation);
        IReadOnlyDictionary<string, IMethodSymbol> symbols = BindHelperClosure(compilation, adc);
        VerifyAlphaRenameIsRejected(sourceFiles, references.Items);
        VerifyRequiredHelperRenameIsRejected(sourceFiles, references.Items, symbols);

        var methodRecords = new List<MethodRecord>();
        int operationCount = 0;
        foreach ((string key, IMethodSymbol method) in symbols.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            methodRecords.Add(CreateMethodRecord(key, method, compilation, ref operationCount));
        }
        VerifyExpectedCallEdges(methodRecords);
        VerifyExpectedOrderedEffects(methodRecords);
        VerifyParityTableBoundary(methodRecords);

        NumericSemanticsRecord numericSemantics = CreateNumericSemantics(methodRecords);

        var report = new ReportRecord(
            "actual8080-adc-roslyn-helper-closure-cfg-diagnostic-r4",
            "DiagnosticOnly/NotAdmitted",
            "PinnedFixtureSourcesOnly",
            "RuntimeMetadataReferencesIncompleteClosure",
            "ActualCsc=NotObserved;SourceToBinary=NotEstablished;U2=NotRun;BIR=NotRun;OrderedEffectIntent=DiagnosticOnly;OrderedEffectProof=NotEstablished;TypedEffectLowering=NotImplemented;ParityTable=NotLowered",
            FullSignature(adc),
            sourceFiles.Select(s => s.RelativePath).ToArray(),
            references.Description,
            "AlphaRenameADC=RefusedExpectedOwnedSymbolLookup;AlphaRenameRequiredHelper=RefusedExpectedExactHelperBinding;EffectOrder=VerifiedWithinRoslynCFGBlocksOnly;CompilerOptions=HarnessDiagnosticDefaultsOnly",
            "ParityTable=NotLowered",
            methodRecords,
            numericSemantics);

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        if (Encoding.UTF8.GetByteCount(json) > MaxReportBytes)
            throw new InvalidOperationException($"CFG report exceeds the {MaxReportBytes}-byte bound.");
        return json;
    }

    /// <summary>
    /// Recompiles one mutated source file against the same pinned fixture and reports whether
    /// its exact-symbol ordered-effect trace still satisfies the reviewed block-local contract.
    /// This is a diagnostic mutation guard, not an actual-Csc or admission check.
    /// </summary>
    public static bool OrderedEffectContractAcceptsMutation(string snapshotRoot, string relativePath,
        string mutatedSource, out string refusal)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        ArgumentNullException.ThrowIfNull(mutatedSource);
        string root = Path.GetFullPath(snapshotRoot);
        IReadOnlyList<PinnedSource> original = ReadAndVerifyPinnedSources(root);
        PinnedSource target = original.SingleOrDefault(s => string.Equals(s.RelativePath, relativePath.Replace('\\', '/'), StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"Mutation target is not a pinned C# source: {relativePath}");
        SyntaxTree mutatedTree = CSharpSyntaxTree.ParseText(mutatedSource, ParseOptions, target.RelativePath);
        PinnedSource[] sources = original.Select(s => s == target ? new PinnedSource(s.RelativePath, mutatedTree) : s).ToArray();
        ImmutableReferences references = CreateReferences();
        CSharpCompilation compilation = CreateCompilation("Actual8080AdcEffectOrderMutation", sources, references.Items);
        Diagnostic[] errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        if (errors.Length != 0)
            throw new InvalidOperationException("Ordered-effect mutation did not compile: " + FormatDiagnostics(errors));

        IMethodSymbol adc = BindExactMethod(compilation);
        IReadOnlyDictionary<string, IMethodSymbol> symbols = BindHelperClosure(compilation, adc);
        var records = new List<MethodRecord>();
        int operationCount = 0;
        foreach ((string key, IMethodSymbol method) in symbols.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            records.Add(CreateMethodRecord(key, method, compilation, ref operationCount));
        if (TryVerifyExpectedOrderedEffects(records, out refusal)) return true;
        return false;
    }

    internal static void VerifyManifest(byte[] bytes)
    {
        const string expectedManifestSha256 = "cb84bf4e7fe83fb4a3837fe3119a716baaba4ff7b7d448309e5598cc19a682e0";
        string digest = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (digest != expectedManifestSha256)
            throw new InvalidOperationException("Source snapshot manifest SHA-256 mismatch.");
    }
    private static IReadOnlyList<PinnedSource> ReadAndVerifyPinnedSources(string root)
    {
        string manifestPath = Path.Combine(root, "source-snapshot-manifest.json");
        byte[] manifestBytes = File.ReadAllBytes(manifestPath);
        VerifyManifest(manifestBytes);
        using JsonDocument manifest = JsonDocument.Parse(manifestBytes);
        var result = new List<PinnedSource>();
        foreach (JsonElement pin in manifest.RootElement.GetProperty("files").EnumerateArray())
        {
            string relative = pin.GetProperty("path").GetString() ?? throw new InvalidOperationException("Manifest path is null.");
            string full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            string contained = Path.GetRelativePath(root, full);
            if (contained == ".." || contained.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(contained))
                throw new InvalidOperationException($"Manifest path escapes snapshot root: {relative}");
            string cursor = root;
            foreach (string part in contained.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                cursor = Path.Combine(cursor, part);
                if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException($"Pinned source path contains a reparse point: {relative}");
            }

            byte[] bytes = File.ReadAllBytes(full);
            string digest = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (bytes.LongLength != pin.GetProperty("byteLength").GetInt64() || digest != pin.GetProperty("sha256").GetString())
                throw new InvalidOperationException($"Manifest pin mismatch: {relative}");
            if (relative.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                result.Add(new PinnedSource(relative.Replace('\\', '/'), CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(bytes), ParseOptions, relative)));
        }

        if (result.Count == 0 || !result.Any(s => s.RelativePath.EndsWith("/Ops.cs", StringComparison.Ordinal)))
            throw new InvalidOperationException("Pinned manifest has no C# sources or no Ops.cs.");
        return result.OrderBy(s => s.RelativePath, StringComparer.Ordinal).ToArray();
    }

    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Preview, DocumentationMode.Parse, SourceCodeKind.Regular);

    private static ImmutableReferences CreateReferences()
    {
        var paths = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        string? trusted = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
        if (!string.IsNullOrWhiteSpace(trusted))
            foreach (string path in trusted.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                if (File.Exists(path) && !IsEmulatorAssembly(path)) paths.Add(Path.GetFullPath(path));

        var names = new List<string>();
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.IsDynamic || assembly.GetName().Name == "emu8080.Core") continue;
            try
            {
                string path = assembly.Location;
                if (!string.IsNullOrEmpty(path) && File.Exists(path) && !IsEmulatorAssembly(path))
                {
                    paths.Add(Path.GetFullPath(path));
                    names.Add(assembly.GetName().Name ?? Path.GetFileName(path));
                }
            }
            catch (NotSupportedException) { }
        }

        if (paths.Count == 0) throw new InvalidOperationException("No local runtime metadata references are available.");
        MetadataReference[] items = paths.Select(p => MetadataReference.CreateFromFile(p)).ToArray();
        return new ImmutableReferences(items, "Local TPA + already-loaded assemblies; non-hermetic, closure incomplete; loaded=" + string.Join(',', names.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)));
    }

    private static bool IsEmulatorAssembly(string path) =>
        string.Equals(Path.GetFileNameWithoutExtension(path), "emu8080.Core", StringComparison.OrdinalIgnoreCase);

    private static CSharpCompilation CreateCompilation(string name, IReadOnlyList<PinnedSource> sources, IReadOnlyList<MetadataReference> references) =>
        CSharpCompilation.Create(name, sources.Select(s => s.Tree), references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Debug, allowUnsafe: true));

    private static IMethodSymbol BindExactMethod(CSharpCompilation compilation)
    {
        INamedTypeSymbol? owner = compilation.GetTypeByMetadataName(ExpectedContainingType);
        if (owner is null) throw new InvalidOperationException("Containing type emu8080.Core.Ops is missing or ambiguous.");
        IMethodSymbol[] candidates = owner.GetMembers(ExpectedMethodName).OfType<IMethodSymbol>().Where(IsExactAdc).ToArray();
        if (candidates.Length != 1)
            throw new InvalidOperationException($"Expected exactly one owned ADC(Memory,Cpu,byte,byte):byte method; found {candidates.Length}.");
        return candidates[0];
    }

    private static IReadOnlyDictionary<string, IMethodSymbol> BindHelperClosure(CSharpCompilation compilation, IMethodSymbol adc)
    {
        var bound = new SortedDictionary<string, IMethodSymbol>(StringComparer.Ordinal)
        {
            ["adc"] = adc
        };
        foreach (MethodSpec spec in RequiredHelpers)
        {
            IMethodSymbol[] candidates = FindExactMethods(compilation, spec);
            if (candidates.Length != 1)
                throw new InvalidOperationException($"Expected exactly one helper {spec.Key} {spec.DisplaySignature}; found {candidates.Length}.");
            bound.Add(spec.Key, candidates[0]);
        }
        return bound;
    }

    private static IMethodSymbol[] FindExactMethods(CSharpCompilation compilation, MethodSpec spec)
    {
        INamedTypeSymbol? owner = compilation.GetTypeByMetadataName(spec.Owner);
        if (owner is null) return [];
        return owner.GetMembers(spec.Name).OfType<IMethodSymbol>().Where(m => IsExactMethod(m, spec)).ToArray();
    }

    private static bool IsExactMethod(IMethodSymbol method, MethodSpec spec) =>
        method.MethodKind == MethodKind.Ordinary && method.IsStatic == spec.IsStatic &&
        method.ReturnType.ToDisplayString() == spec.ReturnType && method.Parameters.Length == spec.ParameterTypes.Length &&
        method.Parameters.Select(p => p.Type.ToDisplayString()).SequenceEqual(spec.ParameterTypes, StringComparer.Ordinal);

    private static string FullSignature(IMethodSymbol method) =>
        method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) + ": " + method.ReturnType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);

    private static MethodRecord CreateMethodRecord(string key, IMethodSymbol method, CSharpCompilation compilation, ref int operationCount)
    {
        SyntaxNode declaration = method.DeclaringSyntaxReferences.Single().GetSyntax();
        SemanticModel model = compilation.GetSemanticModel(declaration.SyntaxTree, ignoreAccessibility: false);
        if (model.GetDeclaredSymbol(declaration) is not IMethodSymbol declared || !SymbolEqualityComparer.Default.Equals(declared, method))
            throw new InvalidOperationException($"Declared symbol does not match exact helper binding: {FullSignature(method)}");
        if (model.GetOperation(declaration) is not IMethodBodyOperation body)
            throw new InvalidOperationException($"Roslyn did not produce an IMethodBodyOperation for {FullSignature(method)}.");

        ControlFlowGraph cfg;
        try { cfg = ControlFlowGraph.Create(body); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        { throw new InvalidOperationException($"Roslyn could not create CFG for {FullSignature(method)}.", ex); }

        var blocks = new List<BlockRecord>();
        foreach (BasicBlock block in cfg.Blocks)
        {
            var operations = new List<OperationRecord>();
            foreach (IOperation operation in block.Operations)
                AddOperationTree(operation, operations, ref operationCount);
            var branchOperations = new List<OperationRecord>();
            if (block.BranchValue is not null)
                AddOperationTree(block.BranchValue, branchOperations, ref operationCount);

            blocks.Add(new BlockRecord(block.Ordinal, block.Kind.ToString(),
                block.Predecessors.Select(p => p.Source.Ordinal).Order().ToArray(),
                block.FallThroughSuccessor?.Destination?.Ordinal,
                block.ConditionalSuccessor?.Destination?.Ordinal,
                block.ConditionKind.ToString(), operations, branchOperations));
        }

        string bodyText = declaration.ToFullString();
        if (bodyText.Length > MaxMethodBodyTextLength)
            throw new InvalidOperationException($"Method declaration exceeds the {MaxMethodBodyTextLength}-character bound: {FullSignature(method)}");
        string? boundary = key == "getParityU8" ? "ParityTable=NotLowered" : null;
        var edges = blocks.SelectMany(b => b.Operations.Concat(b.BranchOperations)
            .Where(o => o.InvocationSymbol is not null)
            .Select(o => new InvocationEdgeRecord(b.Ordinal, o.SequenceInBlock, o.InvocationSymbol!))).ToArray();
        OperationRecord[] numericOperations = blocks.SelectMany(b => b.Operations.Concat(b.BranchOperations))
            .Where(o => o.NumericKind is not null).ToArray();
        IReadOnlyList<OrderedEffectIntentRecord> effectTrace = CreateOrderedEffectTrace(cfg);
        return new MethodRecord(key, FullSignature(method), bodyText, boundary, blocks, edges, numericOperations,
            "BlockOrdinalThenRootOperationOrder;CFGBlocksMayBeMutuallyExclusive", effectTrace);
    }

    private static IReadOnlyList<OrderedEffectIntentRecord> CreateOrderedEffectTrace(ControlFlowGraph cfg)
    {
        var effects = new List<OrderedEffectIntentRecord>();
        foreach (BasicBlock block in cfg.Blocks)
        {
            int eventOrdinal = 0;
            for (int statementOrdinal = 0; statementOrdinal < block.Operations.Length; statementOrdinal++)
            {
                IOperation root = block.Operations[statementOrdinal];
                IOperation statement = root is IExpressionStatementOperation expressionStatement
                    ? expressionStatement.Operation
                    : root;
                if (TryCreateEffect(statement, block.Ordinal, statementOrdinal, eventOrdinal, out OrderedEffectIntentRecord? effect))
                {
                    effects.Add(effect!);
                    eventOrdinal++;
                    continue;
                }

                // Preserve unfamiliar nested effects as explicit non-lowered events rather than
                // silently treating them as pure. The current ADC/helper slice has no such node.
                foreach (IOperation nested in statement.DescendantsAndSelf().Skip(1))
                {
                    if (!IsEffectOperation(nested)) continue;
                    effects.Add(new OrderedEffectIntentRecord(block.Ordinal, statementOrdinal, eventOrdinal++,
                        "UnsupportedNestedEffect", GetTargetKind(nested), GetTargetSymbol(nested),
                        nested.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
                        nested.Syntax.ToString(), nested is IInvocationOperation invocation ? FullSignature(invocation.TargetMethod) : null,
                        nested is IInvocationOperation nestedInvocation ? CaptureArguments(nestedInvocation) : [],
                        "NotLowered:NestedEvaluationOrderNotEstablished"));
                }
            }
        }
        return effects;
    }

    private static bool TryCreateEffect(IOperation operation, int blockOrdinal, int statementOrdinal,
        int eventOrdinal, out OrderedEffectIntentRecord? effect)
    {
        if (operation is IInvocationOperation invocation)
        {
            effect = new OrderedEffectIntentRecord(blockOrdinal, statementOrdinal, eventOrdinal,
                "Invocation", "CallTarget", FullSignature(invocation.TargetMethod),
                invocation.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
                invocation.Syntax.ToString(), FullSignature(invocation.TargetMethod), CaptureArguments(invocation),
                "NotLowered:CallEffectsRequireOrderedEffectModel");
            return true;
        }

        if (operation is ISimpleAssignmentOperation assignment)
        {
            effect = new OrderedEffectIntentRecord(blockOrdinal, statementOrdinal, eventOrdinal,
                "Assignment", GetTargetKind(assignment.Target), GetTargetSymbol(assignment.Target),
                assignment.Target.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
                assignment.Syntax.ToString(), null, [], "NotLowered:StateWriteSemanticsNotImplemented");
            return true;
        }

        if (operation is ICompoundAssignmentOperation compound)
        {
            effect = new OrderedEffectIntentRecord(blockOrdinal, statementOrdinal, eventOrdinal,
                "CompoundAssignment", GetTargetKind(compound.Target), GetTargetSymbol(compound.Target),
                compound.Target.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
                compound.Syntax.ToString(), null, [], "NotLowered:ReadModifyWriteSemanticsNotImplemented");
            return true;
        }

        if (operation is IIncrementOrDecrementOperation increment)
        {
            effect = new OrderedEffectIntentRecord(blockOrdinal, statementOrdinal, eventOrdinal,
                "IncrementOrDecrement", GetTargetKind(increment.Target), GetTargetSymbol(increment.Target),
                increment.Target.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
                increment.Syntax.ToString(), null, [], "NotLowered:IncrementSemanticsNotImplemented");
            return true;
        }

        effect = null;
        return false;
    }

    private static string GetTargetKind(IOperation operation) => operation switch
    {
        ILocalReferenceOperation => "Local",
        IParameterReferenceOperation => "Parameter",
        IFieldReferenceOperation => "Field",
        IPropertyReferenceOperation => "Property",
        IArrayElementReferenceOperation => "ArrayElement",
        _ => "UnknownTarget"
    };

    private static string GetTargetSymbol(IOperation operation) => operation switch
    {
        ILocalReferenceOperation local => local.Local.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
        IParameterReferenceOperation parameter => parameter.Parameter.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
        IFieldReferenceOperation field => field.Field.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
        IPropertyReferenceOperation property => property.Property.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
        IArrayElementReferenceOperation array => array.Syntax.ToString(),
        _ => operation.Syntax.ToString()
    };

    private static bool IsEffectOperation(IOperation operation) => operation is IInvocationOperation or
        ISimpleAssignmentOperation or ICompoundAssignmentOperation or IIncrementOrDecrementOperation;

    private static IReadOnlyList<OrderedArgumentRecord> CaptureArguments(IInvocationOperation invocation) =>
        invocation.Arguments.OrderBy(a => a.Parameter?.Ordinal ?? int.MaxValue)
            .Select((argument, ordinal) => new OrderedArgumentRecord(ordinal,
                argument.Parameter?.Name,
                argument.Parameter?.Type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
                argument.Value.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
                argument.Value.Syntax.ToString(), argument.ArgumentKind.ToString(), argument.Parameter?.RefKind.ToString(),
                DescribeConversions(argument.Value)))
            .ToArray();

    private static string DescribeConversions(IOperation value) => string.Join(";", value.DescendantsAndSelf()
        .OfType<IConversionOperation>()
        .Select(conversion => $"{conversion.Operand.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) ?? "?"}->{conversion.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) ?? "?"}:implicit={conversion.IsImplicit}:checked={conversion.IsChecked}"));

    private static NumericSemanticsRecord CreateNumericSemantics(IReadOnlyList<MethodRecord> methods)
    {
        MethodRecord adc = methods.Single(m => m.Key == "adc");
        string[] operations = adc.NumericOperations.Select(DescribeNumericOperation).ToArray();
        bool bytePromotion = adc.NumericOperations.Any(o => o.NumericKind == "Binary" &&
            o.Operator == "Add" && o.Syntax == "a + b" && o.LeftOperandType == "int" && o.RightOperandType == "int" && o.Type == "int");
        bool ushortConversion = adc.NumericOperations.Any(o => o.NumericKind == "Conversion" &&
            o.Syntax == "(ushort)(a + b)" && o.OperandType == "int" && o.Type == "ushort" && o.IsImplicit == false);
        bool resultNarrowing = adc.NumericOperations.Any(o => o.NumericKind == "Conversion" &&
            o.Syntax == "(byte)(result & 0xff)" && o.OperandType == "int" && o.Type == "byte" && o.IsImplicit == false);
        bool carryIncrement = adc.NumericOperations.Any(o => o.Syntax == "result++" &&
            o.NumericKind is "IncrementOrDecrement" or "CompoundAssignment" && o.Type == "ushort");
        return new NumericSemanticsRecord(
            bytePromotion ? "Observed:byteOperandsPromotedToInt32" : "NotObserved",
            ushortConversion ? "Observed:explicitInt32ToUInt16" : "NotObserved",
            carryIncrement ? "Observed:UInt16CarryIncrement" : "NotObserved",
            resultNarrowing ? "Observed:explicitInt32ToByteAfterMask" : "NotObserved",
            "NotEstablished:CompilerOptionsNotCapturedByDiagnosticCompilation",
            "OperationCheckedFlags=DiagnosticCompilationOptionsOnly;ActualCscOptions=NotObserved",
            operations);
    }

    private static string DescribeNumericOperation(OperationRecord operation) =>
        $"{operation.NumericKind}:{operation.Syntax}:left={operation.LeftOperandType ?? "-"}:right={operation.RightOperandType ?? "-"}:operand={operation.OperandType ?? "-"}:result={operation.Type ?? "-"}:operator={operation.Operator ?? "-"}:implicit={operation.IsImplicit?.ToString() ?? "-"}:checked={operation.IsChecked?.ToString() ?? "-"}:conversion={operation.Conversion ?? "-"}";

    private static void VerifyExpectedCallEdges(IReadOnlyList<MethodRecord> methods)
    {
        var expected = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["adc"] = ["emu8080.Core.Flags.CalcAuxCarryFlag(byte, byte): void", "emu8080.Core.Flags.CalcAuxCarryFlag(byte, byte, byte): void", "emu8080.Core.Flags.CalcSZPC(ushort): void"],
            ["szpcU16"] = ["emu8080.Core.Flags.CalcZeroFlag(ushort): void", "emu8080.Core.Flags.CalcSignFlag(ushort): void", "emu8080.Core.Flags.CalcParityFlag(byte): void", "emu8080.Core.Flags.CalcCarryFlag(ushort): void"],
            ["parityU8"] = ["emu8080.Core.Utils.GetParity(byte): bool"]
        };
        foreach (MethodRecord method in methods)
        {
            string[] actual = method.InvocationEdges.Select(e => e.TargetSignature).Order(StringComparer.Ordinal).ToArray();
            string[] wanted = expected.GetValueOrDefault(method.Key, []).Order(StringComparer.Ordinal).ToArray();
            if (!actual.SequenceEqual(wanted, StringComparer.Ordinal))
                throw new InvalidOperationException($"Unexpected invocation closure for {method.Symbol}: expected [{string.Join("; ", wanted)}], found [{string.Join("; ", actual)}].");
        }
    }

    private static void VerifyExpectedOrderedEffects(IReadOnlyList<MethodRecord> methods)
    {
        if (!TryVerifyExpectedOrderedEffects(methods, out string refusal))
            throw new InvalidOperationException("Expected ADC ordered-effect intent trace was not observed: " + refusal);
    }

    private static bool TryVerifyExpectedOrderedEffects(IReadOnlyList<MethodRecord> methods, out string refusal)
    {
        MethodRecord adc = methods.Single(m => m.Key == "adc");
        bool IsCall(OrderedEffectIntentRecord e, string suffix) => e.Kind == "Invocation" &&
            e.InvocationSymbol is not null && e.InvocationSymbol.EndsWith(suffix, StringComparison.Ordinal);
        bool IsIncrement(OrderedEffectIntentRecord e, string symbolSuffix) => e.Kind == "IncrementOrDecrement" &&
            e.TargetSymbol.EndsWith(symbolSuffix, StringComparison.Ordinal);

        OrderedEffectIntentRecord[] block2 = adc.EffectTrace.Where(e => e.BlockOrdinal == 2).OrderBy(e => e.StatementOrdinal).ToArray();
        OrderedEffectIntentRecord[] block3 = adc.EffectTrace.Where(e => e.BlockOrdinal == 3).OrderBy(e => e.StatementOrdinal).ToArray();
        OrderedEffectIntentRecord[] block4 = adc.EffectTrace.Where(e => e.BlockOrdinal == 4).OrderBy(e => e.StatementOrdinal).ToArray();
        if (block2.Length != 2 || !IsIncrement(block2[0], "result") || !IsCall(block2[1], "CalcAuxCarryFlag(byte, byte, byte): void") ||
            block3.Length != 1 || !IsCall(block3[0], "CalcAuxCarryFlag(byte, byte): void") ||
            block4.Length != 2 || !IsCall(block4[0], "CalcSZPC(ushort): void") || !IsIncrement(block4[1], "ProgramCounter"))
        {
            refusal = "ADC CFG block-local sequence differs from result increment → carry-specific helper → merged SZPC helper → PC increment.";
            return false;
        }

        MethodRecord szpc = methods.Single(m => m.Key == "szpcU16");
        string[] actualCalls = szpc.EffectTrace.Where(e => e.Kind == "Invocation").Select(e => e.InvocationSymbol!).ToArray();
        string[] expectedCalls =
        [
            "emu8080.Core.Flags.CalcZeroFlag(ushort): void",
            "emu8080.Core.Flags.CalcSignFlag(ushort): void",
            "emu8080.Core.Flags.CalcParityFlag(byte): void",
            "emu8080.Core.Flags.CalcCarryFlag(ushort): void"
        ];
        if (!actualCalls.SequenceEqual(expectedCalls, StringComparer.Ordinal))
        {
            refusal = "CalcSZPC helper call order differs from Zero → Sign → Parity → Carry.";
            return false;
        }

        foreach (string key in new[] { "ac2", "ac3", "zeroU16", "signU16", "parityU8", "carryU16" })
        {
            MethodRecord helper = methods.Single(m => m.Key == key);
            OrderedEffectIntentRecord[] writes = helper.EffectTrace.Where(e => e.Kind == "Assignment").ToArray();
            if (writes.Length != 1 || writes[0].TargetKind != "Property" ||
                !writes[0].TargetSymbol.StartsWith("emu8080.Core.Flags.", StringComparison.Ordinal))
            {
                refusal = $"Helper {helper.Symbol} no longer contains one exact flag-property write.";
                return false;
            }
        }

        refusal = string.Empty;
        return true;
    }

    private static void VerifyParityTableBoundary(IReadOnlyList<MethodRecord> methods)
    {
        MethodRecord parity = methods.Single(m => m.Key == "getParityU8");
        OperationRecord[] operations = parity.Blocks.SelectMany(b => b.Operations.Concat(b.BranchOperations)).ToArray();
        OperationRecord[] arrayAccesses = operations
            .Where(o => o.Kind == OperationKind.ArrayElementReference.ToString()).ToArray();
        // Roslyn represents the element access and its array expression as separate
        // IOperations, so the exact field symbol is on a descendant FieldReference,
        // not necessarily on the ArrayElementReference record itself.
        string[] tableReferences = operations.Where(o => o.FieldSymbol is not null).Select(o => o.FieldSymbol!).ToArray();
        if (arrayAccesses.Length != 1 || tableReferences.Length != 1 || tableReferences[0] != "emu8080.Core.Utils.ParityTable")
            throw new InvalidOperationException("GetParity no longer resolves to the exact ParityTable array boundary.");
    }

    private static void VerifyRequiredHelperRenameIsRejected(IReadOnlyList<PinnedSource> sources,
        IReadOnlyList<MetadataReference> references, IReadOnlyDictionary<string, IMethodSymbol> bound)
    {
        MethodSpec spec = RequiredHelpers.Single(s => s.Key == "szpcU16");
        SyntaxNode declaration = bound[spec.Key].DeclaringSyntaxReferences.Single().GetSyntax();
        if (declaration is not MethodDeclarationSyntax methodDeclaration)
            throw new InvalidOperationException("Required helper rename mutation did not locate a method declaration.");
        PinnedSource ownerSource = sources.Single(s => s.Tree == declaration.SyntaxTree);
        SyntaxTree renamedTree = ownerSource.Tree.WithRootAndOptions(
            ownerSource.Tree.GetRoot().ReplaceToken(methodDeclaration.Identifier,
                SyntaxFactory.Identifier(methodDeclaration.Identifier.LeadingTrivia, "CalcSZPC_Renamed", methodDeclaration.Identifier.TrailingTrivia)), ParseOptions);
        PinnedSource[] mutated = sources.Select(s => s == ownerSource ? new PinnedSource(s.RelativePath, renamedTree) : s).ToArray();
        CSharpCompilation negative = CreateCompilation("Actual8080AdcHelperRenameNegative", mutated, references);
        if (FindExactMethods(negative, spec).Length != 0)
            throw new InvalidOperationException("Required helper rename negative check unexpectedly rebound CalcSZPC(ushort).");
    }

    private static bool IsExactAdc(IMethodSymbol method) =>
        method.MethodKind == MethodKind.Ordinary && method.IsStatic && method.DeclaredAccessibility == Accessibility.Private &&
        method.ReturnType.SpecialType == SpecialType.System_Byte && method.Parameters.Length == 4 &&
        IsNamedType(method.Parameters[0].Type, "emu8080.Core.Memory") &&
        IsNamedType(method.Parameters[1].Type, "emu8080.Core.Cpu") &&
        method.Parameters[2].Type.SpecialType == SpecialType.System_Byte &&
        method.Parameters[3].Type.SpecialType == SpecialType.System_Byte;

    private static bool IsNamedType(ITypeSymbol type, string fullName) =>
        type is INamedTypeSymbol named && named.ToDisplayString() == fullName;

    private static void VerifyAlphaRenameIsRejected(IReadOnlyList<PinnedSource> sources, IReadOnlyList<MetadataReference> references)
    {
        PinnedSource ops = sources.Single(s => s.RelativePath.EndsWith("/Ops.cs", StringComparison.Ordinal));
        MethodDeclarationSyntax[] declarations = ops.Tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(m => m.Identifier.ValueText == ExpectedMethodName && m.ParameterList.Parameters.Count == 4).ToArray();
        if (declarations.Length != 1) throw new InvalidOperationException("Alpha-rename mutation could not identify one ADC declaration.");
        MethodDeclarationSyntax target = declarations[0];
        SyntaxTree mutatedOps = ops.Tree.WithRootAndOptions(ops.Tree.GetRoot().ReplaceToken(target.Identifier, SyntaxFactory.Identifier(target.Identifier.LeadingTrivia, "ADC_Renamed", target.Identifier.TrailingTrivia)), ParseOptions);
        var mutated = sources.Select(s => s == ops ? new PinnedSource(s.RelativePath, mutatedOps) : s).ToArray();
        CSharpCompilation negative = CreateCompilation("Actual8080AdcAlphaRenameNegative", mutated, references);
        INamedTypeSymbol? owner = negative.GetTypeByMetadataName(ExpectedContainingType);
        int exactCount = owner?.GetMembers(ExpectedMethodName).OfType<IMethodSymbol>().Count(IsExactAdc) ?? 0;
        if (exactCount != 0) throw new InvalidOperationException("Alpha-rename negative check unexpectedly bound the renamed ADC method.");
    }

    private static void AddOperationTree(IOperation root, List<OperationRecord> target, ref int total)
    {
        foreach (IOperation operation in root.DescendantsAndSelf())
        {
            if (++total > MaxOperations) throw new InvalidOperationException($"ADC CFG exceeds the {MaxOperations}-operation bound.");
            string syntax = operation.Syntax.ToString();
            if (syntax.Length > MaxSyntaxTextLength) syntax = syntax[..MaxSyntaxTextLength];
            string? invoked = operation is IInvocationOperation invocation ? FullSignature(invocation.TargetMethod) : null;
            string? fieldSymbol = operation is IFieldReferenceOperation field
                ? field.Field.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)
                : null;
            string? numericKind = null;
            string? operandType = null;
            string? leftOperandType = null;
            string? rightOperandType = null;
            string? operatorKind = null;
            bool? isImplicit = null;
            bool? isChecked = null;
            string? conversion = null;
            if (operation is IConversionOperation conversionOperation)
            {
                numericKind = "Conversion";
                operandType = conversionOperation.Operand.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
                isImplicit = conversionOperation.IsImplicit;
                isChecked = conversionOperation.IsChecked;
                CommonConversion c = conversionOperation.Conversion;
                conversion = c.IsIdentity ? "Identity" : c.IsNumeric ? "Numeric" : c.IsReference ? "Reference" : c.IsNullable ? "Nullable" : c.Exists ? "Other" : "None";
            }
            else if (operation is IBinaryOperation binary)
            {
                numericKind = "Binary";
                leftOperandType = binary.LeftOperand.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
                rightOperandType = binary.RightOperand.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
                operatorKind = binary.OperatorKind.ToString();
                isChecked = binary.IsChecked;
            }
            else if (operation is IIncrementOrDecrementOperation increment)
            {
                numericKind = "IncrementOrDecrement";
                operandType = increment.Target.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
                operatorKind = increment.Kind.ToString();
                isChecked = increment.IsChecked;
            }
            else if (operation is ICompoundAssignmentOperation compound)
            {
                numericKind = "CompoundAssignment";
                operandType = compound.Target.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
                leftOperandType = compound.Target.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
                rightOperandType = compound.Value.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
                operatorKind = compound.OperatorKind.ToString();
                isChecked = compound.IsChecked;
            }
            target.Add(new OperationRecord(target.Count, operation.Kind.ToString(),
                operation.Type?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat), syntax, invoked, fieldSymbol,
                numericKind, operandType, leftOperandType, rightOperandType, operatorKind, isImplicit, isChecked, conversion));
        }
    }

    private static string FormatDiagnostics(IEnumerable<Diagnostic> diagnostics) =>
        string.Join(" | ", diagnostics.Take(8).Select(d => d.ToString()));

    private sealed record PinnedSource(string RelativePath, SyntaxTree Tree);
    private sealed record ImmutableReferences(IReadOnlyList<MetadataReference> Items, string Description);
    private sealed record ReportRecord(string Schema, string Status, string SourceBinding, string ReferenceClosure,
        string Scope, string OwnedSymbol, IReadOnlyList<string> PinnedSources, string ReferenceDescription,
        string NegativeChecks, string TableBoundary, IReadOnlyList<MethodRecord> Methods, NumericSemanticsRecord NumericSemantics);
    private sealed record MethodSpec(string Key, string Owner, string Name, string[] ParameterTypes, string ReturnType, bool IsStatic)
    {
        public string DisplaySignature => $"{Owner}.{Name}({string.Join(", ", ParameterTypes)}): {ReturnType}";
    }
    private sealed record MethodRecord(string Key, string Symbol, string Declaration, string? Boundary,
        IReadOnlyList<BlockRecord> Blocks, IReadOnlyList<InvocationEdgeRecord> InvocationEdges,
        IReadOnlyList<OperationRecord> NumericOperations, string EffectOrdering,
        IReadOnlyList<OrderedEffectIntentRecord> EffectTrace);
    private sealed record NumericSemanticsRecord(string BytePromotion, string UshortConversion, string CarryIncrement,
        string ResultNarrowing, string ProgramCounterIncrementOverflow, string CheckedFlagScope,
        IReadOnlyList<string> Operations);
    private sealed record InvocationEdgeRecord(int BlockOrdinal, int SequenceInBlock, string TargetSignature);
    private sealed record BlockRecord(int Ordinal, string Kind, int[] Predecessors, int? FallThroughDestination,
        int? ConditionalDestination, string ConditionKind, IReadOnlyList<OperationRecord> Operations,
        IReadOnlyList<OperationRecord> BranchOperations);
    private sealed record OperationRecord(int SequenceInBlock, string Kind, string? Type, string Syntax,
        string? InvocationSymbol, string? FieldSymbol, string? NumericKind, string? OperandType,
        string? LeftOperandType, string? RightOperandType, string? Operator, bool? IsImplicit,
        bool? IsChecked, string? Conversion);
    private sealed record OrderedArgumentRecord(int Ordinal, string? ParameterName, string? ParameterType,
        string? ValueType, string ValueSyntax, string ArgumentKind, string? RefKind, string ConversionPath);
    private sealed record OrderedEffectIntentRecord(int BlockOrdinal, int StatementOrdinal, int EventOrdinal,
        string Kind, string TargetKind, string TargetSymbol, string? TargetType, string Syntax,
        string? InvocationSymbol, IReadOnlyList<OrderedArgumentRecord> Arguments, string LoweringStatus);
}
