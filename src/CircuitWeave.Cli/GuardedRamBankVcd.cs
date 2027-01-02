using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Reads selected bank registers from a pinned, zero-delay Icarus waveform.</summary>
internal static class GuardedRamBankVcd
{
    private sealed record Map(string Schema, string PlanSha256, int Bank, Dictionary<string, Side> Sides);
    private sealed record Side(string RtlSha256, string[] Cells);
    private static readonly Regex Timescale = new(@"\$timescale\s+1\s*ps\s+\$end",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static InvalidDataException Refuse(string reason) => new("FG14-GUARDED-BANK-VCD: " + reason);

    internal static Dictionary<string, int> Verify(IReadOnlyDictionary<string, string> options,
        GuardedRamRtlInspectCommand.Prepared native, IReadOnlyDictionary<string, ExternalSimulationRequest> requests,
        IReadOnlyDictionary<string, ExternalSimulationObservation> captures, CancellationToken token)
    {
        byte[] raw = CpuWindowInspectCommand.ReadPinnedJson(options["--bank-waveform-map"],
            options["--bank-waveform-map-sha256"], 32 * 1024, token);
        var map = JsonSerializer.Deserialize<Map>(raw, ClockedParityCommand.Strict)
            ?? throw Refuse("Missing signal map.");
        byte[] reset = GuardedRamBankObservation.RequireResetBank(native);
        if (map.Schema != "circuitweave.ram-guarded-bank-vcd-map/v1" ||
            map.PlanSha256 != options["--plan-sha256"] || map.Bank != native.Bank ||
            map.Sides is null || map.Sides.Count != requests.Count)
            throw Refuse("Signal map differs from the pinned plan or bank.");

        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (name, request) in requests)
        {
            token.ThrowIfCancellationRequested();
            if (!map.Sides.TryGetValue(name, out var side) || side is null ||
                side.RtlSha256 != request.RtlSetDigest || side.Cells is null || side.Cells.Length != reset.Length ||
                side.Cells.Any(p => p is null || p.Length > 512 || !p.StartsWith("cw_ext03_tb/dut/", StringComparison.Ordinal)) ||
                side.Cells.Distinct(StringComparer.Ordinal).Count() != reset.Length)
                throw Refuse($"Cell map or RTL pin differs for {name}.");
            if (!name.EndsWith("-circt", StringComparison.Ordinal) &&
                side.Cells.Where((path, cell) => path != FormattableString.Invariant(
                    $"cw_ext03_tb/dut/cw_probe_dut/cw_mem_{map.Bank}_{cell}")).Any())
                throw Refuse($"Native cell paths differ for {name}.");

            string key = "--" + name + "-vcd";
            string pin = options[key + "-sha256"];
            if (request.RequestedWaveformFormats is not ["vcd"] || pin != captures[name].WaveformSha256)
                throw Refuse($"Waveform pin differs for {name}.");
            byte[] wave = CpuWindowInspectCommand.ReadPinnedJson(options[key], pin, 4 * 1024 * 1024, token);
            var scenario = request.Scenario ?? throw Refuse("Missing simulation scenario.");
            var snapshots = Read(wave, scenario, side.Cells, captures[name].Samples, name, token);
            result.Add(name, GuardedRamBankObservation.CheckSnapshots(scenario, reset, snapshots, name, token, native.StateProbe));
        }
        return result;
    }

