import argparse, hashlib, json, pathlib, re, xml.etree.ElementTree as ET

def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()
def trx_summary(path):
    root=ET.parse(path).getroot(); results=[e for e in root.iter() if e.tag.endswith('UnitTestResult')]
    failures=[e for e in results if e.attrib.get('outcome')=='Failed']; passed=[e for e in results if e.attrib.get('outcome')=='Passed']
    msg=' '.join(e.text or '' for f in failures for e in f.iter() if e.tag.endswith('Message'))
    return {'total':len(results),'passed':len(passed),'failed':len(failures),'failureMessage':msg}
def main():
    ap=argparse.ArgumentParser(); ap.add_argument('--model-root',required=True); ap.add_argument('--bridge-root',required=True); ap.add_argument('--artifact-root',required=True); a=ap.parse_args()
    model=pathlib.Path(a.model_root); bridge=pathlib.Path(a.bridge_root); out=pathlib.Path(a.artifact_root)
    material=json.loads((out/'golden-raw-blob-materialization.json').read_text(encoding='utf-8')); golden='6946ccab9d888f7dae0a4d8e18480f436138acd9'
    assert material['commit']==golden and material['fileCount']==3091
    active_trace=[json.loads(s) for s in (out/'active-trace.jsonl').read_text().splitlines() if s]
    observations=next(x['observations'] for x in active_trace if x.get('scenario')=='retire-cycle-state-sequence')
    clear=next(x for x in observations if x['scenario']=='mainline-wb-csr-clear-retire')
    stall=next(x for x in observations if x['scenario']=='mainline-csr-clear-persists-after-stall-cycle')
    reset=next(x for x in observations if x['scenario']=='mainline-csr-clear-persists-after-reset')
    assert clear['overflow']==0 and clear['invalid']==0 and stall['stalled'] is True and stall['overflow']==0 and stall['invalid']==0 and reset['cycle']==0 and reset['overflow']==0 and reset['invalid']==0
    active=trx_summary(out/'active-RetireCycleTrace.trx'); pinned=trx_summary(out/'golden-RetireCycleTrace.trx')
    assert active['passed']==1 and active['failed']==0
    assert pinned['failed']==1 and re.search(r'Expected:\s*0\s+Actual:\s*3',pinned['failureMessage'])
    paths=['HybridCPU_ISE/CloseToHSL/Core/Pipeline/ExecutionFlow/StageFlow/CPU_Core.PipelineExecution.cs','HybridCPU_ISE/CloseToHSL/Core/Pipeline/Retire/Evidence/CPU_Core.PipelineExecution.Retire.cs','HybridCPU_ISE/CloseToHSL/Core/Pipeline/MicroOps/Control/MicroOp.Control.cs','HybridCPU_ISE/CloseToHSL/Core/Pipeline/ExecutionFlow/StageFlow/CPU_Core.Pipeline.Helpers.cs']
    entries={f['path']:f for f in material['files']}; pins=[]
    for rel in paths:
        active_bytes=model.joinpath(*rel.split('/')); g=entries[rel]
        pins.append({'path':rel,'activeWorktreeSha256':sha(active_bytes),'goldenGitBlob':g['blob'],'goldenRawSha256':g['sha256'],'sameBytes':sha(active_bytes)==g['sha256']})
    receipt={'schema':'circuitweave.hybridcpu.mainline-csr-clear-active-golden-divergence/v1','status':'ACTIVE_MAINLINE_CSR_CLEAR_PASS; PINNED_GOLDEN_ASSERTION_FAILS; NO_PARITY','goldenCommit':golden,'activeModelHead':'1bfe41a49cf11c80fa6c6aee87accb54b78b331f','testSource':{'path':'HardwareBridge/Tests/TrapCarrier/RetireCycleTraceTests.cs','sha256':sha(bridge/'RetireCycleTraceTests.cs')},'runner':{'path':'HardwareBridge/Tests/TrapCarrier/Run-RetireCycle-ActiveGolden.ps1','sha256':sha(bridge/'Run-RetireCycle-ActiveGolden.ps1'),'tempOnly':'runner copies active inputs to TEMP, materializes pinned raw Golden blobs under TEMP, and copies/patches tests and project only within TEMP; no Model/Studio source writes'},'sourcePins':pins,'pinnedGoldenRawBlobManifest':{'path':'artifacts/processor-20261114/retire-cycle-active-golden-v12/golden-raw-blob-materialization.json','sha256':sha(out/'golden-raw-blob-materialization.json'),'fileCount':material['fileCount']},'activeRun':{'trx':'artifacts/processor-20261114/retire-cycle-active-golden-v12/active-RetireCycleTrace.trx','trxSha256':sha(out/'active-RetireCycleTrace.trx'),'result':active,'trace':'artifacts/processor-20261114/retire-cycle-active-golden-v12/active-trace.jsonl','traceSha256':sha(out/'active-trace.jsonl'),'csrClearRetire':clear,'followingStall':stall,'followingReset':reset},'pinnedGoldenRun':{'trx':'artifacts/processor-20261114/retire-cycle-active-golden-v12/golden-RetireCycleTrace.trx','trxSha256':sha(out/'golden-RetireCycleTrace.trx'),'result':pinned,'observedFailure':'Expected OverflowCount zero after mainline WB CSR_CLEAR; pinned Golden observed 3. Test aborts before emitting a Golden trace.','goldenTraceBytes':(out/'golden-trace.jsonl').stat().st_size},'scope':'Directly staged lane-7 CSR clear typed effect followed by real ExecutePipelineCycle on active bytes. This is not frontend decode/issue, not selected-prefix or rejected-prevalidation proof, not cross-Golden parity, and not RTL.','reproduce':"& 'C:\\Users\\Yuriy\\Desktop\\HybridCPU Compilers\\Compilers\\HybridCPU_Compiler\\HardwareBridge\\Tests\\TrapCarrier\\Run-RetireCycle-ActiveGolden.ps1' -GoldenGitDir (Join-Path $env:TEMP 'cw-golden-6946ccab-20261114') -ArtifactRoot 'C:\\Users\\Yuriy\\Desktop\\CircuitWeave-main\\artifacts\\processor-20261114\\retire-cycle-active-golden-v12'"}
    p=out/'independent-divergence-check.json'; p.write_text(json.dumps(receipt,ensure_ascii=False,indent=2)+'\n',encoding='utf-8'); print(json.dumps({'status':receipt['status'],'receiptSha256':sha(p),'activeTraceSha256':receipt['activeRun']['traceSha256'],'activeTrxSha256':receipt['activeRun']['trxSha256'],'goldenTrxSha256':receipt['pinnedGoldenRun']['trxSha256']}))
if __name__=='__main__': main()
