# P13 — Studio producer candidate provenance and immutable publication

**Repository:** `yuriyyak23/CircuitWeave`; **branch:** `feat/cw-p13-studio-producer-provenance`; **base:** `4119439cbab0836d0452a81becd530c663b81887` (latest `main` at branch creation, 2026-11-10).

## Scope and invariant

Producer-only, structural `HwValidatedDesign` candidate packaging. The publisher does **not** run Roslyn, CIRCT, formal verification, the Studio loader or the Golden ISE. It never reports `VerifiedEvidence` or accepted CPU RTL. Existing Studio v1 `cwstudio.project/v1` artifact kinds are retained. Post-merge audit hardening: **producer-only sidecars are not indexed in Studio v1 as `VerificationReport`**. The existing Studio artifact enum has no safe candidate-provenance value; these files remain immutable but unindexed until an independent consumer-version integration gate. They are never independently verified reports. No `CircuitWeave-Studio` files or shared Visualization.Export DTOs are modified.

New additive producer payloads:
- `studio-provenance.json`, schema `cwstudio.producer-provenance/v1`: caller-supplied source/lock/HWIR claims and **actual emitted** HWIR preview, graph and RTL file SHA-256; target identity, toolchain digest, status, `candidateUnqualified` evidence scope; unknown CIRCT transform is `unknown`.
- `rtl-mapping-candidate.json`, schema `cwstudio.rtl-mapping-candidate/v1`, only when an explicit candidate set is supplied. Binds graph node and instance path, bit slice, emitted RTL file SHA, module/signal lexical existence, target identity, toolchain SHA and build ID, never `verified`.
- Existing `cwstudio.retire-trace/v1` and `cwstudio.cycle-trace/v1` JSONL remain transport-only. Trace header must be `candidateUnqualified`, records must be **single-line, compact canonical JSONL** with no extra fields, records must be monotonic and cycle ties ordered by domain. Per-cycle signal dictionaries are ordinal-sorted for deterministic replay.

A P13 publication is **NOT** an attested source↔RTL mapping. Presence of an RTL signal token after stripping comments/strings only rejects definitely absent signals. It does not prove transformed signal identity, width equivalence, timing or functional correspondence. `SourceSymbolDigest` is an upstream assertion, not validated against a semantic Roslyn source closure. Target identity hashes the visible name/family/toolchain digest; it is not a full qualified target lock.

## Requirement → implementation → test → gate

| Requirement | Implementation/method | Positive / negative / mutation test | P13 gate |
|---|---|---|---|
| Stable candidate vs blocked/refused status | `StudioCandidateEvidenceGate.Stages`, `StudioSnapshotPublisher.PublishAsync` | Completed HWIR, explicit NotRun, duplicate stages and forged EvidencePromotion | GO candidate-only; no promotion |
| Pinned source/lock/HWIR/RTL provenance | `Provenance`, `PublishAsync` | Read actual payload SHA, source/lock, RTL bytes; mutation of RTL content/hash | GO packaging; provenance trust unqualified |
| Mapping source node, instance and bit slices | `StudioMappingCandidates.Create`, `Mapping` | Exact graph node/RTL signal; unknown node, duplicate node-instance, absent signal, bad RTL digest, wrong target | GO only as lexical candidate |
| Unknown transformation map fail closed | `Mapping`, `UnqualifiedStudioMappingVerifier` | Disposition verified, missing source/lock, mismatched toolchain, nonexistent RTL; verifier always false | NO-GO independently attested map |
| Strict named artifact inputs | `PublishAsync`, `TraceSupplement` | Valid trace/VCD; duplicate IDs/names, traversal, forged verification report and forged trace header | GO bounded candidate artifacts |
| Deterministic trace JSONL | `StudioTraceExportCodec.Retire/Cycles`, `TraceSupplement` | Ordered retire and cycle/domain; reverse order and forged status | GO transport only |
| Immutable snapshot transaction | `PublishAsync`, `VerifyExistingAsync` | Exact replay, new build snapshot, tampered snapshot refuses, cancellation preserves pointer | GO cooperative atomic file publication |
| Stale active snapshot pointer | `ExpectedManifestSha256` compare while holding lock | CAS replay, new build, stale digest/refusal | GO for CAS-based clients |
| Existing Studio v1 compatibility | Unchanged project/graph/export DTO, versioned extra producer files | P13 JSON/path/digest and no-verification-badge smoke; full Studio consumer integration NOT RUN | Consumer e2e NO-GO |

