# CW-INT-10 — Frozen verification material / bounded Golden source oracle

**Owner:** CircuitWeave Core / Verification. **Scope:** S2 and S6, exact pinned scalar
`YAKSys_Hybrid_CPU.Core.ScalarAluOps.AddWord(ulong, ulong)`. **Status:** PARTIAL —
capture and fail-closed source/PE/PDB qualification implemented; no independently
qualified production Golden build or RTL/formal runtime is available from this PR.
Not a full CPU or physical-design completion.

## Baseline and trust boundaries

- Audited 2026-11-19: CircuitWeave `master@555672232e46cb4e8b157e2d1b1db1e873c4194e`
  (older baseline `58a7c44c3353a9c95108192224b5ea190f96464b`).
- HardwareBridge `master@94f59223b36659c9162620224f91349ac79fb896`
  (older baseline `c66d2ec2bb8a06e29ced1d884c98a055054b4a26`).
- Golden pinned read-only `HybridCPU-v2@6946ccab9d888f7dae0a4d8e18480f436138acd9`;
  file `HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs`,
  Git blob SHA-1 `c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc`.
- `hwbindings/v0.2`, `hwbindings.lock/v0.1`,
  `cw.verification.addword-vectors/v1`, `cw.verification.evidence/v2`.
  Existing `HardwareVerificationLadder` and P02 evidence authority are unchanged.
  No `Verification2`, registry, generic delegate loader or custom executor.

`FrozenSessionVerificationMaterialProvider` receives Core-owned
`VerificationSessionCapture` with canonical manifest/lock, previously admitted
resolution/target/HWIR, exact source/PE/PDB/reference paths, RTL set and approved
tool pins. It refuses absent/stale bytes, workspace escapes, symlinked ancestors,
missing complete primary/body/metadata closure, unsupported clocked bindings or
unversioned PDB prerequisites. Paths are rehashed; source and all closure bytes are
copied with create-new writes into `<session>/cw-int10-frozen/`. Source files are
**read only**; the provider writes exclusively inside the owned Core session.
A second capture at that path refuses overwrite. Original paths, frozen paths and
approved executable pins are replayed by the existing ladder after tool execution.
File hashes are SHA-256 lowercase; a hash is an integrity pin, not a signature.

The frozen RTL directory is used by the existing simulator adapter and ladder;
the original and copy must still match their pins at completion. The capture
contains `manifest.json`, `resolution.json`, `target.json`, a complete RTL
input manifest, `vectors.v1.json`, source, lock, canonical HWIR, PE, PDB and
closure files. The vector **payload SHA-256** is separately compared before
evaluation to reject truncation, substitution or reordering; generated manifest
bytes and original files are checked after execution. New source material status
is `Blocked` on any mismatch, not accepted evidence.

## Exact scalar Golden oracle and qualification

`PinnedAddWordOracle` is a typed, deterministic independent evaluator for
`uint sum = unchecked((uint)op1 + (uint)op2)`; result is a signed 32-bit
sign-extension to 64 bits. It does **not** invoke a `Func`, parse a method
name from JSON, load the Golden assembly or run arbitrary user code. It
refuses other selectors, widths, signedness profiles, stateful contracts,
noncanonical vector encodings or unsupported methods. The 22-case deterministic
vector set includes zero, +1, 32-bit wrap and sign boundary, negative values,
ignored high halves, and fixed SplitMix64 seed `4c3a9d0217f6b805`.
Input names `lhs`/`rhs` and output name `result` follow the current scalar
HWIR contract. Vectors are input stimuli, **not proof** of RTL behavior.

`PinnedAddWordOracleProvenanceGate` is independently instantiated. It refuses
attestation **unless** it is supplied an explicitly reviewed
`IIndependentBindingSourceVerifier` (P02 owner) that independently re-derives
the selected method, exact source/body/assembly/reference bytes, contract,
toolchain and target. It additionally checks the exact historical Git blob,
Roslyn v1 symbol fingerprint, matching PE metadata signature, PE→portable-PDB
CodeView ID, SHA-256 PDB document checksum and selected method's source
sequence point. A mere PDB filename, successful compiler exit, matching user
JSON, Bridge `Observed` delegate, SHA checksum or valid PE is insufficient.
The authority receipt is scope-specific; no verification stage or binding is
promoted by the gate itself.

