from __future__ import annotations

import csv
import json
import math
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parents[1] / "src"))

from gcs_pipeline.preprocess.coordinates import geodetic_to_enu, geodetic_to_epsg5186
from gcs_pipeline.preprocess.telemetry import (
    TimedValue,
    _filter_and_smooth_positions,
    preprocess_sensor_logger,
)


def _write_csv(path: Path, headers: list[str], rows: list[list[object]]) -> None:
    with path.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(headers)
        writer.writerows(rows)


def test_geodetic_origin_is_zero_and_longitude_moves_east() -> None:
    origin = (37.0, 127.0, 10.0)
    east, north, up = geodetic_to_enu(*origin, *origin)
    assert abs(east) < 1e-8
    assert abs(north) < 1e-8
    assert abs(up) < 1e-8

    east, north, _ = geodetic_to_enu(37.0, 127.00001, 10.0, *origin)
    assert 0.8 < east < 1.0
    assert abs(north) < 0.01


def test_epsg5186_natural_origin_matches_false_origin() -> None:
    easting, northing = geodetic_to_epsg5186(38.0, 127.0)
    assert math.isclose(easting, 200_000.0, abs_tol=1e-6)
    assert math.isclose(northing, 600_000.0, abs_tol=1e-6)


def test_preprocess_writes_unity_axis_mapping_and_normalizes_quaternion(tmp_path: Path) -> None:
    source = tmp_path / "source"
    source.mkdir()
    times = [1_700_000_000_000_000_000, 1_700_000_000_100_000_000]
    _write_csv(
        source / "Location.csv",
        ["time", "latitude", "longitude", "altitude", "horizontalAccuracy", "verticalAccuracy"],
        [[times[0], 37.0, 127.0, 10.0, 3.0, 4.0], [times[1], 37.00001, 127.00001, 11.0, 3.0, 4.0]],
    )
    _write_csv(
        source / "Orientation.csv",
        ["time", "qx", "qy", "qz", "qw"],
        [[times[0], 0, 0, 0, 2], [times[1], 0, 0, 0, 2]],
    )
    for name in ("Accelerometer.csv", "Gyroscope.csv"):
        _write_csv(
            source / name,
            ["time", "x", "y", "z"],
            [[times[0], 1, 2, 3], [times[1], 2, 3, 4]],
        )

    output = tmp_path / "output"
    manifest = preprocess_sensor_logger(
        source,
        output,
        rate_hz=10,
        max_position_speed_mps=100,
        position_median_window=1,
    )
    with (output / "telemetry.csv").open("r", encoding="utf-8", newline="") as stream:
        rows = list(csv.DictReader(stream))

    assert manifest["telemetry"]["rows"] == 2
    assert float(rows[0]["unity_x_m"]) == float(rows[0]["east_m"])
    assert float(rows[1]["unity_y_m"]) == float(rows[1]["up_m"])
    assert float(rows[1]["unity_z_m"]) == float(rows[1]["north_m"])
    assert float(rows[1]["epsg5186_easting_m"]) > float(rows[0]["epsg5186_easting_m"])
    assert float(rows[1]["epsg5186_northing_m"]) > float(rows[0]["epsg5186_northing_m"])
    quaternion_norm = math.sqrt(sum(float(rows[0][field]) ** 2 for field in ("qx", "qy", "qz", "qw")))
    assert math.isclose(quaternion_norm, 1.0)
    assert manifest["source_type"] == "sensor_logger_directory"
    assert manifest["platform_type"] == "smartphone_proxy_uav"
    assert manifest["time"]["sync_quality"] == "unknown"
    assert manifest["preprocessing"]["position_filter"]["method"].endswith("centered_median")
    assert manifest["preprocessing"]["position_filter"]["median_window_samples"] == 1
    assert manifest["files"][0]["sha256"] == manifest["telemetry"]["sha256"]
    persisted = json.loads((output / "session-manifest.json").read_text(encoding="utf-8"))
    assert persisted == manifest


