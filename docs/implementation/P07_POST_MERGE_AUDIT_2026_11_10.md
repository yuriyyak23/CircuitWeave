# P07 post-merge formal verifier audit — 2026-11-10

**Review baseline:** merged P07 PR #28 at `10a4aca7c935c02655450b2b9d75b03f39c66f60`; current main used for the correction branch: `85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e`. Scope is **only** `src/CircuitWeave.Verification/Formal/**`, `tests/CircuitWeave.P07.Formal/**`, and `docs/implementation/P07_*.md`. No shared contracts, ladder, gate, HWIR, backend, solution or other-pool files changed.

## Verified regression and provenance

Merged P07 initially broke `CircuitWeave.Verification` compilation (C# CS0136 duplicate `c` pattern variable). It failed formal workflow [42749906747](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42749906747) and shared architecture workflow [42749906764](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42749906764). An **existing direct commit on main** `308a67375e6648e453cc50f39ba33dfea1e25f33` renamed that variable before this audit. It is **not** reintroduced as a redundant change.

Independent public Yosys documentation confirms that a miter has a `trigger` output, and a SAT proof can target it. The script should explicitly select the miter module (and not rely on whatever global module selection is current): `sat -prove trigger 0 ... cw_p07_miter`. The correction adds that selection. This remains **candidate-only** evidence.

## Findings and fixes

| ID / severity | Requirement and method | Observed limitation | Correction | Test and acceptance |
|---|---|---|---|---|
| P07-A01 / high | `VerifyAsync`, immutable HWIR digest | Validated HWIR is a record of interfaces exposing mutable lists; reference Verilog was built from those same live collections after digest verification | `FreezeDesign`: copy admitted node operands, ports, contracts, module collections and metadata before fresh semantic admission and reference generation | Existing 8/32-bit SAT/UNSAT plus static graph snapshot check; **no claim of concurrency proof** |
| P07-A02 / high | `StrictPropertySet`, exact property-set contract | JSON deserializer accepted case-insensitive/unknown and duplicate keys, introducing ambiguous ownership of digests and output list | Exact seven PascalCase keys, no duplicate/unknown keys, type validation, bounded OutputPorts, then DTO deserialize | `duplicate JSON`, `unknown JSON`, incomplete property coverage; HWF0700/HWF0704 |
| P07-A03 / high | `VerifyAsync` SAT script, exact selected object | `sat` did not explicitly name `cw_p07_miter`, relying on ambient Yosys design selection | Explicit SAT module selection; no `-ignore_gold_x` | Real add8/add32 UNSAT and real arithmetic/sign-bit SAT+VCD, when pinned external solver is available |
| P07-A04 / medium | Returned `VerificationEvidence`, evidence audit consumers | New P06 DTO fields `ToolBinarySha256`, `ToolVersion`, `TargetDigest`, `InputSha256`, `OutputSha256`, `DiagnosticCode` were left at default despite local ledger having pins | Populate exact fields for conclusive runs; stable diagnostic codes for Blocked and Failed | Positive test compares target/pins/property-set/proof-log hashes; Blocked code assertions |
| P07-A05 / medium | `VerifyAsync`, fail-closed bad providers | Unavailable/null custom tool registry could throw outside the typed refusal path | Null registry/empty pin refuses HWF0707; other non-catastrophic failures return HWF0713 Blocked | Unit null registry, missing solver, stale SHA/version, timeout, cancellation |
| P07-A06 / medium | Scalar reference admissibility | New HWIR module ClockDomains collection was not explicitly checked by P07 | Refuse `ClockDomains.Count > 0` | Existing sequential RTL mutation and HWIR rejection; timing profile remains combinational |
| P07-A07 / medium | `FormalProcess.CheckPin`, stable tool identity refusal | Malformed/null SHA fields in external pin could escape as an untyped null exception | Null/empty fields return HWF0707; avoid blind `pin.Sha256.Length` access | New malformed-pin test must return Blocked/HWF0707 |
| P07-A08 / high | SAT verdict authority | A free-form substring in solver stdout was accepted as proof state | Require **exactly one line** anchored to the real `SAT proof finished - ...` marker and exit code 0 | Real miter SAT/UNSAT tests required; no synthetic log equated to proof |
| P07-A09 / medium | Immutable artifact manifest | Test harness checked manifest digest but not every referenced artifact's hash | Test verifies all ledger entries have unique filenames and recalculates SHA-256 for each generated file | Real positive/mutation harness once externally pinned solver is available |

## Regression matrix: commands and evidence status

```bash
dotnet --info
dotnet restore tests/CircuitWeave.P07.Formal/CircuitWeave.P07.Formal.csproj
dotnet build tests/CircuitWeave.P07.Formal/CircuitWeave.P07.Formal.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P07.Formal/CircuitWeave.P07.Formal.csproj -c Release --no-build -- --unit
# Requires the PRE-APPROVED binary pin; never self-pin for qualification:
CW_P07_YOSYS_PATH=/usr/bin/yosys \
CW_P07_YOSYS_VERSION='<exact vetted version>' \
CW_P07_YOSYS_SHA256='<reviewed SHA256>' \
dotnet run --project tests/CircuitWeave.P07.Formal/CircuitWeave.P07.Formal.csproj -c Release --no-build
```

**Current environment:** no local dotnet or Yosys; local restore/build/formal solver **NOT RUN**. GitHub Actions status for the corrective PR is documented in the PR comments/body after execution; do not infer success before observing it. **NO-GO until a green host build and actual external SAT/UNSAT including VCD**. Dedicated CI intentionally returns explicit BLOCKED if independently reviewed `CW_P07_YOSYS_SHA256` / `CW_P07_YOSYS_VERSION` repository variables are missing; do not silently self-pin.

The executor still has no hard per-process memory/cgroup limit; it has per-invocation time and captured-output limits. A real trusted solver installation and independent source/target qualification remain integration gates. No claim about sequential/full CPU equivalence or `accepted RTL`.

**Go scope:** only independently pinned **2-state combinational 1–32-bit** candidates *after* real solver proof and adversarial witness tests. **No-Go:** serial INT-05 gate integration until separately proven source/body closure, lock and target; full HybridCPU and sequential equivalence always No-Go in this P07 PR.

## Correction PR CI observed at audit cutoff

[PR #43 dedicated formal job](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42807387855) is **QUEUED** at last inspection (head `a28f5db6c075a1bbfb0c4692fabe20a13127c53d`), not passed. Current revision requires re-running after any further changes. The additional anchored-verdict and ledger-hash changes were committed after the referenced queued run; it is **not** evidence for the new head. No green build or genuine SAT/UNSAT result can be claimed while queued. The original P07 workflow failure is historical, and its CS0136 source issue was independently fixed in main by commit `308a673` before this branch.
