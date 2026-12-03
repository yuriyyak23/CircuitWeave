# Independent C# HLS RTL checks

`tools/linux/verify-csharp-hls-add-rtl.py` provides two deliberately bounded profiles. The existing unsigned 32-bit or 64-bit add profile uses Icarus simulation. The GetLow profile accepts only a signed i32 `value`, unsigned u8 `result`, and canonical HWIR cone `const 0xff → and → trunc8 → bitcast-u8 → out_driver`. It requires a manifest-bound atomic v5 receipt, complete captured-source inventory and source-to-HWIR mappings, and one selected RTL module with exactly `value[31:0]`, `result[7:0]`, and `assign result = value[7:0]`. All pins and artifact lengths are checked before either profile proceeds.

Add simulator binaries require caller-supplied SHA-256 pins. The report records their hashes/version, publication manifest and design-index digests, canonical HWIR and RTL digests, and deterministic vector-set digest. For GetLow, the caller also supplies `--yosys-sha256` and a new isolated `--evidence-dir`. Yosys proves an assertion miter for the full `2^32` input domain, then must reject a low-7-bit mutant and produce the `value=0x80` counterexample. Evidence files and the deterministic `circuitweave.csharp-hls-source-hwir-rtl-evidence/v1` JSON report are written only to that output directory. The report's qualification remains `CandidateOnly`.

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

GetLow additionally accepts atomic receipt v5 only when its backend-emission evidence pins the selected HWIR and RTL. The original source-to-HWIR design-index SHA goes in `hwir.sourceMappingSha256`; when a future attach step preserves the v5 index under artifact id `csharp-hls-source-hwir-design-index`, it must preserve those exact bytes. The current RTL location map remains `Unmapped`: firtool carries only some cone origins into the assignment annotation, so this checker does not upgrade the map. The external report binds the selected source, HWIR and actual RTL endpoints, but is not itself a Studio publication or target qualification.

The retained v9 local handoff publication at `/home/yuriy/cw-hls-handoff-20261201/finalhandoff9-live-route/publication` passed the Add command under WSL Ubuntu and Icarus 12.0. It bound the 4,564-byte manifest SHA-256 `58508f15cd41b14e402e4bea9dde05d4ae7d6b811335f5763a98f214d5db2088` and 1,751-byte atomic receipt v4 SHA-256 `b67a85238d0416246d1f5c713238899542627b22d980e9e2082df7c9101fc257`. All 263 vectors passed. The XOR mutant failed at vector 3. The [verification report](../artifacts/csharp-hls/rtl-verifier-v4/finalhandoff9-live-rtl-check.json) records the artifact and simulator pins.

On 2026-12-03 the GetLow command passed against the retained Studio v5 publication using Yosys 0.52 (binary SHA-256 `30aa795bec7533dac08bad56309edb6ac70dd33f017c28082d3c1dae1012112f`). All `2^32` inputs were covered by the SAT proof, and the low-7 mutant was detected at `0x80`. The external report and proof logs are in `artifacts/getlow-independent-evidence-2026-12-03-v3/`; the report SHA-256 is `997fcccc054c14122e83390a8fe9f9b22b7d22a7640bf08f8a210ae815b5f883`. Positive proof log SHA-256 is `840b586fb49395e7559c17e485bce6d72ecf21efc52337514fad8d5653ab180c`; mutant counterexample log SHA-256 is `ea92991ecb76478451497b8440249d64b4c02f8484411d76a22ee55205ee971c`. The v5 publication remains unchanged.

Reproduction command under WSL Ubuntu:

```text
python3 tools/linux/verify-csharp-hls-add-rtl.py \
  --publication /mnt/c/Users/Yuriy/Desktop/CircuitWeave-Studio-main/artifacts/csharp-hls-m6v5-install-v2-2026-12-03/live-publication \
  --root-id 8080-get-low \
  --iverilog-sha256 a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631 \
  --vvp-sha256 e0a087a4906d5a9cd1b0b85c9b4c2081704c2c9bcd94f224437fc56b15fc440d \
  --yosys-sha256 30aa795bec7533dac08bad56309edb6ac70dd33f017c28082d3c1dae1012112f \
  --evidence-dir /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/getlow-independent-evidence-2026-12-03-v3
```

## Evidence boundary

The checker sends private copies of exact SHA-validated RTL/HWIR bytes to its simulator or formal tool. Current producer publications use `Unmapped` for source-to-RTL location lineage. GetLow's formal pass establishes equivalence between the selected canonical HWIR output and candidate RTL output, bound to the indexed captured C# declaration; it does not qualify a target or physical result. C# equivalence beyond this narrow source profile and target qualification remain `NotEstablished`.

See the [bounded smoke evidence](evidence/csharp-hls-fresh-smoke-observation-producer-2026-11-29.json) and [current status](current/STATUS.md).
