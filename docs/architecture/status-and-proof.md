# Binding status and fail-closed behavior

| Status | Meaning | May emit accepted RTL? |
|---|---|---|
| proposed | intent only, schema may be valid | **NO** |
| blocked | known semantic, temporal, memory or evidence gap | **NO** |
| verified | independent valid source/IR/toolchain/provider proof associated with exact lock | conditionally, after all gates |

Any drift in source identity, contract, package SDK, CIRCT version, target, policy or normalization invalidates evidence. Verified is not self-asserted by a manifest string.

Do not return success for:
- missing assembly/method body or unresolved overload;
- implicit width/overflow/fault transformations;
- `MicroOp?[]` or `byte[]` as guessed RAM;
- unknown clock/reset/handshake or CDC;
- incompatible external IP latency/protocol/license;
- missing independent C#↔RTL evidence.

Current bounded implementations include source resolution/re-emission, structural elaboration, canonical HWIR and semantic validation, pass execution and candidate transport. None alone establishes acceptance. Production CIRCT EmitAsync returns HWC0709; experimental native adapters may throw NotImplementedException. See [current matrix](../current/STATUS.md).

Bridge Candidate/Rejected/Blocked is a transport disposition, not manifest Verified. Checksum binds bytes, not issuer or semantics. A signature binds issuer and scope; independent proof still must be checked. P02 raw evidence payload, P06 artifact-set digest and P08 references are distinct domains; do not substitute one for another.
