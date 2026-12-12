# Legacy arm operation limit probe

Status: DiagnosticOnly/NotAdmitted. This fixture isolates the legacy fixed-diamond guard requiring 1–16 operations per arm. The exact owned static method `SelectSeventeen(bool, byte, byte)` has a valid six-block Roslyn CFG, with 17 exact-type local copies in the true arm, one in the false arm, and a direct return of the merged local.

Legacy `Build` refuses with `BIRCFG0001 / True/false CFG arms must each have one to sixteen operations and a direct edge to the join.` The shared `BuildPureAssignmentCfg` accepts and validates the CFG; an independently compiled C# oracle agrees for all 131,072 bool × byte × byte inputs. A same-profile pure control is accepted by both.

The immutable r5 receipt records four superseded authoring attempts: r1 had a compile-time overload inference error before builder calls; r2 built but run used the wrong relative output path; r3 and r4 reached both builders but the local oracle evaluator omitted merge-value slots and terminated before vector comparison. The r5 slot map includes the merge slots and the full oracle passed.
