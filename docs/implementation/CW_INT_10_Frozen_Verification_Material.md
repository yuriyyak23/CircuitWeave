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

### Pinned Golden MSBuild task execution — 2026-11-23

An isolated TEMP checkout was fetched and checked out at the pinned Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9` (tree `243a67c8ef462c1da2d1f06df9bee2c31508cb40`). Tracked files were clean after the run; `ScalarAluOps.cs` remained SHA-256 `b104f577ff45282b378694cdcce1b7ed1fd8fada08703d18b8e30d208944ceed`. `dotnet restore` and a Release `dotnet build --no-restore --verbosity diagnostic /bl:...` succeeded with 45 warnings and zero errors.

The checkout's `global.json` pins `11.0.100-rc.2.26504.105` (file SHA-256 `a1dccf4f62bcfd681dbdca5f142beb27c5145edf6129a18eba3349438fce5216`), but the installed SDK used was `11.0.100`. The primary Csc invocation was captured in `main-csc-line.txt` (artifact SHA-256 `0f776567e585538b0a80973a71476ad166caf21097b3fff0e58fc68d4de707c1`; 1,323 whitespace tokens). It had `/out` and `/refout`, and no `/win32res` or `/resource`. The observed PE/PDB/refout hashes are in the machine receipt. PE/PDB differ from the retained historical output pair, so this run is not a reproduction of the pinned-toolchain baseline. A separate resource output is absent for this invocation; do not require or invent resource bytes for this observed case.

Receipt: [pinned task execution](../../artifacts/processor-20261114/golden-pinned-task-execution-20261123/receipt-pinned-task-execution.json), SHA-256 `efaa5a4da293a7f93b8a8df71dd4dd8225dd98d3e55f0fa89cefc88e5ecd42c3`. This establishes local MSBuild/Csc execution against pinned source bytes under a different SDK. It does not establish pinned SDK execution, complete input custody (references/analyzers/config/embedded inputs), independent Core re-emission/admission, trusted handoff, or hardware behavior. Integration remains INCOMPLETE.

### Exact pinned SDK rerun — 2026-11-23 correction

The exact SDK `11.0.100-rc.2.26504.105` was installed under TEMP and the same pinned Golden commit was restored and built successfully (45 warnings, zero errors). This supersedes the earlier implication that the SDK mismatch alone explained the PE/PDB difference: PE/PDB still do not match the retained historical pair under the exact pinned SDK, while refout SHA-256 `561c94bd965e725327f154931a5536f08af1defae24c3635c8d03f5141c6382a` matches the earlier response-audited candidate. Cause of the PE/PDB mismatch is not established. The Csc invocation again had no `/win32res` or `/resource` switch. Receipt [exact pinned SDK task execution](../../artifacts/processor-20261114/golden-pinned-task-execution-20261123/receipt-pinned-sdk-rc2.json), SHA-256 `$h`. This is genuine local execution on the pinned source/toolchain; provenance custody, independent Core admission, trusted handoff and hardware qualification remain open.

### Exact-SDK output comparison — 2026-11-23

The exact pinned SDK build's PE differs byte-for-byte from the retained historical PE, but the independent method comparator found all 30,561 method definitions on both sides, no missing methods, no method body differences, and no raw signature/flags differences. Its stated limits exclude much PE metadata, attributes, references, and hardware behavior. PDB analysis found 1,154 documents on each side: zero exact absolute-path matches, 1,104 common relative source paths with matching checksums, and 50 unmatched generated-document paths on each side whose checksums match across sets. The generated PDB roots differ (`cw-golden-gen-snapshot` vs the new checkout's `obj` root); this supports path-root influence but does not prove it is the sole reason for full PE/PDB hash mismatch. Receipt [output semantic comparison](../../artifacts/processor-20261114/golden-output-semantic-compare-rc2-20261123/receipt.json), SHA-256 `236f8362e08c8c5a2a2e21b66d1d282a91056f0dcf3a9867c6564a5ed9ba2069`. No full artifact equivalence or admission is claimed.

### AddWord local exact-blob smoke — 2026-11-23

Reproducible local command used a detached clean Core worktree at `23c01bf5baeb1377a1317e2523a25f96713a1c75`, SDK `11.0.100`, pinned Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`, and SHA-256 `f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe` canonical Git-blob bytes. Restore and Release build succeeded; smoke passed 8,292 C# oracle/HWIR vectors per operation for AddWord/SubWord/MultiplyWord. Receipt `artifacts/processor-20261114/addword-deps-repro-20261123/receipt-addword-local.json`, SHA-256 `b5e772383242f09166b987c510d71d2d585995b47a896f788f5b4d109f21fc01`. This does not qualify RTL, simulation, owner-approved scope, hosted workflow or Processor equivalence.

