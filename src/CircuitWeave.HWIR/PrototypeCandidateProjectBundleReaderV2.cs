using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.HWIR;

public sealed record PrototypeCandidateProjectBundleExpectedPinsV2(
    string RunId, string RequestSha256, string CscCaptureSha256, string CandidateHandoffSha256,
    string ProducerId, string ProducerSha256, string SelectedSourcePath, string SelectedSourceSha256,
    string DeclaringType, string MethodSignature, string SelectedSymbolSha256,
    string RtlTopModule, string RtlPath, string RtlSha256, string EmitterReceiptSha256, string ProfileSha256);

public sealed record PrototypeCandidateProjectBundleRtlFileV2(string Path, string Format, string TopModule,
    int ByteLength, string Sha256, byte[] Bytes);

/// <summary>Read-only Prototype-only V2 result. It cannot represent a strict validated design.</summary>
public sealed record PrototypeCandidateProjectBundleCandidateOnlyV2(
    string RunId, string RequestSha256, string CscCaptureSha256, string CandidateHandoffSha256,
    string ProducerId, string ProducerSha256, IReadOnlyList<PrototypeCandidateProjectBundleSourceFileV1> Sources,
    HwPrototypeValidatedDesign Candidate, string RawHwirSha256, string CanonicalHwirSha256,
    string CandidateDesignDigest, PrototypeCandidateProjectBundleRtlFileV2 Rtl,
    string EmitterReceiptSha256, string ProfileSha256, string SourceRevision, string SourceToRtl);

