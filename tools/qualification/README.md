# Qualification preflight index verifier

`VerifyEvidenceIndex.py` is a read-only custody check for the
`circuitweave.qualification-preflight-evidence-index/v1` inventory. It validates
the non-promoting Q-status fields and rehashes each pinned artifact. It does not
sign, admit, accept, publish, or qualify evidence.

The caller must name the index, Core root, and at least one external allowed
root explicitly. Core-relative artifact paths resolve under `--core-root`;
absolute paths are accepted only when their fully resolved target remains under
CoreRoot or an explicitly supplied `--allowed-root`. Symlinks and `..` path
escapes are checked after resolution. Artifact lengths and SHA-256 digests are
computed in 1 MiB chunks, so large evidence files do not need to fit in memory.
Verification assumes the indexed snapshot is not concurrently mutated while it
runs; path resolution and reading are separate filesystem operations. The
verifier emits a JSON report to stdout and never writes to the index or evidence
files.

Run the built-in isolated-path and mutation checks:

```powershell
python tools/qualification/VerifyEvidenceIndex.py --self-test
```

Verify the current U4/ADC preflight inventory from the Core root:

```powershell
python tools/qualification/VerifyEvidenceIndex.py `
  --index-path artifacts/csharp-hls/qualification-preflight/20261213-u4-adc-preq-r1/evidence-index.json `
  --core-root . `
  --allowed-root ..\CircuitWeave-Studio-main
```

The self-test covers valid Core-relative and explicitly allowed external paths,
missing artifacts, direct path escape, content mutation, `qualificationAccepted`,
file-symlink and directory-symlink escape when the host permits creating
symlinks, hyphenated `Not-Admitted`, top-level status promotion, and evidence
status promotion. Each symlink case reports an explicit `SKIPPED` result if the
host denies link creation; a directory link must resolve outside every allowed
root and be refused as `ARTIFACT_PATH_ESCAPE` when it can be created. A
successful live check verifies pins only; M0-Q remains Blocked and M6-Q/M8-Q
remain NotRun.
