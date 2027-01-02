using System.Text.Json;
using System.Security.Cryptography;
using CircuitWeave.Visualization.Publishing;

namespace CircuitWeave.Cli;

internal static class CSharpHlsProduceCommand
{
    internal const string SnapshotBoundMemoryBirFormat = "snapshot-bound-v1";
    internal const string FrontendPinnedMemoryBirFormat = "snapshot-bound-v2";
    private const string Usage = "Usage: csharp-hls produce --request <json> --request-sha256 <sha256> --workspace <existing-directory> --producer-image-sha256 <sha256> --producer-source-snapshot-sha256 <sha256> [--result-format transition-stage-v1|clocked-mlir-v1|clocked-circt-sv-v1|clocked-circt-sv-v2 [--clocked-firtool <absolute-linux-path> --expected-hwir-sha256 <sha256> --expected-mlir-sha256 <sha256>] --stop-after hwir|rtl | --result-format fixed-point-mul-v1|fixed-point-circt-mlir-v1|fixed-point-circt-sv-v1|fixed-point-circt-pair-v1 (CIRCT requires pinned vectors) --fixed-point-profile signed16-floor-wrap|signed16-toward-zero-wrap|signed16-nearest-ties-positive-wrap|signed16-nearest-ties-even-wrap|signed16-ceiling-wrap|signed16-ceiling-saturate|unsigned16-ceiling-wrap|unsigned16-ceiling-saturate|signed16-q15-floor-saturate|signed16-floor-saturate|unsigned16-floor-wrap|unsigned16-floor-saturate|unsigned16-nearest-half-up-wrap|unsigned16-nearest-ties-even-wrap --fixed-point-fraction F [--fixed-point-vectors <absolute-json> --fixed-point-vectors-sha256 <sha256>] [fixed-point-circt-sv-v1 or fixed-point-circt-pair-v1: --clocked-firtool <absolute-linux-path> --expected-hwir-sha256 <pin> --expected-mlir-sha256 <pin> [--fixed-point-check-sv <absolute-json> --fixed-point-check-sv-sha256 <pin> (required for pair)]] --architecture fixed --schedule <json> --schedule-sha256 <sha256> --stop-after rtl --clocked-rtl CandidateOnly | --result-format scalar-stage-v2 --architecture fixed --stop-after bir|architecture|schedule|hwir|rtl | --result-format elastic-v1|elastic-v2|elastic-dual-v1|elastic-core-circt-mlir-v1 [--elastic-core-check-report <absolute-json> --elastic-core-check-report-sha256 <pin> [--clocked-firtool <absolute-linux-path> --expected-hwir-sha256 <pin> --expected-mlir-sha256 <pin> [--elastic-core-check-sv <absolute-json> --elastic-core-check-sv-sha256 <pin> [--elastic-core-prepare-pair true [--elastic-core-pair-expectations <absolute-json> --elastic-core-pair-expectations-sha256 <pin> [--elastic-core-compact-plan true] [--elastic-core-pair-plan <absolute-json> --elastic-core-pair-plan-sha256 <pin> --elastic-core-pair-host <absolute-json> --elastic-core-pair-host-sha256 <pin> --elastic-core-native-capture <absolute-json> --elastic-core-native-capture-sha256 <pin> --elastic-core-circt-capture <absolute-json> --elastic-core-circt-capture-sha256 <pin>]]]]]] (dual inspection: [--dual-elastic-require-coverage true|round-robin-v2|joint-reset-v3|shared-slot-v4]) (dual lineage: --dual-elastic-lineage true --dual-elastic-export FILE --dual-elastic-export-sha256 SHA; dual inspection: --dual-elastic-export FILE --dual-elastic-export-sha256 SHA --dual-elastic-expectations FILE --dual-elastic-expectations-sha256 SHA --dual-elastic-trace FILE --dual-elastic-trace-sha256 SHA [--dual-elastic-check-lineage FILE --dual-elastic-check-lineage-sha256 SHA] [--dual-elastic-vectors FILE --dual-elastic-vectors-sha256 SHA [--dual-elastic-host FILE --dual-elastic-host-sha256 SHA --dual-elastic-capture FILE --dual-elastic-capture-sha256 SHA]]; v2 requires --stage-store DIR [--resume-elastic SHA256 [--elastic-trace <absolute-json> --elastic-trace-sha256 <sha256>]]) --elastic-module <name> --elastic-stages <0..16> --architecture fixed --schedule <json> --schedule-sha256 <sha256> --stop-after rtl --clocked-rtl CandidateOnly | --result-format ram-ranked-v1 --architecture ram-variants --ram-priorities <metric,...> --stage-store <directory> --resume-stage <bir-checkpoint> --stop-after rtl --clocked-rtl CandidateOnly | --result-format temporal-structural-v1 --architecture temporal --temporal-max-edges <4..18> --stop-after hwir --schedule <interface-json> --schedule-sha256 <sha256> | --result-format ram-guarded-pair-replay-v1|ram-guarded-pair-trace-v1|ram-guarded-pair-rtl-plan-v1|ram-guarded-pair-write-probe-plan-v1|ram-guarded-pair-write-probe-plan-v2|ram-guarded-pair-write-probe-plan-v3|ram-guarded-pair-circt-mlir-v1|ram-guarded-pair-circt-sv-v1 --architecture temporal --clocked-rtl CandidateOnly --stop-after rtl --stage-store <directory> --memory-bir-format snapshot-bound-v1|snapshot-bound-v2 --ram-pair-pins <json> --ram-pair-pins-sha256 <sha256> [trace: --ram-pair-vectors <json> --ram-pair-vectors-sha256 <sha256>] [write-probe cold replay: --ram-pair-check-plan <absolute-json> --ram-pair-check-plan-sha256 <sha256>] [circt-sv: --ram-circt-mlir-report <absolute-json> --ram-circt-mlir-report-sha256 <sha256> --clocked-firtool <absolute-linux-path>] | --result-format compilation-v1 | --result-format ram-structural-v1|ram-structural-v2|ram-structural-v3 --architecture ram-variants --stop-after hwir | --stop-after bir|architecture|schedule|hwir|rtl] [--architecture fixed|temporal|fsm|ram-variants (ram-variants builds dedicated, add,mul, mul3 and the selected addN,mulM pairs together, defaults to add2,mul2 and requires a pinned cyclic RAM request and --stage-store DIR, optionally reuses BIR via --resume-stage SHA256, and supports --stop-after hwir or --result-format compilation-v1)] [--architecture-unit add|sub|mul|and|or|xor|add,mul|addN,mulM|mul3|v1-r1w1..v1-r1w4|v1-reg-add|v1-reg-sub|v1-reg-mul|v1-reg-add,mul (append +reg-add, +reg-sub, +reg-mul or +reg-add,mul to a port policy) (v1-* requires cyclic RAM, temporal stage stop or ram-structural-v3 slash list with optional --ram-max-edges N --ram-max-ii N, or --result-format ram-compilation-v2 --architecture temporal --resume-stage ArchitectureOrHwirSha --clocked-rtl CandidateOnly) (N and M are positive decimal channel counts; ram-variants accepts addN,mulM/addP,mulQ or auto:ADD_MIN-ADD_MAX,MUL_MIN-MUL_MAX) (required for temporal)] [--temporal-unit add|sub|mul|and|or|xor (compilation-v1 direct packed or explicit clocked only)] [--compare-forwarding both] [--schedule-store <private-directory> [--resume-schedule <stage-sha256>]] [--stage-store <private-directory> [--resume-stage <checkpoint-sha256> | --resume-compatible <semanticStageSha256,birStageSha256>]] [--bridge-workspace <directory> --bridge-key-file <file> --bridge-retention-manifest <json> --bridge-retention-sha256 <sha256> [--bridge-ledger-sha256 <approved-ledger-sha256>] [--bridge-collect true]] [--snapshot-input <absolute-graph-file>] [--source-display-root <absolute-host-root>] [--generator-attestation-public-key <pem> --generator-attestation-public-key-sha256 <sha256> --generator-attestation-key-id <id>] [--generator-request-pins <absolute-json> --generator-request-pins-sha256 <sha256>] [--root-sandbox-request <json> --root-sandbox-request-sha256 <sha256>] [--capture-receipt <json> --capture-receipt-sha256 <sha256>] [--packed-state <json> --packed-state-sha256 <sha256>] [--schedule <json> --schedule-sha256 <sha256> [--schedule-circt <pinned-linux-tool-directory>]] [--clocked-rtl CandidateOnly] [--prototype-rtl-profile <json> --prototype-rtl-profile-sha256 <sha256> --prototype-rtl-run-id <id>] [--validation-mode Prototype|Engineering|Qualification (blocked pending execution evidence) --run-policy-session <session.json> --run-policy-result <new-result.json> [--run-policy-session-sha256 <sha256> (attempt-bound refusal v2) [--run-policy-format refusal-v3]]]";

