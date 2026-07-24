from __future__ import annotations

import csv
import hashlib
import json
import re
import zipfile
from contextlib import contextmanager
from datetime import UTC, datetime
from pathlib import Path
from tempfile import TemporaryDirectory
from typing import Any, Iterator


SCHEMA_VERSION = "1.0.0"
TIMESTAMP_PATTERN = re.compile(r"^\d{13,19}$")

SENSOR_SPECS: dict[str, dict[str, Any]] = {
    "accelerometer": {
        "aliases": {"accelerometer.csv"},
        "required": {"time", "x", "y", "z"},
        "unit": "m/s^2",
    },
    "accelerometer_uncalibrated": {
        "aliases": {"accelerometeruncalibrated.csv"},
        "required": {"time", "x", "y", "z"},
        "unit": "m/s^2",
    },
    "gyroscope": {
        "aliases": {"gyroscope.csv"},
        "required": {"time", "x", "y", "z"},
        "unit": "rad/s",
    },
    "gyroscope_uncalibrated": {
        "aliases": {"gyroscopeuncalibrated.csv"},
        "required": {"time", "x", "y", "z"},
        "unit": "rad/s",
    },
    "location": {
        "aliases": {"location.csv", "gps.csv"},
        "required": {"time", "latitude", "longitude", "altitude"},
        "unit": "WGS84_deg_and_m",
    },
    "orientation": {
        "aliases": {"orientation.csv"},
        "required": {"time", "qx", "qy", "qz", "qw"},
        "unit": "quaternion_xyzw",
    },
    "total_acceleration": {
        "aliases": {"totalacceleration.csv"},
        "required": {"time", "x", "y", "z"},
        "unit": "m/s^2",
    },
    "annotation": {
        "aliases": {"annotation.csv"},
        "required": set(),
        "unit": None,
    },
}


def _sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def _to_iso(timestamp_ns: int | None) -> str | None:
    if timestamp_ns is None:
        return None
    return datetime.fromtimestamp(timestamp_ns / 1_000_000_000, tz=UTC).isoformat()


def _safe_extract_zip(source: Path, destination: Path) -> Path:
    max_files = 10_000
    max_uncompressed_bytes = 20 * 1024 * 1024 * 1024
    destination_resolved = destination.resolve()
    total_size = 0

    with zipfile.ZipFile(source) as archive:
        members = archive.infolist()
        if len(members) > max_files:
            raise ValueError(f"ZIP contains too many entries: {len(members)}")

        for member in members:
            total_size += member.file_size
            if total_size > max_uncompressed_bytes:
                raise ValueError("ZIP uncompressed size exceeds the 20 GiB safety limit")
            target = (destination / member.filename).resolve()
            if destination_resolved != target and destination_resolved not in target.parents:
                raise ValueError(f"Unsafe ZIP path: {member.filename}")
        archive.extractall(destination)
    return destination


@contextmanager
def _materialized_source(source: Path) -> Iterator[tuple[Path, str]]:
    source = source.expanduser().resolve()
    if source.is_dir():
        yield source, "directory"
        return
    if source.is_file() and source.suffix.casefold() == ".zip":
        with TemporaryDirectory(prefix="gcs-import-") as temp_dir:
            root = _safe_extract_zip(source, Path(temp_dir))
            yield root, "zip"
        return
    raise ValueError("Source must be a Sensor Logger directory or ZIP file")


def _read_metadata(path: Path) -> dict[str, Any]:
    if not path.exists() or path.stat().st_size == 0:
        return {}
    with path.open("r", encoding="utf-8-sig", newline="") as stream:
        row = next(csv.DictReader(stream), None)
    if row is None:
        return {}

    # Deliberately exclude device id and other stable identifiers.
    allowed = {
        "version",
        "device name",
        "recording epoch time",
        "recording time",
        "recording timezone",
        "platform",
        "appVersion",
        "sensors",
        "sampleRateMs",
        "standardisation",
        "platform version",
    }
    return {key: value for key, value in row.items() if key in allowed and value != ""}


