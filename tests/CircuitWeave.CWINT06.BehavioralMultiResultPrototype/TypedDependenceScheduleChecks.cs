using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.Verification.Scheduling;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Source-pinned dependence extraction and certificate cross-check; not a scheduler.</summary>
internal static class TypedDependenceScheduleChecks
{
    private static readonly string SourcePin = "0d8803a9b79e1ef71ef2ea84ac304a46e99799f5d95f775e6bd5d6b784bb2efd";
    private const string ExactSymbol = "M:Fixture.Accumulate(System.UInt16@,System.Byte)";
    private const string StateTargetId = "fixture.state";
    private static readonly BehavioralScalarType Byte = new("byte", 8, false, false);
    private static readonly BehavioralScalarType Int32 = new("int", 32, true, false);
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);
    private const int FixtureEffectOrderMinimumSeparationCycles = 1; // Profile input; never inferred from C# order.

    private sealed record DeclaredScheduleOperation(string Id, int ModelOperationOrder,
        int SourceStatementOrdinal, int ResultLatencyCycles, long CombinationalDelayPicoseconds);

    private sealed record Extraction(BehavioralEffectTransitionPrototype Model, string SourceSha256,
        string SourceSymbol, ImmutableArray<ScheduleOperationProfile> Operations,
        ImmutableArray<ScheduleDependence> Dependences);

    public static void Run()
    {
        const string source = """
            public static class Fixture
            {
                public static ushort Accumulate(ref ushort state, byte delta)
                {
                    ushort before = state;
                    byte low = unchecked((byte)before);
                    int lowInt = unchecked((int)low);
                    int deltaInt = unchecked((int)delta);
                    int sum = unchecked(lowInt + deltaInt);
                    state = unchecked((ushort)sum);
                    return state;
                }
            }
            """;
        CSharpCompilation compilation = Compile(source, "R50TypedDependenceFixture");
        IMethodSymbol method = compilation.GetTypeByMetadataName("Fixture")!.GetMembers("Accumulate")
            .OfType<IMethodSymbol>().Single();
        string sourceSha = SemanticSha(method);
        Require(sourceSha == SourcePin && method.GetDocumentationCommentId() == ExactSymbol &&
            method.IsStatic && method.Parameters.Length == 2 && method.Parameters[0].RefKind == RefKind.Ref &&
            method.Parameters[0].Type.SpecialType == SpecialType.System_UInt16 &&
            method.Parameters[1].RefKind == RefKind.None && method.Parameters[1].Type.SpecialType == SpecialType.System_Byte &&
            method.ReturnType.SpecialType == SpecialType.System_UInt16 &&
            !compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error),
            "Exact source, symbol, signature or compilation pin changed.");
        Require(HasExactSourceOperations(compilation, method),
            "Source statements failed the explicit straight-line Roslyn operation-shape binding.");

        BehavioralEffectTransitionPrototype model = CreateTypedTransition();
        BehavioralEffectValidationResult validation = new BehavioralEffectTransitionPrototypeValidator().Validate(model);
        Require(validation.Valid, "Typed source-paired transition fixture refused: " + validation.Refusal);
        DeclaredScheduleOperation[] declared = DeclaredOperations();
        Require(TryExtract(compilation, method, model, declared, out Extraction? extraction, out string? refusal),
            "Typed dependence extraction refused: " + refusal);
        BehavioralEffectOperation[] swappedAddOperands = [.. model.Paths[0].Operations];
        swappedAddOperands[4] = ((BehavioralEffectCompute)swappedAddOperands[4]) with
            { OperandValueIds = ["value.delta.i32", "value.low.i32"] };
        Require(!TryExtract(compilation, method, model with
            { Paths = [model.Paths[0] with { Operations = swappedAddOperands }] }, declared, out _, out _),
            "typed Add operands swapped against source binding were admitted.");

        ScheduleDependence[] independentlyExpected =
        [
            new(ScopedId("op.state.read.v0"), ScopedId("op.convert.low.u8"), 0, 0, ScheduleDependenceKind.Value),
            new(ScopedId("op.convert.low.u8"), ScopedId("op.convert.low.i32"), 0, 0, ScheduleDependenceKind.Value),
            new(ScopedId("op.convert.low.i32"), ScopedId("op.add.sum.i32"), 0, 0, ScheduleDependenceKind.Value),
            new(ScopedId("op.convert.delta.i32"), ScopedId("op.add.sum.i32"), 0, 0, ScheduleDependenceKind.Value),
            new(ScopedId("op.add.sum.i32"), ScopedId("op.convert.next.u16"), 0, 0, ScheduleDependenceKind.Value),
            new(ScopedId("op.convert.next.u16"), ScopedId("op.state.write.v0-v1"), 0, 0, ScheduleDependenceKind.Value),
            new(ScopedId("op.state.read.v0"), ScopedId("op.state.write.v0-v1"), FixtureEffectOrderMinimumSeparationCycles, 0,
                ScheduleDependenceKind.EffectOrder),
            new(ScopedId("op.state.write.v0-v1"), ScopedId("op.state.read.v1"), FixtureEffectOrderMinimumSeparationCycles, 0,
                ScheduleDependenceKind.EffectOrder)
        ];
        Require(extraction!.Dependences.SequenceEqual(independentlyExpected),
            "Extracted edge manifest differs from the independently declared SSA/effect-order edges.");
        Require(ProjectionMatches(compilation, method, model, declared, extraction),
            "Exact extracted manifest failed independent source/model/profile recomputation.");

        ScheduleProblemInput problem = new("diagnostic.fixture.clock", 500, null,
            extraction.Operations, extraction.Dependences, ImmutableArray<ScheduleResourceCapacity>.Empty);
        ScheduleAssignment[] assignments =
        [
            new(ScopedId("op.state.read.v0"), 0, null, null),
            new(ScopedId("op.convert.low.u8"), 0, null, null),
            new(ScopedId("op.convert.low.i32"), 0, null, null),
            new(ScopedId("op.convert.delta.i32"), 0, null, null),
            new(ScopedId("op.add.sum.i32"), 0, null, null),
            new(ScopedId("op.convert.next.u16"), 0, null, null),
            new(ScopedId("op.state.write.v0-v1"), 1, null, null),
            new(ScopedId("op.state.read.v1"), 2, null, null)
        ];
        ScheduleCertificate certificate = new(problem.ComputeDigest(), ImmutableArray.CreateRange(assignments));
        ScheduleCertificateCheck check = ScheduleCertificateVerifier.Verify(problem, certificate);
        Require(check.Feasible && check.Refusal is null &&
            ScheduleCertificateCheck.EvidenceDisposition == "FeasibilityOnly/DiagnosticOnly",
            "Explicit digest-bound diagnostic certificate did not verify: " + check.Refusal);

        RefuseExtraction(compilation, method, model, declared,
            extraction with { Dependences = extraction.Dependences.RemoveAt(0) }, "dropped dependency");
        RefuseExtraction(compilation, method, model, declared,
            extraction with { Dependences = extraction.Dependences.SetItem(0,
                extraction.Dependences[0] with { ProducerId = "op.convert.low.u8", ConsumerId = "op.state.read.v0" }) },
            "reversed dependency");
        RefuseExtraction(compilation, method, model, declared,
            extraction with { Dependences = extraction.Dependences.Add(
                new("op.state.read.v1", "op.add.sum.i32", 0, 0, ScheduleDependenceKind.Value)) },
            "extra dependency");
        RefuseExtraction(compilation, method, model, declared,
            extraction with { SourceSha256 = new string('0', 64) }, "stale source identity");
        RefuseExtraction(compilation, method, model, declared,
            extraction with { Operations = extraction.Operations.SetItem(1,
                extraction.Operations[1] with { CombinationalDelayPicoseconds = 999 }) },
            "changed profile delay");
        RefuseExtraction(compilation, method, model, declared,
            extraction with { Operations = extraction.Operations.SetItem(0,
                extraction.Operations[0] with { ResultLatencyCycles = 1 }) },
            "changed profile latency");
        RefuseExtraction(compilation, method, model with
            { Paths = [model.Paths[0] with { Operations = model.Paths[0].Operations.Skip(1).ToArray() }] },
            declared, extraction, "missing model operation");
        DeclaredScheduleOperation[] swappedIds = [.. declared];
        swappedIds[0] = swappedIds[0] with { Id = "op.changed.read" };
        RefuseExtraction(compilation, method, model, swappedIds, extraction, "swapped operation identity");

        CSharpCompilation mutatedCompilation = Compile(source.Replace("lowInt + deltaInt", "lowInt - deltaInt",
            StringComparison.Ordinal), "R50TypedDependenceMutatedFixture");
        IMethodSymbol mutatedMethod = mutatedCompilation.GetTypeByMetadataName("Fixture")!.GetMembers("Accumulate")
            .OfType<IMethodSymbol>().Single();
        Require(!TryExtract(mutatedCompilation, mutatedMethod, model, declared, out _, out _),
            "changed source body escaped its exact semantic pin and source operation binding.");

        Refuse(problem, certificate with { ProblemDigest = new string('0', 64) }, "stale certificate digest");
        Refuse(problem, certificate with { Assignments = certificate.Assignments.RemoveAt(7) },
            "missing operation assignment");
        Refuse(problem, certificate with { Assignments = certificate.Assignments.SetItem(6,
            certificate.Assignments[6] with { StartCycle = 0 }) }, "violated explicit effect-order cycle");
        Refuse(problem with { Dependences = problem.Dependences.RemoveAt(0) }, certificate,
            "certificate against dropped edge");
        Console.WriteLine($"DiagnosticOnly source-pinned typed dependence projection PASS; symbol={ExactSymbol}; sourceSha256={SourcePin}; operations={extraction.Operations.Length}; sourceHashScopedOpIds=true; valueEdges=6; explicitStateEffectEdges=2; certificate=FeasibilityOnly; mutations=dropped/reversed/extra edge, stale source/model/op/profile identity, stale digest, missing assignment, effect-order cycle; memory=excluded; CFG=excluded; scheduler=NotRun");
    }

    private static bool TryExtract(Compilation compilation, IMethodSymbol method,
        BehavioralEffectTransitionPrototype model, IReadOnlyList<DeclaredScheduleOperation> declared,
        out Extraction? extraction, out string? refusal)
    {
        extraction = null;
        refusal = null;
        if (SemanticSha(method) != SourcePin || method.GetDocumentationCommentId() != ExactSymbol ||
            !HasExactSourceOperations(compilation, method) || model.Join is not null || model.Prelude.Count != 0 ||
            model.StateTargets.Count != 1 ||
            model.MemoryTargets is { Count: > 0 } || model.Paths.Count != 1 ||
            model.Paths[0].Predicates.Count != 0 || model.Paths[0].Operations.Count != declared.Count ||
            declared.Select(item => item.ModelOperationOrder).SequenceEqual(Enumerable.Range(0, declared.Count)) is false ||
            declared.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != declared.Count ||
            declared.Any(item => item.ResultLatencyCycles < 0 || item.CombinationalDelayPicoseconds < 0) ||
            model.Paths[0].Operations.Any(operation => operation is BehavioralEffectReadMemory or BehavioralEffectWriteMemory))
            return Fail("Method/model/profile is outside the pinned straight-line non-memory slice.", out refusal);
        if (!new BehavioralEffectTransitionPrototypeValidator().Validate(model).Valid)
            return Fail("Typed effect transition is not valid.", out refusal);
        if (!SourceStatementsMatchModel(method, model, declared))
            return Fail("Pinned Roslyn source statements do not bind to the declared typed operations.", out refusal);

        ScheduleOperationProfile[] profiles = declared.Select(item => new ScheduleOperationProfile(
            ScopedId(item.Id), item.ResultLatencyCycles, item.CombinationalDelayPicoseconds,
            ResourceModelKnown: true, RequiredResourceId: null, ResourceOccupancyCycles: 0)).ToArray();
        Dictionary<string, string> producerByValue = new(StringComparer.Ordinal);
        List<ScheduleDependence> edges = [];
        foreach (var (operation, index) in model.Paths[0].Operations.Select((operation, index) => (operation, index)))
        {
            string operationId = ScopedId(declared[index].Id);
            IEnumerable<string> operands = operation switch
            {
                BehavioralEffectCompute compute => compute.OperandValueIds,
                BehavioralEffectWriteState write => [write.ValueId],
                _ => []
            };
            foreach (string operand in operands)
                if (producerByValue.TryGetValue(operand, out string? producer))
                {
                    int latency = profiles[indexOf(producer)].ResultLatencyCycles!.Value;
                    edges.Add(new(producer, operationId, latency, 0, ScheduleDependenceKind.Value));
                }
            string? result = operation switch
            {
                BehavioralEffectReadState read => read.ResultValueId,
                BehavioralEffectCompute compute => compute.ResultValueId,
                _ => null
            };
            if (result is not null && !producerByValue.TryAdd(result, operationId))
                return Fail("SSA value has more than one scheduled producer.", out refusal);
        }

        string[] stateEffectOperations = model.Paths[0].Operations.Select((operation, index) => (operation, index))
            .Where(item => item.operation is BehavioralEffectReadState or BehavioralEffectWriteState)
            .Select(item => ScopedId(declared[item.index].Id)).ToArray();
        for (int index = 1; index < stateEffectOperations.Length; index++)
            edges.Add(new(stateEffectOperations[index - 1], stateEffectOperations[index],
                FixtureEffectOrderMinimumSeparationCycles, 0, ScheduleDependenceKind.EffectOrder));

        extraction = new(model, SemanticSha(method), method.GetDocumentationCommentId()!,
            ImmutableArray.CreateRange(profiles), ImmutableArray.CreateRange(edges));
        return true;

        int indexOf(string id) => declared.Select((item, index) => (Id: ScopedId(item.Id), index))
            .Single(pair => pair.Id == id).index;
    }

    private static bool ProjectionMatches(Compilation compilation, IMethodSymbol method,
        BehavioralEffectTransitionPrototype model, IReadOnlyList<DeclaredScheduleOperation> declared,
        Extraction candidate)
    {
        if (!ReferenceEquals(candidate.Model, model) || candidate.SourceSha256 != SourcePin || candidate.SourceSymbol != ExactSymbol ||
            candidate.Operations.Length != declared.Count || candidate.Dependences.Length != 8 ||
            !candidate.Operations.SequenceEqual(declared.Select(item => new ScheduleOperationProfile(
                ScopedId(item.Id), item.ResultLatencyCycles, item.CombinationalDelayPicoseconds,
                ResourceModelKnown: true, RequiredResourceId: null, ResourceOccupancyCycles: 0))) ||
            !candidate.Operations.Select(operation => operation.Id)
                .SequenceEqual(declared.Select(item => ScopedId(item.Id)), StringComparer.Ordinal) ||
            !HasExactSourceOperations(compilation, method) || !SourceStatementsMatchModel(method, model, declared))
            return false;
        // Independently rebuild producer/use and explicit state-order edges from the typed model.
        List<ScheduleDependence> expected = [];
        Dictionary<string, string> definitions = new(StringComparer.Ordinal);
        foreach (var (operation, index) in model.Paths[0].Operations.Select((operation, index) => (operation, index)))
        {
            string consumer = ScopedId(declared[index].Id);
            IEnumerable<string> inputs = operation switch
            {
                BehavioralEffectCompute compute => compute.OperandValueIds,
                BehavioralEffectWriteState write => [write.ValueId],
                _ => []
            };
            foreach (string input in inputs)
                if (definitions.TryGetValue(input, out string? producer))
                {
                    DeclaredScheduleOperation producerSpec = declared.Single(item => ScopedId(item.Id) == producer);
                    expected.Add(new(producer, consumer, producerSpec.ResultLatencyCycles, 0,
                        ScheduleDependenceKind.Value));
                }
            string? output = operation switch
            {
                BehavioralEffectReadState read => read.ResultValueId,
                BehavioralEffectCompute compute => compute.ResultValueId,
                _ => null
            };
            if (output is not null && !definitions.TryAdd(output, consumer)) return false;
        }
        string[] effects = model.Paths[0].Operations.Select((operation, index) => (operation, index))
            .Where(item => item.operation is BehavioralEffectReadState or BehavioralEffectWriteState)
            .Select(item => ScopedId(declared[item.index].Id)).ToArray();
        for (int index = 1; index < effects.Length; index++)
            expected.Add(new(effects[index - 1], effects[index], FixtureEffectOrderMinimumSeparationCycles, 0,
                ScheduleDependenceKind.EffectOrder));
        return candidate.Dependences.SequenceEqual(expected);
    }

    private static bool HasExactSourceOperations(Compilation compilation, IMethodSymbol method)
    {
        if (method.DeclaringSyntaxReferences.SingleOrDefault()?.GetSyntax() is not MethodDeclarationSyntax syntax ||
            syntax.Body is null || syntax.Body.Statements.Count != 7)
            return false;
        string[] statements = syntax.Body.Statements.Select(statement => statement.NormalizeWhitespace().ToFullString()).ToArray();
        return statements.SequenceEqual(new[]
        {
            "ushort before = state;", "byte low = unchecked((byte)before);",
            "int lowInt = unchecked((int)low);", "int deltaInt = unchecked((int)delta);",
            "int sum = unchecked(lowInt + deltaInt);", "state = unchecked((ushort)sum);", "return state;"
        }, StringComparer.Ordinal) &&
            compilation.GetSemanticModel(syntax.SyntaxTree).GetOperation(syntax, default) is IMethodBodyOperation body &&
            body.BlockBody is { Operations.Length: 7 };
    }

    private static bool SourceStatementsMatchModel(IMethodSymbol method, BehavioralEffectTransitionPrototype model,
        IReadOnlyList<DeclaredScheduleOperation> declared)
    {
        if (model.Paths[0].Operations.Count != 8 || declared.Count != 8 ||
            declared.Select(item => item.SourceStatementOrdinal).SequenceEqual(new[] { 0, 1, 2, 3, 4, 5, 5, 6 }) is false ||
            method.DeclaringSyntaxReferences.SingleOrDefault()?.GetSyntax() is not MethodDeclarationSyntax syntax ||
            syntax.Body is null)
            return false;
        BehavioralEffectOperation[] operations = model.Paths[0].Operations.ToArray();
        return operations[0] is BehavioralEffectReadState { TargetId: StateTargetId, StateVersion: 0, ResultValueId: "state.current" } &&
            operations[1] is BehavioralEffectCompute { Opcode: BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked,
                ResultValueId: "value.low", OperandValueIds: var lowOperands } && lowOperands.SequenceEqual(["state.current"]) &&
            operations[2] is BehavioralEffectCompute { Opcode: BehavioralEffectComputeOpcode.ZeroExtendU8ToI32,
                ResultValueId: "value.low.i32", OperandValueIds: var lowIntOperands } && lowIntOperands.SequenceEqual(["value.low"]) &&
            operations[3] is BehavioralEffectCompute { Opcode: BehavioralEffectComputeOpcode.ZeroExtendU8ToI32,
                ResultValueId: "value.delta.i32", OperandValueIds: var deltaOperands } && deltaOperands.SequenceEqual(["input.delta"]) &&
            operations[4] is BehavioralEffectCompute { Opcode: BehavioralEffectComputeOpcode.AddI32Unchecked,
                ResultValueId: "value.sum.i32", OperandValueIds: var sumOperands } &&
                sumOperands.SequenceEqual(["value.low.i32", "value.delta.i32"]) &&
            operations[5] is BehavioralEffectCompute { Opcode: BehavioralEffectComputeOpcode.TruncateI32ToU16Unchecked,
                ResultValueId: "state.next", OperandValueIds: var nextOperands } && nextOperands.SequenceEqual(["value.sum.i32"]) &&
            operations[6] is BehavioralEffectWriteState { TargetId: StateTargetId, InputVersion: 0, OutputVersion: 1,
                ValueId: "state.next" } &&
            operations[7] is BehavioralEffectReadState { TargetId: StateTargetId, StateVersion: 1, ResultValueId: "state.return" };
    }

    private static BehavioralEffectTransitionPrototype CreateTypedTransition()
    {
        BehavioralEffectValue[] values =
        [
            new("input.delta", Byte, BehavioralEffectValueKind.Input),
            new("state.current", U16, BehavioralEffectValueKind.StateRead),
            new("value.low", Byte, BehavioralEffectValueKind.Computed),
            new("value.low.i32", Int32, BehavioralEffectValueKind.Computed),
            new("value.delta.i32", Int32, BehavioralEffectValueKind.Computed),
            new("value.sum.i32", Int32, BehavioralEffectValueKind.Computed),
            new("state.next", U16, BehavioralEffectValueKind.Computed),
            new("state.return", U16, BehavioralEffectValueKind.StateRead)
        ];
        BehavioralEffectOperation[] operations =
        [
            new BehavioralEffectReadState(0, StateTargetId, 0, "state.current"),
            new BehavioralEffectCompute(1, BehavioralEffectComputeOpcode.TruncateU16ToU8Unchecked,
                "value.low", ["state.current"]),
            new BehavioralEffectCompute(2, BehavioralEffectComputeOpcode.ZeroExtendU8ToI32,
                "value.low.i32", ["value.low"]),
            new BehavioralEffectCompute(3, BehavioralEffectComputeOpcode.ZeroExtendU8ToI32,
                "value.delta.i32", ["input.delta"]),
            new BehavioralEffectCompute(4, BehavioralEffectComputeOpcode.AddI32Unchecked,
                "value.sum.i32", ["value.low.i32", "value.delta.i32"]),
            new BehavioralEffectCompute(5, BehavioralEffectComputeOpcode.TruncateI32ToU16Unchecked,
                "state.next", ["value.sum.i32"]),
            new BehavioralEffectWriteState(6, StateTargetId, 0, 1, "state.next"),
            new BehavioralEffectReadState(7, StateTargetId, 1, "state.return")
        ];
        var target = new BehavioralEffectStateTarget(StateTargetId, U16);
        BehavioralEffectPath path = new("straight-line", [], operations,
            new Dictionary<string, int>(StringComparer.Ordinal) { [StateTargetId] = 1 }, "state.return");
        return new("diagnostic-source-pinned-schedule", values, [target], [], [], [path], U16);
    }

    private static DeclaredScheduleOperation[] DeclaredOperations() =>
    [
        new("op.state.read.v0", 0, 0, 0, 0),
        new("op.convert.low.u8", 1, 1, 0, 40),
        new("op.convert.low.i32", 2, 2, 0, 40),
        new("op.convert.delta.i32", 3, 3, 0, 40),
        new("op.add.sum.i32", 4, 4, 0, 80),
        new("op.convert.next.u16", 5, 5, 0, 40),
        new("op.state.write.v0-v1", 6, 5, 0, 0),
        new("op.state.read.v1", 7, 6, 0, 0)
    ];

    private static void RefuseExtraction(Compilation compilation, IMethodSymbol method,
        BehavioralEffectTransitionPrototype model, IReadOnlyList<DeclaredScheduleOperation> declared,
        Extraction candidate, string label) =>
        Require(!ProjectionMatches(compilation, method, model, declared, candidate), label + " escaped exact projection checks.");

    private static void Refuse(ScheduleProblemInput problem, ScheduleCertificate certificate, string label)
    {
        ScheduleCertificateCheck check = ScheduleCertificateVerifier.Verify(problem, certificate);
        Require(!check.Feasible && !string.IsNullOrWhiteSpace(check.Refusal), label + " was accepted.");
    }

    private static CSharpCompilation Compile(string source, string assemblyName)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(source);
        string[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        return CSharpCompilation.Create(assemblyName, [tree], references.Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    private static string SemanticSha(IMethodSymbol method) => Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes(method.DeclaringSyntaxReferences.Single().GetSyntax().ToFullString())));

    private static string ScopedId(string stableOperationId) => $"{stableOperationId}:src-{SourcePin}";

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static bool Fail(string message, out string? refusal)
    {
        refusal = message;
        return false;
    }
}
