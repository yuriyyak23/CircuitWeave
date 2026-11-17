"""Create source capture and project graph inputs from a fresh captured Csc closure."""
import argparse, hashlib, json, pathlib
import os

ap=argparse.ArgumentParser()
ap.add_argument("--closure",required=True,type=pathlib.Path)
ap.add_argument("--output",required=True,type=pathlib.Path)
ap.add_argument("--generator-manifest",type=pathlib.Path)
a=ap.parse_args()
c=json.loads(a.closure.read_text(encoding="utf-8"))
if c.get("schema")!="circuitweave.msbuild-evaluated-csc-closure/v1" or not c.get("completeForLoggedCscTasks"):
 raise SystemExit("refusing incomplete or unsupported Csc closure")
projects=c["projects"]
by_output={}
for p in projects:
 for key in ("OutputAssembly","OutputRefAssembly"):
  value=p.get("properties",{}).get(key)
  if value: by_output[pathlib.Path(value).name.lower()]=p

def files_for(p):
 out=[]
 for row in p["inputs"].get("Sources",[]):
  path=pathlib.Path(row["path"])
  if not path.is_file(): raise SystemExit(f"missing Csc source: {path}")
  b=path.read_bytes(); sha=hashlib.sha256(b).hexdigest()
  if len(b)!=row["length"] or sha!=row["sha256"]: raise SystemExit(f"stale Csc source: {path}")
  out.append({"path":str(path.resolve()),"length":len(b),"sha256":sha,"status":"captured"})
 return out
def read_bytes(path):
 value=os.path.abspath(os.fspath(path))
 if os.name=="nt" and len(value)>=248 and not value.startswith("\\\\?\\"): value="\\\\?\\"+value
 with open(value,"rb") as stream: return stream.read()
entries=[]
for p in projects:
 props=p["properties"]
 if not all(props.get(x) for x in ("LangVersion","DefineConstants","Nullable")): raise SystemExit("missing parse/nullable Csc properties")
 refs=[]
 project_ref_paths=set()
 for r in p["inputs"].get("References",[]):
  dep=by_output.get(pathlib.Path(r["path"]).name.lower())
  if dep and dep["projectName"]!=p["projectName"]:
   dp=dep["project"]["path"]
   if dp not in refs: refs.append(dp)
   project_ref_paths.add(str(pathlib.Path(r["path"]).resolve()).lower())
 csc_refs=[]
 for r in p["inputs"].get("References",[]):
  path=pathlib.Path(r["path"])
  if str(path.resolve()).lower() in project_ref_paths: continue
  if not path.is_file(): raise SystemExit(f"missing Csc metadata reference: {path}")
  b=path.read_bytes(); sha=hashlib.sha256(b).hexdigest()
  if len(b)!=r["length"] or sha!=r["sha256"]: raise SystemExit(f"stale Csc metadata reference: {path}")
  csc_refs.append({"path":str(path.resolve()),"length":len(b),"sha256":sha})
 configuration="Release" if "RELEASE" in props["DefineConstants"].split(";") else "Debug"
 entries.append({"project":p["project"]["path"],"projectSha256":p["project"]["sha256"],"properties":{"Configuration":configuration,"TargetFramework":props.get("TargetFramework","net11.0"),"DefineConstants":props["DefineConstants"],"LangVersion":props["LangVersion"],"Nullable":props["Nullable"],"AssemblyName":p["projectName"]},"files":files_for(p),"globalUsings":[],"projectReferences":refs,"cscReferences":csc_refs})
root=next((p for p in projects if pathlib.Path(p["project"]["path"]).name=="HybridCPU_ISE.csproj"),None)
if root is None: raise SystemExit("target HybridCPU_ISE Csc task missing")
rootentry=next(x for x in entries if x["project"]==root["project"]["path"])
# Csc includes MSBuild generated GlobalUsings.g.cs as source; do not synthesize duplicate usings.
gm=a.generator_manifest or (a.closure.parent/"generator-output-manifest.json")
generated=[]
if gm.exists():
 manifest=json.loads(gm.read_text(encoding="utf-8"))
 if manifest.get("schema")!="circuitweave.msbuild-generator-output-manifest/v1" or manifest.get("status")!="PASS_HASHED_EMITTED_GENERATOR_FILES": raise SystemExit("unsupported or incomplete generator output manifest")
 genroot=(a.closure.parent/"generated") if (a.closure.parent/"generated").is_dir() else pathlib.Path(manifest["root"])
 for f in manifest["files"]:
  path=genroot.joinpath(*pathlib.PurePosixPath(f["path"]).parts)
  try: b=read_bytes(path)
  except FileNotFoundError: raise SystemExit(f"missing generated source: {path}")
  sha=hashlib.sha256(b).hexdigest()
  if len(b)!=f["bytes"] or sha!=f["sha256"]: raise SystemExit(f"stale generated source: {path}")
  generated.append({"path":str(path.resolve()),"length":len(b),"sha256":sha,"generator":f.get("generator"),"hintName":f.get("hintName")})
rootprops=dict(rootentry["properties"]); rootprops["Configuration"]="Release" if "RELEASE" in rootprops["DefineConstants"].split(";") else "Debug"
rootprops["TargetFramework"]=rootprops.get("TargetFramework","net11.0")
rootcap={"schema":"circuitweave.msbuild-source-byte-inventory.v1","scope":"Csc source file list and hashes plus separately captured generated source files; replay is not compiler-equivalent","project":rootentry["project"],"projectSha256":rootentry["projectSha256"],"properties":rootprops,"projectReferences":rootentry["projectReferences"],"cscReferences":rootentry["cscReferences"],"globalUsings":[],"files":[dict(f) for f in rootentry["files"]],"generatedSources":generated}
capbytes=(json.dumps(rootcap,indent=2)+"\n").encode(); capsha=hashlib.sha256(capbytes).hexdigest()
dependency_entries=[p for p in entries if p["project"]!=rootentry["project"]]
graph={"schema":"hardwarebridge.msbuild-project-graph/v1","disposition":"captured-per-project-csc-metadata-references-with-project-source-compilations","configuration":c.get("configuration"),"rootInventorySha256":capsha,"projects":dependency_entries}
out=a.output.resolve();out.mkdir(parents=True,exist_ok=False)
(out/"source-capture.json").write_bytes(capbytes)
(out/"project-graph.json").write_text(json.dumps(graph,indent=2)+"\n",encoding="utf-8")
print(json.dumps({"rootSources":len(rootcap["files"]),"rootGeneratedSources":len(generated),"dependencyProjects":len(dependency_entries),"captureSha256":capsha,"graphSha256":hashlib.sha256((out/"project-graph.json").read_bytes()).hexdigest(),"metadataReferencesPerProject":{pathlib.Path(p["project"]).stem:len(p["cscReferences"]) for p in entries},"limitations":["Csc metadata reference paths and bytes are checked, but Roslyn replay is still an independent reconstruction","project references are rebuilt from source compilations and excluded from cscReferences to avoid duplicate assembly identities","generator execution is not repeated; exact captured generated source bytes are imported","analyzer config and non-source Csc switches are not reproduced"]},indent=2))
