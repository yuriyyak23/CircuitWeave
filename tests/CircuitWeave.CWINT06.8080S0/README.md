# Fresh 8080 S0 candidate check

Run against the newest retained 2026-12-08 capture ($current); the run retains the exact AppContainer build assembly and its build-receipt SHA:

```powershell
dotnet run --project tests/CircuitWeave.CWINT06.8080S0/CircuitWeave.CWINT06.8080S0.csproj -c Release
```

Or pass a retained run directory as the sole argument. The runner checks run-manifest links for the Csc capture, build receipt and exact GetLow Roslyn result; it rehashes every captured source and metadata reference before reconstructing the Release/net11.0/C# 15.0 compilation. It compares GetLow/GetHigh/GetValue candidate evaluation with both an independently compiled C# oracle and the assembly recorded by the build receipt, then checks renamed shapes, semantic mutations and missing-narrowing compiler refusals.

This is a CandidateOnly semantic test. The local run manifest and build receipt are integrity links, not signed provenance. The test does not prove that the original Csc child read its response or source files, establish source Git revision/SDK closure, or emit canonical HWIR/RTL.
