# P00 post-merge audit and corrective actions (2026-11-10)

## Source of truth

PR [#16](https://github.com/yuriyyak23/CircuitWeave/pull/16) was merged
2026-11-10 09:40:52 UTC as `7ce65e740ddc7b49c47c6dcdd8fd38627e6c622a`.
The review started from actual latest `main` SHA
`85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e` and inspected P00
implementation, tests, workflow, the P10 ToolBridge runtime contract and its
Linux trust policy, and the scalar IR validation/ABI. The green #16 CI
[`42748514637`](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42748514637)
ran **before** P10 landed and cannot demonstrate post-merge compatibility.

## Defects and corrections

| Priority | Existing behavior / root cause | Repair limited to P00 paths | Test / gate |
|---|---|---|---|
| P0 | P00 downloaded shared CIRCT under user-owned GitHub workspace, and passed `LD_LIBRARY_PATH` to child; newly merged P10 refuses untrusted executable chain and all `LD_*` settings | Workflow verifies pinned archive SHA-256 **before** unpacking to root-owned `/usr/local/libexec/circuitweave-p00`, registers its root-owned lib path with privileged `ldconfig`, passes no loader overrides to ToolBridge | Real CIRCT `--version` and `--export-verilog` against root-owned tool; P10 LD_ refusal negative test; 2148-vector Icarus oracle and forced output mutation |
| P1 | Full scalar validator permits graphs much larger than safe recursive/emit budget | Prevalidation guard, max 16 ports/257 total nodes; name length limit 128 | Oversized but structurally legal candidate rejected HWC0702 |
| P1 | `%nXXX_sign`/`%nXXX_fill`/`%nXXX_zeros` could clash with a separately declared user node/port, producing invalid MLIR and tool-dependent diagnostics | Deterministic collision-free SSA helpers, preserving original Golden output when no collision | Additional valid HWIR node with colliding name; no duplicated SSA declarations |
| P1 | SafeName allowed reserved SystemVerilog tokens (`module`, `wire`, etc.), causing export to generate invalid syntax | Reserved-name rejection and length constraint | Revalidated reserved module name rejected HWC0702 |
| P1 | Version banner was tested by substring only; output success accepted any string containing one module name and any `endmodule` | Exact release banner *line* check; exactly one top-level module and one closing terminator | Mocked banner-suffix mismatch HWC0708, multi-module/partial output HWC0707; actual CIRCT remains mandatory for positive |
| P1 | A failed/canceled write before tool call left `cw_<digest>.mlir` behind forever, poisoning replay/DoS | Enclose temporary file creation, write, export and cleanup under one ownership-aware `try/finally` | Simulated pinned bridge timeout, failure, pre-existing file sentinel; fail closed and preserve others' files |

All tool hashes and Golden provenance remain unchanged:
Golden `6946ccab9d888f7dae0a4d8e18480f436138acd9`,
blob `c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc`;
CIRCT `firtool-1.160.0`, release archive SHA-256
`1dd7ecc0b24706c77da9f09a0578ccfd9385773271e83321737d255f2d86c823`,
`circt-opt` SHA-256 `187c0c0f0f1464a58997a3e99ca96560cc002b97276cc38c12c28addf0112c4e`;
Icarus 12.0 binary SHA-256
`f5036494e3adabe20f064adbcf1717f6de65c4688773899ae08534d09dd80bf1`.

## Requirement → change → positive/negative/mutation → acceptance

- `ScalarCirctMlirLowerer.LowerToMlir`: semantic validation and canonical digest remain mandatory; new budget, safe names, and helper IDs. Positive: original Golden and reversed operation order. Negative: unknown opcode, signedness, missing signals, state, too-large graph, reserved name, deliberate helper collision. Gate: no invalid candidate emitted.
- `CirctScalarCandidateEmitter.EmitCandidateAsync`: immutable SHA-pinned external CIRCT, typed errors and workspace cleanup. Positive: same Golden→MLIR→SV digests across two real invocations, then independent Icarus. Negative: unknown tool, hash mismatch, forbidden loader env, wrong banner, tool failure/truncation, duplicate modules, pre-existing workspace sentinel. Gate: only candidate result, never trusted evidence.
- `CirctCliBackend.EmitAsync`: unchanged refusal HWC0709, zero accepted RTL files. Gate: **NO-GO** for accepted RTL.
- `cw-p00-circt-recovery.yml`: root-qualified executable, trusted shared-lib installation and complete replay+fault CI, not a synthetic fake compiler. Gate: no GO until new CI on corrective PR HEAD is green.

## Reproduce (dedicated Ubuntu workflow)

```bash
git diff --name-only origin/main...HEAD
dotnet restore src/CircuitWeave.Backend.Circt/CircuitWeave.Backend.Circt.csproj
dotnet build src/CircuitWeave.Backend.Circt/CircuitWeave.Backend.Circt.csproj -c Release --no-restore
dotnet restore tests/CircuitWeave.P00.Circt.Recovery/CircuitWeave.P00.Circt.Recovery.csproj
dotnet build tests/CircuitWeave.P00.Circt.Recovery/CircuitWeave.P00.Circt.Recovery.csproj -c Release --no-restore
# Golden checkout, pinned CIRCT root-owned install, ldconfig, CIRCT/Icarus
# setup and complete source/lock/HWIR/RTL digests are in the dedicated workflow.
```

## Status / integration boundary

New corrective PR test run **NOT RUN** at initial authoring; inspect its own
GitHub Actions run and update the PR body with actual result before merge.
The original PR #16 green run is historical reference only.
Local `dotnet`, `circt-opt`, `iverilog` NOT RUN in the model runtime because
these tools are not installed there.

A separate unrelated **current-main** regression was observed:
[`net11-scaffold` at `85c45bea`](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42804872870)
fails with CS0246 `UnqualifiedStudioMappingVerifier` in
`tests/CircuitWeave.StudioPublication.Smoke/Program.cs`. This is
**outside P00 allowlist** and is deliberately NOT changed here.
Full-solution green is therefore not claimed. Formal/independent ladder
and source→lock→target acceptance remain serial INT-04 (P00/P06/P08).

**Conditional GO** for the same tiny source-projected scalar combinational
candidate only after the corrective P00 workflow passes; **NO-GO** for accepted
RTL, formal equivalence, CPU, target or verified bindings.

### Corrective CI failures observed in this PR

- [run #42806655841](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42806655841): P00 library/harness built (0 errors); integration failed HWC0706/CW-TB-020 before testing intentional bad SHA-256, because P10 rejected an executable path ancestor.
- [run #42806913697](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42806913697): stripping archive group/other writable bits was insufficient. Actual log revealed **/opt owner=0 mode=777** on the hosted runner. P10 correctly rejects the entire ancestor chain, not just the binary mode. The workflow now installs to root-owned `/usr/local/libexec/circuitweave-p00` with a complete parent-directory mode log and unchanged archive/executable SHA pins. New-head CI must be green before merge.