### 2026-11-23 — V3 CLI transport and direct Csc argv replay

The Core CLI Release build passed with 0 warnings/errors. Bridge V3 importer tests passed 18 positive/negative checks. A deliberately partial V3 CLI invocation exited 2, but hit the global externally-pinned-options guard before the V3-specific all-or-none guard; therefore this is only a generic fail-closed parser result. V3 still returns candidate-only transport audit and does not enter CWR3 execution, stage publication, replay, or admission. Receipt: `artifacts/processor-20261114/cwr3-v3-cli-transport-20261123/receipt.json` (SHA-256 `64f11adf81dfc78bbc5ce3665d416e664d1d0394102a905b2687067ebe0e5b95`).

The captured primary Csc argv was replayed directly from a response file with the exact pinned SDK compiler and the original isolated Golden input paths. Refout matched the pinned-SDK MSBuild output (`561c94bd…`); PE and PDB differed (`cc5f91f5…`, `ff6cf7a4…`). Cause remains not established. This narrows the byte-level discrepancy to output contexts beyond refout, but does not establish deterministic provenance, trusted handoff, or independent admission. Matrix: `artifacts/processor-20261114/integration-20261121/integration-matrix.json` SHA-256 `a4f16969f31068c8d86c5fdfd11c9c7311908317fa7130221ef2d76c7a2edd8e`.

CLI guard follow-up: partial V3 options now hit the V3-specific all-or-none guard before the general required-pins guard. Rebuild passed with 21 existing warnings and 0 errors; probe exited 2 with the expected V3 diagnostic. Receipt and matrix updated accordingly.

Guard diagnostic follow-up (2026-11-23): partial V3 option sets are checked before general required pins. The CLI now reports the V3 all-or-none refusal and exits 2; rebuild had 21 existing warnings and 0 errors. Updated receipt SHA-256: `a62172b39c2cec2dfd645b8b47e83194dc5ba11ae06b8ec5333d36fe9e3b2abf`; matrix SHA-256: `3f45be0ccf131a06a3e6906b57657a03a901e966400a5b11275b6bab613cced5`.

### 2026-11-23 — V3 cross-import linkage fixture

Added a synthetic end-to-end fixture that imports V2 inputs and V3 output supplement, constructs Csc closure/generated-order/profile contracts, and calls `AuditBindingsV3`. The positive join retains `CandidateOnly`, `IndependentReplay=NotRun`, execution/provenance `NotEstablished`, and `Admission=NotAdmitted`. Four cross-binding mutations refuse: a different V2 base closure, changed generated-order binding, refout path drift, and a captured-resource claim absent from imported output rows. Full fixture build (`--no-incremental`) passed with 1,076 existing warnings and zero errors; run passed 23 checks. Receipt `artifacts/processor-20261114/cwr3-v3-cross-import-linkage-20261123/receipt.json`, SHA-256 `fb4c7cd16aa4cae733beb9c4514a9bdda2a46ec0fdb037f1d41fb066cb91c0f6`. These are synthetic transport/profile checks, not a Golden replay or independent admission. Updated matrix SHA-256: `ae87b07b86ff2410658a9adf98a21346f94e0ffb93b384680e15d11cd0dc4ddd`.

