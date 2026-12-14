using System.Runtime.Loader;
using System.Reflection;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class BehavioralEffectCaughtHelperFaultCfgChecks
{
    private const string Source = """
        public static class Fixture
        {
            public static ushort MaybeFail(ushort value)
            {
                if (value == 0) throw new System.InvalidOperationException();
                return unchecked((ushort)(value + 1));
            }
            public static ushort Tick(ushort current, bool step)
            {
                ushort state = current;
                if (step)
                {
                    state = unchecked((ushort)(state + 1));
                    try { state = MaybeFail(state); }
                    catch (System.InvalidOperationException) { return state; }
                    state = unchecked((ushort)(state + 1));
                }
                return state;
            }
        }
        """;

    public static void Run(Compilation compilation, IMethodSymbol helper, IMethodSymbol caller, byte[] pe)
    {
        var binding = new BehavioralEffectCaughtHelperFaultCfgBinding(
            caller.GetDocumentationCommentId() ?? string.Empty,
            BehavioralEffectCaughtHelperFaultCfgProjector.SemanticHash(caller),
            helper.GetDocumentationCommentId() ?? string.Empty,
            BehavioralEffectCaughtHelperFaultCfgProjector.SemanticHash(helper),
            "fixture.partial-fault-counter");
        var result = BehavioralEffectCaughtHelperFaultCfgProjector.TryBuild(compilation, caller, helper, binding);
        if (!result.Accepted)
        {
            throw new InvalidDataException("Caught-fault CFG projection refused: " + result.Refusal +
                "; source=" + compilation.SyntaxTrees.Single().GetText().ToString());
        }
        var projection = result.Projection!;
        Require(projection.CatchExceptionType == "System.InvalidOperationException" &&
                projection.HelperFaultPredicate == "helper input == 0" &&
                projection.PreCallWriteBlock < projection.CallBlock &&
                projection.CallBlock < projection.CatchBlock &&
                projection.CallBlock < projection.PostCallWriteBlock,
            "Catch type, exact helper fault predicate, or ordered blocks changed.");

        var loadContext = new AssemblyLoadContext("r30-source-caught-helper-fault", isCollectible: true);
        int vectors = 0;
        int caughtFaults = 0;
        int successfulCalls = 0;
        int holdCalls = 0;
        try
        {
            using var stream = new MemoryStream(pe, writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            Func<ushort, bool, ushort> sourceOracle = assembly.GetType("Fixture")!
                .GetMethod("Tick")!.CreateDelegate<Func<ushort, bool, ushort>>();
            foreach (ushort current in Enumerable.Range(0, ushort.MaxValue + 1).Select(value => (ushort)value))
            foreach (bool step in new[] { false, true })
            {
                ushort actual = sourceOracle(current, step);
                ushort preCall = step ? unchecked((ushort)(current + 1)) : current;
                bool fault = step && preCall == 0;
                ushort oracle = !step || fault ? preCall : unchecked((ushort)(preCall + 2));
                CaughtFaultEvaluation evaluation = Evaluate(projection.Transition, current, step);
                Require(actual == oracle && evaluation.State == oracle,
                    "Compiled C# and projected typed effect transition differ from independent state/fault oracle.");
                IReadOnlyList<string> trace = evaluation.Trace;
                if (fault)
                {
                    caughtFaults++;
                    Require(oracle == 0 && evaluation.StateVersion == 1 && evaluation.CaughtFault &&
                            trace[^2] == "Fault:System.InvalidOperationException:caught" &&
                            trace[^1] == "ReturnState:fixture.partial-fault-counter@1" &&
                            !trace.Any(line => line.Contains("@1->2", StringComparison.Ordinal) ||
                                line.Contains("@2->3", StringComparison.Ordinal)),
                        "Caught helper fault lost the pre-call write or applied post-call writes.");
                }
                else if (step)
                {
                    successfulCalls++;
                    Require(evaluation.StateVersion == 3 && !evaluation.CaughtFault,
                        "Success path did not preserve all three ordered state writes.");
                }
                else
                {
                    holdCalls++;
                    Require(evaluation.StateVersion == 0 && trace.Count == 2,
                        "Disabled path changed state or did not return the initial state.");
                }
                vectors++;
            }
        }
        finally { loadContext.Unload(); }

        Require(vectors == 131072 && caughtFaults == 1 && successfulCalls == 65535 && holdCalls == 65536,
            "Source fault vector coverage or outcome partition is incomplete.");
        CheckRefusals(compilation, helper, caller, binding);
        Console.WriteLine($"Source-derived caught helper fault→partial state projection PASS; caller={binding.ExactCallerSymbol}; helper={binding.HelperSymbol}; callerSemanticSha256={projection.CallerSemanticSha256}; helperSemanticSha256={projection.HelperSemanticSha256}; catch={projection.CatchExceptionType}; orderedWrites=0→1→2→3; vectors={vectors}; caughtFaults={caughtFaults}; successCalls={successfulCalls}; refusedMutations=passed; disposition=DiagnosticOnly");
    }

    private static void CheckRefusals(Compilation compilation, IMethodSymbol helper, IMethodSymbol caller,
        BehavioralEffectCaughtHelperFaultCfgBinding binding)
    {
        Require(!Build(compilation, caller, helper, binding with
            { CallerSemanticSha256 = new string('0', 64) }).Accepted, "Stale caller pin was accepted.");
        Require(!Build(compilation, caller, helper, binding with
            { HelperSymbol = binding.HelperSymbol + ".Foreign" }).Accepted, "Foreign helper symbol was accepted.");
        Require(!Build(compilation, caller, helper, binding with
            { HelperSemanticSha256 = new string('0', 64) }).Accepted, "Stale helper pin was accepted.");
        Require(!Build(compilation, caller, helper, binding with
            { StateTargetId = "" }).Accepted, "Missing typed state target was accepted.");

        RefuseSource(compilation, binding,
            Source.Replace("catch (System.InvalidOperationException)", "catch (System.ArgumentException)", StringComparison.Ordinal),
            "wrong catch type");
        RefuseSource(compilation, binding,
            Source.Replace("if (value == 0)", "if (value == 1)", StringComparison.Ordinal), "changed helper fault predicate");
        RefuseSource(compilation, binding,
            ReplaceFirst(Source, "state = unchecked((ushort)(state + 1));", "state = MaybeFail(state);"),
            "pre-call write replaced by an unguarded helper call");
        RefuseSource(compilation, binding,
            ReplaceFirst(Source, "state = unchecked((ushort)(state + 1));",
                "state = unchecked((ushort)-(state + 1));"), "unary-wrapped state increment");
        RefuseSource(compilation, binding,
            Source.Replace("catch (System.InvalidOperationException) { return state; }",
                "catch (System.InvalidOperationException) { state = unchecked((ushort)(state + 1)); return state; }",
                StringComparison.Ordinal), "catch partial-write mutation");
        RefuseSource(compilation, binding,
            Source.Replace("catch (System.InvalidOperationException) { return state; }", "", StringComparison.Ordinal),
            "missing catch");
        RefuseSource(compilation, binding,
            ReplaceFirst(Source, "public static class Fixture\n{", "public static class Fixture\n{\n    public static int Initialized = 1;"),
            "static type initialization field");
        RefuseSource(compilation, binding,
            ReplaceFirst(Source, "public static class Fixture\n{",
                "public class Base { public static int Initialized = 1; }\npublic class Fixture : Base\n{"),
            "inherited static type initialization");

        BehavioralEffectCaughtHelperFaultCfgProjection valid = Build(compilation, caller, helper, binding).Projection!;
        BehavioralEffectCaughtFaultPath holdPath = valid.Transition.Paths.Single(path => path.Id == "step-hold");
        BehavioralEffectCaughtFaultPath faultPath = valid.Transition.Paths.Single(path => path.HelperInputZero == true);
        BehavioralEffectCaughtFaultOperation catchOp = faultPath.Operations.Single(operation =>
            operation.Opcode == BehavioralEffectCaughtFaultOpcode.CatchFault);
        BehavioralEffectCaughtFaultPath injectedEffect = faultPath with
        {
            Operations = [.. faultPath.Operations.TakeWhile(operation => operation.Opcode != BehavioralEffectCaughtFaultOpcode.CatchFault),
                new BehavioralEffectCaughtFaultOperation(4, BehavioralEffectCaughtFaultOpcode.Increment,
                    valid.Transition.StateTarget.Type, InputValueId: "pre.helper", ResultValueId: "after-fault"),
                catchOp with { Order = 5 },
                faultPath.Operations[^1] with { Order = 6 }]
        };
        ExpectEvaluationRefusal(valid.Transition with
            { Paths = valid.Transition.Paths.Select(path => path.Id == faultPath.Id ? injectedEffect : path).ToArray() },
            ushort.MaxValue, true, "effect before catch after pending helper fault");

        BehavioralEffectCaughtFaultPath nonterminalReturn = faultPath with
        {
            Operations = [.. faultPath.Operations,
                faultPath.Operations[^1] with { Order = faultPath.Operations.Count }]
        };
        ExpectEvaluationRefusal(valid.Transition with
            { Paths = valid.Transition.Paths.Select(path => path.Id == faultPath.Id ? nonterminalReturn : path).ToArray() },
            ushort.MaxValue, true, "operation after ReturnState");
        ExpectEvaluationRefusal(valid.Transition with
            { Paths = valid.Transition.Paths.Select(path => path.Id == faultPath.Id
                ? path with { ReturnValueId = "foreign.value" } : path).ToArray() },
            ushort.MaxValue, true, "return value selector mutation");
        BehavioralEffectCaughtFaultPath extraUnusedField = holdPath with
        {
            Operations = [holdPath.Operations[0] with { HelperSymbol = "M:Fixture.Foreign" }, holdPath.Operations[1]]
        };
        ExpectEvaluationRefusal(valid.Transition with
            { Paths = valid.Transition.Paths.Select(path => path.Id == holdPath.Id ? extraUnusedField : path).ToArray() },
            7, false, "extraneous typed operation field");
    }

    private static void RefuseSource(Compilation original,
        BehavioralEffectCaughtHelperFaultCfgBinding binding, string mutatedSource, string name)
    {
        Require(mutatedSource != Source, $"Mutation '{name}' did not change fixture source.");
        SyntaxTree originalTree = original.SyntaxTrees.Single();
        SyntaxTree replacement = CSharpSyntaxTree.ParseText(mutatedSource, (CSharpParseOptions)originalTree.Options,
            originalTree.FilePath, originalTree.Encoding);
        Compilation mutated = original.ReplaceSyntaxTree(originalTree, replacement);
        INamedTypeSymbol fixture = mutated.GetTypeByMetadataName("Fixture")!;
        IMethodSymbol mutatedHelper = fixture.GetMembers("MaybeFail").OfType<IMethodSymbol>().Single();
        IMethodSymbol mutatedCaller = fixture.GetMembers("Tick").OfType<IMethodSymbol>().Single();
        var mutatedBinding = binding with
        {
            ExactCallerSymbol = mutatedCaller.GetDocumentationCommentId() ?? string.Empty,
            CallerSemanticSha256 = BehavioralEffectCaughtHelperFaultCfgProjector.SemanticHash(mutatedCaller),
            HelperSymbol = mutatedHelper.GetDocumentationCommentId() ?? string.Empty,
            HelperSemanticSha256 = BehavioralEffectCaughtHelperFaultCfgProjector.SemanticHash(mutatedHelper)
        };
        Require(!Build(mutated, mutatedCaller, mutatedHelper, mutatedBinding).Accepted,
            $"Mutation '{name}' was accepted.");
    }

    private static BehavioralEffectCaughtHelperFaultCfgProjectionResult Build(Compilation compilation,
        IMethodSymbol caller, IMethodSymbol helper, BehavioralEffectCaughtHelperFaultCfgBinding binding) =>
        BehavioralEffectCaughtHelperFaultCfgProjector.TryBuild(compilation, caller, helper, binding);

    private static CaughtFaultEvaluation Evaluate(BehavioralEffectCaughtFaultTransition transition,
        ushort initialState, bool step)
    {
        ValidateTransitionShape(transition);
        ushort preCall = step ? unchecked((ushort)(initialState + 1)) : initialState;
        bool helperInputZero = step && preCall == 0;
        BehavioralEffectCaughtFaultPath[] matchingPaths = transition.Paths.Where(candidate => candidate.Step == step &&
            candidate.HelperInputZero == (step ? helperInputZero : null)).ToArray();
        if (matchingPaths.Length != 1)
            throw new InvalidDataException("Typed transition has no unique path for these predicates.");
        BehavioralEffectCaughtFaultPath path = matchingPaths[0];
        if (path.Operations.Select(operation => operation.Order).Where((order, index) => order != index).Any())
            throw new InvalidDataException("Typed transition operation order is not contiguous.");
        if (path.Operations.Count(operation => operation.Opcode == BehavioralEffectCaughtFaultOpcode.ReturnState) != 1 ||
            path.Operations[^1].Opcode != BehavioralEffectCaughtFaultOpcode.ReturnState)
            throw new InvalidDataException("A typed transition path must end with exactly one ReturnState operation.");

        var values = new Dictionary<string, ushort>(StringComparer.Ordinal);
        ushort state = initialState;
        int stateVersion = 0;
        ushort? returned = null;
        string? pendingException = null;
        bool caught = false;
        bool returnedAlready = false;
        string? pendingHelperInput = null;
        string? pendingHelperSymbol = null;
        string? pendingHelperHash = null;
        var trace = new List<string>();
        foreach (BehavioralEffectCaughtFaultOperation operation in path.Operations)
        {
            if (returnedAlready) throw new InvalidDataException("Typed transition contains an operation after ReturnState.");
            if (operation.Type != new BehavioralScalarType("ushort", 16, false, false))
                throw new InvalidDataException("Typed transition contains a non-ushort state/value operation.");
            if (pendingException is not null && operation.Opcode != BehavioralEffectCaughtFaultOpcode.CatchFault)
                throw new InvalidDataException("Typed transition performs an effect after helper fault and before its catch boundary.");
            switch (operation.Opcode)
            {
                case BehavioralEffectCaughtFaultOpcode.ReadState:
                    Require(operation.TargetId == transition.StateTarget.Id && operation.InputVersion == 0 &&
                        operation.ResultValueId is not null, "Typed ReadState binding is invalid.");
                    values.Add(operation.ResultValueId!, state);
                    trace.Add($"ReadState:{operation.TargetId}@{operation.InputVersion}");
                    break;
                case BehavioralEffectCaughtFaultOpcode.Increment:
                    if (operation.InputValueId is not { } input || operation.ResultValueId is not { } result ||
                        !values.TryGetValue(input, out ushort operand))
                        throw new InvalidDataException("Typed increment operand is missing.");
                    ushort incremented = unchecked((ushort)(operand + 1));
                    values.Add(result, incremented);
                    trace.Add($"Compute:IncrementU16Unchecked:{input}->{result}");
                    break;
                case BehavioralEffectCaughtFaultOpcode.WriteState:
                    if (operation.TargetId != transition.StateTarget.Id || operation.InputVersion != stateVersion ||
                        operation.OutputVersion != stateVersion + 1 || operation.InputValueId is not { } writeValue ||
                        !values.TryGetValue(writeValue, out ushort writeOperand))
                        throw new InvalidDataException("Typed WriteState version/value binding is invalid.");
                    int oldVersion = stateVersion;
                    state = writeOperand;
                    stateVersion = operation.OutputVersion.Value;
                    trace.Add($"WriteState:{operation.TargetId}@{oldVersion}->{stateVersion}");
                    break;
                case BehavioralEffectCaughtFaultOpcode.HelperCall:
                    if (pendingException is not null || operation.HelperSymbol != transition.HelperSymbol ||
                        operation.HelperSemanticSha256 != transition.HelperSemanticSha256 ||
                        operation.ExceptionType != "System.InvalidOperationException" ||
                        operation.InputValueId is not { } helperInput || !values.TryGetValue(helperInput, out ushort helperValue) ||
                        operation.ResultValueId is not { } helperResult)
                        throw new InvalidDataException("Typed helper-call binding is invalid.");
                    trace.Add($"HelperCall:{operation.HelperSymbol}:input={helperValue}");
                    if (helperValue == 0)
                    {
                        pendingException = operation.ExceptionType;
                        pendingHelperInput = helperInput;
                        pendingHelperSymbol = operation.HelperSymbol;
                        pendingHelperHash = operation.HelperSemanticSha256;
                    }
                    else values.Add(helperResult, unchecked((ushort)(helperValue + 1)));
                    break;
                case BehavioralEffectCaughtFaultOpcode.CatchFault:
                    if (pendingException != operation.ExceptionType || operation.ExceptionType != "System.InvalidOperationException" ||
                        operation.InputValueId != pendingHelperInput || operation.HelperSymbol != pendingHelperSymbol ||
                        operation.HelperSemanticSha256 != pendingHelperHash ||
                        operation.TargetId != transition.StateTarget.Id || operation.InputVersion != stateVersion ||
                        operation.OutputVersion != stateVersion)
                        throw new InvalidDataException("Typed caught-fault boundary did not match the pending helper fault.");
                    pendingException = null;
                    caught = true;
                    trace.Add($"Fault:{operation.ExceptionType}:caught");
                    break;
                case BehavioralEffectCaughtFaultOpcode.ReturnState:
                    if (pendingException is not null || operation.TargetId != transition.StateTarget.Id ||
                        operation.InputVersion != stateVersion || operation.InputVersion != path.ReturnStateVersion ||
                        operation.ResultValueId is not { } returnedValue || !values.TryGetValue(returnedValue, out ushort value) ||
                        value != state || returnedValue != path.ReturnValueId)
                        throw new InvalidDataException("Typed ReturnState does not match the current versioned state.");
                    returned = value;
                    trace.Add($"ReturnState:{operation.TargetId}@{stateVersion}");
                    returnedAlready = true;
                    break;
                default:
                    throw new InvalidDataException("Unknown typed caught-fault operation.");
            }
        }
        if (returned is null || stateVersion != path.ReturnStateVersion || path.ReturnValueId is null ||
            !values.TryGetValue(path.ReturnValueId, out ushort selectedReturn) || selectedReturn != returned.Value ||
            pendingException is not null)
            throw new InvalidDataException("Typed transition did not return a state value/version.");
        return new(returned.Value, stateVersion, caught, trace);
    }

    private static void ValidateTransitionShape(BehavioralEffectCaughtFaultTransition transition)
    {
        BehavioralScalarType u16 = new("ushort", 16, false, false);
        if (transition.StateTarget.Type != u16 || transition.Paths.Count != 3 ||
            transition.Paths.Select(path => path.Id).Distinct(StringComparer.Ordinal).Count() != 3)
            throw new InvalidDataException("Typed transition identity, target type, or path set is malformed.");
        BehavioralEffectCaughtFaultPath hold = transition.Paths.SingleOrDefault(path => path.Id == "step-hold")
            ?? throw new InvalidDataException("Typed hold path is missing.");
        BehavioralEffectCaughtFaultPath fault = transition.Paths.SingleOrDefault(path => path.Id == "step-helper-fault")
            ?? throw new InvalidDataException("Typed caught-fault path is missing.");
        BehavioralEffectCaughtFaultPath success = transition.Paths.SingleOrDefault(path => path.Id == "step-helper-success")
            ?? throw new InvalidDataException("Typed helper success path is missing.");
        Require(hold.Step == false && hold.HelperInputZero is null && hold.ReturnStateVersion == 0 &&
                hold.ReturnValueId == "state.v0" && hold.Operations.Select(operation => operation.Opcode)
                    .SequenceEqual([BehavioralEffectCaughtFaultOpcode.ReadState, BehavioralEffectCaughtFaultOpcode.ReturnState]),
            "Typed hold path shape/predicate changed.");
        Require(fault.Step && fault.HelperInputZero == true && fault.ReturnStateVersion == 1 &&
                fault.ReturnValueId == "pre.helper" && fault.Operations.Select(operation => operation.Opcode)
                    .SequenceEqual([BehavioralEffectCaughtFaultOpcode.ReadState, BehavioralEffectCaughtFaultOpcode.Increment,
                        BehavioralEffectCaughtFaultOpcode.WriteState, BehavioralEffectCaughtFaultOpcode.HelperCall,
                        BehavioralEffectCaughtFaultOpcode.CatchFault, BehavioralEffectCaughtFaultOpcode.ReturnState]),
            "Typed caught-fault path shape/predicate changed.");
        Require(success.Step && success.HelperInputZero == false && success.ReturnStateVersion == 3 &&
                success.ReturnValueId == "post.helper" && success.Operations.Select(operation => operation.Opcode)
                    .SequenceEqual([BehavioralEffectCaughtFaultOpcode.ReadState, BehavioralEffectCaughtFaultOpcode.Increment,
                        BehavioralEffectCaughtFaultOpcode.WriteState, BehavioralEffectCaughtFaultOpcode.HelperCall,
                        BehavioralEffectCaughtFaultOpcode.WriteState, BehavioralEffectCaughtFaultOpcode.Increment,
                        BehavioralEffectCaughtFaultOpcode.WriteState, BehavioralEffectCaughtFaultOpcode.ReturnState]),
            "Typed helper-success path shape/predicate changed.");

        foreach (BehavioralEffectCaughtFaultPath path in transition.Paths)
        foreach (BehavioralEffectCaughtFaultOperation operation in path.Operations)
        {
            if (operation.Type != u16) throw new InvalidDataException("Typed transition contains a non-u16 operation.");
            bool closedFields = operation.Opcode switch
            {
                BehavioralEffectCaughtFaultOpcode.ReadState => operation.TargetId is not null &&
                    operation.InputVersion == 0 && operation.OutputVersion is null && operation.InputValueId is null &&
                    operation.ResultValueId is not null && operation.HelperSymbol is null &&
                    operation.HelperSemanticSha256 is null && operation.ExceptionType is null,
                BehavioralEffectCaughtFaultOpcode.Increment => operation.TargetId is null &&
                    operation.InputVersion is null && operation.OutputVersion is null && operation.InputValueId is not null &&
                    operation.ResultValueId is not null && operation.HelperSymbol is null &&
                    operation.HelperSemanticSha256 is null && operation.ExceptionType is null,
                BehavioralEffectCaughtFaultOpcode.WriteState => operation.TargetId is not null &&
                    operation.InputVersion is not null && operation.OutputVersion is not null && operation.InputValueId is not null &&
                    operation.ResultValueId is null && operation.HelperSymbol is null &&
                    operation.HelperSemanticSha256 is null && operation.ExceptionType is null,
                BehavioralEffectCaughtFaultOpcode.HelperCall => operation.TargetId is null &&
                    operation.InputVersion is null && operation.OutputVersion is null && operation.InputValueId is not null &&
                    operation.ResultValueId is not null && operation.HelperSymbol is not null &&
                    operation.HelperSemanticSha256 is not null && operation.ExceptionType is not null,
                BehavioralEffectCaughtFaultOpcode.CatchFault => operation.TargetId is not null &&
                    operation.InputVersion is not null && operation.OutputVersion is not null && operation.InputValueId is not null &&
                    operation.ResultValueId is null && operation.HelperSymbol is not null &&
                    operation.HelperSemanticSha256 is not null && operation.ExceptionType is not null,
                BehavioralEffectCaughtFaultOpcode.ReturnState => operation.TargetId is not null &&
                    operation.InputVersion is not null && operation.OutputVersion is null && operation.InputValueId is null &&
                    operation.ResultValueId is not null && operation.HelperSymbol is null &&
                    operation.HelperSemanticSha256 is null && operation.ExceptionType is null,
                _ => false
            };
            if (!closedFields)
                throw new InvalidDataException("Typed operation has missing or extraneous fields for its opcode.");
            if (operation.Opcode is BehavioralEffectCaughtFaultOpcode.ReadState or
                BehavioralEffectCaughtFaultOpcode.WriteState or BehavioralEffectCaughtFaultOpcode.ReturnState or
                BehavioralEffectCaughtFaultOpcode.CatchFault)
            {
                if (operation.TargetId != transition.StateTarget.Id)
                    throw new InvalidDataException("Typed state operation is bound to another target.");
            }
            if (operation.Opcode is BehavioralEffectCaughtFaultOpcode.HelperCall or BehavioralEffectCaughtFaultOpcode.CatchFault)
            {
                if (operation.HelperSymbol != transition.HelperSymbol || operation.HelperSemanticSha256 != transition.HelperSemanticSha256 ||
                    operation.ExceptionType != "System.InvalidOperationException")
                    throw new InvalidDataException("Typed helper/fault operation is bound to another call or exception contract.");
            }
        }

        Require(hold.Operations[0].ResultValueId == "state.v0" && hold.Operations[1].InputVersion == 0 &&
                hold.Operations[1].ResultValueId == "state.v0", "Typed hold read/return binding changed.");
        ValidateCommonPrefix(fault.Operations, transition.StateTarget.Id, "state.v0", "pre.helper");
        ValidateCommonPrefix(success.Operations, transition.StateTarget.Id, "state.v0", "pre.helper");
        Require(fault.Operations[4].InputValueId == "pre.helper" && fault.Operations[4].InputVersion == 1 &&
                fault.Operations[4].OutputVersion == 1 && fault.Operations[5].InputVersion == 1 &&
                fault.Operations[5].ResultValueId == "pre.helper", "Typed catch path must retain exactly state version 1.");
        Require(success.Operations[4].InputVersion == 1 && success.Operations[4].OutputVersion == 2 &&
                success.Operations[4].InputValueId == "helper.result" && success.Operations[5].InputValueId == "helper.result" &&
                success.Operations[5].ResultValueId == "post.helper" && success.Operations[6].InputVersion == 2 &&
                success.Operations[6].OutputVersion == 3 && success.Operations[6].InputValueId == "post.helper" &&
                success.Operations[7].InputVersion == 3 && success.Operations[7].ResultValueId == "post.helper",
            "Typed success path must preserve the helper result and ordered state versions 1→2→3.");
    }

    private static void ValidateCommonPrefix(IReadOnlyList<BehavioralEffectCaughtFaultOperation> operations,
        string targetId, string stateValue, string preCallValue)
    {
        Require(operations[0].TargetId == targetId && operations[0].InputVersion == 0 &&
                operations[0].ResultValueId == stateValue && operations[1].InputValueId == stateValue &&
                operations[1].ResultValueId == preCallValue && operations[2].TargetId == targetId &&
                operations[2].InputVersion == 0 && operations[2].OutputVersion == 1 &&
                operations[2].InputValueId == preCallValue && operations[3].InputValueId == preCallValue &&
                operations[3].ResultValueId == "helper.result",
            "Typed transition must read v0, compute the pre-call value, write v1, then call helper.");
    }

    private static void ExpectEvaluationRefusal(BehavioralEffectCaughtFaultTransition transition,
        ushort initialState, bool step, string label)
    {
        bool refused = false;
        try { _ = Evaluate(transition, initialState, step); }
        catch (InvalidDataException) { refused = true; }
        Require(refused, "Malformed typed transition was accepted: " + label);
    }

    private static string ReplaceFirst(string source, string oldValue, string newValue)
    {
        int index = source.IndexOf(oldValue, StringComparison.Ordinal);
        if (index < 0) throw new InvalidDataException("Requested mutation anchor was not present: " + oldValue);
        return string.Concat(source.AsSpan(0, index), newValue, source.AsSpan(index + oldValue.Length));
    }

    private sealed record CaughtFaultEvaluation(ushort State, int StateVersion, bool CaughtFault,
        IReadOnlyList<string> Trace);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
