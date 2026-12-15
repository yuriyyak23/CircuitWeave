using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.HWIR;

const string RelativeFixtureRoot = "tests/CircuitWeave.CWINT06.Actual8080AdcPrototype/Fixtures";
const string SnapshotManifestName = "source-snapshot-manifest.json";
const string UtilsRelativePath = "inputs/emu8080.Core/Utils.cs";
const string PayloadDomain = "CircuitWeave/HWIR/rom-lookup-payload/v1\0";

try
{
    string repositoryRoot = FindRepositoryRoot(Environment.CurrentDirectory);
    string fixtureRoot = Path.Combine(repositoryRoot, RelativeFixtureRoot);
    byte[] manifestBytes = File.ReadAllBytes(Path.Combine(fixtureRoot, SnapshotManifestName));
    using JsonDocument manifestDocument = JsonDocument.Parse(manifestBytes);
    JsonElement pinnedFile = manifestDocument.RootElement.GetProperty("files")
        .EnumerateArray()
        .Single(item => string.Equals(item.GetProperty("path").GetString(), UtilsRelativePath,
            StringComparison.Ordinal));
    int expectedByteLength = pinnedFile.GetProperty("byteLength").GetInt32();
    string expectedSourceSha256 = pinnedFile.GetProperty("sha256").GetString() ??
        throw new InvalidDataException("Manifest Utils.cs digest is missing.");
    byte[] sourceBytes = File.ReadAllBytes(Path.Combine(fixtureRoot, UtilsRelativePath));

    if (!MatchesPin(sourceBytes, expectedByteLength, expectedSourceSha256, out string? pinRefusal))
        throw new InvalidDataException("Pinned Utils.cs source refused: " + pinRefusal);

    string source = new UTF8Encoding(false, true).GetString(sourceBytes);
    Match methodMatch = Regex.Match(source,
        @"public\s+static\s+bool\s+GetParity\s*\(\s*byte\s+val\s*\)\s*\{\s*return\s+1\s*==\s*ParityTable\s*\[\s*val\s*\]\s*;\s*\}",
        RegexOptions.CultureInvariant);
    if (!methodMatch.Success)
        throw new InvalidDataException("The pinned GetParity(byte) expression did not match the bounded source shape.");

    Match fieldMatch = Regex.Match(source,
        @"(?<declaration>private\s+static\s+byte\s*\[\s*\]\s+ParityTable\s*=\s*\{)(?<entries>.*?)\};",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);
    if (!fieldMatch.Success)
        throw new InvalidDataException("The pinned ParityTable initializer did not match the bounded source shape.");

    string initializer = fieldMatch.Groups["entries"].Value;
    if (!Regex.IsMatch(initializer, @"^\s*\d+\s*(?:,\s*\d+\s*)*,?\s*$", RegexOptions.CultureInvariant))
        throw new InvalidDataException("ParityTable contains a non-literal or unsupported initializer token.");

    MatchCollection entryTokens = Regex.Matches(initializer, @"\d+", RegexOptions.CultureInvariant);
    byte[] table = entryTokens.Select(token =>
    {
        if (!byte.TryParse(token.Value, NumberStyles.None, CultureInfo.InvariantCulture, out byte value))
            throw new InvalidDataException("ParityTable entry does not fit in one byte.");
        return value;
    }).ToArray();

    if (table.Length != 256)
        throw new InvalidDataException($"ParityTable depth mismatch: expected 256, observed {table.Length}.");
    if (table.Any(entry => entry is not (0 or 1)))
        throw new InvalidDataException("ParityTable contains an entry outside the required 0/1 ROM word domain.");

    byte[] expectedTable = Enumerable.Range(0, 256)
        .Select(address => (byte)(BitOperations.PopCount((uint)address) % 2 == 0 ? 1 : 0))
        .ToArray();
    int oracleMismatches = table.Zip(expectedTable).Count(pair => pair.First != pair.Second);
    if (oracleMismatches != 0)
        throw new InvalidDataException($"Independent even-popcount oracle found {oracleMismatches} mismatching entries.");

    string payloadSha256 = ComputePayloadDigest(table);
    byte[] mutableCallerBytes = (byte[])table.Clone();
    if (!RomLookupPayloadV1.TryRead(1, RomLookupPayloadV1.ProfileId, 8, false, 1, false, false,
            mutableCallerBytes.Length, mutableCallerBytes, payloadSha256, out RomLookupPayloadV1? validatedPayload,
            out string? payloadRefusal) || validatedPayload is null ||
        !validatedPayload.Entries.SequenceEqual(table) || !validatedPayload.VerifyPayloadSha256())
        throw new InvalidDataException("Versioned immutable ROM payload reader refused pinned table: " + payloadRefusal);
    mutableCallerBytes[0] ^= 1;
    if (validatedPayload.Entries[0] != table[0] || !validatedPayload.VerifyPayloadSha256())
        throw new InvalidOperationException("Accepted ROM payload retained mutable caller-owned bytes.");
    VerifyRomPayloadRefusals(table, payloadSha256);

    byte[] tableMutation = (byte[])table.Clone();
    tableMutation[0] ^= 1;
    string mutatedPayloadSha256 = ComputePayloadDigest(tableMutation);
    if (mutatedPayloadSha256 == payloadSha256 || tableMutation[0] == expectedTable[0])
        throw new InvalidOperationException("One-bit table mutation was not detected by digest and oracle checks.");

    byte[] sourceMutation = (byte[])sourceBytes.Clone();
    int firstEntryIndexInText = fieldMatch.Groups["entries"].Index + entryTokens[0].Index;
    int firstEntryByteOffset = Encoding.UTF8.GetByteCount(source.AsSpan(0, firstEntryIndexInText));
    sourceMutation[firstEntryByteOffset] = sourceMutation[firstEntryByteOffset] == (byte)'0'
        ? (byte)'1' : (byte)'0';
    if (MatchesPin(sourceMutation, expectedByteLength, expectedSourceSha256, out string? mutationRefusal) ||
        mutationRefusal is null || !mutationRefusal.Contains("SHA-256", StringComparison.Ordinal))
        throw new InvalidOperationException("One-byte source snapshot mutation did not refuse on its pinned SHA-256.");

    string declaration = fieldMatch.Groups["declaration"].Value;
    bool mutableArrayDeclaration = Regex.IsMatch(declaration,
        @"\bprivate\s+static\s+byte\s*\[\s*\]\s+ParityTable\b", RegexOptions.CultureInvariant) &&
        !Regex.IsMatch(declaration, @"\breadonly\b", RegexOptions.CultureInvariant);
    if (!mutableArrayDeclaration)
        throw new InvalidDataException("Expected the fixture's mutable static byte[] declaration to remain observable.");

    var report = new
    {
        schema = "circuitweave.rom-feasibility-prototype/v1",
        disposition = "FeasibilityOnly/DiagnosticOnly",
        sourcePin = new
        {
            path = UtilsRelativePath,
            byteLength = sourceBytes.Length,
            sha256 = Convert.ToHexStringLower(SHA256.HashData(sourceBytes))
        },
        boundedObservation = new
        {
            methodShape = "GetParity(byte): return 1 == ParityTable[val]",
            fieldShape = "private static byte[] ParityTable",
            depth = table.Length,
            wordWidth = 1,
            entryDomain = "0/1",
            independentEvenPopcountOracleComparisons = table.Length,
            independentOracleMismatches = oracleMismatches,
            payloadDigestDomain = PayloadDomain.TrimEnd('\0'),
            payloadDigestSeparator = "0x00",
            payloadSha256,
            versionedPayloadReader = "Passed",
            payloadCallerMutation = "Isolated",
            payloadRefusalMutations = "version/profile/address-width/address-signed/result-width/result-signed/four-state/depth/entry/digest/uppercase-digest",
            oneBitTableMutationDetected = mutatedPayloadSha256 != payloadSha256 &&
                tableMutation[0] != expectedTable[0],
            oneByteSourceMutationRefused = mutationRefusal,
            mutableArrayObserved = mutableArrayDeclaration
        },
        eligibility = new
        {
            immutableIntent = "NotEstablished",
            sourceClosure = "NotEstablished",
            actualCscCapture = "NotRun",
            getParityLowering = "NotEligible",
            hwirV02Codec = "NotImplemented",
            rtl = "NotRun",
            admission = "Unchanged"
        },
        scope = "Checks retained source bytes and a ROM payload digest only; it does not prove source closure, immutable hardware intent, Csc consumption, lowering, RTL, or admission."
    };

    Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine("ROM-FEASIBILITY-PASS; entries=256; oracleMismatches=0; payloadReader=Passed; payloadMutationRefusals=12; callerBytesIsolated=true; sourceMutationRefused=true; tableMutationDetected=true; GetParity=NotEligible(mutable byte[]); admission=Unchanged.");
}
catch (Exception exception) when (exception is not OutOfMemoryException && exception is not StackOverflowException)
{
    Console.Error.WriteLine("ROM-FEASIBILITY-REFUSED: " + exception.Message);
    Environment.ExitCode = 1;
}

