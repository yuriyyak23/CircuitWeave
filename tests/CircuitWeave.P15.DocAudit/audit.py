#!/usr/bin/env python3
"""P15 repository-only traceability: never infer normative or RTL equivalence."""
import argparse
import fnmatch
import hashlib
import json
import re
import subprocess
import sys
import zipfile
from pathlib import Path

DATA = "docs/roadmap/circuitweave/P15_Traceability.v1.json"
ROADMAP_DIRECTORY = "docs/roadmap/circuitweave"
MAIN_REF = "origin/master"
P15 = ("docs/whitebook/**", "docs/roadmap/**",
       "docs/architecture/NORMATIVE_GAP_*.md",
       "tests/CircuitWeave.P15.DocAudit/**",
       ".github/workflows/cw-p15-doc-audit.yml")
OTHER = ("src/**", "schemas/**", "eng/**", "docs/implementation/**",
         *("tests/CircuitWeave.P%02d.*/**" % i for i in range(15)),
         *("tests/CircuitWeave.P%02d.*/**" % i for i in (16, 17)),
         *(".github/workflows/cw-p%02d-*" % i for i in range(15)),
         *(".github/workflows/cw-p%02d-*" % i for i in (16, 17)))
GATES = {"G" + str(i) for i in range(9)}
MILESTONES = {"P" + str(i) for i in range(11)}
STATES = {"DOC_ONLY": "GO_DOCS_ONLY",
          "CANDIDATE_ONLY": "CANDIDATE_ONLY", "BLOCKED": "NO_GO"}
# A negative test of a refusing adapter is not proof of a CPU implementation.
BLOCKED_AT_SNAPSHOT = {"P7-SCHED-001", "P8-SRF-002", "P9-CPU-001",
                       "P10-PILOT-001", "G6-STATE-001", "G8-TARGET-001"}
GENERIC_TEST_TOKENS = {"Refuses(", "Check(", "Require(", "Candidate",
                       "Console.WriteLine(", "MustRefuse(", "Refused("}


class Refusal(Exception):
    def __init__(self, code, message):
        super().__init__(code + ": " + message)
        self.code = code


def need(condition, code, message):
    if not condition:
        raise Refusal(code, message)


def load(root):
    return json.loads((Path(root) / DATA).read_text(encoding="utf-8"))


def match(pattern, filename):
    if pattern.endswith("/**"):
        return filename.startswith(pattern[:-3] + "/")
    return fnmatch.fnmatchcase(filename, pattern)


def overlap(a, b):
    def sample(pattern):
        return pattern.replace("**", "item/file").replace("*", "item")
    return (match(a, sample(b)) or match(b, sample(a))
            or (a.endswith("/**") and b.endswith("/**")
                and (a[:-3].startswith(b[:-3]) or b[:-3].startswith(a[:-3]))))


def validate_ownership(ours=P15, others=OTHER):
    for own in ours:
        for foreign in others:
            need(not overlap(own, foreign), "P15E_OWNERSHIP",
                 own + " overlaps " + foreign)


def safe_file(root, relative):
    need(isinstance(relative, str) and relative and not relative.startswith("/")
         and "\\" not in relative and
         all(x not in ("", ".", "..") for x in relative.split("/")),
         "P15E_MISSING_PATH", repr(relative))
    root = Path(root).resolve()
    path = (root / relative).resolve()
    need(path.is_relative_to(root) and path.is_file(),
         "P15E_MISSING_PATH", relative)
    return path


def verify_blob(root, row, path_key, digest_key):
    file = safe_file(root, row[path_key])
    expected = row.get(digest_key)
    need(isinstance(expected, str) and
         re.fullmatch(r"[0-9a-f]{40}", expected) is not None,
         "P15E_SCHEMA", row["id"] + " lacks a pinned blob ID")
    # Hash the worktree file using Git's checkout-path attributes, including
    # line-ending normalization. Hashing HEAD would miss local byte changes.
    actual = git(root, "hash-object", "--path=" + row[path_key], "--", row[path_key])
    need(actual == expected, "P15E_STALE_IMPLEMENTATION",
         row["id"] + ": " + row[path_key] + " changed")
    return file.read_text(encoding="utf-8")


def validate_normative(data, root):
    normative = data["normative"]
    coverage = normative.get("coverage")
    # No code in this repository establishes semantic, section-by-section
    # equivalence with the missing original ZIP. No bool/label can certify it.
    need(coverage in ("UNVERIFIED_MISSING_SOURCE", "SOURCE_PRESENT_UNRECONCILED") and
         normative.get("section_by_section_parity") is False,
         "P15E_NORMATIVE_UNPROVEN", "No section-level original-source reconciliation")
    path = normative.get("attachment_path")
    if not path:
        need(coverage == "UNVERIFIED_MISSING_SOURCE" and
             normative.get("source_sha256") is None,
             "P15E_NORMATIVE_MISSING", "Original archive is not available")
        return
    original = safe_file(root, path)
    sha = hashlib.sha256(original.read_bytes()).hexdigest()
    need(original.name == normative["expected_filename"] and
         normative.get("source_sha256") == sha and
         zipfile.is_zipfile(original) and
         coverage == "SOURCE_PRESENT_UNRECONCILED",
         "P15E_NORMATIVE_MISSING", "Archive identity/content not qualified")


