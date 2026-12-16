using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;

internal static class StraightLineScheduleEntryChecks
{
    internal static void Run()
    {
        const string positiveSource = "public static class Fixture { public static uint Compute(uint a, uint b, uint c) => unchecked(unchecked(a + b) * c); }";
        var (positiveInputs, positiveBinding, positiveRequest) = Fixture(positiveSource);
        BehavioralScheduleProjectionResult result = new BoundedRoslynHardwareFrontend(positiveInputs)
            .ProjectStraightLineSchedule(positiveRequest, positiveBinding);
        BehavioralScheduleProjectionV1 projection = result.Projection ??
            throw new InvalidOperationException("Public schedule projection refused two-operation SSA: " + result.Refusal);
        if (projection.Operations.Count != 2 || projection.InputValueIds.Count != 3 ||
            projection.Operations[1].OperandValueIds[0] != projection.Operations[0].ResultValueId ||
            projection.ReturnValueId != projection.Operations[1].ResultValueId ||
            projection.Operations.Select(operation => operation.OperationId).Distinct(StringComparer.Ordinal).Count() != 2)
            throw new InvalidOperationException("Public schedule projection lost the two-operation SSA dependency or result binding.");

        const string inputReturnSource = "public static class Fixture { public static uint Compute(uint a, uint b, uint c) { uint alias = a; return alias; } }";
        var (inputReturnInputs, inputReturnBinding, inputReturnRequest) = Fixture(inputReturnSource);
        BehavioralScheduleProjectionV1 inputReturn = new BoundedRoslynHardwareFrontend(inputReturnInputs)
            .ProjectStraightLineSchedule(inputReturnRequest, inputReturnBinding).Projection ??
            throw new InvalidOperationException("Public schedule projection refused a copy-through input return.");
        if (inputReturn.ReturnValueId != inputReturn.InputValueIds[0] ||
            !inputReturn.InputArgumentOrdinals.TryGetValue(inputReturn.ReturnValueId, out int returnedOrdinal) ||
            returnedOrdinal != 0)
            throw new InvalidOperationException("Copy-through return lost its formal argument ordinal in scheduled projection.");

        const string cfgSource = "public static class Fixture { public static uint Compute(uint a, uint b, uint c) { if (a < b) return a + c; return b + c; } }";
        var (cfgInputs, cfgBinding, cfgRequest) = Fixture(cfgSource);
        BehavioralScheduleProjectionResult refused = new BoundedRoslynHardwareFrontend(cfgInputs)
            .ProjectStraightLineSchedule(cfgRequest, cfgBinding);
        if (refused.Accepted || string.IsNullOrWhiteSpace(refused.Refusal))
            throw new InvalidOperationException("Public straight-line schedule projection admitted a multi-block CFG.");

        Console.WriteLine("DiagnosticOnly public straight-line schedule projection PASS; operations=2; valueDependency=bound; multiBlockCFG=refused; scheduler=NotRun.");
    }

    private static (PinnedRoslynCandidateInputs Inputs, HardwareBindingEntry Binding, HardwareSourceRequest Request)
        Fixture(string source)
    {
        const string path = "Fixture.cs";
        byte[] sourceBytes = Encoding.UTF8.GetBytes(source);
        string[] referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ??
            throw new InvalidOperationException("Runtime reference set is unavailable."))
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        var metadata = referencePaths.Select((referencePath, index) =>
        {
            byte[] bytes = File.ReadAllBytes(referencePath);
            return ($"references/{index}.dll", bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        }).ToArray();
        var inputs = new PinnedRoslynCandidateInputs(path, "Fixture",
            [(path, sourceBytes, Convert.ToHexStringLower(SHA256.HashData(sourceBytes)))], metadata);
        var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "fixture",
            typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.GetName().Version!.ToString());
        var identity = inputs.DescribeSource("diagnostic-fixture", "0123456789abcdef0123456789abcdef01234567",
            "Fixture", "Compute", ["System.UInt32", "System.UInt32", "System.UInt32"], "System.UInt32");
        var binding = new HardwareBindingEntry
        {
            BindingId = "straight-line-schedule",
            Source = identity,
            Hardware = new HardwareBindingHardware
            {
                Kind = "combinational", SemanticId = "straight-line-schedule", ModuleName = "fixture_compute",
                ResultWidth = 32, Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0,
                InitiationInterval = 1
            },
            Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
        };
        HardwareSourceRequest request = inputs.CreateRequest(toolchain,
            "Fixture.Compute(System.UInt32,System.UInt32,System.UInt32):System.UInt32");
        return (inputs, binding, request);
    }
}