static string FindRepositoryRoot(string startDirectory)
{
    DirectoryInfo? directory = new(startDirectory);
    while (directory is not null)
    {
        if (File.Exists(Path.Combine(directory.FullName, RelativeFixtureRoot, SnapshotManifestName)))
            return directory.FullName;
        directory = directory.Parent;
    }
    throw new DirectoryNotFoundException("Could not find repository root containing the pinned ROM feasibility fixture.");
}

static bool MatchesPin(byte[] bytes, int expectedByteLength, string expectedSha256, out string? refusal)
{
    if (bytes.Length != expectedByteLength)
    {
        refusal = $"byte length mismatch: expected {expectedByteLength}, observed {bytes.Length}";
        return false;
    }

    string actualSha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
    if (!string.Equals(actualSha256, expectedSha256, StringComparison.OrdinalIgnoreCase))
    {
        refusal = "SHA-256 mismatch";
        return false;
    }

    refusal = null;
    return true;
}

static string ComputePayloadDigest(ReadOnlySpan<byte> entries)
{
    byte[] domain = Encoding.ASCII.GetBytes(PayloadDomain);
    byte[] preimage = new byte[domain.Length + entries.Length];
    domain.CopyTo(preimage, 0);
    entries.CopyTo(preimage.AsSpan(domain.Length));
    return Convert.ToHexStringLower(SHA256.HashData(preimage));
}

