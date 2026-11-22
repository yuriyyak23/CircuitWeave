using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

// Byte-only independent verifier. It never invokes Csc, analyzers, generators or MSBuild.
// Pins are supplied by the caller; output remains CandidateOnly and says nothing about
// the original process that produced the captured receipt.
try
{
    if (args.Length != 12) throw new InvalidDataException("Expected: replay.json replaySha rsp.rsp rspSha generated-comparison.json generatedSha external-before.json beforeSha external-after.json afterSha");
    string replayRoot = SafeRoot(args[11]);
    string[] inputRoots = [SafeRoot(Path.Combine(replayRoot, "HybridCPU_ISE")), SafeRoot(Path.Combine(Path.GetTempPath(), "cw-golden-raw-20261121")), SafeRoot(Path.Combine(Path.GetTempPath(), "cw-integration-sdk-rc2"))];
    var replay = ReadPinned(args[0], args[1]);
    var rsp = ReadPinned(args[2], args[3]);
    var generated = ReadPinned(args[4], args[5]);
    var before = ReadPinned(args[6], args[7]);
    var after = ReadPinned(args[8], args[9]);
    using var rdoc = JsonDocument.Parse(replay); var root = rdoc.RootElement;
    Need(Str(root, "schema") == "circuitweave.isolated-golden-csc-replay/v2", "Replay schema mismatch.");
    Need(Str(root, "goldenCommit") == "6946ccab9d888f7dae0a4d8e18480f436138acd9", "Golden commit mismatch.");
    Need(Hash(rsp) == Str(root, "runResponseSha256"), "Raw RSP does not match replay receipt.");
    Need(Int(root, "exitCode") == 0, "Replay exit was not successful.");
    Need(Bool(root, "allOriginalInputsUnchanged") && Bool(root, "allCloneInputsMatchCapture"), "Replay input flags are false.");
    var bef = JsonSerializer.Deserialize<Input[]>(before) ?? throw new InvalidDataException("Missing before inputs.");
    var aft = JsonSerializer.Deserialize<Input[]>(after) ?? throw new InvalidDataException("Missing after inputs.");
    CheckInputs(bef); CheckInputs(aft);
    Need(bef.Length == aft.Length, "External input count changed.");
    var bmap = bef.ToDictionary(x => x.path, StringComparer.OrdinalIgnoreCase);
    var amap = aft.ToDictionary(x => x.path, StringComparer.OrdinalIgnoreCase);
    Need(bmap.Count == bef.Length && amap.Count == aft.Length, "Duplicate external input path.");
    foreach (var pair in bmap) Need(amap.TryGetValue(pair.Key, out var item) && item.bytes == pair.Value.bytes && item.sha256 == pair.Value.sha256, "External input changed or disappeared.");
    var receiptBefore = ParseInputs(root.GetProperty("inputHashesBefore"));
    var receiptAfter = ParseInputs(root.GetProperty("inputHashesAfter"));
    Need(receiptBefore.Count == receiptAfter.Count, "Receipt input populations differ.");
    foreach (var pair in receiptBefore) Need(receiptAfter.TryGetValue(pair.Key, out var item) && item.bytes == pair.Value.bytes && item.sha256 == pair.Value.sha256, "Receipt input changed between before/after.");
    Need(receiptBefore.Count <= 2000, "Input entry limit exceeded.");
    long totalInputBytes=0; foreach (var input in receiptBefore.Values) { totalInputBytes=checked(totalInputBytes+input.bytes); Need(input.bytes<=256L*1024*1024 && totalInputBytes<=1024L*1024*1024, "Input byte budget exceeded."); string safe=SafeFileUnderRoots(input.path,inputRoots); using var stream=File.OpenRead(safe); Need(stream.Length==input.bytes && HashStream(stream,input.bytes)==input.sha256, "Replay input bytes differ from receipt: " + Path.GetFileName(input.path)); }
    var clones=root.GetProperty("cloneInputs").EnumerateArray().ToArray(); Need(clones.Length==Int(root,"inputCount"), "Clone input count mismatch."); foreach(var clone in clones){Need(Bool(clone,"matchesCapturedBytes") && Long(clone,"observedBytes")==Long(clone,"expectedBytes") && Str(clone,"observedSha256")==Str(clone,"expectedSha256"),"Clone input receipt mismatch."); string safe=SafeFileUnderRoots(Str(clone,"observedPath"),inputRoots); using var stream=File.OpenRead(safe); Need(stream.Length==Long(clone,"observedBytes") && HashStream(stream,Long(clone,"observedBytes"))==Str(clone,"observedSha256"),"Clone input bytes differ from receipt.");}
    foreach (var input in bef) Need(receiptBefore.TryGetValue(input.path, out var item) && item.bytes == input.bytes && item.sha256 == input.sha256, "External input manifests disagree with receipt.");
    VerifyOutput(root.GetProperty("pe"), replayRoot); VerifyOutput(root.GetProperty("pdb"), replayRoot); VerifyOutput(root.GetProperty("refout"), replayRoot);
    using var gdoc = JsonDocument.Parse(generated); var g = gdoc.RootElement;
    Need(Str(g, "schema") == "circuitweave.generated-output-byte-comparison/v1", "Generated comparison schema mismatch.");
    Need(Int(g, "expectedCount") == Int(root, "generatedCount") && Int(g, "actualCount") == Int(root, "generatedCount") && Int(g, "matchCount") == Int(root, "generatedCount") && Int(g, "mismatchCount") == 0, "Generated counts mismatch.");
    Need(g.GetProperty("missing").GetArrayLength() == 0 && g.GetProperty("unexpected").GetArrayLength() == 0, "Generated set has missing/unexpected members.");
    var expected = root.GetProperty("generated").EnumerateArray().ToDictionary(x => Str(x, "relativePath"), StringComparer.OrdinalIgnoreCase);
    var actual = g.GetProperty("files").EnumerateArray().ToArray();
    Need(expected.Count == Int(root, "generatedCount") && actual.Length == expected.Count, "Generated set duplicate/count mismatch.");
    foreach (var item in actual)
    {
        string path = Str(item, "relativePath"); Need(expected.TryGetValue(path, out var e), "Unexpected generated path.");
        Need(Bool(item, "matches") && Long(item, "actualBytes") == Long(e, "bytes") && Str(item, "actualSha256") == Str(e, "sha256"), "Generated byte/hash mismatch.");
        string baseDir = SafeRoot(args[10]);
        string full = Path.GetFullPath(Path.Combine(baseDir, path));
        Need(full.StartsWith(baseDir, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) && File.Exists(full), "Generated file missing from sealed generated/ tree.");
        CheckNoLinks(full); long size=Long(e, "bytes"); Need(size<=256L*1024*1024, "Generated output size limit exceeded."); using var stream=File.OpenRead(full); Need(stream.Length==size && HashStream(stream,size)==Str(e, "sha256"), "Generated file bytes differ from replay receipt.");
    }
    Console.WriteLine(JsonSerializer.Serialize(new { status="CandidateOnly", replaySha256=args[1], rawResponseSha256=args[3], generatedSetCount=actual.Length, externalInputCount=bef.Length, declaredInputPathsRehashed=receiptBefore.Count, cloneInputPathsRehashed=clones.Length, peSha256=Str(root.GetProperty("pe"),"sha256"), pdbSha256=Str(root.GetProperty("pdb"),"sha256"), refoutSha256=Str(root.GetProperty("refout"),"sha256"), originalExecution="NotEstablished", provenance="NotEstablished", trustedAdmission="NotAdmitted", analyzerExecution="NotPerformed" }));
    return 0;
}
catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or JsonException or KeyNotFoundException or InvalidOperationException or OverflowException)
{ Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message); return 2; }

