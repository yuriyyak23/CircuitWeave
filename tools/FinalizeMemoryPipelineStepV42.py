import json, hashlib
from pathlib import Path
root=Path(__file__).resolve().parents[1]
art=root/'artifacts/processor-20261114'
coverage_path=root/'docs/implementation/hybridcpu-processor-traceability-coverage.json'
c=json.loads(coverage_path.read_text(encoding='utf-8'))
c['inventory']['matrix']='artifacts/processor-20261114/stage-matrix-v42.json'
c['inventory']['matrixSha256']=hashlib.sha256((art/'stage-matrix-v42.json').read_bytes()).hexdigest()
c['inventory']['scope']='Active named type completeness and exact selected Debug target Csc closure are separately attested; other configurations remain unqualified.'
c['hwir']=c['hwir'].replace('stage-matrix-v41','stage-matrix-v42')+' Source-bound pipeline invocation gate composes with explicit scalar-load logical event; no Processor top.'
c['rtl']+=' Pipeline-step candidate has no physical clock/reset/RAM semantics and is not CPU RTL.'
c['simulation']+=' Pipeline-step: 400 independent logical transitions passed; disabled holds=207, enabled post-edge stalls advance=28, edge-2 completion assertion=1.'
c['publication']+=' Pipeline logical-step candidate: artifacts/processor-20261114/memory-pipeline-step-publication-v1/studio.project.json; current-source Studio consumer PASS, StructuralOnly.'
c['studio']+=' Pipeline-step consumer: 3 modules, 2 instances, 1720 nodes, 4490 edges, 3202 source symbols, 1112 excerpts; interactive UI not opened for this publication.'
c['diagnostics']=[d for d in c['diagnostics'] if d.get('code')!='EXACT_TARGET_COMPILATION_NOT_ATTESTED']
c['diagnostics'].append({'code':'PIPELINE_STEP_ISOLATED_ABSTRACTION','conditionToResolve':'Bind secure pipeline admission, shared-core CWT dedup/rebase and physical clock/reset/RAM contracts from source and independent cycle traces before composing a CPU pipeline.'})
c['exactTargetCompilation']={'result':'PASS','evidenceIndex':'artifacts/processor-20261114/exact-target-compilation-v1/evidence-index.json','evidenceIndexSha256':'4b30ea054117a43d0dde50d01262c04fdd0bd2b5afcf01a9385322d6b4a1b2e3','configuration':'Debug','sdk':'11.0.100','msbuild':'18.12.2.53018','defines':['TRACE','TESTING','DEBUG'],'cscReferences':181,'warnings':108,'errors':0,'watcherEvents':0,'sourceTreeDirty':True,'targetOutputSha256':'ed5f98f9ce41093929e0a5dec79bc838e8b3e84e2b3079c667366e4c0366f95f'}
c['latestCandidatePublication']={'slice':'source-bound pipeline-step gate + explicit scalar-load logical event','publication':'artifacts/processor-20261114/memory-pipeline-step-publication-v1/studio.project.json','snapshotDigest':'8605c4bcb0fe1d40c16a44730fecece2812bce273badfb4b2c261fdf0006eb4b','status':'candidateOnly / StructuralOnly','evidence':'400 CIRCT/Icarus transitions PASS; current-source consumer PASS; disabled holds and edge-2 completion asserted','limitations':['secure admission guard unmodeled','shared-core CWT dedup/rebase unmodeled','physical clock/reset/RAM unqualified','response data supplied as environment input','no Golden equivalence or CPU top']}
coverage_path.write_text(json.dumps(c,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
print('coverage',hashlib.sha256(coverage_path.read_bytes()).hexdigest())
