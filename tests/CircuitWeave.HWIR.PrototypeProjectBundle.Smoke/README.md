# Proposed Prototype project-bundle reader smoke

This focused synthetic smoke exercises only the proposed, unconnected, read-only
`circuitweave.hwir-prototype-project-bundle/v1` reader. It does not create a
production bundle, start a host or emitter, publish RTL, or integrate the Studio
loader. ADR-0023 is still Proposed; this fixture does not imply owner acceptance.

The positive fixture binds a synthetic Prototype candidate to explicit external
run/request/Csc/handoff/producer/source/symbol pins. It includes a bounded source
inventory and exact `hwir/v0.1` bytes, while requiring `rtl.status=NotRun`, an empty
RTL inventory, `sourceRevision=NotEstablished`, and `sourceToRtl=Unmapped`.
The reader returns `HwPrototypeValidatedDesign` only; no conversion to
`HwValidatedDesign` or strict admission is possible through this API.
The focused checks refuse absent requested/effective mode fields and malformed
externally supplied producer SHA-256 pins, alongside the byte/promotion mutations.

The focused lowerer also consumes the frozen 8080 `GetLow(ushort):byte`
CandidateOnly HWIR payload at `Fixtures/8080-getlow-candidate.hwir.json`
(5,010 bytes, SHA-256
`eddf7d648792c759ca676c9e0e0248a641e43280d96a0df7b84903135094d2f8`). Its
seven-node chain covers `zext`, same-width `bitcast`, constant mask, `and`,
`trunc`, final `bitcast`, and output drive. Lowering is selected by validated
node opcodes, types, widths, bit patterns, and graph connectivity; unsupported
opcodes refuse. The result remains CandidateOnly MLIR and is not RTL or a tool
execution receipt.

Run from a directory whose .NET SDK resolver selects SDK 11.0.101:

```powershell
dotnet run --project tests/CircuitWeave.HWIR.PrototypeProjectBundle.Smoke/CircuitWeave.HWIR.PrototypeProjectBundle.Smoke.csproj -c Release
```