def test_position_filter_rejects_bad_accuracy_and_speed_jump() -> None:
    samples = [
        TimedValue(0, (0.0, 0.0, 0.0, 200000.0, 600000.0, 3.0, 4.0)),
        TimedValue(1_000_000_000, (1.0, 0.0, 0.0, 200001.0, 600000.0, 3.0, 4.0)),
        TimedValue(2_000_000_000, (100.0, 0.0, 0.0, 200100.0, 600000.0, 3.0, 4.0)),
        TimedValue(3_000_000_000, (2.0, 0.0, 0.0, 200002.0, 600000.0, 50.0, 4.0)),
        TimedValue(4_000_000_000, (3.0, 0.0, 0.0, 200003.0, 600000.0, 3.0, 4.0)),
    ]

    filtered, report = _filter_and_smooth_positions(samples, 20.0, 12.0, 3)

    assert report["accuracy_rejected"] == 1
    assert report["speed_rejected"] == 1
    assert report["output_samples"] == 3
    assert [sample.timestamp_ns for sample in filtered] == [0, 1_000_000_000, 4_000_000_000]


def test_preprocess_rebases_enu_to_first_position_after_filtering(tmp_path: Path) -> None:
    source = tmp_path / "source"
    source.mkdir()
    times = [1_700_000_000_000_000_000, 1_700_000_001_000_000_000]
    _write_csv(
        source / "Location.csv",
        ["time", "latitude", "longitude", "altitude", "horizontalAccuracy", "verticalAccuracy"],
        [
            [times[0], 37.0, 127.0, 10.0, 100.0, 4.0],
            [times[1], 37.001, 127.001, 11.0, 3.0, 4.0],
        ],
    )
    _write_csv(
        source / "Orientation.csv",
        ["time", "qx", "qy", "qz", "qw"],
        [[times[0], 0, 0, 0, 1], [times[1], 0, 0, 0, 1]],
    )
    for name in ("Accelerometer.csv", "Gyroscope.csv"):
        _write_csv(
            source / name,
            ["time", "x", "y", "z"],
            [[times[0], 0, 0, 0], [times[1], 0, 0, 0]],
        )

    manifest = preprocess_sensor_logger(
        source,
        tmp_path / "output",
        rate_hz=1,
        position_median_window=1,
    )
    with (tmp_path / "output" / "telemetry.csv").open(
        "r", encoding="utf-8", newline=""
    ) as stream:
        rows = list(csv.DictReader(stream))
    first_valid = next(row for row in rows if row["position_valid"] == "1")

    assert math.isclose(float(first_valid["east_m"]), 0.0, abs_tol=1e-6)
    assert math.isclose(float(first_valid["north_m"]), 0.0, abs_tol=1e-6)
    assert math.isclose(float(first_valid["up_m"]), 0.0, abs_tol=1e-6)
    assert manifest["coordinates"]["origin_wgs84"]["latitude_deg"] == 37.001
    assert manifest["preprocessing"]["position_filter"]["accuracy_rejected"] == 1


def test_manifest_contract_rejects_unsafe_file_path() -> None:
    from gcs_pipeline.contracts import validate_session_manifest_v1

    manifest = {
        "schema_version": "1.0.0", "session_id": "fixture",
        "source_type": "sensor_logger_directory", "platform_type": "smartphone_proxy_uav", "status": "ready",
        "time": {"basis": "utc_unix_ns", "start_ns": 1, "end_ns": 2, "sync_quality": "unknown"},
        "coordinates": {"local": "ENU", "unity_mapping": "x=east,y=up,z=north"},
        "files": [{"role": "telemetry", "path": "../telemetry.csv", "format": "csv", "sha256": "0" * 64}],
    }
    try:
        validate_session_manifest_v1(manifest)
    except ValueError as error:
        assert "safe package-relative" in str(error)
    else:
        raise AssertionError("unsafe file path was accepted")
