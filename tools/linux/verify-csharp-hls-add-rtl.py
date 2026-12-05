#!/usr/bin/env python3
"""Independently simulate one manifest-bound unsigned HWIR add candidate with Icarus Verilog."""

import argparse
import base64
import hashlib
import json
from pathlib import Path, PurePosixPath
import platform
import re
import stat
import shutil
import subprocess
import sys
import tempfile

MAX_MANIFEST_BYTES = 1024 * 1024
MAX_INDEX_BYTES = 4 * 1024 * 1024
MAX_RECEIPT_BYTES = 512 * 1024
MAX_LOCATION_MAP_BYTES = 2 * 1024 * 1024
MAX_RECEIPT_REFERENCED_BYTES = 128 * 1024 * 1024
MAX_HWIR_BYTES = 4 * 1024 * 1024
MAX_RTL_BYTES = 16 * 1024 * 1024


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def unique_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"duplicate JSON property: {key}")
        result[key] = value
    return result


def read_json(path: Path, maximum: int):
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_size < 1 or info.st_size > maximum:
        raise ValueError(f"JSON file is not regular or exceeds its {maximum}-byte bound: {path.name}")
    data = path.read_bytes()
    if len(data) != info.st_size:
        raise ValueError(f"JSON file is empty or exceeds its {maximum}-byte bound: {path.name}")
    return json.loads(data, object_pairs_hook=unique_object), data


def artifact_path(root: Path, relative: str) -> Path:
    if not isinstance(relative, str) or "\\" in relative:
        raise ValueError("manifest artifact path is malformed")
    item = PurePosixPath(relative)
    if item.is_absolute() or not item.parts or any(part in ("", ".", "..") for part in item.parts):
        raise ValueError("manifest artifact path is unsafe")
    path = root.joinpath(*item.parts)
    resolved = path.resolve(strict=True)
    root_resolved = root.resolve(strict=True)
    if root_resolved not in resolved.parents:
        raise ValueError("manifest artifact escapes publication root")
    current = root_resolved
    for part in path.relative_to(root).parts:
        current /= part
        if current.is_symlink():
            raise ValueError("manifest artifact path contains a symbolic link")
    if not stat.S_ISREG(path.stat().st_mode):
        raise ValueError("manifest artifact is not a regular file")
    return path


def pinned_artifact(root: Path, artifacts: dict, artifact_id: str, kind: str, maximum: int):
    row = artifacts.get(artifact_id)
    if not isinstance(row, dict) or row.get("kind") != kind:
        raise ValueError(f"manifest does not bind required {kind} artifact {artifact_id!r}")
    path = artifact_path(root, row.get("relativePath"))
    info = path.stat()
    declared_bytes = row.get("byteLength")
    if (not isinstance(declared_bytes, int) or isinstance(declared_bytes, bool) or
            declared_bytes < 0 or declared_bytes > maximum or info.st_size != declared_bytes):
        raise ValueError(f"manifest artifact length is outside its bound: {artifact_id}")
    data = path.read_bytes()
    if (len(data) != declared_bytes or
            not isinstance(row.get("sha256"), str) or sha(data) != row["sha256"].lower()):
        raise ValueError(f"manifest-bound artifact SHA or length mismatch: {artifact_id}")
    return path, data, row["sha256"].lower()


def _source_texts(publication: Path, artifacts: dict, receipt: dict):
    inventory_pin = receipt.get("sourceInventory")
    captured_pin = receipt.get("capturedSources")
    if not isinstance(inventory_pin, dict) or not isinstance(captured_pin, dict):
        raise ValueError("exact RTL location requires captured source and inventory pins")
    _, inventory_bytes, _ = pinned_artifact(publication, artifacts, inventory_pin.get("artifactId"),
        "sourceInventory", MAX_RECEIPT_REFERENCED_BYTES)
    _, captured_bytes, _ = pinned_artifact(publication, artifacts, captured_pin.get("artifactId"),
        "capturedSources", MAX_RECEIPT_REFERENCED_BYTES)
    inventory = json.loads(inventory_bytes, object_pairs_hook=unique_object)
    captured = json.loads(captured_bytes, object_pairs_hook=unique_object)
    if (not isinstance(inventory, dict) or inventory.get("schema") != "circuitweave.source-coverage-index/v1" or
            not isinstance(inventory.get("capturedSourceFiles"), list) or
            not isinstance(captured, dict) or captured.get("schema") != "circuitweave.captured-sources/v1" or
            not isinstance(captured.get("files"), list) or captured.get("inventorySha256") != sha(inventory_bytes)):
        raise ValueError("exact RTL location source artifacts are outside the bounded source snapshot profile")
    by_absolute = {}
    for item in captured["files"]:
        if (not isinstance(item, dict) or not isinstance(item.get("path"), str) or
                not isinstance(item.get("bytes"), str) or item["path"] in by_absolute):
            raise ValueError("captured source rows are malformed or duplicated")
        try:
            source = base64.b64decode(item["bytes"], validate=True)
        except (ValueError, base64.binascii.Error) as error:
            raise ValueError("captured source bytes are not canonical base64") from error
        by_absolute[item["path"]] = source
    result = {}
    for item in inventory["capturedSourceFiles"]:
        if (not isinstance(item, dict) or not isinstance(item.get("relativePath"), str) or
                not isinstance(item.get("path"), str) or not isinstance(item.get("sha256"), str) or
                not isinstance(item.get("length"), int) or isinstance(item.get("length"), bool)):
            raise ValueError("source inventory row is malformed")
        source = by_absolute.get(item["path"])
        if (source is None or len(source) != item["length"] or sha(source) != item["sha256"] or
                item["relativePath"] in result):
            raise ValueError("captured source bytes disagree with the source inventory")
        result[item["relativePath"]] = source
    if len(result) != len(by_absolute):
        raise ValueError("captured source set and source inventory have different membership")
    basenames = [Path(path).name for path in result]
    if len(set(basenames)) != len(basenames):
        raise ValueError("captured source basenames are ambiguous for RTL location comments")
    return result


def _utf16_slice(text: str, start: int, length: int):
    offsets = {0: 0}
    units = 0
    for index, character in enumerate(text):
        units += len(character.encode("utf-16-le")) // 2
        offsets[units] = index + 1
    if start not in offsets or start + length not in offsets:
        raise ValueError("exact RTL location source span splits a UTF-16 code point or exceeds source bytes")
    return text[offsets[start]:offsets[start + length]]


def _source_position(text: str, offset: int):
    prefix = _utf16_slice(text, 0, offset)
    lines = re.split(r"\r\n|\r|\n", prefix)
    line = len(lines)
    column = len(lines[-1].encode("utf-16-le")) // 2 + 1
    return line, column


def _validate_exact_location(row: dict, indexed: dict, receipt: dict, publication: Path,
                             artifacts: dict, hwir_bytes: bytes, rtl_bytes: bytes):
    if (indexed.get("sourceHwirMappingStatus") != "Partial" or
            indexed.get("sourceHwirMappingsOmitted") != 0 or
            not isinstance(indexed.get("sourceHwirMappings"), list) or
            not isinstance(indexed.get("moduleName"), str) or
            not isinstance(indexed.get("declarationStart"), int) or
            not isinstance(indexed.get("declarationLength"), int)):
        raise ValueError("exact RTL location requires complete selected-root source-to-HWIR mapping metadata")
    sources = _source_texts(publication, artifacts, receipt)
    source_path = row["sourcePath"]
    source_bytes = sources.get(source_path)
    if source_bytes is None:
        raise ValueError("exact RTL location source path is not uniquely captured")
    try:
        source_text = source_bytes.decode("utf-8-sig", errors="strict")
    except UnicodeDecodeError as error:
        raise ValueError("exact RTL location source bytes are not UTF-8") from error
    if (sha(source_bytes) != row["sourceSha256"] or
            row["sourceSpanStart"] != indexed["declarationStart"] or
            row["sourceSpanLength"] != indexed["declarationLength"]):
        raise ValueError("exact RTL location source span disagrees with the indexed declaration")
    span = _utf16_slice(source_text, row["sourceSpanStart"], row["sourceSpanLength"])
    span_sha = sha(span.encode("utf-8"))
    source_line, source_column = _source_position(source_text, row["sourceSpanStart"])
    if (span_sha != row["sourceSpanSha256"] or
            (source_line, source_column) != (row["sourceLine"], row["sourceColumn"])):
        raise ValueError("exact RTL location source span digest or UTF-16 position disagrees with captured bytes")

    mappings = indexed["sourceHwirMappings"]
    if any(not isinstance(item, dict) for item in mappings):
        raise ValueError("selected-root source-to-HWIR mappings are malformed")
    module_rows = [item for item in mappings if item.get("hwirElementKind") == "module" and
                   item.get("sourcePath") == source_path and item.get("sourceSpanStart") == row["sourceSpanStart"] and
                   item.get("sourceSpanLength") == row["sourceSpanLength"]]
    if len(module_rows) != 1:
        raise ValueError("source span does not map to exactly one HWIR module")
    module_map = module_rows[0]
    output_node_id = row["hwirOutputNodeId"]
    drive_rows = [item for item in mappings if item.get("hwirElementKind") == "node" and
                  item.get("hwirElementId") == output_node_id and item.get("sourcePath") == source_path and
                  item.get("sourceSpanStart") == row["sourceSpanStart"] and
                  item.get("sourceSpanLength") == row["sourceSpanLength"]]
    if len(drive_rows) != 1:
        raise ValueError("source span does not map to exactly one HWIR output drive")
    drive_map = drive_rows[0]
    for mapped in (module_map, drive_map):
        if (mapped.get("sourceSha256") != row["sourceSha256"] or
                mapped.get("sourceSpanSha256") != row["sourceSpanSha256"] or
                mapped.get("sourceLine") != source_line or mapped.get("sourceColumn") != source_column or
                mapped.get("sourceIdentitySha256") != row["symbolIdentitySha256"] or
                mapped.get("canonicalHwirSha256") != row["canonicalHwirSha256"]):
            raise ValueError("source-to-HWIR mapping row disagrees with exact location claim")

    hwir = json.loads(hwir_bytes, object_pairs_hook=unique_object)
    modules = hwir.get("modules") if isinstance(hwir, dict) else None
    matches = [module for module in modules or [] if isinstance(module, dict) and
               module.get("id") == module_map.get("hwirElementId") and
               module.get("name") == row["rtlModule"]]
    if len(matches) != 1 or hwir.get("topModule") != row["rtlModule"]:
        raise ValueError("exact RTL location does not identify one canonical HWIR top module")
    module = matches[0]
    origin = module.get("origin")
    if (not isinstance(origin, dict) or origin.get("identityDigest") != row["symbolIdentitySha256"] or
            origin.get("path") != source_path or origin.get("spanStart") != row["sourceSpanStart"] or
            origin.get("spanLength") != row["sourceSpanLength"] or origin.get("line") != source_line or
            origin.get("column") != source_column):
        raise ValueError("canonical HWIR module origin disagrees with the captured source span")
    nodes = module.get("nodes")
    drives = [node for node in nodes or [] if isinstance(node, dict) and node.get("kind") == "drive" and
              module["id"] + ":" + str(node.get("id")) == output_node_id and
              node.get("outputPort") == row["rtlSignal"]]
    if len(drives) != 1:
        raise ValueError("exact RTL location does not identify one HWIR output drive")
    drive_origin = drives[0].get("origin")
    if (not isinstance(drive_origin, dict) or drive_origin.get("identityDigest") != row["symbolIdentitySha256"] or
            drive_origin.get("path") != source_path or drive_origin.get("spanStart") != row["sourceSpanStart"] or
            drive_origin.get("spanLength") != row["sourceSpanLength"] or drive_origin.get("line") != source_line or
            drive_origin.get("column") != source_column):
        raise ValueError("HWIR output drive origin disagrees with the captured source identity/span")

    try:
        rtl_text = rtl_bytes.decode("utf-8", errors="strict")
    except UnicodeDecodeError as error:
        raise ValueError("exact RTL location RTL artifact is not UTF-8") from error
    lines = rtl_text.splitlines()
    module_headers = [(number, match) for number, line in enumerate(lines, 1)
                      if (match := re.match(r"\s*module\s+([A-Za-z_][A-Za-z0-9_$]*)\s*\(", line))]
    matching_headers = [(number, match, lines[number - 1]) for number, match in module_headers
                        if match.group(1) == row["rtlModule"]]
    if len(matching_headers) != 1 or len(module_headers) != 1:
        raise ValueError("exact RTL location module is missing or ambiguous")
    header_line, _header_match, header_text = matching_headers[0]
    source_location_pattern = re.compile(r"//\s*([^\s:,]+):(\d+):(\d+)")
    module_locations = source_location_pattern.findall(header_text)
    if (len(module_locations) != 1 or
            (Path(module_locations[0][0]).name, int(module_locations[0][1]), int(module_locations[0][2])) !=
            (Path(source_path).name, source_line, source_column)):
        raise ValueError("firtool module source location does not match the captured root declaration")
    end_candidates = [number for number in range(header_line + 1, len(lines) + 1)
                      if re.match(r"\s*endmodule\b", lines[number - 1])]
    if len(end_candidates) != 1:
        raise ValueError("exact RTL module boundary is missing or ambiguous")
    module_body = [(number, lines[number - 1]) for number in range(header_line + 1, end_candidates[0])]
    output_ports = []
    for number, line in module_body:
        for match in re.finditer(r"\boutput\b[^;\n]*?\b" + re.escape(row["rtlSignal"]) + r"\b", line):
            output_ports.append((number, match.start() + match.group(0).rfind(row["rtlSignal"]) + 1))
    assignments = [(number, line) for number, line in module_body
                   if re.search(r"\bassign\s+" + re.escape(row["rtlSignal"]) + r"\s*=", line)]
    if len(output_ports) != 1 or len(assignments) != 1:
        raise ValueError("exact RTL output port or assignment is missing or ambiguous")
    if (output_ports[0][0], output_ports[0][1]) != (row["rtlLine"], row["rtlColumn"]):
        raise ValueError("exact RTL location coordinates do not identify the unique output signal declaration")

    # The backend location on the output assignment must account for every source
    # origin in the selected HWIR output cone, and for no unrelated captured file.
    node_by_id = {node.get("id"): node for node in nodes or [] if isinstance(node, dict)}
    expected_locations = set()
    visited = set()
    pending = [drives[0].get("value")]
    while pending:
        value = pending.pop()
        if not isinstance(value, str) or value in visited:
            continue
        visited.add(value)
        node = node_by_id.get(value)
        if node is None:
            continue
        node_origin = node.get("origin")
        if isinstance(node_origin, dict):
            source_file = node_origin.get("path")
            if source_file not in sources:
                raise ValueError("HWIR output cone references a source outside captured inventory")
            matching_map = [item for item in mappings if item.get("hwirElementKind") == "node" and
                            item.get("hwirElementId") == module["id"] + ":" + str(node.get("id")) and
                            item.get("sourcePath") == source_file and
                            item.get("sourceSpanStart") == node_origin.get("spanStart") and
                            item.get("sourceSpanLength") == node_origin.get("spanLength")]
            if len(matching_map) != 1:
                raise ValueError("HWIR output cone source origin is not uniquely represented in design index")
            mapped = matching_map[0]
            mapped_text = sources[source_file].decode("utf-8-sig", errors="strict")
            mapped_span = _utf16_slice(mapped_text, mapped["sourceSpanStart"], mapped["sourceSpanLength"])
            mapped_line, mapped_column = _source_position(mapped_text, mapped["sourceSpanStart"])
            if (sha(sources[source_file]) != mapped["sourceSha256"] or
                    sha(mapped_span.encode("utf-8")) != mapped["sourceSpanSha256"] or
                    mapped["canonicalHwirSha256"] != row["canonicalHwirSha256"] or
                    (node_origin.get("identityDigest") != mapped["sourceIdentitySha256"]) or
                    (mapped.get("sourceLine"), mapped.get("sourceColumn")) != (mapped_line, mapped_column) or
                    (node_origin.get("line"), node_origin.get("column")) !=
                    (mapped_line, mapped_column)):
                raise ValueError("HWIR output cone source origin disagrees with captured source mapping")
            expected_locations.add((Path(source_file).name, mapped["sourceLine"], mapped["sourceColumn"]))
        operands = node.get("operands", [])
        if isinstance(operands, list):
            pending.extend(operands)
    drive_origin = drives[0].get("origin")
    expected_locations.add((Path(drive_origin["path"]).name, drive_origin["line"], drive_origin["column"]))
    actual_locations = []
    assign_comment = assignments[0][1].partition("//")[2]
    location_pattern = r"([^\s,:{}]+):(\d+):(?:\{(\d+(?:,\d+)*)\}|(\d+))"
    shorthand_pattern = r":(\d+):(\d+)"
    comment_locations = list(re.finditer(location_pattern, assign_comment))
    if (not comment_locations or not re.fullmatch(
            r"\s*" + location_pattern + r"(?:\s*,\s*(?:" + location_pattern + r"|" + shorthand_pattern + r"))*\s*", assign_comment)):
        raise ValueError("firtool output assignment has malformed or unrecognized source location annotations")
    tokens = re.finditer(r"([^\s,:{}]+):(\d+):(?:\{(\d+(?:,\d+)*)\}|(\d+))|:(\d+):(\d+)", assign_comment)
    last_source_file = None
    for location_match in tokens:
        source_file, line, coordinates, single_column, short_line, short_column = location_match.groups()
        if source_file is None:
            if last_source_file is None:
                raise ValueError("firtool shorthand location has no preceding source file identity")
            source_file, line, coordinates, single_column = last_source_file, short_line, None, short_column
        else:
            last_source_file = source_file
        if sum(1 for path in sources if Path(path).name == Path(source_file).name) != 1:
            raise ValueError("firtool assignment location basename does not uniquely resolve to captured source")
        for column in (coordinates.split(",") if coordinates else [single_column]):
            actual_locations.append((Path(source_file).name, int(line), int(column)))
    if len(actual_locations) != len(set(actual_locations)) or set(actual_locations) != expected_locations:
        raise ValueError("firtool output assignment source locations do not exactly match the HWIR output cone")


