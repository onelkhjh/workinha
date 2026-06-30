from datetime import datetime, timedelta, timezone

import pytest

from gcs_backend.confidence import adjust_confidence
from gcs_backend.detection import MockDetector
from gcs_backend.incidents import IncidentTracker
from gcs_backend.telemetry import TelemetryGenerator

NOW = datetime(2026, 6, 28, tzinfo=timezone.utc)


def test_telemetry_is_deterministic_and_bounded():
    generator = TelemetryGenerator()
    assert generator.message(10, NOW) == generator.message(10, NOW)
    payload = generator.message(10, NOW)["payload"]
    assert 0 <= payload["stability_index"] <= 1
    assert 0 <= payload["battery_level"] <= 1


def test_confidence_decreases_with_quality_and_stability():
    good = adjust_confidence(0.9, 1.0, 1.0).adjusted
    poor = adjust_confidence(0.9, 0.2, 0.3).adjusted
    assert good == 0.9
    assert poor < good
    with pytest.raises(ValueError):
        adjust_confidence(1.1, 1.0, 1.0)


def test_incident_promotes_and_emits_traceable_evidence():
    detector = MockDetector()
    tracker = IncidentTracker()
    first = detector.message(0, NOW, 0.9)
    first_incident = tracker.update(NOW, first["payload"]["objects"], 0)[0]
    second_time = NOW + timedelta(seconds=1)
    second = detector.message(2, second_time, 0.9)
    active = tracker.update(second_time, second["payload"]["objects"], 1)[0]
    assert first_incident["payload"]["status"] == "candidate"
    assert active["payload"]["status"] == "active"
    assert active["payload"]["duration_seconds"] == 1.0
    assert active["payload"]["risk_rule_version"] == "1.2"
    assert {e["kind"] for e in active["payload"]["evidence"]} == {
        "duration", "adjusted_confidence", "area_trend",
        "nearby_person_count", "flight_instability"
    }


def test_incident_resolves_after_detection_gap():
    detector = MockDetector()
    tracker = IncidentTracker(miss_timeout_seconds=2.0)
    first = detector.message(0, NOW, 0.9)
    tracker.update(NOW, first["payload"]["objects"], 0)
    second_time = NOW + timedelta(seconds=1)
    second = detector.message(2, second_time, 0.9)
    tracker.update(second_time, second["payload"]["objects"], 1)
    assert tracker.update(NOW + timedelta(seconds=2), [], 2) == []
    closed = tracker.update(NOW + timedelta(seconds=3), [], 3)
    assert closed[0]["payload"]["status"] == "resolved"


def test_single_frame_candidate_is_dismissed():
    detector = MockDetector()
    tracker = IncidentTracker(miss_timeout_seconds=1.0)
    first = detector.message(0, NOW, 0.9)
    tracker.update(NOW, first["payload"]["objects"], 0)
    closed = tracker.update(NOW + timedelta(seconds=1), [], 1)
    assert closed[0]["payload"]["status"] == "dismissed"


def test_spatially_separate_smoke_creates_distinct_incidents():
    tracker = IncidentTracker(center_distance_threshold=0.1)
    base = {
        "class_name": "smoke", "confidence": 0.8, "adjusted_confidence": 0.7,
        "confidence_factors": {"stability_index": 0.9, "image_quality": 0.8},
    }
    left = {**base, "object_id": "left", "bounding_box": {"x": 0.1, "y": 0.1, "width": 0.1, "height": 0.1}}
    right = {**base, "object_id": "right", "bounding_box": {"x": 0.8, "y": 0.8, "width": 0.1, "height": 0.1}}
    events = tracker.update(NOW, [left, right], 0, {"smoke"})
    assert len(events) == 2
    assert len({event["payload"]["incident_id"] for event in events}) == 2
    assert all(
        next(e for e in event["payload"]["evidence"] if e["kind"] == "nearby_person_count")["value"] is None
        for event in events
    )