def validate_baseline(data, observed_main, ancestor):
    baseline = data["baseline_main_sha"]
    need(re.fullmatch(r"[0-9a-f]{40}", baseline or "") is not None and
         re.fullmatch(r"[0-9a-f]{40}", observed_main or "") is not None and
         ancestor(baseline, observed_main),
         "P15E_STALE_BASE", "Main diverged from pinned source snapshot")
    old = data["prior_audit"]
    need(old.get("claim_current") is False or
         old.get("observed_main_sha") == observed_main,
         "P15E_STALE_AUDIT", "Historic audit misrepresented as current")
    for observation in data["pr_observations"]:
        if observation.get("claim_current"):
            need(observation.get("base_main_sha") == observed_main and
                 observation.get("implementation_confirmed_in_main") is True,
                 "P15E_STALE_PR", "PR status alone cannot confirm current source")


def validate_claims(data):
    policy = data["claim_policy"]
    need(all(policy.get(key) is False for key in
             ("build_is_equivalence", "sampled_vectors_are_formal",
              "merged_pr_means_present_in_main")),
         "P15E_OVERCLAIM", "Build, sampled vectors or PR status is not proof")
    for row in data["requirements"]:
        need(row.get("status") in STATES and
             row.get("acceptance") == STATES.get(row.get("status")),
             "P15E_OVERCLAIM", row.get("id", "?") + ": invalid admission promotion")
        if row["id"] in BLOCKED_AT_SNAPSHOT:
            need(row["status"] == "BLOCKED" and row["acceptance"] == "NO_GO",
                 "P15E_OVERCLAIM", row["id"] + ": unqualified CPU/target promoted")
        need(isinstance(row.get("limitation"), str) and
             len(row["limitation"].strip()) >= 16 and
             isinstance(row.get("negative_case"), str) and
             len(row["negative_case"].strip()) >= 12,
             "P15E_NO_NEGATIVE_GATE", row.get("id", "?") + ": missing scope/refusal")
        if row.get("evidence_kind") in ("BUILD", "LINT", "SAMPLED_SIM",
                                        "PR_MERGED", "SYNTHESIS"):
            need(row["acceptance"] != "GO_DOCS_ONLY",
                 "P15E_OVERCLAIM", row["id"])


def validate_page_inventory(data, root):
    pages = data["repo_page_inventory"]
    supplement = data["repo_roadmap_supplement"]
    need(supplement["schema"] == "cw-p15-roadmap-supplement/v1",
         "P15E_SCHEMA", "Unknown roadmap supplement version")
    for directory, inventories in (
        ("docs/whitebook", ((pages["whitebook"], "UNVERIFIED_MISSING_SOURCE", set(range(19))),)),
        (ROADMAP_DIRECTORY, ((pages["roadmap"], "REPO_ONLY", set(range(9)) | {10}),
                             (supplement["pages"], "REPO_ONLY", None)))):
        actual = {p.relative_to(root).as_posix() for p in
                  (Path(root) / directory).glob("[0-9][0-9]_*.md")}
        listed = set()
        for entries, coverage, chapters in inventories:
            found = set()
            for row in entries:
                path = row["path"]
                need(path in actual and path not in listed,
                     "P15E_PAGE_DRIFT", directory + ": unexpected or repeated chapter " + path)
                listed.add(path)
                found.add(int(Path(path).name[:2]))
                safe_file(root, path)
                need(row["coverage"] == coverage, "P15E_NORMATIVE_UNPROVEN",
                     path + " overstates parity")
            need(chapters is None or (found == chapters and len(entries) == len(chapters)),
                 "P15E_PAGE_DRIFT", directory + " historical chapters changed")
        need(actual == listed, "P15E_PAGE_DRIFT", directory + " chapter coverage changed")


def validate_doc_links(root, name):
    doc = safe_file(root, name)
    text = doc.read_text(encoding="utf-8")
    for target in re.findall(r"\[[^\]]+\]\(([^)#]+)(?:#[^)]*)?\)", text):
        if "://" in target or target.startswith("#"):
            continue
        full = (doc.parent / target).resolve()
        need(full.is_relative_to(Path(root).resolve()) and full.is_file(),
             "P15E_BROKEN_LINK", name + " -> " + target)