    internal static bool TryFindUniqueResultAssignment(string rtlText, out string moduleName,
        out int line, out int column) =>
        CSharpHlsCompileService.TryFindUniqueResultAssignment(rtlText, out moduleName, out line, out column);

    private const string CommittedFrameTag = "CW-COMMITTED/1 ";

    private const string StreamReceiptTag = "CW-STREAM-RECEIPT/1\n";
    private const string ClaimReadyTag = "CW-CLAIM-READY/1";
    private static readonly int StreamReceiptOverhead = ClaimReadyTag.Length + 1 + 64 + 1 + 32 + 1 +
        StreamReceiptTag.Length + 32;

    internal static bool FitsCommittedFrame(string payload, bool streamReceipt = false) =>
        System.Text.Encoding.UTF8.GetByteCount(payload) + 1L + CommittedFrameTag.Length + 4 * 65 +
        (streamReceipt ? StreamReceiptOverhead : 0) <= 512 * 1024;

    private static byte[]? CommittedFrame(string challenge, string request, string manifest, string payload)
    {
        if (manifest.Length != 64 || !manifest.All(char.IsAsciiHexDigit) ||
            !FitsCommittedFrame(payload)) return null;
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(payload + "\n");
        string digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        string header = $"{CommittedFrameTag}{challenge} {request.ToLowerInvariant()} {manifest.ToLowerInvariant()} {digest}\n";
        return [.. System.Text.Encoding.ASCII.GetBytes(header), .. bytes];
    }

