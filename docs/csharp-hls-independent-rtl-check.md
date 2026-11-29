# Independent C# HLS add RTL check

`tools/linux/verify-csharp-hls-add-rtl.py` performs a deliberately bounded HWIR-to-RTL check for one unsigned 32-bit or 64-bit combinational root. It reads a Studio publication manifest, requires the selected design-index root to bind a canonical HWIR artifact and a `CandidateOnly` SystemVerilog artifact, verifies artifact lengths and SHA-256 values against manifest and design-index, and refuses HWIR outside two exact profiles: a direct wrap-add `result = a + b`, or the current fixture's `result = (a <= b) ? wrap_add(a,b) : a`. The verifier checks every operation's type, operands, overflow and fault contract before simulating.

Both simulator binaries require caller-supplied SHA-256 pins. The report records their hashes/version, publication manifest and design-index digests, canonical HWIR and RTL digests, and a deterministic vector-set digest. The vector set has seven arithmetic edge cases plus a reproducible number of pseudo-random cases. The verifier also compiles an `a + b` to `a ^ b` mutant and requires Icarus simulation to fail at the first vector whose expected result differs. A passing functional check is still candidate HWIR-to-RTL evidence; it does not establish C#-to-HWIR equivalence.

Example in Ubuntu/WSL, using the system tool pins for the exercised local host:

```text
python3 tools/linux/verify-csharp-hls-add-rtl.py \
  --publication <studio-publication-directory> \
  --root-id hls-smoke-add \
  --random-vectors 256 \
  --iverilog-sha256 a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631 \
  --vvp-sha256 e0a087a4906d5a9cd1b0b85c9b4c2081704c2c9bcd94f224437fc56b15fc440d
```

The tool reads design-index schemas v1 and v3. It does not prove C#-to-HWIR equivalence, source-line mapping, sequential behavior, all RTL behaviors, synthesis correctness, or target qualification. It is one independent HWIR-to-RTL gate for these two arithmetic shapes. Other profiles, root semantics, module hierarchies, or opcodes are refused pending a separately specified verifier contract.

## Fresh current-checkout emission

`tests/CircuitWeave.CWINT06.BoundedRoslyn` also has an optional Linux integration gate that runs directly on freshly emitted `AddUnsigned64` RTL. Set `CWINT05_FIRTOOL`, `CWINT06_IVERILOG`, `CWINT06_VVP`, all three executable SHA-256 pins, `CWINT06_CORE_HEAD`, `CWINT06_TEST_SOURCE_SHA256`, and optionally `CWINT06_INDEPENDENT_RECEIPT`. It requires Icarus 12.0, builds a testbench from the emitted module name, and checks 263 deterministic vectors against C# `unchecked(ulong + ulong)`. It compiles and executes an `a ^ b` mutation and requires the expected `vector 3 mismatch` fatal diagnostic. The receipt binds Core HEAD, test source and test image SHA, canonical HWIR, emitted RTL, firtool, Icarus, vvp and vector-set digests.

The fresh-emission receipt is [here](evidence/csharp-hls-current-add-rtl-iverilog-2026-11-29.json), SHA-256 `78af5f330d0291449d10651fd157ab924ae7371c087e9829bfa31913af39a7d5`. It is a frontend candidate test receipt; it does not carry the `produce` request SHA, Studio publication manifest or producer identity and cannot be substituted for those producer/publication gates.

Focused tests:

```text
python3 tests/CircuitWeave.CWINT05.Cli/test_independent_add_rtl_verifier.py
```

The retained direct-add `hls-smoke-add` publication receipt is [here](evidence/csharp-hls-add-rtl-iverilog-2026-11-29.json); it records its machine-local publication path and exact artifact and tool hashes. A fresh producer publication from CWINT05's project-evaluated conditional-add fixture also passed the v3 design-index path: 135 vectors, with the `a ^ b` mutant rejected at vector 4. The retained direct-add profile rejected its mutant at vector 3. Both report `rtlMapping: Unmapped`; firtool location comments remain candidate metadata. The fresh publication, producer receipt, runtime locks and verifier receipt are retained under machine-local WSL `/root/cw-hls-current-publish-final-20261129` and `/root/cw-hls-handoff-evidence-20261129`. `StudioWorkspaceLoader.OpenAsync` admitted the 14-artifact publication; `CSharpHlsProducerReceiptReader` accepted the separately supplied bounded receipt against its request SHA, manifest SHA and Studio snapshot. This exercises Studio's loader/receipt contracts, not the Studio host process or UI project-button flow. The CWINT05 fixture uses a synthetic repository identity and has `captureSha256: null`; it does not replace the attached HardwareBridge v10 capture.
