# CWINT06 bounded loop: ordered UInt64 recurrence pair

This focused S2/U4 fixture checks the current generic Roslyn path for two ordered `ulong` recurrence locals at literal loop bounds 0, 1, and 16:

```csharp
acc = unchecked(acc + state);
state = unchecked(state ^ acc); // consumes the updated accumulator
```

The exact owned methods return either `acc` or `state`. Both inputs, both recurrence values, and the result are unsigned 64-bit bit-vectors. Addition wraps modulo 2^64; XOR is total and fault-free. The extracted design is pure, combinational, and has no state, memory, channel, assertion, instance, or effect nodes. No general loop bound, third recurrence local, checked arithmetic, or effectful call is included in this admitted profile.

An independently compiled C# oracle checks seven boundary values in a 7×7 cross-product and 2,048 deterministic vectors for each of the six methods. The fixture detects an add-to-subtract mutation and mutation of the first second-update input to the original `seed`; source-order swapping, checked overflow, a runtime bound, a third local, and an effectful helper call must refuse. Each positive candidate remains `CandidateOnly` and round-trips the prototype payload byte-for-byte.

Run with SDK `11.0.101`:

```powershell
dotnet build tests\CircuitWeave.CWINT06.BoundedLoop.UInt64Pair\CircuitWeave.CWINT06.BoundedLoop.UInt64Pair.csproj -c Release --no-restore -v:minimal
dotnet run --project tests\CircuitWeave.CWINT06.BoundedLoop.UInt64Pair\CircuitWeave.CWINT06.BoundedLoop.UInt64Pair.csproj -c Release --no-build
```

Pinned build/run logs and results are in [`artifacts/csharp-hls/semantic-slices/20261210-cwint06-bounded-loop-u64-pair-r1`](../../artifacts/csharp-hls/semantic-slices/20261210-cwint06-bounded-loop-u64-pair-r1/).

This test does not establish source revision, strict canonical HWIR admission, RTL, publication, or general S2 support.