    private static byte[] ConsumeDeliveryKey(Stream input, bool requireEof)
    {
        byte[] key = new byte[32];
        try
        {
            input.ReadExactly(key);
            if (requireEof && input.ReadByte() != -1) throw new InvalidDataException("Unexpected delivery key suffix.");
            return key;
        }
        catch
        {
            CryptographicOperations.ZeroMemory(key);
            throw;
        }
    }

    private static bool SupportsLiveClaimStreams() =>
        OperatingSystem.IsLinux() && Console.IsInputRedirected &&
        Console.OutputEncoding.CodePage == 65001 && Console.Out.NewLine == "\n" && Console.Error.NewLine == "\n";

    private static async Task<bool> ReadClaimDecisionAsync(Stream input, string challenge, Guid attempt, CancellationToken token)
    {
        string suffix = $" {challenge} {attempt:N}";
        byte[] expected = System.Text.Encoding.ASCII.GetBytes("CW-CLAIM/1" + suffix + "\n");
        await Console.Error.WriteLineAsync(ClaimReadyTag + suffix).WaitAsync(token).ConfigureAwait(false);
        await Console.Error.FlushAsync(token).ConfigureAwait(false);
        byte[] decision = new byte[expected.Length + 1];
        int length = await input.ReadAtLeastAsync(decision.AsMemory(), decision.Length, false, token)
            .AsTask().WaitAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return length == expected.Length && decision.AsSpan(0, length).SequenceEqual(expected);
    }

    private const string PendingReceiptPath = "/output/recovery/committed.pending";
    private const string ReadyReceiptPath = "/output/recovery/committed.v2";