    private static byte[][] Read(byte[] wave, ExternalSimulationScenario scenario, string[] paths,
        IReadOnlyList<ExternalSimulationSample> captured, string side, CancellationToken token)
    {
        string text = new UTF8Encoding(false, true).GetString(wave);
        const string endMarker = "$enddefinitions $end";
        int end = text.IndexOf(endMarker, StringComparison.Ordinal);
        if (end < 0) throw Refuse($"Missing declaration terminator for {side}.");
        string header = text[..end];
        if (Timescale.Matches(header).Count != 1)
            throw Refuse($"Expected a 1 ps timescale for {side}.");

        string clock = scenario.ClockedPair!.ClockPort;
        var wanted = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < paths.Length; i++) wanted.Add(paths[i], i);
        wanted.Add("cw_ext03_tb/" + clock, paths.Length);
        var outputs = scenario.Ports.Where(port => port.Direction == ExternalSimulationDirection.Output).ToArray();
        var inputs = scenario.Ports.Where(port => port.Direction == ExternalSimulationDirection.Input && port.Name != clock).ToArray();
        var ports = outputs.Concat(inputs).ToArray();
        int outputStart = paths.Length + 1;
        int inputStart = outputStart + outputs.Length;
        var widths = Enumerable.Repeat(8, paths.Length).Append(1).Concat(ports.Select(p => p.Width)).ToArray();
        for (int i = 0; i < ports.Length; i++) wanted.Add("cw_ext03_tb/" + ports[i].Name, outputStart + i);
        var found = new HashSet<string>(StringComparer.Ordinal);
        var symbols = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var scopes = new List<string>();
        foreach (string line in header.Split('\n'))
        {
            token.ThrowIfCancellationRequested();
            string trimmed = line.Trim();
            if (trimmed.StartsWith("$scope ", StringComparison.Ordinal))
            {
                var fields = Fields(trimmed);
                if (fields.Length != 4 || fields[^1] != "$end" || scopes.Count >= 64 ||
                    fields[2].Contains('/')) throw Refuse($"Invalid VCD scope for {side}.");
                scopes.Add(fields[2]);
            }
            else if (trimmed == "$upscope $end")
            {
                if (scopes.Count == 0) throw Refuse($"Unbalanced VCD scope for {side}.");
                scopes.RemoveAt(scopes.Count - 1);
            }
            else if (trimmed.StartsWith("$var ", StringComparison.Ordinal))
            {
                var fields = Fields(trimmed);
                if (fields.Length is not (6 or 7) || fields[^1] != "$end" || fields[4].Contains('/'))
                    throw Refuse($"Invalid signal declaration for {side}.");
                string path = string.Join('/', scopes) + "/" + fields[4];
                if (!wanted.TryGetValue(path, out int index)) continue;
                // The map identifies a whole cell, with data bit zero at the
                // least significant position. Width alone cannot prove this.
                if (index < paths.Length &&
                    (fields[1] is not ("reg" or "wire" or "logic") ||
                     fields.Length == 7 && fields[5] != "[7:0]"))
                    throw Refuse($"Expected an eight-bit bank vector in descending bit order for {side}, {path}.");
                if (fields[2] != widths[index].ToString(CultureInfo.InvariantCulture) || !found.Add(path))
                    throw Refuse($"Signal width or alias differs for {side}, {path}.");
                if (!symbols.TryGetValue(fields[3], out var aliases))
                    symbols.Add(fields[3], aliases = []);
                // Different outputs can legally have the same VCD symbol.
                // Distinct bank cells require distinct observable signals.
                if (aliases.Any(slot => widths[slot] != widths[index] ||
                    slot >= inputStart || index >= inputStart ||
                    (slot < paths.Length && index < paths.Length) || slot == paths.Length || index == paths.Length))
                    throw Refuse($"Incompatible signal alias for {side}, {path}.");
                aliases.Add(index);
            }
        }
        if (scopes.Count != 0 || found.Count != wanted.Count)
            throw Refuse($"Missing top-level port or selected Q declaration for {side}.");
        return ReadValues(text[(end + endMarker.Length)..], scenario, captured,
            symbols, widths, outputs, inputs, paths.Length, side, token);
    }

    private static byte[][] ReadValues(string body, ExternalSimulationScenario scenario,
        IReadOnlyList<ExternalSimulationSample> captured, Dictionary<string, List<int>> symbols,
        int[] widths, ExternalSimulationPort[] outputs, ExternalSimulationPort[] inputs,
        int cells, string side, CancellationToken token)
    {
        var snapshots = new byte[(scenario.Vectors.Count + 1) / 2][];
        var values = new ulong?[widths.Length];
        var cellChanged = new bool[cells];
        var outputBits = new Dictionary<string, string>(outputs.Length, StringComparer.Ordinal);
        int index = -1;
        bool dump = false, inDump = false;

        // The next input assignment shares the display timestamp. Use settled Q
        // in each stimulus slot before that next assignment changes the clock.
        void CompleteSlot()
        {
            if (index < 0 || index >= scenario.Vectors.Count) return;
            bool high = index % 2 == 0;
            if (values[cells] != (high ? 1UL : 0UL))
                throw Refuse($"Clock differs for {side} at stimulus {index}.");
            for (int i = 0; i < inputs.Length; i++)
            {
                string port = inputs[i].Name;
                ulong expected = Convert.ToUInt64(scenario.Vectors[index].Inputs[port], 16);
                if (values[cells + 1 + outputs.Length + i] != expected)
                    throw Refuse($"Input {port} differs from the planned stimulus for {side} at stimulus {index}.");
            }
            for (int i = 0; i < outputs.Length; i++)
            {
                var port = outputs[i];
                ulong bits = values[cells + 1 + i] ??
                    throw Refuse($"Unknown output for {side} at stimulus {index}, port {port.Name}.");
                outputBits[port.Name] = bits.ToString("x", CultureInfo.InvariantCulture).PadLeft((port.Width + 3) / 4, '0');
            }
            if (ExternalSimulationDigests.PackOutputs(outputs, outputBits) != captured[index].ActualHex)
                throw Refuse($"Top-level outputs differ from the capture transcript for {side} at stimulus {index}.");
            if (!high) return;
            var state = new byte[cells];
            for (int cell = 0; cell < cells; cell++)
            {
                state[cell] = (byte)(values[cell] ??
                    throw Refuse($"Unknown Q for {side} at stimulus {index}, cell {cell}."));
            }
            snapshots[index / 2] = state;
        }

        using var lines = new StringReader(body);
        while (lines.ReadLine() is { } line)
        {
            token.ThrowIfCancellationRequested();
            ReadOnlySpan<char> row = line.AsSpan().Trim();
            if (row.IsEmpty) continue;
            switch (row[0])
            {
                case '#':
                    if (inDump || !ulong.TryParse(row[1..], NumberStyles.None, CultureInfo.InvariantCulture, out ulong tick) ||
                        tick != (ulong)(index + 1) * 1000 || index >= scenario.Vectors.Count - 1 &&
                        tick != (ulong)scenario.Vectors.Count * 1000)
                        throw Refuse($"Unexpected VCD timestamp for {side}.");
                    CompleteSlot();
                    index++;
                    Array.Clear(cellChanged);
                    break;
                case '$':
                    if (row.SequenceEqual("$dumpvars") && index == 0 && !dump)
                        dump = inDump = true;
                    else if (row.SequenceEqual("$end") && inDump)
                        inDump = false;
                    else
                        throw Refuse($"Unsupported VCD body directive for {side}.");
                    break;
                case 'b':
                case 'B':
                    int split = row.IndexOfAny(' ', '\t');
                    if (split < 2) throw Refuse($"Malformed VCD vector for {side}.");
                    Update(row[split..].Trim(), row[1..split], scalar: false);
                    break;
                case '0':
                case '1':
                case 'x':
                case 'X':
                case 'z':
                case 'Z':
                    Update(row[1..], row[..1], scalar: true);
                    break;
                default:
                    throw Refuse($"Unsupported VCD value change for {side}.");
            }
        }
        if (!dump || inDump || index < scenario.Vectors.Count - 1)
            throw Refuse($"Incomplete VCD trace for {side}.");
        CompleteSlot();
        return snapshots;

        void Update(ReadOnlySpan<char> symbol, ReadOnlySpan<char> bits, bool scalar)
        {
            if (!symbols.TryGetValue(symbol.ToString(), out var slots)) return;
            // A shortened binary vector (b1) is legal. A scalar change (1)
            // cannot be used to overwrite a multi-bit observation.
            if (index < 0 || index >= scenario.Vectors.Count || bits.IsEmpty || bits.Length > widths[slots[0]] ||
                scalar && widths[slots[0]] != 1)
                throw Refuse($"Invalid selected signal update for {side}.");
            ulong value = 0;
            bool unknown = false;
            foreach (char bit in bits)
            {
                if (bit is '0' or '1') value = (value << 1) | (uint)(bit - '0');
                else if (bit is 'x' or 'X' or 'z' or 'Z') unknown = true;
                else throw Refuse($"Malformed selected signal update for {side}.");
            }
            ulong? next = unknown ? null : value;
            foreach (int slot in slots)
            {
                if (slot < cells && index > 0 && values[slot] != next)
                {
                    if (index % 2 != 0)
                        throw Refuse($"Q changed on a falling edge for {side} at stimulus {index}, cell {slot}.");
                    // A synchronous cell may settle once at a rising edge.
                    // The settled value is later checked against the bank model.
                    if (next is null || cellChanged[slot])
                        throw Refuse($"Unexpected Q transition for {side} at stimulus {index}, cell {slot}.");
                    cellChanged[slot] = true;
                }

                // The harness drives each input once at the start of the slot.
                // A later restore must not hide an extra clock or input change.
                if ((slot == cells || slot >= cells + 1 + outputs.Length) && values[slot] != next)
                {
                    string port = slot == cells ? scenario.ClockedPair!.ClockPort : inputs[slot - cells - 1 - outputs.Length].Name;
                    ulong expected = Convert.ToUInt64(scenario.Vectors[index].Inputs[port], 16);
                    if (next != expected)
                        throw Refuse($"Unexpected transition on {port} for {side} at stimulus {index}.");
                }
                values[slot] = next;
            }
        }
    }

    private static string[] Fields(string line) =>
        line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
}
