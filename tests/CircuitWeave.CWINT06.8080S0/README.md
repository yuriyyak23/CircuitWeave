# Fresh 8080 S0 candidate check

Select the retained run directory explicitly so stale evidence is never selected by default. The current focused replay used run `20261209T205558567Z-ef5585444c4a461ea42867c847980409`:

```powershell
dotnet run --project tests/CircuitWeave.CWINT06.8080S0/CircuitWeave.CWINT06.8080S0.csproj -c Release -- artifacts/csharp-hls/runs/20261209T205558567Z-ef5585444c4a461ea42867c847980409
```

Optional `--materialize-candidate-hwir <output-path>` writes the exact inner deterministic `hwir/v0.1` bytes reconstructed from the run-pinned `PrototypeCandidateHandoffV2`, after byte-for-byte nested-payload comparison and Prototype semantic revalidation. It also atomically writes `<output-path>.candidate.json` with `candidateHwirV01Encoding=PrototypeValidated/CandidateOnly`, `sourceRevision=NotEstablished`, the run's `canonicalHwirStatus=NotRun`, raw/canonical/candidate digests, and exact run/source/symbol pins. Both destinations must be outside the selected run root, their parent path must contain no reparse point, and they must not already exist. The design bytes are explicitly CandidateOnly: the domain-separated candidate design digest is distinct from the canonical digest and raw payload SHA-256, strict validation is expected to refuse with `HWI0301`, and no RTL is emitted. Example:

```powershell
dotnet run --project tests/CircuitWeave.CWINT06.8080S0/CircuitWeave.CWINT06.8080S0.csproj -c Release -- artifacts/csharp-hls/runs/20261209T205558567Z-ef5585444c4a461ea42867c847980409 --materialize-candidate-hwir artifacts/csharp-hls/capture-verifications/20261209T205558567Z-ef5585444c4a461ea42867c847980409/GetLow.candidate-only.hwir.json
```

The runner takes the exact source path from the run's candidate binding and requires a unique byte-pinned Csc source row for it, so it supports both project-relative and project-root-relative capture layouts without guessing. It checks run-manifest links for the Csc capture, build receipt, exact GetLow Roslyn result and CandidateOnly handoff, then joins the handoff's candidate digest, request-SHA claim, exact `Utils.cs` bytes and owned symbol to that same run while requiring `sourceRevision=NotEstablished` and `canonicalHwirStatus=NotRun`. If `roslyn-request.json` exists, the runner verifies its exact bytes against `roslyn-result.json`'s `requestSha256`; the result is itself run-manifest-pinned. Older runs without that artifact report `requestBytes=NotRetained` and establish only the handoff/result SHA linkage. A mutated request SHA must fail the join. It rejects rooted and dot-segment input paths, reparse-point components and byte-length/SHA mismatches before reconstructing the Release/net11.0/C# 15.0 compilation. It compares GetLow/GetHigh/GetValue candidate evaluation with both an independently compiled C# oracle and the assembly recorded by the build receipt, then checks renamed shapes, semantic mutations and missing-narrowing compiler refusals. Exact-run replay logs and byte-pinned receipts are stored beside each retained run under `artifacts/csharp-hls/capture-verifications/`.

This is a CandidateOnly semantic test. The local run manifest and build receipt are integrity links, not signed provenance. The test does not prove that the original Csc child read its response or source files, establish source Git revision/SDK closure, or emit canonical HWIR/RTL.
