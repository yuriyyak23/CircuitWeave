#!/usr/bin/env python3
"""Independent Draft 2020-12 shape checks; .NET smoke covers semantic cross-references."""
import copy
import json
from pathlib import Path
from jsonschema import Draft202012Validator

root = Path(__file__).resolve().parents[2]
schema = json.loads((root / "schemas/bindings.v0.3.schema.json").read_text(encoding="utf-8"))
sample = json.loads((root / "tests/CircuitWeave.P01.Bindings.Schema/fixtures/v03-full.json").read_text(encoding="utf-8"))
Draft202012Validator.check_schema(schema)
validator = Draft202012Validator(schema)
assert not list(validator.iter_errors(sample)), "full fixture rejected by draft 2020-12"

def rejects(label, edit):
    altered = copy.deepcopy(sample)
    edit(altered)
    errors = list(validator.iter_errors(altered))
    assert errors, f"{label}: JSON schema accepted invalid shape"

def hw(data):
    return data["bindings"][0]["hardware"]

rejects("missing clock", lambda d: hw(d).pop("clock"))
rejects("missing reset", lambda d: hw(d).pop("reset"))
rejects("undefined RDW", lambda d: hw(d)["memory"].__setitem__("readDuringWrite", "undefined"))
rejects("missing memory geometry", lambda d: hw(d).pop("memory"))
rejects("missing memory write enable", lambda d: hw(d)["memory"]["ports"][0].pop("writeEnablePort"))
rejects("unknown hardware field", lambda d: hw(d).__setitem__("guess", True))
rejects("four state must be boolean", lambda d: hw(d)["ports"][0].__setitem__("fourState", "false"))
rejects("wrong signedness", lambda d: hw(d)["ports"][0].__setitem__("signedness", "mixed"))
rejects("fault mode needs faultPort", lambda d: hw(d)["faults"].pop("faultPort"))
rejects("missing handshake ordering", lambda d: hw(d)["channels"][0].pop("ordering"))
rejects("missing channel payload", lambda d: hw(d)["channels"][0].__setitem__("payloadPorts", []))
rejects("duplicate channel payload", lambda d: hw(d)["channels"][0]["payloadPorts"].append(
    hw(d)["channels"][0]["payloadPorts"][0]))
rejects("stale schema", lambda d: d.__setitem__("schemaVersion", "hwbindings/v0.2"))
rejects("verified needs evidence", lambda d: d["bindings"][0].__setitem__("status", "verified"))
rejects("clocked kind requires edge", lambda d: d["bindings"][1]["hardware"]["clock"].pop("edge"))
rejects("combinational cannot declare clock", lambda d: d["bindings"][2]["hardware"].__setitem__("clock", {"signal":"clk","edge":"rising"}))

def checked_fault_none(data):
    fault = data["bindings"][1]["hardware"]["faults"]
    fault["mode"] = "none"
    fault["codes"] = []
    fault.pop("faultPort", None)

rejects("checked overflow requires explicit fault", checked_fault_none)
rejects("checked overflow code missing", lambda d: d["bindings"][1]["hardware"]["faults"].__setitem__(
    "codes", ["otherFault"]))

print("P01 schema PASS: draft2020-12 positive + 18 negative shapes; duplicate JSON keys handled by .NET parser.")
