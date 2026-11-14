# P10 — ToolBridge process safety and reproducible audit

Base CircuitWeave main: 4119439cbab0836d0452a81becd530c663b81887 (2026-11-10).
Branch: feat/cw-p10-toolbridge-hardening. Only P10 allowlisted paths edited.

## Trust decision and TOCTOU

The original implementation hashes an opened executable then calls
Process.Start by pathname. Between the two steps, a mutable path can be
replaced. .NET ProcessStartInfo cannot atomically launch that verified
file descriptor by fexecve/execveat. This patch therefore refuses an
executable unless on Linux statx(AT_SYMLINK_NOFOLLOW) shows every ancestor and final regular file to be root-owned and not
group/other writable. Root-owned system symlinks in a trusted root-owned
parent directory (for example /usr/bin/printf -> coreutils) are allowed
only after resolving and revalidating the entire target path; symlinks
in mutable directories and all working-directory symlinks are refused.
Check before and after streaming SHA-256. The
assumption is that an unprivileged attacker cannot mutate the trusted
root-owned toolchain directory; deploy a trusted read-only mount where
higher assurance is needed. Root attackers, mount namespace tampering
and malicious binaries are OUT OF SCOPE. Non-Linux defaults to fail-closed.

Working directories may be owned by the caller but must not traverse a
symlink. A hostile workspace remains NO-GO: tools can open config files,
follow output symlinks, spawn detached children, write outside the
working directory, or do network I/O. ProtectedArtifactRoots rejects
an overlapping working directory and obvious absolute output arguments;
it is a lexical guard, not OS-enforced filesystem containment. No
seccomp, namespaces, cgroup, CPU/RSS/file-count/network limits or
atomic fd execution are claimed. Process.Kill(entireProcessTree:true)
is best-effort and cannot guarantee containment of orphaned descendants.

## Method → implementation → test → acceptance

| Method / component | Implementation | Positive / negative / mutation | Gate |
|---|---|---|---|
| PinnedProcessToolBridge constructor | Validate IDs/digests, reject duplicates, snapshot registry and per-instance policy | Trusted printf, duplicate ID, malformed registration | Strict refusal |
| InvokeAsync preflight | Snapshot inputs, bound args/count, finite deadline, allowlist child env; no shell | Literal injection, NUL, LD_PRELOAD | No unapproved child input |
| LinuxTrustedExecutablePolicy.RequireTrustedExecutable | Root-owned regular target and trusted ancestors via statx; recursively verify root-owned system symlink targets, check twice | /usr/bin/printf; mutable copy, symlink, path replacement, missing tool | Hostile path never launches |
| LinuxTrustedExecutablePolicy.RequireNonSymlinkDirectory | Reject missing/symlinked/noncanonical working directory | Temp directory, symlinked cwd | Cwd symlink refuses |
| InvokeAsync hash/start | Verify streaming SHA-256 and use ArgumentList, empty ambient environment | Exact benign binary output; incorrect SHA | Tool digest must match pin |
| InvokeAsync drain/termination + DrainAsync | Concurrent redirected drains, 8Mi char cap per stream, abort on overflow, linked deadline covers reader tasks | yes stdout flood, dash stderr flood, sleep hang, spawned child cancel | No false success or unbounded pipe wait |
| InvokeAsync slots | Per-instance SemaphoreSlim, cancelable acquisition, 1–64 allowed slots | Three concurrent sleep requests under one slot | Bounded active processes |
| ToolInvocationFingerprint.InvocationDigest | Domain-separated length-prefixed SHA-256 of exact inputs | Identical request twice | Identical input SHA |
| ToolInvocationFingerprint.AuditDigest | Deterministic output/exit digest, excludes elapsed time | Replay and output secret sentinel | Equal digest, no secret in audit |
| ToolInvocationResult.Succeeded | Only exit 0 and no truncation | printf, false, flooding | No error/truncation marked successful |
| LegacyExternalToolRunnerAdapter.RunAsync | Preserve P00-facing contract and refuse truncated output | Legacy printf with exact digest | API unchanged |