static byte[] ReadPinned(string path, string sha) { if (!Path.IsPathFullyQualified(path) || Path.GetFullPath(path)!=path || !File.Exists(path)) throw new InvalidDataException("Canonical absolute input file required."); CheckNoLinks(path); var info=new FileInfo(path); if(info.Length is <1 or > 16*1024*1024) throw new InvalidDataException("Pinned document size limit exceeded."); byte[] b=File.ReadAllBytes(path); if(Hash(b)!=sha) throw new InvalidDataException("Caller pin mismatch: "+Path.GetFileName(path)); return b; }
static string SafeRoot(string p){if(!Path.IsPathFullyQualified(p)||Path.GetFullPath(p)!=p||!Directory.Exists(p))throw new InvalidDataException("Canonical allowed root required.");CheckNoLinks(p);return p.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;}
static void CheckNoLinks(string p){for(string? x=p;x is not null;x=Path.GetDirectoryName(x))if((File.GetAttributes(x)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked path refused.");}
static string SafeFileUnderRoots(string p,string[] roots){if(!Path.IsPathFullyQualified(p)||Path.GetFullPath(p)!=p)throw new InvalidDataException("Canonical absolute input path required.");string? root=roots.FirstOrDefault(r=>p.StartsWith(r,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal));if(root is null)throw new InvalidDataException("Input outside approved roots: " + p + " roots=" + string.Join(";", roots));CheckNoLinks(p);if(!File.Exists(p))throw new InvalidDataException("Input file missing.");return p;}
static string HashStream(Stream s,long length){using var h=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);byte[] b=new byte[65536];long n=length;while(n>0){int r=s.Read(b,0,(int)Math.Min(n,b.Length));if(r==0)throw new InvalidDataException("Short input.");h.AppendData(b,0,r);n-=r;}if(s.ReadByte()!=-1)throw new InvalidDataException("Input grew during read.");return Convert.ToHexStringLower(h.GetHashAndReset());}
static string Hash(byte[] b)=>Convert.ToHexStringLower(SHA256.HashData(b));
static string Str(JsonElement e,string n)=>e.GetProperty(n).GetString() ?? throw new InvalidDataException("Null string: "+n);
static int Int(JsonElement e,string n)=>e.GetProperty(n).GetInt32();
static long Long(JsonElement e,string n)=>e.GetProperty(n).GetInt64();
static bool Bool(JsonElement e,string n)=>e.GetProperty(n).GetBoolean();
static void Need(bool value,string message){if(!value) throw new InvalidDataException(message);}
static void VerifyOutput(JsonElement e,string replayRoot){string p=Str(e,"path"); string outputRoot=replayRoot+"HybridCPU_ISE"+Path.DirectorySeparatorChar; Need(Path.IsPathFullyQualified(p)&&Path.GetFullPath(p)==p&&p.StartsWith(outputRoot,StringComparison.OrdinalIgnoreCase)&&File.Exists(p),"Replay output missing/outside root."); CheckNoLinks(p); long size=Long(e,"bytes"); Need(size<=256L*1024*1024,"Replay output size limit exceeded."); using var stream=File.OpenRead(p); Need(stream.Length==size&&HashStream(stream,size)==Str(e,"sha256"),"Replay output bytes differ from receipt.");}
static Dictionary<string,Input> ParseInputs(JsonElement e){var result=new Dictionary<string,Input>(StringComparer.OrdinalIgnoreCase); foreach(var x in e.EnumerateArray()){var i=new Input(Str(x,"path"),Long(x,"bytes"),Str(x,"sha256")); Need(result.TryAdd(i.path,i),"Duplicate receipt input path.");} return result;}
static void CheckInputs(Input[] a){foreach(var i in a) Need(Path.IsPathFullyQualified(i.path)&&i.bytes>=0&&i.sha256.Length==64,"Invalid external input entry.");}
sealed record Input(string path,long bytes,string sha256);


