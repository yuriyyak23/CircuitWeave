using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.HWIR;
static void Check(bool x,string m){if(!x)throw new Exception(m);}
static string Sha(byte[] b)=>Convert.ToHexStringLower(SHA256.HashData(b));
static void Refuse(byte[] b,PrototypeCandidateProjectBundleExpectedPinsV2 p,string label){try{PrototypeCandidateProjectBundleReaderV2.Read(b,p);}catch(HwCanonicalException){return;}throw new Exception("accepted "+label);}
var baseDir=Path.Combine(AppContext.BaseDirectory,"Fixtures");byte[] fixture=File.ReadAllBytes(Path.Combine(baseDir,"synthetic-candidate-rtl.json"));
using var pd=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(baseDir,"expected-pins.json")));var x=pd.RootElement;
string G(string n)=>x.GetProperty(n).GetString()!;
var pins=new PrototypeCandidateProjectBundleExpectedPinsV2(G("runId"),G("requestSha256"),G("cscCaptureSha256"),G("candidateHandoffSha256"),G("producerId"),G("producerSha256"),G("selectedSourcePath"),G("selectedSourceSha256"),G("declaringType"),G("methodSignature"),G("selectedSymbolSha256"),G("rtlTopModule"),G("rtlPath"),G("rtlSha256"),G("emitterReceiptSha256"),G("profileSha256"));
byte[] legacyBytes=File.ReadAllBytes(Path.Combine(baseDir,"legacy-v1.json"));
JsonObject reconstructed=JsonNode.Parse(legacyBytes)!.AsObject(); reconstructed["schema"]=PrototypeCandidateProjectBundleReaderV2.Schema;
byte[] syntheticRtl=System.Text.Encoding.UTF8.GetBytes("// SYNTHETIC TEST-ONLY RTL; not an emitted or qualified artifact.\nmodule get_low(input logic [15:0] value, output logic [7:0] result); assign result = value[7:0]; endmodule\n");
reconstructed["rtl"]=new JsonObject { ["status"]="CandidateOnly", ["topModule"]="get_low", ["emitterReceiptSha256"]=G("emitterReceiptSha256"), ["profileSha256"]=G("profileSha256"), ["files"]=new JsonArray(new JsonObject { ["path"]=G("rtlPath"), ["format"]="systemverilog", ["topModule"]="get_low", ["byteLength"]=syntheticRtl.Length, ["sha256"]=Sha(syntheticRtl), ["contentBase64"]=Convert.ToBase64String(syntheticRtl) }) };
byte[] reconstructedBytes=JsonSerializer.SerializeToUtf8Bytes(reconstructed); reconstructedBytes=[..reconstructedBytes,(byte)13,(byte)10];
Check(fixture.AsSpan().SequenceEqual(reconstructedBytes),"fixture bytes reconstruct exactly from v1 fixture plus declared synthetic RTL and v2 fields");Check(x.GetProperty("fixtureStatus").GetString()!.Contains("not production evidence"),"fixture provenance label");
var result=PrototypeCandidateProjectBundleReaderV2.Read(fixture,pins);Check(result.Candidate.Status=="CandidateOnly"&&result.Candidate.Design.TopModule=="get_low"&&result.Rtl.Bytes.Length==result.Rtl.ByteLength&&Sha(result.Rtl.Bytes)==pins.RtlSha256,"positive candidate plus pinned RTL bytes");
void Mutate(string label,Action<JsonNode> edit){var n=JsonNode.Parse(fixture)!;edit(n);Refuse(JsonSerializer.SerializeToUtf8Bytes(n),pins,label);}
Mutate("RTL bytes",n=>n["rtl"]!["files"]![0]!["contentBase64"]=Convert.ToBase64String(new byte[]{1}));
Mutate("source bytes",n=>n["sourceInventory"]!["files"]![0]!["contentBase64"]=Convert.ToBase64String(new byte[]{1}));
Mutate("canonical hash",n=>n["designSet"]!["canonicalHwirSha256"]=new string('0',64));
Mutate("validator digest",n=>n["designSet"]!["candidateDesignDigest"]=new string('0',64));
Mutate("RTL top",n=>n["rtl"]!["topModule"]="other");
Mutate("RTL path",n=>n["rtl"]!["files"]![0]!["path"]="../bad.sv");
Mutate("profile pin",n=>n["rtl"]!["profileSha256"]=new string('0',64));
Mutate("receipt pin",n=>n["rtl"]!["emitterReceiptSha256"]=new string('0',64));
Mutate("missing file",n=>n["rtl"]!["files"]!.AsArray().Clear());
Mutate("extra file",n=>n["rtl"]!["files"]!.AsArray().Add(JsonNode.Parse(n["rtl"]!["files"]![0]!.ToJsonString())));
Mutate("mode promotion",n=>n["effectiveMode"]="Engineering");
Mutate("status promotion",n=>n["qualification"]="Qualified");
Mutate("RTL status promotion",n=>n["rtl"]!["status"]="Admitted");
Mutate("unknown schema",n=>n["schema"]="circuitweave.hwir-prototype-project-bundle/v9");
Mutate("unknown field",n=>n["extra"]=true);
Refuse(fixture,pins with{RtlPath="rtl/other.sv"},"wrong external path pin");
Refuse(fixture,pins with{RtlSha256=new string('0',64)},"wrong external RTL digest pin");
Refuse(fixture,pins with{RtlTopModule="other"},"wrong external top pin");
Refuse(legacyBytes,pins,"legacy V1 bundle");
Console.WriteLine("Prototype project-bundle V2 read-only smoke PASS: exact fixture bytes, positive pinned RTL, mutations/refusals and legacy V1 refusal.");