def validate_location_map_bytes(data: bytes, receipt: dict, index: dict, root_id: str,
                                publication: Path | None = None, artifacts: dict | None = None,
                                hwir_bytes: bytes | None = None, rtl_bytes: bytes | None = None):
    location_map = json.loads(data, object_pairs_hook=unique_object)
    map_fields = ["schema", "snapshotSha256", "companionSha256", "roots"]
    row_fields = ["rootId", "status", "reason", "symbolIdentitySha256", "sourcePath", "sourceSha256",
                  "sourceSpanStart", "sourceSpanLength", "sourceSpanSha256", "sourceLine", "sourceColumn",
                  "hwirArtifactId", "canonicalHwirSha256", "hwirOutputNodeId", "rtlArtifactId",
                  "rtlArtifactSha256", "rtlModule", "rtlSignal", "rtlLine", "rtlColumn"]
    if (not isinstance(location_map, dict) or list(location_map) != map_fields or
            location_map.get("schema") != "circuitweave.csharp-hls-rtl-location-map/v1"):
        raise ValueError("atomic receipt RTL location map has unsupported or noncanonical fields")
    if (location_map.get("snapshotSha256") != receipt.get("snapshotSha256") or
            location_map.get("companionSha256") != receipt.get("companionSha256") or
            index.get("snapshotSha256") != receipt.get("snapshotSha256") or
            index.get("companionSha256") != receipt.get("companionSha256")):
        raise ValueError("atomic receipt RTL location map snapshot/companion identity disagrees")
    map_roots = location_map.get("roots")
    index_roots = index.get("roots")
    if (not isinstance(map_roots, list) or not 1 <= len(map_roots) <= 60 or
            not isinstance(index_roots, list) or not 1 <= len(index_roots) <= 60 or
            any(not isinstance(row, dict) or not isinstance(row.get("rootId"), str) for row in index_roots)):
        raise ValueError("atomic receipt RTL location map or design-index root inventory is malformed")
    expected_ids = [row["rootId"] for row in index_roots]
    map_ids = [row.get("rootId") if isinstance(row, dict) else None for row in map_roots]
    if (len(set(expected_ids)) != len(expected_ids) or len(set(map_ids)) != len(map_ids) or
            expected_ids != sorted(expected_ids) or map_ids != expected_ids):
        raise ValueError("atomic receipt RTL location map root inventory disagrees with the design index")
    digest = re.compile(r"[0-9a-f]{64}")
    for row in map_roots:
        if not isinstance(row, dict) or list(row) != row_fields or row.get("status") not in (
                "ExactLocationCandidate", "Unmapped"):
            raise ValueError("atomic receipt RTL location map row has unsupported or noncanonical fields")
        indexed = next(item for item in index_roots if item["rootId"] == row["rootId"])
        indexed_mapping = indexed.get("rtlMapping")
        if indexed_mapping is not None and indexed_mapping != row["status"]:
            raise ValueError("atomic receipt RTL location map status disagrees with the design index")
        if row["status"] == "Unmapped":
            nullable = [field for field in row_fields if field not in ("rootId", "status", "reason")]
            if (not isinstance(row.get("reason"), str) or not 1 <= len(row["reason"]) <= 512 or
                    any(row.get(field) is not None for field in nullable)):
                raise ValueError("atomic receipt unmapped RTL location row is malformed")
        else:
            ints = ("sourceSpanStart", "sourceSpanLength", "sourceLine", "sourceColumn", "rtlLine", "rtlColumn")
            row_digests = ("symbolIdentitySha256", "sourceSha256", "sourceSpanSha256",
                           "canonicalHwirSha256", "rtlArtifactSha256")
            ids = ("hwirArtifactId", "rtlArtifactId")
            if (row.get("reason") is not None or
                    any(not isinstance(row.get(name), str) or not digest.fullmatch(row[name]) for name in row_digests) or
                    any(not isinstance(row.get(name), str) or not re.fullmatch(r"[a-z0-9][a-z0-9._-]{0,159}", row[name])
                        for name in ids) or
                    not isinstance(row.get("sourcePath"), str) or not row["sourcePath"] or
                    not isinstance(row.get("hwirOutputNodeId"), str) or not row["hwirOutputNodeId"] or
                    not isinstance(row.get("rtlModule"), str) or not row["rtlModule"] or
                    row.get("rtlSignal") != "result" or
                    any(not isinstance(row.get(name), int) or isinstance(row.get(name), bool) for name in ints) or
                    row["sourceSpanStart"] < 0 or not 1 <= row["sourceSpanLength"] <= 4 * 1024 * 1024 or
                    row["sourceLine"] < 1 or row["sourceColumn"] < 1 or row["rtlLine"] < 1 or row["rtlColumn"] < 1):
                raise ValueError("atomic receipt exact RTL location row is malformed")
    selected = next(row for row in map_roots if row["rootId"] == root_id)
    exact_rows = [row for row in map_roots if row["status"] == "ExactLocationCandidate"]
    if any(row["rootId"] != root_id for row in exact_rows):
        raise ValueError("bounded wrap-add checker cannot independently verify a nonselected root location")
    if selected["status"] != receipt.get("rtlMapping"):
        raise ValueError("atomic receipt does not bind the selected candidate root and status")
    if selected["status"] == "ExactLocationCandidate":
        indexed = next(item for item in index_roots if item["rootId"] == root_id)
        if (publication is None or artifacts is None or hwir_bytes is None or rtl_bytes is None or
                indexed.get("rtlMapping") != "ExactLocationCandidate" or
                indexed.get("rtlArtifactId") != selected["rtlArtifactId"] or
                indexed.get("rtlArtifactSha256") != selected["rtlArtifactSha256"] or
                indexed.get("designArtifactId") != selected["hwirArtifactId"] or
                indexed.get("canonicalHwirSha256") != selected["canonicalHwirSha256"] or
                selected["rtlArtifactSha256"] != sha(rtl_bytes) or
                selected["canonicalHwirSha256"] != sha(hwir_bytes)):
            raise ValueError("exact RTL location does not agree with the selected manifest-bound artifacts")
        _validate_exact_location(selected, indexed, receipt, publication, artifacts, hwir_bytes, rtl_bytes)
    elif receipt.get("rtlMapping") != "Unmapped" or exact_rows:
        raise ValueError("unmapped receipt cannot contain exact RTL location rows")
    # System.Text.Json's default encoder escapes HTML-sensitive characters and uses
    # uppercase hexadecimal for unicode escapes. Re-serialization also proves the
    # exact field order and compact canonical byte representation emitted by Core.
    canonical = json.dumps(location_map, ensure_ascii=True, separators=(",", ":"))
    canonical = canonical.replace("&", r"\u0026").replace("'", r"\u0027").replace("<", r"\u003C").replace(">", r"\u003E")
    canonical = re.sub(r"\\u([0-9a-fA-F]{4})", lambda match: r"\u" + match.group(1).upper(), canonical)
    if canonical.encode("utf-8") != data:
        raise ValueError("atomic receipt RTL location map is not canonical JSON")