### 2026-11-23 — V3 CWR3 CLI transport regression

A test-only synthetic package now invokes the public `QualifiedBridgeCandidatePipeline.RunAsync` command handler with complete V2/V3 pins, a V2 Csc closure, generated-source order, an emitted test PE/portable PDB, refout, and structural witness. The valid candidate reports `cwr3Composition=NotRun`, replay `NotRun`, execution/provenance/task witness `NotEstablished`, and admission `NotAdmitted`; it exits 2 before stage/session creation. A changed witness pin also fails closed before the report and writes no stage/session artifact. Full Release build passed with 2,877 existing warnings, zero errors; 9 assertions passed. Receipt `artifacts/processor-20261114/cwr3-v3-cli-integration-20261123/receipt.json`, SHA-256 `d9780ddbf486019c014930e082903680e2a047345db9ec16927debdef784e575`. The invocation is in-process through the CLI handler and uses synthetic inputs; it is not a process-authenticated or Golden replay. Matrix SHA-256 `4d5c6d362b916514df2da96253effa58443c265cb83ff8c12278eee008c959db`.

### 2026-11-23 — corrected Csc re-emission inputs; raw response bytes remain missing

The prior Core diagnostic replay incorrectly added all 50 generator outputs to `EmbeddedText`. A corrected replay embeds only the three task-captured `embedded` rows, quotes the comma-bearing `/embed` token before Roslyn command-line parsing, and repeats deterministically. It emits 1,104 source trees + 50 generated trees against 180 references; all 1,154 PDB document paths/order match the independent generated-order manifest and captured PDB, but byte hashes still differ (captured PE/PDB `1ed30367…7b2859` / `164f6a91…f718a`; replay `9b6b8396…3d9c19` / `46bca6d9…efab8d`). No resource was supplied and analyzers were not executed.

This recheck also found that the retained primary Csc argv is a `CommandLineToArgvW`/whitespace projection, not the original response-file bytes: the recorded `.rsp` is absent, although its former path, length and SHA are retained. The comma in one `/embed` path loses quoting in the token projection; parsing it unquoted yields four embed entries instead of the three task-captured rows. Quote restoration is a reconstruction from the captured row, not evidence of the original response syntax. Therefore prior “direct exact Csc argv replay” wording is narrowed to a reconstructed argument replay. Receipt `artifacts/processor-20261114/golden-driver-order-replay-embedded-inputs-only-20261123/receipt.json`, SHA-256 `e0e2639804acbf84243670d4d95c4db40dab088e6e097abf32a1136e8aea12b8`. Matrix SHA-256 `d2744371dc3c29e476d67ea5ce142d4b179faf8b888956efbd8da78c54935d20`.

Closure needs an immutable capture of the actual primary task response bytes/quoting and all effective emit/resource parameters from the pinned run, followed by bounded Core re-emission that matches PE, PDB and refout exactly. Until then, replay/admission stay NotEstablished/NotAdmitted.

### Correction — capture-v2 response and direct output evidence supersede the missing-RSP note

The previous 2026-11-23 note that primary response bytes were missing referred to a separate older attempt. Current capture-v2 stores raw response files in the persistent bundle and records launch cwd plus exact Csc/task crosswalk. Producer revalidation passed for 2,218 rows / 86,594,404 bytes. A separate exact-pinned-SDK rebuild in the same isolated source/generated-root setup matched all 44 instrumented PE/PDB outputs (zero changed hashes); see golden-windows-csc-capture-20261122/validation-v2.json (SHA-256 92957dd3509d4898022ea94b69f3ceb6b839643dd7c4a5655139b6319b3c83bc) and golden-windows-csc-cwd-observation-20261122/retry-12-direct-short-gen/comparison.json (SHA-256 91b79d9852bf03c7a144e2ef403a392767fb8335386d6bd90b84eddd91f2732f). It remains unqualified local software evidence: Csc read/consumption is not proven, analyzer-side-effect closure and Core trusted admission are open, and no hardware equivalence follows.
### Linux Csc replay preflight — 2026-11-23

