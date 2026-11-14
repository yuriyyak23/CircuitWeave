# Current local Studio consumer check

This optional cross-repository harness compiles the actual current Studio loader,
graph navigation and source navigation APIs from a byte-pinned temporary copy.
It does not modify or build inside the Studio checkout. The copy receipt
`consumer-source-pins.json` lists every copied source/project/configuration hash;
source hashes are checked again after the run. All build and restore outputs use
the isolated output directory. This project is intentionally outside the solution.

From the producer root with PowerShell 7 and .NET SDK 11.0.100:

```powershell
& ./tests/CircuitWeave.StudioConsumer.Local/Run.ps1 `
  -StudioRoot 'C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main' `
  -Manifest @('C:/path/legacy/studio.project.json', 'C:/path/repeat/studio.project.json') `
  -OutputDirectory "$env:TEMP/cw-current-studio-check"
```

The output directory must be new and inside TEMP or the producer checkout. Omit
`-Manifest` to compile and run missing/invalid manifest refusal checks alone.
Publication checks cover loader integrity, graph hierarchy pagination and paths,
source search and Processor partial-member selection, and available captured
source excerpts. Counts are observed, not pinned to a historical capture.
Each supplied publication also supplies a minimal isolated HWIR baseline for
missing-file, stale SHA-256 and digest-matched malformed HWIR refusal checks.

These are consumer API checks. They do not exercise the WinUI desktop, establish
hardware equivalence or promote the consumer's StructuralOnly trust.
