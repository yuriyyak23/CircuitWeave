// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text;

namespace CircuitWeave.Verification.External.Eqy;

/// <summary>
/// Bounded, untrusted EQY report parser. The input is a copied report bundle,
/// not a signed or independently validated formal proof.
/// </summary>
public static class EqyReportParser
{
    private const int MaxArtifacts = 256;
    private const int MaxArtifactCharacters = 1_048_576;
    private const int MaxTotalArtifactBytes = 8_388_608;
    private const int MaxPartitions = 128;

    public static ExternalRtlEquivalenceObservation Read(EqyExecutionCapture run,
        string top, IReadOnlyList<EqyPort> expectedPorts)
    {
        if (run is null) return Refused("CW-EQY-ARTIFACTS");
        if (run.TimedOut) return Refused("CW-EQY-TIMEOUT");
        if (run.Truncated) return Refused("CW-EQY-TRUNCATED");
        if (run.Artifacts is null || run.Artifacts.Count is 0 or > MaxArtifacts ||
            expectedPorts is null || expectedPorts.Count is 0 or > 64 ||
            expectedPorts.Any(p => p is null || string.IsNullOrEmpty(p.Name) ||
                p.Width is < 1 or > 128) ||
            expectedPorts.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != expectedPorts.Count)
            return Refused("CW-EQY-ARTIFACTS");

        int totalBytes = 0;
        SortedDictionary<string, string> files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach ((string? path, string? value) in run.Artifacts)
        {
            if (string.IsNullOrEmpty(path) || path.Length > 240 ||
                path.StartsWith('/') || path.Contains('\\') || path.Contains(':') ||
                path.Any(char.IsControl) ||
                path.Split('/').Any(part => part is "" or "." or "..") ||
                value is null || value.Length > MaxArtifactCharacters ||
                files.ContainsKey(path) || !EqyIdentity.IsValidUtf8(value))
                return Refused("CW-EQY-ARTIFACTS");
            totalBytes += EqyIdentity.Utf8Length(value);
            if (totalBytes > MaxTotalArtifactBytes)
                return Refused("CW-EQY-ARTIFACTS");
            files.Add(path, value);
        }

        // The deterministic ledger binds all copied artifact bytes. It is *not* an
        // authenticated statement that EQY itself produced the supplied files.
        StringBuilder ledger = new StringBuilder("cw-eqy-artifacts/v2\n");
        foreach ((string? path, string? content) in files)
            ledger.Append(path.Length).Append(':').Append(path).Append(':')
                .Append(EqyIdentity.Utf8Length(content)).Append(':')
                .Append(EqyIdentity.Sha256(content)).Append('\n');
        string ledgerSha = EqyIdentity.Sha256(ledger.ToString());

        string[] required = new[] {
            "gold.ids", "gate_recoded.ids", "matched.ids", "partition.list",
            "summary_targets.list", "logfile.txt"
        };
        if (required.Any(path => !files.ContainsKey(path)))
            return Inconclusive("CW-EQY-INCOMPLETE", ledgerSha);

        if (!TryPortInventory(files["gold.ids"], top, expectedPorts, out HashSet<string>? goldBits) ||
            !TryPortInventory(files["gate_recoded.ids"], top, expectedPorts, out HashSet<string>? gateBits) ||
            !goldBits.SetEquals(gateBits))
            return Inconclusive("CW-EQY-PORTS", ledgerSha);

        HashSet<string> matchBits = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> seenGold = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> seenGate = new HashSet<string>(StringComparer.Ordinal);
        bool badMatch = false;
        foreach (string line in Lines(files["matched.ids"]))
        {
            string[] cells = Fields(line);
            if (cells.Length != 3) { badMatch = true; break; }
            if (cells[0] != top) continue;
            if (!seenGold.Add(cells[1]) || !seenGate.Add(cells[2]))
            {
                badMatch = true;
                break;
            }
            if (cells[1] == cells[2])
                matchBits.Add(cells[1]);
        }
        if (badMatch)
            return Inconclusive("CW-EQY-MATCH-FORMAT", ledgerSha);
        string[] unmatched = ExpectedBits(expectedPorts).Where(b => !matchBits.Contains(b))
            .OrderBy(b => b, StringComparer.Ordinal).ToArray();
        string unmatchedSha = EqyIdentity.Sha256(string.Join("\n", unmatched));
        if (unmatched.Length != 0)
            return Inconclusive("CW-EQY-UNMATCHED", ledgerSha, unmatchedSha, unmatched);

        // Actual upstream partition.list syntax is:
        // <module> <partition-name> [memory|xbits] : <primary-output-bit> ...
        // The first field is *not* a partition name.
        Dictionary<string, string[]> partitions = new Dictionary<string, string[]>(StringComparer.Ordinal);
        HashSet<string> coveredOutputs = new HashSet<string>(StringComparer.Ordinal);
        EqyPort[] outputs = expectedPorts.Where(p => p.IsOutput).ToArray();
        foreach (string line in Lines(files["partition.list"]))
        {
            string[] f = Fields(line);
            if (f.Length < 4 || f[0] != top || f[1].Length > 160 ||
                !f[1].StartsWith(top + ".", StringComparison.Ordinal))
                return Inconclusive("CW-EQY-PARTITIONS", ledgerSha, unmatchedSha);
            int sep = Array.IndexOf(f, ":");
            if (sep < 2 || sep == f.Length - 1 || f.Skip(2).Take(sep - 2)
                    .Any(attr => attr is "memory" or "xbits"))
                return Inconclusive("CW-EQY-UNSUPPORTED-PARTITION", ledgerSha, unmatchedSha);
            if (sep != 2 || !partitions.TryAdd(f[1], f[(sep + 1)..]))
                return Inconclusive("CW-EQY-PARTITIONS", ledgerSha, unmatchedSha);
            foreach (string token in f[(sep + 1)..])
                foreach (string bit in ExpandOutput(token, outputs))
                    coveredOutputs.Add(bit);
        }
        if (partitions.Count is 0 or > MaxPartitions ||
            !ExpectedBits(outputs).All(coveredOutputs.Contains))
            return Inconclusive("CW-EQY-PARTITIONS", ledgerSha, unmatchedSha);

        // summary_targets.list is generated by EQY itself and enumerates *all*
        // strategies that must be included in the final summary. Cross-check it.
        string[] targets = Lines(files["summary_targets.list"]).ToArray();
        HashSet<string> wanted = partitions.Keys.Select(p => $"strategies/{p}/simple/status")
            .ToHashSet(StringComparer.Ordinal);
        if (targets.Length != wanted.Count ||
            targets.Distinct(StringComparer.Ordinal).Count() != targets.Length ||
            !targets.ToHashSet(StringComparer.Ordinal).SetEquals(wanted))
            return Inconclusive("CW-EQY-STRATEGIES", ledgerSha, unmatchedSha);
        if (files.Keys.Any(p => p.StartsWith("strategies/", StringComparison.Ordinal) &&
            p.EndsWith("/status", StringComparison.Ordinal) && !wanted.Contains(p)))
            return Inconclusive("CW-EQY-STRATEGIES", ledgerSha, unmatchedSha);

        List<ExternalRtlPartitionObservation> results = new List<ExternalRtlPartitionObservation>();
        List<string> failedWitnesses = new List<string>();
        foreach (string? partition in partitions.Keys.OrderBy(p => p, StringComparer.Ordinal))
        {
            string statusPath = $"strategies/{partition}/simple/status";
            if (!files.TryGetValue(statusPath, out string? statusText))
                return Inconclusive("CW-EQY-STRATEGIES", ledgerSha, unmatchedSha);
            string status = statusText.Trim();
            // Fixed configuration has exactly one strategy and a fresh job; no
            // "PASS (cached)" replay, extra tokens or unknown strategy accepted.
            if (status is not ("PASS" or "FAIL" or "UNKNOWN" or "ERROR"))
                return Refused("CW-EQY-MALFORMED-STATUS");
            results.Add(new ExternalRtlPartitionObservation(partition, status));
            if (status == "FAIL")
            {
                string tracePath = $"strategies/{partition}/simple/trace.vcd";
                if (!files.TryGetValue(tracePath, out string? vcd) ||
                    !vcd.Contains("$enddefinitions", StringComparison.Ordinal) ||
                    !vcd.Contains("#", StringComparison.Ordinal))
                    return Inconclusive("CW-EQY-MISSING-WITNESS", ledgerSha, unmatchedSha);
                failedWitnesses.Add(tracePath + ":" + EqyIdentity.Sha256(vcd));
            }
        }

        bool allPass = results.All(p => p.StrategyStatus == "PASS");
        bool anyFail = results.Any(p => p.StrategyStatus == "FAIL");
        bool onlyKnown = results.All(p => p.StrategyStatus is "PASS" or "FAIL");
        bool hasPass = files.ContainsKey("PASS");
        bool hasFail = files.ContainsKey("FAIL");
        bool hasOther = new[] { "UNKNOWN", "ERROR", "TIMEOUT" }.Any(files.ContainsKey);
        string verdict = allPass && hasPass && !hasFail && !hasOther &&
            run.ExitCode == 0 ? "EQUIVALENT" :
            onlyKnown && anyFail && hasFail && !hasPass && !hasOther &&
            run.ExitCode == 2 ? "INEQUIVALENT" : "INCONCLUSIVE";
        string? witnessSha = failedWitnesses.Count == 0 ? null :
            EqyIdentity.Sha256(string.Join("\n", failedWitnesses.OrderBy(s => s, StringComparer.Ordinal)));

        return new ExternalRtlEquivalenceObservation(verdict, unmatchedSha, witnessSha, ledgerSha)
        {
            DiagnosticCode = verdict == "INCONCLUSIVE" ? "CW-EQY-INCONCLUSIVE" : null,
            Partitions = Array.AsReadOnly(results.ToArray()),
            UnmatchedPoints = Array.AsReadOnly(unmatched)
        };
    }