## Diagnostics

`CWSP1301` malformed stages; `CWSP1302` forged promotion/verification; `CWSP1303` wrong bundle/duplicate artifact identity; `CWSP1304` missing pinned mapping inputs; `CWSP1305` invalid node/instance/target; `CWSP1306` RTL file/module/signal mismatch; `CWSP1307` stale CAS or missing expected manifest; `CWSP1308` bad JSONL/order. Legacy `StudioVisualizationException` messages remain for pre-existing input gates.

## Publication ordering and limits

Exporter emits structural candidate graph. Publisher validates declared bundle hashes, RTL bytes and mapped signal absence, then adds source/lock/HWIR provenance, trace and candidate status. Self-contained `studio.project.json` is included in the v2 domain-separated snapshot digest. The publisher copies caller-owned supplemental byte arrays into immutable staging payloads; a private staging folder is populated and flushed, renamed to `snapshots/<digest>`, reused only after complete byte/hash recheck, then the stable root manifest is atomically replaced last. Request `ExpectedManifestSha256` is a compare-and-swap precondition for the active manifest; mapping updates to an existing workspace must supply it. Legacy builds without explicit mapping may still use the old unpinned overwrite behavior for compatibility and **cannot** claim protection from stale concurrent producers.

Limits: one cooperative lock file, 32 MiB per payload, 96 MiB total, no symlink roots/direct snapshot paths; no guarantee against malicious concurrent filesystem mutations, ancestor symlink replacement, OS crash durability or stale locks. No streaming CPU-scale waveforms. The mock RTL sample in tests is hand-authored and **not generated CIRCT output**.

## Reproducible commands and run log

```sh
git fetch origin main
git switch -c feat/cw-p13-studio-producer-provenance origin/main
dotnet --info
dotnet restore tests/CircuitWeave.P13.StudioPublisher/CircuitWeave.P13.StudioPublisher.csproj
dotnet build tests/CircuitWeave.P13.StudioPublisher/CircuitWeave.P13.StudioPublisher.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.P13.StudioPublisher/CircuitWeave.P13.StudioPublisher.csproj -c Release --no-build
git diff --name-only origin/main...HEAD
```

- GitHub connector latest main at branch creation: `4119439cbab0836d0452a81becd530c663b81887`; open PR count **0**.
- Local `dotnet --info`, restore/build/dedicated smoke: **NOT RUN** (SDK not installed in available execution container).
- Independent formal/RTL simulator/CPU equivalence: **NOT RUN**.
- Initial PR #31 [P13 CI run #9](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42750353212): **FAILURE** (`CS1012`, `CS1513` in `StudioMappingCandidates.cs`); [net11-scaffold run](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42750353459): **FAILURE**. Subsequent unreviewed main commits changed mapping path code; this follow-up starts from latest `main` and must earn an independent green P13 CI run. Do not infer green from successful merges.

## Integration gates / external TODO

- INT-14: requires independently proven CIRCT transformation trace, immutable evidence digest and attestation verification from P06/P00/P08; until then all source↔RTL links are unqualified. Do not bypass with local name heuristics.
- EXT-ST-01/02: Studio loader and UI may consume candidate build-state only after separate versioned consumer parity testing.
- EXT-ST-03: true source/HWIR/RTL cross-highlighting and exact slices require INT-14 plus independent verifier.
- EXT-ST-04: VCD/FST, cycle/retire waveforms and CPU-scale streaming/paging remain Studio/verification tasks.
- EXT-ST-06: private Windows WinUI consumer test is not exercised by P13 workflow. Do not modify `04_EXTERNAL_PROJECTS_TODO.md` outside this allowlist.

**GO** for trusted, bounded producer-side **candidate** packaging after a passing dedicated CI run; **NO-GO** for verified maps, UI source/RTL viewer, CPU waveform viewer or any hardware equivalence claim. No auto-merge.
