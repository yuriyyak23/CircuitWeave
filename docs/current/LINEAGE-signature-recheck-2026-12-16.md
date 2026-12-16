# Source→RTL lineage signature recheck

The verifier attestation codec checked only the 256-bit key size. A secp256k1 test key was accepted for signing and verification, contrary to the P-256 contract. The codec now requires the named P-256 curve OID for both operations.

On SDK 11.0.101, the focused Release test reproduced the original acceptance (exit -532462766). After the fix, the Release build and test exited 0 with no build warnings or errors. The test checks a valid P-256 signature, changed RTL binding, independently signed secp256k1 verification refusal and signing refusal. Keys are ephemeral unit-test keys.

Command: `dotnet build tests/CircuitWeave.CSharpHlsLineageSignature.Smoke -c Release -m:1`, then `dotnet run --project tests/CircuitWeave.CSharpHlsLineageSignature.Smoke -c Release --no-build`.

`dotnet build src/CircuitWeave.Cli -c Release --no-restore -m:1` exited 0 with 4,780 existing warnings and 0 errors. No publication or qualification evidence was produced. Source→RTL remains Unmapped without applicable signed v3 evidence and a separately pinned verifier key. Native RTL execution remains NotRun in the absence of an approved pinned emitter.