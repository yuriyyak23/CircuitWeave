# EXT11 — Offline Edalize/FuseSoC EDAM plan; execution is **BLOCKED**

Date: 2026-11-11. Base reviewed: CircuitWeave main commit
`4457b4f7222b3325154365e43ca30092d0bd51d3` (merge of PR #49);
PR #48 and #49 merged. The reviewed provider scaffold has only
`IExternalEdaFlowPlanner` and the opaque
`ExternalEdaFlowPlan` DTO. The existing
`IHardwareToolBridge` / P10 process pin bridge is **not** a filesystem, network,
child-process or container sandbox. No dependency on a not-yet-merged CW-01/CW-08 API.

## Scoped result and trust boundary

`OfflineEdamFlowPlanner` implements
`IExternalEdaFlowPlanner.PlanAsync` against an in-memory **trusted import of
EDAM JSON bytes**, never against paths, cores, remote registries or Python code.
It produces a data-only, unqualified plan and a detailed read-only snapshot.
The caller supplies an exact EDAM SHA-256, a closed list of relative file pins,
closed dependency pins, and asserted provider package version/digest for FuseSoC
and Edalize. The planner checks internal consistency and canonicalizes an
input-lock digest plus generated-plan digest. All collections and bytes are
snapshotted before being exposed; repeat planning is deterministic.

This is a deliberately **strict subset of Edalize EDAM**, not full EDAM
support and not native FuseSoC core parsing. Exactly these JSON keys are
accepted:

```json
{
  "name": "fixture",
  "toplevel": ["top"],
  "files": [
    { "name": "rtl/top.sv", "file_type": "systemVerilogSource" }
  ]
}
```

The upstream [Edalize EDAM API](https://edalize.readthedocs.io/en/latest/edam/api.html)
defines `toplevel` as a **list**. EXT11 admits exactly one safe module
name in that list. A scalar string, zero tops, or multiple tops must be
explicitly refused (rather than silently selecting the first element).
The public `TopLevel` snapshot field holds the single selected name.

Allowed file types and required, lower-case source suffixes:
`systemVerilogSource` → `.sv`, `verilogSource` → `.v`,
`vhdlSource` → `.vhd` / `.vhdl`. Headers (`.svh`, `.vh`),
script extensions (`.sh`, `.py`, `.tcl`), and source type/extension
mismatches are refused. Paths are bounded case-unique portable
relative ASCII components (no leading/trailing dot components, Windows
reserved device names, drive, backslash, slash-root, URL, glob,
dot/dotdot, colon or shell metacharacters).
Only `name`, `toplevel`, and `files` are admitted.
Any other root/file property, including `hooks`, `scripts`,
`parameters`, `tool_options`, `downloads`,
`environment`, or `network`, is rejected, rather than
treated as inert. Exact duplicate and case-aliased paths and duplicate JSON
keys are rejected. Maximum document size 64 KiB, 128 files, 128 dependencies,
maximum JSON depth 8. The planner does not generate, execute or even inspect
backend instructions.

**Important distinction:** an SHA in the input content lock is an *asserted
expectation* of another artifact. The planner has no filesystem capability,
therefore it does not prove the on-disk file bytes, resolve symlinks, verify
Python wheel contents, inspect executable version/hash at launch time,
establish dependency transitivity or enforce provenance. Calling a plan
"pinned" means the expected identities are explicit, **not** that a
trusted provider or OS runner attested them. It emits no Verified evidence.

`RefusingIsolatedEdaFlowExecutor.ExecuteAsync` unconditionally rejects
with `CW-EXT11-NO-SANDBOX`, including when both an approval string and
a well-formed policy are supplied. Cancellation throws before any action.
There is **no implementation path** from EDAM to subprocess, shell,
Python, FuseSoC, Edalize, ToolBridge or auto-execution. The planner cannot
elevate a proposed binding, accept RTL, satisfy G0–G8 or bypass the
independent `IHardwareVerificationLadder` / evidence authority.

## Sandbox policy / threat model (declarative, not enforced)

Adversary: user-supplied HDL packages/EDAM, malicious filesets, hostile
transitive dependencies, arbitrary hooks and generated commands; a locally
modified binary; untrusted symlink or junction; environment and workspace
secrets; an indirect downloader; a nested process that outlives the parent;
output/time/process/resource exhaustion; tool success reinterpreted as
independent proof.

| Boundary | Data-only admission or required future enforcement |
| --- | --- |
| Input/output mounts | Proposed virtual mounts exactly `/input` (read-only) and `/output` (only writable destination); no mounts actually created; user host workspace never mounted by this package. |
| Network | `NetworkDenied=true` is required for any future runner; no socket or download logic exists in planner. This package does not attest a network namespace. |
| Workspace secrets | `HostSecretsDenied=true` (no HOME/tokens/SSH/credentials); no filesystem reads in planner. A future runner must prove host secrets are absent. |
| Native tool supply chain | Exact IDs `fusesoc` and `edalize`, non-floating versions and lower-case 64-hex digests are **input assertions**. An executable, its Python runtime/import graph and indirect child binaries must each be independently measured/pinned before enabling execution. |
| Commands/child processes | Refuse unknown EDAM keys, scripts and tool options. Never call Python/shell or ToolBridge. A future sandbox must intercept/deny all unapproved descendants, plugins and dynamic executable loads. |
| Paths | Reject traversal, absolute paths, URLs, case-aliased names. Host symlinks/hardlinks/TOCTOU cannot be checked here; they remain execution blockers. |
| Budgets | Future policy requires at most 16 descendant processes, 16,777,216 output bytes and 2-minute timeout, plus whole-tree termination on cancellation/timeout. These are reviewed **requirements only**: no CPU/memory/disk quota, process-tree enforcement or output capture is implemented. |
| Approval | Separate explicit user consent and sandbox attestation are both necessary but not sufficient; this implementation refuses even when consent is present. |
| Promotion | Output roles carry `unqualified.` prefix; no claim of Golden C# equivalence, admissible binding or evidence. Exit code is irrelevant. |

`ProposedEdaSandboxPolicy.Review` tests the policy *declaration*,
not the host kernel, mounts, network, output files or child tree. This
distinction is intentional. A future isolated runner requires a separate,
reviewed, OS-specific sandbox, content-mounted read-only inputs, checked
native executable and dependency digests, parent/child accounting,
network namespace/deny-all policy, secret-less identity, disk/CPU/memory
budgets, output integrity, robust process-tree cancellation, audit log and
real end-to-end negative tests; nothing here certifies those capabilities.

## Negative fixtures

The dedicated console smoke project
`tests/CircuitWeave.EXT11.IsolatedFlow` checks the normative single-item
EDAM `toplevel` array and rejects string/empty/multiple/unsafe top levels.
It tests real format-consistent `.sv`, `.v`, `.vhd` and `.vhdl`
positive fixtures and spoofed shell/Python/Tcl files labeled as HDL;
it rejects Windows CON/AUX/NUL/COM1/LPT9 device names and trailing
dot path segments. It additionally checks immutable input
snapshot, deterministic replay, SHA/version/ID pin mismatch, missing/case
aliases in closure, duplicate JSON properties, malformed JSON, oversized
document, unsupported source type, opaque backend options, hooks and nested
script, foreign binary, secret environment, PATH, network download,
network-enabled manifest, relative-root traversal, Windows drive, URL,
backslash and shell-metacharacters. It additionally reviews fixed mount,
network, secret, PATH, descendant, output-byte and timeout policy settings;
then asserts that **even an explicitly approved request is refused**. All
negative fixtures are inert JSON strings. No actual malicious program is run.

## Test and tool audit — current execution environment

| Check | Exact invocation / input | Status |
| --- | --- | --- |
| Repository revision | GitHub main `4457b4f7222b3325154365e43ca30092d0bd51d3` | PASS (metadata checked on 2026-11-11); PR #48/#49 merged |
| Host SDK | `command -v dotnet` | ABSENT; no .NET SDK, no build or test attempt |
| Native tools | `command -v fusesoc; command -v edalize` | ABSENT; no version/hash or binary invocation to report |
| Sandbox | `command -v unshare` | A command exists, **not** proof of secure namespaces or process-tree enforcement; execution BLOCKED |
| Project build | `dotnet build tests/CircuitWeave.EXT11.IsolatedFlow/CircuitWeave.EXT11.IsolatedFlow.csproj -c Release` | NOT RUN locally, SDK absent |
| Negative tests | `dotnet run --project tests/CircuitWeave.EXT11.IsolatedFlow/CircuitWeave.EXT11.IsolatedFlow.csproj -c Release` | NOT RUN locally, SDK absent |
| dotnet test | Not an xUnit/NUnit/MSTest project: this is a dedicated, dependency-free console assertion runner, aligned with existing P08/P10 smoke style | NOT RUN (would not execute assertions) |
| EDA/child invocation | None permitted; sample EDAM `rtl/top.sv` and synthetic assertion-only SHA pins | BLOCKED, not PASS |
| Native tool exit code | N/A — no subprocess attempted | NOT RUN |

CI workflow `.github/workflows/ext-cw11-flow.yml` configures the repository
SDK pinned by `global.json` (`11.0.100-rc.2.26504.105`),
then invokes `dotnet --info`, `dotnet restore`,
`dotnet build ... --no-restore -c Release`, and
`dotnet run ... --no-build -c Release` twice, for Linux/Windows/macOS.
It also enforces the exact PR write allowlist. **Do not mark CI as PASS until
actual logs and exit codes exist.** An SDK/setup failure is a failed or
blocked CI lane, not a successful code test.

## Supply chain, licenses and notices

No FuseSoC/Edalize code, Python wheel, RTL, native executable, NuGet package,
license blob, container or network content is bundled or redistributed.
This change uses the existing repository's GPLv3 license; the new C# files
carry `SPDX-License-Identifier: GPL-3.0-only`. No third-party
NOTICE payload is introduced. **SBOM of shipped new third-party components:
empty** (only repository-owned source additions). Transitive build-time
packages still follow the repository's existing dependency graph; no claim
is made here that those dependencies have been reaudited. Version/digest
strings in unit-test fixtures (`fusesoc 2.4.1` /
`edalize 0.6.1` with repeated-letter SHA fields) are deliberately
synthetic and **not** verified upstream releases or production pins.
Before enabling Python-based orchestration, independently resolve exact
release SHA-256, full runtime/dependency SBOM, SPDX and NOTICE, copyleft and
commercial redistribution obligations, target OS and approved EDA tool
licenses. All such decisions are **BLOCKED/UNVERIFIED** today.

Upstream references:
[Edalize](https://github.com/olofk/edalize),
[FuseSoC](https://github.com/olofk/fusesoc),
[CircuitWeave external-tools roadmap](../roadmap/circuitweave/09_External_Tool_Adoption_2026-11-10.md),
[tool-bridge hardening](P10_ToolBridge_Security.md).

**Ready status:** reviewable data-only admission implementation and tests;
execution, on-disk content authenticity, child isolation, native-tool
qualification, device implementation and all independent proofs are
**explicitly NOT IMPLEMENTED**. No automation may reinterpret this as ready
for arbitrary user project execution.


## First GitHub CI attempt (NOT PASS)

At PR #51 head `f3025cec5301ee03b08f69df93d293634074b258`:
[ext-cw11-flow run 42910250175](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42910250175)
reported **completed/failure** across ubuntu-latest (job 130158742086),
macos-latest (130158742668) and windows-latest (130158742676).
The jobs API returned **no steps and no logs URL**; fetching job log
reported HTTP 404 BlobNotFound. The run did not supply any dotnet command,
input/output, native tool exit code, test assertion result or compiler
diagnostic. Cause is **not established** (runner/Actions configuration
requires owner investigation); do not label it a successful or even
executed test. Other main repository workflows for the same commit
also reported failures. Source compilation and console assertions remain
**NOT RUN / UNVERIFIED** after this CI attempt.


## Post-merge audit and corrective branch (2026-11-11)

Audited merged PR #51 against current `main`
`dc638f025bcaf00ad0f2dfd5dfd0595ab6c0232a`, including
later merged EXT packages. New corrective branch:
`fix/cw-ext11-postmerge-edam-audit-20261111`; retain the original
EXT11 write allowlist. No changes to ToolBridge, HWIR, Bindings or
independent evidence authority.

**Findings and corrections:**

1. **EDAM schema incompatibility:** PR #51 read `toplevel` as a
   scalar string, but the official Edalize API specifies a list of
   strings. This incorrectly rejected real EDAM. The corrected
   planner accepts exactly one module in a JSON array and rejects
   scalar, empty, null and multiple values.
2. **False HDL classification:** file type metadata could masquerade
   as a different extension (e.g. `rtl/run.sh` with
   `systemVerilogSource`), undermining the strict read-only
   filelist contract. The corrected planner requires suffix/type
   agreement. No such file was ever executed.
3. **Cross-OS unsafe path aliases:** the original path validator
   accepted Windows reserved device names and trailing-dot
   segments; these now fail on every OS, not just on Windows.
4. **Regression gaps:** add explicit negative cases above, plus
   independent planner digest replay, file-pin mutation and valid
   non-SV language fixtures. The existing hard `NO-SANDBOX`
   executor remains unchanged.

**Remaining intentional scope limits:** this is a narrow, data-only
subset of EDAM, not general FuseSoC/Edalize input compatibility:
EDAM parameters, tool_options, hooks, include_file semantics,
multi-top designs, absolute paths, dependencies encoded in the
EDAM itself and all nested tools remain unsupported. Lock pins
are assertions and never independently verified against disk.
No native EDA version/binary digest or external toolchain is
attested by this scope.

**Build/test status:** local .NET 11 SDK absent (`command -v dotnet`
returned nonzero), so no local C# compile or assertion execution.
The previously merged PR #51 GitHub Actions runs failed before
steps/logs were available; those failures do not establish that
the test code ran. The corrective PR must be assessed by its
own GitHub Actions matrix; until a complete job log exists, the
state is `NOT RUN / UNVERIFIED`, not `PASS`. No FuseSoC/Edalize
binary was invoked and native process execution is still
unconditionally blocked.