def validate_matrix(data, root):
    root = Path(root).resolve()
    need(data.get("schema") == "cw-p15-traceability/v1",
         "P15E_SCHEMA", "Version changed without migration")
    need(re.fullmatch("[0-9a-f]{40}", data.get("baseline_main_sha", "")) is not None,
         "P15E_SCHEMA", "Invalid source snapshot SHA")
    validate_normative(data, root)
    validate_claims(data)
    validate_ownership()
    validate_page_inventory(data, root)
    doc = safe_file(root, "docs/roadmap/circuitweave/P15_Traceability.md").read_text(encoding="utf-8")
    ids, gates = set(), set()
    for row in data["requirements"]:
        ident = row["id"]
        need(re.fullmatch(r"(G[0-8]|P(?:10|[0-9]))-[A-Z0-9-]+", ident)
             is not None and ident not in ids, "P15E_SCHEMA",
             "Duplicate/invalid requirement " + ident)
        ids.add(ident)
        gate = ident.split("-")[0]
        gates.add(gate)
        need(row["gate"] == gate and doc.count("\x60" + ident + "\x60") == 1,
             "P15E_MATRIX_DRIFT", ident + " absent/duplicated in human matrix")
        for field in ("source_doc", "whitebook_ref"):
            safe_file(root, row[field])
        source = verify_blob(root, row, "implementation_path", "implementation_git_blob_sha1")
        need(row["symbol_token"] in source and
             row["method"], "P15E_SYMBOL_DRIFT", ident)
        if row.get("test_path"):
            test = verify_blob(root, row, "test_path", "test_git_blob_sha1")
            token = row.get("test_token")
            need(isinstance(token, str) and len(token) >= 10 and
                 token not in GENERIC_TEST_TOKENS and
                 token in test, "P15E_TEST_DRIFT",
                 ident + ": explicit negative-test witness not found")
        else:
            need(row["acceptance"] == "NO_GO" and
                 row.get("test_git_blob_sha1") is None,
                 "P15E_NO_NEGATIVE_GATE", ident)
    need(gates == GATES | MILESTONES, "P15E_MISSING_GATE",
         "G0-G8 and P0-P10 must be covered")
    for name in ("docs/roadmap/circuitweave/P15_Traceability.md",
                 "docs/architecture/NORMATIVE_GAP_P15.md",
                 "docs/whitebook/README.md",
                 "docs/roadmap/README.md",
                 "docs/roadmap/circuitweave/03_Acceptance_Matrix.md",
                 "docs/roadmap/circuitweave/08_Audit_Implementation_Gates.md"):
        validate_doc_links(root, name)
    return hashlib.sha256(
        json.dumps(data, sort_keys=True, separators=(",", ":"),
                   ensure_ascii=False).encode("utf-8")).hexdigest()


def git(root, *argv):
    run = subprocess.run(("git",) + argv, cwd=root, text=True,
                         stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    need(run.returncode == 0, "P15E_GIT",
         " ".join(argv) + ": " + run.stderr)
    return run.stdout.strip()


def validate_live(data, root):
    current = git(root, "rev-parse", MAIN_REF)
    def ancestor(old, new):
        run = subprocess.run(("git", "merge-base", "--is-ancestor", old, new),
                             cwd=root, capture_output=True)
        return run.returncode == 0
    validate_baseline(data, current, ancestor)
    # A merged P15 commit changes main's SHA, but not the audited source
    # contents: tracked Git blob IDs, not a false HEAD equality, prove freshness.
    head = git(root, "rev-parse", "HEAD")
    if head == current:
        return []
    merge_base = git(root, "merge-base", current, "HEAD")
    need(merge_base == current, "P15E_STALE_BASE",
         "Review branch is not based on actual latest main")
    changed = git(root, "diff", "--name-only", current + "...HEAD").splitlines()
    need(changed, "P15E_OWNERSHIP", "Empty P15 change set")
    for path in changed:
        need(any(match(p, path) for p in P15) and
             not any(match(p, path) for p in OTHER),
             "P15E_OWNERSHIP", "Foreign file: " + path)
    return changed


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--root", default=".")
    parser.add_argument("--live", action="store_true")
    args = parser.parse_args()
    root = Path(args.root).resolve()
    try:
        data = load(root)
        digest = validate_matrix(data, root)
        changed = validate_live(data, root) if args.live else []
    except (Refusal, OSError, ValueError, KeyError, zipfile.BadZipFile) as error:
        print("P15 DOC AUDIT REFUSED:", error, file=sys.stderr)
        return 1
    print("P15 DOC AUDIT PASS: snapshot-scoped repository traceability; "
          "normative=" + data["normative"]["coverage"])
    print("matrix-sha256=" + digest + "; changed-files=" + str(len(changed)) +
          "; rows=" + str(len(data["requirements"])))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
