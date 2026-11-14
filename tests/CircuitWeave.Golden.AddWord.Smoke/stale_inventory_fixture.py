"""Create a self-consistent imported snapshot whose first live source is stale.

All writes are confined to a new child directory of the system temporary folder.
The captured bytes and both artifact hashes remain consistent, so the producer
must reject the current-file comparison, not just an outer digest mismatch.
"""
import base64
import hashlib
import json
import os
import sys
import tempfile
from pathlib import Path

source = Path(sys.argv[1]).resolve(strict=True)
target = Path(sys.argv[2]).resolve()
if target.parent != Path(tempfile.gettempdir()).resolve() or target.exists():
    raise ValueError("fixture must be a new direct child of TEMP")
target.mkdir()
manifest = json.loads(source.read_text(encoding="utf-8-sig"))
artifacts = {x["id"]: x for x in manifest["artifacts"]}

def read_artifact(name):
    item = artifacts[name]
    path = (source.parent / item["relativePath"]).resolve(strict=True)
    path.relative_to(source.parent)
    data = path.read_bytes()
    if hashlib.sha256(data).hexdigest() != item["sha256"]:
        raise ValueError("source artifact hash differs")
    return data

inventory = json.loads(read_artifact("source-inventory"))
capture = json.loads(read_artifact("captured-sources"))
dependencies = read_artifact("source-dependencies")
identity = inventory["capturedSourceFiles"][0]
old = identity["path"]
entry = next(x for x in capture["files"] if x["path"] == old)
data = base64.b64decode(entry["bytes"], validate=True)
if len(data) == 0:
    raise ValueError("fixture source must be nonempty")
live = target / "stale-input.cs"
live.write_bytes(bytes([data[0] ^ 1]) + data[1:])
identity["path"] = str(live)
entry["path"] = str(live)

def write_json(name, value):
    data = json.dumps(value, ensure_ascii=True, separators=(",", ":")).encode()
    (target / name).write_bytes(data)
    return data

inv_bytes = write_json("source-inventory.json", inventory)
capture["inventorySha256"] = hashlib.sha256(inv_bytes).hexdigest()
cap_bytes = write_json("captured-sources.json", capture)
(target / "source-dependencies.json").write_bytes(dependencies)
for name, filename, data in (("source-inventory", "source-inventory.json", inv_bytes),
                              ("captured-sources", "captured-sources.json", cap_bytes),
                              ("source-dependencies", "source-dependencies.json", dependencies)):
    item = artifacts[name]
    item["relativePath"] = filename
    item["byteLength"] = len(data)
    item["sha256"] = hashlib.sha256(data).hexdigest()
write_json("studio.project.json", manifest)
print("Created stale-source fixture:", live)
