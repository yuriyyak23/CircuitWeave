# PQ-13–16 · v1.6 independent closure review

**ID:** `PQ-13-16-V1_6-CLOSURE-REVIEW`. **Owner:** Publishing + independent verifier + Architecture/IP/EDA. **Reviewed revision:** `PQ-13-16-version-approval-form.md` v1.6. **Status:** `Proposed` / `Blocked`; evidence `EvidenceUnavailable`; predicate enforcement `NotRun`; G5 `NotRun`. No option, owner decision, approval, signer, evidence, or verdict is supplied by this review.

## Revisions and exact inputs

- Core HEAD: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`.
- HB HEAD: `9b71dd854d34f220998249558c5d5509a8cdf93c`.
- Studio HEAD: `76ffca4459ac417b072cc06288601538a0dad062`.
- Read: [QualificationTrustPlan queue](README.md), [physical phase](05-physical.md), [verdict phase](06-verdict.md), [v1.6 form](PQ-13-16-version-approval-form.md), [v1.5 closure review](PQ-13-16-v1_5-closure-review.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs.
- Exact state checked: scoped `git status --short` in Core for the queue, phase docs, form/review paths and handoffs; matching handoff status in HB and Studio; `git rev-parse HEAD` in all three repositories. Existing local changes were left intact. The form and v1.5 review are pre-existing untracked paths; this review is a new file.

Commands/outcome: read-only `git rev-parse HEAD`, scoped `git status --short`, targeted `Get-Content`, and `rg` against the listed documents. No tests, build, restore, runtime, EDA, or measurement commands were run. `CircuitWeave.Studio.WinUI` and its project/reference graph were not read, modified, built, tested, or launched.

## Review result

| Area | Finding | Closure |
|---|---|---|
| Outer envelope and root | v1.6 names one `pq_13_16_signed_envelope`, one `decision_payload/pq_13_16_approval_decision` root, separate envelope encoding version, payload length/digest, approval attachment map and one evaluation attachment. It also distinguishes the out-of-band final-envelope artifact registry. | Structurally present as a Proposed form. No canonical grammar, serializer implementation or vectors were supplied; canonical bytes remain unverified. |
| Detached attachment member paths | `detached_attachment_member_paths` enumerates the listed approval signature and evaluation fields; the approval map key is linked to `approval_slot_id`. The out-of-band envelope registry has its own paths. | Good coverage for the declared attachment shapes. Attachment bytes, signatures, key trust and revocation evidence are absent, so all checks remain NotRun. |
| Root/predicate path closure | Root-level pointers and nine predicate-clause pointers exist, but several clause pointers terminate at broad containers. They do not enumerate every consumed leaf path. | **Gap:** the map is not yet a complete field-level member-path closure. See exact cases below. |
| Stable keys | RFC 6901 escaping, one-time decode/equality, duplicate/unknown-key refusal, key-to-slot equality, and no positional identity are stated. | Proposed rule is present. No conformance vectors or reader evidence demonstrate enforcement. |
| Signed bytes and evidence rows | The form identifies the entire decision root as `unsignedBytes`, rejects field/row exclusions, and explicitly forbids omission by free-form evidence kind/status/option/owner assertion. Detached signatures/evaluation are outside those unsigned root bytes. | Clear intended boundary; no implementation or signed payload exists. |
| Decision signature vs evaluation vs G5 | Approval signatures authenticate the root payload; the independent predicate evaluation is a separate signed attachment; G5 is explicitly not a predicate output and remains NotRun. | Separation is stated. No signer, evaluator, receipt, or G5 evidence is available. |

### Concrete path-closure gaps

The form labels its maps complete, but these predicate inputs have no exact leaf pointer (or an explicit complete descendant schema with leaf membership):

1. **Identity and scope inputs:** `decision_scope_digest`, `decision_policy_or_requirements_digest`, `effective_revision`, subject/target binding and `decision_payload_encoding_version` are represented by a generic `decision_identity` container pointer or elsewhere by broader scope pointers. The path map does not bind each field to its precise root member.
2. **Predicate clauses 1–3:** field catalog reference/digest and catalog revision, per-field response state, `NotApplicableByEvidenceKind` rule ID/version/digest, evidence-kind reference, owner rationale/identity and owner approval reference lack individual leaf mappings. The clause pointers only select the response-register or applicability container/row.
3. **Predicate clauses 4–6:** quorum rule/evidence, signer slot requirements, trust root and revocation references, exact evidence raw length/SHA, custody transition fields, recipient binding, receipt cardinalities/coverage, nonce consumption, expiry, replay and omission invalidation are only covered by parent container pointers, not an enumerated member map.
4. **Predicate clauses 7–8:** reader/writer pair leaves and refusal fields are not fully mapped. The clause 8 pointer to `scope_and_child_set` does not itself locate the approved limits manifest and effective version tuple as distinct fields; those inputs also occur in other form sections.
5. **Root source coverage:** the root skeleton has `decision_identity: {}`, section placeholders such as `<exact source field>`, and broad `{}` containers. There is no exhaustive source-form-path → canonical-root-path table proving that every predicate input is mapped exactly once and that no two source fields collide at one destination. The existing top-level clause pointers are not a substitute for this table.

Required next correction to the form: add an exhaustive, version-bound mapping table with columns `source_form_path`, `predicate_clause_or_nonpredicate_root_field`, `canonical_root_member_path`, `cardinality/key rule`, and `required/conditional applicability`. For every predicate input, name the exact leaf. For keyed collections, name the row key source, escaped-key path, uniqueness check, and rule that the row value's identity equals the map key. Each source path must occur exactly once; each destination must have an explicit owner-approved collision rule or be unique. For fields intentionally represented only by a subtree, define and enumerate the subtree's full schema and descendants so closure can be mechanically checked. In particular, split predicate 8's limits manifest, pre-allocation rules and effective-version tuple paths rather than pointing to a general scope container.

### Collection-to-map canonicalization gap

The authored form declares several collections as sequences (`applicability_rows`, `decision_field_responses`, `per_artifact_custody_rows`, `reader_version_migration_matrix`, approver slots and evidence references), while the canonical root changes them to maps keyed by field path, artifact ID, writer/reader pair, slot ID or evidence-reference ID. v1.6 provides stable-key escaping and duplicate rejection, but does not state a full deterministic projection rule for each source collection. The owner/verifier contract still needs to say that every input row is preserved exactly once, the row's identity equals its map key, missing/empty IDs fail, duplicate decoded identities fail before map construction, writer/reader pairs are nested independently, and no sorting/overwrite or last-row-wins behavior is allowed. Specify canonical ordering/serialization of map entries in the versioned grammar or vectors. Until that is fixed, two producers could construct different canonical roots from the same filled form or one could silently collapse a duplicate before the reader sees it.

## Evidence boundary and disposition

The queue and physical phase keep PQ-13–16 intake blocked pending signed physical/supplier artifacts and same-attempt evidence; the verdict phase says absent mandatory checks produce Incomplete and does not issue a verdict. The handoffs do not supply owner selection, approved schema grammar, signatures, evidence receipts, custody, trusted keys, or independent reader results for this form. No evidence is promoted from RepairPlan/build statements to a PQ decision.

**Final review status:** `Proposed` / `Blocked`; `EvidenceUnavailable`; v1.6 envelope and refusal rules are document-level proposals only. The envelope/separation/evidence-row exclusion goals are stated; exact member-path closure and row-to-map normalization are incomplete. Predicate enforcement `NotRun`; G1–G5 not asserted; G5 `NotRun`; verdict not issued.

**Blockers / next inputs:** Publishing and the independent verifier must decide and version the exact canonical grammar and exhaustive source-to-root path map, including collection projection rules, then provide reader/conformance evidence for duplicate and omission refusal. Architecture/IP/EDA and artifact owners must supply actual field catalog, subject/scope/attempt, supplier/physical package, custody and signed receipt inputs. Deployment/Publishing owners must provide approved signer/quorum/trust/revocation inputs. These are absent; no values are inferred.

**Next pool:** close the exhaustive leaf-path and collection-normalization gaps in the form, then independently review the version-bound grammar and reader conformance. Keep A/B unanswered, predicate enforcement and G5 `NotRun` until owner evidence and independent verification exist.
