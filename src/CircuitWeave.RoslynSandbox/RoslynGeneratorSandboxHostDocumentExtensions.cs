namespace CircuitWeave.RoslynSandbox;

/// <summary>Routes externally pinned request documents into a configured fixed-purpose sandbox host.</summary>
public static class RoslynGeneratorSandboxHostDocumentExtensions
{
    /// <summary>Decodes and verifies the canonical request envelope before invoking the host.</summary>
    public static Task<RoslynGeneratorSandboxResult> ExecuteDocumentAsync(
        this IRoslynGeneratorSandboxHost host, ReadOnlyMemory<byte> document,
        string expectedDocumentSha256, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(host);
        RoslynGeneratorSandboxRequest request = RoslynGeneratorSandboxRequestJsonV1.Read(
            document.Span, expectedDocumentSha256);
        return host.ExecuteAsync(request, cancellationToken);
    }
}
