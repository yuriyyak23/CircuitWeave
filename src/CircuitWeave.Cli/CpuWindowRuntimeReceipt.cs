using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

/// <summary>Cold validation of an independently pinned Host receipt and context.</summary>
internal static class CpuWindowRuntimeReceipt
{
    internal const int MaximumBytes = 16 * 1024;

    private sealed record Side(Guid Invocation, string RtlSha256);
    private sealed record Receipt(string Schema, string Scope, Guid AttemptId, string OwnerId, string CustodyId,
        Guid LeaseId, DateTimeOffset DeadlineUtc, string ManifestSha256, string RequestSha256, string SnapshotSha256,
        string RuntimeStateSha256, string StepTraceSha256, string RtlCaptureSha256, string? RetentionReportSha256,
        Side Dedicated, Side Shared);
    private sealed record Context(string Schema, string Scope, Guid AttemptId, string OwnerId, string CustodyId,
        Guid LeaseId, DateTimeOffset DeadlineUtc, string ReceiptSha256);

    private sealed class UtcDeadlineConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String || reader.GetString() is not { } text ||
                !(text.EndsWith("Z", StringComparison.Ordinal) || text.EndsWith("+00:00", StringComparison.Ordinal)) ||
                !reader.TryGetDateTimeOffset(out var value) || value.Offset != TimeSpan.Zero)
                throw new JsonException("Expected an explicit ISO 8601 UTC deadline.");
            return value;
        }

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToUniversalTime());
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        MaxDepth = 16,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Converters = { new UtcDeadlineConverter() }
    };

    internal static DateTimeOffset Verify(byte[] receiptBytes, string receiptSha256, byte[] contextBytes,
        string contextSha256, CpuWindowCheckpointHandle checkpoint, string stateSha256, string traceSha256,
        string captureSha256, string? retainedReportSha256, DateTimeOffset now)
    {
        static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        static bool Identity(string? value) => value is { Length: >= 1 and <= 256 } &&
            value == value.Trim() && !value.Any(char.IsControl);
        static void Require(bool accepted, string code, string reason)
        {
            if (!accepted) throw new VerificationRefusal("FG-CPU-WINDOW-RUNTIME-RECEIPT-" + code, reason);
        }
        static bool Pinned(byte[]? bytes, string pin) => bytes is { Length: > 0 and <= MaximumBytes } &&
            Digest(pin) && Convert.ToHexStringLower(SHA256.HashData(bytes)) == pin;

        Require(Pinned(receiptBytes, receiptSha256) && Pinned(contextBytes, contextSha256),
            "PIN", "Receipt or independent context bytes differ from their pins.");
        Receipt receipt;
        Context context;
        try
        {
            receipt = JsonSerializer.Deserialize<Receipt>(receiptBytes, Options) ??
                throw new JsonException("Missing receipt.");
            context = JsonSerializer.Deserialize<Context>(contextBytes, Options) ??
                throw new JsonException("Missing context.");
        }
        catch (JsonException ex)
        {
            throw new VerificationRefusal("FG-CPU-WINDOW-RUNTIME-RECEIPT-FORMAT", "Invalid receipt or context: " + ex.Message);
        }
        Require(receipt.Schema == "cw.cpu-window-runtime-receipt/v1" &&
            context.Schema == "cw.cpu-window-runtime-context/v1" && receipt.Scope == "whole-cpu-window-runtime" &&
            context.Scope == receipt.Scope && receipt.AttemptId != Guid.Empty && context.AttemptId == receipt.AttemptId &&
            Identity(receipt.OwnerId) && Identity(receipt.CustodyId) && receipt.LeaseId != Guid.Empty &&
            context.OwnerId == receipt.OwnerId && context.CustodyId == receipt.CustodyId && context.LeaseId == receipt.LeaseId &&
            context.ReceiptSha256 == receiptSha256 && receipt.DeadlineUtc.Offset == TimeSpan.Zero &&
            context.DeadlineUtc.Offset == TimeSpan.Zero && context.DeadlineUtc == receipt.DeadlineUtc,
            "CONTEXT", "Receipt scope, ownership or independently pinned context differs.");
        Require(receipt.DeadlineUtc > now, "EXPIRED", "Runtime receipt deadline has passed.");
        Require(checkpoint is { Pins: not null } && checkpoint.Pins is { Dedicated: not null, Shared: not null } &&
            receipt.Dedicated is not null && receipt.Shared is not null, "ARTIFACT", "Missing checkpoint or side pins.");
        var pins = checkpoint.Pins;
        Require(pins.AttemptId != Guid.Empty && pins.Dedicated.Invocation != Guid.Empty && pins.Shared.Invocation != Guid.Empty &&
            pins.Dedicated.Invocation != pins.Shared.Invocation && Digest(checkpoint.ManifestSha256) &&
            Digest(pins.RequestSha256) && Digest(pins.SnapshotSha256) && Digest(pins.BindingSha256) &&
            Digest(pins.ExpectationSha256) && Digest(pins.InitialImageSha256) &&
            Digest(pins.Dedicated.HwirSha256) && Digest(pins.Shared.HwirSha256) &&
            Digest(pins.Dedicated.RtlSha256) && Digest(pins.Shared.RtlSha256) &&
            Digest(stateSha256) && Digest(traceSha256) && Digest(captureSha256) &&
            (retainedReportSha256 is null || Digest(retainedReportSha256)) &&
            receipt.AttemptId == pins.AttemptId && receipt.ManifestSha256 == checkpoint.ManifestSha256 &&
            receipt.RequestSha256 == pins.RequestSha256 && receipt.SnapshotSha256 == pins.SnapshotSha256 &&
            receipt.RuntimeStateSha256 == stateSha256 && receipt.StepTraceSha256 == traceSha256 &&
            receipt.RtlCaptureSha256 == captureSha256 && receipt.RetentionReportSha256 == retainedReportSha256 &&
            receipt.Dedicated.Invocation == pins.Dedicated.Invocation && receipt.Dedicated.RtlSha256 == pins.Dedicated.RtlSha256 &&
            receipt.Shared.Invocation == pins.Shared.Invocation && receipt.Shared.RtlSha256 == pins.Shared.RtlSha256,
            "ARTIFACT", "Receipt differs from the reopened checkpoint or independently pinned runtime artifacts.");
        return receipt.DeadlineUtc;
    }
}
