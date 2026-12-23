
### 2026-12-23 — R1/R2 · bounded renewal correction

Renewal is bounded by the original Host deadline. The durable Local lease may be refreshed under AuthorityLock only while that Host authority remains live, and it can never outlive the Host-pinned deadline. This preserves the existing `RequireLocalBindingLocked` invariant and keeps subsequent readback checks valid. HB and caller Release `--no-restore` builds still pass with 5 and 2 pre-existing CA1416 warnings respectively, with 0 errors. No new live publication is claimed after the earlier stale-head refusal.