def validate_atomic_receipt(publication: Path, artifacts: dict, root_id: str,
                            index: dict, index_sha: str, hwir_id: str, hwir_sha: str,
                            rtl_id: str, rtl_sha: str, hwir_bytes: bytes, rtl_bytes: bytes):
    receipt_id = "csharp-hls-atomic-receipt"
    if receipt_id not in artifacts:
        return None
    _, receipt_bytes, receipt_sha = pinned_artifact(publication, artifacts, receipt_id,
        "candidateRunProvenance", MAX_RECEIPT_BYTES)
    receipt = json.loads(receipt_bytes, object_pairs_hook=unique_object)
    fields = {"schema", "status", "verificationStatus", "requestSha256", "captureSha256",
              "producerImageSha256", "producerSourceSnapshotSha256", "snapshotSha256",
              "companionSha256", "sourceInventory", "capturedSources", "sourceClassification",
              "rootId", "canonicalHwirSha256", "hwir", "designIndex", "rtlStatus", "rtlMapping",
              "rtl", "rtlLocationMap"}
    receipt_schema = receipt.get("schema") if isinstance(receipt, dict) else None
    atomic_v5 = receipt_schema == "circuitweave.csharp-hls-atomic-receipt/v5"
    expected_fields = fields | ({"backendEmission"} if atomic_v5 else set())
    if not isinstance(receipt, dict) or set(receipt) != expected_fields:
        raise ValueError("atomic receipt v2-v5 fields are missing, unknown or malformed")
    digest = re.compile(r"[0-9a-f]{64}")
    receipt_mapping = receipt.get("rtlMapping")
    receipt_versions = ("circuitweave.csharp-hls-atomic-receipt/v2",
                        "circuitweave.csharp-hls-atomic-receipt/v3",
                        "circuitweave.csharp-hls-atomic-receipt/v4",
                        "circuitweave.csharp-hls-atomic-receipt/v5")
    if (receipt_schema not in receipt_versions or
            receipt.get("status") != "CandidateOnly" or receipt.get("verificationStatus") != "NotRun" or
            receipt.get("rootId") != root_id or receipt.get("rtlStatus") != "CandidateOnly" or
            receipt_mapping not in ("Unmapped", "ExactLocationCandidate") or
            (receipt_schema != "circuitweave.csharp-hls-atomic-receipt/v3" and receipt_mapping != "Unmapped")):
        raise ValueError("atomic receipt does not bind the selected candidate root and status")
    for name in ("requestSha256", "producerImageSha256", "producerSourceSnapshotSha256",
                 "snapshotSha256", "companionSha256", "canonicalHwirSha256"):
        if not isinstance(receipt.get(name), str) or not digest.fullmatch(receipt[name]):
            raise ValueError(f"atomic receipt digest is malformed: {name}")
    capture_sha = receipt.get("captureSha256")
    if capture_sha is not None and (not isinstance(capture_sha, str) or not digest.fullmatch(capture_sha)):
        raise ValueError("atomic receipt capture digest is malformed")

    def check_pin(name, expected_id=None, expected_sha=None):
        pin = receipt.get(name)
        if (not isinstance(pin, dict) or set(pin) != {"artifactId", "sha256"} or
                not isinstance(pin.get("artifactId"), str) or not isinstance(pin.get("sha256"), str) or
                not digest.fullmatch(pin["sha256"])):
            raise ValueError(f"atomic receipt artifact pin is malformed: {name}")
        if expected_id is not None and pin["artifactId"] != expected_id:
            raise ValueError(f"atomic receipt artifact identity disagrees: {name}")
        if expected_sha is not None and pin["sha256"] != expected_sha:
            raise ValueError(f"atomic receipt artifact SHA disagrees: {name}")
        row = artifacts.get(pin["artifactId"])
        if (not isinstance(row, dict) or not isinstance(row.get("sha256"), str) or
                row["sha256"].lower() != pin["sha256"]):
            raise ValueError(f"atomic receipt pin is not present in the publication manifest: {name}")
        path = artifact_path(publication, row.get("relativePath"))
        size = row.get("byteLength")
        if (not isinstance(size, int) or isinstance(size, bool) or size < 0 or
                size > MAX_RECEIPT_REFERENCED_BYTES or path.stat().st_size != size):
            raise ValueError(f"atomic receipt referenced artifact length is invalid: {name}")
        hasher = hashlib.sha256()
        with path.open("rb") as stream:
            remaining = size
            while remaining:
                chunk = stream.read(min(1024 * 1024, remaining))
                if not chunk:
                    raise ValueError(f"atomic receipt referenced artifact is truncated: {name}")
                hasher.update(chunk)
                remaining -= len(chunk)
            if stream.read(1):
                raise ValueError(f"atomic receipt referenced artifact changed while hashing: {name}")
        if hasher.hexdigest() != pin["sha256"]:
            raise ValueError(f"atomic receipt referenced artifact SHA mismatch: {name}")
        return pin

    check_pin("sourceInventory")
    check_pin("capturedSources")
    check_pin("sourceClassification")
    check_pin("hwir", expected_id=hwir_id, expected_sha=hwir_sha)
    check_pin("designIndex", expected_id="csharp-hls-design-index", expected_sha=index_sha)
    check_pin("rtl", expected_id=rtl_id, expected_sha=rtl_sha)
    location_map = check_pin("rtlLocationMap")
    backend_emission = None
    if atomic_v5:
        backend_pin = check_pin("backendEmission", expected_id="csharp-hls-backend-emission-evidence")
        _, backend_bytes, backend_sha = pinned_artifact(publication, artifacts, backend_pin["artifactId"],
            "candidateRunProvenance", MAX_RECEIPT_REFERENCED_BYTES)
        backend = json.loads(backend_bytes, object_pairs_hook=unique_object)
        if (not isinstance(backend, dict) or backend.get("schema") != "circuitweave.csharp-hls-backend-emission-evidence/v1" or
                backend.get("status") != "CandidateOnly" or backend.get("rootId") != root_id or
                backend.get("moduleName") != index_root_name(index, root_id) or
                not isinstance(backend.get("hwir"), dict) or
                backend["hwir"].get("artifactId") != hwir_id or backend["hwir"].get("sha256") != hwir_sha or
                not isinstance(backend.get("rtl"), dict) or
                backend["rtl"].get("artifactId") != rtl_id or backend["rtl"].get("sha256") != rtl_sha):
            raise ValueError("atomic receipt v5 backend-emission evidence does not bind the selected HWIR and RTL")
        backend_emission = {"artifactId": backend_pin["artifactId"], "sha256": backend_sha,
                            "moduleName": backend["moduleName"],
                            "loweringDigest": backend.get("loweringDigest")}
    _, location_map_bytes, _ = pinned_artifact(publication, artifacts, location_map["artifactId"],
        "candidateRunProvenance", MAX_LOCATION_MAP_BYTES)
    if receipt["canonicalHwirSha256"] != hwir_sha:
        raise ValueError("atomic receipt canonical HWIR SHA disagrees with the selected root")
    validate_location_map_bytes(location_map_bytes, receipt, index, root_id,
        publication, artifacts, hwir_bytes, rtl_bytes)
    return {"schema": receipt_schema, "receiptSha256": receipt_sha, "requestSha256": receipt["requestSha256"],
            "captureSha256": receipt["captureSha256"], "snapshotSha256": receipt["snapshotSha256"],
            "companionSha256": receipt["companionSha256"], "sourceInventory": receipt["sourceInventory"],
            "capturedSources": receipt["capturedSources"], "sourceClassification": receipt["sourceClassification"],
            "producerImageSha256": receipt["producerImageSha256"],
            "producerSourceSnapshotSha256": receipt["producerSourceSnapshotSha256"],
            "designIndex": receipt["designIndex"],
            "rtlLocationMapArtifactId": location_map["artifactId"],
            "rtlLocationMapSha256": location_map["sha256"],
            **({"backendEmission": backend_emission} if backend_emission else {})}


def index_root_name(index: dict, root_id: str):
    roots = [row for row in index.get("roots", []) if isinstance(row, dict) and row.get("rootId") == root_id]
    if len(roots) != 1 or not isinstance(roots[0].get("moduleName"), str):
        raise ValueError("atomic receipt v5 selected root has no unique module name")
    return roots[0]["moduleName"]


def get_add_width(hwir: dict, root_id: str):
    if (hwir.get("domain") != "CircuitWeave/HWIR/canonical/v1" or
            hwir.get("schemaVersion") != "hwir/v0.1" or hwir.get("topModule") is None or
            not isinstance(hwir.get("modules"), list) or len(hwir["modules"]) != 1):
        raise ValueError("HWIR is outside the single-module combinational add verifier profile")
    module = hwir["modules"][0]
    top = hwir["topModule"]
    if (not isinstance(top, str) or not re.fullmatch(r"[A-Za-z_][A-Za-z0-9_$]*", top) or
            module.get("id") != top or module.get("instances") not in ([], None)):
        raise ValueError("HWIR hierarchy is outside the single-module verifier profile")
    ports = module.get("ports")
    if not isinstance(ports, list) or len(ports) != 3:
        raise ValueError("HWIR must have exactly two inputs and one output")
    port_map = {port.get("name"): port for port in ports if isinstance(port, dict)}
    if set(port_map) != {"a", "b", "result"}:
        raise ValueError("HWIR add port names must be a, b and result")
    widths = set()
    for name, direction in (("a", "Input"), ("b", "Input"), ("result", "Output")):
        port = port_map[name]
        typ = port.get("type")
        if (port.get("direction") != direction or port.get("kind") != "Data" or not isinstance(typ, dict) or
                typ.get("width") not in (32, 64) or typ.get("signedness") != "Unsigned" or
                typ.get("fourState") is not False):
            raise ValueError("HWIR ports must use matching two-state unsigned 32-bit or 64-bit values")
        widths.add(typ["width"])
    if len(widths) != 1:
        raise ValueError("HWIR add port widths differ")
    width = widths.pop()
    contract = module.get("contract") or {}
    semantic_id = contract.get("semanticId")
    if (not isinstance(semantic_id, str) or not semantic_id or len(semantic_id) > 256 or
            contract.get("kind") != "Combinational" or
            contract.get("overflow") != "Wrap" or contract.get("faults") != "None" or
            contract.get("ports") != ports or
            (contract.get("timing") or {}).get("latencyCycles") != 0 or
            (contract.get("timing") or {}).get("initiationInterval") != 1 or
            contract.get("reset") is not None or contract.get("memory") is not None):
        raise ValueError("HWIR contract is not the selected total combinational wrap-add root")
    nodes = module.get("nodes")
    if not isinstance(nodes, list) or len(nodes) not in (2, 5):
        raise ValueError("HWIR is outside the direct-add and bounded conditional-add profiles")
    if any(not isinstance(node, dict) for node in nodes):
        raise ValueError("HWIR node inventory is malformed")
    node_by_id = {node.get("id"): node for node in nodes}
    if len(node_by_id) != len(nodes) or None in node_by_id:
        raise ValueError("HWIR node identities are malformed or duplicated")
    drivers = [node for node in nodes if node.get("kind") == "drive"]
    operations = [node for node in nodes if node.get("kind") == "op"]
    if len(drivers) != 1 or drivers[0].get("outputPort") != "result":
        raise ValueError("HWIR must contain one result output driver")
    add_type = {"width": width, "signedness": "Unsigned", "fourState": False}
    adds = [node for node in operations if node.get("opcode") == "add"]
    if (len(adds) != 1 or adds[0].get("operands") != ["a", "b"] or
            adds[0].get("resultType") != add_type or adds[0].get("overflow") != "Wrap" or
            adds[0].get("faults") != "None"):
        raise ValueError("HWIR must contain one exact unsigned wrap-add from a,b")
    if len(nodes) == 2:
        if len(operations) != 1 or drivers[0].get("value") != adds[0].get("id"):
            raise ValueError("direct-add HWIR must drive the output from its add result")
        semantics = "direct-add"
    else:
        by_opcode = {node.get("opcode"): node for node in operations}
        predicate_type = {"width": 1, "signedness": "Unsigned", "fourState": False}
        if (len(operations) != 4 or set(by_opcode) != {"lt_unsigned", "not", "add", "mux"} or
                by_opcode["lt_unsigned"].get("operands") != ["b", "a"] or
                by_opcode["lt_unsigned"].get("resultType") != predicate_type or
                by_opcode["not"].get("operands") != [by_opcode["lt_unsigned"].get("id")] or
                by_opcode["not"].get("resultType") != predicate_type or
                by_opcode["mux"].get("operands") != [by_opcode["not"].get("id"), adds[0].get("id"), "a"] or
                by_opcode["mux"].get("resultType") != add_type or
                drivers[0].get("value") != by_opcode["mux"].get("id")):
            raise ValueError("conditional HWIR must be exactly (a <= b) ? wrap_add(a,b) : a")
        semantics = "add-when-a-le-b-else-a"
    if any(node.get("overflow") != "Wrap" or node.get("faults") != "None" for node in operations):
        raise ValueError("HWIR operations must explicitly use wrap overflow and no faults")
    if not isinstance(hwir.get("toolchain"), dict):
        raise ValueError("HWIR toolchain identity is missing")
    return width, top, semantics, semantic_id


