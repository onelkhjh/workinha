from datetime import datetime, timezone

import numpy as np
import pytest

from gcs_backend.detection import OnnxFireSmokeDetector, onnx_class_names


class FakeSession:
    def run(self, _outputs, _inputs):
        return [np.array([[[160, 192, 480, 448, 0.8, 0]]], dtype=np.float32)]


class BothClassesSession:
    def run(self, _outputs, _inputs):
        return [np.array([[
            [160, 192, 480, 448, 0.8, 0],
            [160, 192, 480, 448, 0.7, 1],
        ]], dtype=np.float32)]


class FakeMetadata:
    custom_metadata_map = {"names": "{0: 'smoke', 1: 'fire'}"}


class FakeMetadataSession:
    def get_modelmeta(self):
        return FakeMetadata()


def test_fire_smoke_model_metadata_preserves_class_id_order() -> None:
    assert onnx_class_names(FakeMetadataSession()) == ("smoke", "fire")


@pytest.mark.parametrize(
    "raw_names",
    ["", "['smoke', 'fire']", "{1: 'smoke', 2: 'fire'}", "{0: 1}"],
)
def test_model_metadata_rejects_missing_or_unsafe_class_maps(raw_names: str) -> None:
    metadata = type("Metadata", (), {"custom_metadata_map": {"names": raw_names}})()
    session = type("Session", (), {"get_modelmeta": lambda self: metadata})()
    with pytest.raises(RuntimeError):
        onnx_class_names(session)


def test_fire_smoke_detector_maps_nms_free_output() -> None:
    detector = OnnxFireSmokeDetector.__new__(OnnxFireSmokeDetector)
    detector.confidence_threshold = 0.25
    detector.input_size = 640
    detector.classes = detector.expected_classes
    detector.input_name = "images"
    detector.session = FakeSession()
    frame = np.zeros((100, 200, 3), dtype=np.uint8)

    message = detector.message(1, datetime(2026, 7, 1, tzinfo=timezone.utc), 0.9, frame)
    detected = message["payload"]["objects"][0]

    assert detected["class_name"] == "smoke"
    assert detected["confidence"] == 0.8
    assert detected["bounding_box"] == {
        "x": 0.25, "y": 0.1, "width": 0.5, "height": 0.8,
    }


def test_fire_smoke_detector_maps_both_model_class_ids() -> None:
    detector = OnnxFireSmokeDetector.__new__(OnnxFireSmokeDetector)
    detector.confidence_threshold = 0.25
    detector.input_size = 640
    detector.classes = detector.expected_classes
    detector.input_name = "images"
    detector.session = BothClassesSession()
    frame = np.zeros((100, 200, 3), dtype=np.uint8)

    message = detector.message(1, datetime(2026, 7, 1, tzinfo=timezone.utc), 0.9, frame)

    assert [item["class_name"] for item in message["payload"]["objects"]] == [
        "smoke", "fire",
    ]