**Important limitation:** a source map alone cannot prove compiled IL semantics.
The P02 verifier must independently establish trusted C# source/assembly and
owned method-body provenance. A compiler-built PE/PDB snapshot, independent
reconstruction and reviewed verifier are prerequisites to any GoldenVectors
attestation. Default configuration (no verifier) always returns
`null` → `HWV0620 Blocked`. The bridge-side `TrustedAddWordOracleV1`
remains `Observed`, not a qualified Golden oracle.

## Stateful / isolated execution status

No generic/stateful Golden host is installed in this slice. Logical cycles,
clock domain, reset polarity/priority, initial state and memory-side effects
are required by a future versioned stateful contract. Their absence is
`HWV1001 Blocked`, never inferred from a scalar method. Stateful Golden replay
needs a separately approved OS-isolated bounded host through the existing
ToolBridge (CW-INT-14), including timeout, cancellation, process-tree/memory
budgets and executable pins. Arbitrary in-process delegate hangs are disallowed
by the strict oracle type gate, not controlled with a fake timeout.

## Migration / integration

1. After CW-INT-03/04/05 has produced an actual source-bound session, inject its
   owner-managed paths and complete current closure file map through
   `VerificationSessionCapture`; use a fresh owned workspace per capture.
2. Construct `FrozenSessionVerificationMaterialProvider` and
   `PinnedAddWordOracle`; inject an independently reviewed P02
   `IIndependentBindingSourceVerifier` into
   `PinnedAddWordOracleProvenanceGate`. No default trust.
3. Pass these instances to the existing `HardwareVerificationLadder` DI
   constructor with an independently approved RTL simulator and external stage
   verifier/attestation gate. A missing simulator, verified PE/PDB, ToolBridge
   pin or native executable remains `Blocked`/`NotRun`.
4. Do not use this provider for stateful CPU sources or bypass the P02/P08
   accepted RTL gate. Candidate emission, independent functional acceptance,
   target observation and physical signoff remain four distinct decisions.

Existing `IVerificationMaterialProvider` and `IGoldenHardwareOracle`
interfaces are retained; legacy P06 fixture material without frozen fields is
supported. Existing v2 evidence schema is unchanged. New optional
`VerificationMaterial` frozen/pin fields are additive.

## QA and provenance

Dedicated existing regression project:

```bash
dotnet restore tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj
dotnet build tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj --no-build --no-restore -c Release
```

Cases include actual snapshot hashes and source restored byte-for-byte,
immutable replay of source/lock/HWIR/RTL/tool pins, sign-boundary and
high-half cases, wrong overload, PE/PDB absence, arbitrary injected oracle,
truncated/reordered vectors, stale lock, mutated original source and
cancellation. Existing P06 also covers fake formal PASS, mismatch witnesses,
RTL mutations, trace ordering and independent-tool refusal.

At authoring time the execution host has **no dotnet SDK**; no local exit=0
is asserted. GitHub Actions `cw-p06-verification` on the PR is the required
separate build/run gate; attach exact jobs, logs and SHA on completion.

**Downstream Blocked:** CW-INT-03 source/compilation facts current verification,
CW-INT-04 independently qualified PE/PDB/source closure,
CW-INT-05 Core-owned session injection, CW-INT-11 native RTL/formal/equivalence,
CW-INT-12 evidence promotion, CW-INT-13 full clocked CPU, CW-INT-14 OS
isolation, CW-INT-15/16 FPGA/ASIC. No full completion or `Verified` claim.

## Local bounded Golden evidence, 2026-11-21

From raw Golden `6946ccab9d888f7dae0a4d8e18480f436138acd9`, a separate process invoked the actual compiled AddWord MethodDef. The independent 8,292-vector comparison matched the Core HWIR evaluator and CIRCT native SystemVerilog under Icarus. The sign-extension mutation failed at vector 4. The candidate manifest links the exact RTL and waveform. [Artifact digests and reproduction](../../artifacts/processor-20261114/integration-20261121/addword/native-receipt.json).

