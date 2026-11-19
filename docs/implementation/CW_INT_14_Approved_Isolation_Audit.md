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
