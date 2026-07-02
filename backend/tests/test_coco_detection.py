from datetime import datetime, timezone

import numpy as np

from gcs_backend.detection import COCO_CLASSES, OnnxCocoDetector


class FakeSession:
    def run(self, _outputs, _inputs):
        output = np.zeros((1, 4 + len(COCO_CLASSES), 1), dtype=np.float32)
        output[0, :4, 0] = [320, 320, 128, 256]
        output[0, 4, 0] = 0.9
        return [output]


def test_coco_detector_maps_person_box_to_contract() -> None:
    detector = OnnxCocoDetector.__new__(OnnxCocoDetector)
    detector.confidence_threshold = 0.25
    detector.iou_threshold = 0.45
    detector.input_size = 640
    detector.input_name = "images"
    detector.session = FakeSession()
    frame = np.zeros((100, 200, 3), dtype=np.uint8)

    message = detector.message(7, datetime(2026, 6, 30, tzinfo=timezone.utc), 0.9, frame)

    assert message["payload"]["detector"]["model"] == "ultralytics/yolo11n-coco"
    assert len(message["payload"]["objects"]) == 1
    detected = message["payload"]["objects"][0]
    assert detected["class_name"] == "person"
    assert detected["confidence"] == 0.9
    assert detected["bounding_box"] == {
        "x": 0.4,
        "y": 0.1,
        "width": 0.2,
        "height": 0.8,
    }