Before replay, a pinned-clone path snapshot matched all 1,104/1,104 current source-file hashes against the captured source inventory and 192/196 current non-source hashes against the post-build observation. Four current generated inputs differ: `HybridCPU_ISE.GeneratedMSBuildEditorConfig.editorconfig`, `HybridCPU_ISE.GlobalUsings.g.cs`, `HybridCPU_ISE.AssemblyInfo.cs`, and `HybridCPU_ISE.sourcelink.json`. Their task-time read buffers are among the incomplete capture; overall 16 non-source task-time buffers remain unreconstructed. Snapshot `artifacts/processor-20261114/linux-csc-replay-candidate-20261123/input-snapshot.json`, SHA-256 `0c774572bb8e5a8d4c4b16f769245ac8e5e8fb2466b7513009de2299dfb1fd1e`; matrix now records the exact per-path expected/current hashes. No replay was run because supplying current or reconstructed bytes would not establish the original task inputs. Clear this blocker by recovering and hashing all 16 task-time buffers, checking complete ordered response bytes, then running the Csc replay in the bounded no-network read-only sandbox and comparing PE/PDB/refout hashes. Integration remains INCOMPLETE.
### Roslyn sandbox result trust state — 2026-11-23

The Core sandbox validation DTO now exposes `EvidenceLevel=StructuralOnly`, `Execution=NotEstablished`, and `Admission=NotAdmitted` as fixed properties. This makes the non-authoritative status explicit even when a hostile generator forges the stdout frame and the host accepts a structurally valid payload. The Windows and isolated Linux contract fixtures each passed 23 assertions. The Linux worker Release build passed with zero warnings/errors on the exact RC2 Linux SDK; the Windows worker Release build passed with zero warnings/errors under SDK 11.0.100. The root-WSL native Linux harness passed 14 isolation and fail-closed assertions against the current worker, including a generated syntax-error refusal; a forged frame remains `StructuralOnly` / `NotEstablished` / `NotAdmitted`. The worker calls `RunGeneratorsAndUpdateCompilation`, checks updated-compilation diagnostics, and verifies its generated-tree count before returning candidate bytes. Receipt `artifacts/processor-20261114/roslyn-sandbox-explicit-status-20261123/receipt.json`, SHA-256 `12b69a7aef640ef67d86a75277534bfa6bc56fa304bfa05fdc465cc1b9e286fe`. This does not authenticate GeneratorDriver completion or admit sources. The next Core-owned slice needs a strict resolved profile joined to staged V2 rows: exact ordered sources/references/analyzers, analyzer-config and additional-file bytes/paths, source encoding/checksum, and parse/compilation options. CWR3 must remain fail-closed pending independent Csc replay and trusted admission. Integration remains INCOMPLETE.
### 2026-11-24 — full staged Roslyn candidate attempt and sandbox regression

The v3 Core request mapped the staged closure (1,104 sources, 180 references, 10 analyzers, 2 analyzer configs, 3 embedded payloads; 50 captured generated witnesses / 583,941 bytes). Full replay exited 137 at `generator-init-009-analyzer-009-start` while initializing `System.Text.RegularExpressions.Generator.dll` (SHA-256 `6aa28cedb646031e736e494575bb1e1e688bc7287916fdc58705dfea09d7467d`). The supervisor attached the cgroup, reaped descendants and enforced output bounds; worker completion and generated output were absent. Cause of exit 137 is not established. The candidate remains refused, `StructuralOnly`, `Execution=NotEstablished`, `Provenance=NotEstablished`, and `Admission=NotAdmitted`.

