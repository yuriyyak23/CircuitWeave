# EXT01 — Immutable external EDA tool profiles and action planning

**Base:** CircuitWeave main 4457b4f7222b3325154365e43ca30092d0bd51d3 (merged #48, #49).
**Owner:** only ToolBridge/External and independent EXT01 tests, workflow, document.
**Status:** scoped immutable **data-only planner implemented**; .NET11 CI, real native EDA execution and hardware proof are not automatically qualified by this PR.

## Implemented

- Immutable copies of explicit PinnedTool ID, absolute canonical executable pathname and SHA-256; exact declared native version; Linux OS, provider/capability/protocol/input and output formats.
- Fixed argv with precisely one @input:role substitution per immutable source identity. SHA-256 checks actual input bytes, exact size, role, format, canonical workspace path and no symlinks/relative traversal. No script inputs, implicit PATH, shell execution, network fetch or runtime discovery.
- Per-action wall-clock, CPU milliseconds, RSS byte and output-character **requirements**, together with SPDX expression, upstream HTTPS, SHA-256-pinned NOTICE and SBOM references. These are mandatory metadata assertions; external license verification is still required.
- Domain-separated length-prefixed SHA-256 digests for immutable profiles and fully bound actions (includes sorted closure and environment, fixed argv, OS and exact resource budgets), independent of caller collection mutations and dictionary order.
- Read-only IExternalToolCapabilityView projection filtered by exact operator-supplied registered ID, binary path and SHA. Not another executor or tool registry. Unknown capability/format/role rejected.
- PlanAsync returns a ToolInvocation compatible with existing IHardwareToolBridge; Observe validates existing ToolAuditRecord pin, input/output digests, process exit and no truncation, and emits **only an untrusted raw observation with zero qualified artifacts**.
- ExecuteApprovedAsync verifies approval digest and cancellation and **always refuses** CPU/RSS/TOCTOU-unqualified native execution; it does not invoke a process. No unverifiable process launch masked as PASS.

## Security, threat and OS matrix

| Scenario | Decision and limits |
|---|---|
| Linux, root-owned trusted installed binary | Data-only profile/action planning; runtime BLOCKED pending external enforcement |
| Windows or macOS | Refused (strict existing ToolBridge uses Linux statx, not a Windows sandbox) |
| PATH fallback / wrong tool/hash / changed argv | Refused by exact registration preflight; existing runner verifies binary bytes; audit input digest binds argv/path |
| Unknown action/format, env (PATH, HOME, LD_PRELOAD etc.) | Refused |
| Invalid absolute/relative input, symlink, mutated file SHA | Refused during planning |
| Missing/duplicate input closure including real HDL includes | Explicit roles checked; arbitrary HDL recursive include closure **not established** |
| Changed input after preflight and before tool file open | **TOCTOU remains**; mutable-workspace execution BLOCKED |
| Zero timeout, cancellation, output overflow or nonzero tool exit | Invalid budgets refused; canceled plans propagate; truncated/nonzero observations refused. Existing bridge owns real kill/timeout behavior |
| CPU, RSS, disk, network, plugins, detached descendants | No cgroup/seccomp/namespace enforcement in current bridge: **runtime BLOCKED** |
| Tool exit code 0 or HDL syntax passes | Raw observation only. Not independent source-to-RTL equivalence evidence |

Trust boundary: qualified *operator-supplied profile + actual input hashes -> deterministic candidate action plan -> blocked native execution*. The existing runner uses Process.Start by pathname after hashing; executable path TOCTOU is mitigated by trusted Linux root-owned paths, **not** eliminated by fexecve. Privileged filesystem attacker, malicious installed tool, hostile workspace and loader/plugin dependency changes remain out of scope. This package does not rewrite PinnedProcessToolBridge; corrections outside allowlist need separate review and PR.

## Native tool/OS/SBOM/NOTICE qualification

No EDA binaries bundled, installed, downloaded, hashed or executed in EXT01. Pin fields are required from a reviewed external profile but none is qualified here. A real native profile must independently record tool version/commit, sha256 of installed executable AND transitive libraries/plugins, SPDX, NOTICE, SBOM and redistribution permission including selected target/IP. A version string without an executable and dependency qualification is not proof of the runtime version.

| Upstream | Linux | Windows | Exact binary version/hash, SPDX/NOTICE/SBOM | Invocation |
|---|---|---|---|---|
| [CIRCT](https://github.com/llvm/circt) | planned | blocked | NOT PINNED / license review pending | NOT RUN |
| [Verilator](https://github.com/verilator/verilator) | planned | blocked | NOT PINNED / license review pending | NOT RUN |
| [Yosys](https://github.com/YosysHQ/yosys) | planned | blocked | NOT PINNED / license review pending | NOT RUN |
| [slang](https://github.com/MikePopoloski/slang) | planned | blocked | NOT PINNED / license review pending | NOT RUN |
| Synthetic coreutils /usr/bin/printf profile | data-only test fixture | blocked | dummy digest/version and LicenseRef-UNQUALIFIED-TEST; **not a real pin** | NOT RUN |

## Reproducible tests and honest evidence

Pinned SDK request from global.json: **11.0.100-rc.2.26504.105** (latest patch roll-forward), target net11.0 / C# 15.

    dotnet --info
    dotnet restore tests/CircuitWeave.EXT01.ToolProfile/CircuitWeave.EXT01.ToolProfile.csproj
    dotnet build tests/CircuitWeave.EXT01.ToolProfile/CircuitWeave.EXT01.ToolProfile.csproj --no-restore -c Release
    dotnet run --project tests/CircuitWeave.EXT01.ToolProfile/CircuitWeave.EXT01.ToolProfile.csproj -c Release --no-build
    git diff --name-only origin/main...HEAD

EXT01 uses a standalone executable assertion test program, as P10 does: test entry is **dotnet run**, not a pretend dotnet test PASS. Tests cover stable digests and deterministic replay, deep-copy invariants, version/tool pin changes, unknown capabilities/format/argv, forbidden env, path traversal, script, symlink, changed bytes, timeout budget and cancel, approval mismatch, missing isolation, nonzero/truncated/mismatched audit. Fake IHardwareToolBridge explicitly errors if execution occurs. Synthetic successful raw observation is **not** real EDA invocation nor verification.

**Authoring environment:** dotnet --info attempted -> command not found (127); restore/build/run and dotnet test **NOT RUN locally**. No native tools present in checked PATH (which verilator/yosys/iverilog found none); native version, actual EDA input, process exit, output digest **NOT RUN**. Full solution build **NOT RUN**. Dedicated GitHub Actions workflow ext-cw01-toolbridge.yml attempts actual SDK restore/build/run on Ubuntu; inspect run status before any merge. Any green test confirms *planner fixture checks only*, not native tool qualification.

## Blockers, next steps, ownership

1. CPU/RSS/disk/network limitations, hardened immutable input execution and child-process accounting cannot be imposed by this package without PinnedProcessToolBridge or a separate OS-isolation policy. **No silent edit outside allowlist, no duplicated runner.**
2. Provider-specific language/include/define/target closure, exact native version and transitive dependency digests, input-specific budgets, and upstream SPDX/NOTICE/SBOM review require a real EDA adapter qualification. Arbitrary scripts generated by FuseSoC/Edalize are not approved.
3. Output-file hashing and independent verification ladder remain separate authorities. Neither synthetic tool result nor source syntax can mark accepted RTL.
4. CircuitWeave-Studio consumers, Windows platform security and unrelated modules untouched.

Normative context: [external adoption roadmap](../roadmap/circuitweave/09_External_Tool_Adoption_2026-11-10.md), [provider scaffold](../architecture/external-tools/README.md), [G0-G8](../roadmap/circuitweave/08_Audit_Implementation_Gates.md), [P10 tool security](P10_ToolBridge_Security.md). This scoped PR does not claim full Whitebook parity.

## First GitHub Actions observation (2026-11-10 UTC)

[EXT01 workflow run #42910059646](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42910059646): **FAILURE**, created 21:57:54Z, completed 21:57:58Z. The job API reports **zero executed steps**; GitHub job-log retrieval returned **404 / BlobNotFound**. Consequently this run provides **NO restore, build, test or EDA execution evidence** and cannot be interpreted as compilation/test failure or success. Several unrelated workflows on the same PR also ended within seconds; no root cause is proven by the exposed data. CI provisioning/settings require investigation before a GO decision. Local SDK remains absent. At that reporting time the branch was draft; PR #50 was subsequently merged without recorded EXT01 test execution.


## Post-merge corrective audit (2026-11-11; following merged PR #50)

**Actual original merge:** PR #50 merged as `1e0e2f4a07a96a64a9e2d93206e0315686cc18f7`. Corrective audit base main: `dc638f025bcaf00ad0f2dfd5dfd0595ab6c0232a`. This section supplements, rather than overwrites, the historical report above.

### Findings and scoped remedies

1. **F1 / high: untrusted FIFO/device input can hang on open.** Original preflight checked only whether a path was a directory or symlink and then opened it with blocking FileStream. On Linux, a FIFO with an expected zero-byte input identity can block indefinitely before cancellation. New `ExternalLinuxInputFile` uses `open(O_NONBLOCK | O_NOFOLLOW | O_CLOEXEC)` and `statx(AT_EMPTY_PATH)` on the actual descriptor and rejects anything except a regular file of the expected length. It hashes the same opened fd and rechecks length/position after reading. This is **preflight safety only**: parent-path/byte mutation races and lack of an immutable execution mount still bar native launch.
2. **F2 / medium: missing/invalid paths leaked generic filesystem errors.** Missing files, unreadable components and malformed cwd could throw outside typed EXT01 diagnostics. They now return `CW-EXT01-INPUT` or `CW-EXT01-PATH`; external cancellation is not converted to a success or refusal.
3. **F3 / medium: unbounded caller IEnumerable allocation.** Closure, argv, capabilities, actions and claimed pin/profile lists were materialized before count checks. Each enumeration is now bounded before copying: 64 inputs, 256 argv tokens, 64 capabilities, 128 actions and 128 projected registrations (one extra element is sampled to detect overflow). Input format lists are capped at 32. This prevents infinite iterator or very large metadata exhaustion in these paths.
4. **F4 / medium: incomplete script/interpreter veto.** Exact interpreter basename checks missed versioned `python3.11` and similar tools; argv accepted embedded `--input=@input:source` as an unbound literal, and script-command flags such as `-c`. The guard now rejects those patterns, script flags with `=` values, and a wider set of obvious script extensions. **This is not a complete vendor CLI semantic analyzer**, so unsafe vendor-specific flags and opaque script engines remain a documented NO-GO.
5. **F5 / medium: metadata bounds and CI provenance.** Invalid executable paths or unlimited NOTICE/SBOM/upstream strings were not uniformly refused/bounded. Reference lengths and path validation are now bounded/typed; CPU declarations cap at 3,600,000 ms and RSS declarations cap at 64 GiB (both remain unenforced by the existing runner). The dedicated CI is now configured for `main` pushes as well as PRs; checkout and setup-dotnet action code are pinned to verified Git commit SHAs: `11bd71901bbe5b1630ceea73d27597364c9af683` (checkout v4.2.2) and `67a3573c9a986a3f9c594539f4ab511d57bb3ce9` (setup-dotnet v4.3.1).

### Negative regression additions

Exact test entry remains:

    dotnet restore tests/CircuitWeave.EXT01.ToolProfile/CircuitWeave.EXT01.ToolProfile.csproj
    dotnet build tests/CircuitWeave.EXT01.ToolProfile/CircuitWeave.EXT01.ToolProfile.csproj --no-restore -c Release
    dotnet run --project tests/CircuitWeave.EXT01.ToolProfile/CircuitWeave.EXT01.ToolProfile.csproj -c Release --no-build

Added: a Linux FIFO created by `mkfifo` libc without shell, non-regular directory, missing file, malformed/noncanonical working directory, infinite input/argv/capability/action/registration iterators, versioned Python executable, command flag `-c`, embedded `@input` placeholder, malformed pinned path, oversized supply-chain reference, excessive CPU/RSS budgets and script-command equals-style flag. Every negative path must refuse without invoking the fake runner. Existing digest/replay, cancellation, forged pin/audit and truncation cases remain.

**Verification disposition:** `dotnet` SDK is not available in the authoring container; no C# compilation or test execution is claimed locally. Original PR #50's [EXT01 run #42910059646](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42910059646) failed with zero job steps, and GitHub logs were unavailable. This is **CI-unverified**, not PASS. New PR's run must be inspected for actual restore/build and test steps before merge. Native CIRCT/Verilator/Yosys/slang tests and CPU/RTL proof remain **NOT RUN**.

### Remaining blockers and precise claim boundary

- **B1:** `IHardwareToolBridge` does not expose its private registered-pin list; `ExternalToolCapabilityView` only compares against a **caller-declared** `registeredPins` list and must never be described as independent confirmation of actual runner registration. To qualify runtime authorization requires an API/security review of `PinnedProcessToolBridge` outside this package's allowlist.
- **B2:** The action plan currently exposes `ToolInvocation` data. A separate caller with access to `IHardwareToolBridge` could directly invoke an independently registered tool; `ExecuteApprovedAsync` is a **local fail-closed endpoint, not a global blockade** on all ToolBridge users. Do not hand untrusted projects a bridge instance. The existing bridge's trusted-root path assumptions, missing CPU/RSS/network confinement and mutable workspace TOCTOU remain blockers.
- **B3:** A file list is not proof of complete SystemVerilog `include`, defines, packages, loader plugins or tool dependencies. Explicit declared closure is checked for integrity; semantic completeness remains unqualified. Tool-specific license/SBOM/NOTICE correctness is operator-attested, not independently checked by EXT01.
- **B4:** No external EDA process is executed by this test suite, and a fabricated or exit-0 raw observation is not accepted HWIR/RTL equivalence or a verification-ladder result.

**Post-merge package disposition:** corrective source and new negative regression cases supplied, **no production GO until real .NET 11 CI and subsequent threat-model review**.

### Corrective PR CI observation (2026-11-11 UTC)

The dedicated [EXT01 GitHub Actions run #43019315755](https://github.com/yuriyyak23/CircuitWeave/actions/runs/43019315755) started after opening the corrective draft PR and ended with **failure**; GitHub's jobs API reports the linux-profile-planner job had **no steps** (null), and detailed logs could not be retrieved. Other checks on this same PR similarly failed immediately. This provides **NO evidence that .NET restore, build, negative tests or native tools ran**. The failure cause is not yet confirmed: check repository Actions provisioning/billing/runner configuration out of band. The new PR must remain **NO-GO / draft**, not be merged on the strength of source-only review.
