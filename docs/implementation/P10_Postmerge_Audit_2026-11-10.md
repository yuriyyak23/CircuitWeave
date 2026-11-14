# P10 post-merge audit — ToolBridge security and CI correction

Date: 2026-11-10. Repository: `yuriyyak23/CircuitWeave`.
Original merged PR: [#27](https://github.com/yuriyyak23/CircuitWeave/pull/27),
merged commit `341c1bdd73fcaf743933af1025eba0503d45f0c8`.
Follow-up branch: `fix/cw-p10-postmerge-security-audit`; base `85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e`.
All changes are within the exclusive P10 allowlist. No Golden, CIRCT,
or shared solution files modified.

## Review result

Re-examined the complete P10 process adapter, public/legacy contracts,
Linux executable path policy, digest helper, dedicated security smoke,
workflow and threat-model document. The original PR's final Linux Actions
run [42749591061](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42749591061)
completed dedicated restore/build and 21 real-process security smoke
assertions successfully on .NET 11 RC2 / Ubuntu 26.04. The **job was red**:
its final scope-enforcement step failed `fatal: origin/main...HEAD: no merge base`
(status 128). Root cause: shallow `actions/checkout@v4` history
contains neither common ancestor in the comparison, nor reliable
three-dot merge base across concurrent PRs. The original "conditional
GO" status must not be promoted to CI GO by smoke-only success.

During code review the following concrete gaps were identified:

1. **P10-CI-01 (CI)** Scope gate used three-dot git diff from shallow
   checkout; `workflow_dispatch` on main also had an impossible nonempty
   PR-change requirement. Fix: `fetch-depth: 0`, explicit main ref fetch,
   `git merge-base` and PR-only scope check.
2. **P10-SEC-01 (env policy)** The custom environment allowlist admitted
   arbitrary names, including `GLIBC_TUNABLES`, `GCONV_PATH` and
   `NLSPATH`. For a trusted binary these can still influence loader or
   locale handling. Fix: permit only subsets of the four explicitly
   qualified, reproducible keys: LANG, LC_ALL, TZ, SOURCE_DATE_EPOCH.
   Values are restricted too: C/POSIX/C.UTF-8/en_US.UTF-8 for LANG/LC_ALL,
   UTC/Etc/UTC for TZ, nonnegative decimal long for SOURCE_DATE_EPOCH.
   This blocks TZ path and unexpected locale-module lookups. Extra
   tool-specific variables/locale requirements need a separately reviewed
   tool policy rather than unqualified custom allowlists.
3. **P10-SEC-02 (privileged tools)** Root-owned setuid/setgid executable
   files passed the path trust check, potentially elevating a trusted
   compilation process. Fix: fail closed for mode bits 04000 and 02000
   with CW-TB-020 (including final symlink targets). This is **not** a
   complete ambient capability/xattr or OS sandbox check.
4. **P10-AUD-01 (replay identity)** The recorded input SHA-256 omitted
   the timeout and `MaxCapturedCharacters`; identical arguments under
   different resource limits could produce the same audit input digest.
   Fix: versioned domain `cw-toolbridge-input/v2`, include timeout
   ticks and capture limit before ordered arguments/environment.
   Stable audit digest remains independent of elapsed time.
5. **P10-AUD-02 (multicall tool identity)** An executable hash does not
   uniquely determine behavior: on Ubuntu `/usr/bin/printf` and
   `/usr/bin/yes` may share the same coreutils bytes but dispatch
   distinct subcommands by launch pathname (argv[0]). The original
   fingerprint omitted the executable path. Fix: include the exact
   registered absolute executable path in canonical input v2; test
   multicall utilities with identical logical IDs and arguments.
6. **P10-DIAG-01 (fail-closed)** Null, empty and malformed invocation
   tool IDs could throw raw framework exceptions or generic unknown-ID
   errors instead of the documented CW-TB-030 validation refusal.
   Fix: strict logical-ID validation before dictionary lookup.

## Requirement → method → positive/negative/mutation → gate

| Requirement | Changed method | Test in dedicated P10 console smoke | Acceptance |
|---|---|---|---|
| Correct PR scope detection | cw-p10-toolbridge.yml | CI checkout full history, explicit `merge-base`, nonempty path allowlist | No shallow clone failure; only P10 paths |
| Prevent env-based loader/locale injection | PinnedProcessToolBridge constructor and InvokeAsync | Custom GLIBC_TUNABLES/GCONV_PATH/NLSPATH denied; TZ path, locale traversal and invalid epoch refused | CW-TB-031 before launching |
| Disallow privileged setid tool | LinuxTrustedExecutablePolicy.VerifyComponents | Reflectively examine actual setuid binary without executing it; explicit SKIP if unavailable | CW-TB-020 for setid final file |
| Correct reproducible invocation identity | ToolInvocationFingerprint.InvocationDigest and InvokeAsync | Identical replay hashes equal; changed timeout, capture limit or executable path hashes differ; same-byte coreutils multicall | Canonical input v2 SHA-256 |
| Stable malformed-ID diagnostics | PinnedProcessToolBridge.InvokeAsync | Null, empty, path-like, whitespace IDs | CW-TB-030 before process/lookup |
| No regression in original P10 behavior | Unchanged bridge API and adapter | Existing 21 real Linux tool smoke checks | stdout/stderr flood, timeout, descendant cancel, fixed pin, no false success |

## Exact test and status ledger

Prior PR #27, **observed in GitHub Actions**:
- Runner: Ubuntu 26.04.1, .NET runtime 11.0.0 RC2;
  SDK 11.0.100-rc.2.26504.105.
- Dedicated restore: PASS.
- Dedicated build: PASS.
- Real-process positive/negative/mutation smoke: 21 PASS.
- Scope gate: **FAIL**, no merge base.
- Overall workflow: **FAIL**; so prior P10 never satisfied full CI acceptance.

Follow-up commands expected to execute in its own workflow:

```sh
dotnet restore tests/CircuitWeave.P10.ToolBridge.Security/CircuitWeave.P10.ToolBridge.Security.csproj
dotnet build tests/CircuitWeave.P10.ToolBridge.Security/CircuitWeave.P10.ToolBridge.Security.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P10.ToolBridge.Security/CircuitWeave.P10.ToolBridge.Security.csproj -c Release --no-build
git fetch --no-tags origin '+refs/heads/main:refs/remotes/origin/main'
git merge-base origin/main HEAD
git diff --name-only origin/main...HEAD
```

Local `git fetch`, .NET build, runtime smoke: **NOT RUN**;
this environment has no `dotnet` and cannot resolve github.com.
GitHub connector file/branch/compare operations: DONE.
Follow-up Actions status: **NOT YET OBSERVED** (consult PR checks).
Do not confuse `dotnet run` console smoke with `dotnet test`
or external formal/hardware evidence.

## Explicit residual NO-GO boundaries

- Path-based launch is **not** atomic `fexecve/execveat`; root/mount
  attackers, host file capabilities/xattrs and malicious binaries remain
  outside the trust model. No hostile workspace or adversarial FS sandbox.
- Process-tree termination cannot guarantee killing escaped/detached
  descendants; no cgroup/process-group, CPU/RSS/network/storage quotas.
- ProtectedArtifactRoots is a *lexical best-effort guard* and does not
  prevent indirect output, symlink tricks or writes from tool config.
- Audit stdout/stderr SHA-256 is computed over captured decoded text
  re-encoded to UTF-8, **not the original raw process byte stream**.
  Do not use this digest as a binary artifact evidence hash.
- Prelaunch validation failures do not produce AuditObserver records;
  they signal typed exceptions. Tool success and smoke tests are not
  verification of RTL, locks, independent equivalence or HybridCPU.

**GO** only for bounded process execution of trusted Linux tools once
the updated workflow is green; **NO-GO** for sandbox/atomic launch,
strict resource containment and verified/accepted RTL. One independent
draft PR, no auto-merge. Future changes that need other PXX files
belong in a serial integration gate.
