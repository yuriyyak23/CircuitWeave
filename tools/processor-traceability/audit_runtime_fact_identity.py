import hashlib,json,pathlib,re,sys
model=pathlib.Path(r'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\CloseToHSL\Core')
root=pathlib.Path(r'C:\Users\Yuriy\Desktop\CircuitWeave-main'); out=root/'artifacts/processor-20261114/runtime-fact-identity-audit-v2'
if out.exists(): raise SystemExit(f'Immutable artifact exists: {out}')
paths={
 'stageflow':'Pipeline/ExecutionFlow/StageFlow/CPU_Core.PipelineExecution.StageFlow.cs',
 'handoff':'Pipeline/Core/RuntimeClusterAdmissionPreparation.Handoff.cs',
 'packet':'Pipeline/Core/RuntimeClusterAdmissionPreparation.BundleIssuePacket.cs',
 'decoder':'Frontend/Decode/BundleParser/CPU_Core.Decoder.cs',
 'runtime_state':'Decoder/DecodedBundleDescriptor.cs'}
expected={'stageflow':'672e9d2523dd04068dc63650a7f52a7df67a904abe57c5639abb3b8b89d2317e','handoff':'71883cff7e2469a478b5baf6fd8dc55212b3643fe67cfef3d5586f258058ec3e','packet':'9a46971ca2c41a52611a4c7fb65991df90c7645d1e25b21cbad63c38268b049c','decoder':'64e35f50c58bf659b711313b7a5e3b0dc b533e2d763540902b7ae6d18fb51fe3'.replace(' ',''),'runtime_state':'ad3878ae15aad02e44f181ad7abb26d40b7da13ca6a7e46ae003b4a8a5e98c2f'}
texts={}; hashes={}
for k,v in paths.items():
 p=model/v; b=p.read_bytes(); hashes[k]=hashlib.sha256(b).hexdigest(); texts[k]=b.decode('utf-8-sig')
 if hashes[k]!=expected[k]: raise SystemExit(f'{k} hash mismatch: {hashes[k]}')
checks={
 'producer_builds_execution_slots_at_current_bundle_pc':'BuildForegroundExecutionSlotView(\n                            currentBundlePc,\n                            currentBundleSlots)',
 'handoff_receives_same_pc_and_execution_slots':'RuntimeClusterAdmissionHandoff.Create(\n                        currentBundlePc,\n                        executionBundleSlots,',
 'handoff_carries_pc_property':'public ulong PC { get; }',
 'packet_carries_pc_property':'public ulong PC { get; }',
 'packet_carries_no_bundle_serial':'BundleSerial' not in texts['packet'],
 'handoff_carries_no_bundle_serial':'BundleSerial' not in texts['handoff'],
 'runtime_state_carries_serial_epoch_version':all(s in texts['runtime_state'] for s in ['public ulong BundleSerial => CanonicalDecode.BundleSerial;','public ulong StateEpoch { get; }','public ulong StateVersion { get; }']),
 'foreground_runtime_read_reprojects_progress':'runtimeState = runtimeState.ApplyProgressProjection(',
 'foreground_transport_reader_rereads_foreground_runtime':'ReadCurrentForegroundDecodedBundleRuntimeState(\n                    out Core.DecodedBundleRuntimeState runtimeState);',
 'consumer_mask_reads_foreground_transport':'ReadCurrentForegroundDecodedBundleTransportFacts(\n                    out Core.DecodedBundleTransportFacts transportFacts);',
 'progress_update_reads_execution_transport':'ReadCurrentExecutionDecodedBundleTransportFacts(\n                    out Core.DecodedBundleTransportFacts transportFacts);',
 'progress_consumer_does_not_compare_handoff_serial':'pipeIDAdmissionHandoff.BundleSerial' not in texts['stageflow'],
}
for k,v in checks.items():
 if isinstance(v,str): checks[k]=v in texts['stageflow'] or v in texts['handoff'] or v in texts['packet'] or v in texts['decoder'] or v in texts['runtime_state']
if not all(checks.values()): raise SystemExit(f'Anchor check failure: {[k for k,v in checks.items() if not v]}')
report={'schema':'circuitweave.processor-runtime-fact-identity-audit/v1','status':'PASS_SOURCE_CROSSWALK_IDENTITY_GAP_CONFIRMED','modelCommit':'1bfe41a49cf11c80fa6c6aee87accb54b78b331f','sourceHashes':hashes,'checks':checks,'findings':['PipelineStage_Decode builds executionBundleSlots for currentBundlePc and passes currentBundlePc plus those slots to RuntimeClusterAdmissionHandoff.Create.','The Handoff and BundleIssuePacket data carriers expose PC and packet/lane/slot metadata but contain no BundleSerial property.','DecodedBundleRuntimeState has BundleSerial, StateEpoch and StateVersion; the handoff carrier does not transport those values.','The consume path later reads foreground transport facts for the mask and execution transport facts for progress state. Foreground reads apply progress projection.','No source-level check in the consume path compares the handoff or packet to reread runtime BundleSerial/StateEpoch/StateVersion. Matching PC is insufficient to establish bundle instance identity after same-PC refresh/replay.'],'conclusion':'Do not join packet and later transport facts by PC alone. A live Processor trace or a model contract carrying bundle serial/state identity is required before a linked stateful hardware model can be claimed. Model sources are read-only under task scope; this audit does not modify the model.'}
out.mkdir(parents=True);(out/'identity-audit.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8');print(json.dumps({'output':str(out),'allAnchorsPass':all(checks.values()),'hashes':hashes},indent=2))