The bounded native check exercises two-state combinational behavior on a finite vector set. P06 promotion, the trusted Bridge handoff and Processor-level stateful equivalence remain open. The same exact SDK rerun reproduced the software CSR-clear difference between active dirty sources and raw Golden. [Retire software divergence](../../artifacts/processor-20261114/integration-20261121/software-cycle-active-golden-exact/independent-csr-divergence.json).

## CW-R3 Csc closure sidecar gate, 2026-11-22

The qualified candidate composition now requires a separately pinned `csc-closure-profile.json`, audits it against the Core V2 closure, rechecks it before publication, and reports its candidate-only receipt. A synthetic CW-R3 fixture passed composition's sidecar gate and refused missing or rehashed false execution claims. [Fixture receipt and exact pins](../../artifacts/processor-20261114/cwr3-closure-sidecar-20261122/receipt.json). The sidecar is software input crosswalk only: it does not attest Csc execution, provenance, binding admission, Golden equivalence, RTL, or Processor behavior.

## Pinned Golden Csc task observation, 2026-11-22

The fixed Golden commit was built from a clean isolated TEMP clone using SDK 11.0.100-rc.2.26504.105. The forced Release rebuild succeeded and the live MSBuild logger recorded five successful Csc task events. [Receipt, raw task events, and build log](../../artifacts/processor-20261114/golden-pinned-csc-task-capture-20261122/receipt.json). This advances the evidence from project evaluation to successful MSBuild Csc tasks for that clean pinned checkout. It remains unqualified: no OS argv/cwd or read witness, no independently admitted Core closure, and no HWIR/RTL/stateful Processor verification is established.

## Windows Golden task-command projection, 2026-11-22

The Bridge projector preserved ordered tokens from the five pinned Golden MSBuild Csc events using Windows command-line parsing. The main project includes 1,104 source args, 180 references, 10 analyzers, 2 analyzer configs and 3 embedded inputs. [Receipt and negative cases](../../artifacts/processor-20261114/golden-pinned-csc-task-capture-20261122/projection-receipt.json). Working directory and actual OS argv remain unobserved; input reads, independent closure admission, and hardware verification remain unproven.

## Pinned Golden Linux Csc process observation, 2026-11-22

The same fixed Golden commit was cloned cleanly to TEMP and built on Ubuntu WSL with SDK `11.0.100-rc.2.26504.105`. The Windows PowerShell VMX projection-lineage verifier succeeded separately (manifest SHA-256 `839dfa9ac9c43f51c751104b8886ea8575fa12476fb196b7313a391afbf35724e`); the Linux build disabled only that Windows-shell MSBuild target. The Release build exited 0. The task logger recorded five successful project Csc events, including `HybridCPU_ISE.csproj`; OS tracing observed five `csc` execs and the main compiler's temporary response file open/unlink. The clone's tracked tree remained clean. [Receipt, raw task events, and logs](../../artifacts/processor-20261114/golden-linux-csc-observation-20261122/).

This is a local, unqualified cross-runtime observation. Linux task argv uses a temporary response file; its bytes were not retained, and the strace files remain in TEMP. This does not prove Windows production execution, fully captured compiler inputs, independently admitted closure, PE/PDB semantic equivalence, Companion facts, method graph, or hardware behavior. The earlier Windows pinned build remains the evidence for a successful Windows Csc task; neither observation is a trusted handoff.

### 2026-11-22 — pinned Golden response-file capture

