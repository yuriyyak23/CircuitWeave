using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.RoslynSandbox;

/// <summary>Canonical hashes for immutable Roslyn components shared by request construction and host validation.</summary>
public static class RoslynSandboxComponentPins
{
    private static readonly string[] RoslynAssemblyNames =
        ["Microsoft.CodeAnalysis.CSharp.dll", "Microsoft.CodeAnalysis.dll"];

    /// <summary>Hashes both Roslyn compiler assemblies using the sandbox driver's named-file encoding.</summary>
    public static string ComputeRoslynAssembliesSha256(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        string canonicalRoot = Path.GetFullPath(root);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string name in RoslynAssemblyNames.Order(StringComparer.Ordinal))
        {
            string path = Path.Combine(canonicalRoot, name);
            FileInfo info = new(path);
            if (!info.Exists || info.LinkTarget is not null)
                throw new InvalidDataException("Pinned Roslyn compiler assembly is absent or linked: " + name);
            byte[] bytes = File.ReadAllBytes(path);
            AppendEntry(hash, name, bytes);
        }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static void AppendEntry(IncrementalHash hash, string name, ReadOnlySpan<byte> bytes)
    {
        byte[] nameBytes = Encoding.UTF8.GetBytes(name);
        Span<byte> size = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(size, nameBytes.Length);
        hash.AppendData(size);
        hash.AppendData(nameBytes);
        BinaryPrimitives.WriteInt64LittleEndian(size, bytes.Length);
        hash.AppendData(size);
        hash.AppendData(bytes);
        hash.AppendData(SHA256.HashData(bytes));
    }
}
