# Core status recheck r14 · bounded source-derived byte-array projection · 2026-12-14

## Snapshot and scope

Core HEAD at the R38 verification was `382efc8b50260febffb60c2268a5a707753dfc19`; before this receipt the worktree had 30 dirty paths (21 code/test and nine documentation). SDK pin and active SDK were `11.0.101`. The new receipt adds one documentation path, bringing the current count to 31 (21 code/test and ten documentation).

R38 adds a test-only Roslyn operation projection for the exact body shape of a static, non-generic `byte`-returning method with parameters `(byte[] memory, int readIndex, int writeIndex, byte value)`. The fixture `Fixture.Exchange` has three body operations in order: load `memory[readIndex]` into a byte local, assign `memory[writeIndex] = value`, then return `memory[readIndex]`. The projection binds each receiver, index, value and return element access to its formal symbol and reports `ReadMemory@v0 → WriteMemory@v0→v1 → ReadMemory@v1`. It records the normalized method-body SHA-256 `15d1367d4a51a4094586c509e7f01694b7393afc411f19b6eb4478541276ed38`.

The compiled Roslyn fixture has no error diagnostics. Its check binds the source index roles to a separate bounded transition-model descriptor and refuses a method without the write, a wrong write-index mutation, and a wrong read-index mutation. The existing finite-memory evaluator/oracle runs separately in the full runner; this source projection is not executed against a byte array and is not connected to that oracle. Thus source-derived operation ordering is checked, but source-to-memory execution equivalence, bounds-fault behavior, array length, aliasing and runtime effects remain unestablished. Extent/target identity are fixture-supplied. This is `DiagnosticOnly`; production memory admission remains `Blocked` under ADR-0020.

## Verification

The exact scoped command sequence ran on SDK `11.0.101` from the Core root; restore/build/full runner exited `0/0/0`. Release build reported zero warnings and zero errors.

```powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
```

The R38 runner banner reports the exact `Fixture.Exchange(byte[], int, int, byte)` symbol, normalized method SHA, read/write/read effect order, fixture-supplied extent, `DiagnosticOnly`, and `productionMemoryAdmission=Blocked`.

Source and binary pins:

- `Experimental/RoslynByteArrayTransitionProjection.cs`: 5,353 B, SHA-256 `08DCD0AC1795CC65B14B626F70215C3102AACC90A1A0A47F5ECD0DB9C0CAC861`.
- `BehavioralEffectTransitionPrototypeChecks.cs`: 73,535 B, SHA-256 `113F5228E8B019C3F785EF553212CD4FE4C964EBF63700CA0BD7A149FB512A5D`.
- Release runner DLL: 932,352 B, SHA-256 `019B731855DDCB6D866FF96971B77B91447D47D3EB9D1FFD8E7D4C16505AF361`.

No separate pinned build/run log file was retained for this replay; command exit records and the exact source/DLL pins above are the available run evidence. No shared/general BIR admission, alias proof, scheduling/composition, canonical HWIR, RTL, publication, or UI integration follows from R38.