def _inspect_csv(path: Path, spec: dict[str, Any]) -> tuple[dict[str, Any], list[str]]:
    warnings: list[str] = []
    info: dict[str, Any] = {
        "file": path.name,
        "bytes": path.stat().st_size,
        "sha256": _sha256(path),
        "rows": 0,
        "columns": [],
        "timestamp": {"first_ns": None, "last_ns": None, "monotonic": True},
        "unit": spec["unit"],
    }
    if path.stat().st_size == 0:
        info["empty"] = True
        return info, warnings

    previous: int | None = None
    duplicates = 0
    invalid_timestamps = 0
    with path.open("r", encoding="utf-8-sig", newline="") as stream:
        reader = csv.DictReader(stream)
        columns = reader.fieldnames or []
        info["columns"] = columns
        missing = sorted(spec["required"] - set(columns))
        if missing:
            warnings.append(f"{path.name}: missing required columns: {', '.join(missing)}")

        for row in reader:
            info["rows"] += 1
            raw_timestamp = (row.get("time") or "").strip()
            if not TIMESTAMP_PATTERN.fullmatch(raw_timestamp):
                invalid_timestamps += 1
                continue
            timestamp = int(raw_timestamp)
            if len(raw_timestamp) == 13:
                timestamp *= 1_000_000
            elif len(raw_timestamp) == 16:
                timestamp *= 1_000
            elif len(raw_timestamp) != 19:
                invalid_timestamps += 1
                continue
            if info["timestamp"]["first_ns"] is None:
                info["timestamp"]["first_ns"] = timestamp
            info["timestamp"]["last_ns"] = timestamp
            if previous is not None:
                if timestamp < previous:
                    info["timestamp"]["monotonic"] = False
                elif timestamp == previous:
                    duplicates += 1
            previous = timestamp

    info["timestamp"]["first_utc"] = _to_iso(info["timestamp"]["first_ns"])
    info["timestamp"]["last_utc"] = _to_iso(info["timestamp"]["last_ns"])
    info["timestamp"]["duplicate_count"] = duplicates
    info["timestamp"]["invalid_count"] = invalid_timestamps
    if not info["timestamp"]["monotonic"]:
        warnings.append(f"{path.name}: timestamps are not monotonic")
    if invalid_timestamps:
        warnings.append(f"{path.name}: {invalid_timestamps} invalid timestamps")
    return info, warnings


def _camera_frames(root: Path) -> tuple[list[dict[str, Any]], list[str]]:
    frames: list[dict[str, Any]] = []
    warnings: list[str] = []
    extensions = {".jpg", ".jpeg", ".png"}
    for path in sorted(
        (item for item in root.rglob("*") if item.is_file() and item.suffix.casefold() in extensions),
        key=lambda item: item.name,
    ):
        timestamp_ns: int | None = None
        if path.stem.isdigit() and len(path.stem) == 13:
            timestamp_ns = int(path.stem) * 1_000_000
        else:
            warnings.append(f"{path.name}: camera timestamp could not be inferred from filename")
        frames.append(
            {
                "file": path.relative_to(root).as_posix(),
                "bytes": path.stat().st_size,
                "sha256": _sha256(path),
                "timestamp_ns": timestamp_ns,
                "timestamp_utc": _to_iso(timestamp_ns),
            }
        )
    return frames, warnings


def import_sensor_logger(source: Path, output: Path) -> dict[str, Any]:
    """Inspect a Sensor Logger export and write a privacy-conscious import manifest."""

    source = source.expanduser().resolve()
    output = output.expanduser().resolve()
    warnings: list[str] = []

    with _materialized_source(source) as (root, source_kind):
        files_by_name = {
            path.name.casefold(): path
            for path in root.rglob("*")
            if path.is_file()
        }
        sensors: dict[str, Any] = {}
        for sensor_name, spec in SENSOR_SPECS.items():
            path = next(
                (files_by_name[alias] for alias in spec["aliases"] if alias in files_by_name),
                None,
            )
            if path is None:
                continue
            info, sensor_warnings = _inspect_csv(path, spec)
            sensors[sensor_name] = info
            warnings.extend(sensor_warnings)

        metadata_path = files_by_name.get("metadata.csv")
        metadata = _read_metadata(metadata_path) if metadata_path else {}
        frames, camera_warnings = _camera_frames(root)
        warnings.extend(camera_warnings)

        all_first = [
            item["timestamp"]["first_ns"]
            for item in sensors.values()
            if item["timestamp"]["first_ns"] is not None
        ] + [item["timestamp_ns"] for item in frames if item["timestamp_ns"] is not None]
        all_last = [
            item["timestamp"]["last_ns"]
            for item in sensors.values()
            if item["timestamp"]["last_ns"] is not None
        ] + [item["timestamp_ns"] for item in frames if item["timestamp_ns"] is not None]

        recording_epoch_ms = metadata.get("recording epoch time")
        session_id = (
            f"sensor-logger-{recording_epoch_ms}"
            if recording_epoch_ms and str(recording_epoch_ms).isdigit()
            else f"sensor-logger-{min(all_first) if all_first else 'unknown'}"
        )
        manifest: dict[str, Any] = {
            "schema_version": SCHEMA_VERSION,
            "session_id": session_id,
            "status": "imported_with_warnings" if warnings else "imported",
            "source": {
                "type": "sensor_logger_zip" if source_kind == "zip" else "sensor_logger_directory",
                "display_name": source.name,
                "raw_data_copied": False,
            },
            "platform_type": "smartphone_proxy_uav",
            "time": {
                "basis": "utc_unix_ns",
                "start_ns": min(all_first) if all_first else None,
                "end_ns": max(all_last) if all_last else None,
                "start_utc": _to_iso(min(all_first)) if all_first else None,
                "end_utc": _to_iso(max(all_last)) if all_last else None,
            },
            "metadata": metadata,
            "sensors": sensors,
            "camera": {
                "mode": "timestamped_images" if frames else "none",
                "frame_count": len(frames),
                "frames": frames,
            },
            "privacy": {
                "device_id_included": False,
                "gps_values_included": False,
                "source_absolute_path_included": False,
            },
            "warnings": warnings,
        }

    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )
    return manifest