After the latest worker and blob changes, Roslyn sandbox contract tests passed 30 assertions. Native WSL Linux sandbox tests passed 21 assertions with computed pins Roslyn `1f0be51ee42a3401cd64d3d63ab4666799de08c57319eb160c6c3df1de9d73c`, runtime `8d078080fc1edb3c42bed4857ab5506def705327b5cff6b53f6f8ceb89e313c4`, driver `fdb3d94b9acb4044edd67315736b99c156472f24a1d74ac9f1b7204ea6baf13e`. Those are isolated fixture/security regressions, not full-candidate completion or output authentication. Detailed evidence and next conditions: [replay follow-up](../../artifacts/processor-20261114/csc-candidate-generator-replay-20261124/replay-followup-20261124.md). Integration remains INCOMPLETE.

#### Correction — 2026-11-24 kernel-confirmed resource cause

Kernel journal records for the full replay show the worker killed by cgroup OOM at an effective 262,144 kB limit, despite the request's 4 GiB setting; the hidden WSL/distro ancestor is outside the visible delegated mount. Removing retained analyzer-image byte arrays did not lower the full replay enough: the 03:41:04 worker was OOM-killed at the same ceiling. An ordinal-9-only diagnostic retaining all 1,104 captured sources also exited 137 during init, with no correlated kernel OOM record. It is diagnostic-only and inconclusive. Exact log evidence, hashes, sampled memory and the cgroup-owner blocker are in the replay follow-up. Do not label the analyzer itself defective or rerun the unchanged full request. Integration remains INCOMPLETE.

### 2026-11-24 — P02 source verifier and P06 oracle provenance wiring audit

Read-only audit of current Core working bytes at HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75` (dirty tree; no source edits). `QualifiedBridgeCandidatePipeline` constructs `RoslynIndependentBindingSourceVerifier(capture)`, uses it to independently capture each selected binding closure, resolves locks, replays those checks in `CheckLive`, then calls `ProductionCompilerComposition.CreateQualified(inputs, verifier)`. `ProductionCompilerComposition` passes the verifier only to `HardwareBindingResolver`; it constructs `HardwareVerificationLadder()` without a material provider, Golden oracle, simulator, independent tool or oracle provenance gate. Thus P02 source/closure qualification is available in this candidate path, while P06 intentionally remains blocked. `PinnedAddWordOracleProvenanceGate` also requires an injected `IIndependentBindingSourceVerifier`; absent verifier returns null/HWV0620. Its implementation verifies the P02 closure bytes and PE/PDB map, so removing that requirement or relying on hashes would weaken fail-closed authority and was rejected.

No production source was changed and no new test was run: this was a wiring audit, not an implementation. The existing AddWord current-Core receipt proves bounded native vectors only and is not an owner-approved source admission or trusted receipt. Exact closure condition: an authorized Core-owned session/material producer must provide immutable source, lock, HWIR, RTL, Golden PE/PDB and closure files after actual candidate RTL exists; the same independently constructed verifier must be supplied to the AddWord provenance gate; qualified native simulation, formal and signed independent stage attestations must then run on those pinned bytes. Until those providers and evidence exist, P06 stays Blocked and integration stays INCOMPLETE. Audit receipt: `artifacts/processor-20261114/p02-p06-addword-wiring-audit-20261124/receipt.json`.

### 2026-11-24 — AddWord source-model formal comparison

Yosys 0.52 SAT proved the current-Core CIRCT AddWord RTL equivalent to a separately authored direct bit-vector translation of the pinned Golden `ScalarAluOps.AddWord` (raw Git blob `c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc`, source SHA-256 `f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe`, actual Golden PE MethodDef `0x06001837`). All 128 two-state input bits were unconstrained; no mismatch model exists. A zero-extension mutation produced a SAT counterexample at `op1=op2=0x0000000040000000`, where the source model sign-extends `0x80000000` and the mutant does not. Receipt: `artifacts/processor-20261114/addword-current-core-20261124/formal-source-model/formal-receipt.json`, SHA-256 `119df27f30b686fdfc219d06ba982905513b8e56152c8968de8e600b48010636`.

This is a bounded combinational source-model proof, not a qualified independent C#-to-RTL translation or P06 authority. AddWord remains CandidateOnly/NotAdmitted; no trusted handoff or Processor/stateful claim. Integration remains INCOMPLETE.

### 2026-11-24 — SubWord current-Core native/formal recheck

Current dirty Core HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75` rebuilt SubWord from raw Golden blob `c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc` and executed actual pinned Golden PE `dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0`, MethodDef `0x06001835`, MVID `0c68887d-128e-4a50-add2-d38aafc99d72`. The 8,292 freshly generated ordered PE outputs matched the archived vector records; current Core HWIR and CIRCT/Icarus RTL matched all vectors. Yosys SAT proved the RTL equivalent to a direct pinned-source subtraction/sign-extension bit-vector model for all 128 two-state input bits. The zero-extension mutant failed native vector 1 and produced a formal counterexample. Receipt: `artifacts/processor-20261114/subword-current-core-20261124/receipt.json`, SHA-256 `3832ee093fdc852af96e6c05a9b865aca8dc28bd3942d5b1dd4046ec28fa654a`.