def get_low_profile(hwir: dict):
    """Accept only the canonical i32 AND-0xff, trunc8, bitcast-u8 output cone."""
    if (hwir.get("domain") != "CircuitWeave/HWIR/canonical/v1" or
            hwir.get("schemaVersion") != "hwir/v0.1" or hwir.get("topModule") is None or
            not isinstance(hwir.get("modules"), list) or len(hwir["modules"]) != 1):
        raise ValueError("HWIR is outside the single-module GetLow verifier profile")
    module = hwir["modules"][0]
    top = hwir["topModule"]
    if (not isinstance(top, str) or not re.fullmatch(r"[A-Za-z_][A-Za-z0-9_$]*", top) or
            module.get("id") != top or module.get("name") != top or module.get("instances") not in ([], None)):
        raise ValueError("GetLow HWIR hierarchy is outside the single-module profile")
    ports = module.get("ports")
    if not isinstance(ports, list) or len(ports) != 2 or any(not isinstance(port, dict) for port in ports):
        raise ValueError("GetLow HWIR must have exactly one input and one output")
    port_map = {port.get("name"): port for port in ports}
    if len(port_map) != 2 or set(port_map) != {"value", "result"}:
        raise ValueError("GetLow HWIR ports must uniquely name value and result")
    expected_types = {"value": ("Input", 32, "Signed"), "result": ("Output", 8, "Unsigned")}
    for name, (direction, width, signedness) in expected_types.items():
        port = port_map[name]
        if (port.get("direction") != direction or port.get("kind") != "Data" or
                port.get("type") != {"width": width, "signedness": signedness, "fourState": False}):
            raise ValueError("GetLow HWIR source ports must be signed i32 value and unsigned u8 result")
    contract = module.get("contract") or {}
    if (not isinstance(contract.get("semanticId"), str) or not contract["semanticId"] or
            contract.get("kind") != "Combinational" or contract.get("overflow") != "Wrap" or
            contract.get("faults") != "None" or contract.get("ports") != ports or
            (contract.get("timing") or {}).get("latencyCycles") != 0 or
            (contract.get("timing") or {}).get("initiationInterval") != 1 or
            contract.get("reset") is not None or contract.get("memory") is not None):
        raise ValueError("GetLow HWIR contract is not the selected total combinational profile")
    nodes = module.get("nodes")
    if not isinstance(nodes, list) or len(nodes) != 5 or any(not isinstance(node, dict) for node in nodes):
        raise ValueError("GetLow HWIR must contain exactly constant, AND, trunc, bitcast and output drive nodes")
    node_by_id = {node.get("id"): node for node in nodes}
    if len(node_by_id) != len(nodes) or None in node_by_id or any(
            not isinstance(node_id, str) or not re.fullmatch(r"[A-Za-z_][A-Za-z0-9_$]*", node_id)
            for node_id in node_by_id):
        raise ValueError("GetLow HWIR node identities are malformed or duplicated")
    constants = [node for node in nodes if node.get("kind") == "const"]
    operations = [node for node in nodes if node.get("kind") == "op"]
    drives = [node for node in nodes if node.get("kind") == "drive"]
    if len(constants) != 1 or len(operations) != 3 or len(drives) != 1:
        raise ValueError("GetLow HWIR node kinds do not form the exact accepted cone")
    const = constants[0]
    if (const.get("type") != {"width": 32, "signedness": "Signed", "fourState": False} or
            const.get("bitPattern") != "00000000000000000000000011111111"):
        raise ValueError("GetLow HWIR mask constant must be signed Int32 0x000000ff")
    by_opcode = {node.get("opcode"): node for node in operations}
    if len(by_opcode) != 3 or set(by_opcode) != {"and", "trunc", "bitcast"}:
        raise ValueError("GetLow HWIR operations must be exactly and, trunc and bitcast")
    and_node, trunc_node, bitcast_node = (by_opcode[name] for name in ("and", "trunc", "bitcast"))
    op_defaults = {"overflow": "Wrap", "faults": "None"}
    if (and_node.get("operands") != ["value", const.get("id")] or
            and_node.get("resultType") != {"width": 32, "signedness": "Signed", "fourState": False} or
            trunc_node.get("operands") != [and_node.get("id")] or
            trunc_node.get("resultType") != {"width": 8, "signedness": "Signed", "fourState": False} or
            bitcast_node.get("operands") != [trunc_node.get("id")] or
            bitcast_node.get("resultType") != {"width": 8, "signedness": "Unsigned", "fourState": False} or
            any(node.get(key) != value for node in operations for key, value in op_defaults.items())):
        raise ValueError("GetLow HWIR operation operands, types, overflow or faults differ from the accepted cone")
    driver = drives[0]
    if driver.get("outputPort") != "result" or driver.get("value") != bitcast_node.get("id"):
        raise ValueError("GetLow HWIR result must be driven uniquely from the unsigned bitcast")
    if not isinstance(hwir.get("toolchain"), dict):
        raise ValueError("GetLow HWIR toolchain identity is missing")
    ref_module = "hwir_lineage_reference"
    reference = "\n".join((
        f"module {ref_module}(input signed [31:0] value, output [7:0] result);",
        f"  wire signed [31:0] {const['id']} = 32'h{int(const['bitPattern'], 2):08x};",
        f"  wire signed [31:0] {and_node['id']} = value & {const['id']};",
        f"  wire signed [7:0] {trunc_node['id']} = {and_node['id']}[7:0];",
        f"  wire [7:0] {bitcast_node['id']} = {trunc_node['id']};",
        f"  assign result = {bitcast_node['id']};",
        "endmodule", ""))
    return {"width": 32, "top": top, "semanticId": contract["semanticId"],
            "inputPort": port_map["value"], "outputPort": port_map["result"],
            "driver": driver, "outputValueNodeId": bitcast_node["id"],
            "referenceModule": ref_module, "referenceSystemVerilog": reference}


def get_low_u16_profile(hwir: dict):
    """Accept only the canonical UInt16 zero-extend/low-byte extraction cone."""
    if (hwir.get("domain") != "CircuitWeave/HWIR/canonical/v1" or
            hwir.get("schemaVersion") != "hwir/v0.1" or hwir.get("topModule") is None or
            not isinstance(hwir.get("modules"), list) or len(hwir["modules"]) != 1):
        raise ValueError("HWIR is outside the single-module GetLow UInt16 verifier profile")
    module = hwir["modules"][0]
    top = hwir["topModule"]
    if (not isinstance(top, str) or not re.fullmatch(r"[A-Za-z_][A-Za-z0-9_$]*", top) or
            module.get("id") != top or module.get("name") != top or module.get("instances") not in ([], None)):
        raise ValueError("GetLow UInt16 HWIR hierarchy is outside the single-module profile")
    ports = module.get("ports")
    if not isinstance(ports, list) or len(ports) != 2 or any(not isinstance(port, dict) for port in ports):
        raise ValueError("GetLow UInt16 HWIR must have exactly one input and one output")
    port_map = {port.get("name"): port for port in ports}
    if len(port_map) != 2 or set(port_map) != {"value", "result"}:
        raise ValueError("GetLow UInt16 HWIR ports must uniquely name value and result")
    expected_types = {"value": ("Input", 16, "Unsigned"), "result": ("Output", 8, "Unsigned")}
    for name, (direction, width, signedness) in expected_types.items():
        port = port_map[name]
        if (port.get("direction") != direction or port.get("kind") != "Data" or
                port.get("type") != {"width": width, "signedness": signedness, "fourState": False}):
            raise ValueError("GetLow UInt16 HWIR ports must be unsigned u16 value and unsigned u8 result")
    contract = module.get("contract") or {}
    if (not isinstance(contract.get("semanticId"), str) or not contract["semanticId"] or
            contract.get("kind") != "Combinational" or contract.get("overflow") != "Wrap" or
            contract.get("faults") != "None" or contract.get("ports") != ports or
            (contract.get("timing") or {}).get("latencyCycles") != 0 or
            (contract.get("timing") or {}).get("initiationInterval") != 1 or
            contract.get("reset") is not None or contract.get("memory") is not None):
        raise ValueError("GetLow UInt16 HWIR contract is not the selected total combinational profile")
    nodes = module.get("nodes")
    if not isinstance(nodes, list) or len(nodes) != 7 or any(not isinstance(node, dict) for node in nodes):
        raise ValueError("GetLow UInt16 HWIR must contain the exact zero-extend, mask, truncate and output cone")
    node_by_id = {node.get("id"): node for node in nodes}
    if len(node_by_id) != len(nodes) or None in node_by_id or any(
            not isinstance(node_id, str) or not re.fullmatch(r"[A-Za-z_][A-Za-z0-9_$]*", node_id)
            for node_id in node_by_id):
        raise ValueError("GetLow UInt16 HWIR node identities are malformed or duplicated")
    constants = [node for node in nodes if node.get("kind") == "const"]
    operations = [node for node in nodes if node.get("kind") == "op"]
    drives = [node for node in nodes if node.get("kind") == "drive"]
    if len(constants) != 1 or len(operations) != 5 or len(drives) != 1:
        raise ValueError("GetLow UInt16 HWIR node kinds do not form the exact accepted cone")
    const = constants[0]
    if (const.get("type") != {"width": 32, "signedness": "Signed", "fourState": False} or
            const.get("bitPattern") != "00000000000000000000000011111111"):
        raise ValueError("GetLow UInt16 HWIR mask constant must be signed Int32 0x000000ff")
    by_opcode = {node.get("opcode"): node for node in operations}
    required_opcodes = {"zext", "bitcast", "and", "trunc"}
    if len(by_opcode) != 4 or not required_opcodes.issubset(by_opcode) or len(
            [node for node in operations if node.get("opcode") == "bitcast"]) != 2:
        raise ValueError("GetLow UInt16 HWIR operations do not form the accepted cast/mask/truncate cone")
    zext_node = by_opcode["zext"]
    signed_input_node = next(node for node in operations if node.get("opcode") == "bitcast" and
                             node.get("operands") == [zext_node.get("id")])
    output_bitcast_node = next(node for node in operations if node.get("opcode") == "bitcast" and
                               node.get("operands") != [zext_node.get("id")])
    and_node, trunc_node = by_opcode["and"], by_opcode["trunc"]
    op_defaults = {"overflow": "Wrap", "faults": "None"}
    if (zext_node.get("operands") != ["value"] or
            zext_node.get("resultType") != {"width": 32, "signedness": "Unsigned", "fourState": False} or
            signed_input_node.get("resultType") != {"width": 32, "signedness": "Signed", "fourState": False} or
            and_node.get("operands") != [signed_input_node.get("id"), const.get("id")] or
            and_node.get("resultType") != {"width": 32, "signedness": "Signed", "fourState": False} or
            trunc_node.get("operands") != [and_node.get("id")] or
            trunc_node.get("resultType") != {"width": 8, "signedness": "Signed", "fourState": False} or
            output_bitcast_node.get("operands") != [trunc_node.get("id")] or
            output_bitcast_node.get("resultType") != {"width": 8, "signedness": "Unsigned", "fourState": False} or
            any(node.get(key) != value for node in operations for key, value in op_defaults.items())):
        raise ValueError("GetLow UInt16 HWIR operands, types, overflow or faults differ from the accepted cone")
    driver = drives[0]
    if driver.get("outputPort") != "result" or driver.get("value") != output_bitcast_node.get("id"):
        raise ValueError("GetLow UInt16 HWIR result must be driven uniquely from the unsigned bitcast")
    if not isinstance(hwir.get("toolchain"), dict):
        raise ValueError("GetLow UInt16 HWIR toolchain identity is missing")
    ref_module = "hwir_lineage_reference"
    reference = "\n".join((
        f"module {ref_module}(input [15:0] value, output [7:0] result);",
        f"  wire [31:0] {zext_node['id']} = {{16'b0, value}};",
        f"  wire signed [31:0] {signed_input_node['id']} = {zext_node['id']};",
        f"  wire signed [31:0] {const['id']} = 32'h{int(const['bitPattern'], 2):08x};",
        f"  wire signed [31:0] {and_node['id']} = {signed_input_node['id']} & {const['id']};",
        f"  wire signed [7:0] {trunc_node['id']} = {and_node['id']}[7:0];",
        f"  wire [7:0] {output_bitcast_node['id']} = {trunc_node['id']};",
        f"  assign result = {output_bitcast_node['id']};",
        "endmodule", ""))
    return {"width": 16, "top": top, "semanticId": contract["semanticId"],
            "inputPort": port_map["value"], "outputPort": port_map["result"],
            "driver": driver, "outputValueNodeId": output_bitcast_node["id"],
            "zextNode": zext_node, "signedInputNode": signed_input_node,
            "maskNode": const, "andNode": and_node, "truncNode": trunc_node,
            "outputBitcastNode": output_bitcast_node,
            "referenceModule": ref_module, "referenceSystemVerilog": reference}


