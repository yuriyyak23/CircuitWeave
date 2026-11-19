using CircuitWeave.Contracts;

namespace CircuitWeave.Orchestration;

/// <summary>
/// An externally provisioned, owned workspace. Creating this record never authorizes
/// a tool or establishes a proof. Accepted compilation checks all pins against the
/// independently resolved source, current lock and exact target before use.
/// </summary>
public sealed record HardwareBuildSession(
    string SessionId,
    string WorkspaceRoot,
    HwToolchainIdentity Toolchain,
    string SourceInputsDigest,
    string BindingsLockDigest,
    string HardwareTargetDigest)
{
    /// <summary>Content SHA-256 of the factory-owned, create-new session receipt; null is a legacy unowned session.</summary>
    public string? OwnedReceiptSha256 { get; init; }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(SessionId) ||
            SessionId is "." or ".." ||
            SessionId.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) ||
            string.IsNullOrWhiteSpace(WorkspaceRoot) ||
            !Path.IsPathFullyQualified(WorkspaceRoot) ||
            !Directory.Exists(WorkspaceRoot) ||
            !string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(WorkspaceRoot)),
                SessionId, StringComparison.Ordinal) ||
            !IsSha256(SourceInputsDigest) ||
            !IsSha256(BindingsLockDigest) ||
            !IsSha256(HardwareTargetDigest) ||
            Toolchain is null ||
            string.IsNullOrWhiteSpace(Toolchain.SdkVersion) ||
            string.IsNullOrWhiteSpace(Toolchain.LanguageVersion) ||
            string.IsNullOrWhiteSpace(Toolchain.HardwareLanguageProfile) ||
            string.IsNullOrWhiteSpace(Toolchain.BackendId))
            throw new InvalidOperationException("CWO0803: Session path, identity and immutable input pins are required.");

        // Never follow a symlink in any workspace ancestor, including its leaf.
        for (DirectoryInfo? item = new(Path.GetFullPath(WorkspaceRoot));
             item is not null; item = item.Parent)
        {
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("CWO0803: Workspace symlink is not trusted.");
        }
        if (OwnedReceiptSha256 is not null)
            HardwareBuildSessionFactory.Recheck(this);
    }

    internal static bool IsSha256(string? text) =>
        text is { Length: 64 } &&
        text.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}

public interface IHardwareBuildSessionFactory
{
    HardwareBuildSession Create(string workspaceRoot, HwToolchainIdentity toolchain,
        string sourceInputsDigest, string bindingsLockDigest, string targetDigest);
}