A separate clean TEMP clone of Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9` was rebuilt on Ubuntu WSL with SDK `11.0.100-rc.2.26504.105` (Core HEAD `b5c44685197a40df99a4d48891120b12475c6ca5`; Bridge HEAD `e0fdfdebd537ecfbd67b5fd853940f061a5c41ae`; neither identifier claims these dirty working bytes are committed). The separate Windows PowerShell VMX lineage verifier succeeded, then only that Windows-shell MSBuild target was disabled in the Linux invocation. Exit 0, five successful task events, five captured response files, and clean tracked status before/after.

The main `HybridCPU_ISE.csproj` Csc task is cross-linked to Csc PID 676 by the exact response path in task interval/OS exec. Its response bytes are 124,246 bytes, SHA-256 `0c4cae5ac1aca2cdb6b6df1c7e7ab55fe98a773927760b568c563db3d0d17b74`; compiler exited 0. [Immutable task events, all five response files, main process trace, and hashes](../../artifacts/processor-20261114/golden-linux-csc-rsp-observation-20261122/receipt.json).

This remains an unqualified Linux observation: it does not prove Windows production execution, source/reference/analyzer bytes read by Csc, generator output closure, provenance admission, or hardware equivalence. The full 1,104-source Golden task remains outside RoslynCscProfileV2's supported subset.

### 2026-11-22 — Core compiler-source inventory vs binding roots

CW-R3 now permits a profile-bound `source` row to be a compiler-required source that is not itself an approved binding root. The main selected root remains checked against the approved manifest; `owned-body` rows still require independent call-graph ownership; `unselected` remains refused. The synthetic fixture includes `src/AdditionalCompilerInput.cs` as a compiler source outside the binding roots and passes the freshly rehashed `unselected`-role refusal plus existing fail-closed cases. [Build/run receipt](../../artifacts/processor-20261114/cwr3-additional-source-20261122-final/receipt.json), Core local HEAD `b5c44685197a40df99a4d48891120b12475c6ca5`.

This fixes composition semantics for multi-file compiler closures only. It does not lift production scale bounds or implement analyzer/source-generator replay; V2 still refuses the Golden analyzer/generator profile and independent closure remains unadmitted.

### 2026-11-22 — Csc source bytes reconstructed from process reads

The exact main response file names 1,104 distinct `.cs` inputs. A bounded audit of the Csc process/thread tree (`PID 676`, 67 trace files) reconstructed complete `read`/`pread64` buffers for all 1,104 paths: 8,978,960 bytes total. Each reconstructed digest matches the corresponding post-build byte in the clean pinned clone. The normalized response-file source path set equals the captured manifest set (1,104/1,104); the source archive and 67-thread trace archive were independently rechecked. [Receipt, source manifest, raw traces, reconstructed source archive, and validation](../../artifacts/processor-20261114/golden-linux-csc-source-read-observation-20261122/receipt.json).

This is still unqualified Linux evidence. It does not capture/reference-hash the 180 references, analyzers/configs, embedded inputs, or in-memory analyzer/generator outputs, and it is not a Core independent admission or trusted handoff. Windows production execution and all hardware/Processor gates remain open.
### 2026-11-22 — Generated-output replay join candidate

Core's `CscFullClosureCandidate` positive join accepted the pinned preflight, inventory, generated-output set, adjusted response and isolated replay receipt. It rehashed all 50 generated files (583,941 bytes) in the sealed snapshot, raw capture root and replay root. The run's 14 negative cases rejected stale pins, root overlap, missing response, extra files, entry/depth budget overflow, altered replay/sealed bytes, unlinked response claims, and an incomplete generated set. [Run receipt and outputs](../../artifacts/processor-20261114/csc-full-closure-candidate-20261122-current/receipt.json); Core HEAD `b5c44685197a40df99a4d48891120b12475c6ca5`; pinned Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`.

The join is explicitly `CandidateOnly`: current rehash is machine-bound and non-atomic. The receipt issuer, historical execution, complete compiler-input set, analyzer execution/ownership, independent admission and trusted handoff remain unestablished. This does not qualify the 180 metadata references or analyzer/config/embedded inputs and is not production execution proof.

### 2026-11-22 — Isolated Csc replay receipt recheck

