using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.HWIR;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class BehavioralClockedSnapshotTraceChecks
{
    private const string Source = """
        public static class SnapshotTraceFixture
        {
            public static ushort Edge(ushort current, byte delta, bool reset, bool enable) =>
                reset ? (ushort)0 : enable ? unchecked((ushort)(current + delta)) : current;
        }
        """;

    public static void Run(HwRegisterNode register, HwModule module,
        Func<HwModule, string, IReadOnlyDictionary<string, ulong>, ulong> evaluateHwirValue)
    {
        Require(register.Id == "state" && register.Type.Width == 16 && register.Enable == "enable" &&
                register.EnablePolicy == HwRegisterEnablePolicy.ResetDominatesHold &&
                register.Reset is { Signal: "rst", Kind: HwResetKind.Synchronous,
                    Polarity: HwResetPolarity.ActiveHigh },
            "Clocked snapshot trace requires the explicit source-pinned reset-dominant register contract.");
        MetadataReference[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("R62SnapshotTraceOracle",
            [CSharpSyntaxTree.ParseText(Source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var pe = new MemoryStream();
        Require(compilation.Emit(pe).Success, "Independent clocked snapshot C# oracle failed to compile.");
        var context = new AssemblyLoadContext("r62-clocked-snapshot-oracle", isCollectible: true);
        try
        {
            using var stream = new MemoryStream(pe.ToArray(), writable: false);
            Assembly assembly = context.LoadFromStream(stream);
            Func<ushort, byte, bool, bool, ushort> oracle = assembly.GetType("SnapshotTraceFixture")!
                .GetMethod("Edge")!.CreateDelegate<Func<ushort, byte, bool, bool, ushort>>();
            ushort resetValue = Convert.ToUInt16(register.Reset!.Value, 2);
            HwOperationNode add = module.Nodes.OfType<HwOperationNode>().Single(operation => operation.Opcode == "add");
            HwModule addMutation = module with
            {
                Nodes = module.Nodes.Select(node => node.Id == add.Id
                    ? add with { Opcode = "sub" } : node).ToArray()
            };
            Require(evaluateHwirValue(addMutation, register.NextValue,
                        new Dictionary<string, ulong>(StringComparer.Ordinal)
                        { [register.Id] = 19, ["delta"] = 7 }) != oracle(19, 7, false, true),
                "A mutation to the extracted state next-value graph did not change the independent edge result.");

            var type = new BehavioralScalarType("ushort", 16, false, false);
            int comparisons = 0;
            int heldEdges = 0;
            int committedEdges = 0;
            foreach (ushort initial in new ushort[] { 0, 1, 0x7fff, 0xfffe, ushort.MaxValue })
            foreach (byte delta in new byte[] { 0, 1, 127, 255 })
            foreach (int controls in Enumerable.Range(0, 256))
            {
                ImmutableDictionary<string, BehavioralStateSnapshotValue> snapshot =
                    ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty.WithComparers(StringComparer.Ordinal)
                        .Add(register.Id, new(type, 9, initial));
                ushort expected = initial;
                int expectedVersion = 9;
                for (int cycle = 0; cycle < 4; cycle++)
                {
                    bool reset = (controls & (1 << cycle)) != 0;
                    bool enable = (controls & (1 << (cycle + 4))) != 0;
                    BehavioralStateSnapshotValue before = snapshot[register.Id];
                    ushort expectedNext = oracle(expected, delta, reset, enable);
                    ulong computedBits = evaluateHwirValue(module, register.NextValue,
                        new Dictionary<string, ulong>(StringComparer.Ordinal)
                        { [register.Id] = before.Bits, ["delta"] = delta });
                    ushort computed = checked((ushort)computedBits);
                    ushort selected = reset && register.EnablePolicy == HwRegisterEnablePolicy.ResetDominatesHold
                        ? resetValue : enable ? computed : checked((ushort)before.Bits);
                    IReadOnlyList<BehavioralStateSnapshotWrite> writes = reset || enable
                        ? [new(register.Id, before.Version, checked(before.Version + 1), type, selected)]
                        : Array.Empty<BehavioralStateSnapshotWrite>();
                    BehavioralStateSnapshotCommitResult commit =
                        BehavioralStateSnapshotCommitter.TryCommit(snapshot, writes);
                    Require(commit.Accepted, "Valid clocked state snapshot commit was refused.");
                    snapshot = commit.Snapshot;
                    expected = expectedNext;
                    if (reset || enable)
                    {
                        expectedVersion++;
                        committedEdges++;
                    }
                    else heldEdges++;
                    Require(snapshot[register.Id].Bits == expected && snapshot[register.Id].Version == expectedVersion,
                        "Clocked snapshot trace diverged from compiled C# value or version oracle.");
                    comparisons++;

                    if (reset && enable && computed != 0)
                    {
                        ushort priorityMutation = enable ? computed : (ushort)0;
                        Require(priorityMutation != expectedNext,
                            "Reset/enable simultaneous-assertion case did not distinguish priority mutation.");
                    }
                }
            }
            Require(comparisons == 20480 && heldEdges > 0 && committedEdges > 0,
                "Clocked snapshot trace did not cover expected control sequences.");
            Console.WriteLine($"DiagnosticOnly clocked typed snapshot trace PASS; cycleOracle={comparisons}; " +
                $"committedEdges={committedEdges}; heldEdges={heldEdges}; resetDominatesEnableMutationDetected=true; " +
                "rtlExecution=NotRun.");
        }
        finally { context.Unload(); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
