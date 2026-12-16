# EXT03 and EXT10 workflow syntax recheck

A strict PyYAML 6.0.5 BaseLoader parse found two invalid workflows among 51. EXT03 had an unquoted YAML scalar containing a colon. EXT10 had a broken multiline shell command in a YAML block. Both were corrected.

The repeated parse passed all 51 workflows with duplicate-key detection and checks for jobs and on. PyYAML was installed into an isolated temporary directory for this diagnostic. This check does not establish GitHub Actions execution.

The EXT10 Release build and run exited 0 with 57 source-policy checks. EDA remains NOT RUN and provider lock BLOCKED. The EXT03 Release build and --unit run exited 0 on Windows with 3 passes and 35 Linux-only skips. Native Icarus/VVP/cocotb execution remains NotRun without approved pins. Hosted Linux CI remains NotRun.

Core HEAD at inspection was fb642cc78477403ded002082a55b646dcaf16a37. The workflow fixes are working-tree changes.

## Current HEAD recheck · 2026-12-16

Core HEAD `e19a92c582bb3f406f323e920b53cbeb375134b0`, SDK `11.0.101`. `python -m pip install --target <isolated-temp> PyYAML==6.0.5` succeeded; strict `BaseLoader` parsing with duplicate-key and top-level jobs/on checks passed all 51 `.github/workflows/*.yml`. EXT03 Release build exited 0 (0 warnings/errors); `--unit` runner exited 0 with PASS=3, FAIL=0, SKIP=35 because Linux-only fixtures are refused on Windows before validation. EXT10 Release build and runner exited 0 (57 source/policy checks); EDA `NOT RUN`, provider lock `BLOCKED`. Approved native pins were unavailable, so no native Icarus/VVP/cocotb or EDA workload was launched. Hosted execution and production qualification remain unestablished.