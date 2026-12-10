# CW-INT-06 full-width unchecked multiplication

This focused S1/U4 fixture checks name-independent lowering of same-width `unchecked(a * b)` for `int32`, `uint32`, `int64`, and `uint64` under `hwp-scalar-v1`.

## Semantic contract and checks

- Every root is selected by an exact Roslyn type/member/parameter/return signature from the fixture's owned source bytes.
- The candidate graph must have two same-width typed inputs, one `mul`, a same-width typed output, `Overflow.Wrap`, no faults, state, memory, channels, assertions, or instances.
- An independently compiled C# oracle checks edge cross-products plus 25,000 deterministic pairs per type (100,466 total vectors).
- `mul -> add`, signedness and wrong-width mutations are caught. Checked signed and unsigned 32/64-bit multiplication and an effectful post-increment form refuse this pure unchecked profile.

Signed and unsigned unchecked multiplication produce the same low `N` result bits for the same `N`-bit operands: arithmetic is modulo `2^N`. Therefore the value oracle cannot distinguish signedness. The fixture establishes signedness through exact Roslyn symbol types and the HWIR input, output, and operation `HwBitVectorType` metadata; a signed-to-unsigned graph mutation violates that typed invariant.

## CandidateOnly HWIR payload round-trip

For each of the four designs, the public `FailClosedHardwareIrValidator.ValidatePrototypeCandidate` accepts only `CandidateOnly` and retains the `git-commit` provenance gap. The fixture then uses the public `PrototypeCandidatePayloadV1Codec` to create the separately versioned candidate envelope. Its inner payload is deterministic HWIR v0.1 JSON; `CanonicalHwirSerializer.Deserialize` parses it, the prototype validator rechecks it, and candidate-envelope reserialization reproduces the exact bytes and digests.

The strict `CanonicalHwirSerializer.Serialize(HwValidatedDesign)` API is intentionally not called: a Prototype candidate is not an `HwValidatedDesign` and must not be promoted. This fixture verifies the public CandidateOnly payload boundary and parser round-trip; it does not produce strict admitted HWIR or an 8080 artifact. Status remains `CandidateOnly`, source revision `NotEstablished`, strict canonical HWIR `NotRun`, RTL `NotRun`.

## Verification

On SDK `11.0.101`:

```powershell
dotnet build tests\CircuitWeave.CWINT06.FullWidthUncheckedMultiply\CircuitWeave.CWINT06.FullWidthUncheckedMultiply.csproj -c Release --no-restore -v:minimal
dotnet run --project tests\CircuitWeave.CWINT06.FullWidthUncheckedMultiply\CircuitWeave.CWINT06.FullWidthUncheckedMultiply.csproj -c Release --no-build
```

Build exited 0 with 0 warnings/errors; [build log](../../artifacts/csharp-hls/semantic-slices/20261210-full-width-unchecked-multiply-r1/build.log) is 1,462 B / SHA-256 `a00765e68f7a69e9b3f9b341d3301346a07234d5c1cacd2324605b6300a4c325`. Runner exited 0 with 100,466 oracle vectors; [run log](../../artifacts/csharp-hls/semantic-slices/20261210-full-width-unchecked-multiply-r1/run.log) is 2,264 B / SHA-256 `46f9e7e4a6245579d766da958d890eed14a28cefa7aed3f097efe766d2d870d5`. Fixture source SHA-256: `b5eb49d6196aa33b8c889c6e74de042a1479dec19d48c0d30f43566b274b0c15`.

Exact CandidateOnly envelope and inner canonical-payload SHA-256 values from the runner:

| Root | Candidate envelope SHA-256 | Candidate design digest | Inner HWIR v0.1 payload SHA-256 |
| --- | --- | --- | --- |
| `MulI32` | `cc6e3a2bf7e9e2c4ebe30a4bfacd78aec57e80ef12391a2e5fec5c3ad54a72a6` | `e205d76884fbb861cd1c32bab74e03e54ae0b15837fbf953b1d58b51abefdbb2` | `7be3109ed620040816dbf43216f46e65a488734c76c393cd8b1596b84d2e783c` |
| `MulU32` | `efa1c6bba025963ac4b67dcf59fd9afb4707432c62807957a628b49bec08ee9b` | `0762e249821b76cc52fbb861fe9439ad2840b9a48a31bc8ba4b8ad676632302a` | `fd42f5c8213dfcf17eaacab81a42226eaf346be8cd7873270e29a89f05cd4090` |
| `MulI64` | `71ce99e4d781e085281ee00fe08a1de55592a1127573fa5e78d5db4340535d34` | `fdd34d36d6788eedb885e777ffee241c563a85117654f4f78b1711926addc8fe` | `2e6f7020fb3d9c43ca0b1dc8386d81e083f82edb799ac03971595146dc0a5665` |
| `MulU64` | `96c0206ad8036defbcaa4e8cf7b57f3af8beb0f615ef98785fc90767536aa186` | `3b368200c5bf1dfd29bbd4c4d6d773e5a329ccdd69842b759c7324865d313c93` | `30cf5bdc8dd55cc017f72a9fb1c0518d134c0e08a711bf083082c1f8292a56c8` |
