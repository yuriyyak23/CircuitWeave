# Legacy/shared exact-symbol refusal probe

This diagnostic fixture checks the exact Roslyn symbol ownership guard on both bounded CFG paths. It builds two compilations over the very same `SyntaxTree` and metadata references, changing only the assembly identity. The symbol from compilation A is therefore syntactically owned by a tree also present in compilation B, but is not the symbol resolved by B's semantic model.

The same-compilation control must be accepted and validate on both paths. The stale symbol must be refused by both with `BIRCFG0001` and the exact message `Declaration does not resolve to the exact supplied method symbol.` The control is evaluated against an independently emitted C# oracle for all `131,072` `bool × byte × byte` inputs. These checks cover one exact-symbol boundary only; the complete legacy refusal/reason profile is open. Status remains `DiagnosticOnly/NotAdmitted`; no production admission, migration, HWIR, RTL, publication, or Studio result follows.

Use the isolated `TempEnv/bir-stale-symbol-refusal-r1` artifacts path for restore/build/run. The immutable run receipt is `artifacts/csharp-hls/semantic-slices/20261212-bir-stale-symbol-refusal-r1/receipt.json`.
