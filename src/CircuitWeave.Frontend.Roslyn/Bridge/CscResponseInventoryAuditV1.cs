using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>Compare a pinned response with a pinned inventory and separately pinned original-path mapping.
/// No analyzer is loaded and no compiler execution, input completeness or ownership is attested.</summary>
public static class CscResponseInventoryAuditV1
{
    public sealed record Origin(int Ordinal, string OriginalPath);
    public sealed record Mapping(string Schema, string BaseDirectory, Origin[] Entries,
        string? GeneratedOutputDirectory = null);
    public sealed record Result(string Status, int Arguments, int Sources, int References, int Analyzers,
        int AnalyzerConfigs, int Additional, int Embedded, string ResponseSemantics, string Execution,
        string InputCompleteness, string Ownership, string OutputPaths);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy=JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters=true, UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow };
    private static readonly HashSet<string> Switches = new(StringComparer.OrdinalIgnoreCase)
    {"unsafe-","checked-","nowarn","fullpaths","nostdlib+","errorreport","warn","define","highentropyva+",
     "nullable","reference","features","debug-","debug","filealign","generatedfilesout","optimize+","out",
     "refout","target","warnaserror-","warnaserror+","utf8output","deterministic+","langversion","embed",
     "analyzerconfig","analyzer","additionalfile"};

    public static Result Audit(string workspace, string manifestPath, string manifestSha, byte[] mappingBytes,
        string mappingSha, string roslynSha, string roslynCSharpSha)
    {
        if (!OperatingSystem.IsWindows()) throw new InvalidDataException("Windows response path semantics required.");
        if (mappingBytes is null || mappingBytes.Length is < 1 or > 8*1024*1024 || Hash(mappingBytes)!=mappingSha ||
            Hash(File.ReadAllBytes(typeof(CommandLineParser).Assembly.Location))!=roslynSha ||
            Hash(File.ReadAllBytes(typeof(CSharpCommandLineParser).Assembly.Location))!=roslynCSharpSha)
            throw new InvalidDataException("Mapping or Roslyn assembly pin mismatch.");
        using (JsonDocument d =JsonDocument.Parse(mappingBytes)) CheckDuplicates(d.RootElement);
        Mapping map =JsonSerializer.Deserialize<Mapping>(mappingBytes,Json) ?? throw new InvalidDataException("Missing origin map.");
        if (map.Schema!="circuitweave.csc-origin-map/v1" || map.Entries is null ||
            !Path.IsPathFullyQualified(map.BaseDirectory) || Path.GetFullPath(map.BaseDirectory)!=map.BaseDirectory)
            throw new InvalidDataException("Invalid origin map.");
        CscExecutionInventoryV1.Result verified =CscExecutionInventoryV1.Audit(workspace,manifestPath,manifestSha);
        byte[] manifestBytes =ReadBounded(manifestPath,8*1024*1024);
        if(Hash(manifestBytes)!=manifestSha) throw new InvalidDataException("Manifest changed.");
        using(JsonDocument d =JsonDocument.Parse(manifestBytes)) CheckDuplicates(d.RootElement);
        CscExecutionInventoryV1.Inventory manifest =JsonSerializer.Deserialize<CscExecutionInventoryV1.Inventory>(manifestBytes,Json) ?? throw new InvalidDataException("Missing manifest.");
        if(map.Entries.Length!=manifest.Entries.Length || map.Entries.Where((x,i)=>x is null || x.Ordinal!=i ||
            string.IsNullOrEmpty(x.OriginalPath) || !Path.IsPathFullyQualified(x.OriginalPath)).Any())
            throw new InvalidDataException("Missing, unordered or non-absolute origin paths.");
        CscExecutionInventoryV1.Entry response =manifest.Entries.Single(x=>x.Role=="response");
        byte[] raw=ReadBounded(Path.Combine(workspace,response.Path.Replace('/',Path.DirectorySeparatorChar)),8*1024*1024);
        if(raw.LongLength!=response.Bytes || Hash(raw)!=response.Sha256 || raw.Length>8*1024*1024)
            throw new InvalidDataException("Response changed.");
        string text=new UTF8Encoding(false,true).GetString(raw);
        if(text.StartsWith('\ufeff')) text=text[1..];
        string[] argv=CommandLineParser.SplitCommandLineIntoArguments(text,true).ToArray();
        if(argv.Length is < 1 or > 20000 || argv.Any(x=>x.Length is < 1 or > 32768 || x[0]=='@'))
            throw new InvalidDataException("Invalid or nested response argument.");
        foreach(string arg in argv.Where(x=>x[0] is '/' or '-'))
        {
            int end=arg.IndexOf(':'); string key=arg[1..(end<0?arg.Length:end)];
            if(!Switches.Contains(key)) throw new InvalidDataException("Unapproved Csc switch: "+key);
        }
        CSharpCommandLineArguments p =CSharpCommandLineParser.Default.Parse(argv,map.BaseDirectory,null,null);
        if(p.Errors.Any(d=>d.Severity==DiagnosticSeverity.Error)) throw new InvalidDataException("Roslyn rejected response arguments: " + string.Join(", ",p.Errors.Where(d=>d.Severity==DiagnosticSeverity.Error).Select(d=>d.Id)));
        void Match(string role,IEnumerable<string> observed)
        {
            IEnumerable<string> expected =manifest.Entries.Where(x=>x.Role==role).Select(x=>Path.GetFullPath(map.Entries[x.Ordinal].OriginalPath));
            if(!observed.Select(x=>Path.GetFullPath(Path.IsPathFullyQualified(x)?x:Path.Combine(map.BaseDirectory,x)))
                // Windows directories can opt into case-sensitive names.  A
                // case-folded comparison could conflate distinct source files;
                // absent a pinned filesystem identity, require exact spelling.
                .SequenceEqual(expected,StringComparer.Ordinal))
                throw new InvalidDataException("Response and inventory differ in "+role+" order or path.");
        }
        Match("source",p.SourceFiles.Select(x=>x.Path)); Match("reference",p.MetadataReferences.Select(x=>x.Reference));
        Match("analyzer",p.AnalyzerReferences.Select(x=>x.FilePath)); Match("analyzer-config",p.AnalyzerConfigPaths);
        Match("additional",p.AdditionalFiles.Select(x=>x.Path)); Match("embedded",p.EmbeddedFiles.Select(x=>x.Path));

        // The inventory gives PE/PDB output roles an origin path. Compare those
        // role paths to Roslyn's parsed output locations. This checks path claims
        // only; it does not tie emitted bytes to the response or attest execution.
        string Normalize(string path) => Path.GetFullPath(Path.IsPathFullyQualified(path)
            ? path : Path.Combine(map.BaseDirectory, path));
        string ExpectedOutput(string role) => Normalize(map.Entries[
            manifest.Entries.Single(x => x.Role == role).Ordinal].OriginalPath);
        string parsedPe = Normalize(Path.Combine(p.OutputDirectory, p.OutputFileName));
        string parsedPdb = Normalize(string.IsNullOrEmpty(p.PdbPath)
            ? Path.ChangeExtension(parsedPe, ".pdb")
            : p.PdbPath);
        if (!string.Equals(parsedPe, ExpectedOutput("pe-output"), StringComparison.Ordinal) ||
            !string.Equals(parsedPdb, ExpectedOutput("pdb-output"), StringComparison.Ordinal))
            throw new InvalidDataException("Response PE/PDB output paths differ from inventory roles.");

        EntryPath[] generated = manifest.Entries.Where(x => x.Role == "generated-output")
            .Select(x => new EntryPath(Normalize(map.Entries[x.Ordinal].OriginalPath))).ToArray();
        bool generatedDirectoryMatched = false;
        if (generated.Length != 0)
        {
            if (string.IsNullOrWhiteSpace(p.GeneratedFilesOutputDirectory) ||
                string.IsNullOrWhiteSpace(map.GeneratedOutputDirectory))
                throw new InvalidDataException("Generated-output inventory exists but response has no generator output directory.");
            string parsedGeneratedDirectory = Normalize(p.GeneratedFilesOutputDirectory);
            string expectedGeneratedDirectory = Normalize(map.GeneratedOutputDirectory);
            string generatedPrefix = Path.TrimEndingDirectorySeparator(expectedGeneratedDirectory) + Path.DirectorySeparatorChar;
            if (!string.Equals(expectedGeneratedDirectory, parsedGeneratedDirectory, StringComparison.Ordinal) ||
                generated.Any(path => !path.Value.StartsWith(generatedPrefix, StringComparison.Ordinal)))
                throw new InvalidDataException("Response generated-output directory differs from inventory paths.");
            generatedDirectoryMatched = true;
        }

        string refOutputStatus;
        if (string.IsNullOrWhiteSpace(p.OutputRefFilePath))
        {
            if (manifest.Entries.Any(x => x.Role == "ref-output"))
                throw new InvalidDataException("Reference-output inventory exists but response has no /refout.");
            refOutputStatus = "NoRefOutputRequested";
        }
        else
        {
            CscExecutionInventoryV1.Entry? refOutput = manifest.Entries.SingleOrDefault(x => x.Role == "ref-output");
            if (refOutput is null)
            {
                refOutputStatus = "RefOutputNotCompared";
            }
            else if (!string.Equals(Normalize(p.OutputRefFilePath), ExpectedOutput("ref-output"), StringComparison.Ordinal))
            {
                throw new InvalidDataException("Response reference-output path differs from inventory role.");
            }
            else
            {
                // The inventory preflight independently hashes these staged bytes;
                // this associates that pinned file with the parsed /refout path.
                refOutputStatus = "RefOutputPathAndBytesPinned";
            }
        }
        string outputPathStatus = "PePdbPathsMatched;" +
            (generatedDirectoryMatched ? "GeneratedDirectoryMatched" : "GeneratedDirectoryNotCompared") + ";" +
            refOutputStatus +
            ";GeneratedFileSetNotCompared";
        _=CscExecutionInventoryV1.Audit(workspace,manifestPath,manifestSha);
        return new Result("CandidateOnly",argv.Length,p.SourceFiles.Length,p.MetadataReferences.Length,p.AnalyzerReferences.Length,
            p.AnalyzerConfigPaths.Length,p.AdditionalFiles.Length,p.EmbeddedFiles.Length,"PathsAndRoleGroupOrderMatched",
            "NotEstablished","NotEstablished","NotEstablished",outputPathStatus);
    }
    private sealed record EntryPath(string Value);

    private static string Hash(byte[] b)=>Convert.ToHexStringLower(SHA256.HashData(b));
    private static byte[] ReadBounded(string path,int limit)
    {
        CscExecutionInventoryV1.SafeAbsolute(path, directory:false);
        using FileStream stream =CscExecutionInventoryV1.OpenRegular(path);
        if(stream.Length is < 1 || stream.Length>limit) throw new InvalidDataException("Byte budget exceeded.");
        byte[] bytes=new byte[(int)stream.Length]; stream.ReadExactly(bytes);
        if(stream.ReadByte()!=-1) throw new InvalidDataException("Input changed during read.");
        return bytes;
    }
    private static void CheckDuplicates(JsonElement e)
    { if(e.ValueKind==JsonValueKind.Object) { HashSet<string> names =new HashSet<string>(StringComparer.Ordinal); foreach(JsonProperty p in e.EnumerateObject()) {if(!names.Add(p.Name)) throw new InvalidDataException("Duplicate JSON field."); CheckDuplicates(p.Value);}}
      else if(e.ValueKind==JsonValueKind.Array) foreach(JsonElement v in e.EnumerateArray()) CheckDuplicates(v); }
}
