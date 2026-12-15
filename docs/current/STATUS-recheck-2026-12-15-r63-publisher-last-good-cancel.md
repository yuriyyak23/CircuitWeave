# R63 · Design Set publisher last-good cancellation · 2026-12-15

## Revision and toolchain

Core `.git/HEAD` resolves through `refs/heads/master` to `c5b4faca7bf61bd81673c177213b1a4691cd0695`. `git status --short` crashes on this host (exit `-1073741801`), so dirty inventory is `EvidenceUnavailable`; this receipt does not assert a clean worktree. `global.json` pins SDK `11.0.101` with roll-forward disabled; `dotnet --version` returned `11.0.101`.

## Publisher rollback checks

Extended the existing CW-INT-09 synthetic Design Set publisher suite. The positive baseline publishes two candidate snapshots through the ordinary `StudioSnapshotPublisher`, with the second request pinned to the first manifest SHA. For the cancellation vector, a valid next candidate adds a bounded 16 MiB unindexed diagnostic payload named `000-cancel.bin`. A `FileSystemWatcher` confirms its creation inside the publisher's private `.studio-staging-*` directory, then cancels the caller token while the payload is being staged.

The run requires observed cancellation, byte-identical last-good `studio.project.json`, no partial content-addressed snapshot, and cleanup of the private stage and temporary pointer. Output: `CWSP last-good cancellation PASS: stagedPayload=observed; priorManifestBytes=unchanged; partialSnapshot=absent; stagingAndPointerTemps=cleaned.` The same suite already checks current-pointer refusal after CAS/manifest/artifact mutations and verifies that the last accepted pointer bytes remain unchanged.

Test source pin at execution: `tests/CircuitWeave.CWINT09.Publishing/Program.cs`, 34,823 B / SHA-256 `67e1cc06bdca0fa8b94e89e8f6ad318ae3cbd1c23e1e5304242bda6a718c2d9f`; project file, 381 B / `d6e02713878833a8ab7139a7fe6371ea2e55acbf014b3fc5050a96427bcd4886`.

Scope remains synthetic `CandidateOnly`. No native emitter or CIRCT/ToolBridge run occurred; no RTL, CPU equivalence, or producer admission follows. The publisher verifies artifact integrity and rollback, not hardware correctness.

## Verification

```powershell
dotnet restore tests/CircuitWeave.CWINT09.Publishing/CircuitWeave.CWINT09.Publishing.csproj
# exit 0
dotnet build tests/CircuitWeave.CWINT09.Publishing/CircuitWeave.CWINT09.Publishing.csproj -c Release --no-restore
# exit 0; final build 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT09.Publishing/CircuitWeave.CWINT09.Publishing.csproj -c Release --no-build --no-restore
# exit 0; staged-cancellation retention, CAS refusal/mutation, replay and publisher contracts passed
```

The optional symlink-negative publisher case reports `NOT RUN` because the host raised `IOException` while creating the link. This does not affect the cancellation or pointer-CAS cases.

