# Target-resolved analyzer inventory v1 fixture

`positive-diagnostic.json` is a synthetic structural fixture. Its analyzer rows and hashes are test data, not evidence from a real SDK run. The contract binds externally supplied run, manifest, project-capture, assets, SDK, target-framework and configuration pins. It records only the two resolver targets; restore, CoreCompile and Csc must remain unrequested. Every result stays `DiagnosticOnly` / `NotAdmitted`.

`negative\admission-promoted.json` is a mutation that must be refused. The reader also tests wrong external document SHA, row mutations, duplicate JSON members, path and ordering errors from in-memory mutations.
