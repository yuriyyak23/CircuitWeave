import argparse,hashlib,json,os,pathlib,subprocess
COMMIT='6946ccab9d888f7dae0a4d8e18480f436138acd9'; HEAD='1bfe41a49cf11c80fa6c6aee87accb54b78b331f'
CURRENT={
'stageflow':('Pipeline/ExecutionFlow/StageFlow/CPU_Core.PipelineExecution.StageFlow.cs','672e9d2523dd04068dc63650a7f52a7df67a904abe57c5639abb3b8b89d2317e'),
'packet_owner':('Pipeline/Scheduling/CPU_Core.PacketOwnerIssue.cs','801d1197e9e80b530143d770c9c9cf78ea1a83432f989f0b0d2eab92af402203'),
'post_stage':('Pipeline/Scheduling/PostStageBIssuedAttempt.cs','776edec0016c83437286f010b7cdb6a05cf3d4cd312e1573771f86bb83e5ba82'),
'handoff':('Pipeline/Core/RuntimeClusterAdmissionPreparation.Handoff.cs','71883cff7e2469a478b5baf6fd8dc55212b3643fe67cfef3d5586f258058ec3e'),
'packet':('Pipeline/Core/RuntimeClusterAdmissionPreparation.BundleIssuePacket.cs','9a46971ca2c41a52611a4c7fb65991df90c7645d1e25b21cbad63c38268b049c'),
'lane':('Pipeline/Core/RuntimeClusterAdmissionPreparation.IssuePacketLane.cs','030a4262d0d57db5185b70e20ac3c61cce37bd471aa10116ce309b30971d665c'),
'descriptor':('Decoder/DecodedBundleDescriptor.cs','ad3878ae15aad02e44f181ad7abb26d40b7da13ca6a7e46ae003b4a8a5e98c2f'),
'decoder':('Frontend/Decode/BundleParser/CPU_Core.Decoder.cs','64e35f50c58bf659b711313b7a5e3b0dcb533e2d763540902b7ae6d18fb51fe3'),
'fetch':('Pipeline/Stages/Fetch/CPU_Core.Pipeline.Stages.FetchStage.cs','f2e0d01eee3cb488a0952ac42c3f4d8ec08460a97d2caf862962414fe7cfcf83'),
'replay':('Frontend/Decode/CPU_Core.ReplayDecodeContext.cs','7021dfc4f36a8881320d5c6f0239b387477c7f2f5d0c17629402b5d818df69f1'),
'runtime':('State/CPU_Core.RuntimeState.cs','6d128330cd69a3e4ddc17911b871e3629fcb829aa1ca6660f1943389fc5c6714'),
'admission_state':('State/AdmissionState.cs','16763c8bfd8f0640022400f4fae7531640e905caf7ca4f05be0bb49e24774eed'),
'decode_state':('State/DecodeState.cs','30dab505e076766251a03216bb1b74a75dbb4672f60d27b847803a932e10a82e'),
'event':('Pipeline/PipelineEvent.cs','5f14d6cbae337d71daccb8e72557deaaf27bf9420e46dd4f1a1505806af0be60'),
'observation':('Pipeline/Core/CPU_Core.Pipeline.Helpers.PipelineObservation.cs','59ede0b78cbf305d7f675bfcde44712564a1856509cef234f3f3f97523cf3e0f')}
GOLDEN={
'stageflow':('HybridCPU_ISE/CloseToHSL/Core/Pipeline/ExecutionFlow/StageFlow/CPU_Core.PipelineExecution.StageFlow.cs','4d47239849e7eb98f741f61665535c2d51583bb86b01bad362b28dcb69cd4144'),
'handoff':('HybridCPU_ISE/CloseToHSL/Core/Pipeline/Core/RuntimeClusterAdmissionPreparation.Handoff.cs','71883cff7e2469a478b5baf6fd8dc55212b3643fe67cfef3d5586f258058ec3e'),
'packet':('HybridCPU_ISE/CloseToHSL/Core/Pipeline/Core/RuntimeClusterAdmissionPreparation.BundleIssuePacket.cs','fc3a480a16360613b16d229243805af6cebfc2d4d0d950aa27fc5a1a1a4d664f'),
'lane':('HybridCPU_ISE/CloseToHSL/Core/Pipeline/Core/RuntimeClusterAdmissionPreparation.IssuePacketLane.cs','030a4262d0d57db5185b70e20ac3c61cce37bd471aa10116ce309b30971d665c'),
'descriptor':('HybridCPU_ISE/CloseToHSL/Core/Decoder/DecodedBundleDescriptor.cs','2abc4a27e46186c0b371608a8fed19bd569f4171c6d856257092d0675f23ddd3')}
p=argparse.ArgumentParser();p.add_argument('--model-root',default=r'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\CloseToHSL\Core');p.add_argument('--golden-git-dir',default=str(pathlib.Path(os.environ['TEMP'])/'cw-golden-6946ccab-20261114'));p.add_argument('--output',required=True);a=p.parse_args()
model=pathlib.Path(a.model_root).resolve();gitdir=pathlib.Path(a.golden_git_dir).resolve();out=pathlib.Path(a.output).resolve()
if out.exists():raise SystemExit('immutable output already exists: '+str(out))
head=subprocess.check_output(['git','-C',str(model),'rev-parse','HEAD'],text=True).strip(); assert head==HEAD,head
assert subprocess.check_output(['git',f'--git-dir={gitdir}','cat-file','-t',COMMIT],text=True).strip()=='commit'
def h(b):return hashlib.sha256(b).hexdigest()
cur={};crec={}
for k,(rel,expected) in CURRENT.items():
 b=(model/pathlib.Path(rel)).read_bytes();actual=h(b)
 if actual!=expected:raise SystemExit(f'current hash mismatch {k}: {actual}')
 cur[k]=b.decode('utf-8-sig');crec[k]={'path':rel.replace('\\','/'),'bytes':len(b),'sha256':actual}