def validate_get_low_source(publication: Path, artifacts: dict, receipt: dict, index: dict,
                            root: dict, profile: dict):
    sources = _source_texts(publication, artifacts, receipt)
    source_path = root.get("sourcePath")
    source_bytes = sources.get(source_path)
    if (not isinstance(source_path, str) or source_bytes is None or
            sha(source_bytes) != root.get("sourceSha256")):
        raise ValueError("GetLow selected source is not uniquely bound by captured source inventory")
    try:
        source_text = source_bytes.decode("utf-8-sig", errors="strict")
    except UnicodeDecodeError as error:
        raise ValueError("GetLow captured source is not UTF-8") from error
    start, length = root.get("declarationStart"), root.get("declarationLength")
    if (not isinstance(start, int) or isinstance(start, bool) or not isinstance(length, int) or
            isinstance(length, bool) or start < 0 or length < 1):
        raise ValueError("GetLow selected declaration span is malformed")
    declaration = _utf16_slice(source_text, start, length)
    declaration_sha = sha(declaration.encode("utf-8"))
    pattern = re.compile(
        r"\s*public\s+static\s+byte\s+(?P<method>[A-Za-z_][A-Za-z0-9_]*)\s*\(\s*"
        r"(?:this\s+)?int\s+(?P<parameter>[A-Za-z_][A-Za-z0-9_]*)\s*\)\s*"
        r"(?:=>\s*|\{\s*return\s+)\(byte\)\s*\(\s*(?P<expressionParameter>[A-Za-z_][A-Za-z0-9_]*)\s*"
        r"&\s*0[xX]0*[fF][fF]\s*\)\s*;?\s*\}?", re.DOTALL)
    method = pattern.fullmatch(declaration)
    if method is None or method.group("parameter") != method.group("expressionParameter"):
        raise ValueError("captured declaration is outside the exact byte-return low-mask source profile")
    rows = root.get("sourceHwirMappings")
    if not isinstance(rows, list) or root.get("sourceHwirMappingStatus") != "Partial" or root.get("sourceHwirMappingsOmitted") != 0:
        raise ValueError("GetLow requires a complete selected-root Source-to-HWIR mapping set")
    symbols = {row.get("sourceSymbol") for row in rows if isinstance(row, dict) and
               row.get("hwirElementKind") == "module" and row.get("hwirElementId") == profile["top"] and
               row.get("sourcePath") == source_path and row.get("sourceSpanStart") == start and
               row.get("sourceSpanLength") == length}
    if len(symbols) != 1 or not isinstance(root.get("symbolIdentitySha256"), str):
        raise ValueError("GetLow declaration does not map to exactly one selected source symbol")
    module_rows = [row for row in rows if isinstance(row, dict) and
                   row.get("hwirElementKind") == "module" and row.get("hwirElementId") == profile["top"] and
                   row.get("sourcePath") == source_path and row.get("sourceSpanStart") == start and
                   row.get("sourceSpanLength") == length]
    if (len(module_rows) != 1 or module_rows[0].get("sourceSha256") != root.get("sourceSha256") or
            module_rows[0].get("sourceSpanSha256") != declaration_sha or
            module_rows[0].get("sourceIdentitySha256") != root.get("symbolIdentitySha256") or
            module_rows[0].get("canonicalHwirSha256") != root.get("canonicalHwirSha256")):
        raise ValueError("GetLow source declaration mapping is stale or disagrees with source/HWIR pins")
    driver_id = profile["top"] + ":" + profile["driver"]["id"]
    drive_rows = [row for row in rows if isinstance(row, dict) and
                  row.get("hwirElementKind") == "node" and row.get("hwirElementId") == driver_id and
                  row.get("sourcePath") == source_path and row.get("sourceSpanStart") == start and
                  row.get("sourceSpanLength") == length]
    if (len(drive_rows) != 1 or drive_rows[0].get("sourceSha256") != root.get("sourceSha256") or
            drive_rows[0].get("sourceSpanSha256") != declaration_sha or
            drive_rows[0].get("sourceIdentitySha256") != root.get("symbolIdentitySha256") or
            drive_rows[0].get("canonicalHwirSha256") != root.get("canonicalHwirSha256")):
        raise ValueError("GetLow output driver mapping is stale or disagrees with source/HWIR pins")
    source_line, source_column = _source_position(source_text, start)
    if (module_rows[0].get("sourceLine"), module_rows[0].get("sourceColumn")) != (source_line, source_column):
        raise ValueError("GetLow mapped source position disagrees with captured declaration bytes")
    hwir_modules = [item for item in json.loads(pinned_artifact(publication, artifacts,
        root["designArtifactId"], "hardwareIr", MAX_HWIR_BYTES)[1], object_pairs_hook=unique_object).get("modules", [])
        if isinstance(item, dict) and item.get("id") == profile["top"]]
    if len(hwir_modules) != 1:
        raise ValueError("GetLow selected source does not identify one HWIR module")
    module_origin = hwir_modules[0].get("origin")
    driver_origins = [node.get("origin") for node in hwir_modules[0].get("nodes", [])
                      if isinstance(node, dict) and node.get("id") == profile["driver"]["id"]]
    expected_origin = {"path": source_path, "spanStart": start, "spanLength": length,
                       "identityDigest": root["symbolIdentitySha256"], "line": source_line,
                       "column": source_column}
    if len(driver_origins) != 1 or any(not isinstance(origin, dict) or
            any(origin.get(key) != value for key, value in expected_origin.items())
            for origin in (module_origin, driver_origins[0])):
        raise ValueError("GetLow HWIR module/driver origins disagree with captured source mapping")
    symbol = next(iter(symbols))
    if not isinstance(symbol, str) or symbol.rsplit(".", 1)[-1] != method.group("method"):
        raise ValueError("GetLow source method name disagrees with selected source symbol identity")
    parameter = method.group("parameter")
    if parameter != "value":
        raise ValueError("GetLow source parameter does not bind uniquely to the selected value port")
    return {"artifactId": receipt["capturedSources"]["artifactId"],
            "artifactSha256": artifacts[receipt["capturedSources"]["artifactId"]]["sha256"].lower(),
            "path": source_path, "sha256": root["sourceSha256"], "declarationStart": start,
            "declarationLength": length, "declarationSha256": declaration_sha,
            "symbolIdentitySha256": root["symbolIdentitySha256"], "symbol": symbol,
            "parameter": parameter, "returnType": "System.Byte", "expression": "(byte)(value & 0xff)"}


def validate_get_low_u16_source(publication: Path, artifacts: dict, receipt: dict, root: dict, profile: dict):
    sources = _source_texts(publication, artifacts, receipt)
    source_path = root.get("sourcePath")
    source_bytes = sources.get(source_path)
    if (not isinstance(source_path, str) or source_bytes is None or
            sha(source_bytes) != root.get("sourceSha256")):
        raise ValueError("GetLow UInt16 selected source is not uniquely bound by captured source inventory")
    try:
        source_text = source_bytes.decode("utf-8-sig", errors="strict")
    except UnicodeDecodeError as error:
        raise ValueError("GetLow UInt16 captured source is not UTF-8") from error
    start, length = root.get("declarationStart"), root.get("declarationLength")
    if (not isinstance(start, int) or isinstance(start, bool) or not isinstance(length, int) or
            isinstance(length, bool) or start < 0 or length < 1):
        raise ValueError("GetLow UInt16 selected declaration span is malformed")
    declaration = _utf16_slice(source_text, start, length)
    declaration_sha = sha(declaration.encode("utf-8"))
    pattern = re.compile(
        r"\s*public\s+static\s+byte\s+(?P<method>GetLow)\s*\(\s*"
        r"(?:this\s+)?ushort\s+(?P<parameter>[A-Za-z_][A-Za-z0-9_]*)\s*\)\s*"
        r"\{\s*return\s*\(byte\)\s*\(\s*(?P<expressionParameter>[A-Za-z_][A-Za-z0-9_]*)\s*"
        r"&\s*0[xX]0*[fF][fF]\s*\)\s*;\s*\}", re.DOTALL)
    method = pattern.fullmatch(declaration)
    if method is None or method.group("parameter") != method.group("expressionParameter"):
        raise ValueError("captured declaration is outside the exact byte-return UInt16 low-mask source profile")
    rows = root.get("sourceHwirMappings")
    if not isinstance(rows, list) or root.get("sourceHwirMappingStatus") != "Partial" or root.get("sourceHwirMappingsOmitted") != 0:
        raise ValueError("GetLow UInt16 requires the complete bounded selected-root Source-to-HWIR mapping set")
    module_rows = [row for row in rows if isinstance(row, dict) and
                   row.get("hwirElementKind") == "module" and row.get("hwirElementId") == profile["top"] and
                   row.get("sourcePath") == source_path and row.get("sourceSpanStart") == start and
                   row.get("sourceSpanLength") == length]
    driver_id = profile["top"] + ":" + profile["driver"]["id"]
    driver_rows = [row for row in rows if isinstance(row, dict) and
                   row.get("hwirElementKind") == "node" and row.get("hwirElementId") == driver_id and
                   row.get("sourcePath") == source_path and row.get("sourceSpanStart") == start and
                   row.get("sourceSpanLength") == length]
    if len(module_rows) != 1 or len(driver_rows) != 1 or not isinstance(root.get("symbolIdentitySha256"), str):
        raise ValueError("GetLow UInt16 declaration and output driver do not map uniquely to the selected source span")
    for row in (module_rows[0], driver_rows[0]):
        if (row.get("sourceSha256") != root.get("sourceSha256") or
                row.get("sourceSpanSha256") != declaration_sha or
                row.get("sourceIdentitySha256") != root.get("symbolIdentitySha256") or
                row.get("canonicalHwirSha256") != root.get("canonicalHwirSha256")):
            raise ValueError("GetLow UInt16 source mapping is stale or disagrees with source/HWIR pins")
    source_line, source_column = _source_position(source_text, start)
    if (module_rows[0].get("sourceLine"), module_rows[0].get("sourceColumn")) != (source_line, source_column):
        raise ValueError("GetLow UInt16 mapped source position disagrees with captured declaration bytes")
    hwir = json.loads(pinned_artifact(publication, artifacts, root["designArtifactId"],
                                      "hardwareIr", MAX_HWIR_BYTES)[1], object_pairs_hook=unique_object)
    modules = [item for item in hwir.get("modules", []) if isinstance(item, dict) and item.get("id") == profile["top"]]
    if len(modules) != 1:
        raise ValueError("GetLow UInt16 selected source does not identify one HWIR module")
    module_origin = modules[0].get("origin")
    driver_origins = [node.get("origin") for node in modules[0].get("nodes", [])
                      if isinstance(node, dict) and node.get("id") == profile["driver"]["id"]]
    expected_origin = {"path": source_path, "spanStart": start, "spanLength": length,
                       "identityDigest": root["symbolIdentitySha256"], "line": source_line,
                       "column": source_column}
    if len(driver_origins) != 1 or any(not isinstance(origin, dict) or
            any(origin.get(key) != value for key, value in expected_origin.items())
            for origin in (module_origin, driver_origins[0])):
        raise ValueError("GetLow UInt16 HWIR module/driver origins disagree with captured source mapping")
    symbols = {row.get("sourceSymbol") for row in module_rows}
    if (len(symbols) != 1 or next(iter(symbols)).rsplit(".", 1)[-1] != method.group("method") or
            method.group("parameter") != "value"):
        raise ValueError("GetLow UInt16 symbol or parameter does not bind uniquely to the selected root")
    return {"artifactId": receipt["capturedSources"]["artifactId"],
            "artifactSha256": artifacts[receipt["capturedSources"]["artifactId"]]["sha256"].lower(),
            "path": source_path, "sha256": root["sourceSha256"], "declarationStart": start,
            "declarationLength": length, "declarationSha256": declaration_sha,
            "symbolIdentitySha256": root["symbolIdentitySha256"], "symbol": next(iter(symbols)),
            "parameter": "value", "parameterType": "System.UInt16", "returnType": "System.Byte",
            "expression": "(byte)(value & 0xff)"}


def get_low_u16_rtl_binding(rtl_bytes: bytes, top: str, source_parameter: str):
    try:
        rtl_text = rtl_bytes.decode("utf-8", errors="strict")
    except UnicodeDecodeError as error:
        raise ValueError("GetLow UInt16 RTL artifact is not UTF-8") from error
    lines = rtl_text.splitlines()
    headers = [(number, match) for number, line in enumerate(lines, 1)
               if (match := re.match(r"\s*module\s+([A-Za-z_][A-Za-z0-9_$]*)\s*\(", line))]
    if len(headers) != 1 or headers[0][1].group(1) != top:
        raise ValueError("GetLow UInt16 RTL must declare one uniquely selected module")
    header_line = headers[0][0]
    end_candidates = [number for number in range(header_line + 1, len(lines) + 1)
                      if re.match(r"\s*endmodule\b", lines[number - 1])]
    if len(end_candidates) != 1:
        raise ValueError("GetLow UInt16 RTL module boundary is missing or ambiguous")
    body = [(number, lines[number - 1].split("//", 1)[0])
            for number in range(header_line + 1, end_candidates[0] + 1)]
    port_pattern = re.compile(r"\s*(input|output)\s+(signed\s+)?\[(\d+):(\d+)\]\s+"
                              r"([A-Za-z_][A-Za-z0-9_$]*)\s*,?\s*")
    ports, statements = [], []
    for number, text in body:
        if not text.strip() or text.strip() in (");", "endmodule"):
            continue
        port = port_pattern.fullmatch(text)
        if port:
            high, low = int(port.group(3)), int(port.group(4))
            if high < low:
                raise ValueError("GetLow UInt16 RTL port range is reversed")
            ports.append({"direction": port.group(1), "signedness": "signed" if port.group(2) else "unsigned",
                          "width": high - low + 1, "name": port.group(5), "line": number,
                          "column": text.index(port.group(5)) + 1})
        else:
            statements.append(text.strip())
    if len(ports) != 2 or {(p["direction"], p["name"], p["width"], p["signedness"]) for p in ports} != {
            ("input", source_parameter, 16, "unsigned"), ("output", "result", 8, "unsigned")}:
        raise ValueError("GetLow UInt16 RTL ports must bind an unsigned u16 value input and unsigned u8 result")
    if len(statements) != 1 or not re.fullmatch(r"assign\s+result\s*=\s*value\s*\[\s*7\s*:\s*0\s*\]\s*;", statements[0]):
        raise ValueError("GetLow UInt16 RTL must implement the selected result = value[7:0] wiring")
    value_port = next(port for port in ports if port["name"] == source_parameter)
    result_port = next(port for port in ports if port["name"] == "result")
    return {"module": top, "inputs": [{"sourceName": source_parameter, "port": source_parameter,
                                          "width": 16, "signedness": value_port["signedness"],
                                          "line": value_port["line"], "column": value_port["column"]}],
            "output": {"sourceName": "return", "port": "result", "width": 8,
                       "signedness": result_port["signedness"], "line": result_port["line"],
                       "column": result_port["column"]}}