CandidateOnly/NotAdmitted: current dirty Core, hand-authored source model, and bounded scalar scope; no P06 authority, trusted handoff, stateful Processor claim, or Studio qualification. Integration remains INCOMPLETE.

### 2026-11-24 — MultiplyWord current-Core native/formal recheck

The current dirty Core harness build compiled MultiplyWord from the pinned raw Golden blob. It executed Golden PE MethodDef `0x06001836` from PE SHA-256 `dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0` (MVID `0c68887d-128e-4a50-add2-d38aafc99d72`). Fresh output rows matched all 8,292 archived ordered Golden vectors; Core HWIR and CIRCT/Icarus RTL each matched those outputs. Yosys SAT proved current RTL against a direct modulo-32 multiplication and sign-extension model of the pinned method for all 128 two-state input bits; a zero-extension mutation failed native vector 14. The bounded Core harness uses a custom wrap multiply evaluator because the stock evaluator still rejects `mul` (HWV0502). Receipt: `artifacts/processor-20261114/multiplyword-current-core-20261124/receipt.json`, SHA-256 `015b9fe93d14bddbaf34b18c678c97199051b1192d8f61ba8a2c801d01c4032c`.

CandidateOnly/NotAdmitted: no independent C#-to-RTL authority, P06 attestation, trusted handoff, owner approval, stateful Processor claim, or Studio qualification. Integration remains INCOMPLETE.

### 2026-11-24 — cgroup-v2 effective budget and receipt v2 fail-closed hardening

The Linux sandbox previously attested only child cgroup controls. Core now parses unified `/proc/self/cgroup` membership and cgroup2 mountinfo into a unique visible ancestor chain, decodes mountinfo escapes, and explicitly treats mountinfo root `/` as insufficient proof that host ancestors are visible. A pure reducer computes the minimum CPU quota ratio, memory.max and pids.max over ordered visible samples plus an externally host-pinned hidden-ancestor sample. Before launch, the host requires a fresh SHA-pinned attestation bound to host id, cgroup namespace, mount root/point and delegated root; it must cover hidden ancestors, declare an exclusive budget, provide finite caps, and remain valid through the requested runtime plus cleanup. After descendant reaping, it rechecks the attestation, visible hierarchy digest and OOM-kill counters. Receipt v2 reports hierarchy completeness/digest, attestation SHA, effective limits and child memory.current; the Core structural verifier refuses missing/incomplete/drifted evidence.

Portable tests passed: hierarchy/attestation 22, effective-limit reduction 15, and sandbox receipt contracts 39. Full `CircuitWeave.slnx` Release build passed with 0 errors and 3,041 warnings (log SHA-256 `0546fdaf61acaf7df303999484ddbb0bfc8003f7a85e23a3a98c5c6788b8d104`). Receipt: `artifacts/processor-20261114/cgroup-effective-budget-v2-20261124/receipt.json`, SHA-256 `5c5ef2e66dd28cbcf219ec1cccef528913d63acd13807c8dd23042501338f9ff`; current matrix SHA-256 `0b867fc5235c307b8805649155b54b2f1602259cf707f7e2f139d634d696a9c6`.