    private static bool TryPortInventory(string document, string top,
        IReadOnlyList<EqyPort> ports, out HashSet<string> allBits)
    {
        allBits = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, EqyPort> byName = ports.ToDictionary(p => p.Name, StringComparer.Ordinal);
        foreach (string line in Lines(document))
        {
            string[] f = Fields(line);
            if (f.Length >= 2 && f[1] == "." && f[0] != top)
                return false; // Hierarchical/multi-module design is outside this profile.
            string[] portTags = f.Where(x => x.StartsWith("P=", StringComparison.Ordinal)).ToArray();
            if (portTags.Length == 0) continue;
            if (portTags.Length != 1 || f.Length < 4 || f[0] != top ||
                f[2].Length < 4 || !f[2].StartsWith("w=", StringComparison.Ordinal) ||
                portTags[0] is not ("P=I" or "P=O"))
                return false;
            string[] limits = f[2][2..].Split(':');
            if (limits.Length != 2 ||
                !int.TryParse(limits[0], NumberStyles.None, CultureInfo.InvariantCulture, out int hi) ||
                !int.TryParse(limits[1], NumberStyles.None, CultureInfo.InvariantCulture, out int lo) ||
                hi < lo || lo < 0 || hi > 127)
                return false;

            string rawName = f[1];
            string baseName = rawName;
            int firstBit = lo;
            int lastBit = hi;
            int bracket = rawName.LastIndexOf('[');
            if (bracket >= 0)
            {
                if (!rawName.EndsWith(']') ||
                    !int.TryParse(rawName.AsSpan(bracket + 1, rawName.Length - bracket - 2),
                        NumberStyles.None, CultureInfo.InvariantCulture, out int idx) ||
                    lo != 0 || hi != 0)
                    return false;
                baseName = rawName[..bracket];
                firstBit = lastBit = idx;
            }
            if (!byName.TryGetValue(baseName, out EqyPort? declared) ||
                declared.IsOutput != (portTags[0] == "P=O") ||
                firstBit < 0 || lastBit >= declared.Width)
                return false;
            for (int bit = firstBit; bit <= lastBit; bit++)
                if (!allBits.Add(BitName(declared, bit)))
                    return false;
        }
        return allBits.SetEquals(ExpectedBits(ports));
    }

