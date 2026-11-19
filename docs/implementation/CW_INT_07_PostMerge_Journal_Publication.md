# CW-INT-07 post-merge: strict pass journal transport and candidate publication

**Disposition:** reviewable Core-only integrity slice. No change to Golden C#,
HardwareBridge exporter, Studio authority, proof gate or native execution.
**Base verified 2026-11-19:** `CircuitWeave/master@26724fc70a1cb7c403aa50d8e0f41383202a22ac`.
Prior CW-INT-07 integration: merged [PR #13](https://github.com/yuriyyak23/CircuitWeave/pull/13)
at `3bb7d5925fdc4c9799a0fd51276ad5a14b749a3a`.

## Why this increment

P09 already created an in-memory `HardwarePassExecutionJournal`, but the
original v1 format lacked a bounded strict consumer codec. Therefore an
untrusted consumer could not independently reject duplicate JSON keys,
modified pass plan metadata, stale options, a stale output identity or
noncanonical byte representations. CW-INT-09's existing immutable
`StudioCompilationPublicationService` published an unqualified stage journal
but did not carry an actual CW-INT-07 pass journal into the candidate CAS.

This change closes the candidate artifact transport seam without changing
or creating any execution, scheduling, equivalence or acceptance authority.

## Changed contracts and compatibility

- **New Core-owned `HardwarePassJournalCodec`** in
  `CircuitWeave.Orchestration.PassExecution`. `Seal`, `Serialize`,
  `Deserialize`, and `RequireCandidate` are pure/strict APIs.
- Schema remains **`cw-int/pass-journal/v1`**: the codec preserves exactly
  the original canonical byte layout and SHA-256 definition (lowercase).
  No consumer-facing C# record constructors or field ordinals are changed.
- Reader caps at 16 MiB and 16,384 entries, rejects duplicated/unknown
  JSON properties, noncanonical bytes, missing/invalid canonical digests,
  incorrect exact options SHA, mismatched pass declarations inside waves,
  noncontiguous plan order, duplicate module entries, wrong effects and
  unsorted/invalid child digest identifiers.
- `DeterministicHardwarePassExecutor` now calls `Seal` and
  `RequireCandidate` instead of writing an ad hoc hash. This does not add
  a second worker/scheduler or change cache data.
- When `HardwareCandidateResearchResult.PassJournal != null`, the
  existing `StudioCompilationPublicationService` revalidates the journal
  **and** binds its final canonical digest to the exact HWIR candidate.
  The HWIR-validation stage must be Completed with a message containing
  the journal digest. Only then is `cw-int07-pass-journal.json` added to
  the existing candidate-only immutable CAS snapshot as
  `StudioArtifactKind.CandidateRunProvenance`. This is a new **optional
  artifact**, not a new Studio schema or proof channel. Older candidates
  with no journal publish exactly as before.
- Invalid journal or mutated output refuses the **entire new candidate
  publication**, leaving the previous `studio.project.json` pointer intact.
  The existing Core publication owner remains the sole writer.

## Security, trust and known limitations

A valid SHA proves only integrity relative to the provided bytes. `Seal`
is NOT a trusted signer; a malicious actor who replaces both journal and hash
can create an internally consistent but false narrative. The journal's
original/child pass digests cannot be independently reconstructed without
the actual intermediate module snapshots; this codec checks their declared
shape and content identity, not their relationship to unseen historical HWIR.
The final post digest *is* checked against the real published HWIR bytes.

P09's in-process pass workers are still cooperatively canceled; an
uncooperative callback is not killable by this codec. The existing external
optimizer remains fixed-profile, ToolBridge-gated and candidate-only.
A valid journal never upgrades `Candidate`, `NotRun`, `ReportOnly` or
`Blocked` to `Verified`, RTL acceptance, FPGA result or ASIC signoff.

No new paired HardwareBridge PR is required. No Golden source writes are made.

## Tests and reproducibility

Commands from a clean, pinned .NET 11 checkout:

```bash
git rev-parse HEAD
git diff --check origin/master...HEAD
git diff --name-only origin/master...HEAD
dotnet --info
dotnet restore tests/CircuitWeave.P09.PassExecution/CircuitWeave.P09.PassExecution.csproj
dotnet run --project tests/CircuitWeave.P09.PassExecution/CircuitWeave.P09.PassExecution.csproj -c Release
dotnet restore tests/CircuitWeave.CWINT09.Publishing/CircuitWeave.CWINT09.Publishing.csproj
dotnet run --project tests/CircuitWeave.CWINT09.Publishing/CircuitWeave.CWINT09.Publishing.csproj -c Release
dotnet run --project tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj -c Release
```

Added/reused assertions: canonical serial/parallel journal identity,
roundtrip exact bytes, duplicate key, trailing whitespace, modified
payload, wrong options SHA, reordered waves, stale post-HWIR,
publish+read from existing immutable CAS, tampered child/output identity,
unbound stage, pointer rollback, synthetic Golden byte invariance.
Existing P09/EXT16 suites still own nondeterminism, worker cancellation,
cache poisoning, tool/version/options pins and native profile checks.

**This authoring environment cannot run .NET:** `dotnet --info` produced
`bash: dotnet: command not found` (exit code 127); `git ls-remote`
could not resolve GitHub from the local container (exit 128), so live
repository reads and writes used the GitHub connector. Managed tests,
actual native subprocess outputs, real Golden before/after bytes and CI
qualification must be reported **NotRun** until executed on a qualified
host. GitHub Actions failures without executable job steps are not
evidence of failed unit-test assertions.

**Downstream remains Blocked/NotRun:** CW-INT-06 producer/current source
closure qualification, CW-INT-08 genuine CIRCT candidate, CW-INT-10/11
Golden/native independent equivalence, CW-INT-12 evidence authority,
CW-INT-13 stateful CPU proof and CW-INT-15/16 physical target signoff.
See the [9-seam master plan](../roadmap/circuitweave/11_Compiler_Pipeline_Automation_Master_Plan.md)
and [CW-INT packages](../roadmap/circuitweave/12_CW_INT_Execution_Packages.md).
