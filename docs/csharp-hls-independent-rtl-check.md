# Independent C# HLS add RTL check

`tools/linux/verify-csharp-hls-add-rtl.py` performs a deliberately bounded HWIR-to-RTL check for one unsigned 32-bit or 64-bit combinational wrap-add root. It reads a Studio publication manifest, requires the selected design-index root to bind a canonical HWIR artifact and a `CandidateOnly` SystemVerilog artifact, verifies those artifact lengths and SHA-256 values against both manifest and design-index, and refuses HWIR outside the exact add profile. It then builds a generated testbench and executes Icarus Verilog plus `vvp`.

Both simulator binaries require caller-supplied SHA-256 pins. The report records their hashes/version, publication manifest and design-index digests, canonical HWIR and RTL digests, and a deterministic vector-set digest. The vector set has seven arithmetic edge cases plus a reproducible number of pseudo-random cases. Tests also update a mutant RTL's manifest and design-index hashes coherently, then confirm that simulation detects the changed function. Digest consistency alone cannot pass the functional test.

Example in Ubuntu/WSL, using the system tool pins for the exercised local host:

```text
python3 tools/linux/verify-csharp-hls-add-rtl.py \
  --publication <studio-publication-directory> \
  --root-id hls-smoke-add \
  --random-vectors 256 \
  --iverilog-sha256 a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631 \
  --vvp-sha256 e0a087a4906d5a9cd1b0b85c9b4c2081704c2c9bcd94f224437fc56b15fc440d
```

The tool does not prove C#-to-HWIR equivalence, source-line mapping, sequential behavior, all RTL behaviors, synthesis correctness, or target qualification. It is one independent HWIR-to-RTL gate for this arithmetic profile. Every other profile, root, module hierarchy, or opcode is refused pending a separately specified verifier contract.

Focused tests:

```text
python3 tests/CircuitWeave.CWINT05.Cli/test_independent_add_rtl_verifier.py
```

The checked-in evidence receipt for the retained `hls-smoke-add` publication is [here](evidence/csharp-hls-add-rtl-iverilog-2026-11-29.json); it records its machine-local publication path and exact artifact and tool hashes.