    private static IEnumerable<string> ExpandOutput(string name, EqyPort[] outputs)
    {
        foreach (EqyPort port in outputs)
        {
            if (name == port.Name)
            {
                for (int i = 0; i < port.Width; i++) yield return BitName(port, i);
                yield break;
            }
            if (!name.StartsWith(port.Name + "[", StringComparison.Ordinal) ||
                !name.EndsWith(']')) continue;
            string[] expr = name[(port.Name.Length + 1)..^1].Split(':');
            if (expr.Length is < 1 or > 2 ||
                !int.TryParse(expr[0], NumberStyles.None, CultureInfo.InvariantCulture, out int hi))
                yield break;
            int lo = hi;
            if (expr.Length == 2 &&
                !int.TryParse(expr[1], NumberStyles.None, CultureInfo.InvariantCulture, out lo))
                yield break;
            if (lo < 0 || hi < lo || hi >= port.Width) yield break;
            for (int i = lo; i <= hi; i++) yield return BitName(port, i);
            yield break;
        }
    }

    private static IEnumerable<string> ExpectedBits(IEnumerable<EqyPort> ports) =>
        ports.SelectMany(p => Enumerable.Range(0, p.Width).Select(i => BitName(p, i)));

    private static string BitName(EqyPort port, int bit) =>
        port.Width == 1 ? port.Name : port.Name + "[" + bit.ToString(CultureInfo.InvariantCulture) + "]";

    private static IEnumerable<string> Lines(string text) =>
        text.Split('\n').Select(l => l.Trim()).Where(l => l.Length != 0 && !l.StartsWith('#'));

    private static string[] Fields(string line) =>
        line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static ExternalRtlEquivalenceObservation Refused(string code) =>
        new("REFUSED", null, null, null) { DiagnosticCode = code };

    private static ExternalRtlEquivalenceObservation Inconclusive(string code,
        string reportSha, string? unmatchedSha = null, string[]? unmatched = null) =>
        new("INCONCLUSIVE", unmatchedSha, null, reportSha)
        {
            DiagnosticCode = code,
            UnmatchedPoints = Array.AsReadOnly(unmatched ?? Array.Empty<string>())
        };
}
