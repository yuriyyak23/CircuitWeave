# Three-way branch merge reference

This independent, non-8080 reference project exercises one three-predecessor assignment join, a shared dominating byte value, and a downstream return split. `Evaluate(bool,bool,byte,byte)` uses explicit `unchecked` narrowing for its byte arithmetic; `CheckedOverflowRefusal` confirms the distinct checked-overflow behavior at the same edge and is expected to overflow for `(true,false,255,1)`.

`Main` enumerates all 262,144 boolean × boolean × byte × byte inputs and requires the same-typed incoming-value mutant to diverge. This is an independent compiled-C# reference for the exact tested profile; it does not claim general CFG/SSA support or production admission.
