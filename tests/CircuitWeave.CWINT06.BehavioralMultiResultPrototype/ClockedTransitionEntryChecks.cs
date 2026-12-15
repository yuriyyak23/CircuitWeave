using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class ClockedTransitionEntryChecks
{
    private const string ClockedEquationSource =
        "public static class ClockedFixture { public static ushort Next(ushort state, byte delta) => unchecked((ushort)(state + delta)); }";

    public static void Run()
    {
        var inputs = new PinnedRoslynCandidateInputs("unused.cs", "ClockedEntryFixture",
            Encoding.UTF8.GetBytes("public static class Fixture { public static byte Step(byte x) => x; }"),
            File.ReadAllBytes(typeof(object).Assembly.Location));
        var frontend = new BoundedRoslynHardwareFrontend(inputs);

        HwValidationResult noClock = frontend.ExtractClockedTransition(new ClockedTransitionV1(
            "fixture.clocked", null!, []));
        Require(!noClock.Accepted && noClock.Diagnostics.Any(diagnostic => diagnostic.Code == "HWI0304"),
            "A transition without a clock/reset/enable contract did not fail closed.");

        var clock = new HwSequentialClockIntent("fixture.clocked", "clk", HwClockEdge.Rising,
            new HwResetContract("rst", HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, "0"), "enable", null);
        HwValidationResult noEquations = frontend.ExtractClockedTransition(new ClockedTransitionV1(
            "fixture.clocked", clock, []));
        Require(!noEquations.Accepted && noEquations.Diagnostics.Any(diagnostic => diagnostic.Code == "HWI0304"),
            "A transition with no equations did not fail closed.");

        var cancellationToolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "fixture", "1.0");
        var request = new HardwareSourceRequest([], [], [], [], cancellationToolchain);
        var binding = new HardwareBindingEntry();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        bool cancellationObserved = false;
        try
        {
            frontend.ExtractClockedTransition(new ClockedTransitionV1("fixture.clocked", clock,
                [new RegisterEquationV1("state", "next", request, binding)]), cancelled.Token);
        }
        catch (OperationCanceledException)
        {
            cancellationObserved = true;
        }
        Require(cancellationObserved, "Pre-cancelled extraction did not observe cancellation before lowering equations.");

        (PinnedRoslynCandidateInputs sourceInputs, HardwareBindingEntry sourceBinding,
            HardwareSourceRequest sourceRequest, HwToolchainIdentity toolchain) = BuildPinnedEquation();
        var transition = new ClockedTransitionV1("clocked_fixture", new HwSequentialClockIntent(
            "clocked_fixture", "clk", HwClockEdge.Rising,
            new HwResetContract("rst", HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, "0000000000000000"),
            "enable", null),
            [new RegisterEquationV1("state", "next_state", sourceRequest, sourceBinding)]);
        HwValidationResult composed = new BoundedRoslynHardwareFrontend(sourceInputs)
            .ExtractClockedTransition(transition);
        Require(composed.Accepted && composed.Validated is not null,
            "A source-pinned scalar equation did not compose into an accepted clocked design.");
        HwDesign clockedDesign = composed.Validated!.Design;
        HwRegisterNode register = clockedDesign.Modules.Single().Nodes.OfType<HwRegisterNode>().Single();
        Require(register.Id == "state" && register.NextValue.Length > 0 && register.Enable == "enable" &&
                register.Reset is { Signal: "rst", Kind: HwResetKind.Synchronous,
                    Polarity: HwResetPolarity.ActiveHigh, Value: "0000000000000000" } &&
                register.EnablePolicy == HwRegisterEnablePolicy.ResetDominatesHold,
            "A source-pinned scalar equation did not compose into the expected enabled/reset state transition.");

        HwModule module = clockedDesign.Modules.Single();
        HwModule policyRemovedModule = module with
        {
            Nodes = module.Nodes.Select(node => node is HwRegisterNode current
                ? current with { EnablePolicy = null } : node).ToArray()
        };
        HwValidationResult policyRemoval = new FailClosedHardwareIrValidator().Validate(
            clockedDesign with { Modules = [policyRemovedModule] });
        Require(!policyRemoval.Accepted && policyRemoval.Diagnostics.Any(diagnostic =>
                diagnostic.Code == "HWI0304"),
            "A reset/enable register with its explicit priority policy removed did not refuse with HWI0304.");
        HwModule wrongPolarityModule = module with
        {
            Nodes = module.Nodes.Select(node => node is HwRegisterNode current
                ? current with { Reset = current.Reset! with { Polarity = HwResetPolarity.ActiveLow } }
                : node).ToArray()
        };
        HwValidationResult wrongPolarity = new FailClosedHardwareIrValidator().Validate(
            clockedDesign with { Modules = [wrongPolarityModule] });
        Require(!wrongPolarity.Accepted && wrongPolarity.Diagnostics.Any(diagnostic =>
                diagnostic.Code == "HWI0304"),
            "An active-low register reset mutation did not refuse against the active-high module contract.");

        VerifyResetEnableHoldOracle(register, module);
        BehavioralClockedSnapshotTraceChecks.Run(register, module, EvaluateHwirValue);

        string sourceSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(ClockedEquationSource)));
        Console.WriteLine($"DiagnosticOnly clocked transition checks PASS; sourceSha256={sourceSha256}; " +
            "missingClock/noEquations/enablePolicyRemoval/resetPolarity=HWI0304; " +
            "cancellation=observed; sourcePinnedRegisterComposition=passed; hwirGraphOracle=80; " +
            "resetEnableOracle=80; addMutationDetected=true; " +
            "rtlExecution=NotRun.");
    }

    private static void VerifyResetEnableHoldOracle(HwRegisterNode register, HwModule module)
    {
        MetadataReference[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("R61ClockedResetEnableOracle",
            [CSharpSyntaxTree.ParseText(ClockedEquationSource)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var pe = new MemoryStream();
        Require(compilation.Emit(pe).Success, "Independent clocked C# next-value oracle failed to compile.");
        var loadContext = new AssemblyLoadContext("r61-clocked-reset-enable-oracle", isCollectible: true);
        try
        {
            using var stream = new MemoryStream(pe.ToArray(), writable: false);
            Assembly assembly = loadContext.LoadFromStream(stream);
            Func<ushort, byte, ushort> next = assembly.GetType("ClockedFixture")!.GetMethod("Next")!
                .CreateDelegate<Func<ushort, byte, ushort>>();
            ushort resetValue = Convert.ToUInt16(register.Reset!.Value, 2);
            int comparisons = 0;
            ushort[] states = [0, 1, 0x7fff, 0xfffe, ushort.MaxValue];
            byte[] deltas = [0, 1, 127, 255];
            foreach (ushort current in states)
            foreach (byte delta in deltas)
            foreach (bool reset in new[] { false, true })
            foreach (bool enable in new[] { false, true })
            {
                ushort nextValue = next(current, delta);
                ushort expected = reset ? resetValue : enable ? nextValue : current;
                ulong hwirNextValue = EvaluateHwirValue(module, register.NextValue,
                    new Dictionary<string, ulong>(StringComparer.Ordinal)
                    {
                        ["state"] = current,
                        ["delta"] = delta
                    });
                Require(hwirNextValue == nextValue,
                    "Extracted HWIR next-value graph differs from compiled C# and modulo-u16 oracle.");
                ushort actual = ApplyRegisterPolicy(register, reset, enable, current,
                    checked((ushort)hwirNextValue), resetValue);
                Require(actual == expected,
                    "Reset/enable/hold priority differs from the independent synchronous-edge oracle.");
                if (reset && enable && nextValue != resetValue)
                {
                    ushort enableDominatesMutation = enable ? nextValue : reset ? resetValue : current;
                    Require(enableDominatesMutation != expected,
                        "The reset-dominant oracle did not distinguish an enable-dominant priority mutation.");
                }
                comparisons++;
            }
            Require(comparisons == 80, "Reset/enable/hold oracle did not cover the expected vector grid.");

            HwOperationNode add = module.Nodes.OfType<HwOperationNode>().Single(operation =>
                operation.Opcode == "add");
            HwModule addMutation = module with
            {
                Nodes = module.Nodes.Select(node => node.Id == add.Id
                    ? add with { Opcode = "sub" } : node).ToArray()
            };
            ulong mutatedNext = EvaluateHwirValue(addMutation, register.NextValue,
                new Dictionary<string, ulong>(StringComparer.Ordinal) { ["state"] = 19, ["delta"] = 7 });
            Require(mutatedNext != next(19, 7),
                "The independent HWIR oracle failed to detect an add-to-subtract mutation.");
        }
        finally { loadContext.Unload(); }
    }

    private static ushort ApplyRegisterPolicy(HwRegisterNode register, bool reset, bool enable,
        ushort current, ushort next, ushort resetValue)
    {
        if (reset && register.Reset is not null &&
            register.EnablePolicy == HwRegisterEnablePolicy.ResetDominatesHold)
            return resetValue;
        if (enable) return next;
        if (reset && register.Reset is not null) return resetValue;
        return current;
    }

    internal static ulong EvaluateHwirValue(HwModule module, string signal,
        IReadOnlyDictionary<string, ulong> inputs)
    {
        var nodes = module.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        var types = module.Ports.ToDictionary(port => port.Name, port => port.Type, StringComparer.Ordinal);
        foreach (HwNode node in module.Nodes)
        {
            HwBitVectorType? type = node switch
            {
                HwConstantNode constant => constant.Type,
                HwOperationNode operation => operation.ResultType,
                HwMuxNode mux => mux.ResultType,
                HwRomReadNode rom => rom.ResultType,
                HwWireNode wire => wire.WireType,
                HwRegisterNode register => register.Type,
                _ => null
            };
            if (type is not null) types.Add(node.Id, type);
        }

        var memo = new Dictionary<string, ulong>(StringComparer.Ordinal);
        ulong Evaluate(string id)
        {
            if (memo.TryGetValue(id, out ulong cached)) return cached;
            if (inputs.TryGetValue(id, out ulong input)) return memo[id] = input;
            if (!nodes.TryGetValue(id, out HwNode? node))
                throw new InvalidDataException($"Independent HWIR evaluator found undefined value '{id}'.");
            ulong result = node switch
            {
                HwConstantNode constant => Convert.ToUInt64(constant.BitPattern, 2),
                HwOperationNode operation => EvaluateOperation(operation),
                HwMuxNode mux => Evaluate(mux.Condition) != 0 ? Evaluate(mux.WhenTrue) : Evaluate(mux.WhenFalse),
                _ => throw new InvalidDataException($"Independent HWIR evaluator refuses node kind {node.GetType().Name}.")
            };
            int width = types[id].Width;
            if (width < 64) result &= (1UL << width) - 1;
            memo[id] = result;
            return result;
        }

        ulong EvaluateOperation(HwOperationNode operation)
        {
            if (operation.Operands.Count == 1)
            {
                ulong value = Evaluate(operation.Operands[0]);
                return operation.Opcode switch
                {
                    "zext" or "trunc" or "bitcast" => value,
                    "sext" => SignExtend(value, types[operation.Operands[0]].Width),
                    _ => throw new InvalidDataException($"Independent HWIR evaluator refuses unary op {operation.Opcode}.")
                };
            }
            if (operation.Operands.Count == 2)
            {
                ulong left = Evaluate(operation.Operands[0]);
                ulong right = Evaluate(operation.Operands[1]);
                return operation.Opcode switch
                {
                    "add" => unchecked(left + right),
                    "sub" => unchecked(left - right),
                    _ => throw new InvalidDataException($"Independent HWIR evaluator refuses binary op {operation.Opcode}.")
                };
            }
            throw new InvalidDataException("Independent HWIR evaluator refuses operation arity outside one or two.");
        }

        return Evaluate(signal);

        ulong SignExtend(ulong bits, int width)
        {
            if (width is <= 0 or >= 64) return bits;
            ulong mask = (1UL << width) - 1;
            ulong signBit = 1UL << (width - 1);
            return (bits & signBit) == 0 ? bits & mask : bits | ~mask;
        }
    }

    private static (PinnedRoslynCandidateInputs Inputs, HardwareBindingEntry Binding,
        HardwareSourceRequest Request, HwToolchainIdentity Toolchain) BuildPinnedEquation()
    {
        const string path = "ClockedFixture.cs";
        string source = ClockedEquationSource;
        byte[] sourceBytes = Encoding.UTF8.GetBytes(source);
        string[] referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ??
            throw new InvalidOperationException("Runtime reference set is unavailable."))
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        var references = referencePaths.Select((referencePath, index) =>
        {
            byte[] bytes = File.ReadAllBytes(referencePath);
            return ($"references/{index}.dll", bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        }).ToArray();
        var inputs = new PinnedRoslynCandidateInputs(path, "ClockedFixture",
            [(path, sourceBytes, Convert.ToHexStringLower(SHA256.HashData(sourceBytes)))], references);
        string[] parameters = ["System.UInt16", "System.Byte"];
        var binding = new HardwareBindingEntry
        {
            BindingId = "clocked-equation-next",
            Source = inputs.DescribeSource("diagnostic-fixture", "0123456789abcdef0123456789abcdef01234567",
                "ClockedFixture", "Next", parameters, "System.UInt16"),
            Hardware = new HardwareBindingHardware
            {
                Kind = "combinational", SemanticId = "clocked-equation-next", ModuleName = "equation_next",
                ResultWidth = 16, Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0,
                InitiationInterval = 1
            },
            Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
        };
        var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "fixture",
            typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.GetName().Version!.ToString());
        const string selector = "ClockedFixture.Next(System.UInt16,System.Byte):System.UInt16";
        return (inputs, binding, inputs.CreateRequest(toolchain, selector), toolchain);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