def derive_exact_location(index: dict, root: dict, hwir: dict, hwir_sha: str,
                          rtl_id: str, rtl_sha: str, rtl_bytes: bytes):
    mappings = root.get("sourceHwirMappings")
    if not isinstance(mappings, list):
        raise ValueError("selected root Source-to-HWIR mappings are missing")
    start, length = root.get("declarationStart"), root.get("declarationLength")
    source_path = root.get("sourcePath")
    module_rows = [item for item in mappings if isinstance(item, dict) and
                   item.get("hwirElementKind") == "module" and item.get("hwirElementId") == root.get("moduleName") and
                   item.get("sourcePath") == source_path and item.get("sourceSpanStart") == start and
                   item.get("sourceSpanLength") == length]
    if len(module_rows) != 1:
        raise ValueError("selected source declaration does not map to exactly one HWIR module")
    modules = [module for module in hwir.get("modules", []) if isinstance(module, dict) and
               module.get("id") == root.get("moduleName")]
    if len(modules) != 1:
        raise ValueError("selected HWIR module is missing or ambiguous")
    drivers = [node for node in modules[0].get("nodes", []) if isinstance(node, dict) and
               node.get("kind") == "drive" and node.get("outputPort") == "result"]
    if len(drivers) != 1:
        raise ValueError("selected HWIR output driver is missing or ambiguous")
    driver = drivers[0]
    driver_id = modules[0]["id"] + ":" + driver["id"]
    drive_rows = [item for item in mappings if isinstance(item, dict) and
                  item.get("hwirElementKind") == "node" and item.get("hwirElementId") == driver_id and
                  item.get("sourcePath") == source_path and item.get("sourceSpanStart") == start and
                  item.get("sourceSpanLength") == length]
    if len(drive_rows) != 1:
        raise ValueError("selected HWIR output driver does not map to exactly one source declaration")
    try:
        rtl_text = rtl_bytes.decode("utf-8", errors="strict")
    except UnicodeDecodeError as error:
        raise ValueError("GetLow RTL artifact is not UTF-8") from error
    lines = rtl_text.splitlines()
    rtl_module = root.get("moduleName")
    headers = [(number, match) for number, line in enumerate(lines, 1)
               if (match := re.match(r"\s*module\s+([A-Za-z_][A-Za-z0-9_$]*)\s*\(", line))]
    headers = [(number, match) for number, match in headers if match.group(1) == rtl_module]
    if len(headers) != 1:
        raise ValueError("GetLow RTL module is missing or ambiguous")
    header_line = headers[0][0]
    end_candidates = [number for number in range(header_line + 1, len(lines) + 1)
                      if re.match(r"\s*endmodule\b", lines[number - 1])]
    if len(end_candidates) != 1:
        raise ValueError("GetLow RTL module boundary is missing or ambiguous")
    output_locations = []
    for number in range(header_line + 1, end_candidates[0]):
        clean = lines[number - 1].split("//", 1)[0]
        match = re.fullmatch(r"\s*output\s+(?:signed\s+)?\[7:0\]\s+result\s*,?\s*", clean)
        if match:
            output_locations.append((number, clean.index("result") + 1))
    if len(output_locations) != 1:
        raise ValueError("GetLow RTL result output port is missing or ambiguous")
    source_line, source_column = module_rows[0].get("sourceLine"), module_rows[0].get("sourceColumn")
    return {"rootId": root["rootId"], "status": "ExactLocationCandidate", "reason": None,
            "symbolIdentitySha256": root["symbolIdentitySha256"], "sourcePath": source_path,
            "sourceSha256": root["sourceSha256"], "sourceSpanStart": start, "sourceSpanLength": length,
            "sourceSpanSha256": module_rows[0]["sourceSpanSha256"],
            "sourceLine": source_line, "sourceColumn": source_column,
            "hwirArtifactId": root["designArtifactId"], "canonicalHwirSha256": hwir_sha,
            "hwirOutputNodeId": driver_id, "rtlArtifactId": rtl_id, "rtlArtifactSha256": rtl_sha,
            "rtlModule": rtl_module, "rtlSignal": "result",
            "rtlLine": output_locations[0][0], "rtlColumn": output_locations[0][1]}


def get_low_rtl_binding(rtl_bytes: bytes, top: str, source_parameter: str):
    try:
        rtl_text = rtl_bytes.decode("utf-8", errors="strict")
    except UnicodeDecodeError as error:
        raise ValueError("GetLow RTL artifact is not UTF-8") from error
    lines = rtl_text.splitlines()
    headers = [(number, match) for number, line in enumerate(lines, 1)
               if (match := re.match(r"\s*module\s+([A-Za-z_][A-Za-z0-9_$]*)\s*\(", line))]
    if len(headers) != 1 or headers[0][1].group(1) != top:
        raise ValueError("GetLow RTL must declare one uniquely selected module")
    header_line = headers[0][0]
    end_candidates = [number for number in range(header_line + 1, len(lines) + 1)
                      if re.match(r"\s*endmodule\b", lines[number - 1])]
    if len(end_candidates) != 1:
        raise ValueError("GetLow RTL module boundary is missing or ambiguous")
    body = [(number, lines[number - 1].split("//", 1)[0])
            for number in range(header_line + 1, end_candidates[0])]
    port_pattern = re.compile(r"\s*(input|output)\s+(signed\s+)?\[(\d+):(\d+)\]\s+"
                              r"([A-Za-z_][A-Za-z0-9_$]*)\s*,?\s*")
    ports = []
    statements = []
    for number, text in body:
        if not text.strip() or text.strip() == ");":
            continue
        port = port_pattern.fullmatch(text)
        if port:
            high, low = int(port.group(3)), int(port.group(4))
            if high < low:
                raise ValueError("GetLow RTL port range is reversed")
            ports.append({"direction": port.group(1), "signedness": "signed" if port.group(2) else "unsigned",
                          "width": high - low + 1, "name": port.group(5), "line": number,
                          "column": text.index(port.group(5)) + 1})
        else:
            statements.append(text.strip())
    if len(ports) != 2 or {(p["direction"], p["name"], p["width"]) for p in ports} != {
            ("input", source_parameter, 32), ("output", "result", 8)}:
        raise ValueError("GetLow RTL ports must uniquely bind input i32 and output u8 endpoints")
    if len(statements) != 1 or not re.fullmatch(r"assign\s+result\s*=\s*value\s*\[\s*7\s*:\s*0\s*\]\s*;", statements[0]):
        raise ValueError("GetLow RTL must implement the uniquely selected result = value[7:0] wiring")
    value_port = next(p for p in ports if p["name"] == source_parameter)
    result_port = next(p for p in ports if p["name"] == "result")
    return {"module": top, "inputs": [{"sourceName": source_parameter, "port": source_parameter,
                                           "width": 32, "signedness": value_port["signedness"],
                                           "line": value_port["line"], "column": value_port["column"]}],
            "output": {"sourceName": "return", "port": "result", "width": 8,
                       "signedness": result_port["signedness"],
                       "line": result_port["line"], "column": result_port["column"]},
            "outputPortLocation": (result_port["line"], result_port["column"])}


def run_get_low_u16_formal(publication: Path, evidence_dir: Path, manifest_bytes: bytes,
                           artifacts: dict, atomic_receipt: dict, index_sha: str, index: dict, root: dict,
                           hwir_bytes: bytes, hwir_sha: str, rtl_bytes: bytes, rtl_sha: str,
                           source: dict, profile: dict, rtl_binding: dict, yosys_sha_pin: str):
    yosys = shutil.which("yosys")
    if not yosys:
        raise ValueError("GetLow UInt16 formal profile requires Yosys on PATH")
    yosys_path = Path(yosys).resolve(strict=True)
    info = yosys_path.stat()
    if not stat.S_ISREG(info.st_mode) or info.st_size < 1 or info.st_size > 512 * 1024 * 1024:
        raise ValueError("Yosys must be a regular file within the 512 MiB tool bound")
    yosys_sha = sha(yosys_path.read_bytes())
    if not re.fullmatch(r"[0-9a-fA-F]{64}", yosys_sha_pin) or yosys_sha != yosys_sha_pin.lower():
        raise ValueError("Yosys executable differs from the externally supplied SHA-256 pin")
    version_run = subprocess.run([yosys, "-V"], capture_output=True, text=True, timeout=20, check=False)
    version_line = (version_run.stdout or version_run.stderr).splitlines()[0].strip()
    if version_run.returncode != 0 or not version_line.startswith("Yosys "):
        raise ValueError("Yosys version probe failed")
    if evidence_dir.exists() or evidence_dir.is_symlink():
        raise ValueError("evidence output directory must be new and must not already exist")
    resolved_out = evidence_dir.resolve()
    resolved_publication = publication.resolve(strict=True)
    if (resolved_out == resolved_publication or resolved_out in resolved_publication.parents or
            resolved_publication in resolved_out.parents):
        raise ValueError("evidence output directory must be isolated from the input publication")
    evidence_dir.mkdir(parents=True, exist_ok=False)

    source_reference_module = "source_semantics_reference"
    source_reference = "\n".join((
        f"module {source_reference_module}(input [15:0] value, output [7:0] result);",
        "  assign result = value[7:0];", "endmodule", ""))
    source_hwir_miter = "\n".join((
        "module source_hwir_miter(input [15:0] value);",
        "  wire [7:0] source_result;", "  wire [7:0] hwir_result;",
        f"  {source_reference_module} source_ref(.value(value), .result(source_result));",
        f"  {profile['referenceModule']} hwir_ref(.value(value), .result(hwir_result));",
        "  always @* assert(source_result == hwir_result);", "endmodule", ""))
    hwir_rtl_miter = "\n".join((
        "module hwir_rtl_miter(input [15:0] value);",
        "  wire [7:0] hwir_result;", "  wire [7:0] rtl_result;",
        f"  {profile['referenceModule']} hwir_ref(.value(value), .result(hwir_result));",
        f"  {profile['top']} candidate(.value(value), .result(rtl_result));",
        "  always @* assert(hwir_result == rtl_result);", "endmodule", ""))
    try:
        rtl_text = rtl_bytes.decode("utf-8", errors="strict")
    except UnicodeDecodeError as error:
        raise ValueError("GetLow UInt16 RTL artifact is not UTF-8") from error
    mutant_text, mutant_count = re.subn(r"\bvalue\s*\[\s*7\s*:\s*0\s*\]", "value[6:0]", rtl_text)
    if mutant_count != 1:
        raise ValueError("GetLow UInt16 RTL does not contain exactly one bounded value[7:0] candidate slice")
    files = {
        "source-semantics-reference.sv": source_reference.encode("utf-8"),
        "hwir-reference.sv": profile["referenceSystemVerilog"].encode("utf-8"),
        "candidate-rtl.sv": rtl_bytes,
        "low-7-mutant.sv": mutant_text.encode("utf-8"),
        "source-hwir-miter.sv": source_hwir_miter.encode("utf-8"),
        "hwir-rtl-miter.sv": hwir_rtl_miter.encode("utf-8"),
    }
    for name, data in files.items():
        (evidence_dir / name).write_bytes(data)
    common = ["prep -top {top} -flatten", "chformal -lower", "sat -verify -prove-asserts -show-inputs"]
    scripts = {
        "source-hwir.ys": "\n".join((
            "read_verilog -formal -sv source-semantics-reference.sv hwir-reference.sv source-hwir-miter.sv",
            *[line.format(top="source_hwir_miter") for line in common], "")),
        "hwir-rtl.ys": "\n".join((
            "read_verilog -formal -sv hwir-reference.sv candidate-rtl.sv hwir-rtl-miter.sv",
            *[line.format(top="hwir_rtl_miter") for line in common], "")),
        "mutant-verify.ys": "\n".join((
            "read_verilog -formal -sv hwir-reference.sv low-7-mutant.sv hwir-rtl-miter.sv",
            "prep -top hwir_rtl_miter -flatten", "chformal -lower",
            "sat -verify -prove-asserts -show-inputs", "")),
        "mutant-model.ys": "\n".join((
            "read_verilog -formal -sv hwir-reference.sv low-7-mutant.sv hwir-rtl-miter.sv",
            "prep -top hwir_rtl_miter -flatten", "chformal -lower",
            "sat -prove-asserts -show-inputs -show-outputs", "")),
    }
    for name, text in scripts.items():
        (evidence_dir / name).write_text(text, encoding="utf-8", newline="\n")

    def execute(script_name, log_name):
        result = subprocess.run([yosys, "-s", script_name], cwd=evidence_dir, capture_output=True,
                                text=True, timeout=180, check=False)
        log = (result.stdout + result.stderr).encode("utf-8")
        if len(log) > 16 * 1024 * 1024:
            raise ValueError("Yosys output exceeded the 16 MiB evidence bound")
        (evidence_dir / log_name).write_bytes(log)
        return result, log

    source_hwir, source_hwir_log = execute("source-hwir.ys", "source-hwir.log")
    success_marker = "SAT proof finished - no model found: SUCCESS!"
    if source_hwir.returncode != 0 or success_marker not in source_hwir_log.decode("utf-8", errors="replace"):
        raise ValueError("Yosys failed the exhaustive source-profile-to-HWIR proof")
    hwir_rtl, hwir_rtl_log = execute("hwir-rtl.ys", "hwir-rtl.log")
    if hwir_rtl.returncode != 0 or success_marker not in hwir_rtl_log.decode("utf-8", errors="replace"):
        raise ValueError("Yosys failed the exhaustive HWIR-to-RTL proof")
    mutant_verify, mutant_verify_log = execute("mutant-verify.ys", "mutant-verify.log")
    if (mutant_verify.returncode == 0 or
            "proof did fail" not in mutant_verify_log.decode("utf-8", errors="replace").lower()):
        raise ValueError("Yosys did not reject the bounded low-7-bit mutant")
    mutant_model, mutant_model_log = execute("mutant-model.ys", "mutant-model.log")
    model_text = mutant_model_log.decode("utf-8", errors="replace")
    if mutant_model.returncode != 0 or not re.search(r"\\value\s+\S*\s*(?:128|80)\b", model_text, re.IGNORECASE):
        raise ValueError("Yosys mutant counterexample did not expose input value 0x0080")

    verifier_bytes = Path(__file__).read_bytes()
    (evidence_dir / "verify-csharp-hls-add-rtl.py").write_bytes(verifier_bytes)
    file_names = set(files) | set(scripts) | {"source-hwir.log", "hwir-rtl.log", "mutant-verify.log",
                                              "mutant-model.log", "verify-csharp-hls-add-rtl.py"}
    file_rows = [{"path": name, "bytes": (evidence_dir / name).stat().st_size,
                  "sha256": sha((evidence_dir / name).read_bytes())} for name in sorted(file_names)]
    report = {
        "schema": "circuitweave.csharp-hls-independent-getlow-u16-evidence/v1",
        "status": "VerifiedBoundedCandidate", "qualification": "CandidateOnly",
        "publicationManifestSha256": sha(manifest_bytes), "designIndexSha256": index_sha,
        "requestSha256": atomic_receipt["requestSha256"], "captureSha256": atomic_receipt["captureSha256"],
        "producerImageSha256": atomic_receipt["producerImageSha256"],
        "producerSourceSnapshotSha256": atomic_receipt["producerSourceSnapshotSha256"],
        "snapshotSha256": atomic_receipt["snapshotSha256"], "companionSha256": atomic_receipt["companionSha256"],
        "rootId": root["rootId"], "sourceToRtlMapping": "Unmapped",
        "source": {key: source[key] for key in ("artifactId", "artifactSha256", "path", "sha256",
            "declarationStart", "declarationLength", "declarationSha256", "symbolIdentitySha256", "symbol",
            "parameter", "parameterType", "returnType", "expression")},
        "hwir": {"artifactId": root["designArtifactId"], "artifactSha256": hwir_sha,
            "validatorDigest": root["validatorDigest"], "module": profile["top"],
            "outputDriverId": profile["top"] + ":" + profile["driver"]["id"],
            "outputValueNodeId": profile["outputValueNodeId"],
            "inputPort": {"name": "value", "width": 16, "signedness": "Unsigned"},
            "outputPort": {"name": "result", "width": 8, "signedness": "Unsigned"},
            "sourceMappingArtifactId": "csharp-hls-design-index", "sourceMappingSha256": index_sha},
        "rtl": {"artifactId": root["rtlArtifactId"], "artifactSha256": rtl_sha,
            "module": rtl_binding["module"], "inputs": rtl_binding["inputs"], "output": rtl_binding["output"]},
        "tool": {"name": "Yosys", "version": version_line, "binarySha256": yosys_sha},
        "proofs": {
            "sourceToHwir": {"status": "PASS", "domain": "All UInt16 input values 0x0000–0xffff",
                "vectors": 65536, "sourceProfile": "exact GetLow(this ushort value) => (byte)(value & 0xff)",
                "sourceReferenceSha256": sha(source_reference.encode("utf-8")),
                "hwirReferenceSha256": sha(profile["referenceSystemVerilog"].encode("utf-8")),
                "logSha256": sha(source_hwir_log)},
            "hwirToRtl": {"status": "PASS", "domain": "All UInt16 input values 0x0000–0xffff",
                "vectors": 65536, "logSha256": sha(hwir_rtl_log)},
            "mutant": {"status": "DETECTED", "mutation": "candidate value[7:0] changed to value[6:0]",
                "counterexample": "value=0x0080", "verifyExitCode": mutant_verify.returncode,
                "verifyLogSha256": sha(mutant_verify_log), "modelLogSha256": sha(mutant_model_log)}},
        "atomicReceipt": {"schema": atomic_receipt["schema"],
            "sha256": sha(pinned_artifact(publication, artifacts, "csharp-hls-atomic-receipt",
                "candidateRunProvenance", MAX_RECEIPT_BYTES)[1])},
        "verifier": {"name": "verify-csharp-hls-add-rtl.py", "version": "getlow-u16-profile-v1",
            "sha256": sha(verifier_bytes), "pythonVersion": platform.python_version()},
        "files": file_rows,
        "limits": ["CandidateOnly evidence; not signed evidence v3 and not eligible for attachment.",
                   "Source-to-RTL mapping remains Unmapped.", "No physical target qualification."]}
    report_bytes = json.dumps(report, sort_keys=True, separators=(",", ":")).encode("utf-8") + b"\n"
    (evidence_dir / "independent-getlow-u16-evidence.json").write_bytes(report_bytes)
    return report


