using System.Security.Cryptography;
using System.Text.Json;
using System.Reflection;
using CircuitWeave.Orchestration;

internal static class CompilerStageCollectionMetricsChecks
{
    public static void Run()
    {
        var directory = Directory.CreateTempSubdirectory("cw-stage-metrics-");
        try
        {
            // Synthetic opaque bytes exercise the collection boundary and its counters.
            byte[] retained = [1, 3, 5, 7, 9];
            string digest = Convert.ToHexStringLower(SHA256.HashData(retained));
            string path = Path.Combine(directory.FullName, digest + ".cw-stage");
            File.WriteAllBytes(path, retained);

            var store = new CompilerStageStore(directory.FullName);
            int calls = 0;
            try
            {
                store.CollectRetainedCopies((pin, check, _) =>
                {
                    calls++;
                    Check(pin == digest, "collection queried the exact local address");
                    check([1, 3, 5, 7, 8]);
                    return true;
                });
                throw new Exception("A mismatched retained copy was accepted.");
            }
            catch (InvalidDataException ex) when (ex.Message == "Local checkpoint does not match its retained copy.") { }

            var failed = Expect(store, CompilerStageOperationOutcome.Failed, 1, 1, retained.Length, 0, 0);
            Check(calls == 1 && File.ReadAllBytes(path).SequenceEqual(retained), "failed comparison preserved the local copy");

            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            try
            {
                store.CollectRetainedCopies((_, _, _) => throw new Exception("Canceled collection queried authority."), cancel.Token);
                throw new Exception("Cancellation was ignored.");
            }
            catch (OperationCanceledException ex) when (ex.CancellationToken == cancel.Token) { }
            Expect(store, CompilerStageOperationOutcome.Canceled, 0, 0, 0, 0, 0);
            Check(File.Exists(path), "cancellation preserved the local copy");

            store.CollectRetainedCopies((pin, check, _) =>
            {
                calls++;
                Check(pin == digest, "retry queried the same content address");
                check(retained);
                return true;
            });
            Expect(store, CompilerStageOperationOutcome.Completed, 1, 1, retained.Length, 1, retained.Length);
            Check(calls == 2 && !File.Exists(path) && failed.RemovedEntries == 0, "successful collection removed exactly one copy");

            store.CollectRetainedCopies((_, _, _) => throw new Exception("Empty collection queried authority."));
            Expect(store, CompilerStageOperationOutcome.Completed, 0, 0, 0, 0, 0);
            using var report = JsonDocument.Parse(JsonSerializer.Serialize(store.Metrics));
            Check(report.RootElement.TryGetProperty(nameof(CompilerStageStoreMetrics.ManifestOpens), out _) &&
                  !report.RootElement.TryGetProperty(nameof(CompilerStageStoreMetrics.LatestCollection), out _),
                "structural metrics retain counters and exclude invocation telemetry");

            const int overBudget = 1025;
            for (int i = 0; i < overBudget; i++)
                File.WriteAllBytes(Path.Combine(directory.FullName, $"{i:x64}.cw-stage"), []);
            try
            {
                store.CollectRetainedCopies((_, _, _) => throw new Exception("Over-budget collection queried authority."));
                throw new Exception("The entry budget was ignored.");
            }
            catch (InvalidDataException ex) when (ex.Message == "Compiler stage collection exceeds the entry budget.") { }
            Expect(store, CompilerStageOperationOutcome.Failed, 0, 0, 0, 0, 0);
            Check(directory.EnumerateFiles("*.cw-stage").Count() == overBudget, "budget refusal preserved every entry");
        }
        finally
        {
            foreach (var file in directory.EnumerateFiles())
                file.Delete();
            directory.Delete();
        }
        Console.WriteLine("COST1 stage collection metrics PASS");
    }

    public static void DiscoveryCancellation()
    {
        foreach (bool returnEntry in new[] { true, false })
        {
            using var cancel = new CancellationTokenSource();
            bool disposed = false;
            IEnumerable<string> Pins()
            {
                try
                {
                    cancel.Cancel();
                    yield return "0000000000000000000000000000000000000000000000000000000000000000";
                }
                finally { disposed = true; }
            }
            IEnumerable<string> Empty()
            {
                try { cancel.Cancel(); yield break; }
                finally { disposed = true; }
            }
            var store = new CompilerStageStore(Path.GetFullPath(Path.GetTempPath()))
            { WorkspaceCheckpoints = _ => returnEntry ? Pins() : Empty() };
            var graph = new CompilerStageGraph(System.Collections.Immutable.ImmutableArray.Create(
                new CompilerStageKey(CompilerStep.Semantic, new string('a', 64),
                    System.Collections.Immutable.ImmutableArray<string>.Empty)));
            MethodInfo discover = typeof(CompilerStageStore).GetMethod("Discover", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var sequence = (System.Collections.IEnumerable)discover.Invoke(store, new object?[] { graph, CompilerStep.Bir, cancel.Token, null })!;
            System.Collections.IEnumerator iterator = sequence.GetEnumerator();
            try
            {
                try
                {
                    iterator.MoveNext();
                    throw new Exception("Discovery ignored cancellation from MoveNext.");
                }
                catch (OperationCanceledException) { }
            }
            catch (TargetInvocationException error) when (error.InnerException is OperationCanceledException) { }
            finally { (iterator as IDisposable)?.Dispose(); }
            Check(disposed, "discovery disposed canceled checkpoint enumerator");
        }
    }

    private static CompilerStageCollectionMeasurement Expect(CompilerStageStore store,
        CompilerStageOperationOutcome outcome, long queried, long examined, long examinedBytes, long removed, long removedBytes)
    {
        var measurement = store.Metrics.LatestCollection ?? throw new Exception("Missing collection measurement.");
        Check(measurement.Outcome == outcome && measurement.QueriedEntries == queried &&
              measurement.ExaminedEntries == examined && measurement.ExaminedBytes == examinedBytes &&
              measurement.RemovedEntries == removed && measurement.RemovedBytes == removedBytes,
            $"expected per-invocation {outcome} outcome and exact counts and byte totals, got {measurement}");
        Check(measurement.LockWait >= TimeSpan.Zero && measurement.Total >= measurement.LockWait,
            "elapsed durations use TimeSpan and include lock wait");
        return measurement;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("COST1 assertion failed: " + message);
    }
}
