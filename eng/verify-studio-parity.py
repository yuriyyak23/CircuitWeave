#!/usr/bin/env python3
"""Offline parity check against pinned Studio v1 schema fixtures, not equivalence proof.

This is a deliberately limited contract check using Python stdlib. A real
StudioWorkspaceLoader test is gated on private-repository read credentials.
"""
import hashlib
import json
import pathlib
import sys

schemas = pathlib.Path(__file__).resolve().parent.parent / "tests" / "fixtures" / "studio"
root = pathlib.Path(sys.argv[1]).resolve() if len(sys.argv) == 2 else None
if root is None:
    raise SystemExit("usage: verify-studio-parity.py <published-workspace>")

project_schema = json.loads((schemas / "project.v1.schema.json").read_text())
graph_schema = json.loads((schemas / "graph.v1.schema.json").read_text())
manifest = json.loads((root / "studio.project.json").read_text())

def check(obj, schema, name):
    assert isinstance(obj, dict), name + " must be an object"
    missing = set(schema["required"]) - set(obj)
    assert not missing, f"{name} missing {sorted(missing)}"
    if schema.get("additionalProperties") is False:
        assert not (set(obj) - set(schema["properties"])), f"{name} unknown properties"
    assert obj["schemaVersion"] == schema["properties"]["schemaVersion"]["const"]

check(manifest, project_schema, "Studio project")
assert manifest["defaultGraphArtifactId"] == "hwir"
types = project_schema["properties"]["artifacts"]["items"]["properties"]["kind"]["enum"]
fields = project_schema["properties"]["artifacts"]["items"]
assert manifest["artifacts"], "empty Studio manifest"
ids = set()
for artifact in manifest["artifacts"]:
    assert set(fields["required"]).issubset(artifact)
    assert not (set(artifact) - set(fields["properties"]))
    assert artifact["kind"] in types, "unknown Studio v1 artifact type"
    assert artifact["id"] not in ids
    ids.add(artifact["id"])
    assert isinstance(artifact["byteLength"], int)
    assert len(artifact["sha256"]) == 64
    rel = pathlib.PurePosixPath(artifact["relativePath"])
    assert not rel.is_absolute() and ".." not in rel.parts
    path = (root / pathlib.Path(*rel.parts)).resolve()
    assert path.is_relative_to(root), "artifact escapes workspace"
    payload = path.read_bytes()
    assert len(payload) == artifact["byteLength"]
    assert hashlib.sha256(payload).hexdigest() == artifact["sha256"]

assert "hwir" in ids
default = next(a for a in manifest["artifacts"] if a["id"] == "hwir")
assert default["kind"] == "hardwareIr"
snapshot = (root / pathlib.Path(*pathlib.PurePosixPath(default["relativePath"]).parts)).parent
hwir = json.loads((snapshot / "hwir-preview.json").read_text())
assert hwir["schemaVersion"] == "hwir/v0.1"
assert len(hwir["modules"]) > 0 and not hwir["evidence"], "no invented proof"
graph = json.loads((snapshot / "graph.json").read_text())
check(graph, graph_schema, "Studio graph")
node_schema = graph_schema["properties"]["nodes"]["items"]
edge_schema = graph_schema["properties"]["edges"]["items"]
node_kinds = node_schema["properties"]["kind"]["enum"]
edge_kinds = edge_schema["properties"]["kind"]["enum"]
assert graph["trust"] == "structuralOnly"
node_ids = set()
for node in graph["nodes"]:
    assert set(node_schema["required"]).issubset(node)
    assert not (set(node) - set(node_schema["properties"]))
    assert node["id"] not in node_ids
    assert node["kind"] in node_kinds
    node_ids.add(node["id"])
assert graph["topModuleId"] in node_ids
for edge in graph["edges"]:
    assert set(edge_schema["required"]).issubset(edge)
    assert not (set(edge) - set(edge_schema["properties"]))
    assert edge["kind"] in edge_kinds
    assert edge["fromId"] in node_ids and edge["toId"] in node_ids
map_json = json.loads((snapshot / "source-map.json").read_text())
assert map_json["schemaVersion"] == "cwstudio.sourcemap/v1"
assert map_json["snapshotId"] == manifest["projectId"]
state = json.loads((snapshot / "studio-build-state.json").read_text())
assert state["schemaVersion"] == "cwstudio.build-state/v1"
assert state["status"] in {"candidateOnly", "blocked"}, "publication must remain non-verified"
assert all(x["status"] in {"notRun", "completed", "refused"} for x in state["stages"])
print("Pinned Studio v1 schema fixture parity PASS (offline; independent RTL proof NOT RUN).")