def run_get_low_formal(publication: Path, evidence_dir: Path, root: dict, index_sha: str,
                       receipt: dict, hwir_bytes: bytes, hwir_sha: str, rtl_bytes: bytes,
                       rtl_sha: str, source: dict, profile: dict, rtl_binding: dict,
                       yosys_sha_pin: str):
    yosys = shutil.which("yosys")
    if not yosys:
        raise ValueError("GetLow formal profile requires Yosys on PATH")
    yosys_path = Path(yosys).resolve(strict=True)
    info = yosys_path.stat()
    if not stat.S_ISREG(info.st_mode) or info.st_size < 1 or info.st_size > 512 * 1024 * 1024:
        raise ValueError("Yosys must be a regular file within the 512 MiB tool bound")
    yosys_bytes = yosys_path.read_bytes()
    yosys_sha = sha(yosys_bytes)
    if not re.fullmatch(r"[0-9a-fA-F]{64}", yosys_sha_pin) or yosys_sha != yosys_sha_pin.lower():
        raise ValueError("Yosys executable differs from the externally supplied SHA-256 pin")
    version_run = subprocess.run([yosys, "-V"], capture_output=True, text=True, timeout=20, check=False)
    version_line = (version_run.stdout or version_run.stderr).splitlines()[0].strip()
    if version_run.returncode != 0 or not version_line.startswith("Yosys "):
        raise ValueError("Yosys version probe failed")
    if evidence_dir.exists() or evidence_dir.is_symlink():
        raise ValueError("evidence output directory must be new and must not already exist")
    resolved_out = evidence_dir.resolve()
    resolved_publication = publication.resolve(strict=True)
    if resolved_out == resolved_publication or resolved_out in resolved_publication.parents or resolved_publication in resolved_out.parents:
        raise ValueError("evidence output directory must be isolated from the input publication")
    evidence_dir.mkdir(parents=True, exist_ok=False)
    reference = profile["referenceSystemVerilog"]
    harness = "\n".join((
        "module formal(input [31:0] value);",
        "  wire [7:0] hwir_result;",
        "  wire [7:0] rtl_result;",
        f"  {profile['referenceModule']} reference(.value(value), .result(hwir_result));",
        f"  {profile['top']} candidate(.value(value), .result(rtl_result));",
        "  always @* assert(hwir_result == rtl_result);",
        "endmodule", ""))
    mutant_text, mutant_count = re.subn(r"\bvalue\s*\[\s*7\s*:\s*0\s*\]", "value[6:0]", rtl_bytes.decode("utf-8"))
    if mutant_count != 1:
        raise ValueError("GetLow RTL does not contain exactly one bounded value[7:0] candidate slice")
    files = {
        "candidate-rtl.sv": rtl_bytes,
        "hwir-reference.sv": reference.encode("utf-8"),
        "getlow-miter.sv": harness.encode("utf-8"),
        "low-7-mutant.sv": mutant_text.encode("utf-8"),
    }
    for name, data in files.items():
        (evidence_dir / name).write_bytes(data)
    positive_script = "\n".join((
        "read_verilog -formal -sv candidate-rtl.sv hwir-reference.sv getlow-miter.sv",
        "prep -top formal -flatten", "chformal -lower", "sat -verify -prove-asserts -show-inputs", ""))
    mutant_verify_script = positive_script.replace("candidate-rtl.sv", "low-7-mutant.sv")
    mutant_model_script = mutant_verify_script.replace("sat -verify -prove-asserts -show-inputs",
                                                       "sat -prove-asserts -show-inputs -show-outputs")
    scripts = {"positive.ys": positive_script, "mutant-verify.ys": mutant_verify_script,
               "mutant-model.ys": mutant_model_script}
    for name, content in scripts.items():
        (evidence_dir / name).write_text(content, encoding="utf-8", newline="\n")
    def execute(script_name, log_name):
        result = subprocess.run([yosys, "-s", script_name], cwd=evidence_dir, capture_output=True,
                                text=True, timeout=180, check=False)
        log = (result.stdout + result.stderr).encode("utf-8")
        if len(log) > 16 * 1024 * 1024:
            raise ValueError("Yosys output exceeded the 16 MiB evidence bound")
        (evidence_dir / log_name).write_bytes(log)
        return result, log
    positive, positive_log = execute("positive.ys", "positive.log")
    if positive.returncode != 0 or "SAT proof finished - no model found: SUCCESS!" not in positive_log.decode("utf-8", errors="replace"):
        raise ValueError("Yosys failed the all-input GetLow equivalence proof")
    mutant_verify, mutant_verify_log = execute("mutant-verify.ys", "mutant-verify.log")
    if mutant_verify.returncode == 0 or "proof did fail" not in mutant_verify_log.decode("utf-8", errors="replace").lower():
        raise ValueError("Yosys did not reject the bounded low-7-bit mutant")
    mutant_model, mutant_model_log = execute("mutant-model.ys", "mutant-model.log")
    model_text = mutant_model_log.decode("utf-8", errors="replace")
    if mutant_model.returncode != 0 or not re.search(r"\\value\s+\S*\s*(?:128|80)\b", model_text, re.IGNORECASE):
        raise ValueError("Yosys mutant counterexample did not expose input value 0x80")
    verifier_bytes = Path(__file__).read_bytes()
    (evidence_dir / "verify-csharp-hls-add-rtl.py").write_bytes(verifier_bytes)
    file_rows = [{"path": name, "sha256": sha((evidence_dir / name).read_bytes())}
                 for name in sorted(set(files) | set(scripts) | {"positive.log", "mutant-verify.log", "mutant-model.log",
                                                                  "verify-csharp-hls-add-rtl.py"})]
    artifact_pins = [
        {"name": "request", "sha256": receipt["requestSha256"]},
        {"name": "capture", "sha256": receipt["captureSha256"]},
        {"name": "producer-image", "sha256": receipt["producerImageSha256"]},
        {"name": "producer-source-snapshot", "sha256": receipt["producerSourceSnapshotSha256"]},
        {"name": "snapshot", "sha256": receipt["snapshotSha256"]},
        {"name": "companion", "sha256": receipt["companionSha256"]},
        {"name": "source", "sha256": root["sourceSha256"]},
        {"name": "canonical-hwir", "sha256": hwir_sha},
        {"name": "rtl", "sha256": rtl_sha},
        {"name": "source-mapping-index", "sha256": index_sha},
        {"name": "verifier-script", "sha256": sha(verifier_bytes)},
    ]
    report = {
        "schema": "circuitweave.csharp-hls-source-hwir-rtl-evidence/v1",
        "status": "Verified", "qualification": "CandidateOnly",
        "requestSha256": receipt["requestSha256"], "captureSha256": receipt["captureSha256"],
        "producerImageSha256": receipt["producerImageSha256"],
        "producerSourceSnapshotSha256": receipt["producerSourceSnapshotSha256"],
        "snapshotSha256": receipt["snapshotSha256"], "companionSha256": receipt["companionSha256"],
        "rootId": root["rootId"],
        "artifactPins": artifact_pins,
        "source": {key: source[key] for key in ("artifactId", "artifactSha256", "path", "sha256",
            "declarationStart", "declarationLength", "declarationSha256", "symbolIdentitySha256", "symbol")} |
            {"parameters": [{"name": source["parameter"], "type": "System.Int32",
                              "hwirPort": "value", "rtlPort": rtl_binding["inputs"][0]["port"]}],
             "returnType": source["returnType"], "hwirOutputPort": "result", "rtlOutputPort": "result"},
        "hwir": {"artifactId": root["designArtifactId"], "artifactSha256": hwir_sha,
            "validatorDigest": root["validatorDigest"], "module": profile["top"],
            "outputDriverId": profile["top"] + ":" + profile["driver"]["id"],
            "outputValueNodeId": profile["outputValueNodeId"],
            "sourceMappingArtifactId": "csharp-hls-design-index", "sourceMappingSha256": index_sha,
            "inputPorts": [{"name": "value", "width": 32, "signedness": "signed"}],
            "outputPort": {"name": "result", "width": 8, "signedness": "unsigned"}},
        "rtl": {"artifactId": root["rtlArtifactId"], "artifactSha256": rtl_sha,
            "module": rtl_binding["module"], "inputs": rtl_binding["inputs"], "output": rtl_binding["output"]},
        "verifier": {"name": "verify-csharp-hls-add-rtl.py", "version": "getlow-profile-v1",
            "scriptSha256": sha(verifier_bytes), "pythonVersion": platform.python_version()},
        "equivalence": {"relation": "canonical-HWIR-output-to-selected-RTL-output", "status": "PASS",
            "inputDomain": "All 2^32 Int32 bit patterns",
            "tool": {"name": "Yosys", "version": version_line, "binarySha256": yosys_sha},
            "referenceSha256": sha(reference.encode("utf-8")), "harnessSha256": sha(harness.encode("utf-8")),
            "proofLogSha256": sha(positive_log), "positiveLogSha256": sha(positive_log),
            "mutant": {"status": "DETECTED", "description": "candidate value[7:0] replaced with value[6:0]",
                "counterexample": "value=0x00000080", "verifyExitCode": mutant_verify.returncode,
                "positiveLogSha256": sha(positive_log), "negativeLogSha256": sha(mutant_verify_log)},
            "files": file_rows},
    }
    report_bytes = json.dumps(report, sort_keys=True, separators=(",", ":")).encode("utf-8") + b"\n"
    (evidence_dir / "source-hwir-rtl-evidence.v1.json").write_bytes(report_bytes)
    return report


