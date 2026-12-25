using System.Collections;
using CircuitWeave.Frontend;

internal static class RamImageLineageChecks
{
    public static void Run(IPersistentHardwareMemoryFrontend frontend, HardwareMemoryBirRequest request)
    {
        // Synthetic fixture extracted through the real frontend. The dictionary
        // mutates its backing after replay has copied the yielded bank.
        var bound = request with { SemanticSnapshotSha256 = new string('a', 64), RequireFrontendInputPin = true };
        byte[] bir = frontend.ExtractMemoryBir(bound, default).Bir
            ?? throw new InvalidOperationException("RAM lineage fixture extraction failed.");
        var baseline = frontend.MaterializeMemoryBir(bound, bir, default);
        if (!baseline.Accepted) throw new InvalidOperationException("RAM lineage baseline failed.");

        byte[] bank = [4, 3, 2, 1];
        var mutating = new MutatingBank(bank);
        var replay = frontend.MaterializeMemoryBir(bound with { AdditionalImages = mutating }, bir, default);
        if (!mutating.Mutated || !replay.Accepted || replay.Validated?.CanonicalDigest != baseline.Validated?.CanonicalDigest)
            throw new InvalidOperationException("Replay did not retain the copied RAM image.");

        byte[] mutableBir = bir.ToArray();
        var mutatePayload = new MutatingBank([4, 3, 2, 1], () => Array.Fill(mutableBir, (byte)0xFF));
        var snapshotReplay = frontend.MaterializeMemoryBir(bound with { AdditionalImages = mutatePayload }, mutableBir, default);
        if (!mutatePayload.Mutated || !snapshotReplay.Accepted ||
            snapshotReplay.Validated?.CanonicalDigest != baseline.Validated?.CanonicalDigest ||
            mutableBir.Any(value => value != 0xFF))
            throw new InvalidOperationException("Replay did not retain the copied BIR payload.");

        static void Refuses(IPersistentHardwareMemoryFrontend frontend, HardwareMemoryBirRequest request, byte[] bir)
        {
            try { frontend.MaterializeMemoryBir(request, bir, default); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Replay accepted substituted RAM images or alias contract.");
        }
        Refuses(frontend, bound with { AdditionalImages = new Dictionary<int, ReadOnlyMemory<byte>> { [1] = bank } }, bir);
        Refuses(frontend, bound with { InitialBytes = new byte[] { 9, 2, 3, 4 } }, bir);
        Refuses(frontend, bound with { MemoryAliasing = HardwareMemoryAliasing.Unspecified }, bir);
        Refuses(frontend, bound with { MemoryAliasing = (HardwareMemoryAliasing)int.MaxValue }, bir);
        Refuses(frontend, bound with { MemoryBackings = System.Collections.Immutable.ImmutableSortedDictionary<int, int>.Empty }, bir);
        Refuses(frontend, bound with { AdditionalImages = new Dictionary<int, ReadOnlyMemory<byte>> { [1] = new byte[3] } }, bir);
    }

    private sealed class MutatingBank(byte[] bytes, Action? afterCopy = null) : IReadOnlyDictionary<int, ReadOnlyMemory<byte>>
    {
        public bool Mutated { get; private set; }
        public int Count => 1;
        public IEnumerable<int> Keys => [1];
        public IEnumerable<ReadOnlyMemory<byte>> Values => [bytes];
        public ReadOnlyMemory<byte> this[int key] => key == 1 ? bytes : throw new KeyNotFoundException();
        public bool ContainsKey(int key) => key == 1;
        public bool TryGetValue(int key, out ReadOnlyMemory<byte> value)
        {
            value = bytes;
            return key == 1;
        }
        public IEnumerator<KeyValuePair<int, ReadOnlyMemory<byte>>> GetEnumerator()
        {
            yield return new(1, bytes);
            bytes[0] = 99;
            afterCopy?.Invoke();
            Mutated = true;
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
