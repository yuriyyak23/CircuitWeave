using System.Globalization;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification;

namespace CircuitWeave.Cli;

/// <summary>Checks physical write selections, including writes that leave a byte unchanged.</summary>
internal sealed class GuardedRamBankWrites
{
    private sealed record Cell(int Bank, int Address, HwRegisterNode Register, IReadOnlyList<HwMuxNode> Chain);

    private readonly Dictionary<(int Bank, int Address), Cell> cells = new();
    private readonly int probeBank;
    private readonly string[][] images;

    internal GuardedRamBankWrites(IReadOnlyDictionary<string, HwNode> nodes, GuardedRamWriteProbe wrapper)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(wrapper);
        probeBank = wrapper.Bank;
        foreach (var register in nodes.Values.OfType<HwRegisterNode>())
        {
            // Other register families, including captured RAM read ports, are outside this namespace.
            string[] parts = register.Id.Split('_');
            if (parts.Length != 4 || parts[0] != "cw" || parts[1] != "mem" ||
                !Ordinal(parts[2], out int bank) || !Ordinal(parts[3], out int address)) continue;
            Require(register.Type == new HwBitVectorType(8), "Invalid RAM cell width.");
            IReadOnlyList<HwMuxNode> chain;
            if (bank == probeBank)
            {
                Require(address < wrapper.Cells && address < wrapper.WriteChains.Count,
                    "Selected bank cell exceeds the probe range.");
                chain = wrapper.WriteChains[address];
            }
            else
            {
                var muxes = new List<HwMuxNode>();
                string wire = register.NextValue;
                while (wire != register.Id)
                {
                    Require(muxes.Count < 512 && nodes.GetValueOrDefault(wire) is HwMuxNode,
                        "RAM cell lacks its physical hold chain.");
                    var mux = (HwMuxNode)nodes[wire];
                    Require(mux.ResultType == register.Type, "RAM write mux width differs.");
                    muxes.Add(mux);
                    wire = mux.WhenFalse;
                }
                chain = muxes;
            }
            // Verify the supplied probe chain is the exact register hold chain as well.
            string next = register.NextValue;
            foreach (var mux in chain)
            {
                Require(next == mux.Id && mux.ResultType == register.Type, "RAM write chain differs.");
                next = mux.WhenFalse;
            }
            Require(next == register.Id && cells.TryAdd((bank, address), new(bank, address, register, chain)),
                "Invalid or repeated RAM cell.");
        }
        foreach (var group in cells.Values.GroupBy(c => c.Bank))
            Require(group.Select(c => c.Address).Order().SequenceEqual(Enumerable.Range(0, group.Count())),
                "RAM bank cells are not contiguous.");
        Require(Enumerable.Range(0, wrapper.Cells).All(i => cells.ContainsKey((probeBank, i))) &&
            wrapper.WriteChains.Count == wrapper.Cells, "Incomplete selected bank.");
        images = cells.Values.GroupBy(c => c.Bank).OrderBy(g => g.Key)
            .Select(g => g.OrderBy(c => c.Address).Select(c => c.Register.Id).ToArray()).ToArray();
        Require(images.Length is >= 1 and <= 4 && Enumerable.Range(0, images.Length).All(i => cells.ContainsKey((i, 0))),
            "Expected contiguous guarded RAM bank ordinals.");
    }

    internal int[][] Snapshot(IReadOnlyDictionary<string, HwScalarValue> state) =>
        images.Select(bank => bank.Select(id => (int)state[id].Bits).ToArray()).ToArray();

    internal bool Check(RamHwirEdge edge, IReadOnlyList<GuardedRamTrace.Store> stores, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(edge);
        ArgumentNullException.ThrowIfNull(stores);
        // A step can follow any number of registered read or hold cycles.
        // Consume the next vector group only when some physical writer fires.
        var active = new Dictionary<(int Bank, int Address), Stack<ulong>>();
        int selected = 0;
        foreach (var (key, cell) in cells)
        {
            token.ThrowIfCancellationRequested();
            foreach (var mux in cell.Chain)
            {
                if (edge.Read(mux.Condition).Bits.IsZero) continue;
                var value = edge.Read(mux.WhenTrue);
                Require(value.Type == cell.Register.Type && value.Bits >= 0 && value.Bits <= 255,
                    "Physical write data exceeds its byte width.");
                if (!active.TryGetValue(key, out var bytes)) active.Add(key, bytes = new());
                // The outermost mux is the latest write to this cell.
                bytes.Push((ulong)value.Bits);
                if (cell.Bank == probeBank) selected++;
            }
        }
        if (active.Count == 0) return false;
        Require(selected <= 1, "Multiple physical writes on the selected probe bank.");
        foreach (var store in stores)
        {
            token.ThrowIfCancellationRequested();
            var key = (store.Bank, store.Address);
            Require(store.Data is >= 0 and <= 255 && active.TryGetValue(key, out var bytes) &&
                bytes.TryPop(out ulong data) && data == (ulong)store.Data,
                $"Physical write selection differs on bank {store.Bank}, cell {store.Address}.");
        }
        Require(active.Values.All(bytes => bytes.Count == 0), "Unreported physical RAM write.");
        return true;
    }

    private static bool Ordinal(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 0 &&
        text == value.ToString(CultureInfo.InvariantCulture);

    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidDataException("FG14-GUARDED-BANK-WRITES: " + reason);
    }
}
