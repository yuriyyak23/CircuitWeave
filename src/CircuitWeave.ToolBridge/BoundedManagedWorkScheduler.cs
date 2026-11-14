namespace CircuitWeave.ToolBridge;

/// <summary>
/// Use Task.Run only for CPU-bound, trusted, synchronous C# work such as Roslyn graph analysis.
/// Cancellation before start is honored; a running delegate must cooperate with the token.
/// Never use this to launch CIRCT/Verilator/Yosys or to pretend to stop a noncooperative action.
/// </summary>
public interface IManagedWorkScheduler
{
    Task<T> RunCpuBoundAsync<T>(Func<CancellationToken, T> operation,
        CancellationToken cancellationToken = default);
}

public sealed class BoundedManagedWorkScheduler : IManagedWorkScheduler, IDisposable
{
    private readonly SemaphoreSlim _slots;

    public BoundedManagedWorkScheduler(int maxConcurrency)
    {
        if (maxConcurrency < 1) throw new ArgumentOutOfRangeException(nameof(maxConcurrency));
        _slots = new SemaphoreSlim(maxConcurrency, maxConcurrency);
    }

    public async Task<T> RunCpuBoundAsync<T>(Func<CancellationToken, T> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        await _slots.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return operation(cancellationToken);
            }, cancellationToken).ConfigureAwait(false);
        }
        finally { _slots.Release(); }
    }

    public void Dispose() => _slots.Dispose();
}
