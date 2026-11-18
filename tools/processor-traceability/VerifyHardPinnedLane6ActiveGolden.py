import argparse, hashlib, json, pathlib, subprocess, xml.etree.ElementTree as ET

def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def trx(p):
    root=ET.parse(p).getroot(); rs=[e for e in root.iter() if e.tag.endswith('UnitTestResult')]
    return {'total':len(rs),'passed':sum(x.attrib.get('outcome')=='Passed' for x in rs),'failed':sum(x.attrib.get('outcome')=='Failed' for x in rs)}
def main():
 ap=argparse.ArgumentParser(); ap.add_argument('--model-root',required=True); ap.add_argument('--bridge-root',required=True); ap.add_argument('--artifact-root',required=True); ap.add_argument('--golden-git-dir',required=True); a=ap.parse_args()
 model=pathlib.Path(a.model_root); bridge=pathlib.Path(a.bridge_root); out=pathlib.Path(a.artifact_root)
 d=json.loads((out/'comparison.json').read_text(encoding='utf-8')); manifest=json.loads((out/'golden-raw-blob-materialization.json').read_text(encoding='utf-8'))
 assert d['schema']=='circuitweave.hardpinned-lane6-admission-active-golden-runtime/v1'
 assert d['goldenCommit']=='6946ccab9d888f7dae0a4d8e18480f436138acd9' and d['activeModelHead']=='1bfe41a49cf11c80fa6c6aee87accb54b78b331f'
 gitdir=pathlib.Path(a.golden_git_dir)
 tree=subprocess.run(['git','--git-dir',str(gitdir),'rev-parse',d['goldenCommit']+'^{tree}'],check=True,capture_output=True,text=True).stdout.strip()
 assert tree=='243a67c8ef462c1da2d1f06df9bee2c31508cb40'
 assert manifest['fileCount']==3091 and sha(out/'golden-raw-blob-materialization.json')==d['rawBlobManifestSha256']
 assert sha(out/'active-trace.jsonl')==d['activeTraceSha256'] and sha(out/'golden-trace.jsonl')==d['goldenTraceSha256']
 assert (out/'active-trace.jsonl').read_bytes()==(out/'golden-trace.jsonl').read_bytes() and d['tracesEqual'] is True
 ares=trx(out/'active.trx'); gres=trx(out/'golden.trx'); assert ares=={'total':1,'passed':1,'failed':0} and gres==ares
 test=bridge/'Tests/TrapCarrier/HardPinnedLane6AdmissionTraceTests.cs'; runner=bridge/'Tests/TrapCarrier/Run-HardPinnedLane6-ActiveGolden.ps1'
 assert sha(test)==d['probeTestSha256'] and sha(runner)==d['runnerSha256']
 raw={x['path']:x for x in manifest['files']}; pinchecks=[]
 for p in d['sourcePins']:
  rel=p['path']; active=model/pathlib.Path(*rel.split('/')); g=raw[rel]
  assert sha(active)==p['activeSha256'] and g['blob']==p['goldenGitBlob'] and g['sha256']==p['goldenRawBlobSha256']
  golden_bytes=subprocess.run(['git','--git-dir',str(gitdir),'cat-file','blob',g['blob']],check=True,capture_output=True).stdout
  assert hashlib.sha256(golden_bytes).hexdigest()==g['sha256']
  pinchecks.append({'path':rel,'activeSha256':sha(active),'goldenBlob':g['blob'],'goldenRawSha256':g['sha256'],'status':'PASS'})
 traces=json.loads((out/'active-trace.jsonl').read_text(encoding='utf-8')); assert traces==json.loads((out/'golden-trace.jsonl').read_text(encoding='utf-8'))
 by={x['scenario']:x for x in traces}
 for case,klass in [('dma-correct-class','DmaStreamClass'),('matrix-tile-correct-class','MatrixTileStreamClass')]:
  c=by[case]['candidates'][0]; assert c['injected'] and c['selectedLane']==6 and c['requestedClass']==klass and c['pinning']=='HardPinned'
 alu=by['alu-class-hardpinned-to-lane6']['candidates'][0]; assert alu['runtimeType'].endswith('ScalarALUMicroOp') and alu['requestedClass']=='AluClass' and alu['pinning']=='HardPinned' and alu['pinnedLane']==6 and alu['injected'] and alu['selectedLane']==6
 pair=by['post-commit-mixed-class-lane6-conflict']; assert pair['candidates'][0]['injected'] and pair['candidates'][0]['selectedLane']==6 and not pair['candidates'][1]['injected'] and pair['lastReject']['reason']=='DynamicClassExhaustion' and pair['lastReject']['IsClassCapacityIssue']
 slot_file=model/'HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/SlotLegality/SlotClassDefinitions.cs'; text=slot_file.read_text(encoding='utf-8-sig')
 assert 'AluMask          = 0b_0000_1111' in text and 'DmaStreamMask    = 0b_0100_0000' in text and 'MatrixTileStreamMask = 0b_0100_0000' in text
 ad=(model/'HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.Admission.cs').read_text(encoding='utf-8-sig')
 hard=ad[ad.index('if (candidate.Placement.PinningKind == SlotPinningKind.HardPinned)'):]
 hard=hard[:hard.index('\n            // ClassFlexible')]
 assert 'SlotClassLaneMap.GetLaneMask' not in hard and 'permittedLanes' in hard
 smt=(model/'HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs').read_text(encoding='utf-8-sig')
 assert '_runtimeLegalityService.RefreshSmtAfterMutation(' in smt
 receipt={'schema':'circuitweave.hardpinned-lane6-independent-check/v1','status':'PASS_RUNTIME_TRACE_AND_SOURCE_CONTRACT_MISMATCH_CONFIRMED','activeModelHead':d['activeModelHead'],'goldenCommit':d['goldenCommit'],'goldenTree':tree,'comparison':f'artifacts/processor-20261114/{out.name}/comparison.json','comparisonSha256':sha(out/'comparison.json'),'rawBlobManifestSha256':sha(out/'golden-raw-blob-materialization.json'),'testSourceSha256':sha(test),'runnerSourceSha256':sha(runner),'testResults':{'active':ares,'golden':gres},'traces':{'sha256':d['activeTraceSha256'],'equal':True,'scenarios':len(traces)},'sourcePins':pinchecks,'keyFindings':{'correctDmaAndMatrixTile': 'Both source-defined lane-6 classes inject to HardPinned lane 6 on Active and exact Golden.','incompatibleAluLane6':'ScalarALUMicroOp with AluClass and HardPinned lane 6 is accepted on both, although AluMask 0x0F excludes lane 6. `TryMaterializeLane` hard-pin path skips class mask; Stage A checks class capacity/legality/outer cap but no lane/class intersection appears in the audited source path. Treat as an unresolved source contract/legality mismatch, not valid behavior to lower silently.','afterCommit':'Mixed DMA then MatrixTile: first occupies lane6, second rejects with DynamicClassExhaustion/class capacity. Source calls RefreshSmtAfterMutation after commit, but this observation does not prove outer-cap decision refresh independently.'},'limits':['software scheduler FSP path only','no RTL schedule/waveform','no clock/reset or memory execution/stall/replay','rank4 not evaluated','no separate outer-gate runtime decision','DMA↔MatrixTile retagged metadata cases do not prove runtime-type compatibility'],'sourceFilesModified':False}
 p=out/'independent-source-contract-check.json'; p.write_text(json.dumps(receipt,ensure_ascii=False,indent=2)+'\n',encoding='utf-8'); print(json.dumps({'status':receipt['status'],'receiptSha256':sha(p),'activeTraceSha256':d['activeTraceSha256'],'runnerSourceSha256':receipt['runnerSourceSha256']}))
if __name__=='__main__':main()