The Core replay receipt verifier accepted the existing fresh-cloned-cwd replay receipt and rehashed 1,296 declared input paths plus 1,299 clone input paths. It confirmed 191 external-input hashes were unchanged across the recorded replay, and checked the recorded PE/PDB/refout and 50 generated-output identities. Build passed; all eight negative cases rejected stale pins, altered response/generated bytes, out-of-root and traversal paths, missing inputs and a reparse component. [Run evidence](../../artifacts/processor-20261114/csc-replay-receipt-verifier-20261122-current/receipt.json).

This verifier reads an existing receipt and current bytes; it does not run Csc. Receipt issuer and provenance remain unauthenticated, analyzer/generator filesystem side effects are not traced, original Csc execution is not established, and trusted admission remains `NotAdmitted`.

### 2026-11-22 — Windows task observation and cross-runtime source/IL comparison

The pinned Golden Windows Release build succeeded with five successful MSBuild Csc task events; tracked tree hash was unchanged. Main task arguments enumerate 1,104 source, 180 reference, 10 analyzer, 2 analyzer-config and 3 embedded inputs, without response-file tokens. Windows task source tokens were resolved against the build invocation project directory for a post-build current-file snapshot, not a Csc read-buffer capture. Windows and Linux source path sets match. Of 1,104 files, 1,102 byte hashes match and two generated files differ only by CRLF/LF; all normalized text matches. A same-commit Linux rebuild passed. [Run package](../../artifacts/processor-20261114/golden-windows-csc-task-observation-20261122/attempt-03/receipt.json).

PEReader comparison found 30,561 matching method keys with equal raw signature blobs, raw IL byte streams, and MethodAttributes/MethodImplAttributes flags across Linux/Windows outputs. It does not compare custom attributes, body headers, local signatures, exception regions, type/assembly metadata, or full PE/PDB semantics. Full PE/PDB hashes and the two SDK installations' `csc.dll` hashes differ. This is not OS-process/read-buffer evidence or independent Csc admission; external input bytes, analyzer side effects, trust and hardware verification remain open.

### 2026-11-22 — Windows Csc process and response bytes

A repeat clean pinned Golden Windows Release build captured five actual `csc.exe` processes by 35 ms `Win32_Process` polling. Each observed image path/SHA-256, PID/parent PID, OS command line and `@response` path is recorded; all five response files were copied while their processes were present and SHA-256 pinned. All five task events succeeded, build exit was 0, and the pinned tracked tree stayed `243a67c8ef462c1da2d1f06df9bee2c31508cb40`. [Process receipt and response files](../../artifacts/processor-20261114/golden-windows-csc-task-observation-20261122/attempt-05/receipt.json).

This closes the earlier gap that Windows evidence was task-only: actual Windows Csc process execution and response-file bytes were observed. WMI polling can miss short-lived processes; response copies do not prove what bytes Csc read, and all five response token lists match corresponding task command lines in order after output-token matching; this does not prove Csc read those bytes. No source/reference/analyzer read buffers, full input closure, trusted handoff, independent Core admission or hardware qualification is established.

### 2026-11-22 — Linux Csc non-source input read buffers

Extended the existing pinned Linux Csc thread-trace reconstruction using the exact main response (`0c4cae5a…d0d17b74`) and trace archive. The response parser identified 196 distinct non-source filesystem inputs; all 196 were observed opened in the 67-thread Csc trace tree. Full `read`/`pread64` buffers matched post-build pinned bytes for 180 inputs totaling 5,338,258 bytes: 178 references, one analyzer config, and one embedded generated source. The other 16 were incomplete: all 10 analyzers, one analyzer config, two embedded sources, two references, and SourceLink. [Receipt, detailed audit and captured bytes](../../artifacts/processor-20261114/golden-linux-csc-input-read-closure-20261122/receipt.json).

This advances but does not close compiler-input evidence. Analyzer DLLs and remaining inputs were not fully reconstructed from read buffers; mapped or truncated content is not claimed. No generator side-effect closure, Windows parity for reads, independent Core admission, trusted handoff, or hardware/Processor result is established.

Verifier `verify-closure-capture.ps1` passed 207 checks over pinned identity, response/trace hashes, all 196 current input paths, the 180 staged read captures and receipt-pinned artifact files; see `verification.json`.