    private static bool StoreCommittedFrame(byte[] secret, byte[] frame, Guid? claimedAttempt)
    {
        const string pending = PendingReceiptPath;
        const string ready = ReadyReceiptPath;
        try
        {
            using var file = new FileStream(pending, FileMode.CreateNew, FileAccess.ReadWrite,
                PublicationFileIdentity.WriterShare);
            byte[] encoded = AuthenticateCommittedFrame(secret, frame, claimedAttempt);
            file.Write(encoded);
            file.Flush(flushToDisk: true);
            using FileStream? witness = PublicationFileIdentity.RetainForMove(file);
            if (witness is null) return false;
            PublicationFileIdentity.RequireProposal(witness, pending, encoded, CancellationToken.None);
            try { File.Move(pending, ready, overwrite: false); }
            catch (Exception moveError) when (moveError is IOException or UnauthorizedAccessException)
            {
                // A lost acknowledgement permits checking either name for the
                // original file. Never rename it again.
                try
                {
                    PublicationFileIdentity.RequireProposal(witness, ready, encoded, CancellationToken.None);
                    return true;
                }
                catch (Exception readError) when (readError is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    if (!DeliveryEntryAbsent(ready)) return false;
                    PublicationFileIdentity.RequireProposal(witness, pending, encoded, CancellationToken.None);
                    // The original file is still pending. Delivery has not completed.
                    return false;
                }
            }
            try
            {
                PublicationFileIdentity.RequireProposal(witness, ready, encoded, CancellationToken.None);
            }
            catch (IOException readError) when (readError is not
                (FileNotFoundException or DirectoryNotFoundException or EndOfStreamException or PathTooLongException))
            {
                // Retry only the read of the original file under the same witness.
                PublicationFileIdentity.RequireProposal(witness, ready, encoded, CancellationToken.None);
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // The original publication is already committed. Leave private cleanup
            // to the owner of the run and preserve normal stdout delivery.
            return false;
        }
    }

    private static byte[] AuthenticateCommittedFrame(byte[] secret, byte[] frame, Guid? claimedAttempt)
    {
        using var authentication = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, secret);
        if (claimedAttempt is { } id)
        {
            authentication.AppendData("CW-CLAIM-RECEIPT/1"u8);
            authentication.AppendData(id.ToByteArray());
        }
        authentication.AppendData(frame);
        byte[] mac = authentication.GetHashAndReset();
        byte[] encoded = new byte[checked(mac.Length + frame.Length)];
        mac.CopyTo(encoded, 0);
        frame.CopyTo(encoded, mac.Length);
        return encoded;
    }

