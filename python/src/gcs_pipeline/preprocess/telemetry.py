from __future__ import annotations

import bisect
import csv
import hashlib
import json
import math
from dataclasses import dataclass
from pathlib import Path
from typing import Callable, Sequence, TypeVar

from gcs_pipeline.contracts import validate_session_manifest_v1
from gcs_pipeline.preprocess.coordinates import geodetic_to_enu, geodetic_to_epsg5186


T = TypeVar("T")


@dataclass(frozen=True)
class TimedValue:
    timestamp_ns: int
    values: tuple[float, ...]


def _sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def _find_file(root: Path, aliases: set[str]) -> Path | None:
    by_name = {path.name.casefold(): path for path in root.rglob("*.csv")}
    return next((by_name[name] for name in aliases if name in by_name), None)


def _read_timed_values(path: Path, fields: Sequence[str]) -> list[TimedValue]:
    samples: list[TimedValue] = []
    with path.open("r", encoding="utf-8-sig", newline="") as stream:
        reader = csv.DictReader(stream)
        missing = (set(fields) | {"time"}) - set(reader.fieldnames or [])
        if missing:
            raise ValueError(f"{path.name} is missing columns: {', '.join(sorted(missing))}")
        for row_number, row in enumerate(reader, start=2):
            try:
                timestamp_ns = int(row["time"])
                values = tuple(float(row[field]) for field in fields)
            except (TypeError, ValueError) as error:
                raise ValueError(f"{path.name}:{row_number} contains invalid numeric data") from error
            if all(math.isfinite(value) for value in values):
                samples.append(TimedValue(timestamp_ns, values))
    samples.sort(key=lambda item: item.timestamp_ns)
    deduplicated: list[TimedValue] = []
    for sample in samples:
        if deduplicated and sample.timestamp_ns == deduplicated[-1].timestamp_ns:
            deduplicated[-1] = sample
        else:
            deduplicated.append(sample)
    return deduplicated


def _linear(left: tuple[float, ...], right: tuple[float, ...], amount: float) -> tuple[float, ...]:
    return tuple(a + (b - a) * amount for a, b in zip(left, right, strict=True))


def _normalize_quaternion(values: tuple[float, ...]) -> tuple[float, ...] | None:
    norm = math.sqrt(sum(value * value for value in values))
    if norm < 1e-12:
        return None
    return tuple(value / norm for value in values)


def _slerp(left: tuple[float, ...], right: tuple[float, ...], amount: float) -> tuple[float, ...]:
    normalized_left = _normalize_quaternion(left)
    normalized_right = _normalize_quaternion(right)
    if normalized_left is None or normalized_right is None:
        return (math.nan,) * 4
    dot = sum(a * b for a, b in zip(normalized_left, normalized_right, strict=True))
    if dot < 0.0:
        normalized_right = tuple(-value for value in normalized_right)
        dot = -dot
    dot = min(1.0, max(-1.0, dot))
    if dot > 0.9995:
        interpolated = _linear(normalized_left, normalized_right, amount)
        return _normalize_quaternion(interpolated) or (math.nan,) * 4
    angle = math.acos(dot)
    sin_angle = math.sin(angle)
    left_weight = math.sin((1.0 - amount) * angle) / sin_angle
    right_weight = math.sin(amount * angle) / sin_angle
    return tuple(
        left_weight * a + right_weight * b
        for a, b in zip(normalized_left, normalized_right, strict=True)
    )


def _interpolate(
    samples: Sequence[TimedValue],
    timestamps: Sequence[int],
    target_ns: int,
    max_gap_ns: int,
    method: Callable[[tuple[float, ...], tuple[float, ...], float], tuple[float, ...]] = _linear,
) -> tuple[float, ...] | None:
    if not samples:
        return None
    index = bisect.bisect_left(timestamps, target_ns)
    if index < len(samples) and samples[index].timestamp_ns == target_ns:
        return samples[index].values
    if index == 0 or index == len(samples):
        return None
    left, right = samples[index - 1], samples[index]
    gap = right.timestamp_ns - left.timestamp_ns
    if gap <= 0 or gap > max_gap_ns:
        return None
    amount = (target_ns - left.timestamp_ns) / gap
    values = method(left.values, right.values, amount)
    if any(not math.isfinite(value) for value in values):
        return None
    return values


