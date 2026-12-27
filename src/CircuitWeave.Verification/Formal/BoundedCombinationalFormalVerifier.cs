using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Verification.Formal;

/// <summary>
/// Exact external inputs. Source and target snapshots are DIGEST BINDINGS, not
/// a certification that the supplied C# body or target were independently audited.
/// All file names are fixed to prevent directory traversal or hidden dependencies.
/// </summary>
public sealed record BoundedFormalPropertySet(
    string SchemaVersion,
    string SourceSha256,
    string SourceIdentitySha256,
    string HwirSha256,
    string RtlSha256,
    string TargetSha256,
    IReadOnlyList<string> OutputPorts);

/// <summary>
/// Exhaustive 2-state combinational miter against an independently supplied RTL file,
/// using Yosys' real SAT engine. No sequential bound, source equivalence, lock
/// qualification, or accepted RTL is inferred from this single adapter.
/// </summary>
public sealed class BoundedCombinationalFormalVerifier(
    IFormalToolRegistry tools, TimeSpan? timeout = null) : IHardwareFormalVerifier
{
    private const string Schema = "cw-p07/formal-v1";
    private const string RefModule = "cw_p07_reference";
    private const string MiterModule = "cw_p07_miter";
    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(30);

    public async Task<VerificationEvidence> VerifyAsync(HwValidatedDesign design,
        string rtlDirectory, string propertySet, CancellationToken cancellationToken = default)
    {
        string source = "", hwir = design?.CanonicalDigest ?? "", rtl = "", toolchain = "";
        string? work = null;
        string? evidenceId = null;
        int? exitCode = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (design is null || string.IsNullOrWhiteSpace(rtlDirectory) ||
                (!Directory.Exists(rtlDirectory) ||
                 new DirectoryInfo(rtlDirectory).LinkTarget is not null) || propertySet is null ||
                Encoding.UTF8.GetByteCount(propertySet) > 16_384)
                throw new FormalRefusal("HWF0700", "Missing design, proof property set or RTL directory.");

            // Reject duplicate, unknown or ambiguously cased property keys before DTO binding.
            BoundedFormalPropertySet spec;
            try { spec = StrictPropertySet(propertySet); }
            catch (JsonException)
            {
                throw new FormalRefusal("HWF0700", "Property set has malformed JSON.");
            }
            if (spec.SchemaVersion != Schema ||
                !IsSha(spec.SourceSha256) || !IsSha(spec.SourceIdentitySha256) ||
                !IsSha(spec.HwirSha256) || !IsSha(spec.RtlSha256) ||
                !IsSha(spec.TargetSha256) || spec.OutputPorts is null)
                throw new FormalRefusal("HWF0700", "Malformed or unpinned cw-p07/formal-v1 property set.");

            // Deep-copy every admitted mutable HWIR collection *before* revalidation.
            // Subsequent caller mutations must not change the module the solver proves.
            HwValidatedDesign frozen = FreezeDesign(design);
            HwValidationResult fresh = new ScalarCombinationalHardwareIrValidator()
                .Validate(frozen.Design, cancellationToken);
            if (!fresh.Accepted || fresh.Validated is null ||
                fresh.Validated.CanonicalDigest != design.CanonicalDigest ||
                fresh.Validated.CanonicalDigest != spec.HwirSha256)
                throw new FormalRefusal("HWF0701", "Semantic HWIR admission/digest did not reproduce.");
            hwir = fresh.Validated.CanonicalDigest;
            HwModule module = fresh.Validated.Design.Modules.Single();
            if (module.Nodes.Count > 128 || module.Ports.Count > 16 ||
                module.ClockDomains is { Count: > 0 } ||
                module.Ports.Any(p => p.Type.Width is < 1 or > 32 ||
                    p.Type.FourState || p.Kind != HwSignalKind.Data) ||
                module.Nodes.Any(n => n switch
                {
                    HwConstantNode c => c.Type.Width is < 1 or > 32,
                    HwOperationNode o => o.ResultType.Width is < 1 or > 32,
                    HwOutputDriveNode => false,
                    _ => true
                }) || !Identifier(module.Name) ||
                module.Name is RefModule or MiterModule)
                throw new FormalRefusal("HWF0702", "Only <=128 nodes, <=16 ports and 1..32-bit combinational gates.");
            if (module.Origin is not { Role: HwSourceRole.Primary } ||
                module.Origin.IdentityDigest != spec.SourceIdentitySha256)
                throw new FormalRefusal("HWF0703", "Source symbol identity is not bound to primary origin.");
            string[] expectedOutputs = module.Ports.Where(p => p.Direction == HwPortDirection.Output)
                .Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();
            if (expectedOutputs.Length == 0 || spec.OutputPorts.Count != expectedOutputs.Length ||
                spec.OutputPorts.Any(p => p is null || !Identifier(p)) ||
                !expectedOutputs.SequenceEqual(spec.OutputPorts.Order(StringComparer.Ordinal)) ||
                module.Ports.Any(p => !Identifier(p.Name) ||
                    p.Name.StartsWith("cw_node_", StringComparison.Ordinal)))
                throw new FormalRefusal("HWF0704", "Every output must be an explicit named equivalence property.");

            byte[] sourceBytes = SnapshotBytes(rtlDirectory, "source.snapshot", 1024 * 1024);
            byte[] rtlBytes = SnapshotBytes(rtlDirectory, "candidate.sv", 1024 * 1024);
            byte[] targetBytes = SnapshotBytes(rtlDirectory, "target.snapshot", 64 * 1024);
            source = Sha(sourceBytes);
            rtl = Sha(rtlBytes);
            string target = Sha(targetBytes);
            if (source != spec.SourceSha256 || rtl != spec.RtlSha256 ||
                target != spec.TargetSha256)
                throw new FormalRefusal("HWF0703", "Source, RTL or target immutable snapshot changed.");
            string candidate = new UTF8Encoding(false, true).GetString(rtlBytes);
            if (!SafeRtlSurface(candidate, module.Name))
                throw new FormalRefusal("HWF0705", "RTL uses unsupported macros, modules or sequential/4-state syntax.");

            if (tools is null)
                throw new FormalRefusal("HWF0707", "Formal tool registry is unavailable.");
            FormalToolPin pin = tools.Resolve("yosys") ??
                throw new FormalRefusal("HWF0707", "Formal tool registry returned no solver.");
            FormalProcess.CheckPin(pin);
            toolchain = Sha(Encoding.UTF8.GetBytes(
                $"yosys/sat\n{pin.ExactVersion}\n{pin.Sha256}\n{target}\n"));
            evidenceId = "cw-p07-" + Sha(Encoding.UTF8.GetBytes(
                $"{Schema}\n{source}\n{hwir}\n{rtl}\n{target}\n{toolchain}\n{Sha(Encoding.UTF8.GetBytes(propertySet))}\n"))[..24];
            string artifactRoot = Path.Combine(rtlDirectory, "cw-p07-artifacts");
            if (Directory.Exists(artifactRoot) &&
                new DirectoryInfo(artifactRoot).LinkTarget is not null)
                throw new FormalRefusal("HWF0712", "Artifact parent must not be a symlink.");
            work = Path.Combine(artifactRoot, evidenceId);
            if (Directory.Exists(work))
                throw new FormalRefusal("HWF0712", "Proof artifact is immutable; use a new isolated workspace.");
            Directory.CreateDirectory(work);
            WriteBytesCancellable(Path.Combine(work, "source.snapshot"), sourceBytes, cancellationToken);
            WriteBytesCancellable(Path.Combine(work, "target.snapshot"), targetBytes, cancellationToken);
            File.WriteAllText(Path.Combine(work, "property-set.json"), propertySet, new UTF8Encoding(false));
            WriteBytesCancellable(Path.Combine(work, "candidate.sv"), rtlBytes, cancellationToken);
            File.WriteAllText(Path.Combine(work, "reference.sv"), ReferenceVerilog(module),
                new UTF8Encoding(false));

            FormalProcessResult version = await FormalProcess.RunAsync(pin, work, "-V", _timeout, cancellationToken);
            File.WriteAllText(Path.Combine(work, "yosys.version.log"),
                version.Output + version.Error, new UTF8Encoding(false));
            if (version.ExitCode != 0 || version.Error.Length != 0 ||
                version.Output.Trim() != pin.ExactVersion)
                throw new FormalRefusal("HWF0708", "Pinned Yosys version does not match executable output.");

            File.WriteAllText(Path.Combine(work, "elaborate.ys"),
                $"read_verilog -sv candidate.sv\nhierarchy -check -top {module.Name}\n" +
                "proc\nopt\ncheck -assert\nwrite_json candidate.json\n");
            FormalProcessResult elaborate = await FormalProcess.RunAsync(pin, work, "elaborate.ys",
                _timeout, cancellationToken);
            File.WriteAllText(Path.Combine(work, "yosys.elaborate.log"),
                elaborate.Output + elaborate.Error, new UTF8Encoding(false));
            exitCode = elaborate.ExitCode;
            if (elaborate.ExitCode != 0)
                throw new FormalRefusal("HWF0706", "RTL elaboration, driver or topology checks failed.");
            VerifyElaboratedRtl(Path.Combine(work, "candidate.json"), module);

            File.WriteAllText(Path.Combine(work, "proof.ys"),
                $"read_verilog -sv candidate.sv reference.sv\n" +
                $"miter -equiv -make_outputs {RefModule} {module.Name} {MiterModule}\n" +
                $"hierarchy -check -top {MiterModule}\nflatten\nproc\nopt\ntechmap\nopt\n" +
                "check -assert\nsat -prove trigger 0 -show-inputs -show-outputs -dump_vcd counterexample.vcd cw_p07_miter\n");
            FormalProcessResult proof = await FormalProcess.RunAsync(pin, work, "proof.ys",
                _timeout, cancellationToken);
            exitCode = proof.ExitCode;
            File.WriteAllText(Path.Combine(work, "yosys.proof.log"),
                proof.Output + proof.Error, new UTF8Encoding(false));
            FormalProcess.CheckPin(pin);
            // Never grep a free-form substring: require exactly one genuine Yosys
            // SAT pass result line, not text echoed from untrusted input/logs.
            MatchCollection verdicts = Regex.Matches(proof.Output,
                @"(?m)^[ \t]*SAT proof finished - (?<result>no model found: SUCCESS!|model found: FAIL!)[ \t]*\r?$");
            if (proof.ExitCode != 0 || verdicts.Count != 1)
                throw new FormalRefusal("HWF0710", "Solver did not return a unique genuine SAT/UNSAT verdict.");
            bool success = verdicts[0].Groups["result"].Value == "no model found: SUCCESS!";
            bool failure = !success;
            if (failure && (!File.Exists(Path.Combine(work, "counterexample.vcd")) ||
                new FileInfo(Path.Combine(work, "counterexample.vcd")).Length < 16))
                throw new FormalRefusal("HWF0710", "SAT result has no independently recorded witness VCD.");

            VerificationDisposition disposition = success ? VerificationDisposition.Passed : VerificationDisposition.Failed;
            string? reason = success ? null : "HWF0714: SAT counterexample; see counterexample.vcd";
            string digest = Ledger(work, evidenceId, disposition, source, hwir, rtl, target,
                spec.SourceIdentitySha256, Sha(Encoding.UTF8.GetBytes(propertySet)),
                pin, reason);
            return new VerificationEvidence(evidenceId, VerificationStage.BoundedFormal,
                disposition, source, hwir, rtl, toolchain, "yosys -s proof.ys",
                exitCode, digest, reason)
            {
                ToolBinarySha256 = pin.Sha256,
                ToolVersion = pin.ExactVersion,
                TargetDigest = target,
                InputSha256 = Sha(Encoding.UTF8.GetBytes(propertySet)),
                OutputSha256 = Sha(Encoding.UTF8.GetBytes(proof.Output + proof.Error)),
                DiagnosticCode = success ? null : "HWF0714"
            };
        }
        catch (OperationCanceledException)
        {
            return Block("HWF0711: Formal proof cancelled.", work, evidenceId,
                source, hwir, rtl, toolchain, exitCode);
        }
        catch (FormalRefusal ex)
        {
            return Block(ex.Message, work, evidenceId, source, hwir, rtl, toolchain, exitCode);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Block("HWF0713: Artifact, JSON or solver failure: " + ex.GetType().Name,
                work, evidenceId, source, hwir, rtl, toolchain, exitCode);
        }
    }

    private static VerificationEvidence Block(string reason, string? work, string? id,
        string source, string hwir, string rtl, string tools, int? code)
    {
        string? digest = null;
        if (work is not null && Directory.Exists(work))
        {
            try
            {
                // Failure artifacts remain evidence of a BLOCKED run, not proof of SAT/UNSAT.
                digest = Ledger(work, id!, VerificationDisposition.Blocked, source, hwir, rtl,
                    "", "", "", null, reason);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { /* No artificial successful evidence on artifact failure. */ }
        }
        return new VerificationEvidence(id ?? "cw-p07-blocked", VerificationStage.BoundedFormal,
            VerificationDisposition.Blocked, source, hwir, rtl, tools,
            "yosys -s proof.ys", code, digest, reason)
        {
            DiagnosticCode = Regex.Match(reason, @"\AHWF[0-9]{4}:").Value.TrimEnd(':')
        };
    }

    private static string Ledger(string work, string id, VerificationDisposition disposition,
        string source, string hwir, string rtl, string target, string sourceIdentity,
        string properties, FormalToolPin? pin, string? reason)
    {
        var entries = Directory.GetFiles(work).Select(path => new
        {
            file = Path.GetFileName(path),
            sha256 = Sha(File.ReadAllBytes(path))
        }).OrderBy(p => p.file, StringComparer.Ordinal).ToArray();
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "cw-p07/artifact-ledger-v1", evidenceId = id, disposition,
            sourceSha256 = source, sourceIdentitySha256 = sourceIdentity,
            hwirSha256 = hwir, rtlSha256 = rtl, targetSha256 = target,
            propertySetSha256 = properties, solver = pin?.Id,
            solverVersion = pin?.ExactVersion, solverSha256 = pin?.Sha256,
            reason, artifacts = entries
        });
        using (FileStream stream = new FileStream(Path.Combine(work, "evidence.json"),
            FileMode.CreateNew, FileAccess.Write, FileShare.None))
            stream.Write(bytes);
        return Sha(bytes);
    }

    private static BoundedFormalPropertySet StrictPropertySet(string json)
    {
        using JsonDocument parsed = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 8
        });
        if (parsed.RootElement.ValueKind != JsonValueKind.Object)
            throw new FormalRefusal("HWF0700", "Property set must be an object.");
        HashSet<string> expected = new HashSet<string>(StringComparer.Ordinal)
        {
            nameof(BoundedFormalPropertySet.SchemaVersion),
            nameof(BoundedFormalPropertySet.SourceSha256),
            nameof(BoundedFormalPropertySet.SourceIdentitySha256),
            nameof(BoundedFormalPropertySet.HwirSha256),
            nameof(BoundedFormalPropertySet.RtlSha256),
            nameof(BoundedFormalPropertySet.TargetSha256),
            nameof(BoundedFormalPropertySet.OutputPorts)
        };
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty p in parsed.RootElement.EnumerateObject())
        {
            if (!expected.Contains(p.Name) || !seen.Add(p.Name))
                throw new FormalRefusal("HWF0700", "Duplicate or unknown property-set key.");
            if (p.Name == nameof(BoundedFormalPropertySet.OutputPorts))
            {
                if (p.Value.ValueKind != JsonValueKind.Array ||
                    p.Value.GetArrayLength() is < 1 or > 16 ||
                    p.Value.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String))
                    throw new FormalRefusal("HWF0700", "OutputPorts requires a bounded string array.");
            }
            else if (p.Value.ValueKind != JsonValueKind.String)
                throw new FormalRefusal("HWF0700", "Property-set digest/schema fields must be strings.");
        }
        if (seen.Count != expected.Count)
            throw new FormalRefusal("HWF0700", "Property set omits required digest/coverage fields.");
        return JsonSerializer.Deserialize<BoundedFormalPropertySet>(json) ??
            throw new FormalRefusal("HWF0700", "Invalid property-set payload.");
    }

    private static HwValidatedDesign FreezeDesign(HwValidatedDesign source)
    {
        HwDesign design = source.Design;
        HwModule[] modules = design.Modules.Select(module => module with
        {
            Ports = module.Ports.ToArray(),
            Nodes = module.Nodes.Select(node => node is HwOperationNode operation
                ? operation with { Operands = operation.Operands.ToArray() }
                : node).ToArray(),
            Instances = module.Instances.ToArray(),
            Contract = module.Contract is null ? null
                : module.Contract with { Ports = module.Contract.Ports.ToArray() },
            ArchitecturalTags = module.ArchitecturalTags is null ? null
                : module.ArchitecturalTags.ToDictionary(e => e.Key, e => e.Value,
                    StringComparer.Ordinal),
            ClockDomains = module.ClockDomains?.ToArray()
        }).ToArray();
        return source with
        {
            Design = design with { Modules = modules, Evidence = design.Evidence.ToArray() },
            Diagnostics = source.Diagnostics.ToArray()
        };
    }

    private static bool IsSha(string? value) =>
        value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool Identifier(string? value) =>
        value is { Length: > 0 and <= 80 } &&
        Regex.IsMatch(value, @"\A[a-zA-Z_][a-zA-Z0-9_]*\z") &&
        value is not ("module" or "endmodule" or "input" or "output" or "wire" or
            "logic" or "assign" or "signed" or "reg" or "always" or "initial");

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes))
        .ToLowerInvariant();

    private static string HashFile(string directory, string name, long limit) =>
        Sha(SnapshotBytes(directory, name, limit));

    private static void WriteBytesCancellable(string path, byte[] bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        bool created = false;
        try
        {
            using FileStream stream = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                64 * 1024, FileOptions.WriteThrough);
            created = true;
            for (int offset = 0; offset < bytes.Length;)
            {
                token.ThrowIfCancellationRequested();
                int count = Math.Min(64 * 1024, bytes.Length - offset);
                stream.Write(bytes, offset, count);
                offset += count;
            }
            token.ThrowIfCancellationRequested();
            stream.Flush(flushToDisk: true);
        }
        catch
        {
            if (created)
            {
                try
                {
                    FileInfo info = new(path);
                    if (info.Length == bytes.Length &&
                        ReadSameBytes(path, bytes, token))
                        File.Delete(path);
                }
                catch { /* Preserve the original cancellation or write failure. */ }
            }
            throw;
        }
    }

    private static bool ReadSameBytes(string path, byte[] expected, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.SequentialScan);
        byte[] actual = GC.AllocateUninitializedArray<byte>(expected.Length);
        int offset = 0;
        while (offset < actual.Length)
        {
            token.ThrowIfCancellationRequested();
            int read = stream.Read(actual, offset, actual.Length - offset);
            if (read == 0) return false;
            offset += read;
        }
        token.ThrowIfCancellationRequested();
        return stream.ReadByte() == -1 && actual.AsSpan().SequenceEqual(expected);
    }

    private static byte[] SnapshotBytes(string directory, string name, long limit)
    {
        string path = Path.Combine(directory, name);
        FileInfo info = new FileInfo(path);
        if (!info.Exists || info.LinkTarget is not null || info.Length > limit)
            throw new FormalRefusal("HWF0703", $"Snapshot '{name}' missing, linked or too large.");
        return File.ReadAllBytes(path);
    }

    private static bool SafeRtlSurface(string rtl, string moduleName)
    {
        if (Regex.Matches(rtl, @"\bmodule\s+[a-zA-Z_]\w*").Count != 1 ||
            Regex.Matches(rtl, @"\bendmodule\b").Count != 1 ||
            !Regex.IsMatch(rtl, @"\bmodule\s+" + Regex.Escape(moduleName) + @"\b"))
            return false;
        return !Regex.IsMatch(rtl,
            @"`|\b(always|initial|final|posedge|negedge|generate|endgenerate|primitive|casex|casez|specify|include|bind|tri|wand|wor|inout|force|release|defparam|task|function|property|assert|assume)\b|\$\w+|\b\d*'[sS]?[bBoOhHdD][0-9a-fA-F_]*[xXzZ?]",
            RegexOptions.IgnoreCase) &&
            !Regex.IsMatch(rtl, @"\balways\w+\b|\b(parameter|localparam)\b|\x27[xXzZ?]|#\s*\(", RegexOptions.IgnoreCase);
    }

    private static string ReferenceVerilog(HwModule module)
    {
        HwPortContract[] outputs = module.Ports.Where(p => p.Direction == HwPortDirection.Output).ToArray();
        HwPortContract[] inputs = module.Ports.Where(p => p.Direction == HwPortDirection.Input).ToArray();
        HwPortContract[] ports = inputs.Concat(outputs).ToArray();
        StringBuilder text = new StringBuilder();
        text.Append("module ").Append(RefModule).Append('(')
            .Append(string.Join(", ", ports.Select(p => p.Name))).AppendLine(");");
        foreach (HwPortContract? p in ports)
            text.Append(p.Direction == HwPortDirection.Input ? "  input wire " : "  output wire ")
                .Append('[').Append(p.Type.Width - 1).Append(":0] ")
                .Append(p.Name).AppendLine(";");
        Dictionary<string, HwBitVectorType> types = new Dictionary<string, HwBitVectorType>(StringComparer.Ordinal);
        Dictionary<string, string> wires = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (HwPortContract? p in inputs) { types[p.Name] = p.Type; wires[p.Name] = p.Name; }
        Dictionary<string, HwNode> nodes = module.Nodes.Where(n => n is HwOperationNode or HwConstantNode)
            .ToDictionary(n => n.Id, StringComparer.Ordinal);
        HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> active = new HashSet<string>(StringComparer.Ordinal);
        List<HwNode> order = new List<HwNode>();
        void Walk(string id)
        {
            if (!nodes.TryGetValue(id, out HwNode? n) || visited.Contains(id)) return;
            if (!active.Add(id))
                throw new FormalRefusal("HWF0702", "Combinational cycle in HWIR reference.");
            if (n is HwOperationNode op)
                foreach (string dep in op.Operands) Walk(dep);
            active.Remove(id);
            visited.Add(id);
            order.Add(n);
        }
        foreach (string? node in nodes.Keys.Order(StringComparer.Ordinal)) Walk(node);
        foreach (HwNode node in order)
        {
            string name = "cw_node_" + wires.Count.ToString("D3",
                System.Globalization.CultureInfo.InvariantCulture);
            HwBitVectorType ty = node is HwConstantNode c ? c.Type : ((HwOperationNode)node).ResultType;
            string expression = node switch
            {
                HwConstantNode @const => $"{@const.Type.Width}'b{@const.BitPattern}",
                HwOperationNode op => Expr(op),
                _ => throw new InvalidOperationException()
            };
            text.Append("  wire [").Append(ty.Width - 1).Append(":0] ")
                .Append(name).Append("; assign ").Append(name).Append(" = ")
                .Append(expression).AppendLine(";");
            types[node.Id] = ty;
            wires[node.Id] = name;
        }
        foreach (HwOutputDriveNode? drive in module.Nodes.OfType<HwOutputDriveNode>()
            .OrderBy(d => d.OutputPort, StringComparer.Ordinal))
            text.Append("  assign ").Append(drive.OutputPort).Append(" = ")
                .Append(wires[drive.Value]).AppendLine(";");
        text.AppendLine("endmodule");
        return text.ToString();

        string Expr(HwOperationNode op)
        {
            string[] args = op.Operands.Select(id => wires[id]).ToArray();
            return op.Opcode switch
            {
                "add" => $"({args[0]} + {args[1]})",
                "sub" => $"({args[0]} - {args[1]})",
                "divw32_trunc0" =>
                    $"({args[1]} == 32'h00000000 ? 32'hffffffff : " +
                    $"(({args[0]} == 32'h80000000 && {args[1]} == 32'hffffffff) ? " +
                    $"32'h80000000 : ($signed({args[0]}) / $signed({args[1]}))))",
                "divuw32_divzero_ones" =>
                    $"({args[1]} == 32'h00000000 ? 32'hffffffff : ({args[0]} / {args[1]}))",
                "and" => $"({args[0]} & {args[1]})",
                "or" => $"({args[0]} | {args[1]})",
                "xor" => $"({args[0]} ^ {args[1]})",
                "not" => $"(~{args[0]})",
                "trunc" => $"{args[0]}[{op.ResultType.Width - 1}:0]",
                "bitcast" => args[0],
                "zext" => "{{" + (op.ResultType.Width - types[op.Operands[0]].Width) + "{1'b0}}, " + args[0] + "}",
                "sext" => "{{" + (op.ResultType.Width - types[op.Operands[0]].Width) + "{" + args[0] + "[" + (types[op.Operands[0]].Width - 1) + "]}}, " + args[0] + "}",
                _ => throw new FormalRefusal("HWF0702", "Unsupported reference opcode.")
            };
        }
    }

    private static void VerifyElaboratedRtl(string path, HwModule expected)
    {
        if (!File.Exists(path) || new FileInfo(path).Length > 4 * 1024 * 1024)
            throw new FormalRefusal("HWF0709", "Bounded RTL netlist JSON missing or too large.");
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(path),
            new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement modules = doc.RootElement.GetProperty("modules");
        if (modules.EnumerateObject().Count() != 1 ||
            !modules.TryGetProperty(expected.Name, out JsonElement module))
            throw new FormalRefusal("HWF0705", "RTL hierarchy contains unexpected modules.");
        if (module.TryGetProperty("memories", out JsonElement mem) &&
            mem.EnumerateObject().Any())
            throw new FormalRefusal("HWF0705", "Formal profile forbids inferred memories.");
        JsonElement ports = module.GetProperty("ports");
        if (ports.EnumerateObject().Count() != expected.Ports.Count)
            throw new FormalRefusal("HWF0705", "RTL port count differs from HWIR.");
        foreach (HwPortContract p in expected.Ports)
        {
            if (!ports.TryGetProperty(p.Name, out JsonElement rtlPort) ||
                rtlPort.GetProperty("direction").GetString() !=
                    (p.Direction == HwPortDirection.Input ? "input" : "output") ||
                rtlPort.GetProperty("bits").GetArrayLength() != p.Type.Width)
                throw new FormalRefusal("HWF0705", "RTL port names, directions or widths mismatch.");
            ValidateBits(rtlPort.GetProperty("bits"));
        }
        HashSet<string> acceptedCells = new HashSet<string>(StringComparer.Ordinal)
        {
            "$add", "$sub", "$and", "$or", "$xor", "$not", "$pos",
            "$div", "$logic_and",
            "$mux", "$neg", "$eq", "$ne", "$logic_not", "$reduce_or",
            "$reduce_and", "$reduce_xor", "$shl", "$shr", "$sshr",
            "$_AND_", "$_OR_", "$_XOR_", "$_NOT_", "$_MUX_"
        };
        if (module.TryGetProperty("cells", out JsonElement cells))
        {
            if (cells.EnumerateObject().Count() > 256)
                throw new FormalRefusal("HWF0702", "RTL combinational cell budget exceeded.");
            foreach (JsonProperty cell in cells.EnumerateObject())
            {
                if (!acceptedCells.Contains(cell.Value.GetProperty("type").GetString() ?? ""))
                    throw new FormalRefusal("HWF0705", "Sequential, black-box or unknown RTL cell.");
                foreach (JsonProperty connection in cell.Value.GetProperty("connections").EnumerateObject())
                    ValidateBits(connection.Value);
            }
        }
        if (module.TryGetProperty("netnames", out JsonElement nets))
            foreach (JsonProperty net in nets.EnumerateObject())
                ValidateBits(net.Value.GetProperty("bits"));

        static void ValidateBits(JsonElement bits)
        {
            foreach (JsonElement bit in bits.EnumerateArray())
                if (bit.ValueKind != JsonValueKind.Number &&
                    bit.GetString() is not ("0" or "1"))
                    throw new FormalRefusal("HWF0705", "X/Z/unresolved bit in RTL netlist.");
        }
    }
}
