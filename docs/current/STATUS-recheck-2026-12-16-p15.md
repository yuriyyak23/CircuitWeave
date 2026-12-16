# P15 traceability recheck, 2026-12-16

Core HEAD and origin/master were both 820f5cba7324725b97ed233616324e2275d9dec0. SDK 11.0.101. The working tree contained concurrent changes.

All 36 rows were checked against current implementation and test tokens and the human matrix. The 54 stale blob pins were refreshed using Git checkout-path normalization. The baseline was advanced to the observed main revision. The old baseline 85c45bea was absent locally and the remote refused an exact fetch. Historical audit and PR observations remain historical.

The mapped managed smoke projects passed, including P05 after the implicit constant conversion correction. P07 ran with --unit. P00 requires approved Golden and CIRCT inputs. P10 requires Linux tools and symlinks. Their runtime lanes were NotRun. Source and test correspondence was checked for these rows. No native acceptance was established.

`python tests/CircuitWeave.P15.DocAudit/audit.py --root . --live` exited 0 with matrix SHA-256 `13d035355d33576cebb8bed63c4a6fecd3d87d4f9c128ce9948c1eccba0b6e93`. Normative parity remains UNVERIFIED_MISSING_SOURCE. Candidate and blocked statuses remain unchanged.

## Final recheck at f67478d

Snapshot audit passed with 36 rows and unchanged matrix SHA. Live audit exited 1 with P15E_OWNERSHIP for docs/README.md. HEAD f67478d44491bcbbc650ab4ba320587339a09750 combines P15 and non-P15 changes while origin/master remains 820f5cba7324725b97ed233616324e2275d9dec0. The ownership gate requires an isolated P15 review branch or the mixed commit to be merged into the tracked main reference. No baseline or gate was changed for this recheck.

At subsequent HEAD fb642cc78477403ded002082a55b646dcaf16a37 the snapshot audit again passed and the live gate again refused P15E_OWNERSHIP for docs/README.md. Main remained 820f5cb locally. The mixed-commit ownership condition remains open.

## Latest live replay

After the packed null-input correction, snapshot and live P15 audits both exited 0 with 36 rows and matrix SHA-256 13d035355d33576cebb8bed63c4a6fecd3d87d4f9c128ce9948c1eccba0b6e93. The 15 unit tests passed. The earlier ownership refusal above remains historical.

## Live recheck at e19a92c582bb3f406f323e920b53cbeb375134b0

SDK 11.0.101. With the installed runtime Git directory present on PATH, live audit exited 0 with matrix SHA-256 13d035355d33576cebb8bed63c4a6fecd3d87d4f9c128ce9948c1eccba0b6e93, 36 rows, and changed-files=0. Snapshot audit exited 0. Unit test discovery with tests/CircuitWeave.P15.DocAudit/test_doc_audit.py passed 15/15. Normative status remains UNVERIFIED_MISSING_SOURCE. No source or pin updates were needed.

## Fresh independent replay · 2026-12-16

At Core HEAD `e19a92c582bb3f406f323e920b53cbeb375134b0` with SDK `11.0.101`, `python tests/CircuitWeave.P15.DocAudit/audit.py --root . --live` exited 0: 36 rows, matrix SHA-256 `13d035355d33576cebb8bed63c4a6fecd3d87d4f9c128ce9948c1eccba0b6e93`, `changed-files=0`, normative `UNVERIFIED_MISSING_SOURCE`. `python -m unittest discover -s tests/CircuitWeave.P15.DocAudit -p test_doc_audit.py -v` passed 15/15. No traceability rows or pins were changed by this replay.