/// <summary>Proposed, read-only verifier. It checks pinned artifact bytes and identities, not emitter trust or lineage.</summary>
public static class PrototypeCandidateProjectBundleReaderV2
{
    public const string Schema = "circuitweave.hwir-prototype-project-bundle/v2";
    private const int MaxBundle = 32 * 1024 * 1024, MaxRtl = 8 * 1024 * 1024;
    public static PrototypeCandidateProjectBundleCandidateOnlyV2 Read(ReadOnlySpan<byte> bytes,
        PrototypeCandidateProjectBundleExpectedPinsV2 pins)
    {
        ArgumentNullException.ThrowIfNull(pins);
        if (bytes.Length is 0 or > MaxBundle) throw Refuse("Bundle size outside bounds.");
        Digest(pins.RequestSha256); Digest(pins.CscCaptureSha256); Digest(pins.CandidateHandoffSha256);
        Digest(pins.ProducerSha256); Digest(pins.SelectedSourceSha256); Digest(pins.SelectedSymbolSha256);
        Digest(pins.RtlSha256); Digest(pins.EmitterReceiptSha256); Digest(pins.ProfileSha256);
        Safe(pins.SelectedSourcePath); Safe(pins.RtlPath);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 12 });
            JsonElement root = doc.RootElement;
            Obj(root, "schema", "qualification", "requestedMode", "effectiveMode", "run", "sourceRevision", "sourceInventory", "selectedDeclaration", "designSet", "rtl", "sourceToRtl");
            if (S(root,"schema") != Schema || S(root,"qualification") != "CandidateOnly" || S(root,"requestedMode") != "Prototype" || S(root,"effectiveMode") != "Prototype") throw Refuse("Unsupported schema, qualification, or mode.");
            JsonElement run = P(root,"run"); Obj(run,"runId","requestSha256","cscCaptureSha256","candidateHandoffSha256","producerId","producerSha256");
            string runId=S(run,"runId"), request=H(run,"requestSha256"), csc=H(run,"cscCaptureSha256"), handoff=H(run,"candidateHandoffSha256"), producer=S(run,"producerId"), producerSha=H(run,"producerSha256");
            if (runId!=pins.RunId || request!=pins.RequestSha256 || csc!=pins.CscCaptureSha256 || handoff!=pins.CandidateHandoffSha256 || producer!=pins.ProducerId || producerSha!=pins.ProducerSha256) throw Refuse("Run pins mismatch.");
            if (S(root,"sourceRevision")!="NotEstablished" || S(root,"sourceToRtl")!="Unmapped") throw Refuse("Prototype source revision or lineage promotion refused.");
            IReadOnlyList<PrototypeCandidateProjectBundleSourceFileV1> sources =ReadSources(P(root,"sourceInventory"));
            JsonElement decl=P(root,"selectedDeclaration"); Obj(decl,"sourcePath","sourceSha256","declaringType","methodSignature","symbolSha256","rootModule");
            string sourcePath=S(decl,"sourcePath"), sourceSha=H(decl,"sourceSha256"); Safe(sourcePath);
            if (sourcePath!=pins.SelectedSourcePath || sourceSha!=pins.SelectedSourceSha256 || S(decl,"declaringType")!=pins.DeclaringType || S(decl,"methodSignature")!=pins.MethodSignature || H(decl,"symbolSha256")!=pins.SelectedSymbolSha256) throw Refuse("Owned declaration pins mismatch.");
            if (sources.Count(x=>x.Path==sourcePath && x.Sha256==sourceSha)!=1) throw Refuse("Selected source not uniquely byte-pinned.");
            JsonElement design=P(root,"designSet"); Obj(design,"topModule","innerHwirBase64","rawHwirSha256","canonicalHwirSha256","candidateDesignDigest","candidatePayloadBase64");
            string top=S(design,"topModule"), raw=H(design,"rawHwirSha256"), canonical=H(design,"canonicalHwirSha256"), candidateDigest=H(design,"candidateDesignDigest");
            byte[] inner=B64(design,"innerHwirBase64",8*1024*1024); if (Sha(inner)!=raw) throw Refuse("Raw HWIR digest mismatch.");
            (PrototypeCandidatePayloadV1 Artifact, HwPrototypeValidatedDesign Candidate) decoded =PrototypeCandidatePayloadV1Codec.Deserialize(B64(design,"candidatePayloadBase64",12*1024*1024));
            byte[] payloadInner=Convert.FromBase64String(decoded.Artifact.PayloadBase64);
            if (!inner.AsSpan().SequenceEqual(payloadInner) || decoded.Artifact.PayloadSha256!=raw || decoded.Artifact.CandidateDesignDigest!=candidateDigest || decoded.Candidate.CandidateDesignDigest!=candidateDigest || decoded.Candidate.Design.TopModule!=top || S(decl,"rootModule")!=top) throw Refuse("Candidate payload, raw bytes, top, or validator digest mismatch.");
            if (new CanonicalHwirSerializer().ComputeSha256(decoded.Candidate.Design)!=canonical || canonical==raw || canonical==candidateDigest || raw==candidateDigest) throw Refuse("HWIR digest domains mismatch.");
            JsonElement rtl=P(root,"rtl"); Obj(rtl,"status","topModule","emitterReceiptSha256","profileSha256","files");
            if(S(rtl,"status")!="CandidateOnly" || S(rtl,"topModule")!=top || top!=pins.RtlTopModule || H(rtl,"emitterReceiptSha256")!=pins.EmitterReceiptSha256 || H(rtl,"profileSha256")!=pins.ProfileSha256) throw Refuse("RTL status/top/receipt/profile pin mismatch.");
            JsonElement files=P(rtl,"files"); if(files.ValueKind!=JsonValueKind.Array || files.GetArrayLength()!=1) throw Refuse("Exactly one RTL file required.");
            JsonElement f=files[0]; Obj(f,"path","format","topModule","byteLength","sha256","contentBase64");
            string path=S(f,"path"), format=S(f,"format"), rtlTop=S(f,"topModule"), rtlSha=H(f,"sha256"); Safe(path);
            int length=I(f,"byteLength"); byte[] rtlBytes=B64(f,"contentBase64",MaxRtl);
            if(path!=pins.RtlPath || format!="systemverilog" || rtlTop!=top || rtlSha!=pins.RtlSha256 || length!=rtlBytes.Length || Sha(rtlBytes)!=rtlSha) throw Refuse("RTL file identity, bytes, size, or external pin mismatch.");
            return new(runId,request,csc,handoff,producer,producerSha,sources,decoded.Candidate,raw,canonical,candidateDigest,new(path,format,rtlTop,length,rtlSha,rtlBytes),pins.EmitterReceiptSha256,pins.ProfileSha256,"NotEstablished","Unmapped");
        }
        catch(HwCanonicalException){throw;}
        catch(Exception e) when(e is JsonException or FormatException or ArgumentException or InvalidOperationException or OverflowException){throw Refuse("Malformed V2 bundle: "+e.Message);}
    }
    private static IReadOnlyList<PrototypeCandidateProjectBundleSourceFileV1> ReadSources(JsonElement inventory)
    {
        Obj(inventory,"files"); JsonElement files=P(inventory,"files");
        if(files.ValueKind!=JsonValueKind.Array||files.GetArrayLength() is <1 or >256)throw Refuse("Source inventory count outside bounds.");
        List<PrototypeCandidateProjectBundleSourceFileV1> result =new List<PrototypeCandidateProjectBundleSourceFileV1>(); HashSet<string> paths =new HashSet<string>(StringComparer.Ordinal);int total=0;
        foreach(JsonElement f in files.EnumerateArray())
        {
            Obj(f,"path","byteLength","sha256","contentBase64");string path=S(f,"path");Safe(path);if(!paths.Add(path))throw Refuse("Duplicate source path.");
            int length=I(f,"byteLength");if(length is <1 or >4*1024*1024)throw Refuse("Source file size outside bounds.");byte[] b=B64(f,"contentBase64",4*1024*1024);string sha=H(f,"sha256");
            if(b.Length!=length||Sha(b)!=sha)throw Refuse("Source file byte/hash mismatch.");total=checked(total+b.Length);if(total>16*1024*1024)throw Refuse("Source inventory too large.");result.Add(new(path,length,sha,b));
        }
        return result;
    }    private static void Obj(JsonElement e,params string[] names){if(e.ValueKind!=JsonValueKind.Object)throw Refuse("Expected object."); string[] a =e.EnumerateObject().Select(x=>x.Name).ToArray();if(a.Distinct(StringComparer.Ordinal).Count()!=a.Length||!a.ToHashSet(StringComparer.Ordinal).SetEquals(names))throw Refuse("Unknown, duplicate, or missing field.");}
    private static JsonElement P(JsonElement e,string n)=>e.TryGetProperty(n,out JsonElement v)?v:throw Refuse("Missing "+n+".");
    private static string S(JsonElement e,string n)=>P(e,n).ValueKind==JsonValueKind.String && P(e,n).GetString() is {Length:>0} s?s:throw Refuse("Invalid string "+n+".");
    private static int I(JsonElement e,string n)=>P(e,n).TryGetInt32(out int v)?v:throw Refuse("Invalid integer "+n+".");
    private static string H(JsonElement e,string n){ string x =S(e,n);Digest(x);return x;}
    private static void Digest(string x){if(x is null||x.Length!=64||x.Any(c=>!(c is >= '0' and <= '9' or >= 'a' and <= 'f')))throw Refuse("Invalid SHA-256.");}
    private static byte[] B64(JsonElement e,string n,int max){string x=S(e,n);if(x.Length>((max+2L)/3)*4)throw Refuse("Encoded data over limit.");byte[] b=Convert.FromBase64String(x);if(b.Length>max||Convert.ToBase64String(b)!=x)throw Refuse("Noncanonical or oversized base64.");return b;}
    private static string Sha(ReadOnlySpan<byte>b)=>Convert.ToHexStringLower(SHA256.HashData(b));
    private static void Safe(string p){if(p.Length is 0 or >1024||p.StartsWith('/')||p.Contains('\\')||p.Contains(':')||p.Any(char.IsControl)||p.Split('/').Any(x=>x.Length==0||x is "." or ".."))throw Refuse("Unsafe relative path.");}
    private static HwCanonicalException Refuse(string m)=>new("HWI0425",m);
}