def testbench(top: str, width: int, vectors):
    lines = ["module cw_hls_independent_tb;", f"reg [{width - 1}:0] a, b;",
             f"wire [{width - 1}:0] result;", f"{top} dut(.a(a), .b(b), .result(result));", "initial begin"]
    digits = width // 4
    for index, (left, right, expected) in enumerate(vectors):
        lines.extend((f"  a = {width}'h{left:0{digits}x}; b = {width}'h{right:0{digits}x}; #1;",
                      f"  if (result !== {width}'h{expected:0{digits}x}) $fatal(1, \"vector {index} mismatch\");"))
    lines.extend((f'  $display("PASS independent Icarus unsigned add vectors=%0d width=%0d", {len(vectors)}, {width});',
                  "  $finish;", "end", "endmodule", ""))
    return "\n".join(lines)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--publication", type=Path, required=True)
    parser.add_argument("--root-id", required=True)
    parser.add_argument("--seed", type=int, default=20261129)
    parser.add_argument("--random-vectors", type=int, default=128)
    parser.add_argument("--iverilog-sha256")
    parser.add_argument("--vvp-sha256")
    parser.add_argument("--yosys-sha256")
    parser.add_argument("--evidence-dir", type=Path)
    args = parser.parse_args()
    try:
        if (not args.publication.is_dir() or args.publication.is_symlink() or
                args.random_vectors not in range(1, 4097)):
            raise ValueError("publication directory or random vector bound is invalid")
        manifest_path = args.publication / "studio.project.json"
        manifest, manifest_bytes = read_json(manifest_path, MAX_MANIFEST_BYTES)
        if manifest.get("schemaVersion") != "cwstudio.project/v1":
            raise ValueError("unsupported Studio publication manifest")
        rows = manifest.get("artifacts")
        if not isinstance(rows, list):
            raise ValueError("manifest artifact inventory is missing")
        artifacts = {}
        for row in rows:
            if not isinstance(row, dict) or not isinstance(row.get("id"), str) or row["id"] in artifacts:
                raise ValueError("manifest artifact IDs are malformed or duplicated")
            artifacts[row["id"]] = row
        _, index_bytes, index_sha = pinned_artifact(args.publication, artifacts,
            "csharp-hls-design-index", "candidateRunProvenance", MAX_INDEX_BYTES)
        index = json.loads(index_bytes, object_pairs_hook=unique_object)
        if index.get("schema") not in ("circuitweave.csharp-hls-design-index/v1",
                                       "circuitweave.csharp-hls-design-index/v2",
                                       "circuitweave.csharp-hls-design-index/v3"):
            raise ValueError("unsupported C# HLS design index")
        matches = [root for root in index.get("roots", []) if isinstance(root, dict) and root.get("rootId") == args.root_id]
        if len(matches) != 1:
            raise ValueError("selected root is missing or duplicated in design index")
        root = matches[0]
        if (root.get("status") != "CandidateHwirPublished" or root.get("rtlStatus") != "CandidateOnly" or
                root.get("rtlArtifactId") is None or root.get("rtlArtifactSha256") is None or
                root.get("designArtifactId") is None or root.get("canonicalHwirSha256") is None):
            raise ValueError("selected root does not bind both candidate HWIR and emitted RTL")
        hwir_path, hwir_bytes, hwir_sha = pinned_artifact(args.publication, artifacts,
            root["designArtifactId"], "hardwareIr", MAX_HWIR_BYTES)
        rtl_path, rtl_bytes, rtl_sha = pinned_artifact(args.publication, artifacts,
            root["rtlArtifactId"], "systemVerilog", MAX_RTL_BYTES)
        if (hwir_sha != root["canonicalHwirSha256"].lower() or
                hwir_sha != root["designArtifactSha256"].lower() or
                rtl_sha != root["rtlArtifactSha256"].lower()):
            raise ValueError("design index and manifest artifact pins disagree")
        atomic_receipt = validate_atomic_receipt(args.publication, artifacts, args.root_id,
            index, index_sha, root["designArtifactId"], hwir_sha, root["rtlArtifactId"], rtl_sha,
            hwir_bytes, rtl_bytes)
        hwir = json.loads(hwir_bytes, object_pairs_hook=unique_object)
        profile_kind = None
        try:
            profile = get_low_u16_profile(hwir)
            profile_kind = "u16"
        except ValueError:
            try:
                profile = get_low_profile(hwir)
                profile_kind = "i32"
            except ValueError:
                profile = None
        if profile is not None:
            if atomic_receipt is None or atomic_receipt.get("schema") != "circuitweave.csharp-hls-atomic-receipt/v5":
                raise ValueError("GetLow evidence profile requires a validated atomic v5 publication receipt")
            if not args.yosys_sha256 or args.evidence_dir is None:
                raise ValueError("GetLow profile requires --yosys-sha256 and an isolated --evidence-dir")
            if root.get("moduleName") != profile["top"] or root.get("rtlMapping") != "Unmapped":
                raise ValueError("GetLow root identity or mapping state is inconsistent")
            if profile_kind == "u16":
                source = validate_get_low_u16_source(args.publication, artifacts, atomic_receipt, root, profile)
                rtl_binding = get_low_u16_rtl_binding(rtl_bytes, profile["top"], source["parameter"])
            else:
                source = validate_get_low_source(args.publication, artifacts, atomic_receipt, index, root, profile)
                rtl_binding = get_low_rtl_binding(rtl_bytes, profile["top"], source["parameter"])
            if atomic_receipt.get("rtlLocationMapArtifactId") != "csharp-hls-rtl-location-map":
                raise ValueError("GetLow publication does not bind the canonical RTL location-map artifact")
            if profile_kind == "u16":
                report = run_get_low_u16_formal(args.publication, args.evidence_dir, manifest_bytes,
                    artifacts, atomic_receipt, index_sha, index, root, hwir_bytes, hwir_sha, rtl_bytes, rtl_sha,
                    source, profile, rtl_binding, args.yosys_sha256)
            else:
                report = run_get_low_formal(args.publication, args.evidence_dir, root, index_sha,
                    atomic_receipt, hwir_bytes, hwir_sha, rtl_bytes, rtl_sha, source, profile, rtl_binding,
                    args.yosys_sha256)
            print(json.dumps(report, sort_keys=True, separators=(",", ":")))
            return 0
        width, top, semantics, semantic_id = get_add_width(hwir, args.root_id)
        mask = (1 << width) - 1
        vectors = [(0, 0), (0, mask), (mask, 0), (mask, 1), (mask, mask),
                   (mask // 2, mask // 2 + 1), (mask // 2 + 1, mask // 2)]
        bytes_per_value = width // 8
        for vector_index in range(args.random_vectors):
            vector_seed = hashlib.sha256((f"circuitweave-csharp-hls-add-vectors/v1\n{args.seed}\n" +
                                          f"{width}\n{vector_index}").encode("ascii")).digest()
            vectors.append((int.from_bytes(vector_seed[:bytes_per_value], "big"),
                            int.from_bytes(vector_seed[bytes_per_value:2 * bytes_per_value], "big")))
        expected = [(left, right,
                     (left + right) & mask if semantics == "direct-add" or left <= right else left)
                    for left, right in vectors]
        if not args.iverilog_sha256 or not args.vvp_sha256:
            raise ValueError("add profile requires externally supplied --iverilog-sha256 and --vvp-sha256 pins")
        vector_digits = width // 4
        vector_set_sha = sha("".join(f"{left:0{vector_digits}x},{right:0{vector_digits}x},{value:0{vector_digits}x}\n"
                                     for left, right, value in expected).encode("ascii"))
        iverilog = shutil.which("iverilog")
        vvp = shutil.which("vvp")
        if not iverilog or not vvp:
            raise ValueError("independent simulator unavailable: iverilog and vvp must be on PATH")
        iverilog_path = Path(iverilog).resolve(strict=True)
        vvp_path = Path(vvp).resolve(strict=True)
        if (not stat.S_ISREG(iverilog_path.stat().st_mode) or not stat.S_ISREG(vvp_path.stat().st_mode) or
                iverilog_path.stat().st_size > 512 * 1024 * 1024 or vvp_path.stat().st_size > 512 * 1024 * 1024):
            raise ValueError("Icarus compiler and runner must be regular files within the 512 MiB tool bound")
        iverilog_sha = sha(iverilog_path.read_bytes())
        vvp_sha = sha(vvp_path.read_bytes())
        if (not re.fullmatch(r"[0-9a-fA-F]{64}", args.iverilog_sha256) or
                not re.fullmatch(r"[0-9a-fA-F]{64}", args.vvp_sha256) or
                iverilog_sha != args.iverilog_sha256.lower() or vvp_sha != args.vvp_sha256.lower()):
            raise ValueError("Icarus compiler or runner differs from the externally supplied SHA-256 pin")
        version = subprocess.run([iverilog, "-V"], capture_output=True, text=True, timeout=15, check=False)
        version_line = (version.stdout or version.stderr).splitlines()[0].strip()
        if version.returncode != 0 or not version_line.startswith("Icarus Verilog version "):
            raise ValueError("Icarus Verilog version probe failed")
        with tempfile.TemporaryDirectory(prefix="cwhls-rtl-check-") as temporary:
            temporary_path = Path(temporary)
            tb_path = temporary_path / "independent_tb.sv"
            sim_path = temporary_path / "simulation.out"
            pinned_rtl_path = temporary_path / "pinned_candidate.sv"
            pinned_rtl_path.write_bytes(rtl_bytes)
            tb_path.write_text(testbench(top, width, expected), encoding="utf-8", newline="\n")
            compile_run = subprocess.run([iverilog, "-g2012", "-s", "cw_hls_independent_tb", "-o",
                                          str(sim_path), str(pinned_rtl_path), str(tb_path)],
                                         capture_output=True, text=True, timeout=60, check=False)
            if compile_run.returncode != 0:
                raise ValueError("Icarus refused the manifest-bound emitted RTL: " + compile_run.stderr[-2000:])
            simulate = subprocess.run([vvp, str(sim_path)], capture_output=True, text=True, timeout=60, check=False)
            if simulate.returncode != 0 or "PASS independent Icarus" not in simulate.stdout:
                raise ValueError("independent RTL simulation mismatch: " + (simulate.stderr + simulate.stdout)[-2000:])
            rtl_text = rtl_bytes.decode("utf-8")
            mutant_text, mutant_count = re.subn(r"\ba\s*\+\s*b\b", "a ^ b", rtl_text)
            if mutant_count != 1:
                raise ValueError("emitted RTL does not contain one bounded a+b expression for the mutation check")
            mutant_rtl_path = temporary_path / "mutated_candidate.sv"
            mutant_sim_path = temporary_path / "mutated_simulation.out"
            mutant_rtl_path.write_text(mutant_text, encoding="utf-8", newline="\n")
            mutant_compile = subprocess.run([iverilog, "-g2012", "-s", "cw_hls_independent_tb", "-o",
                                             str(mutant_sim_path), str(mutant_rtl_path), str(tb_path)],
                                            capture_output=True, text=True, timeout=60, check=False)
            if mutant_compile.returncode != 0:
                raise ValueError("Icarus refused the coherent arithmetic mutant: " + mutant_compile.stderr[-2000:])
            mutant_expected_index = next((index for index, (left, right, value) in enumerate(expected)
                                           if value != ((left ^ right) & mask if
                                                        semantics == "direct-add" or left <= right else left)), None)
            if mutant_expected_index is None:
                raise ValueError("deterministic vectors do not distinguish add from XOR")
            mutant_simulate = subprocess.run([vvp, str(mutant_sim_path)], capture_output=True, text=True,
                                             timeout=60, check=False)
            mutant_output = mutant_simulate.stderr + mutant_simulate.stdout
            if (mutant_simulate.returncode == 0 or
                    f"vector {mutant_expected_index} mismatch" not in mutant_output):
                raise ValueError("independent RTL check did not reject the XOR mutant at the expected vector: " +
                                 mutant_output[-2000:])
        report = {"schema": "circuitweave.csharp-hls-independent-rtl-check/v1", "status": "PASS",
                  "scope": ("independent-RTL-check-for-bounded-unsigned-wrap-add-profile-with-atomic-receipt-" +
                            atomic_receipt["schema"].rsplit("/", 1)[-1]
                            if atomic_receipt else
                            "legacy-manifest-bound-independent-RTL-check-for-bounded-unsigned-wrap-add-profile"),
                  "rootId": args.root_id,
                  "publicationRoot": str(args.publication.resolve()),
                  "manifestSha256": sha(manifest_bytes), "designIndexSha256": index_sha,
                  "canonicalHwirSha256": hwir_sha, "rtlSha256": rtl_sha,
                  "hwirBytes": len(hwir_bytes), "rtlBytes": len(rtl_bytes),
                  "hwirSemanticId": semantic_id,
                  "topModule": top, "width": width, "semantics": semantics,
                  "vectors": len(expected), "seed": args.seed,
                  "vectorGenerator": "circuitweave-csharp-hls-add-vectors/v1",
                  "vectorSetSha256": vector_set_sha,
                  "simulator": {"id": "iverilog", "path": str(iverilog_path), "version": version_line,
                                "sha256": iverilog_sha},
                  "runner": {"id": "vvp", "path": str(vvp_path), "sha256": vvp_sha},
                  "mutant": f"a + b to a ^ b rejected at vector {mutant_expected_index}",
                  "evidence": "independent RTL simulation; no source equivalence or target qualification"}
        if atomic_receipt:
            report["atomicReceipt"] = atomic_receipt
        print(json.dumps(report, separators=(",", ":")))
        return 0
    except (OSError, ValueError, TypeError, KeyError, IndexError, json.JSONDecodeError,
            subprocess.TimeoutExpired, UnicodeError) as error:
        print(json.dumps({"schema": "circuitweave.csharp-hls-independent-rtl-check/v1",
                          "status": "REFUSED", "code": "CWHLS5001", "message": str(error)},
                         separators=(",", ":")), file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