gold={};grec={}
for k,(rel,expected) in GOLDEN.items():
 b=subprocess.check_output(['git',f'--git-dir={gitdir}','show',f'{COMMIT}:{rel}']);actual=h(b)
 if actual!=expected:raise SystemExit(f'Golden hash mismatch {k}: {actual}')
 gold[k]=b;grec[k]={'path':rel,'bytes':len(b),'sha256':actual}
stage=cur['stageflow']; po=cur['packet_owner'];post=cur['post_stage'];handoff=cur['handoff'];packet=cur['packet'];lane=cur['lane'];desc=cur['descriptor']
resolver=stage[stage.index('private byte ResolveConsumedDecodedBundleSlotMask'):stage.index('private void RecordClusterPathProbeDiagnostics')]
progress=stage[stage.index('private Core.BundleProgressState EnsureDecodedBundleProgressStateForTransportFacts'):stage.index('private void ConsumeDecodedBundleProgressSlotIfNonEmpty')]
checks={
'fetch attempt id becomes bundle instance serial':'pipeIF.BundleInstanceSerial = fetchRequest.OperationIdentity.AttemptId;' in stage,
'packet owner source-preserving route is conditional':'if (!pipeCtrl.ClusterPreparedModeEnabled || _fspScheduler is null) return entries;' in po,
'packet owner requires canonical runtime and same pc':'runtime.HasCanonicalDecode || runtime.BundlePc != bundlePc' in po,
'eligible source operation carries serial epoch and slot':'new Core.Decoder.SourceOperationProvenance(canonical.SemanticKey, op.VirtualThreadId,' in po and 'runtime.BundleSerial, Core.SlotId.Create(slot.SlotIndex), runtime.StateEpoch' in po,
'issued working entry enforces source serial and slot':'workingBundleSequence != source.SourceBundleSerial' in post and 'workingSlotId != source.SourceSlotId' in post,
'canonical runtime state stores serial epoch version':'BundleSerial => CanonicalDecode.BundleSerial' in desc and 'public ulong StateEpoch { get; }' in desc and 'public ulong StateVersion { get; }' in desc,
 'handoff_carrier_has_no_common_attempt_token':not any(x in handoff for x in ('BundleSerial','StateEpoch','StateVersion','LineageStateVersion')),
 'packet_carrier_has_no_common_attempt_token':not any(x in packet for x in ('BundleSerial','StateEpoch','StateVersion','LineageStateVersion')),
 'lane_carrier_has_no_common_attempt_token':not any(x in lane for x in ('BundleSerial','StateEpoch','StateVersion','LineageStateVersion')),
'lane_retains_microop_and_owner_slot_fields':all(x in lane for x in ('public MicroOp MicroOp { get; }','public int OwnerThreadId { get; }','public byte SlotIndex { get; }')),
 'consume_rereads_fresh_foreground_slots_by_lane_slot_index':all(x in resolver for x in ('ReadCurrentForegroundDecodedBundleTransportFacts','transportFacts.Slots[lane.SlotIndex]','slotDescriptor.IsValid','GetRuntimeExecutionIsEmptyOrNop')),
 'consume_does_not_compare_serial_state_or_microop':all(x not in resolver for x in ('BundleSerial','StateEpoch','StateVersion','lane.MicroOp','lane.OwnerThreadId')),
 'progress_refresh_key_is_pc_only':'progressState.BundlePc != transportFacts.PC' in progress and all(x not in progress for x in ('BundleSerial','StateEpoch','StateVersion')),
 'mutable_source_path_captures_serial':'sourceRuntime.TransportFacts.ValidNonEmptyMask, sourceRuntime.BundleSerial' in stage,
 'per_op_fence_continuation_uses_no_serial_overload':'new Core.Pipeline.FenceSourceContinuation(\n                        decodedBundleProgressState, sourceContext, sourceOwner, sourceVt);' in stage,
 'pinned_handoff_byte_identical':cur['handoff'].encode('utf-8')==gold['handoff'],
 'pinned_issue_packet_lane_byte_identical':cur['lane'].encode('utf-8')==gold['lane']}
