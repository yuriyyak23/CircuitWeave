using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using CircuitWeave.Frontend.Roslyn.Behavioral;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class BehavioralTypedSnapshotInterpreterOperationChecks
{
    private const string Source = """
        public static class SignedInterpreterFixture
        {
            public static int Step(int delta, int shift, int current)
            {
                if (delta < 0 && shift != -128)
                    return unchecked((current >> shift) + (sbyte)delta);
                return current;
            }

            public static long Shift64(int shift, long current) => current >> shift;

            public static int LessEqualSigned(int left, int right, int current)
            {
                int result;
                if (left <= right) result = 1; else result = 0;
                return result + (current & 0);
            }

            public static uint LessEqualUnsigned(uint left, uint right, uint current)
            {
                uint result;
                if (left <= right) result = 1U; else result = 0U;
                return result + (current & 0U);
            }

            public static int LessSigned(int left, int right, int current)
            {
                int result;
                if (left < right) result = 1; else result = 0;
                return result + (current & 0);
            }

            public static uint LessUnsigned(uint left, uint right, uint current)
            {
                uint result;
                if (left < right) result = 1U; else result = 0U;
                return result + (current & 0U);
            }

            public static int GreaterSigned(int left, int right, int current)
            {
                int result;
                if (left > right) result = 1; else result = 0;
                return result + (current & 0);
            }

            public static uint GreaterUnsigned(uint left, uint right, uint current)
            {
                uint result;
                if (left > right) result = 1U; else result = 0U;
                return result + (current & 0U);
            }

            public static int GreaterEqualSigned(int left, int right, int current)
            {
                int result;
                if (left >= right) result = 1; else result = 0;
                return result + (current & 0);
            }

            public static uint GreaterEqualUnsigned(uint left, uint right, uint current)
            {
                uint result;
                if (left >= right) result = 1U; else result = 0U;
                return result + (current & 0U);
            }

            public static int EqualSigned(int left, int right, int current)
            {
                int result;
                if (left == right) result = 1; else result = 0;
                return result + (current & 0);
            }

            public static uint EqualUnsigned(uint left, uint right, uint current)
            {
                uint result;
                if (left == right) result = 1U; else result = 0U;
                return result + (current & 0U);
            }

            public static int NotEqualSigned(int left, int right, int current)
            {
                int result;
                if (left != right) result = 1; else result = 0;
                return result + (current & 0);
            }

            public static uint NotEqualUnsigned(uint left, uint right, uint current)
            {
                uint result;
                if (left != right) result = 1U; else result = 0U;
                return result + (current & 0U);
            }
        }
        """;

    public static void Run()
    {
        MetadataReference[] references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create("SignedBIRInterpreterFixture",
            [CSharpSyntaxTree.ParseText(Source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        if (compilation.GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            throw new InvalidOperationException("Signed interpreter fixture did not compile.");

        INamedTypeSymbol fixture = compilation.GetTypeByMetadataName("SignedInterpreterFixture")!;
        IMethodSymbol method = fixture.GetMembers("Step").OfType<IMethodSymbol>().Single();
        BehavioralControlFlowIrResult built = new RoslynBehavioralScalarControlFlowBuilder()
            .BuildPureAssignmentCfg(compilation, method);
        if (!built.Accepted || built.Function is null)
            throw new InvalidOperationException("Common BIR builder refused signed interpreter fixture: " + built.RefusalReason);
        BehavioralFunctionBoundary adapted = BehavioralFunctionBoundaryAdapter.FromScalarControlFlow(built.Function);
        BehavioralFunctionBoundary pure = adapted with
        {
            Body = adapted.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
        };
        BehavioralStateTarget target = new("state.signed", pure.Results[0].Type, 9);
        BehavioralFunctionBoundary bound = BehavioralStateEquation.BindPackedResults(pure, 2,
            [target], CancellationToken.None);
        if (bound.StateCommits.SelectMany(commit => commit.Write.Incoming).Any(selector => selector.EffectOrder is null))
            throw new InvalidOperationException("Signed typed state binding omitted return write ordering.");

        using var pe = new MemoryStream();
        if (!compilation.Emit(pe).Success)
            throw new InvalidOperationException("Signed interpreter source oracle failed to emit.");
        var context = new AssemblyLoadContext("signed-bir-interpreter-oracle", isCollectible: true);
        int comparisons = 0;
        try
        {
            using var stream = new MemoryStream(pe.ToArray(), writable: false);
            Assembly assembly = context.LoadFromStream(stream);
            var oracle = assembly.GetType("SignedInterpreterFixture")!.GetMethod("Step")!
                .CreateDelegate<Func<int, int, int, int>>();
            int[] deltas = [int.MinValue, -129, -128, -1, 0, 1, 127, 128, int.MaxValue];
            int[] shifts = [-65, -33, -32, -1, 0, 1, 31, 32, 33, 63, 64, 65];
            int[] currents = [int.MinValue, -1, 0, 1, int.MaxValue];
            foreach (int delta in deltas)
                foreach (int shift in shifts)
                    foreach (int current in currents)
                    {
                        ImmutableDictionary<string, BehavioralStateSnapshotValue> snapshot =
                            ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty.WithComparers(StringComparer.Ordinal)
                                .Add(target.Id, new(target.Type, target.CurrentVersion, unchecked((uint)current)));
                        BehavioralStateSnapshotCommitResult actual =
                            BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(bound, snapshot,
                                [unchecked((uint)delta), unchecked((uint)shift)]);
                        int expected = delta < 0 && shift != -128
                            ? unchecked((current >> shift) + (sbyte)delta)
                            : current;
                        int compiled = oracle(delta, shift, current);
                        if (!actual.Accepted || actual.Snapshot[target.Id] != new BehavioralStateSnapshotValue(
                                target.Type, target.CurrentVersion + 1, unchecked((uint)expected)) || expected != compiled)
                            throw new InvalidOperationException(
                                $"Signed BIR interpreter mismatch: delta={delta}, shift={shift}, current={current}.");
                        comparisons++;
                    }

            IMethodSymbol wideMethod = fixture.GetMembers("Shift64").OfType<IMethodSymbol>().Single();
            BehavioralControlFlowIrResult wideBuilt = new RoslynBehavioralScalarControlFlowBuilder()
                .BuildPureAssignmentCfg(compilation, wideMethod);
            if (!wideBuilt.Accepted || wideBuilt.Function is null)
                throw new InvalidOperationException("Common BIR builder refused signed 64-bit shift fixture: " + wideBuilt.RefusalReason);
            BehavioralFunctionBoundary wideAdapted = BehavioralFunctionBoundaryAdapter
                .FromScalarControlFlow(wideBuilt.Function);
            BehavioralFunctionBoundary widePure = wideAdapted with
            {
                Body = wideAdapted.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
            };
            BehavioralStateTarget wideTarget = new("state.wide", widePure.Results[0].Type, 6);
            BehavioralFunctionBoundary wideBound = BehavioralStateEquation.BindPackedResults(widePure, 1,
                [wideTarget], CancellationToken.None);
            var wideOracle = assembly.GetType("SignedInterpreterFixture")!.GetMethod("Shift64")!
                .CreateDelegate<Func<int, long, long>>();
            int wideComparisons = 0;
            foreach (long current in new[] { long.MinValue, -1L, 0L, 1L, long.MaxValue })
                foreach (int shift in new[] { -129, -65, -64, -1, 0, 1, 63, 64, 65, 129 })
                {
                    int maskedShift = (int)(unchecked((uint)shift) & 63U);
                    ulong shifted = unchecked((ulong)current) >> maskedShift;
                    if (current < 0 && maskedShift != 0) shifted |= ulong.MaxValue << (64 - maskedShift);
                    long expected = unchecked((long)shifted);
                    ImmutableDictionary<string, BehavioralStateSnapshotValue> snapshot =
                        ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty.WithComparers(StringComparer.Ordinal)
                            .Add(wideTarget.Id, new(wideTarget.Type, wideTarget.CurrentVersion, unchecked((ulong)current)));
                    BehavioralStateSnapshotCommitResult actual =
                        BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(wideBound, snapshot,
                            [unchecked((uint)shift)]);
                    long compiled = wideOracle(shift, current);
                    if (!actual.Accepted || actual.Snapshot[wideTarget.Id] != new BehavioralStateSnapshotValue(
                            wideTarget.Type, wideTarget.CurrentVersion + 1, unchecked((ulong)expected)) || expected != compiled)
                        throw new InvalidOperationException($"Signed 64-bit BIR shift mismatch: value={current}, shift={shift}.");
                    wideComparisons++;
                }

            int relationComparisons = CheckLessEqualRelations(compilation, assembly);
            int lessComparisons = CheckLessRelations(compilation, assembly);
            int greaterComparisons = CheckGreaterRelations(compilation, assembly);
            int greaterEqualComparisons = CheckGreaterEqualRelations(compilation, assembly);
            (int equalComparisons, int notEqualComparisons) = CheckEqualityRelations(compilation, assembly);

            Console.WriteLine($"DiagnosticOnly signed 64-bit BIR shift interpreter PASS; symbol={wideMethod.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; " +
                $"comparisons={wideComparisons}; arithmeticShift=passed; shiftMask64=passed; disposition=NotAdmitted.");
            Console.WriteLine($"DiagnosticOnly signed/unsigned LessThanOrEqual snapshot CFG PASS; comparisons={relationComparisons}; " +
                "signedInt8Domain=exhaustive; unsignedBoundaryGrid=passed; relationMutation=detected; disposition=NotAdmitted.");
            Console.WriteLine($"DiagnosticOnly signed/unsigned LessThan snapshot CFG PASS; comparisons={lessComparisons}; " +
                "signedInt8Domain=exhaustive; unsignedBoundaryGrid=passed; relationMutation=detected; disposition=NotAdmitted.");
            Console.WriteLine($"DiagnosticOnly signed/unsigned GreaterThan snapshot CFG PASS; comparisons={greaterComparisons}; " +
                "signedInt8Domain=exhaustive; unsignedBoundaryGrid=passed; relationMutation=detected; disposition=NotAdmitted.");
            Console.WriteLine($"DiagnosticOnly signed/unsigned GreaterThanOrEqual snapshot CFG PASS; comparisons={greaterEqualComparisons}; " +
                "signedInt8Domain=exhaustive; unsignedBoundaryGrid=passed; relationMutation=detected; atomicCommit=passed; disposition=NotAdmitted.");
            Console.WriteLine($"DiagnosticOnly signed/unsigned Equal snapshot CFG PASS; comparisons={equalComparisons}; " +
                "signedInt8Domain=exhaustive; unsignedBoundaryGrid=passed; relationMutation=detected; atomicCommit=passed; disposition=NotAdmitted.");
            Console.WriteLine($"DiagnosticOnly signed/unsigned NotEqual snapshot CFG PASS; comparisons={notEqualComparisons}; " +
                "signedInt8Domain=exhaustive; unsignedBoundaryGrid=passed; relationMutation=detected; atomicCommit=passed; disposition=NotAdmitted.");
        }
        finally { context.Unload(); }

        Console.WriteLine($"DiagnosticOnly signed BIR snapshot interpreter PASS; symbol={method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)}; " +
            $"comparisons={comparisons}; signedCompare=passed; signExtend=passed; arithmeticShift=passed; shiftMask32=passed; disposition=NotAdmitted.");
    }

    private static int CheckLessEqualRelations(CSharpCompilation compilation, Assembly assembly)
    {
        INamedTypeSymbol fixtureSymbol = compilation.GetTypeByMetadataName("SignedInterpreterFixture")!;
        var builder = new RoslynBehavioralScalarControlFlowBuilder();
        IMethodSymbol signedMethod = fixtureSymbol.GetMembers("LessEqualSigned").OfType<IMethodSymbol>().Single();
        BehavioralControlFlowIrResult signedBuilt = builder.BuildPureAssignmentCfg(compilation, signedMethod);
        if (!signedBuilt.Accepted || signedBuilt.Function is null)
            throw new InvalidOperationException("Common BIR builder refused signed comparison CFG: " + signedBuilt.RefusalReason);
        BehavioralFunctionBoundary signedAdapted = BehavioralFunctionBoundaryAdapter
            .FromScalarControlFlow(signedBuilt.Function);
        BehavioralFunctionBoundary signedPure = signedAdapted with
        {
            Body = signedAdapted.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
        };
        var signedTarget = new BehavioralStateTarget("state.lessEqualSigned", signedPure.Results[0].Type, 7);
        BehavioralFunctionBoundary signedBound = BehavioralStateEquation.BindPackedResults(signedPure, 2,
            [signedTarget], CancellationToken.None);
        var signedOracle = assembly.GetType("SignedInterpreterFixture")!.GetMethod("LessEqualSigned")!
            .CreateDelegate<Func<int, int, int, int>>();

        int comparisons = 0;
        int[] signedValues = Enumerable.Range(sbyte.MinValue, 256).ToArray();
        foreach (int left in signedValues)
        foreach (int right in signedValues)
        {
            ulong formula = left <= right ? 1UL : 0UL;
            ImmutableDictionary<string, BehavioralStateSnapshotValue> snapshot =
                ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty.WithComparers(StringComparer.Ordinal)
                    .Add(signedTarget.Id, new(signedTarget.Type, signedTarget.CurrentVersion, 0));
            BehavioralStateSnapshotEvaluationResult evaluation =
                BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(signedBound, snapshot,
                    [unchecked((uint)left), unchecked((uint)right)]);
            int compiled = signedOracle(left, right, 0);
            if (!evaluation.Accepted || evaluation.Results is not { Count: 1 } ||
                evaluation.Results[0].Type != signedTarget.Type || evaluation.Results[0].Bits != formula ||
                unchecked((uint)compiled) != formula ||
                snapshot[signedTarget.Id] != new BehavioralStateSnapshotValue(signedTarget.Type,
                    signedTarget.CurrentVersion, 0))
                throw new InvalidOperationException($"Signed <= mismatch for {left} <= {right}.");
            comparisons++;
        }

        IMethodSymbol unsignedMethod = fixtureSymbol.GetMembers("LessEqualUnsigned").OfType<IMethodSymbol>().Single();
        BehavioralControlFlowIrResult unsignedBuilt = builder.BuildPureAssignmentCfg(compilation, unsignedMethod);
        if (!unsignedBuilt.Accepted || unsignedBuilt.Function is null)
            throw new InvalidOperationException("Common BIR builder refused unsigned comparison CFG: " + unsignedBuilt.RefusalReason);
        BehavioralFunctionBoundary unsignedAdapted = BehavioralFunctionBoundaryAdapter
            .FromScalarControlFlow(unsignedBuilt.Function);
        BehavioralFunctionBoundary unsignedPure = unsignedAdapted with
        {
            Body = unsignedAdapted.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
        };
        var unsignedTarget = new BehavioralStateTarget("state.lessEqualUnsigned", unsignedPure.Results[0].Type, 11);
        BehavioralFunctionBoundary unsignedBound = BehavioralStateEquation.BindPackedResults(unsignedPure, 2,
            [unsignedTarget], CancellationToken.None);
        var unsignedOracle = assembly.GetType("SignedInterpreterFixture")!.GetMethod("LessEqualUnsigned")!
            .CreateDelegate<Func<uint, uint, uint, uint>>();
        uint[] unsignedValues = [0U, 1U, 2U, 0x7fff_ffffU, 0x8000_0000U, 0x8000_0001U,
            0xffff_fffeU, uint.MaxValue];
        foreach (uint left in unsignedValues)
        foreach (uint right in unsignedValues)
        {
            ulong formula = left <= right ? 1UL : 0UL;
            ImmutableDictionary<string, BehavioralStateSnapshotValue> snapshot =
                ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty.WithComparers(StringComparer.Ordinal)
                    .Add(unsignedTarget.Id, new(unsignedTarget.Type, unsignedTarget.CurrentVersion, 0));
            BehavioralStateSnapshotEvaluationResult evaluation =
                BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(unsignedBound, snapshot, [left, right]);
            uint compiled = unsignedOracle(left, right, 0);
            if (!evaluation.Accepted || evaluation.Results is not { Count: 1 } ||
                evaluation.Results[0].Type != unsignedTarget.Type || evaluation.Results[0].Bits != formula ||
                compiled != formula || snapshot[unsignedTarget.Id] != new BehavioralStateSnapshotValue(
                    unsignedTarget.Type, unsignedTarget.CurrentVersion, 0))
                throw new InvalidOperationException($"Unsigned <= mismatch for {left} <= {right}.");
            comparisons++;
        }

        BehavioralFunctionBoundary signedMutation = MutateLessEqual(signedBound);
        var signedMutationSnapshot = ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add(signedTarget.Id, new(signedTarget.Type, signedTarget.CurrentVersion, 0));
        BehavioralStateSnapshotEvaluationResult signedMutated =
            BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(signedMutation, signedMutationSnapshot,
                [unchecked((uint)-1), 0]);
        if (!signedMutated.Accepted || signedMutated.Results is not { Count: 1 } ||
            signedMutated.Results[0].Bits == 1)
            throw new InvalidOperationException("Signed <= to >= mutation was not detected by the independent oracle.");

        BehavioralFunctionBoundary unsignedMutation = MutateLessEqual(unsignedBound);
        var unsignedMutationSnapshot = ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty
            .WithComparers(StringComparer.Ordinal)
            .Add(unsignedTarget.Id, new(unsignedTarget.Type, unsignedTarget.CurrentVersion, 0));
        BehavioralStateSnapshotEvaluationResult unsignedMutated =
            BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(unsignedMutation, unsignedMutationSnapshot, [0, 1]);
        if (!unsignedMutated.Accepted || unsignedMutated.Results is not { Count: 1 } ||
            unsignedMutated.Results[0].Bits == 1)
            throw new InvalidOperationException("Unsigned <= to >= mutation was not detected by the independent oracle.");

        BehavioralStateSnapshotCommitResult committed =
            BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(unsignedBound,
                unsignedMutationSnapshot, [0, 0]);
        if (!committed.Accepted || committed.Snapshot[unsignedTarget.Id] !=
            new BehavioralStateSnapshotValue(unsignedTarget.Type, unsignedTarget.CurrentVersion + 1, 1))
            throw new InvalidOperationException("Unsigned <= edge did not atomically commit the comparison result.");
        return comparisons;
    }

    private static BehavioralFunctionBoundary MutateLessEqual(BehavioralFunctionBoundary function) => function with
    {
        Body = function.Body with
        {
            Blocks = function.Body.Blocks.Select(block => block with
            {
                Instructions = block.Instructions.Select(instruction =>
                    instruction.Opcode == BehavioralOpcode.LessThanOrEqual
                        ? instruction with { Opcode = BehavioralOpcode.GreaterThanOrEqual }
                        : instruction).ToArray()
            }).ToArray()
        }
    };

    private static int CheckLessRelations(CSharpCompilation compilation, Assembly assembly)
    {
        INamedTypeSymbol fixture = compilation.GetTypeByMetadataName("SignedInterpreterFixture")!;
        var builder = new RoslynBehavioralScalarControlFlowBuilder();
        int comparisons = 0;
        foreach (var item in new[]
        {
            (Name: "LessSigned", IsUnsigned: false),
            (Name: "LessUnsigned", IsUnsigned: true)
        })
        {
            IMethodSymbol method = fixture.GetMembers(item.Name).OfType<IMethodSymbol>().Single();
            BehavioralControlFlowIrResult built = builder.BuildPureAssignmentCfg(compilation, method);
            if (!built.Accepted || built.Function is null)
                throw new InvalidOperationException($"Common BIR builder refused {item.Name}: {built.RefusalReason}");
            BehavioralFunctionBoundary adapted = BehavioralFunctionBoundaryAdapter
                .FromScalarControlFlow(built.Function);
            BehavioralFunctionBoundary pure = adapted with
            {
                Body = adapted.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
            };
            var target = new BehavioralStateTarget("state." + item.Name, pure.Results[0].Type, 4);
            BehavioralFunctionBoundary bound = BehavioralStateEquation.BindPackedResults(pure, 2,
                [target], CancellationToken.None);
            MethodInfo oracleMethod = assembly.GetType("SignedInterpreterFixture")!.GetMethod(item.Name)!;
            int[] signedValues = Enumerable.Range(sbyte.MinValue, 256).ToArray();
            uint[] unsignedValues = [0U, 1U, 2U, 0x7fff_ffffU, 0x8000_0000U, 0x8000_0001U,
                0xffff_fffeU, uint.MaxValue];
            void CountPair(ulong left, ulong right)
            {
                ulong expected = item.IsUnsigned ? (left < right ? 1UL : 0UL) :
                    (unchecked((int)(uint)left) < unchecked((int)(uint)right) ? 1UL : 0UL);
                var snapshot = ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty
                    .WithComparers(StringComparer.Ordinal)
                    .Add(target.Id, new(target.Type, target.CurrentVersion, 0));
                BehavioralStateSnapshotEvaluationResult evaluated =
                    BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(bound, snapshot, [left, right]);
                object? compiledValue = item.IsUnsigned
                    ? oracleMethod.Invoke(null, [unchecked((uint)left), unchecked((uint)right), 0U])
                    : oracleMethod.Invoke(null, [unchecked((int)(uint)left), unchecked((int)(uint)right), 0]);
                ulong compiled = item.IsUnsigned ? (uint)compiledValue! : (uint)(int)compiledValue!;
                if (!evaluated.Accepted || evaluated.Results is not { Count: 1 } ||
                    evaluated.Results[0].Bits != expected || compiled != expected ||
                    snapshot[target.Id] != new BehavioralStateSnapshotValue(target.Type, target.CurrentVersion, 0))
                    throw new InvalidOperationException($"{item.Name} oracle mismatch: {left} < {right}.");
                comparisons++;
            }

            if (item.IsUnsigned)
            {
                foreach (uint left in unsignedValues)
                    foreach (uint right in unsignedValues)
                        CountPair(left, right);
            }
            else
            {
                foreach (int left in signedValues)
                    foreach (int right in signedValues)
                        CountPair(unchecked((uint)left), unchecked((uint)right));
            }

            BehavioralFunctionBoundary mutation = MutateLess(bound);
            var mutationSnapshot = ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty
                .WithComparers(StringComparer.Ordinal)
                .Add(target.Id, new(target.Type, target.CurrentVersion, 0));
            ulong badLeft = item.IsUnsigned ? 0U : unchecked((uint)-1);
            ulong badRight = item.IsUnsigned ? 1U : 0U;
            BehavioralStateSnapshotEvaluationResult mutated =
                BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(mutation, mutationSnapshot, [badLeft, badRight]);
            if (!mutated.Accepted || mutated.Results is not { Count: 1 } || mutated.Results[0].Bits == 1)
                throw new InvalidOperationException($"{item.Name} to greater-than mutation was not detected.");
        }

        return comparisons;
    }

    private static BehavioralFunctionBoundary MutateLess(BehavioralFunctionBoundary function) => function with
    {
        Body = function.Body with
        {
            Blocks = function.Body.Blocks.Select(block => block with
            {
                Instructions = block.Instructions.Select(instruction =>
                    instruction.Opcode == BehavioralOpcode.LessThan
                        ? instruction with { Opcode = BehavioralOpcode.GreaterThan }
                        : instruction).ToArray()
            }).ToArray()
        }
    };

    private static int CheckGreaterRelations(CSharpCompilation compilation, Assembly assembly)
    {
        INamedTypeSymbol fixture = compilation.GetTypeByMetadataName("SignedInterpreterFixture")!;
        var builder = new RoslynBehavioralScalarControlFlowBuilder();
        int comparisons = 0;
        foreach (var item in new[]
        {
            (Name: "GreaterSigned", IsUnsigned: false),
            (Name: "GreaterUnsigned", IsUnsigned: true)
        })
        {
            IMethodSymbol method = fixture.GetMembers(item.Name).OfType<IMethodSymbol>().Single();
            BehavioralControlFlowIrResult built = builder.BuildPureAssignmentCfg(compilation, method);
            if (!built.Accepted || built.Function is null)
                throw new InvalidOperationException($"Common BIR builder refused {item.Name}: {built.RefusalReason}");
            BehavioralFunctionBoundary adapted = BehavioralFunctionBoundaryAdapter
                .FromScalarControlFlow(built.Function);
            BehavioralFunctionBoundary pure = adapted with
            {
                Body = adapted.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
            };
            var target = new BehavioralStateTarget("state." + item.Name, pure.Results[0].Type, 4);
            BehavioralFunctionBoundary bound = BehavioralStateEquation.BindPackedResults(pure, 2,
                [target], CancellationToken.None);
            MethodInfo oracleMethod = assembly.GetType("SignedInterpreterFixture")!.GetMethod(item.Name)!;
            int[] signedValues = Enumerable.Range(sbyte.MinValue, 256).ToArray();
            uint[] unsignedValues = [0U, 1U, 2U, 0x7fff_ffffU, 0x8000_0000U, 0x8000_0001U,
                0xffff_fffeU, uint.MaxValue];

            void CheckPair(ulong left, ulong right)
            {
                bool isGreater = item.IsUnsigned
                    ? left > right
                    : unchecked((int)(uint)left) > unchecked((int)(uint)right);
                ulong expected = isGreater ? 1UL : 0UL;
                var snapshot = ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty
                    .WithComparers(StringComparer.Ordinal)
                    .Add(target.Id, new(target.Type, target.CurrentVersion, 0));
                BehavioralStateSnapshotEvaluationResult evaluated =
                    BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(bound, snapshot, [left, right]);
                object? compiledValue = item.IsUnsigned
                    ? oracleMethod.Invoke(null, [unchecked((uint)left), unchecked((uint)right), 0U])
                    : oracleMethod.Invoke(null, [unchecked((int)(uint)left), unchecked((int)(uint)right), 0]);
                ulong compiled = item.IsUnsigned ? (uint)compiledValue! : (uint)(int)compiledValue!;
                if (!evaluated.Accepted || evaluated.Results is not { Count: 1 } ||
                    evaluated.Results[0].Type != target.Type || evaluated.Results[0].Bits != expected ||
                    compiled != expected || snapshot[target.Id] !=
                        new BehavioralStateSnapshotValue(target.Type, target.CurrentVersion, 0))
                    throw new InvalidOperationException($"{item.Name} oracle mismatch: {left} > {right}.");
                comparisons++;
            }

            if (item.IsUnsigned)
            {
                foreach (uint left in unsignedValues)
                    foreach (uint right in unsignedValues)
                        CheckPair(left, right);
            }
            else
            {
                foreach (int left in signedValues)
                    foreach (int right in signedValues)
                        CheckPair(unchecked((uint)left), unchecked((uint)right));
            }

            BehavioralFunctionBoundary mutation = MutateGreater(bound);
            var mutationSnapshot = ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty
                .WithComparers(StringComparer.Ordinal)
                .Add(target.Id, new(target.Type, target.CurrentVersion, 0));
            BehavioralStateSnapshotEvaluationResult mutated =
                BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(mutation, mutationSnapshot, [1U, 0U]);
            if (!mutated.Accepted || mutated.Results is not { Count: 1 } || mutated.Results[0].Bits != 0)
                throw new InvalidOperationException($"{item.Name} to less-than mutation was not detected.");
        }

        return comparisons;
    }

    private static BehavioralFunctionBoundary MutateGreater(BehavioralFunctionBoundary function) => function with
    {
        Body = function.Body with
        {
            Blocks = function.Body.Blocks.Select(block => block with
            {
                Instructions = block.Instructions.Select(instruction =>
                    instruction.Opcode == BehavioralOpcode.GreaterThan
                        ? instruction with { Opcode = BehavioralOpcode.LessThan }
                        : instruction).ToArray()
            }).ToArray()
        }
    };

    private static int CheckGreaterEqualRelations(CSharpCompilation compilation, Assembly assembly)
    {
        INamedTypeSymbol fixture = compilation.GetTypeByMetadataName("SignedInterpreterFixture")!;
        var builder = new RoslynBehavioralScalarControlFlowBuilder();
        int comparisons = 0;
        foreach (var item in new[]
        {
            (Name: "GreaterEqualSigned", IsUnsigned: false),
            (Name: "GreaterEqualUnsigned", IsUnsigned: true)
        })
        {
            IMethodSymbol method = fixture.GetMembers(item.Name).OfType<IMethodSymbol>().Single();
            BehavioralControlFlowIrResult built = builder.BuildPureAssignmentCfg(compilation, method);
            if (!built.Accepted || built.Function is null)
                throw new InvalidOperationException($"Common BIR builder refused {item.Name}: {built.RefusalReason}");
            BehavioralFunctionBoundary adapted = BehavioralFunctionBoundaryAdapter
                .FromScalarControlFlow(built.Function);
            BehavioralFunctionBoundary pure = adapted with
            {
                Body = adapted.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
            };
            var target = new BehavioralStateTarget("state." + item.Name, pure.Results[0].Type, 4);
            BehavioralFunctionBoundary bound = BehavioralStateEquation.BindPackedResults(pure, 2,
                [target], CancellationToken.None);
            MethodInfo oracleMethod = assembly.GetType("SignedInterpreterFixture")!.GetMethod(item.Name)!;
            int[] signedValues = Enumerable.Range(sbyte.MinValue, 256).ToArray();
            uint[] unsignedValues = [0U, 1U, 2U, 0x7fff_ffffU, 0x8000_0000U, 0x8000_0001U,
                0xffff_fffeU, uint.MaxValue];

            void CheckPair(ulong left, ulong right)
            {
                bool isGreaterOrEqual = item.IsUnsigned
                    ? left >= right
                    : unchecked((int)(uint)left) >= unchecked((int)(uint)right);
                ulong expected = isGreaterOrEqual ? 1UL : 0UL;
                var snapshot = ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty
                    .WithComparers(StringComparer.Ordinal)
                    .Add(target.Id, new(target.Type, target.CurrentVersion, 0));
                BehavioralStateSnapshotEvaluationResult evaluated =
                    BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(bound, snapshot, [left, right]);
                object? compiledValue = item.IsUnsigned
                    ? oracleMethod.Invoke(null, [unchecked((uint)left), unchecked((uint)right), 0U])
                    : oracleMethod.Invoke(null, [unchecked((int)(uint)left), unchecked((int)(uint)right), 0]);
                ulong compiled = item.IsUnsigned ? (uint)compiledValue! : (uint)(int)compiledValue!;
                if (!evaluated.Accepted || evaluated.Results is not { Count: 1 } ||
                    evaluated.Results[0].Type != target.Type || evaluated.Results[0].Bits != expected ||
                    compiled != expected || snapshot[target.Id] !=
                        new BehavioralStateSnapshotValue(target.Type, target.CurrentVersion, 0))
                    throw new InvalidOperationException($"{item.Name} oracle mismatch: {left} >= {right}.");
                comparisons++;
            }

            if (item.IsUnsigned)
            {
                foreach (uint left in unsignedValues)
                    foreach (uint right in unsignedValues)
                        CheckPair(left, right);
            }
            else
            {
                foreach (int left in signedValues)
                    foreach (int right in signedValues)
                        CheckPair(unchecked((uint)left), unchecked((uint)right));
            }

            BehavioralFunctionBoundary mutation = MutateGreaterEqual(bound);
            var mutationSnapshot = ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty
                .WithComparers(StringComparer.Ordinal)
                .Add(target.Id, new(target.Type, target.CurrentVersion, 0));
            BehavioralStateSnapshotEvaluationResult mutated =
                BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(mutation, mutationSnapshot, [0U, 0U]);
            if (!mutated.Accepted || mutated.Results is not { Count: 1 } || mutated.Results[0].Bits != 0)
                throw new InvalidOperationException($"{item.Name} to less-than mutation was not detected.");

            BehavioralStateSnapshotCommitResult committed =
                BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(bound,
                    mutationSnapshot, [0U, 0U]);
            if (!committed.Accepted || committed.Snapshot[target.Id] !=
                new BehavioralStateSnapshotValue(target.Type, target.CurrentVersion + 1, 1))
                throw new InvalidOperationException($"{item.Name} result did not atomically advance its typed target.");
        }

        return comparisons;
    }

    private static BehavioralFunctionBoundary MutateGreaterEqual(BehavioralFunctionBoundary function) => function with
    {
        Body = function.Body with
        {
            Blocks = function.Body.Blocks.Select(block => block with
            {
                Instructions = block.Instructions.Select(instruction =>
                    instruction.Opcode == BehavioralOpcode.GreaterThanOrEqual
                        ? instruction with { Opcode = BehavioralOpcode.LessThan }
                        : instruction).ToArray()
            }).ToArray()
        }
    };

    private static (int EqualComparisons, int NotEqualComparisons) CheckEqualityRelations(
        CSharpCompilation compilation, Assembly assembly)
    {
        INamedTypeSymbol fixture = compilation.GetTypeByMetadataName("SignedInterpreterFixture")!;
        var builder = new RoslynBehavioralScalarControlFlowBuilder();
        int equalComparisons = 0;
        int notEqualComparisons = 0;
        foreach (var item in new[]
        {
            (Name: "EqualSigned", IsUnsigned: false, IsNotEqual: false),
            (Name: "EqualUnsigned", IsUnsigned: true, IsNotEqual: false),
            (Name: "NotEqualSigned", IsUnsigned: false, IsNotEqual: true),
            (Name: "NotEqualUnsigned", IsUnsigned: true, IsNotEqual: true)
        })
        {
            IMethodSymbol method = fixture.GetMembers(item.Name).OfType<IMethodSymbol>().Single();
            BehavioralControlFlowIrResult built = builder.BuildPureAssignmentCfg(compilation, method);
            if (!built.Accepted || built.Function is null)
                throw new InvalidOperationException($"Common BIR builder refused {item.Name}: {built.RefusalReason}");
            BehavioralFunctionBoundary adapted = BehavioralFunctionBoundaryAdapter
                .FromScalarControlFlow(built.Function);
            BehavioralFunctionBoundary pure = adapted with
            {
                Body = adapted.Body with { EffectStatus = BehavioralFunctionEffectStatus.ProvenPure }
            };
            var target = new BehavioralStateTarget("state." + item.Name, pure.Results[0].Type, 5);
            BehavioralFunctionBoundary bound = BehavioralStateEquation.BindPackedResults(pure, 2,
                [target], CancellationToken.None);
            MethodInfo oracleMethod = assembly.GetType("SignedInterpreterFixture")!.GetMethod(item.Name)!;
            int[] signedValues = Enumerable.Range(sbyte.MinValue, 256).ToArray();
            uint[] unsignedValues = [0U, 1U, 2U, 0x7fff_ffffU, 0x8000_0000U, 0x8000_0001U,
                0xffff_fffeU, uint.MaxValue];

            void CheckPair(ulong left, ulong right)
            {
                bool equal = left == right;
                bool expectedPredicate = item.IsNotEqual ? !equal : equal;
                ulong expected = expectedPredicate ? 1UL : 0UL;
                var snapshot = ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty
                    .WithComparers(StringComparer.Ordinal)
                    .Add(target.Id, new(target.Type, target.CurrentVersion, 0));
                BehavioralStateSnapshotEvaluationResult evaluated =
                    BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(bound, snapshot, [left, right]);
                object? compiledValue = item.IsUnsigned
                    ? oracleMethod.Invoke(null, [unchecked((uint)left), unchecked((uint)right), 0U])
                    : oracleMethod.Invoke(null, [unchecked((int)(uint)left), unchecked((int)(uint)right), 0]);
                ulong compiled = item.IsUnsigned ? (uint)compiledValue! : (uint)(int)compiledValue!;
                if (!evaluated.Accepted || evaluated.Results is not { Count: 1 } ||
                    evaluated.Results[0].Type != target.Type || evaluated.Results[0].Bits != expected ||
                    compiled != expected || snapshot[target.Id] !=
                        new BehavioralStateSnapshotValue(target.Type, target.CurrentVersion, 0))
                    throw new InvalidOperationException($"{item.Name} oracle mismatch: {left} vs {right}.");
                if (item.IsNotEqual) notEqualComparisons++; else equalComparisons++;
            }

            if (item.IsUnsigned)
            {
                foreach (uint left in unsignedValues)
                    foreach (uint right in unsignedValues)
                        CheckPair(left, right);
            }
            else
            {
                foreach (int left in signedValues)
                    foreach (int right in signedValues)
                        CheckPair(unchecked((uint)left), unchecked((uint)right));
            }

            BehavioralOpcode originalOpcode = item.IsNotEqual ? BehavioralOpcode.NotEqual : BehavioralOpcode.Equal;
            BehavioralOpcode mutatedOpcode = item.IsNotEqual ? BehavioralOpcode.Equal : BehavioralOpcode.NotEqual;
            BehavioralFunctionBoundary mutation = MutateEquality(bound, originalOpcode, mutatedOpcode);
            var mutationSnapshot = ImmutableDictionary<string, BehavioralStateSnapshotValue>.Empty
                .WithComparers(StringComparer.Ordinal)
                .Add(target.Id, new(target.Type, target.CurrentVersion, 0));
            ulong badLeft = 0U;
            ulong badRight = item.IsNotEqual ? 1U : 0U;
            BehavioralStateSnapshotEvaluationResult mutated =
                BehavioralStateSnapshotTransitionInterpreter.TryEvaluate(mutation, mutationSnapshot, [badLeft, badRight]);
            if (!mutated.Accepted || mutated.Results is not { Count: 1 } || mutated.Results[0].Bits != 0)
                throw new InvalidOperationException($"{item.Name} equality-opposite mutation was not detected.");

            ulong commitRight = item.IsNotEqual ? 1U : 0U;
            BehavioralStateSnapshotCommitResult committed =
                BehavioralStateSnapshotTransitionInterpreter.TryEvaluateAndCommit(bound,
                    mutationSnapshot, [0U, commitRight]);
            if (!committed.Accepted || committed.Snapshot[target.Id] !=
                new BehavioralStateSnapshotValue(target.Type, target.CurrentVersion + 1, 1))
                throw new InvalidOperationException($"{item.Name} result did not atomically advance its typed target.");
        }

        return (equalComparisons, notEqualComparisons);
    }

    private static BehavioralFunctionBoundary MutateEquality(BehavioralFunctionBoundary function,
        BehavioralOpcode original, BehavioralOpcode mutated) => function with
    {
        Body = function.Body with
        {
            Blocks = function.Body.Blocks.Select(block => block with
            {
                Instructions = block.Instructions.Select(instruction =>
                    instruction.Opcode == original ? instruction with { Opcode = mutated } : instruction).ToArray()
            }).ToArray()
        }
    };
}