### 2026-11-22 — Linux Csc analyzer mapping observation

A fresh clean pinned Golden Linux Release build succeeded (Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`, tree `243a67c8ef462c1da2d1f06df9bee2c31508cb40`, Ubuntu WSL SDK `11.0.100-rc.2.26504.105`), with five successful Csc tasks and no tracked changes. Expanded strace capture reconstructed and matched read buffers for 186/196 distinct non-source inputs (6,802,994 bytes), including all references, embeds, analyzer configs and SourceLink. The 10 remaining analyzers each had a successful full-length offset-zero `PROT_READ` mmap event; this does not prove mapped contents or page faults, and no analyzer read buffer is complete. At initial packaging, the current response bytes were not separately captured; the subsequent trace-read reconstruction below supersedes that limitation. [Parent receipt](../../artifacts/processor-20261114/golden-linux-csc-input-mmap-observation-20261122/receipt.json), SHA-256 `a2a995888080e1351e44fed6102d38f4d7eb06f2bdd6c819fe415c576d3200d9`; its local verifier passed 218 checks. Linux only, unqualified: side effects, Windows parity, Core admission, trusted handoff and hardware verification remain open.

### 2026-11-22 — analyzer file image snapshot

The 10 analyzer DLL paths from Csc PID 705's trace were copied into a separate artifact. Each copy matched its path's post-build SHA-256 in the pinned mmap report; source files were hashed before and after copying and did not change during this snapshot. The verifier pins the parent capture/report, maps each image by exact path/order/length/hash, and passed 10/10. [Receipt and images](../../artifacts/processor-20261114/golden-linux-csc-analyzer-images-20261122/receipt.json), SHA-256 `c3b4a3527b24cd686d560a7a665e8fc08f8d4cad884b31e6efe2e68af95fe859`. This does not prove Csc page faults or consumed contents; analyzer output/side effects, trust, independent admission and hardware verification remain open.

### 2026-11-22 — current response read-buffer reconstruction

The original main Csc response file was recovered from 33 `pread64` buffers in the same PID 705 raw trace. The reconstructed 124,246 bytes hash to `0c4cae5ac1aca2cdb6b6df1c7e7ab55fe98a773927760b568c563db3d0d17b74`, exactly matching the successful task's ordered-argument crosswalk and the 196-path opened-input audit. The verifier replays byte reconstruction from the pinned trace and passed seven checks. [Receipt and bytes](../../artifacts/processor-20261114/golden-linux-csc-response-read-capture-20261122/receipt.json), SHA-256 `611ef88544589e016dd7a2ae00a7fcf592ff62c08a7ce7516fb122b36fe8c10a`. This closes current-response byte capture for this Linux invocation only; Windows parity, analyzer page faults/output/side effects, independent admission, trust and hardware proof remain open.


### Bridge fixture regression pointer — 2026-11-22

Current Bridge segmented capture/staging suite passed 148 tests, skipped 6 symlink-dependent cases, exit 0; see [pinned run receipt](../../artifacts/processor-20261114/bridge-hbint02-regression-20261122/receipt.json) and [log](../../artifacts/processor-20261114/bridge-hbint02-regression-20261122/unittest.log). Fixture-only. Windows attempt-05 response copies are candidate transport evidence and do not establish Csc read buffers or Core admission.


### Windows task/RSP candidate transport pointer — 2026-11-22

Attempt-05 is now represented by the unqualified [`bundle receipt`](../../artifacts/processor-20261114/windows-csc-task-rsp-bundle-20261122/receipt.json), SHA-256 `49e2a25351a8c68e25364352afd6f2cb20373ad8464c50fda492618a536700cf`. It binds the copied RSP and process/task crosswalk, not compiler reads. Current Bridge suite receipt [`f98174ccbb5f91e3889b720492d09f7e12f8a8bdf5a751850e29253b0d11b199`](../../artifacts/processor-20261114/bridge-hbint02-adapter-discovery-20261122/receipt.json) includes adapter mutation tests. Core staging/independent admission and trust remain open.
