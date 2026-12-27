using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>
/// Research-only, versioned bridge fixture for evaluating a future P06→P02
/// adapter. This is intentionally internal and is not wired to the production
/// coordinator or any admission gate. Its content hash is only a proposed P02
/// payload digest; it cannot grant admission or authenticate a signer.
/// </summary>
internal static class P06P02ReceiptMappingV1
{
    public const string Schema = "cw.p06-p02.receipt-map/v1";
    private const int MaxRawOutputPayloadBytes = 16_777_216;
    private const int MaxRawOutputPayloadBase64Chars = 22_369_624;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private sealed class CancellableBufferWriter(CancellationToken cancellationToken) : IBufferWriter<byte>
    {
        private readonly ArrayBufferWriter<byte> buffer = new();

        public void Advance(int count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            buffer.Advance(count);
        }

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return buffer.GetMemory(sizeHint);
        }

        public Span<byte> GetSpan(int sizeHint = 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return buffer.GetSpan(sizeHint);
        }

        internal ReadOnlySpan<byte> WrittenSpan => buffer.WrittenSpan;
        internal byte[] ToArray(CancellationToken cancellationToken)
        {
            ReadOnlySpan<byte> source = buffer.WrittenSpan;
            byte[] result = new byte[source.Length];
            for (int offset = 0; offset < source.Length; offset += 64 * 1024)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int count = Math.Min(64 * 1024, source.Length - offset);
                source.Slice(offset, count).CopyTo(result.AsSpan(offset, count));
            }
            cancellationToken.ThrowIfCancellationRequested();
            return result;
        }
    }

    public sealed record Receipt(
        string Schema,
        string BindingId,
        string SourceSymbolSha256,
        string EvidenceId,
        string Stage,
        string Disposition,
        string SourceSha256,
        string HwirSha256,
        string RtlSha256,
        string ToolchainSha256,
        string TargetSha256,
        string LockSha256,
        string InputSha256,
        string RawOutputSha256,
        string RawOutputPayloadBase64,
        string ArtifactSetSha256,
        string ToolBinarySha256,
        string ToolVersion,
        string AuthorityId,
        string AuthorityEvidenceSha256,
        string AuthorityEvidenceBase64,
        VerificationEvidence P06Evidence);

    public sealed record MappedReceipt(HwEvidenceReference Reference, byte[] Payload,
        Receipt Descriptor);

    /// <summary>
    /// Maps one passed P06 stage into a research receipt reference. The result
    /// must never bypass the normal P02 reader/verifier and is not production-ready.
    /// </summary>
    public static MappedReceipt Map(VerificationEvidence evidence, string bindingId,
        string sourceSymbolSha256, ReadOnlySpan<byte> rawOutputPayload,
        ReadOnlySpan<byte> authorityEvidencePayload, string artifactRoot,
        IReadOnlyList<VerificationRtlFile> artifacts, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(evidence);
        if (rawOutputPayload.IsEmpty || rawOutputPayload.Length > 16_777_216 ||
            evidence.RawOutputPayload is null || evidence.RawOutputPayload.Length != rawOutputPayload.Length)
            throw new InvalidOperationException("Raw P06 output bytes are absent, oversized, or do not match the retained evidence.");
        if (evidence.Disposition != VerificationDisposition.Passed ||
            evidence.Stage is VerificationStage.SourceIdentity or VerificationStage.HardwareAdmission or VerificationStage.CanonicalHwir ||
            evidence.ArtifactDigest is null ||
            string.IsNullOrWhiteSpace(bindingId) || !IsSha256(sourceSymbolSha256) ||
            !ImmutableVerificationEvidence.IsAuthenticId(evidence) ||
            string.IsNullOrWhiteSpace(evidence.EvidenceId) ||
            string.IsNullOrWhiteSpace(evidence.ToolVersion) ||
            string.IsNullOrWhiteSpace(evidence.AuthorityId) ||
            authorityEvidencePayload.IsEmpty ||
            Sha256Cancellable(authorityEvidencePayload, cancellationToken) != evidence.AuthorityEvidenceSha256)
            throw new InvalidOperationException("Only passed P06 stages with output artifacts and authority references can be mapped.");

        string rawOutputSha256 = Sha256Cancellable(rawOutputPayload, cancellationToken);
        if (
            !SequenceEqualCancellable(rawOutputPayload, evidence.RawOutputPayload, cancellationToken) ||
            evidence.OutputSha256 != rawOutputSha256)
            throw new InvalidOperationException("Raw P06 output bytes are absent, oversized, or do not match the retained evidence.");
        string artifactSetSha256 = HashFiles(artifactRoot, artifacts, cancellationToken);
        if (evidence.ArtifactDigest != artifactSetSha256)
            throw new InvalidOperationException("P06 raw output or ordered artifact-set digest changed before P02 mapping.");

        Receipt descriptor = new(
            Schema,
            bindingId,
            sourceSymbolSha256,
            evidence.EvidenceId,
            evidence.Stage.ToString(),
            evidence.Disposition.ToString(),
            evidence.SourceDigest,
            evidence.HwirDigest,
            evidence.RtlDigest,
            evidence.ToolchainDigest,
            evidence.TargetDigest,
            evidence.LockDigest,
            evidence.InputSha256,
            rawOutputSha256,
            Convert.ToBase64String(rawOutputPayload),
            artifactSetSha256,
            evidence.ToolBinarySha256,
            evidence.ToolVersion,
            evidence.AuthorityId,
            evidence.AuthorityEvidenceSha256 ?? "",
            Convert.ToBase64String(authorityEvidencePayload),
            evidence);

        foreach (string digest in new[]
        {
            descriptor.SourceSha256, descriptor.HwirSha256, descriptor.RtlSha256,
            descriptor.ToolchainSha256, descriptor.TargetSha256, descriptor.LockSha256,
            descriptor.InputSha256, descriptor.RawOutputSha256, descriptor.ArtifactSetSha256,
            descriptor.ToolBinarySha256, descriptor.AuthorityEvidenceSha256
        })
            if (!IsSha256(digest))
                throw new InvalidOperationException("P06 receipt mapping requires complete SHA-256 pins.");

        byte[] payload = SerializeCancellable(descriptor, cancellationToken);
        string payloadDigest = Sha256Cancellable(payload, cancellationToken);
        HwEvidenceReference reference = new HwEvidenceReference(evidence.EvidenceId, payloadDigest,
            Level(evidence.Stage), evidence.SourceDigest, evidence.HwirDigest,
            evidence.RtlDigest, evidence.ToolchainDigest);
        return new MappedReceipt(reference, payload, descriptor);
    }

    public static Receipt ReadAndValidate(ReadOnlySpan<byte> payload, HwEvidenceReference reference,
        string expectedBindingId, string expectedSourceSymbolSha256,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(reference);
        if (payload.IsEmpty || !IsSha256(reference.Digest) ||
            Sha256Cancellable(payload, cancellationToken) != reference.Digest)
            throw new InvalidOperationException("P02 reference must pin the exact mapping payload bytes.");
        cancellationToken.ThrowIfCancellationRequested();
        if (!HasBoundedRawPayloadFields(payload, cancellationToken))
            throw new InvalidOperationException("P06 raw output payload exceeds its established bound or is not canonical Base64 JSON.");
        Receipt? descriptor = JsonSerializer.Deserialize<Receipt>(payload, JsonOptions);
        cancellationToken.ThrowIfCancellationRequested();
        if (descriptor is null)
            throw new InvalidOperationException("Receipt mapping identity, scope, or status does not match the P02 reference.");
        cancellationToken.ThrowIfCancellationRequested();
        CancellableBufferWriter canonicalPayload = SerializeCancellableToBuffer(descriptor, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!SequenceEqualCancellable(payload, canonicalPayload.WrittenSpan, cancellationToken) ||
            descriptor.Schema != Schema || descriptor.BindingId != expectedBindingId ||
            descriptor.SourceSymbolSha256 != expectedSourceSymbolSha256 ||
            descriptor.EvidenceId != reference.EvidenceId ||
            descriptor.SourceSha256 != reference.SourceDigest ||
            descriptor.HwirSha256 != reference.HwirDigest ||
            descriptor.RtlSha256 != reference.RtlDigest ||
            descriptor.ToolchainSha256 != reference.ToolchainDigest ||
            descriptor.Disposition != VerificationDisposition.Passed.ToString() ||
            !Enum.TryParse(descriptor.Stage, ignoreCase: false, out VerificationStage stage) ||
            !Enum.IsDefined(stage) || Enum.GetName(stage) != descriptor.Stage || !IsMappableStage(stage) ||
            Level(stage) != reference.Level ||
            !ImmutableVerificationEvidence.IsAuthenticId(descriptor.P06Evidence) ||
            descriptor.P06Evidence.EvidenceId != descriptor.EvidenceId ||
            descriptor.P06Evidence.Stage != stage ||
            descriptor.P06Evidence.Disposition != VerificationDisposition.Passed ||
            descriptor.P06Evidence.SourceDigest != descriptor.SourceSha256 ||
            descriptor.P06Evidence.HwirDigest != descriptor.HwirSha256 ||
            descriptor.P06Evidence.RtlDigest != descriptor.RtlSha256 ||
            descriptor.P06Evidence.ToolchainDigest != descriptor.ToolchainSha256 ||
            descriptor.P06Evidence.TargetDigest != descriptor.TargetSha256 ||
            descriptor.P06Evidence.LockDigest != descriptor.LockSha256 ||
            descriptor.P06Evidence.InputSha256 != descriptor.InputSha256 ||
            descriptor.P06Evidence.ToolBinarySha256 != descriptor.ToolBinarySha256 ||
            descriptor.P06Evidence.OutputSha256 != descriptor.RawOutputSha256 ||
            !IsRawOutputPayloadValid(descriptor.RawOutputPayloadBase64, descriptor.RawOutputSha256,
                descriptor.P06Evidence.RawOutputPayload, cancellationToken) ||
            descriptor.P06Evidence.ArtifactDigest != descriptor.ArtifactSetSha256 ||
            descriptor.P06Evidence.AuthorityId != descriptor.AuthorityId ||
            descriptor.P06Evidence.AuthorityEvidenceSha256 != descriptor.AuthorityEvidenceSha256 ||
            !IsSha256(descriptor.AuthorityEvidenceSha256) ||
            !IsSha256(descriptor.SourceSymbolSha256) ||
            !IsAuthorityPayloadValid(descriptor.AuthorityEvidenceBase64, descriptor.AuthorityEvidenceSha256,
                cancellationToken))
            throw new InvalidOperationException("Receipt mapping identity, scope, or status does not match the P02 reference.");
        return descriptor;
    }

    private static byte[] SerializeCancellable<T>(T value, CancellationToken cancellationToken)
    {
        CancellableBufferWriter output = SerializeCancellableToBuffer(value, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        byte[] bytes = output.ToArray(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return bytes;
    }

    private static CancellableBufferWriter SerializeCancellableToBuffer<T>(T value,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CancellableBufferWriter output = new(cancellationToken);
        using (Utf8JsonWriter writer = new(output))
        {
            JsonSerializer.Serialize(writer, value, JsonOptions);
            writer.Flush();
        }
        cancellationToken.ThrowIfCancellationRequested();
        return output;
    }

    private static bool IsMappableStage(VerificationStage stage) => stage is
        VerificationStage.GoldenVectors or VerificationStage.RtlSimulation or
        VerificationStage.BoundedFormal or VerificationStage.RtlEquivalence or
        VerificationStage.CycleEquivalence or VerificationStage.RetireTraceEquivalence or
        VerificationStage.Synthesis or VerificationStage.TimingAndArea;

    private static bool IsAuthorityPayloadValid(string base64, string sha256, CancellationToken cancellationToken)
    {
        // Map only emits a non-empty authority payload. Keep the reader's
        // admission rule aligned. Decode in fixed-size chunks so this field
        // cannot force an unbounded decoded-byte allocation before validation.
        return IsBase64PayloadValid(base64, sha256, expectedPayload: default,
            comparePayload: false, cancellationToken);
    }

    private static bool IsRawOutputPayloadValid(string base64, string sha256, byte[] embeddedPayload,
        CancellationToken cancellationToken)
    {
        if (base64 is null || base64.Length is < 1 or > MaxRawOutputPayloadBase64Chars) return false;
        return IsBase64PayloadValid(base64, sha256, embeddedPayload,
            comparePayload: true, cancellationToken);
    }

    private static bool IsBase64PayloadValid(string base64, string sha256, ReadOnlySpan<byte> expectedPayload,
        bool comparePayload, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(base64)) return false;
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<char> quartet = stackalloc char[4];
        Span<byte> decoded = stackalloc byte[3];
        int quartetLength = 0;
        int decodedLength = 0;
        bool padded = false;
        for (int i = 0; i < base64.Length; i++)
        {
            if ((i & 0xFFFF) == 0) cancellationToken.ThrowIfCancellationRequested();
            char value = base64[i];
            if (value is ' ' or '\t' or '\r' or '\n') continue;
            if (padded) return false;
            quartet[quartetLength++] = value;
            if (quartetLength != quartet.Length) continue;
            if (!Convert.TryFromBase64Chars(quartet, decoded, out int written) || written is < 1 or > 3)
                return false;
            if (comparePayload &&
                (written > MaxRawOutputPayloadBytes - decodedLength ||
                 written > expectedPayload.Length - decodedLength ||
                 !expectedPayload.Slice(decodedLength, written).SequenceEqual(decoded[..written])))
                return false;
            hash.AppendData(decoded[..written]);
            decodedLength += written;
            padded = quartet[2] == '=' || quartet[3] == '=';
            quartetLength = 0;
        }
        cancellationToken.ThrowIfCancellationRequested();
        return quartetLength == 0 && decodedLength > 0 &&
            (!comparePayload || decodedLength == expectedPayload.Length) &&
            Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant() == sha256;
    }

    private static bool HasBoundedRawPayloadFields(ReadOnlySpan<byte> payload,
        CancellationToken cancellationToken)
    {
        Utf8JsonReader reader = new(payload, new JsonReaderOptions { MaxDepth = 64 });
        int p06EvidenceDepth = -1;
        bool p06EvidenceObjectPending = false;
        bool rawPayloadValuePending = false;
        bool embeddedRawPayloadValuePending = false;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!reader.Read()) break;
            cancellationToken.ThrowIfCancellationRequested();

            if (rawPayloadValuePending || embeddedRawPayloadValuePending)
            {
                bool boundedCanonicalBase64 = IsBoundedRawBase64JsonString(ref reader, cancellationToken);
                rawPayloadValuePending = false;
                embeddedRawPayloadValuePending = false;
                if (!boundedCanonicalBase64) return false;
            }

            if (p06EvidenceObjectPending)
            {
                p06EvidenceObjectPending = false;
                if (reader.TokenType != JsonTokenType.StartObject) return false;
                p06EvidenceDepth = reader.CurrentDepth;
            }

            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                if (reader.CurrentDepth == 1 && reader.ValueTextEquals("rawOutputPayloadBase64"u8))
                    rawPayloadValuePending = true;
                if (reader.CurrentDepth == 1 && reader.ValueTextEquals("p06Evidence"u8))
                    p06EvidenceObjectPending = true;
                else if (p06EvidenceDepth >= 0 && reader.CurrentDepth == p06EvidenceDepth + 1 &&
                    reader.ValueTextEquals("rawOutputPayload"u8))
                    embeddedRawPayloadValuePending = true;
            }
            else if (reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == p06EvidenceDepth)
            {
                p06EvidenceDepth = -1;
            }
        }

        return true;
    }

    private static bool IsBoundedRawBase64JsonString(ref Utf8JsonReader reader,
        CancellationToken cancellationToken)
    {
        if (reader.TokenType != JsonTokenType.String) return false;
        ReadOnlySpan<byte> value = reader.ValueSpan;
        int stringLength = 0;
        int significantLength = 0;
        int padding = 0;
        int firstPaddingPosition = -1;
        bool paddingStarted = false;
        for (int i = 0; i < value.Length;)
        {
            if ((i & 0xFFFF) == 0) cancellationToken.ThrowIfCancellationRequested();
            int current = value[i++];
            if (current == '\\')
            {
                if (i >= value.Length) return false;
                byte escape = value[i++];
                current = escape switch
                {
                    (byte)'/' => '/',
                    (byte)'t' => '\t',
                    (byte)'r' => '\r',
                    (byte)'n' => '\n',
                    (byte)'u' => ReadEscapedAscii(value, ref i),
                    _ => -1
                };
                if (current < 0) return false;
            }
            else if (current > 0x7F)
            {
                return false;
            }

            if (++stringLength > MaxRawOutputPayloadBase64Chars) return false;
            if (current is ' ' or '\t' or '\r' or '\n') continue;

            int position = significantLength & 3;
            if (current == '=')
            {
                if (padding == 0 && position >= 2)
                {
                    padding = 1;
                    firstPaddingPosition = position;
                }
                else if (padding == 1 && firstPaddingPosition == 2 && position == 3)
                {
                    padding = 2;
                }
                else
                {
                    return false;
                }
                paddingStarted = true;
            }
            else
            {
                bool base64 = (current >= 'A' && current <= 'Z') ||
                    (current >= 'a' && current <= 'z') ||
                    (current >= '0' && current <= '9') || current == '+' || current == '/';
                if (!base64 || paddingStarted) return false;
            }
            significantLength++;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (significantLength == 0 || (significantLength & 3) != 0 ||
            (padding == 1 && firstPaddingPosition != 3) || (padding == 2 && firstPaddingPosition != 2))
            return false;
        int decodedLength = (significantLength / 4) * 3 - padding;
        return decodedLength is > 0 and <= MaxRawOutputPayloadBytes;
    }

    private static int ReadEscapedAscii(ReadOnlySpan<byte> value, ref int index)
    {
        if (value.Length - index < 4) return -1;
        int decoded = 0;
        for (int i = 0; i < 4; i++)
        {
            byte c = value[index++];
            int digit = c switch
            {
                >= (byte)'0' and <= (byte)'9' => c - '0',
                >= (byte)'a' and <= (byte)'f' => c - 'a' + 10,
                >= (byte)'A' and <= (byte)'F' => c - 'A' + 10,
                _ => -1
            };
            if (digit < 0) return -1;
            decoded = (decoded << 4) | digit;
        }
        return decoded <= 0x7F ? decoded : -1;
    }

    private static HwProofLevel Level(VerificationStage stage) => stage switch
    {
        VerificationStage.GoldenVectors or VerificationStage.RtlSimulation or
        VerificationStage.BoundedFormal or VerificationStage.RtlEquivalence or
        VerificationStage.Synthesis or VerificationStage.TimingAndArea => HwProofLevel.Functional,
        VerificationStage.CycleEquivalence => HwProofLevel.CycleAccurate,
        VerificationStage.RetireTraceEquivalence => HwProofLevel.Architectural,
        _ => HwProofLevel.SyntaxOnly
    };

    private static bool IsSha256(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string Sha256Cancellable(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (!bytes.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = Math.Min(bytes.Length, 64 * 1024);
            hash.AppendData(bytes[..count]);
            bytes = bytes[count..];
        }
        cancellationToken.ThrowIfCancellationRequested();
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static bool SequenceEqualCancellable(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right,
        CancellationToken cancellationToken)
    {
        if (left.Length != right.Length) return false;
        while (!left.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = Math.Min(left.Length, 64 * 1024);
            if (!left[..count].SequenceEqual(right[..count])) return false;
            left = left[count..];
            right = right[count..];
        }
        cancellationToken.ThrowIfCancellationRequested();
        return true;
    }

    private static string HashFiles(string root, IReadOnlyList<VerificationRtlFile> artifacts,
        CancellationToken cancellationToken)
    {
        StringComparer pathComparer = OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        if (string.IsNullOrWhiteSpace(root) || artifacts is null || artifacts.Count is < 1 or > 128 ||
            artifacts.Any(x => x is null || string.IsNullOrWhiteSpace(x.RelativePath) || !IsSha256(x.Sha256)) ||
            artifacts.Select(x => x.RelativePath).Distinct(pathComparer).Count() != artifacts.Count)
            throw new InvalidOperationException("Bounded, unique artifact pins are required.");
        string fullRoot = Path.GetFullPath(root);
        if (!Directory.Exists(fullRoot) || HasReparseAncestor(fullRoot))
            throw new InvalidOperationException("Artifact root is missing or redirected.");
        string prefix = fullRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        StringBuilder canonical = new();
        foreach (VerificationRtlFile artifact in artifacts.OrderBy(x => x.RelativePath, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Path.IsPathRooted(artifact.RelativePath) || artifact.RelativePath.Split('/', '\\')
                    .Any(part => part is "" or "." or ".."))
                throw new InvalidOperationException("Artifact path is not a confined relative path.");
            string path = Path.GetFullPath(Path.Combine(fullRoot, artifact.RelativePath));
            if (!path.StartsWith(prefix, StringComparison.Ordinal) || !File.Exists(path) ||
                HasReparseAncestor(Path.GetDirectoryName(path)!) ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                new FileInfo(path).Length > 32 * 1024 * 1024)
                throw new InvalidOperationException("Artifact is missing, redirected, or outside its root.");
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            long initialLength = stream.Length;
            if (initialLength > 32 * 1024 * 1024)
                throw new InvalidOperationException("Artifact is missing, redirected, or outside its root.");
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[8192];
            long total = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int count = stream.Read(buffer);
                if (count == 0) break;
                total += count;
                if (total > 32 * 1024 * 1024)
                    throw new InvalidOperationException("Artifact bytes changed before P02 mapping.");
                hash.AppendData(buffer, 0, count);
            }
            if (total != initialLength || stream.Length != initialLength)
                throw new InvalidOperationException("Artifact bytes changed before P02 mapping.");
            cancellationToken.ThrowIfCancellationRequested();
            string actual = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            if (actual != artifact.Sha256)
                throw new InvalidOperationException("Artifact bytes changed before P02 mapping.");
            canonical.Append(artifact.RelativePath).Append('\0').Append(artifact.Sha256).Append('\n');
        }
        return ImmutableVerificationEvidence.HashText(canonical.ToString());
    }

    private static bool HasReparseAncestor(string path)
    {
        string? current = Path.GetFullPath(path);
        while (current is not null)
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return true;
            current = Path.GetDirectoryName(current);
        }
        return false;
    }
}