def _format(value: float | None) -> str:
    if value is None:
        return ""
    return format(value, ".9g")


def _filter_and_smooth_positions(
    samples: Sequence[TimedValue],
    max_horizontal_accuracy_m: float,
    max_speed_mps: float,
    median_window: int,
) -> tuple[list[TimedValue], dict[str, int | float | str]]:
    accuracy_filtered = [
        sample for sample in samples if sample.values[5] <= max_horizontal_accuracy_m
    ]
    accepted: list[TimedValue] = []
    speed_rejected = 0
    for sample in accuracy_filtered:
        if accepted:
            previous = accepted[-1]
            delta_seconds = (sample.timestamp_ns - previous.timestamp_ns) / 1_000_000_000
            distance_m = math.dist(previous.values[:3], sample.values[:3])
            if delta_seconds <= 0 or distance_m / delta_seconds > max_speed_mps:
                speed_rejected += 1
                continue
        accepted.append(sample)

    radius = median_window // 2
    smoothed: list[TimedValue] = []
    for index, sample in enumerate(accepted):
        window = accepted[max(0, index - radius) : min(len(accepted), index + radius + 1)]
        smoothed_values = tuple(
            float(sorted(item.values[dimension] for item in window)[len(window) // 2])
            for dimension in range(5)
        )
        smoothed.append(TimedValue(sample.timestamp_ns, (*smoothed_values, *sample.values[5:])))

    return smoothed, {
        "method": "horizontal_accuracy_then_speed_gate_then_centered_median",
        "input_samples": len(samples),
        "accuracy_rejected": len(samples) - len(accuracy_filtered),
        "speed_rejected": speed_rejected,
        "output_samples": len(smoothed),
        "max_horizontal_accuracy_m": max_horizontal_accuracy_m,
        "max_speed_mps": max_speed_mps,
        "median_window_samples": median_window,
    }


def preprocess_sensor_logger(
    source: Path,
    output_dir: Path,
    rate_hz: float = 20.0,
    max_horizontal_accuracy_m: float = 20.0,
    max_position_speed_mps: float = 12.0,
    position_median_window: int = 5,
) -> dict:
    """Normalize Sensor Logger CSV files and emit a Unity-friendly telemetry timeline."""

    if not math.isfinite(rate_hz) or rate_hz <= 0 or rate_hz > 200:
        raise ValueError("rate_hz must be greater than 0 and no more than 200")
    if not math.isfinite(max_horizontal_accuracy_m) or max_horizontal_accuracy_m <= 0:
        raise ValueError("max_horizontal_accuracy_m must be greater than 0")
    if not math.isfinite(max_position_speed_mps) or max_position_speed_mps <= 0:
        raise ValueError("max_position_speed_mps must be greater than 0")
    if position_median_window < 1 or position_median_window % 2 == 0:
        raise ValueError("position_median_window must be a positive odd number")
    source = source.expanduser().resolve()
    output_dir = output_dir.expanduser().resolve()
    if not source.is_dir():
        raise ValueError("Preprocessing currently requires an extracted Sensor Logger directory")

    files = {
        "location": _find_file(source, {"location.csv", "gps.csv"}),
        "orientation": _find_file(source, {"orientation.csv"}),
        "accelerometer": _find_file(source, {"accelerometer.csv"}),
        "gyroscope": _find_file(source, {"gyroscope.csv"}),
    }
    missing = [name for name, path in files.items() if path is None]
    if missing:
        raise ValueError(f"Required Sensor Logger files are missing: {', '.join(missing)}")

    location = _read_timed_values(
        files["location"],  # type: ignore[arg-type]
        ("latitude", "longitude", "altitude", "horizontalAccuracy", "verticalAccuracy"),
    )
    orientation_raw = _read_timed_values(
        files["orientation"],  # type: ignore[arg-type]
        ("qx", "qy", "qz", "qw"),
    )
    orientation = [
        TimedValue(sample.timestamp_ns, normalized)
        for sample in orientation_raw
        if (normalized := _normalize_quaternion(sample.values)) is not None
    ]
    accelerometer = _read_timed_values(files["accelerometer"], ("x", "y", "z"))  # type: ignore[arg-type]
    gyroscope = _read_timed_values(files["gyroscope"], ("x", "y", "z"))  # type: ignore[arg-type]
    if not location:
        raise ValueError("Location.csv has no finite location samples")

    provisional_latitude, provisional_longitude, provisional_altitude = location[0].values[:3]
    enu_location = [
        TimedValue(
            sample.timestamp_ns,
            (
                *geodetic_to_enu(
                    *sample.values[:3],
                    provisional_latitude,
                    provisional_longitude,
                    provisional_altitude,
                ),
                *geodetic_to_epsg5186(sample.values[0], sample.values[1]),
                *sample.values[3:],
            ),
        )
        for sample in location
    ]
    enu_location, position_filter = _filter_and_smooth_positions(
        enu_location,
        max_horizontal_accuracy_m,
        max_position_speed_mps,
        position_median_window,
    )
    if not enu_location:
        raise ValueError("Location.csv has no samples after configured position filtering")

    # A poor first GPS fix may be rejected above. Keep the canonical ENU origin attached to the
    # first usable (and smoothed) position instead of leaving the whole session displaced from a
    # discarded raw sample.
    first_position = enu_location[0]
    origin_east, origin_north, origin_up = first_position.values[:3]
    enu_location = [
        TimedValue(
            sample.timestamp_ns,
            (
                sample.values[0] - origin_east,
                sample.values[1] - origin_north,
                sample.values[2] - origin_up,
                *sample.values[3:],
            ),
        )
        for sample in enu_location
    ]
    origin_source = next(
        sample for sample in location if sample.timestamp_ns == first_position.timestamp_ns
    )
    origin_latitude, origin_longitude, origin_altitude = origin_source.values[:3]
    origin_easting, origin_northing = first_position.values[3:5]
    streams = [enu_location, orientation, accelerometer, gyroscope]
    start_ns = min(stream[0].timestamp_ns for stream in streams if stream)
    end_ns = max(stream[-1].timestamp_ns for stream in streams if stream)
    step_ns = round(1_000_000_000 / rate_hz)
    timeline = list(range(start_ns, end_ns + 1, step_ns))
    if timeline[-1] < end_ns:
        timeline.append(end_ns)

    timestamp_indexes = [[item.timestamp_ns for item in stream] for stream in streams]
    output_dir.mkdir(parents=True, exist_ok=True)
    telemetry_path = output_dir / "telemetry.csv"
    headers = [
        "timestamp_ns", "session_time_ns",
        "position_valid", "east_m", "north_m", "up_m",
        "unity_x_m", "unity_y_m", "unity_z_m",
        "epsg5186_easting_m", "epsg5186_northing_m",
        "horizontal_accuracy_m", "vertical_accuracy_m",
        "orientation_valid", "qx", "qy", "qz", "qw", "orientation_quality",
        "accelerometer_valid", "accel_x_mps2", "accel_y_mps2", "accel_z_mps2",
        "gyroscope_valid", "gyro_x_radps", "gyro_y_radps", "gyro_z_radps",
    ]
    valid_counts = {"position": 0, "orientation": 0, "accelerometer": 0, "gyroscope": 0}
    with telemetry_path.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(headers)
        for timestamp_ns in timeline:
            position = _interpolate(enu_location, timestamp_indexes[0], timestamp_ns, 2_000_000_000)
            pose = _interpolate(orientation, timestamp_indexes[1], timestamp_ns, 250_000_000, _slerp)
            acceleration = _interpolate(accelerometer, timestamp_indexes[2], timestamp_ns, 250_000_000)
            angular_velocity = _interpolate(gyroscope, timestamp_indexes[3], timestamp_ns, 250_000_000)
            valid_counts["position"] += position is not None
            valid_counts["orientation"] += pose is not None
            valid_counts["accelerometer"] += acceleration is not None
            valid_counts["gyroscope"] += angular_velocity is not None

            east, north, up, projected_easting, projected_northing, horizontal_accuracy, vertical_accuracy = position or (None,) * 7
            qx, qy, qz, qw = pose or (None,) * 4
            accel_x, accel_y, accel_z = acceleration or (None,) * 3
            gyro_x, gyro_y, gyro_z = angular_velocity or (None,) * 3
            writer.writerow(
                [
                    timestamp_ns,
                    timestamp_ns - start_ns,
                    int(position is not None),
                    _format(east), _format(north), _format(up),
                    _format(east), _format(up), _format(north),
                    _format(projected_easting), _format(projected_northing),
                    _format(horizontal_accuracy), _format(vertical_accuracy),
                    int(pose is not None),
                    _format(qx), _format(qy), _format(qz), _format(qw),
                    "source_frame_unverified" if pose is not None else "missing",
                    int(acceleration is not None),
                    _format(accel_x), _format(accel_y), _format(accel_z),
                    int(angular_velocity is not None),
                    _format(gyro_x), _format(gyro_y), _format(gyro_z),
                ]
            )

    metadata_path = _find_file(source, {"metadata.csv"})
    session_id = f"sensor-logger-{start_ns}"
    if metadata_path:
        with metadata_path.open("r", encoding="utf-8-sig", newline="") as stream:
            metadata_row = next(csv.DictReader(stream), {})
        epoch_ms = metadata_row.get("recording epoch time")
        if epoch_ms and epoch_ms.isdigit():
            session_id = f"sensor-logger-{epoch_ms}"

    warnings = [
        "Sensor Logger orientation frame semantics are not yet verified; quaternion values are normalized but not frame-converted."
    ]
    if position_filter["accuracy_rejected"] or position_filter["speed_rejected"]:
        warnings.append(
            "Position samples rejected by configured accuracy/speed filters; see preprocessing.position_filter."
        )
    manifest = {
        "schema_version": "1.0.0",
        "session_id": session_id,
        "source_type": "sensor_logger_directory",
        "platform_type": "smartphone_proxy_uav",
        "status": "preprocessed_with_warnings",
        "time": {"basis": "utc_unix_ns", "start_ns": start_ns, "end_ns": end_ns, "sync_quality": "unknown", "sync_error_ms": None},
        "coordinates": {
            "geodetic": "WGS84",
            "local": "ENU",
            "projected": "EPSG:5186",
            "origin_wgs84": {
                "latitude_deg": origin_latitude,
                "longitude_deg": origin_longitude,
                "altitude_m": origin_altitude,
                "altitude_reference": "unknown",
            },
            "origin_epsg5186": {
                "easting_m": origin_easting,
                "northing_m": origin_northing,
            },
            "unity_mapping": "x=east,y=up,z=north",
        },
        "telemetry": {
            "file": telemetry_path.name,
            "sha256": _sha256(telemetry_path),
            "rows": len(timeline),
            "rate_hz": rate_hz,
            "step_ns": step_ns,
            "max_interpolation_gap_ms": {"location": 2000, "orientation": 250, "imu": 250},
            "valid_rows": valid_counts,
        },
        "preprocessing": {"position_filter": position_filter},
        "privacy": {"contains_precise_gps": True, "commit_to_source_control": False},
        "files": [{"role": "telemetry", "path": telemetry_path.name, "format": "csv", "sha256": _sha256(telemetry_path)}],
        "warnings": warnings,
    }
    validate_session_manifest_v1(manifest)
    manifest_path = output_dir / "session-manifest.json"
    manifest_path.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return manifest
