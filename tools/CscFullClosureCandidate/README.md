# Csc full closure candidate join

This Core-owned tool joins the response/inventory/generated-output preflight receipt with the separately recorded isolated Csc replay receipt. It checks caller pins and links generated-output ordinal, path, size, and SHA-256 claims across the inventory, generated-set manifest, and replay receipt.

It also rehashes the current bytes from three machine-bound locations: the generated-output snapshot in the sealed workspace, the original Golden source capture under `%TEMP%`, and the isolated replay clone under `%TEMP%`. It rehashes the captured response from the sealed workspace and replay PE/PDB/refout files beneath the replay output root. Generated roots must contain exactly the expected files. Paths are required to be canonical and non-reparse; reads are size bounded, and directory walks have finite entry and depth budgets.

Run `verify-and-test.ps1` using the audited SDK at `%TEMP%\cw-integration-sdk-rc2`. It builds the tool, checks the current machine-bound Golden candidate inputs, and runs negative cases for stale pins, missing input, unexpected files, modified output bytes, unlinked claims, incomplete sets, and directory entry/depth budget exhaustion. Negative mutations are made only in temporary copies.

The result remains `CandidateOnly`. Current-byte rehash establishes that the files read during this run match the supplied hashes; it does not authenticate the receipt issuer, establish historical Csc execution, prove input completeness or analyzer ownership, or establish an atomic immutable snapshot. There is no atomic filesystem snapshot or TOCTOU guarantee. The `%TEMP%` roots are specific to this machine and capture and may disappear or change.
