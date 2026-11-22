// Real-file contract, negative and mutation tests. No Golden repository or native EDA execution.
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn.Bridge;

static class Program
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static int checks;

    static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new InvalidOperationException("FAIL " + message);
    }

    static void Expect(BridgeImportResult result, BridgeImportState state, string code)
    {
        Check(result.State == state && result.Diagnostic.Code == code,
            $"expected {state}/{code}, got {result.State}/{result.Diagnostic.Code}: {result.Diagnostic.Message}");
        Console.WriteLine($"PASS v1 {state}/{code}");
    }

    static void Expect(BridgeV2IndexResult result, BridgeImportState state, string code)
    {
        Check(result.State == state && result.Diagnostic.Code == code,
            $"expected {state}/{code}, got {result.State}/{result.Diagnostic.Code}: {result.Diagnostic.Message}");
        Console.WriteLine($"PASS v2 {state}/{code}");
    }

    static byte[] Bytes(string s) => Utf8.GetBytes(s);
    static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
    static string Hash(string data) => Hash(Bytes(data));

    static (byte[] Bytes, string Digest) V1(string workspace, bool candidate,
        bool duplicateRoots = false, bool genericUntokened = false, bool metadataClaimsBody = false,
        bool caseCollision = false, string virtualPath = "src/Fixture.cs")
    {
        byte[] sourceBytes = File.ReadAllBytes(Path.Combine(workspace, "src/Fixture.cs"));
        byte[] referenceBytes = File.ReadAllBytes(Path.Combine(workspace, "ref/metadata.dll"));
        byte[] pe = File.ReadAllBytes(Path.Combine(workspace, "bin/compiled.dll"));
        byte[] pdb = File.ReadAllBytes(Path.Combine(workspace, "bin/compiled.pdb"));
        var documents = Enumerable.Range(0, caseCollision ? 2 : 1).Select(i => new
        {
            VirtualPath = i == 0 ? virtualPath : "src/fixture.cs",
            Sha256 = Hash(sourceBytes), Utf8Bytes = sourceBytes.Length
        }).ToArray();
        var references = new[] { new
        {
            Index = 0, Sha256 = Hash(referenceBytes), Bytes = referenceBytes.Length, Role = "metadata-only"
        }};
        var roots = Enumerable.Range(0, duplicateRoots ? 2 : 1).Select(_ => new
        {
            TypeName = "Fixture", MethodName = "AddWord", MetadataToken = (int?)null,
            TypeArguments = genericUntokened ? new[] { "System.Int32" } : Array.Empty<string>(),
            MethodArguments = Array.Empty<string>()
        }).ToArray();
        var prefix = new
        {
            Schema = "hybridcpu.hardwarebridge.source-snapshot/v1",
            AssemblyName = "BridgeExample", LanguageHostMode = "CSharp13",
            AdmissionPolicy = "companion-noheap-admission/v14",
            CompilerVersion = "fixture", RoslynVersion = "fixture",
            Documents = documents, References = references, Roots = roots,
            BodyReferenceIndices = Array.Empty<int>(), MetadataReferenceIndices = new[] { 0 }
        };
        string digest = Hash(JsonSerializer.SerializeToUtf8Bytes(prefix));
        var source = new
        {
            prefix.Schema, prefix.AssemblyName, prefix.LanguageHostMode, prefix.AdmissionPolicy,
            prefix.CompilerVersion, prefix.RoslynVersion, prefix.Documents, prefix.References,
            prefix.Roots, prefix.BodyReferenceIndices, prefix.MetadataReferenceIndices,
            SnapshotDigest = digest
        };
        string methodPe = metadataClaimsBody ? Hash(referenceBytes) : Hash(pe);
        object facts;
        if (candidate)
        {
            facts = new
            {
                Schema = "hybridcpu.hardwarebridge.compiler-facts/v1",
                Status = "Candidate", SnapshotDigest = digest,
                SourceInputDigest = Hash("distinct companion input"),
                ArtifactSchema = "companion-candidate/v1",
                PeSha256 = methodPe, PdbSha256 = Hash(pdb),
                GraphDigest = Hash("graph"), GraphContractDigest = Hash("graph-contract"),
                ImportStatus = "Success", RootIdentities = new[] { "Fixture::AddWord" },
                Methods = new[] { new
                {
                    StableIdentity = "Fixture::AddWord", AssemblyIdentity = "BridgeExample",
                    ModuleName = "BridgeExample", DeclaringType = "Fixture",
                    MethodName = "AddWord", CanonicalSignature = "static System.UInt64(System.UInt64,System.UInt64)",
                    MetadataToken = 100663297, IdentityDigest = Hash("method"),
                    PeSha256 = methodPe, ImportStatus = "Success",
                    DirectCallees = Array.Empty<string>()
                }},
                Edges = Array.Empty<object>(), SourceMaps = Array.Empty<object>(),
                Diagnostics = Array.Empty<object>()
            };
        }
        else
        {
            facts = new
            {
                Schema = "hybridcpu.hardwarebridge.compiler-facts/v1",
                Status = "Rejected", SnapshotDigest = digest,
                SourceInputDigest = (string?)null, ArtifactSchema = (string?)null,
                PeSha256 = (string?)null, PdbSha256 = (string?)null,
                GraphDigest = (string?)null, GraphContractDigest = (string?)null,
                ImportStatus = (string?)null, RootIdentities = Array.Empty<string>(),
                Methods = Array.Empty<object>(), Edges = Array.Empty<object>(),
                SourceMaps = Array.Empty<object>(), Diagnostics = new[] { new
                {
                    Layer = "HardwareBridge", Code = "HBEXAMPLE", Severity = "Error",
                    Message = "No Companion compilation", Source = (string?)null,
                    Start = (int?)null, Length = (int?)null
                }}
            };
        }
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Schema = BridgeSidecarImporterV1.Schema, Source = source,
            Facts = facts, GoldenOracle = (object?)null
        });
        var envelope = new
        {
            Schema = BridgeSidecarImporterV1.Schema, PayloadSha256 = Hash(payload),
            Payload = JsonDocument.Parse(payload).RootElement
        };
        return (JsonSerializer.SerializeToUtf8Bytes(envelope), digest);
    }

    // Re-hashes raw payload after malicious mutation; tests cannot rely on stale envelope SHA.
    static byte[] MutatePayload(byte[] original, Func<string, string> edit)
    {
        using JsonDocument doc = JsonDocument.Parse(original);
        string raw = doc.RootElement.GetProperty("Payload").GetRawText();
        raw = edit(raw);
        string hash = Hash(raw);
        return Bytes("{\"Schema\":\"hybridcpu.hardwarebridge.sidecar/v1\",\"PayloadSha256\":\"" +
                     hash + "\",\"Payload\":" + raw + "}");
    }

    static BridgeImportResult ImportV1(string root, (byte[] Bytes, string Digest) data,
        string? pe = "bin/compiled.dll", string? pdb = "bin/compiled.pdb",
        CancellationToken cancellation = default) =>
        BridgeSidecarImporterV1.Import(new(data.Bytes, root, data.Digest,
            ["ref/metadata.dll"], pe, pdb), cancellation);

    record IndexFixture(byte[] IndexBytes, string ClosureSha, string IndexSha, string FirstChunk);

    static IndexFixture V2(string root, int count, bool reorderRows = false,
        bool caseCollision = false, bool mixedRoles = false, bool invalidRole = false)
    {
        var rows = new List<string>();
        for (int i = 0; i < count; i++)
        {
            string path = caseCollision && i == 0 ? "big/00000.CS" :
                caseCollision && i == 1 ? "big/00000.cs" : $"big/{i:D5}.cs";
            string content = $"// software source {(caseCollision && i == 1 ? 0 : i):D5}\n";
            File.WriteAllBytes(Path.Combine(root, path), Bytes(content));
            rows.Add(JsonSerializer.Serialize(new
            {
                Path = path,
                Role = invalidRole && i == 1 ? "invalid-role" :
                    mixedRoles && i == 1 ? "compiler-pdb" :
                    mixedRoles && i == 2 ? "compiler-pe" :
                    mixedRoles && i == 3 ? "metadata-only" :
                    mixedRoles && i == 4 ? "owned-body" : "source",
                Sha256 = Hash(content), Bytes = Bytes(content).Length
            }) + "\n");
        }
        var chunkRows = new List<(string Path, string Sha256, long Bytes, int Rows)>();
        using var combined = new MemoryStream();
        string firstChunk = "";
        for (int i = 0; i < count; i += 600)
        {
            List<string> section = rows.Skip(i).Take(600).ToList();
            if (reorderRows && i == 0) (section[0], section[1]) = (section[1], section[0]);
            byte[] chunk = Bytes(string.Concat(section));
            string path = $"chunks/{i / 600:D4}.jsonl";
            if (i == 0) firstChunk = path;
            File.WriteAllBytes(Path.Combine(root, path), chunk);
            combined.Write(chunk);
            chunkRows.Add((path, Hash(chunk), chunk.Length, section.Count));
        }
        var chunks = chunkRows.Select(c => new
        {
            c.Path, c.Sha256, c.Bytes, c.Rows
        }).ToArray();
        var roots = new[] { new
        {
            TypeName = "Processor", MethodName = "Tick", MetadataToken = (int?)100663298,
            TypeArguments = Array.Empty<string>(), MethodArguments = Array.Empty<string>()
        }};
        string closure = Hash(combined.ToArray());
        byte[] index = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Schema = BridgeSegmentIndexImporterV2.Schema, Roots = roots, Chunks = chunks,
            ClosureSha256 = closure
        });
        return new(index, closure, Hash(index), firstChunk);
    }


    // Valid self-hashed index: source row aliases the NEXT chunk, not a prior one.
    // The old streaming loop only checked encountered chunks and accepted this alias.
    static IndexFixture V2FutureChunkAlias(string root)
    {
        string secondSource = "src/second.cs";
        File.WriteAllBytes(Path.Combine(root, secondSource), Bytes("// second source\n"));
        byte[] secondChunk = Bytes(JsonSerializer.Serialize(new
        {
            Path = secondSource, Role = "source",
            Sha256 = Hash(File.ReadAllBytes(Path.Combine(root, secondSource))),
            Bytes = new FileInfo(Path.Combine(root, secondSource)).Length
        }) + "\n");
        string nextChunkPath = "chunks/0001.jsonl";
        File.WriteAllBytes(Path.Combine(root, nextChunkPath), secondChunk);
        byte[] firstChunk = Bytes(JsonSerializer.Serialize(new
        {
            Path = nextChunkPath, Role = "source",
            Sha256 = Hash(secondChunk), Bytes = secondChunk.Length
        }) + "\n");
        string firstPath = "chunks/0000.jsonl";
        File.WriteAllBytes(Path.Combine(root, firstPath), firstChunk);
        byte[] concatenated = firstChunk.Concat(secondChunk).ToArray();
        string closure = Hash(concatenated);
        byte[] index = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Schema = BridgeSegmentIndexImporterV2.Schema,
            Roots = new[] { new
            {
                TypeName = "Processor", MethodName = "Tick",
                MetadataToken = (int?)100663298,
                TypeArguments = Array.Empty<string>(), MethodArguments = Array.Empty<string>()
            }},
            Chunks = new[]
            {
                new { Path = firstPath, Sha256 = Hash(firstChunk),
                      Bytes = (long)firstChunk.Length, Rows = 1 },
                new { Path = nextChunkPath, Sha256 = Hash(secondChunk),
                      Bytes = (long)secondChunk.Length, Rows = 1 }
            },
            ClosureSha256 = closure
        });
        return new(index, closure, Hash(index), firstPath);
    }

    static BridgeV2IndexResult ImportV2(string root, IndexFixture index,
        CancellationToken cancellation = default) =>
        BridgeSegmentIndexImporterV2.Import(new(index.IndexBytes, root, index.ClosureSha,
            index.IndexSha), cancellation);

    static void Run(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "src"));
        Directory.CreateDirectory(Path.Combine(root, "ref"));
        Directory.CreateDirectory(Path.Combine(root, "bin"));
        Directory.CreateDirectory(Path.Combine(root, "big"));
        Directory.CreateDirectory(Path.Combine(root, "chunks"));
        string sourcePath = Path.Combine(root, "src/Fixture.cs");
        string referencePath = Path.Combine(root, "ref/metadata.dll");
        File.WriteAllBytes(sourcePath, Bytes("public static class Fixture { public static ulong AddWord(ulong a, ulong b) => a+b; }\n"));
        File.WriteAllBytes(referencePath, new byte[] { 1, 2, 3 });
        File.WriteAllBytes(Path.Combine(root, "bin/compiled.dll"), new byte[] { 4, 5, 6 });
        File.WriteAllBytes(Path.Combine(root, "bin/compiled.pdb"), new byte[] { 7, 8, 9 });
        string originalSource = Hash(File.ReadAllBytes(sourcePath));
        string originalReference = Hash(File.ReadAllBytes(referencePath));

        // Pin real producer's 1,772-byte v1 fixture, including its untrusted Golden observation.
        string pinnedRoot = Path.Combine(root, "pinned");
        Directory.CreateDirectory(Path.Combine(pinnedRoot, "src"));
        File.WriteAllBytes(Path.Combine(pinnedRoot, "src/Fixture.cs"), Bytes(
            "public static class Fixture { public static int AddWord(int a,int b) => unchecked(a+b); }"));
        byte[] pinned = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
            "Fixtures", "bridge-v1-example.json"));
        const string pinnedSnapshot = "DD7203C2F3F9D3E0522274919CFDC8945101CD6E3C1D2742D0E097B704F41841";
        Check(pinned[^1] == (byte)'\n', "tracked example preserves its historical trailing LF");
        Expect(BridgeSidecarImporterV1.Import(new(
            pinned, pinnedRoot, pinnedSnapshot, Array.Empty<string>())),
            BridgeImportState.Rejected, "CWINT03_CANONICAL");
        var pinnedResult = BridgeSidecarImporterV1.Import(new(
            pinned.AsMemory(0, pinned.Length - 1), pinnedRoot, pinnedSnapshot, Array.Empty<string>()));
        Expect(pinnedResult, BridgeImportState.Rejected, "CWINT03_COMPILER_REJECTED");
        Check(pinnedResult.Closure?.Inputs.Count == 1, "real HB v1 fixture current source bytes");
        Console.WriteLine($"PASS pinned v1 producer fixture SHA256={Hash(pinned)}");

        var v1Candidate = V1(root, true);
        var passed = ImportV1(root, v1Candidate);
        Expect(passed, BridgeImportState.Candidate, "CWINT03_UNQUALIFIED_CANDIDATE");
        Check(passed.Closure is not null, "candidate must carry byte-captured closure");
        Check(passed.Closure!.BridgeSnapshotDigest != passed.Closure.CompanionSourceInputDigest,
            "bridge/companion digests are distinct");
        Check(passed.Closure.CompilerPeSha256 != passed.Closure.CompilerPdbSha256,
            "PE/PDB digests are distinct");
        Check(passed.Closure.Inputs.Count == 4, "source + metadata-only + PE + PDB actual inputs");
        Check(passed.Closure.Inputs.Single(i => i.Role == "metadata-only").Sha256 == originalReference,
            "read-only reference role retained");
        var v1Rejected = V1(root, false);
        Expect(ImportV1(root, v1Rejected), BridgeImportState.Rejected, "CWINT03_COMPILER_REJECTED");
        Check(ImportV1(root, v1Rejected).Closure is not null,
            "rejected Bridge fixture is still importable as unqualified facts");

        var duplicate = MutatePayload(v1Candidate.Bytes,
            s => s.Replace("\"AssemblyName\":", "\"Schema\":\"forged\",\"AssemblyName\":",
                StringComparison.Ordinal));
        Expect(ImportV1(root, (duplicate, v1Candidate.Digest)),
            BridgeImportState.Rejected, "CWINT03_SCHEMA");
        var payloadCorruption = (byte[])v1Candidate.Bytes.Clone();
        payloadCorruption[^3] ^= 1;
        Check(ImportV1(root, (payloadCorruption, v1Candidate.Digest)).State ==
              BridgeImportState.Rejected, "altered raw payload refused");
        Expect(ImportV1(root, (v1Candidate.Bytes, Hash("wrong source"))),
            BridgeImportState.Rejected, "CWINT03_STALE");
        Expect(ImportV1(root, V1(root, true, duplicateRoots: true)),
            BridgeImportState.Rejected, "CWINT03_DUPLICATE_ROOT");
        Expect(ImportV1(root, V1(root, true, genericUntokened: true)),
            BridgeImportState.Rejected, "CWINT03_AMBIGUOUS_ROOT");
        Expect(ImportV1(root, V1(root, true, metadataClaimsBody: true)),
            BridgeImportState.Rejected, "CWINT03_UNOWNED_BODY");
        Expect(ImportV1(root, V1(root, true, caseCollision: true)),
            BridgeImportState.Rejected, "CWINT03_PATH_COLLISION");
        Expect(ImportV1(root, V1(root, true, virtualPath: "../escape.cs")),
            BridgeImportState.Rejected, "CWINT03_PATH");
        var aliasedReferences = BridgeSidecarImporterV1.Import(new(
            v1Candidate.Bytes, root, v1Candidate.Digest, ["src/Fixture.cs"],
            "bin/compiled.dll", "bin/compiled.pdb"));
        Expect(aliasedReferences, BridgeImportState.Rejected, "CWINT03_PATH_COLLISION");
        Check(ImportV1(root, (Bytes(" " + Utf8.GetString(v1Candidate.Bytes)),
            v1Candidate.Digest)).State == BridgeImportState.Rejected,
            "noncanonical whitespace refused");
        Check(ImportV1(root, (new byte[BridgeSidecarImporterV1.MaxSidecarBytes + 1],
            v1Candidate.Digest)).State == BridgeImportState.Rejected,
            "over-budget sidecar refused");
        Check(ImportV1(root, (Bytes(Utf8.GetString(v1Candidate.Bytes).Replace(
            "hybridcpu.hardwarebridge.sidecar/v1", "hybridcpu.hardwarebridge.sidecar/v9",
            StringComparison.Ordinal)), v1Candidate.Digest)).State == BridgeImportState.Rejected,
            "unsupported schema refused");
        Expect(ImportV1(root, v1Candidate, cancellation: new CancellationToken(true)),
            BridgeImportState.Blocked, "CWINT03_CANCELLED");
        using (JsonDocument e = JsonDocument.Parse(v1Candidate.Bytes))
        {
            string correctHash = e.RootElement.GetProperty("PayloadSha256").GetString()!;
            byte[] invalidDigest = Bytes(Utf8.GetString(v1Candidate.Bytes).Replace(
                correctHash, new string('0', 64), StringComparison.Ordinal));
            Expect(ImportV1(root, (invalidDigest, v1Candidate.Digest)),
                BridgeImportState.Rejected, "CWINT03_PAYLOAD_SHA");
        }

        File.WriteAllBytes(sourcePath, new byte[] { 0xC3, 0x28 });
        Expect(ImportV1(root, V1(root, true)),
            BridgeImportState.Rejected, "CWINT03_SOURCE_ENCODING");
        File.WriteAllText(sourcePath, "changed content", Utf8);
        Expect(ImportV1(root, v1Candidate), BridgeImportState.Rejected, "CWINT03_STALE_BYTES");
        File.WriteAllBytes(sourcePath, Bytes("public static class Fixture { public static ulong AddWord(ulong a, ulong b) => a+b; }\n"));
        File.WriteAllBytes(referencePath, new byte[] { 1, 2, 4 });
        Expect(ImportV1(root, v1Candidate), BridgeImportState.Rejected, "CWINT03_STALE_BYTES");
        File.WriteAllBytes(referencePath, new byte[] { 1, 2, 3 });
        string pePath = Path.Combine(root, "bin/compiled.dll");
        string pdbPath = Path.Combine(root, "bin/compiled.pdb");
        File.WriteAllBytes(pePath, new byte[] { 4, 5, 7 });
        Expect(ImportV1(root, v1Candidate), BridgeImportState.Rejected, "CWINT03_STALE_BYTES");
        File.WriteAllBytes(pePath, new byte[] { 4, 5, 6 });
        File.WriteAllBytes(pdbPath, new byte[] { 7, 8, 0 });
        Expect(ImportV1(root, v1Candidate), BridgeImportState.Rejected, "CWINT03_STALE_BYTES");
        File.WriteAllBytes(pdbPath, new byte[] { 7, 8, 9 });
        File.Move(referencePath, referencePath + ".moved");
        Expect(ImportV1(root, v1Candidate), BridgeImportState.Blocked, "CWINT03_IO");
        File.Move(referencePath + ".moved", referencePath);
        if (!OperatingSystem.IsWindows())
        {
            File.Move(referencePath, referencePath + ".real");
            try
            {
                File.CreateSymbolicLink(referencePath, referencePath + ".real");
                Expect(ImportV1(root, v1Candidate), BridgeImportState.Blocked, "CWINT03_IO");
            }
            finally
            {
                if (File.Exists(referencePath)) File.Delete(referencePath);
                File.Move(referencePath + ".real", referencePath);
            }
        }
        else Console.WriteLine("NOTRUN v1 symlink creation (Windows runner privilege dependent)");

        var v2 = V2(root, 1200);
        var v2Passed = ImportV2(root, v2);
        Expect(v2Passed, BridgeImportState.Candidate, "CWINT03_V2_UNQUALIFIED_CLOSURE");
        Check(v2Passed.Inputs?.Count == 1200, "1200 actual unique source file reads");
        Check(v2Passed.Roots is { Count: 1 } &&
              v2Passed.Roots[0].TypeArguments is not string[] &&
              v2Passed.Roots[0].MethodArguments is not string[],
            "returned unqualified root generic arguments cannot be mutated as arrays");
        Check(v2Passed.ClosureSha256 == v2.ClosureSha, "full closure digest was recomputed");
        Check(v2Passed.IndexSha256 == v2.IndexSha &&
              v2Passed.IndexSha256 != v2Passed.ClosureSha256,
            "independent index pin binds selectors and chunk table, distinct from file closure");
        // Keep chunk/source SHA bytes valid while changing only indexed wire keys.
        byte[] unexpectedField = Bytes(Utf8.GetString(v2.IndexBytes).Replace(
            "\"ClosureSha256\":", "\"Unexpected\":true,\"ClosureSha256\":",
            StringComparison.Ordinal));
        Expect(ImportV2(root, v2 with { IndexBytes = unexpectedField,
            IndexSha = Hash(unexpectedField) }), BridgeImportState.Rejected,
            "CWINT03_V2_SCHEMA");
        byte[] duplicateField = Bytes(Utf8.GetString(v2.IndexBytes).Replace(
            "\"Roots\":", "\"Schema\":\"circuitweave.bridge-source-closure-index/v2\",\"Roots\":",
            StringComparison.Ordinal));
        Expect(ImportV2(root, v2 with { IndexBytes = duplicateField,
            IndexSha = Hash(duplicateField) }), BridgeImportState.Rejected,
            "CWINT03_V2_SCHEMA");
        StagedV2Tests.Local(root, v2.IndexBytes, v2.IndexSha, v2.ClosureSha);
        // Test-only role-labelled bytes: no PE/PDB executable authenticity is claimed.
        // Every path still has real physical bytes and a separately rechecked hash.
        var roleFixture = V2(root, 1200, mixedRoles: true);
        var roleResult = ImportV2(root, roleFixture);
        Expect(roleResult, BridgeImportState.Candidate, "CWINT03_V2_UNQUALIFIED_CLOSURE");
        Check(roleResult.Inputs is not null &&
              new[] { "source", "owned-body", "metadata-only", "compiler-pe", "compiler-pdb" }
                  .All(role => roleResult.Inputs.Any(x => x.Role == role)),
              "all roles retained as unqualified source/image claims");
        File.WriteAllBytes(Path.Combine(root, "big/00001.cs"), [0x00, 0x01, 0x02]);
        Expect(ImportV2(root, roleFixture), BridgeImportState.Rejected, "CWINT03_STALE_BYTES");
        var wrongRole = V2(root, 1200, invalidRole: true);
        Expect(ImportV2(root, wrongRole), BridgeImportState.Rejected, "CWINT03_V2_ROLE");
        v2 = V2(root, 1200);
        Expect(ImportV2(root, v2 with { IndexSha = new string('0', 64) }),
            BridgeImportState.Rejected, "CWINT03_V2_INDEX_SHA");
        Expect(ImportV2(root, v2 with { IndexSha = "" }),
            BridgeImportState.Rejected, "CWINT03_V2_INDEX_PIN");
        // Keep all input chunks and source hashes unchanged; only mutate root selector.
        // Prior importer accepted this because ClosureSha256 omitted Roots.
        using (JsonDocument index = JsonDocument.Parse(v2.IndexBytes))
        {
            JsonElement original = index.RootElement;
            byte[] hijackedIndex = JsonSerializer.SerializeToUtf8Bytes(new
            {
                Schema = BridgeSegmentIndexImporterV2.Schema,
                Roots = new[] { new
                {
                    TypeName = "UnrelatedProcessor", MethodName = "UnsafeRoot",
                    MetadataToken = (int?)100663299, TypeArguments = Array.Empty<string>(),
                    MethodArguments = Array.Empty<string>()
                }},
                Chunks = original.GetProperty("Chunks"), ClosureSha256 = v2.ClosureSha
            });
            Expect(ImportV2(root, v2 with { IndexBytes = hijackedIndex }),
                BridgeImportState.Rejected, "CWINT03_V2_INDEX_SHA");
        }
        Expect(BridgeSegmentIndexImporterV2.Import(new(v2.IndexBytes, root,
            v2.ClosureSha, v2.IndexSha, ReportedGitHead: "forged")),
            BridgeImportState.Rejected, "CWINT03_V2_GIT");
        var chunkAlias = V2FutureChunkAlias(root);
        Expect(ImportV2(root, chunkAlias),
            BridgeImportState.Rejected, "CWINT03_V2_COLLISION");
        v2 = V2(root, 1200);

        byte[] badIndex = (byte[])v2.IndexBytes.Clone();
        badIndex[^3] ^= 1;
        Check(ImportV2(root, v2 with { IndexBytes = badIndex }).State ==
            BridgeImportState.Rejected, "v2 corrupted index refused");
        Expect(ImportV2(root, v2 with { IndexBytes = new byte[BridgeSegmentIndexImporterV2.MaxIndexBytes + 1] }),
            BridgeImportState.Rejected, "CWINT03_V2_INDEX_SIZE");
        Expect(ImportV2(root, v2, new CancellationToken(true)),
            BridgeImportState.Blocked, "CWINT03_V2_CANCELLED");

        string firstChunk = Path.Combine(root, v2.FirstChunk);
        byte[] originalChunk = File.ReadAllBytes(firstChunk);
        File.WriteAllBytes(firstChunk, originalChunk[..^1]);
        Expect(ImportV2(root, v2), BridgeImportState.Rejected, "CWINT03_V2_TRUNCATED");
        File.WriteAllBytes(firstChunk, originalChunk);
        byte[] corruption = (byte[])originalChunk.Clone();
        corruption[20] ^= 1;
        File.WriteAllBytes(firstChunk, corruption);
        Expect(ImportV2(root, v2), BridgeImportState.Rejected, "CWINT03_V2_CHUNK_SHA");
        File.WriteAllBytes(firstChunk, originalChunk);
        File.Move(firstChunk, firstChunk + ".moved");
        Expect(ImportV2(root, v2), BridgeImportState.Blocked, "CWINT03_V2_IO");
        File.Move(firstChunk + ".moved", firstChunk);
        // Deliberately reverse the index chunk order while keeping a self-consistent
        // external hash. The importer still must refuse canonical ordering.
        using (JsonDocument d = JsonDocument.Parse(v2.IndexBytes))
        {
            JsonElement e = d.RootElement;
            byte[] reversed = JsonSerializer.SerializeToUtf8Bytes(new
            {
                Schema = BridgeSegmentIndexImporterV2.Schema,
                Roots = e.GetProperty("Roots"),
                Chunks = e.GetProperty("Chunks").EnumerateArray().Reverse().Select(x => x.Clone()).ToArray(),
                ClosureSha256 = v2.ClosureSha
            });
            Expect(ImportV2(root, v2 with { IndexBytes = reversed, IndexSha = Hash(reversed) }),
                BridgeImportState.Rejected, "CWINT03_V2_CHUNK_ORDER");
        }
        byte[] traversalIndex = Bytes(Utf8.GetString(v2.IndexBytes).Replace(
            "chunks/0000.jsonl", "../chunks/0000.jsonl", StringComparison.Ordinal));
        Expect(ImportV2(root, v2 with { IndexBytes = traversalIndex, IndexSha = Hash(traversalIndex) }),
            BridgeImportState.Rejected, "CWINT03_PATH");
        var collision = V2(root, 1200, caseCollision: true);
        Expect(ImportV2(root, collision),
            BridgeImportState.Rejected, "CWINT03_V2_COLLISION");
        var wrongOrder = V2(root, 1200, reorderRows: true);
        Expect(ImportV2(root, wrongOrder), BridgeImportState.Rejected, "CWINT03_V2_ROW_ORDER");
        v2 = V2(root, 1200);
        File.WriteAllText(Path.Combine(root, "big/01199.cs"), "changed", Utf8);
        Expect(ImportV2(root, v2), BridgeImportState.Rejected, "CWINT03_STALE_BYTES");
        v2 = V2(root, 1200);

        // The workspace was generated solely under temp; no external Golden inputs were touched.
        Check(Hash(File.ReadAllBytes(sourcePath)) == originalSource, "Golden fixture source unchanged");
        Check(Hash(File.ReadAllBytes(referencePath)) == originalReference, "reference restored after mutation");
        Console.WriteLine($"PASS {checks} assertions; actual v2 closure={v2.ClosureSha}");
        Console.WriteLine($"PASS v2 actual capture={ImportV2(root, v2).WorkspaceCaptureSha256}");
    }

    static int Main(string[] args)
    {
        if (args.Length != 0) return StagedV2Tests.External(args);
        string temp = Path.Combine(Path.GetTempPath(), "cw-int-03-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            Run(temp);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }
}
