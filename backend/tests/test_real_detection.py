from datetime import datetime, timezone
from pathlib import Path

import cv2
import pytest

from gcs_backend.detection import OnnxSmokeDetector

ROOT = Path(__file__).resolve().parents[2]
MODEL = ROOT / "models" / "pyronear-smoke" / "best.onnx"
VIDEO = ROOT / "samples" / "videos" / "demo.mp4"


@pytest.mark.skipif(not MODEL.is_file() or not VIDEO.is_file(), reason="local model/video absent")
def test_real_detector_emits_contract_without_fabricated_detection():
    capture = cv2.VideoCapture(str(VIDEO))
    ok, frame = capture.read()
    capture.release()
    assert ok
    detector = OnnxSmokeDetector(MODEL)
    message = detector.message(0, datetime(2026, 6, 28, tzinfo=timezone.utc), 0.9, frame)
    assert message["type"] == "detections"
    assert message["payload"]["detector"]["mode"] == "onnx"
    assert message["payload"]["detector"]["target_class"] == "smoke"
    assert message["payload"]["detector"]["inference_ms"] > 0
    assert isinstance(message["payload"]["objects"], list)
