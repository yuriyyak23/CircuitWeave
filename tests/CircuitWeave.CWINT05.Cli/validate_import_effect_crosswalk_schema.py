#!/usr/bin/env python3
"""Validate emitted static import-effect crosswalk shape and fail-closed invariants."""
import argparse
import copy
import json
from pathlib import Path

from jsonschema import Draft202012Validator


parser = argparse.ArgumentParser()
parser.add_argument("--schema", required=True, type=Path)
parser.add_argument("--instance", required=True, type=Path)
args = parser.parse_args()

schema = json.loads(args.schema.read_text(encoding="utf-8"))
instance = json.loads(args.instance.read_text(encoding="utf-8"))
Draft202012Validator.check_schema(schema)
validator = Draft202012Validator(schema)
errors = list(validator.iter_errors(instance))
assert not errors, "emitted crosswalk rejected: " + "; ".join(error.message for error in errors)
assert instance["effectCount"] == len(instance["effects"]), "effectCount does not match effects length"
assert instance["evaluationInvoked"] is False and instance["captureProduced"] is False
assert instance["closureComplete"] is False
assert instance["reviewStatus"] == "Unreviewed" and instance["admissionStatus"] == "NotAdmitted"


def rejects(label, mutate):
    altered = copy.deepcopy(instance)
    mutate(altered)
    errors = list(validator.iter_errors(altered))
    assert errors, f"{label}: schema accepted invalid crosswalk"


rejects("promoted admission", lambda data: data.__setitem__("admissionStatus", "Admitted"))
rejects("complete closure", lambda data: data.__setitem__("closureComplete", True))
rejects("unknown selector outcome", lambda data: data["effects"][0].__setitem__("matchCardinality", "1"))
rejects("unknown top-level field", lambda data: data.__setitem__("ownerApproved", True))
rejects("missing source condition facts", lambda data: data["effects"][0].pop("conditionFacts"))

print(f"crosswalk schema PASS: Draft 2020-12; {len(instance['effects'])} emitted effects; 5 fail-closed mutations refused")
