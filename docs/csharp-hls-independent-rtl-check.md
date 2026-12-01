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

The tool reads design index v1–v3 and checks manifest-bound atomic receipts v2–v4. Receipts v2 and v4 require `Unmapped`. For a v3 exact-location claim on the selected add root, the checker re-derives the location from pinned captured bytes, index mappings, canonical HWIR, output-cone source locations and RTL annotations. A claim for a nonselected root refuses. The verifier's scope is the supported combinational add profile.

The retained v9 local handoff publication at `/home/yuriy/cw-hls-handoff-20261201/finalhandoff9-live-route/publication` passed the example command under WSL Ubuntu and Icarus 12.0. It bound the 4,564-byte manifest SHA-256 `58508f15cd41b14e402e4bea9dde05d4ae7d6b811335f5763a98f214d5db2088` and 1,751-byte atomic receipt v4 SHA-256 `b67a85238d0416246d1f5c713238899542627b22d980e9e2082df7c9101fc257`. All 263 vectors passed. The XOR mutant failed at vector 3. The [verification report](../artifacts/csharp-hls/rtl-verifier-v4/finalhandoff9-live-rtl-check.json) records the artifact and simulator pins.

## Evidence boundary

The checker sends a private copy of the exact SHA-validated RTL bytes to Icarus and derives the mutant from the same buffer. Current producer publications use `Unmapped` for source-to-RTL lineage. A behavioral pass on a supported unsigned add fixture establishes only the tested HWIR-to-RTL behavior. C# equivalence and target qualification remain `NotEstablished`.

See the [bounded smoke evidence](evidence/csharp-hls-fresh-smoke-observation-producer-2026-11-29.json) and [current status](current/STATUS.md).
