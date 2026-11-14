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

Current scaffold is deliberately NotImplementedException for semantic work, so none of these paths can return accepted RTL.
