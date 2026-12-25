using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Cli;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

internal static class LocalSourceTextChecks
{
    public static void Run()
    {
        var type = typeof(CSharpHlsProjectCaptureV1).Assembly.GetType("CircuitWeave.Cli.CSharpHlsLocalRequestFactory", true)!;
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var rowType = type.GetNestedType("FileRow", BindingFlags.NonPublic)!;
        var sourceText = type.GetMethod("SourceText", flags)!;
        foreach (var algorithm in new[] { SourceHashAlgorithm.Sha1, SourceHashAlgorithm.Sha256 })
        foreach (bool bom in new[] { false, true })
        {
            byte[] content = Encoding.UTF8.GetBytes("class C { string S = \"é\"; }");
            byte[] bytes = bom ? [.. Encoding.UTF8.GetPreamble(), .. content] : content;
            object row = Activator.CreateInstance(rowType, "C.cs", (long)bytes.Length,
                Convert.ToHexStringLower(SHA256.HashData(bytes)), Convert.ToBase64String(bytes))!;
            var parsed = CSharpCommandLineParser.Default.Parse(
                ["/checksumalgorithm:" + algorithm.ToString().ToLowerInvariant(), "C.cs"], Environment.CurrentDirectory, null, null);
            var text = (SourceText)sourceText.Invoke(null, [row, parsed])!;
            byte[] expected = algorithm == SourceHashAlgorithm.Sha1 ? SHA1.HashData(bytes) : SHA256.HashData(bytes);
            if (text.ToString() != Encoding.UTF8.GetString(content) || text.ChecksumAlgorithm != algorithm ||
                !text.GetChecksum().SequenceEqual(expected))
                throw new InvalidOperationException("Local source text lost UTF-8 bytes or checksum.");
        }
    }
}
