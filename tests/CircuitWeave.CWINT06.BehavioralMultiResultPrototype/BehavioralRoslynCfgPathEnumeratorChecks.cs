using System.Reflection;
using System.Runtime.Loader;
using CircuitWeave.CWINT06.BehavioralMultiResultPrototype.Experimental;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

/// <summary>Held-out diagnostic coverage for path feasibility and Boolean predicate polarity.</summary>
internal static class BehavioralRoslynCfgPathEnumeratorChecks
{
    public static void Run(Compilation compilation, IMethodSymbol contradictory, IMethodSymbol repeated, byte[] pe)
    {
        BehavioralRoslynCfgPath[] contradictoryPaths = Enumerate(compilation, contradictory);
        BehavioralRoslynCfgPath[] repeatedPaths = Enumerate(compilation, repeated);
        Require(contradictoryPaths.Length == 2 && repeatedPaths.Length == 2,
            "Predicate normalization did not omit the contradictory terminal path or retain both feasible repeated-predicate paths.");
        foreach (BehavioralRoslynCfgPath path in contradictoryPaths.Concat(repeatedPaths))
            Require(path.Predicates.Count == 1 && path.Predicates[0].ValueId == "input.step",
                "Repeated branch tests were not normalized to one value predicate.");
        Require(contradictoryPaths.Select(path => path.Predicates[0].ExpectedValue).Order().SequenceEqual([false, true]) &&
                repeatedPaths.Select(path => path.Predicates[0].ExpectedValue).Order().SequenceEqual([false, true]),
            "Feasible paths do not form the expected Boolean predicate partition.");

        ControlFlowGraph cfg = CreateCfg(compilation, contradictory);
        Require(!BehavioralRoslynCfgPathEnumerator.TryEnumerate(cfg, _ => null).Accepted,
            "An unbound predicate in a nested/negated branch was accepted.");

        var context = new AssemblyLoadContext("r37-repeated-predicate-oracle", isCollectible: true);
        try
        {
            using var stream = new MemoryStream(pe, writable: false);
            Assembly assembly = context.LoadFromStream(stream);
            Func<bool, bool, bool> contradictorySource = assembly.GetType("Fixture")!
                .GetMethod("Contradictory")!.CreateDelegate<Func<bool, bool, bool>>();
            Func<bool, bool, bool> repeatedSource = assembly.GetType("Fixture")!
                .GetMethod("Repeated")!.CreateDelegate<Func<bool, bool, bool>>();
            int comparisons = 0;
            foreach (bool current in new[] { false, true })
            foreach (bool step in new[] { false, true })
            {
                Require(contradictorySource(current, step) == current &&
                        repeatedSource(current, step) == (step ? !current : current),
                    "Compiled C# disagrees with the independent repeated-predicate truth table.");
                comparisons += 2;
            }
            Require(comparisons == 8, "Repeated-predicate oracle did not cover all inputs and both source methods.");
        }
        finally
        {
            context.Unload();
        }

        Console.WriteLine("DiagnosticOnly Roslyn CFG repeated-predicate paths PASS; contradictoryPathsPruned=true; " +
            "samePredicatePathsNormalized=true; paths=2+2; compiledCSharpOracleVectors=8; " +
            "unboundPredicateRefused=true; productionAdmission=NotAdmitted.");
    }

    private static BehavioralRoslynCfgPath[] Enumerate(Compilation compilation, IMethodSymbol method)
    {
        ControlFlowGraph cfg = CreateCfg(compilation, method);
        return BehavioralRoslynCfgPathEnumerator.TryEnumerate(cfg, operation =>
        {
            if (operation is IParameterReferenceOperation parameter &&
                SymbolEqualityComparer.Default.Equals(parameter.Parameter, method.Parameters[1]))
                return new("input.step");
            if (operation is IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null,
                    Operand: IParameterReferenceOperation operand } &&
                SymbolEqualityComparer.Default.Equals(operand.Parameter, method.Parameters[1]))
                return new("input.step", Inverted: true);
            return null;
        }) is { Accepted: true, Paths: { } paths }
            ? paths.ToArray()
            : throw new InvalidDataException("Bound repeated-predicate CFG enumeration refused: " +
                BehavioralRoslynCfgPathEnumerator.TryEnumerate(cfg, _ => null).Refusal);
    }

    private static ControlFlowGraph CreateCfg(Compilation compilation, IMethodSymbol method)
    {
        SyntaxNode syntax = method.DeclaringSyntaxReferences.Single().GetSyntax();
        if (compilation.GetSemanticModel(syntax.SyntaxTree).GetOperation(syntax) is not IMethodBodyOperation body)
            throw new InvalidDataException("Roslyn method body is unavailable for repeated-predicate fixture.");
        return ControlFlowGraph.Create(body);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
