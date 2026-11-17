import argparse, hashlib, json, os, pathlib

def sha(b): return hashlib.sha256(b).hexdigest()
def read(path):
 p=os.path.abspath(os.fspath(path))
 if os.name=='nt' and len(p)>=248 and not p.startswith('\\\\?\\'): p='\\\\?\\'+p
 with open(p,'rb') as f:return f.read()
def norm(p): return os.path.normcase(os.path.abspath(p))
ap=argparse.ArgumentParser()
for arg in ('closure','capture','graph','replay','generator_manifest','build_manifest','output'):ap.add_argument('--'+arg.replace('_','-'),dest=arg,required=True,type=pathlib.Path)
a=ap.parse_args()
c=json.loads(a.closure.read_text(encoding='utf-8')); cap=json.loads(a.capture.read_text(encoding='utf-8')); g=json.loads(a.graph.read_text(encoding='utf-8')); r=json.loads(a.replay.read_text(encoding='utf-8')); gm=json.loads(a.generator_manifest.read_text(encoding='utf-8')); bm=json.loads(a.build_manifest.read_text(encoding='utf-8'))
if c.get('schema')!='circuitweave.msbuild-evaluated-csc-closure/v1' or not c.get('completeForLoggedCscTasks'):raise SystemExit('unqualified Csc closure')
if bm.get('configuration')!='Release' or bm.get('modelCommit')!='1bfe41a49cf11c80fa6c6aee87accb54b78b331f' or bm.get('goldenCommit')!='6946ccab9d888f7dae0a4d8e18480f436138acd9':raise SystemExit('build receipt identity mismatch')
projects={p['projectName']:p for p in c['projects']}; root=next(p for p in c['projects'] if pathlib.Path(p['project']['path']).name=='HybridCPU_ISE.csproj')
if len(projects)!=6 or len(g['projects'])!=5:raise SystemExit('unexpected project graph size')
cap_projects={norm(x['project']):x for x in g['projects']}; root_cap=cap
# Exact input sets, byte lengths and SHA-256 for every Csc source and metadata reference.
verified_inputs=0
for p in c['projects']:
 name=p['projectName']; entry=root_cap if name=='HybridCPU_ISE' else cap_projects.get(norm(p['project']['path']))
 if entry is None or entry.get('projectSha256')!=p['project']['sha256']:raise SystemExit(f'project identity mismatch: {name}')
 props=entry['properties']
 if props['Configuration']!='Release' or props['DefineConstants']!=p['properties']['DefineConstants'] or props['LangVersion']!=p['properties']['LangVersion'] or props['Nullable'].lower()!=p['properties']['Nullable'].lower():raise SystemExit(f'compiler property mismatch: {name}')
 sources=entry['files']
 expected={norm(x['path']):x['sha256'] for x in p['inputs']['Sources']}
 actual={norm(x['path']):x['sha256'] for x in sources}
 if expected!=actual:raise SystemExit(f'Csc source path/hash set mismatch: {name}')
 refs=entry['cscReferences']; ref_expected={norm(x['path']):x['sha256'] for x in p['inputs']['References']}
 ref_actual={norm(x['path']):x['sha256'] for x in refs}
 # Csc project references are replaced by compilation references built from captured dependency sources.
 missing=set(ref_expected)-set(ref_actual); extra=set(ref_actual)-set(ref_expected)
 if extra:raise SystemExit(f'unexpected Csc references: {name}')
 dep_projects=entry['projectReferences']
 dep_output_names={pathlib.Path(projects[pathlib.Path(x).stem]['properties']['OutputRefAssembly']).name.lower() for x in dep_projects}
 expected_missing={norm(x['path']) for x in p['inputs']['References'] if pathlib.Path(x['path']).name.lower() in dep_output_names}
 if missing!=expected_missing:raise SystemExit(f'project-reference accounting mismatch: {name}')
 for category in ('Sources','References'):
  for item in p['inputs'][category]:
   b=read(item['path'])
   if len(b)!=item['length'] or sha(b)!=item['sha256']:raise SystemExit(f'stale Csc {category} bytes: {item["path"]}')
   verified_inputs+=1
# Root's separately emitted generator output files are independently verified against manifest and capture.
if gm.get('fileCount')!=50 or len(cap.get('generatedSources',[]))!=50 or cap.get('generatedSources') is None:raise SystemExit('generated-source count mismatch')
manifest_root=pathlib.Path(gm['root']); generated_root=a.generator_manifest.parent/'generated'
generated_by_hash={x['sha256']:x for x in cap['generatedSources']}
for f in gm['files']:
 path=generated_root.joinpath(*pathlib.PurePosixPath(f['path']).parts); b=read(path)
 if len(b)!=f['bytes'] or sha(b)!=f['sha256']:raise SystemExit(f'stale generated source: {f["path"]}')
 if f['sha256'] not in generated_by_hash or generated_by_hash[f['sha256']]['length']!=len(b):raise SystemExit(f'generated source absent from replay capture: {f["path"]}')
ro=r['rootObservation']; comp=ro['completeness']
if r.get('referenceMode')!='per-project-captured-csc-references' or ro['sourceCount']!=1138 or ro['importedGeneratedSourceCount']!=50:raise SystemExit('replay inputs not aligned to Release Csc closure')
if not comp['complete'] or comp['observedTypeCount']!=3183 or comp['expectedTypeCount']!=3183 or comp['observedDeclarationCount']!=3592 or comp['expectedDeclarationCount']!=3592:raise SystemExit('semantic completeness failed')
if ro['diagnostics'] or any(p['diagnostics'] for p in r['projects']):raise SystemExit('Roslyn replay diagnostics present')
if len(ro['processor']['declarations'])!=95:raise SystemExit('Processor partial declaration count differs')
report={'schema':'circuitweave.csc-captured-release-semantic-replay-independent-check/v1','status':'PASS_RELEASE_CSC_INPUT_ACCOUNTING_AND_SEMANTIC_INVENTORY_COMPLETENESS','configuration':'Release','modelHead':bm['modelCommit'],'goldenCommit':bm['goldenCommit'],'cscProjects':6,'cscSourceCount':sum(p['counts']['Sources'] for p in c['projects']),'rootCscSources':len(root['inputs']['Sources']),'generatedSources':50,'metadataReferenceInputsVerified':sum(len(p['inputs']['References']) for p in c['projects']),'sourceAndReferenceFilesRehashed':verified_inputs,'rootTypes':comp['observedTypeCount'],'rootDeclarations':comp['observedDeclarationCount'],'processorPartialDeclarations':95,'rootDiagnostics':0,'dependencyCompilationDiagnostics':0,'captureSha256':sha(a.capture.read_bytes()),'graphSha256':sha(a.graph.read_bytes()),'replaySha256':sha(a.replay.read_bytes()),'limitations':['independent Roslyn reconstruction using captured Csc source bytes, defines, nullable/language version, selected mapped compilation options and per-project metadata references','not the original MSBuild compiler process; remaining compiler switches, analyzer config, and generator execution are not recreated','Release excludes 19 TESTING-only types seen in the Debug inventory','inventory symbols remain source inventory until elaborated into connected HWIR']}
a.output.parent.mkdir(parents=True,exist_ok=True)
if a.output.exists():raise SystemExit(f'refusing existing output: {a.output}')
a.output.write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
print(json.dumps(report,indent=2))
