# CW-INT-14 — approved native EDA launch security review (partial, fail-closed)

**Date:** 2026-11-19. **Owner:** CircuitWeave ToolBridge / EXT01. **Backlog:** [CW-INT-14](../roadmap/circuitweave/12_CW_INT_Execution_Packages.md). **Initial baseline:** `master@555672232e46cb4e8b157e2d1b1db1e873c4194e`; **follow-up baseline:** `master@26724fc70a1cb7c403aa50d8e0f41383202a22ac`. **Related plan:** [CircuitWeave PR #1](https://github.com/yuriyyak23/CircuitWeave/pull/1). **Dependencies:** CW-INT-01 [PR #4](https://github.com/yuriyyak23/CircuitWeave/pull/4) and CW-INT-05 [PR #10](https://github.com/yuriyyak23/CircuitWeave/pull/10) are merged, but OS isolation remains unqualified.

## Implemented in this bounded slice

- EXT01's existing data-only `PlanAsync` retains its immutable `ExternalPlannedAction`, `cw-ext01-action/v1` digest, versioned tool profile, exact input identities, time/capture/CPU/RSS budgets and deterministic runner fingerprint.
- At `ExecuteApprovedAsync` (only after *exact* approval digest check), `ApprovedExecutionPreflight` revalidates every input's path, no-follow regular descriptor, size and SHA-256; rechecks the path for link swaps. It checks the tool's Linux trusted executable chain and SHA-256 against the approved pin, and checks the frozen runner fingerprint and budget.
- A source-byte mutation between planning and approval returns `CW-EXT01-DRIFT`; a replaced path or symlink returns `CW-EXT01-PATH`/`CW-EXT01-INPUT`; a wrong or untrusted executable returns `CW-EXT01-PIN`. Wrong approval stays `CW-EXT01-APPROVAL`. None launches native EDA.
- Even after a matching revalidation, `ExecuteApprovedAsync` returns **CW-EXT01-ISOLATION**. The existing `IHardwareToolBridge` remains the only native transport and is **not invoked** for this action.

This is a **security regression and preparation slice**, not full CW-INT-14 delivery. No partial environment probe, successful hash, user-supplied capability assertion, mock result or successful `Process.Start` may enable the launch.

## Threat review and enforceable reality

| Threat / control | Existing implementation or new check | Approved EDA status |
|---|---|---|
| Exact action approval | `ExternalPlannedAction.ActionDigest` exact match; immutable arguments and ordered closure; runner fingerprint checked again | Enforced before refusal |
| Native executable bytes, PATH injection, preload | Linux trusted root-owned path chain, SHA-256; `UseShellExecute=false`, no PATH/LD_*/DYLD_*/DOTNET_* in bridge environment | Pin preflight enforced; loader dependency closure **not** frozen; launch blocked |
| Golden/source mutability | Re-read and re-hash each declared input, reject source directory symlink, no output to Golden during refusal | Mutation detection only; no immutable mount or full Golden root protection |
| File symlink/path TOCTOU | Linux `openat2` descriptor-anchored root + `RESOLVE_BENEATH / NO_SYMLINKS / NO_MAGICLINKS / NO_XDEV`; `statx` + SHA over same opened fd | Input preflight traversal hardened; no atomic binding to future tool execution; **launch blocked** |
| CPU duration and RSS | EXT01 budgets are declared but `PinnedProcessToolBridge` has no enforcing cgroup/Job Object controller | **Blocked** |
| Wall clock and cancellation | Bridge bounds elapsed time and uses process-tree kill; detached children can escape | **Blocked** for approved EDA |
| Descendants, fork bomb, detached child | No cgroup-pid / Windows Job assignment-before-resume | **Blocked** |
| Network and inherited secrets | Child environment clear; no Linux network namespace/seccomp or Windows network policy/credential-isolation guarantee | **Blocked** |
| Output files and stdout/stderr | Char capture limits, explicit truncation and `Observe` rejects success on truncation; **no file quota** | **Blocked** |
| Windows | No reviewed Windows Job Object/ACL/handle inheritance isolation driver | **Blocked** |
| Linux | No reviewed cgroup v2 ownership + process-before-exec placement, mount/user/net namespaces and read-only bind mounts | **Blocked** |
| Privileged attacker | Root can replace trusted tool/paths, remount or bypass the policy | Outside current threat model; requires host trust |

**No OS-specific isolation driver is shipped by this PR.** Admission must remain closed until a reviewable driver attests *actual* controls as an inseparable action, including executable fd/loader closure, resources, PID descendants, frozen read-only inputs, protected Golden roots, network denial and output quotas. Merely finding `/sys/fs/cgroup`, `unshare`, `bwrap` or Windows Job Objects is **not** proof of these properties. Never stage after the process has begun running; cancellation must kill the entire already-contained group.

## Compatibility and migration

No JSON/schema change: `cw-ext01-action/v1`, `IHardwareToolBridge`, `ToolInvocation`, `ToolInvocationResult`, and `ExternalPlannedAction` stay source compatible. Existing consumers should expect new **early** `CW-EXT01-DRIFT`, `CW-EXT01-PATH`, `CW-EXT01-INPUT`, `CW-EXT01-PIN` refusals for stale approvals; valid approvals still return `CW-EXT01-ISOLATION`. Re-plan after any input/tool change and obtain fresh explicit approval; do not reuse an old digest.

The `OfflineEdamFlowPlanner` remains data-only and is not connected to native execution. No changes to HardwareBridge, Golden C#, Studio or the independent verification ladder. Downstream CW-INT-08/11/15/16 native/target/physical gates remain **Blocked**; no Candidate → Accepted/Verified or target signoff promotion.

## QA evidence and missing prerequisites

Run on an eligible Linux CI host:

```sh
dotnet --info
dotnet run --project tests/CircuitWeave.EXT01.ToolProfile/CircuitWeave.EXT01.ToolProfile.csproj -c Release
dotnet run --project tests/CircuitWeave.P10.ToolBridge.Security/CircuitWeave.P10.ToolBridge.Security.csproj -c Release
git diff master...HEAD --check
```

The extended EXT01 fixture covers: positive **data-only** plan/replay; post-plan byte drift, symlink input/whole workspace swap, fake tool pin, same-digest user-writable executable, exact action digest mismatch, cancel; existing bounded FIFO/iterator, PATH/LD_PRELOAD and nonzero/truncated synthetic observation tests. It creates an isolated **test-only** Golden fixture and compares its SHA-256 before/after all refusal paths. These do not establish native isolation. **Runaway child, CPU/RSS, network egress, output-file overflow, detached child cancellation and actual Golden repository immutability require a qualified native sandbox and remain NotRun/Blocked.**

At authoring time, the available container has no `dotnet` / `csc`; GitHub clone over DNS is unavailable. No local .NET compile, test exit code, real isolated EDA exit/output SHA or genuine CPU/RSS receipt can therefore be asserted. CI results must be checked separately and failures fixed before merge. Do not label fixture assertions as native EDA PASS.

## Follow-up: kernel-anchored read for input closure (CW-INT-14, second slice)

Replaces the pathname-based `open(path, O_NOFOLLOW)` read in both `PlanAsync`
and `ApprovedExecutionPreflight` with `ExternalLinuxInputFile.OpenRegularRead(workspaceRoot, relativePath, expectedBytes)`.
The helper calls Linux `openat2` using reviewed syscall number **437** only on
x86-64 / arm64. The absolute canonical workspace root is opened using
`O_PATH|O_DIRECTORY|O_CLOEXEC` with `RESOLVE_NO_SYMLINKS|RESOLVE_NO_MAGICLINKS`.
The relative input is then opened beneath that directory descriptor using
`O_RDONLY|O_NONBLOCK|O_CLOEXEC` with
`RESOLVE_BENEATH|RESOLVE_NO_SYMLINKS|RESOLVE_NO_MAGICLINKS|RESOLVE_NO_XDEV`.
It requires an `AT_EMPTY_PATH` `statx` regular file of exactly the declared size.
The subsequent SHA-256 hashes the **same** open descriptor, with no filename reopen.

Security effect: a malicious intermediate symlink, procfs magic link or nested
bind mount cannot redirect the opened input outside the workspace during the
kernel path walk; a renamed parent does not change the object behind the
already-open file descriptor. Missing/denied `openat2`, unsupported CPU
architecture, syscall ABI rejection or seccomp denial returns a typed
`CW-EXT01-OS` refusal with **no fallback**. Path-resolution races/symlinks
return `CW-EXT01-PATH`. FIFOs, directories, invalid sizes and devices remain
`CW-EXT01-INPUT`.

**Limit**: descriptor verification secures *this read only*. A later path-based
process or tool still could see changed paths or files; input mounts/fd transport
must remain isolated and immutable across the complete native execution.
No kernel namespaces, no cgroups or CPU/RSS, no PID/process-tree guarantee,
network denial, loader closure or protected-root mounts were introduced.
`ExecuteApprovedAsync` continues to return `CW-EXT01-ISOLATION` after valid checks.

### Compatibility and migration for follow-up

`IHardwareToolBridge`, the approved-action digest domain
`cw-ext01-action/v1`, pinned tool records and consumer DTOs are unchanged.
The Linux-only internal input helper signature now accepts a canonical
workspace root + relative input path; only the two Core-owned callers were
updated. Operators using Linux kernels older than 5.6, seccomp policies denying
`openat2`, non-x64/non-arm64 architectures or workspaces involving symlink
ancestors must reconfigure the CI host/owned workspace; do **not** weaken
security flags or automatically select a path-based fallback. Windows remains
unsupported for this operation.

### QA: scoped native kernel probe, NOT .NET/EDA proof

On the available Linux x86-64 container, a direct Python ctypes probe invoked
`syscall(437)` with the same `open_how` structure and flags. The process exited
**0** and printed:

```text
workspace-fd=PASS
nested-regular-fd=PASS sha256=295452acf51f2b1a2b1aa65ded562e33cfabaa3095c1fd797a8a8338b980f6e6
intermediate-symlink=DENIED errno=40(ELOOP)
probe-stdout-sha256=482adec5f2c677f9eb378e90557ab36682e14dbbd0d0ea9ab980ba895a73e818
```

The content hash refers to a **test-only** `module unit; endmodule\n` file.
This is evidence of kernel API behavior on the available container, **not**
evidence that the .NET code compiled or that EDA isolation executed.
The EXT01 integration fixture adds a regular nested path and a post-plan
intermediate symlink pointing outside the workspace with identical bytes.
CI must execute `dotnet run --project tests/CircuitWeave.EXT01.ToolProfile -c Release`
and the P10 regression tests to establish managed behavior, plus independently
review a future actual sandbox fixture. Golden C# sources were not modified.

### PR #21 CI status (2026-11-19)

For feature-head `d766911a9a827b06638012cb58bfe42cc15c4eaf`,
all nine GitHub Actions workflows returned `completed/failure`,
including `ext-cw01-toolbridge`, `cw-p10-toolbridge` and `cw-int-01-baseline`.
Selected jobs (`linux-profile-planner`, `r0-ci-policy`) exposed no steps
and no retrievable job log. This is **Failed / untriaged**, not an assertion
about a particular C# compilation or test failure. Local .NET and actual
EDA sandbox validation remain **NotRun / Blocked**. Investigate runner
availability/action policy and re-run before accepting the PR.

### 2026-11-23 — generator sandbox seam audit

The local WSL2 bubblewrap/cgroup-v2 Roslyn `GeneratorDriver` fixture now
demonstrates containment mechanics for a hostile managed generator (see the
Core integration matrix and its immutable receipt). It is still an independent
harness: it does not invoke the Core ToolBridge, the production Csc profile, or
produce a Core-trusted isolation receipt.

An independent source audit confirmed there is no safe direct delegation seam
in the current Core contracts. `ExternalToolActionPlanner.PlanAsync` expands
input placeholders into absolute host paths, while `ExecuteApprovedAsync`
correctly refuses with `CW-EXT01-ISOLATION`. `IHardwareToolBridge` is a trusted
host process launcher, and `ExternalToolObservation` has no isolation
attestation. The refusal must remain. Do not adapt the fixture by passing its
paths to `IHardwareToolBridge` or by treating a successful process result as
containment evidence.

Core now has a separate fixed-purpose Linux containment host, but it is not a
trusted replay service or production Csc adapter. The next implementation
slice must remain separate from generic `IHardwareToolBridge` and must bind to
an independently audited closure:

1. Request binds frozen source/profile and analyzer/generator/reference bytes,
   plus exact Roslyn SDK/runtime and sandbox-driver pins; no workspace paths or
   mutable path substitutions cross into the child.
2. The host stages a bounded immutable input closure, presents read-only
   sandbox-relative mounts, disables network and nested namespaces, applies
   cgroup-v2 CPU/memory/PID limits before worker code starts, and waits for
   supervisor/cgroup cleanup. These controls are currently qualified only in
   root WSL2.
3. Result carries raw generated bytes as untrusted data. A hostile in-process
   generator can forge the worker frame and terminate before `GeneratorDriver`
   completes, so the current receipt does not attest API execution. Keep these
   bytes out of admission until independent source verification is available.
4. Build a strict adapter from one audited Csc command and securely reread
   closure bytes; derive only explicitly supported compiler semantics and
   compare generated bytes with independently captured Core closure rows.
   Missing controllers, unsupported options, pin drift, incomplete receipts,
   or any unsupported platform fail closed. Windows and hosted qualification
   remain separate gates.

Required dedicated native tests include immutable input/write/path escape,
network denial, CPU/memory/PID limits, descendant termination on timeout and
cancellation, output overflow, missing bwrap/cgroup controllers, pin drift,
and receipt alteration. The current fixture now covers output overflow,
receipt alteration, timeout and cancellation in root WSL2, but it also proves
that returned frames are forgeable. Existing EXT01 planner tests remain
prelaunch-negative tests. Windows/hosted tests, independent byte verification,
and CW-INT-03 Core admission remain open.

### 2026-11-23 — byte contract foundation

Core now has `CircuitWeave.RoslynSandbox` request/result contracts. Requests
clone SHA-256-pinned profile/source/reference/analyzer/additional-file bytes,
enforce sandbox-relative role paths and count/per-file/512 MiB aggregate bounds,
and include component pins plus resource/output limits in the request digest.
The structural receipt verifier checks exact request/component pins, required
reported controls and bounded generated bytes. It deliberately reports only
structural consistency; issuer authentication, actual execution proof and
source admission remain unverified.

The contract test suite passed 22 assertions on Windows SDK 11.0.100 and
Ubuntu WSL2 .NET 11 RC2. Receipt:
`../../artifacts/processor-20261114/roslyn-sandbox-contract-20261123/receipt.json`
(SHA-256 `2e1c3c754891063881ef3cd8e91807863c9fb3920109cefe119e55de55c64849`).

### 2026-11-23 — fixed Linux Roslyn host fixture

Core now has a separate fixed-purpose Linux host, supervisor and worker. Its
root-WSL fixture covers bubblewrap namespaces, read-only input/runtime/driver
mounts, a bounded private tmpfs, delegated cgroup-v2 CPU/memory/PID limits,
repeat output bytes, timeout/cancellation cleanup, and refusal cases. The
adversarial fixture also forges a syntactically valid worker frame and exits
before `GeneratorDriver` completes; the host currently accepts it. Thus host
output and structural receipts are not evidence that generator execution
completed. Receipt:
`../../artifacts/processor-20261114/roslyn-sandbox-linux-host-20261123/receipt.json`.

The supervisor is now a .NET process from the exact pinned runtime/driver bundle;
the prior unpinned Bash dependency was removed. Exceptional cleanup kills and
waits for the cgroup to empty before deleting it. This was run only as root in
Ubuntu 26.04 WSL2 using .NET SDK 11.0.100 and bubblewrap 0.11.1. It does not
qualify unprivileged delegation, hosted CI, Windows, production Csc/analyzer
inputs, Bridge execution, authenticated receipts or Core source admission.
Generated bytes remain untrusted and are not compiled or admitted. EXT01
continues to refuse native launch. CW-INT-14 and integration remain open.

### 2026-11-23 — exact capture and replay boundary recheck

Re-read the current retained artifacts at Core HEAD
`9d0b4b9f50ab30bba3bea5eb2d59a4509cf0f435`. The Windows capture validation
SHA-256 is `92957dd3509d4898022ea94b69f3ceb6b839643dd7c4a5655139b6319b3c83bc`;
its V2 index SHA-256 remains
`6cb4dc2e4fb15cebb8a3a629ec6521c5535423c9970ea88fe34f7fccdfda6f4e`, with
closure root `0046f8dde1a242beb95e2c587c4f7d96e54ee20b17d2b33ae9d9415bddc271dc`.
The current input-recheck report SHA-256 is
`f19dd35a34c591973e20de71e744137d66393fa4ec83fa4fa049f3fd14cad07665`;
it records 2,218 rows / 86,594,404 bytes across five Csc commands and explicitly
reports `ownerApprovedRoots: Missing`; at that report's creation, Core import
was `NotRun`. Core has since independently read and rehashed these exact raw
capture bytes with `HardwareBridgeCscCaptureImporterV2` (receipt documented
below). That separate result is still only an unqualified byte inventory, not
an admitted Core V2 source closure.

The retained primary-command generator witness SHA-256 is
`ed855b014a1b964fd50a4215e389af1180d780edda672e78b2ec8fa8ffb47703`. It
records 10 generator instances and 50 generated texts matching captured text
after removal of the captured UTF-8 BOM, but marks production execution,
hosted/trusted admission and full PE/PDB replay `NotProven`. This narrows the
replay gap; it does not close it. The worker request profile also does not yet
represent the captured compiler command's full options, analyzer-config inputs,
source encoding/checksum semantics, or compiler output identity. Do not feed
this replay into the candidate/admission pipeline as if it were equivalent to
the captured Csc command.

The current synthetic Csc sidecar fixture receipt SHA-256 is
`cf946c1cd69540013ef6ed028705987f8234495487625f9c2e38475dc24e5a05`; it
exercises mechanics only and supplies no owner-approved roots for the Golden
capture. The next eligible integration slice is therefore owner-authorized
Core root selectors plus an independent V2 import of these exact captured
bytes. Only after that import should a strict argv-to-replay converter be
qualified against all five commands and explicitly refuse semantics that the
worker cannot preserve. Overall integration remains INCOMPLETE.

### 2026-11-23 — Core import of exact Bridge Csc capture bytes

Core now has `HardwareBridgeCscCaptureImporterV2`, a separate reader for the
actual raw `hybridcpu.hardwarebridge.csc-closure-index/v2` format. It verifies
caller-pinned index and capture roots, canonical JSON, each ordered argv digest,
all file/chunk lengths and SHA-256 values, an exact path/multiplicity crosswalk for 2,153 argv-bound rows, unclassified-switch refusal, the complete flat chunk inventory,
and a second pass over chunk/index bytes after the import. It returns only an
`UnqualifiedByteInventory`; it does not convert Csc rows to admitted Core V2
source rows, select Processor roots, or confer execution/provenance authority.

On Windows SDK 11.0.100, a Release rebuild completed with 55 dependency warnings and 0 errors; the new importer and fixture produced no warnings. Windows drive/UNC path normalization is implemented without host `Path` semantics. The same pinned capture passed under Ubuntu 26.04.1 WSL2 with a temporary .NET SDK 11.0.100 install; exact Linux logs are linked from the receipt. The second pass is not an atomic snapshot and still requires a sealed non-mutating workspace. The exact Golden capture import passed six checks (one positive plus five negative, including a crosswalk mismatch): full 5-command / 2,218-row
/ 2,241-chunk / 86,594,404-byte inventory; wrong index pin; wrong capture-root
pin; changed schema; altered chunk bytes. Receipt:
`../../artifacts/processor-20261114/csc-capture-core-import-20261123/receipt.json`
(SHA-256 `ff84e8c7f41f5a613e2f6d6cd911d10361b5db87683e7c2b8773c3370d5d6dba`).
The index is `6cb4dc2e4fb15cebb8a3a629ec6521c5535423c9970ea88fe34f7fccdfda6f4e`,
capture root `0046f8dde1a242beb95e2c587c4f7d96e54ee20b17d2b33ae9d9415bddc271dc`,
Golden pinned commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`. The underlying
capture's own validation still says original response consumption and source /
analyzer read buffers are not established. No owner-approved roots were
provided. Thus this closes Core's independent *raw byte inventory* for that
capture, while Core source admission and Bridge V2 staged source handoff remain
open. Overall integration remains INCOMPLETE.


### 2026-11-24 — Raw capture to Core staged V2 transport

Core now has `HardwareBridgeRawCaptureStagerV2`, an explicit adapter between the raw `hybridcpu.hardwarebridge.csc-closure-index/v2` byte importer and the distinct `circuitweave.bridge-source-closure-index/v2` reader. It first reimports raw pins, then copies and rehashes every row/chunk into a fresh sibling workspace, emits a deterministic Core V2 index and a separate raw-path crosswalk, independently verifies the staged closure through both Core reader layers, and atomically publishes only to an absent destination. The exact capture passed ten positive/negative fixture checks on Windows and Ubuntu 26.04.1 WSL2 with identical staged index, closure and map hashes. Receipt: `../../artifacts/processor-20261114/csc-capture-core-stage-20261124/receipt.json` (SHA-256 `8d7fa612fc1ce0e88b86c152c964f1c7686719828713696295535c1dbb4f10ad`).

The output remains `CandidateOnly` / `NotAdmitted`: test roots are mechanics inputs, not owner approval, and the stage receipt itself does not establish PE/PDB identity; subsequent PEReader candidate review v2 now binds AddWord to the full-replay pair, but does not establish owner approval or complete Processor scope. It does not create the unsupported Roslyn Csc profile or run CWR3 composition; analyzers/generators/generated-source execution still needs a separate isolated profile. It also does not establish an atomic snapshot of mutable raw inputs, production Csc read/execution, trusted handoff, HWIR/RTL, simulation, or Processor equivalence. Integration remains INCOMPLETE.


### 2026-11-24 — Full-replay AddWord selector identity

A pinned metadata-only PEReader probe verifies `YAKSys_Hybrid_CPU.Core.ScalarAluOps.AddWord` as MethodDef `0x06001834` in the byte-identical full-replay PE/PDB pair (`1ed303674a94b65276ae56e57d877647d7e28400ac8c9b4d7ea6a4371d7b2859` / `164f6a911f94715ead588e843c6fcb2a6c77ebc5ae920fbedafa32fb80af718a`; MVID `ff458091-35ad-4db1-8458-a00fa367ffce`). See candidate review v2 at `../../artifacts/processor-20261114/processor-root-candidate-review-20261124/candidate-review.json` (SHA-256 `7701ac986c0f2d4613befa3d11c02667592d1fe8a9ac86f88d8bcf0dbf073b1e`) and its reproducible metadata probe. This corrects the prior note that this replay token had not been inspected.

Only this individual method identity is now bound to the exact replay output. It is still not owner-approved and does not define the complete Processor scope. The candidate root used for transport mechanics is not a source-admission receipt. Owner approval, full roots, CWR3 profile compatibility, trusted handoff, and Processor verification remain open; integration remains INCOMPLETE.


### 2026-11-24 — Raw Csc closure-profile sidecar

The raw-to-staged Core adapter now emits and independently audits `CscClosureProfileV1` alongside Core V2. The candidate sidecar binds five commands, all 2,218 file rows, 2,153 file-valued argv operands, per-command compiler/project/assets hashes, and all 50 captured generated-source rows to the raw capture and staged Core index/closure. The exact same staged index, transport map and profile hashes were produced on Windows and Ubuntu 26.04.1 WSL2. Eleven checks passed, including wrong raw pins, altered schema/chunk, argv mismatch, wrong external root and wrong profile pin. [Receipt](../../artifacts/processor-20261114/csc-capture-core-stage-20261124/receipt-profile-v2.json), SHA-256 `507902222f749b250e651cad7c01b0be7cecd0d829693768a8d067a5d9bc1da1`.

This profile records closure/path/ordinal facts only (`CandidateOnly`, `NotAdmitted`; execution and provenance `NotEstablished`). It is distinct from Roslyn re-emission profile V2, which still refuses the captured analyzer/generator/generated-source pipeline. No CWR3 source composition, owner-approved Processor source admission, trusted handoff, or hardware verification is claimed. Overall integration remains INCOMPLETE.


### 2026-11-23 generated-source role and CWR3 refusal regression

Core V2 staging now preserves 50 `generator-source` rows separately from the 1,191 Csc source operands. `CscGeneratedSourceOrderV1` independently binds captured paths/hints/order/bytes and full actual PDB path inventory (1,154 documents), with four mutation refusals. The CWR3 synthetic fixture now carries a well-formed generated-source row/profile entry and verifies the explicit generated-source gate rejects before stage publication. Windows/WSL staging fixture: 13 checks; CWR3 fixture exited 0. [Receipt and full logs](../../artifacts/processor-20261114/golden-generated-order-audit-20261123/receipt.json), receipt SHA-256 `bdd339ab27240b4383e1a23c078e81b899f8f09c668795516e576112315ee468`.

These checks establish captured byte/order/PDB-path consistency and a synthetic fail-closed CWR3 gate only. GeneratorDriver production execution/provenance, owner-approved roots, independent CWR3 composition for this capture, trusted handoff and all hardware verification remain open; integration remains INCOMPLETE.


### Supplemental PE/PDB candidate closure — 2026-11-23

A new Core V2 candidate workspace now appends the exact recorded isolated-capture PE/PDB bytes to the 2,218-row staged input package as `compiler-pe` and `compiler-pdb`, preserving the original raw capture and old immutable stage. Core independently imported and audited the resulting 2,220 rows, output-role/profile joins, 50 generated-source entries, and all 1,154 actual PDB document paths; four malformed order/pin mutations were refused. Index SHA-256 `1c12a236664a283486cfd550c2d82b254e8b69bb9897fad17df8a04faabea4b2`, closure `cdd75ea5d434649976599d85323ada86bfe99899fa6cade5fc8b46ee9581b7c1`, closure profile `3af238e6fa6c9b2ed2d975c8f92cf596d21bf2890aa59aba1b93917be8a5ec02`. [Receipt and retained pair](../../artifacts/processor-20261114/csc-output-pair-stage-20261123/receipt-v1/receipt.json), SHA-256 `368d5538245a540b08a2fed4299149d86274641bba85901c62b3e7cdec639da3`.

This closes candidate output-byte availability only. Producer execution/provenance remain unestablished, the recorded independent Roslyn replay remains `UnqualifiedReplayMismatch`, and generated-source CWR3 composition, trusted handoff, owner-approved roots and all hardware/Processor verification remain open.