Maximum timeout is 5 minutes by default, max concurrency 4, max
arguments 256, max total argument characters 65536 and max captured
characters 8388608 per stream. Explicit environment defaults to LANG,
LC_ALL, TZ and SOURCE_DATE_EPOCH; dangerous PATH/HOME/LD_/DYLD_/
DOTNET_/COMPlus_/interpreter startup variables are denied even by custom
allowlist. Redacted ToolAuditRecord contains only tool ID, SHA-256
digests, diagnostic, exit code, output truncation and elapsed duration.
DeterministicDigest excludes elapsed duration. Original process outputs
remain accessible to callers for backward compatibility; DO NOT dump
raw ToolInvocation or ToolInvocationResult in security logs.

Prelaunch refusals throw, do not invoke AuditObserver; launched process
completion/timeout/cancellation is observed. Observer is thread-safe
caller responsibility and exception propagation is fail-closed.

## Diagnostic code dictionary

CW-TB-000 success (process only); 001 invalid registration; 002 duplicate ID;
003 unregistered tool; 010 wrong SHA; 020 untrusted/symlinked path;
021 unsupported host; 022 missing executable; 030 invalid invocation;
031 forbidden environment; 032 protected artifact path; 040 spawn failed;
050 timeout; 051 cancellation; 060 nonzero exit; 061 truncated output.

## Reproduction and execution evidence

Recommended exact commands (not claims of prior execution):

    git fetch origin main
    git switch -c feat/cw-p10-toolbridge-hardening origin/main
    dotnet restore tests/CircuitWeave.P10.ToolBridge.Security/CircuitWeave.P10.ToolBridge.Security.csproj
    dotnet build tests/CircuitWeave.P10.ToolBridge.Security/CircuitWeave.P10.ToolBridge.Security.csproj --no-restore -c Release
    dotnet run --project tests/CircuitWeave.P10.ToolBridge.Security/CircuitWeave.P10.ToolBridge.Security.csproj -c Release --no-build
    git diff --name-only origin/main...HEAD

This dedicated test suite is a console smoke (not an xUnit runner): use
dotnet run rather than implying dotnet test has executed. Its tests
invoke real /usr/bin/printf, yes, dash, sleep, false; verify exact
source/tool digest, deterministic replay, mutation and cancellation.

* Main revision read through GitHub connector: DONE,
  4119439cbab0836d0452a81becd530c663b81887.
* Exact-base feature branch created by GitHub connector: DONE.
* Local git fetch/switch: NOT RUN (github.com is not resolvable in container).
* Local dotnet --info, restore/build/run: NOT RUN (no dotnet installed).
* GitHub Actions dedicated workflow: added, check actual CI result separately.
* Full solution build, RTL simulation, formal, CPU equivalence: NOT RUN.

## Status and deferred integration

Code + tests + own workflow: implemented. Real CI qualification: pending
until green CI can be read, no assumed pass. CONDITIONAL GO only for a
trusted Linux toolchain and executed bounded process checks.
NO-GO for malicious executables, hostile workspaces, atomic descriptor
execution, formal verification, verified bindings or accepted RTL.
No auto-merge. P00 interface remains unchanged. Tool-specific output
policy and Studio native tool queue/IPC (EXT-ST-05) require a later
serial integration or an external consumer PR, not changes in P10.

## CI bugfix ledger

- Run 42749135509 restored successfully on .NET SDK 11.0.100-rc.2.26504.105,
  but compilation failed with CS0160 (unreachable ObjectDisposedException catch
  after InvalidOperationException); fixed on the P10 branch in commit
  b7b67a0b55aa9274e762423624837a4479642e28.
- The Ubuntu runner exposes /usr/bin/printf, yes, sleep and false as root-owned
  system symlinks to one coreutils binary. To preserve existing smoke compatibility,
  trusted root-owned links in secure directories now resolve recursively and their
  target paths are requalified; user-mutable symlinks remain refused.
- Latest post-fix build and run: CHECK ACTIONS before GO.