Native Linux qualification and CWR3 replay were not run: current WSL has `/proc/self/cgroup=0::/non-systemd`, a cgroup2 mount with visible root `/`, but no host-budget attestation variables; `dotnet` is not available on WSL PATH. No host budget was raised or freshly attested. The previously observed 256 MiB ancestor remains prior evidence, not a new measurement. Positive receipt, trusted admission and integration completion remain unestablished. Closure requires the WSL/distro owner to provide a fresh externally verified exclusive budget attestation pinned in host deployment configuration and a reviewed Linux runtime for native replay.

### 2026-11-24 bounded scalar candidate recheck

Core added a PE-backed recheck of the saved CLMUL and high-multiply candidate RTL: actual pinned PE MethodDef `0x06001841` matched 346,336 and 359,488 vectors respectively, and Icarus passed every PE-output vector. Receipt SHA-256 `21f80eb602eaf8fae614890ba624ef10273e46ab6228dff793ffa08f76821e32`. This requalifies only saved combinational candidate artifacts; RTL was not regenerated in this turn, commit reachability is inherited, and neither P06/trusted admission nor Processor lifecycle is established. Integration remains INCOMPLETE.

### 2026-11-24 scalar ALU PE/RTL recheck

Core's actual-pinned-PE `ScalarAluOps.Compute` outputs now match the saved candidate RTL across CLMUL-family (346,336), high multiply (359,488), signed/unsigned word remainder (377,024), and wide DIV/DIVU/REMU (372,640) corpora; Icarus passed all rows, and a result-XOR mutation was rejected. Receipt SHA-256 `77ee371e8be08c64a0d8430ec76032b464c8afdcc2a50fa94e57bb2a17782ac7`. RTL was carried forward, not regenerated in this turn; the REM overflow sideband is not an architectural trap proof. Golden commit reachability is inherited. No admission/P06/trusted handoff or full Processor proof; integration remains INCOMPLETE.


### 2026-11-24 — Csc re-emission profile mapping audit

Core added `CscReemitProfileAuditV1`, a strict candidate-only classifier for ordered Csc argv and byte-pinned input rows. Nineteen synthetic assertions passed. The real pinned Core V4 fixture also mapped all 1,299 Csc command tokens and 2,168 file input rows to a `CandidateOnly / MappingOnly` profile; the raw SDK analyzer argv retains `..` segments but is not used as a filesystem path, while pinned Core logical and sandbox paths remain traversal-checked. Full Release solution build passed with 0 warnings and 0 errors. Receipt: `artifacts/processor-20261114/csc-reemit-profile-audit-20261124/receipt.json`, SHA-256 `317d28cc6aef631f5b8e5b331f72a1e9453a3f7afddee745616f094b79313c38`.

The profile compares emitter options with the Csc generator crosswalk and checks ordered input bindings, output/refout/debug options, duplicates, paths, lengths, and SHA-256. `/pathmap` remains refused because the crosswalk does not model it; signing, resource/Win32/native/subsystem/base-address/module/main/platform options, separate `/pdb:` semantics, and unknown options also refuse. This audit is not connected to `QualifiedBridgeCandidatePipeline` and does not call `CSharpCompilation.Emit`. The pinned V4 suite passed 15 checks but still stopped before CWR3 composition; execution and independent replay are NotRun, composition is unauthorized, and admission is NotAdmitted. Integration remains INCOMPLETE. Matrix SHA-256 `25f89adc649ebbf70be3bb9aa68e7d766a361106dcae2c154114f1d45818d2a3`.


### 2026-11-24 — High-multiply formal attempt