static void VerifyRomPayloadRefusals(byte[] table, string digest)
{
    void RequireRefusal(string name, int version = 1, string? profile = null, int addressWidth = 8,
        bool addressSigned = false, int wordWidth = 1, bool wordSigned = false, bool wordFourState = false,
        int depth = 256, byte[]? entries = null, string? expectedDigest = null)
    {
        if (RomLookupPayloadV1.TryRead(version, profile ?? RomLookupPayloadV1.ProfileId,
                addressWidth, addressSigned, wordWidth, wordSigned, wordFourState, depth,
                entries ?? table, expectedDigest ?? digest, out _, out _))
            throw new InvalidOperationException($"Versioned ROM payload reader accepted {name} mutation.");
    }

    RequireRefusal("unsupported-version", version: 2);
    RequireRefusal("unsupported-profile", profile: "hwp-scalar-v1");
    RequireRefusal("wrong-address-width", addressWidth: 7);
    RequireRefusal("signed-address", addressSigned: true);
    RequireRefusal("wrong-result-width", wordWidth: 2);
    RequireRefusal("signed-result", wordSigned: true);
    RequireRefusal("four-state-result", wordFourState: true);
    RequireRefusal("wrong-depth", depth: 255);
    RequireRefusal("wrong-entry-count", entries: table[..^1]);
    byte[] outOfRange = (byte[])table.Clone();
    outOfRange[17] = 2;
    RequireRefusal("out-of-range-entry", entries: outOfRange);
    RequireRefusal("stale-digest", expectedDigest: new string('0', 64));
    RequireRefusal("uppercase-digest", expectedDigest: digest.ToUpperInvariant());
}
