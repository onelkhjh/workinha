from __future__ import annotations

from collections.abc import Mapping
from pathlib import PurePosixPath
from typing import Any

SYNC_QUALITIES = {"exact", "metadata", "estimated", "unknown"}


def validate_session_manifest_v1(manifest: Mapping[str, Any]) -> None:
    """Check the v1 invariants consumers rely on without external dependencies."""
    required = {"schema_version", "session_id", "source_type", "platform_type", "status", "time", "coordinates", "files"}
    missing = required - manifest.keys()
    if missing:
        raise ValueError(f"Session manifest is missing fields: {', '.join(sorted(missing))}")
    if not str(manifest["schema_version"]).startswith("1."):
        raise ValueError("Only session manifest schema major version 1 is supported")

    time = manifest["time"]
    if not isinstance(time, Mapping) or time.get("basis") != "utc_unix_ns":
        raise ValueError("Session time basis must be utc_unix_ns")
    start_ns, end_ns = time.get("start_ns"), time.get("end_ns")
    if not isinstance(start_ns, int) or not isinstance(end_ns, int) or start_ns <= 0 or end_ns < start_ns:
        raise ValueError("Session start_ns/end_ns must be a valid UTC epoch range")
    if time.get("sync_quality") not in SYNC_QUALITIES:
        raise ValueError("Session sync_quality is invalid")

    coordinates = manifest["coordinates"]
    if not isinstance(coordinates, Mapping) or coordinates.get("local") != "ENU":
        raise ValueError("Session local coordinate system must be ENU")
    if coordinates.get("unity_mapping") != "x=east,y=up,z=north":
        raise ValueError("Session Unity axis mapping is unsupported")

    files = manifest["files"]
    if not isinstance(files, list) or not files:
        raise ValueError("Session manifest must index at least one file")
    for entry in files:
        if not isinstance(entry, Mapping):
            raise ValueError("Session file entries must be objects")
        path, digest = entry.get("path"), entry.get("sha256")
        if not isinstance(path, str) or PurePosixPath(path).is_absolute() or ".." in PurePosixPath(path).parts:
            raise ValueError("Session file paths must be safe package-relative paths")
        if not isinstance(digest, str) or len(digest) != 64 or any(c not in "0123456789abcdef" for c in digest):
            raise ValueError(f"Session file '{path}' has an invalid SHA-256")
