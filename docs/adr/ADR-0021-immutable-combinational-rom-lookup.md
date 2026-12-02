# ADR-0021: Immutable combinational ROM lookup

**Status:** proposed; no HWIR or frontend expansion approved. **Date:** 2026-12-02.

## Context

The next materially useful bounded 8080 helper is `emu8080.Core.Utils.GetParity(byte)`, whose captured method body is `return 1 == ParityTable[val];`. It returns `bool` from an unsigned byte index and reads a 256-entry static `byte[]`. The current bounded frontend refuses the array read (`HWR0407`); the current HWIR semantic profile refuses memory (`HWI0301`/`HWI0306`). A static C# array is mutable by type and is not sufficient evidence of immutable hardware intent. Existing `HwMemoryNode` has no executable address/read-result wiring, so its structural presence does not provide a lookup representation.

ADR-0020 explicitly preserves this boundary. This proposal investigates only a pure immutable combinational lookup, separate from RAM, state, and cycle scheduling.

## Proposed decision

If adopted, define a separately versioned lookup contract/profile with these limits:

- One immutable table, depth 256, word width 1, exact byte encoding, and content digest bound to captured source and request lineage.
- One total unsigned 8-bit address input (0–255), one 2-state one-bit result, one read port, no writes, no clock/reset/state, zero latency and II=1.
- Canonical representation explicitly wires address and read result. Define whether table bytes are embedded in canonical HWIR or carried as a separately hashed payload; keep the digest domain unambiguous.
- Admit only statically initialized, exact-length, immutable-by-contract data. Dynamic initialization, writes/aliases, unsupported index conversion, missing payload, or ambiguous source lineage refuse.
- Backend mapping to muxes or target ROM is a backend choice; it is not evidence of area, target qualification, or signoff.

Do not reinterpret source array access as arithmetic parity or silently map it to RAM/ROM. Any lowering of the parity function to Boolean logic must separately prove all 256 outputs against the pinned table bytes and retain source/table lineage.

## Compatibility and failure behavior

No change to `hwir/v0.1`, its codec, readers, canonical bytes, or digest domain is proposed here. Existing `HWR0407`, `HWI0301`, and `HWI0306` refusals remain. Adoption requires a new profile/schema or an explicitly compatible versioned extension and a migration/reader compatibility plan. Missing or conflicting identity/effect/byte evidence remains refused and unmapped.

## Required verification if adopted

- Independent C# oracle for all 256 addresses; exact byte content and digest pin; canonical encode/decode stability.
- Positive exact captured `GetParity(byte)` candidate only after lineage and immutable-table intent are admitted.
- Refuse wrong table length/width, mutable or dynamically initialized tables, writes, non-byte or out-of-range/unbounded indexing, absent payload, and missing/ambiguous source lineage.
- A one-bit table mutation must change the content digest and fail the source/payload pin.
- Independently simulate emitted RTL for all 256 addresses and detect a mutated implementation. Keep target mapping/qualification as a separate gate.

## Evidence and consequences

Current captured source identity is `emu8080.Core/Utils.cs`, SHA-256 `1f8e84a067973e2629bf33d8ae128984a25ade69bab9c21fec1e0b114caf77b6`; after stripping its UTF-8 BOM, exact Roslyn declaration span is UTF-16 `1373/100` (the BOM-retaining decoded string reports offset 1374). The raw capture and published captured-source inventory contain the same 2,501 source bytes. A pinned-source check confirms all 256 initializer entries match an independent even-popcount reference ([script](../../artifacts/csharp-hls/m0-8080-capture-20261202/gethigh-u16-live-v1/verify-getparity-captured-source.ps1), [receipt](../../artifacts/csharp-hls/m0-8080-capture-20261202/gethigh-u16-live-v1/getparity-captured-source-verification-v1.json)). The field is declared `private static byte[]`, so the bytes are captured but immutable hardware intent is not established. The synthetic frontend refusal is now corroborated by the exact captured root: the v13 route signed a zero-output observation and attached the capture, then exact producer root resolution passed and `GetParity` refused with `HWR0407` for the array element. See the [exact route/producer refusal receipt](../../artifacts/csharp-hls/m0-8080-capture-20261202/getparity-exact-root-v1/exact-root-route-producer-refusal-v1.json). Analyzer evidence remains `StructuralOnly / NotEstablished`.

A follow-up source-write audit reads the manifest-pinned captured-source artifact directly: 7 ordinary captured files, exactly two `ParityTable` identifier occurrences (the declaration and `GetParity` element read), no direct assignment/index write outside the initializer, and all 256 entries match an independent even-popcount oracle. The audit self-check detects a synthetic indexed-write mutant. The [audit script](../../TempEnv/paritytable-audit-20261202/audit-paritytable.ps1) is SHA-256 `c1ddcc6873f09a03b7e858c5e104336319c119e68169d3f5eef929bfda86aeb6`; the [bounded observation receipt](../../artifacts/csharp-hls/m0-8080-capture-20261202/getparity-exact-root-v1/paritytable-write-audit-v1.json) is SHA-256 `502bdd04e60ab3fd71999426a0b3f090524aaab03adab59cf977e494a970dd05`. This is a source-closure write search only: reflection/runtime mutation was not analyzed, the declaration remains mutable, and it does not establish immutable hardware intent. Until this proposal is accepted and implemented, array/ROM lowering remains refused and `GetParity` remains `Unmapped`. The current exact v13 route produced a signed zero-output analyzer observation and attached capture; corrected request `8e6ea578f65cc4bbf2451dd13d9aa9e11a8f60b6a48d6afd74a7c82525480609` resolved the captured root and producer refused with `HWR0407` for `ArrayElementReference`. No candidate or HWIR was produced; the mutable table still supplies no immutable-ROM intent. See the [exact route/producer refusal receipt](../../artifacts/csharp-hls/m0-8080-capture-20261202/getparity-exact-root-v1/exact-root-route-producer-refusal-v1.json). This proposal does not complete M2–M4 and does not change `CandidateOnly`, `NotRun`, or `NotEstablished` labels.