A Yosys SAT attempt compared the saved MULH/MULHU/MULHSU RTL against a direct 128-bit signed/unsigned product model derived from the pinned `ScalarAluOps.Compute` cases. The exact saved candidate RTL SHA-256 is `f344577d9651093faa0d7b5a9385cdb2c31c24de94f5797734e9c0192318e0fc`; its earlier actual Golden PE + Icarus finite-vector check passed 359,488/359,488 rows, but this RTL was not regenerated in this turn. The combined SAT solve built 307,092 variables / 914,857 clauses and produced no result after approximately 9m38s; an isolated MULH attempt built 260,200 variables / 775,365 clauses and likewise produced no result after approximately 3m. Both processes were stopped without claiming proof; the mutation negative control was prepared but not run. Attempt receipt: `artifacts/processor-20261114/highmul-current-core-formal-20261124/attempt-receipt.json`, SHA-256 `02c63f26bb0348e7ae22a8ebae27bca53676a37789f5eae8f268729ce35bcd2b`.

This remains unproven and CandidateOnly. Next closure requires a bit-vector solver or partitioned source-derived proof that finishes and rejects the result-bit mutation. No P06, trusted admission, or full Processor scope follows. The integration matrix SHA-256 is `25f89adc649ebbf70be3bb9aa68e7d766a361106dcae2c154114f1d45818d2a3`; integration remains INCOMPLETE.


### 2026-11-24 — High-multiply split-product formal proof

The earlier direct 128-bit multiplication miter timed out, so the source model was rewritten from the pinned `Int128`/`UInt128` cases into four 32×32 partial products plus the mathematically derived carry and signed corrections. Yosys 0.52 then proved MULH/MULHU/MULHSU equivalent for all 128 two-state input bits: 106,994 SAT variables, 314,867 clauses, `SAT proof finished - no model found: SUCCESS`. A scalar_mulh result-bit XOR mutant was rejected with a concrete counterexample. [Formal receipt](../../artifacts/processor-20261114/highmul-current-core-formal-20261124/formal-receipt.json), SHA-256 `4b7d0854208c212c92414d5ef58757b6b864ef82da77d7fb370f07cf02865878`; positive log `split-model-yosys-sat.log`, negative log `split-model-mutant-counterexample.log`.

The candidate RTL SHA-256 remains `f344577d9651093faa0d7b5a9385cdb2c31c24de94f5797734e9c0192318e0fc`; it was carried forward, not regenerated in this turn. Prior actual Golden PE + Icarus evidence matched 359,488 finite vectors, but commit reachability is inherited. Formal equivalence is only against a separately authored source-derived bit-vector model; no independent C#-to-RTL authority, P06, trusted admission, or Processor lifecycle is established. Integration remains INCOMPLETE. Current matrix SHA-256 `25f89adc649ebbf70be3bb9aa68e7d766a361106dcae2c154114f1d45818d2a3`.


### 2026-11-24 — Release import graph tuple recheck

A direct audit corrected the earlier mismatch conclusion for the current v6 dispatch bundle: its `source-capture.json` SHA-256 `5355938f42025ba63801677e9f226a3a39ca40f57d3f301e482084404f8a366c`, `project-graph.json` SHA-256 `99124e360b82634952ebe7a7bccc57f91296ba20d5fef6f30730699b53915ae9`, and `matched-release-imports.json` SHA-256 `9bb54ebc9894d85a8a184fc2a2f06ffda65a87067b34dda2b8676f50140e0c44` agree. Semantic inventory SHA-256 `64440e5c55bfb24a66a482e577174eeb2f59ef1a7e5d4b663e873c8a22c67a7c` and crosscheck SHA-256 `dc4e5dfdf767405b6f76bc1586c0c594a039ba141468c09af5e45a5f16676ffd` bind the same capture/graph and replay. This confirms internal consistency of the existing Release bundle; it does not make its dirty Golden inputs equivalent to pinned commit bytes.

Exact fresh CLI reproduction remains incomplete: v6 does not retain the original binding manifest, working-source file, enum-source file, or exact imports-collector command/log. No regenerated artifact is claimed from this audit. Current integration matrix SHA-256 `25f89adc649ebbf70be3bb9aa68e7d766a361106dcae2c154114f1d45818d2a3`; status INCOMPLETE.
