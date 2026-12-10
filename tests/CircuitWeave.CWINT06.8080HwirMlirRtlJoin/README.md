# 8080 Candidate HWIR to ToolBridge RTL join

This test-only fixture is pinned to fresh run `20261210T000430255Z-c3fd4580e7384d3dae4913ca4c20801f`. It reads the exact materialized HWIR v0.1 bytes and sidecar, re-parses and Prototype-validates the payload, lowers that in-memory candidate to MLIR, and checks that the MLIR bytes hash to the value in the existing isolated ToolBridge receipt. It then verifies the receipt's RTL bytes against the independent 65,536-vector verifier receipt and copy.

The fixture does not run the emitter again, negotiate a run mode, or publish a Studio project. The joined artifacts remain `CandidateOnly`; strict validation is expected to refuse with `HWI0301`, strict canonical HWIR is `NotRun`, source revision is `NotEstablished`, admission is `NotEstablished`, and Source-to-RTL remains `Unmapped` pending signed v3 evidence. The captured generator output remains `DiagnosticOnly/NotAdmitted`, with accepted zero-output and generator callback observation `NotEstablished`; this candidate join does not clear `CWHLS1017` or the missing input-closure gate.

Run with the repository's pinned SDK:

```powershell
dotnet restore tests\CircuitWeave.CWINT06.8080HwirMlirRtlJoin\CircuitWeave.CWINT06.8080HwirMlirRtlJoin.csproj
dotnet build tests\CircuitWeave.CWINT06.8080HwirMlirRtlJoin\CircuitWeave.CWINT06.8080HwirMlirRtlJoin.csproj -c Release --no-restore
dotnet run --project tests\CircuitWeave.CWINT06.8080HwirMlirRtlJoin\CircuitWeave.CWINT06.8080HwirMlirRtlJoin.csproj -c Release --no-build
```

On success the fixture atomically creates a bounded receipt at `artifacts/csharp-hls/capture-verifications/20261210T000430255Z-c3fd4580e7384d3dae4913ca4c20801f/hwir-mlir-rtl-join-r2/receipt.json`. It refuses to overwrite an existing receipt and checks a changed in-memory HWIR byte against the externally pinned raw digest without writing or changing prior RTL artifacts.
