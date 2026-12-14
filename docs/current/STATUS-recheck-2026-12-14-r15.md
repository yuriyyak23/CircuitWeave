# Core status recheck r15 · source-derived byte-array transition comparison · 2026-12-14

## Snapshot and scope

Core HEAD at the R39 verification was `382efc8b50260febffb60c2268a5a707753dfc19`; before this receipt the worktree had 31 dirty paths (21 code/test and ten documentation). SDK pin and active SDK were `11.0.101`. This receipt adds one documentation path; the current worktree has 32 dirty paths (21 code/test and eleven documentation).

R39 closes the R38 fixture's separate source-shape and model checks into one bounded execution comparison. The Roslyn fixture is the exact static method `Fixture.Exchange(byte[] memory, int readIndex, int writeIndex, byte value)`, with source body `load memory[readIndex] → store memory[writeIndex] = value → return memory[readIndex]`. Its normalized body SHA-256 remains `15d1367d4a51a4094586c509e7f01694b7393afc411f19b6eb4478541276ed38`. The test emits the fixture assembly and invokes the compiled method; its exact typed model is the existing finite-memory `ReadMemory@v0 → WriteMemory@v0→v1 → ReadMemory@v1` transition with fixture-supplied memory target `memory.bytes`, extent 4 and explicit initial bytes `[10, 20, 30, 40]`.

For all 4,096 combinations of read index 0–3, write index 0–3 and byte value 0–255, the compiled method, typed evaluator and independent array transition agree on return value, final bytes, pre-write `memory.read.before` SSA value, memory version 1 and ordered effect trace. The caller's initial image remains unchanged. Four boundary cases compare the compiled C# `IndexOutOfRangeException` with the model's explicit fault snapshot: read index −1 and 4 (the write is not reached), plus write index −1 and 4 after a successful read. Fault cases retain the original bytes and version 0; a write fault's trace and SSA value retain the earlier read while no write is committed.

This verifies one exact non-8080 fixture and a fixture-supplied finite extent. It does not infer array length, target identity, initialization, aliasing, general effect order, CFG memory phis, physical timing, or runtime memory semantics; the independent oracle is a small C# array transition. No production memory admission or shared/general BIR contract changes. The slice remains `DiagnosticOnly`; ADR-0020 memory admission is `Blocked`, canonical HWIR and RTL are `NotRun`.

## Verification

The exact scoped command sequence ran from the Core root on SDK `11.0.101`; restore/build/full runner exited `0/0/0`. Release build reported zero warnings and zero errors.

```powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
```

The runner banner reports `validCases=4096`, `boundaryFaultCases=4`, `effects=read/write/read`, `extent=fixture-supplied`, `disposition=DiagnosticOnly`, and `productionMemoryAdmission=Blocked`. The complete runner log, including terminal exit, is [r39-cwint06-runner-final.log](../../TempEnv/r39-cwint06-runner-final.log), 13,344 B / SHA-256 `92D2C78B273D04E39F951F1291C49A2B3564C67DCA562A78C546A337D9B23686` (`terminal_runner_exit=0`).

Source and binary pins:

- `BehavioralEffectTransitionPrototypeChecks.cs`: 79,271 B, SHA-256 `8E80B34612A931DB972C2217403C056B64AB3ED3842D02B744D348E94074D20F`.
- `Experimental/RoslynByteArrayTransitionProjection.cs`: 5,353 B, SHA-256 `08DCD0AC1795CC65B14B626F70215C3102AACC90A1A0A47F5ECD0DB9C0CAC861`.
- Release runner DLL: 935,424 B, SHA-256 `A5D810BB19C948844A0D0E329963D6C325219F716A182E2EB7BD70417544F9CE`.

The R38 receipt remains historical for its source-shape-only verification; this R39 receipt records the combined compiled-source, model and oracle check. No state/memory admission, alias proof, scheduling/composition, canonical HWIR, RTL, publication, or UI integration follows from R39.
