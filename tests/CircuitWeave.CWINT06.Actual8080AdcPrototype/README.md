# Actual emu8080 ADC diagnostic

This focused diagnostic builds and executes a copy of the exact pinned `emu8080.Core` fixture project. Its only disposition is `DiagnosticOnly/NotAdmitted`; it does not capture an accepted complete Csc-input set or establish source-to-binary lineage, and makes no U2, Studio import, or RTL claim.

The harness checks all `(A, operand, carry-in)` vectors for `ADC_B/C/E/H/L` and `ACI` (131,072 each), then separately runs the same complete vector space through `ADC_M`, sourcing the operand from `(HL)`. It compares accumulator writeback, CY/AC/Z/S/P flags, PC, cycles, non-target registers, SP, reserved PSW bits, and the unchanged immediate or `(HL)` memory operand. An independent arithmetic oracle derives the expected values using integer addition and even parity from popcount. The script checks that the explicitly supplied project directory matches every pinned source file, then builds the frozen fixture project copied into TempEnv (not the supplied live project).

The Roslyn syntax audit checks source statement order in the pinned helper and ACI: carry read precedes auxiliary-carry update, which precedes SZPC; helper PC increment precedes its return; ACI writes A, advances PC by two, then returns 7. Reordered-source mutation guards verify that this check notices the targeted order changes. This proves only syntactic order in pinned `Ops.cs`, not compiler binding or observed internal effect order. The runtime checks the resulting state only.

Run with SDK 11.0.101 and the explicit project path. The script verifies the source pins and cached logging-package SHA-256, then restores from an isolated local-only package feed under TempEnv:

```powershell
& .\tests\CircuitWeave.CWINT06.Actual8080AdcPrototype\Invoke-Actual8080AdcDiagnostic.ps1 `
  -Emu8080CoreProject 'C:\path\to\emu8080.Core.csproj'
```

The script compares every file in the supplied project directory with the source pins, then copies the pinned fixture source and its pinned `emu8080.Core.csproj` into TempEnv and builds that isolated copy. Restore uses only the locally cached package whose archive SHA-256 is pinned in the script; it does not modify package locks. Source snapshot manifest: `Fixtures/source-snapshot-manifest.json`.


The diagnostic pins the manifest itself to SHA-256 `cb84bf4e7fe83fb4a3837fe3119a716baaba4ff7b7d448309e5598cc19a682e0`. The harness rejects a modified manifest before reading its file pins and checks this refusal with a mutation. This pin establishes the fixture manifest identity only.