    private static bool TryUseStreamReceipt(byte[] secret, byte[] frame, Guid attempt)
    {
        if (frame.Length + StreamReceiptOverhead > 512 * 1024) return false;
        try
        {
            if (!DeliveryEntryAbsent(PendingReceiptPath) || !DeliveryEntryAbsent(ReadyReceiptPath)) return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        try
        {
            Stream output = Console.OpenStandardError();
            output.Write(System.Text.Encoding.ASCII.GetBytes(StreamReceiptTag));
            output.Write(AuthenticateCommittedFrame(secret, frame, attempt));
            output.Flush();
        }
        catch (IOException)
        {
            // A partial frame cannot be authenticated. Never append diagnostics or retry.
        }
        return true;
    }

    private static bool DeliveryEntryAbsent(string path)
    {
        try
        {
            _ = File.GetAttributes(path);
            return false;
        }
        catch (FileNotFoundException)
        {
            return true;
        }
    }

    private static void MirrorCommittedResponse(byte[] frame)
    {
        try
        {
            Stream mirror = Console.OpenStandardError();
            mirror.Write(frame);
            mirror.Flush();
        }
        catch (IOException) { /* Primary output already flushed. Never retry publication. */ }
    }

    public static async Task<int> RunAsync(string[] args)
    {
        if (args is ["csharp-hls", "produce", "--committed-stream-receipt-capability"])
        {
            if (!SupportsLiveClaimStreams()) return 2;
            Console.Out.WriteLine("CW-CLAIM/1 pipe-v3 32 private-file/v2 524288 attempt-mac-v1 stderr-receipt/v1");
            return 0;
        }
        if (args is ["csharp-hls", "produce", "--committed-claim-capability"])
        {
            if (!SupportsLiveClaimStreams()) return 2;
            Console.Out.WriteLine("CW-CLAIM/1 pipe-v2 32 private-file/v2 524288 attempt-mac-v1");
            return 0;
        }
        if (args is ["csharp-hls", "produce", "--committed-response-capability"])
        {
            if (!OperatingSystem.IsLinux() || !Console.IsInputRedirected ||
                Console.OutputEncoding.CodePage != 65001 || Console.Out.NewLine != "\n")
                return 2;
            Console.Out.WriteLine("CW-COMMITTED/1 pipe-v1 32 private-file/v2 524288");
            return 0;
        }
        if (args.Length < 8 || args.Length % 2 != 0 || args[0] != "csharp-hls" || args[1] != "produce" ||
            args[2] != "--request" || args[4] != "--request-sha256" || args[6] != "--workspace")
        {
            Console.Error.WriteLine(Usage);
            Console.Error.WriteLine("Standalone v2 policy preflight: --run-policy-format applied-run/v2 --validation-mode Prototype|Engineering|Qualification [--evidence-profile Standard|ExtendedLocal|StrictIndependent]. Default: Standard. Local publication requires a trusted Host invocation.");
            return 2;
        }
        bool v2Preflight = false;
        for (int i = 8; i < args.Length; i += 2)
            v2Preflight |= CSharpHlsCompileService.IsV2PolicyOption(args[i], args[i + 1]);

        Dictionary<string, string> optional = new(StringComparer.Ordinal);
        for (int i = 8; i < args.Length; i += 2)
            if (!optional.TryAdd(args[i], args[i + 1]))
            {
                if (v2Preflight)
                {
                    Console.Error.WriteLine(CSharpHlsCompileService.RunPolicyV2Refusal(null,
                        CircuitWeave.Contracts.CSharpHlsPolicyRefusal.InvalidPolicyRequest).Payload);
                    return 2;
                }
                Console.Error.WriteLine(Usage);
                return 2;
            }

        if (v2Preflight)
        {
            CSharpHlsCompileResponse refusal = await CSharpHlsCompileService.CompileAsync(
                new(args[3], args[5], args[7], optional)).ConfigureAwait(false);
            Console.Error.WriteLine(refusal.Payload ?? Usage);
            return 2;
        }

        using CancellationTokenSource cancellation = new CancellationTokenSource();
        void Cancel(object? sender, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            cancellation.Cancel();
        }

        Console.CancelKeyPress += Cancel;
        byte[]? secret = null;
        try
        {
            string? challenge = Environment.GetEnvironmentVariable("CW_COMMITTED_RESPONSE_V1");
            string? deliveryKey = Environment.GetEnvironmentVariable("CW_COMMITTED_RESPONSE_V2");
            string? attemptMode = Environment.GetEnvironmentVariable("CW_PUBLICATION_ATTEMPT_V1");
            if (attemptMode is not null)
                Environment.SetEnvironmentVariable("CW_PUBLICATION_ATTEMPT_V1", null);
            if (deliveryKey is not null)
                Environment.SetEnvironmentVariable("CW_COMMITTED_RESPONSE_V2", null);
            if (challenge is not null)
                Environment.SetEnvironmentVariable("CW_COMMITTED_RESPONSE_V1", null);
            bool streamReceipt = deliveryKey == "pipe-v3";
            bool liveClaim = streamReceipt || deliveryKey == "pipe-v2";
            if (liveClaim && (!SupportsLiveClaimStreams() || attemptMode != "1" ||
                args[5].Length != 64 || !args[5].All(char.IsAsciiHexDigit)))
                return 2;
            using Stream? deliveryInput = deliveryKey is null ? null : Console.OpenStandardInput();
            if (deliveryInput is not null)
            {
                if (deliveryKey is not ("pipe-v1" or "pipe-v2" or "pipe-v3") || challenge is not { Length: 64 } ||
                    !challenge.All(char.IsAsciiHexDigitLower) || args[7] != "/output/workspace" ||
                    !OperatingSystem.IsLinux() || !Console.IsInputRedirected)
                    return 2;
                try { secret = ConsumeDeliveryKey(deliveryInput, requireEof: !liveClaim); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    Console.Error.WriteLine("Core recovery setup refused before compilation.");
                    return 2;
                }
            }
            if (!liveClaim) deliveryInput?.Dispose();
            if (liveClaim && !optional.ContainsKey("--stop-after"))
            {
                try
                {
                    if (!DeliveryEntryAbsent(PendingReceiptPath) || !DeliveryEntryAbsent(ReadyReceiptPath))
                        throw new IOException("The private receipt destination already contains an entry.");
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    Console.Error.WriteLine("Core private receipt destination refused before compilation.");
                    return 2;
                }
            }

            Guid? claimedAttempt = null;
            int claimStarted = 0;
            async Task<bool> AuthorizeClaimAsync(Guid attempt, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (attempt == Guid.Empty || Interlocked.Exchange(ref claimStarted, 1) != 0)
                    return false;
                if (!await ReadClaimDecisionAsync(deliveryInput!, challenge!, attempt, token).ConfigureAwait(false))
                    return false;
                token.ThrowIfCancellationRequested();
                claimedAttempt = attempt;
                return true;
            }

            CSharpHlsCompileResponse response = await CSharpHlsCompileService.CompileAsync(
                new(args[3], args[5], args[7], optional)
                {
                    AuthorizePublicationClaim = liveClaim ? AuthorizeClaimAsync : null,
                    UseStreamReceipt = streamReceipt
                }, cancellation.Token).ConfigureAwait(false);
            // Keep the six-field refusal for older hosts. The opt-in diagnostic
            // binds the private attempt to this delivery, never to admission.
            if (attemptMode == "1" && secret is not null && response.StandardError &&
                response.Publication == Orchestration.PublicationOutcome.CommitUnknown &&
                response.UnconfirmedAttempt is { } attempt && response.Payload is { } refusal)
            {
                var fields = JsonSerializer.Deserialize<Dictionary<string, string?>>(refusal)!;
                fields.Add("attemptId", attempt.Id.ToString("N"));
                fields.Add("predecessorManifestSha256", attempt.Predecessor);
                fields.Add("deliveryChallenge", challenge);
                response = response with { Payload = JsonSerializer.Serialize(fields) };
            }
            byte[]? frame = null;
            if (!response.StandardError && !optional.ContainsKey("--stop-after") &&
                response.Outcome == Orchestration.CompilerOutcome.CandidateOnly &&
                response.Publication == Orchestration.PublicationOutcome.Committed &&
                response.CommittedManifestSha256 is { } manifest && response.Payload is { } payload &&
                challenge is { Length: 64 } && challenge.All(char.IsAsciiHexDigitLower) &&
                args[7] == "/output/workspace" && args[5].Length == 64 && args[5].All(char.IsAsciiHexDigit) &&
                Console.OutputEncoding.CodePage == 65001 && Console.Out.NewLine == "\n")
            {
                frame = CommittedFrame(challenge, args[5], manifest, payload);
            }
            bool stored = frame is not null && secret is not null && StoreCommittedFrame(secret, frame, claimedAttempt);
            if (claimedAttempt is { } confirmedClaim &&
                response.Publication == Orchestration.PublicationOutcome.Committed && !stored)
            {
                if (streamReceipt && frame is not null && secret is not null &&
                    TryUseStreamReceipt(secret, frame, confirmedClaim))
                    return 2;

                Console.Error.WriteLine(JsonSerializer.Serialize(new
                {
                    status = "Refused", code = "CWHLS2004", delivery = "Unconfirmed",
                    attemptId = confirmedClaim.ToString("N"),
                    message = "Core confirmed publication, but could not deliver its private claim receipt."
                }));
                return 2;
            }
            try
            {
                TextWriter output = response.StandardError ? Console.Error : Console.Out;
                output.WriteLine(response.Payload ?? Usage);
                if (frame is not null) output.Flush();
            }
            catch (IOException) when (stored)
            {
                // Only an already committed, independently delivered result can
                // survive a broken stdout pipe. The host still performs admission.
            }
            if (frame is not null && deliveryKey is null) MirrorCommittedResponse(frame);
            if (response.Outcome == Orchestration.CompilerOutcome.Cancelled) return 130;
            return response.Outcome == Orchestration.CompilerOutcome.CandidateOnly &&
                response.Publication == (optional.ContainsKey("--stop-after")
                    ? Orchestration.PublicationOutcome.NotRun : Orchestration.PublicationOutcome.Committed)
                ? 0 : 2;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Cancelled" }));
            return 130;
        }
        finally
        {
            if (secret is not null) CryptographicOperations.ZeroMemory(secret);
            Console.CancelKeyPress -= Cancel;
        }
    }
}
