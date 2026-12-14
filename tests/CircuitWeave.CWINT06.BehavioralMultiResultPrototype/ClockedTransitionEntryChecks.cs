using System.Text;
using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class ClockedTransitionEntryChecks
{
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
        Require(composed.Accepted && composed.Validated is not null &&
            composed.Validated.Design.Modules.Single().Nodes.OfType<HwRegisterNode>().Any(register =>
                register.Id == "state" && register.NextValue.Length > 0 && register.Enable == "enable" &&
                register.Reset?.Signal == "rst" && register.EnablePolicy == HwRegisterEnablePolicy.ResetDominatesHold),
            "A source-pinned scalar equation did not compose into the expected enabled/reset state transition.");

        Console.WriteLine("DiagnosticOnly clocked transition checks PASS; missingClock/noEquations=HWI0304; cancellation=observed; sourcePinnedRegisterComposition=passed.");
    }

    private static (PinnedRoslynCandidateInputs Inputs, HardwareBindingEntry Binding,
        HardwareSourceRequest Request, HwToolchainIdentity Toolchain) BuildPinnedEquation()
    {
        const string path = "ClockedFixture.cs";
        const string source = "public static class ClockedFixture { public static ushort Next(ushort state, byte delta) => unchecked((ushort)(state + delta)); }";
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
