using CircuitWeave.Frontend.Roslyn;
using System.Text;

internal static class CompilationReuseChecks
{
    internal static void Run()
    {
        byte[] source = Encoding.UTF8.GetBytes("class C { public static int A() => 1; public static int B() => 2; }");
        byte[] core = File.ReadAllBytes(typeof(object).Assembly.Location);
        var inputs = new PinnedRoslynCandidateInputs("C.cs", "Reuse", source, core);
        var cancelled = new CancellationToken(true);
        void CheckCancellation()
        {
            try
            {
                inputs.Compile(cancelled);
                throw new InvalidOperationException("Cancelled compilation returned a result.");
            }
            catch (OperationCanceledException) { }
        }
        CheckCancellation();
        var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(() => inputs.Compile())).ToArray();
        if (!Task.WaitAll(tasks, TimeSpan.FromSeconds(15)))
            throw new TimeoutException("Concurrent compilation did not complete.");
        var first = tasks[0].Result;
        if (tasks.Any(task => !ReferenceEquals(first, task.Result)) ||
            first.GetTypeByMetadataName("C") is not { } type ||
            type.GetMembers("A").Length != 1 || type.GetMembers("B").Length != 1 ||
            ReferenceEquals(first, new PinnedRoslynCandidateInputs("C.cs", "Reuse", source, core).Compile()))
            throw new InvalidOperationException("Expected one compilation per input set, isolated from other snapshots.");
        CheckCancellation();
    }
}