if not all(checks.values()):raise SystemExit('lineage check failures: '+str([k for k,v in checks.items() if not v]))
out.mkdir(parents=True); gd=out/'pinned-golden-inputs';gd.mkdir()
for k,b in gold.items():(gd/f'{k}.cs').write_bytes(b)
report={'schema':'circuitweave.processor-runtime-fact-lineage-audit/v3','status':'PASS_PARTIAL_SOURCE_IDENTITY_CONFIRMED_HANDOFF_TO_PROGRESS_JOIN_UNPROVEN','modelHead':head,'goldenCommit':COMMIT,'currentSources':crec,'pinnedGoldenSources':grec,'checks':checks,'findings':['Fetch AttemptId enters pipeIF.BundleInstanceSerial; canonical decoded runtime state carries BundleSerial, StateEpoch and StateVersion.','Source-preserving scalar/store entries have a real but conditional partial lineage: ClusterPreparedMode plus an FSP scheduler, canonical same-PC runtime, eligible unissued scalar/store and nonzero serial; SourceOperationProvenance carries semantic key, VT, serial, slot and epoch, and CreateSourcePreserving enforces serial and slot on that issued entry.','The token is not sealed into every Handoff/IssuePacket/IssuePacketLane: none carries BundleSerial/StateEpoch/StateVersion; Handoff and IssuePacketLane are byte-identical to pinned Golden. Lane retains a MicroOp reference, owner thread and slot, but consumption does not compare it to the reread lane.','Progress resolves a packet lane to freshly reread foreground transport by SlotIndex and valid/non-empty-or-NOP predicates. Progress state rebases only when PC changes; same-PC refresh/replay identity is not distinguished.','pipeID.MutableSource captures serial for a mutable source restore path; per-op FENCE.I continuation does not receive that serial. These are partial source paths, not a universal handoff-to-progress equality check.'],'blocker':'PARTIAL_SOURCE_IDENTITY; HANDOFF_TO_PROGRESS_JOIN_UNPROVEN','conditionToResolve':'Carry and enforce a common attempt/source token across every lane admitted into the packet and both subsequent transport reads; compare token plus slot/VT/owner before progress update, including same-PC refresh/replay epochs. Until the model contract or a live trace proves this equality, do not join packet and transport facts by PC.'}
(out/'lineage-audit.json').write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8');print(json.dumps({'status':report['status'],'currentFiles':len(crec),'goldenFiles':len(grec),'checks':len(checks)},separators=(',',':')))
