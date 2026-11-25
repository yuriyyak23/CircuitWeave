# CW-R3 — qualified Bridge-v2 candidate-only Core composition

Current status: [STATUS](../current/STATUS.md) and [COMPATIBILITY](../current/COMPATIBILITY.md). This document retains its dated baseline, target dependencies and historical receipts; it does not establish current qualification or supersede approved contracts.

**Scope:** CircuitWeave Core, opt-in. The existing seven `CompilationStage` ordinals and
`cw.build-stage-receipt/v1` are unchanged. HardwareBridge only supplies read-only
software facts; its `Candidate` state is **never** trusted as verified C# source or
accepted RTL. No new runner, P02 authority, native tool registry, or Studio producer.

## Missing edge and implementation

On Core `master@18caf04768df6abf31f5517dbb489e7fea2e1c7e`,
`ProductionCompilerComposition.Create(PinnedGoldenRoslynInputs)` instantiated
`HardwareBindingResolver()` with **no independent source verifier**. The original
single-source P05 frontend and refusal-only `CirctCliBackend` remain intentional.
This PR introduces `CreateQualified(PinnedRoslynCandidateInputs,
RoslynIndependentBindingSourceVerifier)` using the **same**
`HardwareCompilationCoordinator`, original P02 resolver, semantic validator,
P06 ladder, P02 evidence gate, owned session factory and managed scheduler.

`pipeline qualified-candidate` takes a CW-INT-03 v2 index and live workspace
*only as an unqualified transport*. It checks caller-owned expected index and
closure SHA-256, then requires an explicitly approved manifest SHA, an externally
pinned source/request SHA, and a complete independently re-derived P02 lock.
The Roslyn R3-01 verifier recompiles captured sources against captured metadata
and checks exact PE/PDB/method/owned-body graph, separately for **every** binding.
All selected roots must match the approved manifest; multi-source Csc captures
are **Blocked** by the currently single-file bounded frontend, not silently reduced.

The program then uses `ResearchCandidateAsync` only, in a fresh P08
`HardwareBuildSessionFactory` leaf. It refuses unknown/duplicate request JSON
properties, duplicate CLI parameters, missing files, mismatched hashes, linked
paths/ancestors and stale source/target/tool pins. Before and after the P08 call,
and again following publication, it re-imports all indexed files and redoes
Roslyn/P02 source + *all* lock-parent checks. Receipts are content-addressed,
include exactly the legacy seven statuses and a raw receipt SHA, and never grant
independent tool proof. A request cannot inject its own session, lock or manifest.

## CLI

```powershell
dotnet run --project src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -- pipeline qualified-candidate `
  --request C:\pins\candidate-request.json --request-sha256 <external-lower-64-hex> `
  --manifest C:\pins\approved-manifest.json --approved-manifest-sha256 <external-lower-64-hex> `
  --lock C:\pins\qualified-binding-lock.json --lock-sha256 <external-lower-64-hex> `
  --index C:\bridge-readonly\index.json --index-sha256 <external-lower-64-hex> `
  --closure-sha256 <external-lower-64-hex> `
  --bridge-workspace C:\bridge-readonly\capture --assembly-name Fixture.ScalarAssembly `
  --binding-id fixture.scalar.add.v1 --sessions-root C:\core-owned-sessions
```

The trust anchor for the `--approved-manifest-sha256` and all input pins MUST
be external to the Bridge-produced JSON. An attacker who can replace both
source bytes and their CLI pins is not prevented by a SHA alone. The program
does **not** attest Git clean HEAD or externally approved captured Golden bytes.
It refuses an unapproved manifest by hash, but does not implement a new signature
authority. PE/PDB re-emission is limited to the fixed current R3-01 Csc profile;
real Golden options outside that profile remain blocked pending R1/R3.

The current source-to-HWIR composition supports exactly one source and one
metadata-only reference, a single PE and PDB, and a selected scalar method;
multi-v0.3 resolves **all** source/graph parents, but broader multi-method
HWIR admission is still unsupported. The current production `CirctCliBackend`
identifies itself as `circt-cli`, not the `circt` manifest backend, and
refuses native emission. This mismatch is not papered over. A real production
run therefore normally returns `Blocked` and raw exit `2`, with the stage
receipt written under Core-owned sessions; there is no claim of emitted RTL.
The explicit fixture backend in tests exercises the candidate research state
only. Backend `Accepted=true` in that fixture never becomes `AcceptedByCoordinator`.
P06/P02 evidence is not run for candidate-only; no hidden promotion occurs.

## Reproduction and status ownership

```bash
dotnet restore tests/CircuitWeave.CWR3.QualifiedCandidate/CircuitWeave.CWR3.QualifiedCandidate.csproj
dotnet build tests/CircuitWeave.CWR3.QualifiedCandidate/CircuitWeave.CWR3.QualifiedCandidate.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWR3.QualifiedCandidate/CircuitWeave.CWR3.QualifiedCandidate.csproj -c Release --no-build
dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj -c Release
dotnet run --project tests/CircuitWeave.CWINT04.RoslynSource/CircuitWeave.CWINT04.RoslynSource.csproj -c Release
dotnet run --project tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj -c Release
```

`.github/workflows/cw-r3-qualified-bridge-candidate.yml` executes the exact
Core-only commands on the SDK pinned in `global.json`, saves raw exit values,
SHA-256 and log artifacts on the CI runner; CI failure is not a pass.

| Gate | Owner | Result/scope |
| --- | --- | --- |
| CW-INT-03 v2 data-only import | Core reader | Implemented in this opt-in consumer; data only |
| R3-01 Roslyn re-emit + P02 multi-lock | Core source/P02 | Bounded code integrated; full Golden capture not established |
| Core candidate research/session/receipt | Core orchestration | Implemented, tool-unavailable remains Blocked |
| Real Csc invocation options and Golden no-write attestation | HB R1 / R3-03 | NotRun until authenticated original Golden checkout and E2E |
| Multi-document/multi-root frontend lowering | CW-INT-06 | Blocked outside current scalar single-file profile |
| Native approved backend, tool pins, independent oracle | CW-INT-08/11/14; P06 | Blocked/NotRun; no CIRCT RTL claim |
| Evidence promotion/accepted RTL | P02/P06/CW-INT-12 | NotRun by design; requires separate independent authority |
| Native Golden→candidate R3-03 end-to-end | R3-03 | Blocked on actual capture, Csc profile and approved native tool proof |
| Historical P14 and CW-INT-05 fixtures | Core CI | Must remain compatible; CI results separately recorded |

This change never edits Golden HybridCPU-v2, Bridge writer, sibling checkout or
Studio. Source bytes are read only from the explicitly provided workspace; the
only writes are fresh Core-owned session receipts and isolated test temporary data.

**Status:** Implemented as a bounded candidate-only slice; local .NET 11/MSBuild/
Csc/native tools absent = local tests **NotRun**, and no Golden source-no-write
check is claimed. GitHub Actions links and raw exit/log SHA must be reported
from the actual run, not assumed from a merged PR.
