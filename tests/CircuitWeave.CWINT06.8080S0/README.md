# Fresh 8080 S0 candidate check

The no-argument runner defaults to retained run `20261208T135056703Z-3108c7684ad5480b90d37dff18d60730` (captured 2026-12-08). It retains the exact AppContainer build assembly and its build-receipt SHA:

```powershell
dotnet run --project tests/CircuitWeave.CWINT06.8080S0/CircuitWeave.CWINT06.8080S0.csproj -c Release
```

Or pass a retained run directory as the sole argument. The runner takes the exact source path from the run's candidate binding and requires a unique byte-pinned Csc source row for it, so it supports both project-relative and project-root-relative capture layouts without guessing. It checks run-manifest links for the Csc capture, build receipt, exact GetLow Roslyn result and CandidateOnly handoff, then joins the handoff's candidate digest, request-SHA claim, exact `Utils.cs` bytes and owned symbol to that same run while requiring `sourceRevision=NotEstablished` and `canonicalHwirStatus=NotRun`. If `roslyn-request.json` exists, the runner verifies its exact bytes against `roslyn-result.json`'s `requestSha256`; the result is itself run-manifest-pinned. Older runs without that artifact report `requestBytes=NotRetained` and establish only the handoff/result SHA linkage. A mutated request SHA must fail the join. It rejects rooted and dot-segment input paths, reparse-point components and byte-length/SHA mismatches before reconstructing the Release/net11.0/C# 15.0 compilation. It compares GetLow/GetHigh/GetValue candidate evaluation with both an independently compiled C# oracle and the assembly recorded by the build receipt, then checks renamed shapes, semantic mutations and missing-narrowing compiler refusals. Exact-run replay logs and byte-pinned receipts are stored beside each retained run under `artifacts/csharp-hls/capture-verifications/`.

This is a CandidateOnly semantic test. The local run manifest and build receipt are integrity links, not signed provenance. The test does not prove that the original Csc child read its response or source files, establish source Git revision/SDK closure, or emit canonical HWIR/RTL.
