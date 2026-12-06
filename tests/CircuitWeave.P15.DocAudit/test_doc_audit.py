"""Positive/negative/mutation/replay tests for the P15 source-anchored audit."""
import copy
import unittest
from pathlib import Path
import audit

ROOT = Path(__file__).resolve().parents[2]


def pin_current_sources(data):
    """Use current Git blobs for isolated validator mutation tests only.

    The production CLI still checks the committed registry pins verbatim. This
    fixture helper lets each negative mutation reach its intended validation
    gate even while that historical registry is stale on the current checkout.
    """
    for row in data["requirements"]:
        for path_key, digest_key in (
                ("implementation_path", "implementation_git_blob_sha1"),
                ("test_path", "test_git_blob_sha1")):
            path = row.get(path_key)
            if path:
                row[digest_key] = audit.git(
                    ROOT, "hash-object", "--path=" + path, "--", path)
    return data


CURRENT_SOURCE_PINS = pin_current_sources(audit.load(ROOT))


class TraceabilityAuditTests(unittest.TestCase):
    def setUp(self):
        self.data = copy.deepcopy(CURRENT_SOURCE_PINS)

    def refuses(self, code, fn):
        with self.assertRaises(audit.Refusal) as ctx:
            fn()
        self.assertEqual(code, ctx.exception.code)

    def test_positive_replay_and_complete_inventory_with_current_source_pins(self):
        one = audit.validate_matrix(self.data, ROOT)
        two = audit.validate_matrix(copy.deepcopy(self.data), ROOT)
        self.assertEqual(one, two)
        self.assertEqual(64, len(one))
        self.assertEqual(19, len(self.data["repo_page_inventory"]["whitebook"]))
        self.assertEqual(10, len(self.data["repo_page_inventory"]["roadmap"]))
        self.assertEqual("UNVERIFIED_MISSING_SOURCE",
                         self.data["normative"]["coverage"])

    def test_committed_historical_pins_still_fail_closed_on_current_tree(self):
        historical = audit.load(ROOT)
        with self.assertRaises(audit.Refusal) as ctx:
            audit.validate_matrix(historical, ROOT)
        self.assertEqual("P15E_STALE_IMPLEMENTATION", ctx.exception.code)
        self.assertIn("G1-EVIDENCE-003", str(ctx.exception))

    def test_missing_normative_source_cannot_be_marked_complete(self):
        for coverage in ("FULL_PARITY", "SOURCE_PRESENT_UNRECONCILED"):
            bad = copy.deepcopy(self.data)
            bad["normative"]["coverage"] = coverage
            expected = ("P15E_NORMATIVE_UNPROVEN" if coverage == "FULL_PARITY"
                        else "P15E_NORMATIVE_MISSING")
            self.refuses(expected, lambda: audit.validate_normative(bad, ROOT))
        bad = copy.deepcopy(self.data)
        bad["normative"]["section_by_section_parity"] = True
        self.refuses("P15E_NORMATIVE_UNPROVEN",
                     lambda: audit.validate_normative(bad, ROOT))

    def test_merged_snapshot_does_not_immediately_become_stale(self):
        baseline = self.data["baseline_main_sha"]
        self.data["prior_audit"]["claim_current"] = False
        audit.validate_baseline(self.data, "f" * 40,
                                lambda old, new: old == baseline)
        self.refuses("P15E_STALE_BASE",
                     lambda: audit.validate_baseline(
                         self.data, "e" * 40, lambda old, new: False))

    def test_historic_audit_and_pr_stale_mutations(self):
        bad = copy.deepcopy(self.data)
        bad["prior_audit"]["claim_current"] = True
        self.refuses("P15E_STALE_AUDIT",
                     lambda: audit.validate_baseline(
                         bad, "f" * 40, lambda a, b: True))
        bad = copy.deepcopy(self.data)
        bad["pr_observations"].append(
            {"number": 999, "claim_current": True,
             "base_main_sha": "0" * 40,
             "implementation_confirmed_in_main": False})
        self.refuses("P15E_STALE_PR",
                     lambda: audit.validate_baseline(
                         bad, "f" * 40, lambda a, b: True))

    def test_build_sim_synthesis_and_status_overclaim(self):
        for key in ("build_is_equivalence", "sampled_vectors_are_formal",
                    "merged_pr_means_present_in_main"):
            bad = copy.deepcopy(self.data)
            bad["claim_policy"][key] = True
            with self.subTest(key=key):
                self.refuses("P15E_OVERCLAIM",
                             lambda: audit.validate_claims(bad))
        for status, gate in (("BLOCKED", "CANDIDATE_ONLY"),
                             ("CANDIDATE_ONLY", "GO_DOCS_ONLY"),
                             ("VERIFIED", "GO_ACCEPTED_RTL")):
            bad = copy.deepcopy(self.data)
            bad["requirements"][2]["status"] = status
            bad["requirements"][2]["acceptance"] = gate
            self.refuses("P15E_OVERCLAIM",
                         lambda: audit.validate_claims(bad))

    def test_blocked_cpu_or_target_cannot_be_promoted_by_negative_adapter(self):
        for identifier in audit.BLOCKED_AT_SNAPSHOT:
            bad = copy.deepcopy(self.data)
            row = next(x for x in bad["requirements"] if x["id"] == identifier)
            row["status"] = "CANDIDATE_ONLY"
            row["acceptance"] = "CANDIDATE_ONLY"
            with self.subTest(id=identifier):
                self.refuses("P15E_OVERCLAIM",
                             lambda: audit.validate_claims(bad))

    def test_modified_implementation_even_if_symbol_still_exists(self):
        bad = copy.deepcopy(self.data)
        bad["requirements"][2]["implementation_git_blob_sha1"] = "0" * 40
        self.refuses("P15E_STALE_IMPLEMENTATION",
                     lambda: audit.validate_matrix(bad, ROOT))
        bad = copy.deepcopy(self.data)
        with_test = next(r for r in bad["requirements"] if r.get("test_path"))
        with_test["test_git_blob_sha1"] = "1" * 40
        self.refuses("P15E_STALE_IMPLEMENTATION",
                     lambda: audit.validate_matrix(bad, ROOT))

    def test_symbol_and_exact_negative_witness(self):
        bad = copy.deepcopy(self.data)
        bad["requirements"][2]["symbol_token"] = "ImaginaryMethodWillNeverExist"
        self.refuses("P15E_SYMBOL_DRIFT", lambda: audit.validate_matrix(bad, ROOT))
        bad = copy.deepcopy(self.data)
        with_test = next(r for r in bad["requirements"] if r.get("test_path"))
        with_test["test_token"] = "Refuses("
        self.refuses("P15E_TEST_DRIFT", lambda: audit.validate_matrix(bad, ROOT))

    def test_missing_and_unsafe_path(self):
        self.refuses("P15E_MISSING_PATH",
                     lambda: audit.safe_file(ROOT, "../outside"))
        bad = copy.deepcopy(self.data)
        bad["requirements"][2]["implementation_path"] = "src/no-such-method.cs"
        self.refuses("P15E_MISSING_PATH",
                     lambda: audit.validate_matrix(bad, ROOT))

    def test_ownership_overlap(self):
        audit.validate_ownership()
        self.refuses("P15E_OWNERSHIP",
                     lambda: audit.validate_ownership(
                         others=audit.OTHER + ("docs/roadmap/**",)))

    def test_missing_gate(self):
        bad = copy.deepcopy(self.data)
        bad["requirements"] = [r for r in bad["requirements"]
                               if r["gate"] != "P10"]
        self.refuses("P15E_MISSING_GATE",
                     lambda: audit.validate_matrix(bad, ROOT))

    def test_missing_negative_or_bogus_no_go(self):
        bad = copy.deepcopy(self.data)
        row = next(x for x in bad["requirements"] if x["status"] == "CANDIDATE_ONLY")
        row["test_path"] = None
        row["test_git_blob_sha1"] = None
        self.refuses("P15E_NO_NEGATIVE_GATE",
                     lambda: audit.validate_matrix(bad, ROOT))

    def test_whitebook_chapter_omission_or_fake_parity(self):
        bad = copy.deepcopy(self.data)
        bad["repo_page_inventory"]["whitebook"].pop()
        self.refuses("P15E_PAGE_DRIFT", lambda: audit.validate_matrix(bad, ROOT))
        bad = copy.deepcopy(self.data)
        bad["repo_page_inventory"]["whitebook"][0]["coverage"] = "FULL_PARITY"
        self.refuses("P15E_NORMATIVE_UNPROVEN",
                     lambda: audit.validate_matrix(bad, ROOT))

    def test_roadmap_relocation_and_supplement(self):
        audit.validate_page_inventory(self.data, ROOT)

        bad = copy.deepcopy(self.data)
        chapter = bad["repo_page_inventory"]["roadmap"][0]
        chapter["path"] = chapter["path"].replace("/circuitweave/", "/")
        self.refuses("P15E_PAGE_DRIFT", lambda: audit.validate_page_inventory(bad, ROOT))

        bad = copy.deepcopy(self.data)
        historical = bad["repo_page_inventory"]["roadmap"]
        supplement = bad["repo_roadmap_supplement"]["pages"]
        historical[0], supplement[0] = supplement[0], historical[0]
        self.refuses("P15E_PAGE_DRIFT", lambda: audit.validate_page_inventory(bad, ROOT))

        bad = copy.deepcopy(self.data)
        bad["repo_roadmap_supplement"]["pages"].pop()
        self.refuses("P15E_PAGE_DRIFT", lambda: audit.validate_page_inventory(bad, ROOT))

        bad = copy.deepcopy(self.data)
        bad["repo_roadmap_supplement"]["schema"] = "cw-p15-roadmap-supplement/v2"
        self.refuses("P15E_SCHEMA", lambda: audit.validate_page_inventory(bad, ROOT))


if __name__ == "__main__":
    unittest.main()
