from __future__ import annotations

import csv
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parents[1] / "src"))

from gcs_pipeline.ingest.sensor_logger import import_sensor_logger


def _write_csv(path: Path, headers: list[str], rows: list[list[object]]) -> None:
    with path.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(headers)
        writer.writerows(rows)


def test_import_redacts_sensitive_metadata_and_gps(tmp_path: Path) -> None:
    source = tmp_path / "recording"
    source.mkdir()
    _write_csv(
        source / "Metadata.csv",
        ["recording epoch time", "recording timezone", "device id", "device name"],
        [["1700000000000", "Asia/Seoul", "secret-id", "test-phone"]],
    )
    _write_csv(
        source / "Location.csv",
        ["time", "latitude", "longitude", "altitude"],
        [["1700000000000000000", "37.0", "127.0", "10.0"]],
    )
    camera = source / "Camera"
    camera.mkdir()
    (camera / "1700000000123.jpg").write_bytes(b"not-a-real-image")

    output = tmp_path / "manifest.json"
    manifest = import_sensor_logger(source, output)
    serialized = output.read_text(encoding="utf-8")

    assert manifest["session_id"] == "sensor-logger-1700000000000"
    assert manifest["camera"]["frames"][0]["timestamp_ns"] == 1_700_000_000_123_000_000
    assert manifest["sensors"]["location"]["rows"] == 1
    assert "secret-id" not in serialized
    assert "37.0" not in serialized
    assert str(source.resolve()) not in serialized
    assert json.loads(serialized)["privacy"]["gps_values_included"] is False


def test_empty_annotation_is_accepted(tmp_path: Path) -> None:
    source = tmp_path / "recording"
    source.mkdir()
    (source / "Annotation.csv").write_bytes(b"")

    manifest = import_sensor_logger(source, tmp_path / "manifest.json")

    assert manifest["sensors"]["annotation"]["rows"] == 0
    assert manifest["sensors"]["annotation"]["empty"] is True
