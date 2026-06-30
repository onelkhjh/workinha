from __future__ import annotations

from datetime import datetime
from pathlib import Path
from time import perf_counter

import cv2
import numpy as np
import onnxruntime as ort

from .confidence import adjust_confidence
from .contracts import envelope, iso_z


class MockDetector:
    def message(self, frame_id: int, timestamp: datetime, stability: float) -> dict:
        quality = round(0.82 - 0.08 * (frame_id % 3), 3)
        specs = [("fire", 0.88, {"x": 0.38, "y": 0.30, "width": 0.16, "height": 0.22})]
        if frame_id >= 2:
            specs.append(("person", 0.91, {"x": 0.58, "y": 0.34, "width": 0.08, "height": 0.29}))
        objects = []
        for number, (name, raw, box) in enumerate(specs, 1):
            result = adjust_confidence(raw, stability, quality)
            objects.append({
                "object_id": f"track-{name}-01",
                "class_name": name,
                "confidence": raw,
                "adjusted_confidence": result.adjusted,
                "confidence_factors": {"stability_index": stability, "image_quality": quality},
                "bounding_box": box,
                "selected": False,
            })
        return envelope("detections", f"det-{frame_id:06d}", timestamp, {
            "frame_id": frame_id,
            "frame_timestamp": iso_z(timestamp),
            "frame_width": 1280,
            "frame_height": 720,
            "detector": {"mode": "mock", "supported_classes": ["fire", "person"]},
            "objects": objects,
        })


class OnnxSmokeDetector:
    """CPU inference for the Pyronear YOLO11s early-smoke ONNX model."""

    def __init__(
        self,
        model_path: Path,
        confidence_threshold: float = 0.20,
        iou_threshold: float = 0.01,
        input_size: int = 1024,
    ) -> None:
        if not model_path.is_file():
            raise FileNotFoundError(f"ONNX model not found: {model_path}")
        if not 0.0 <= confidence_threshold <= 1.0:
            raise ValueError("confidence_threshold must be between 0 and 1")
        self.model_path = model_path.resolve()
        self.confidence_threshold = confidence_threshold
        self.iou_threshold = iou_threshold
        self.input_size = input_size
        self.session = ort.InferenceSession(
            str(self.model_path), providers=["CPUExecutionProvider"]
        )
        self.input_name = self.session.get_inputs()[0].name

    @staticmethod
    def image_quality(frame: np.ndarray) -> float:
        gray = cv2.cvtColor(frame, cv2.COLOR_BGR2GRAY)
        sharpness = float(cv2.Laplacian(gray, cv2.CV_64F).var())
        return round(max(0.0, min(1.0, sharpness / 500.0)), 3)

    def _preprocess(self, frame: np.ndarray) -> np.ndarray:
        resized = cv2.resize(frame, (self.input_size, self.input_size))
        rgb = cv2.cvtColor(resized, cv2.COLOR_BGR2RGB)
        return rgb.transpose(2, 0, 1)[None].astype(np.float32) / 255.0

    def message(
        self, frame_id: int, timestamp: datetime, stability: float, frame: np.ndarray
    ) -> dict:
        if frame.size == 0:
            raise ValueError("frame must not be empty")
        quality = self.image_quality(frame)
        started = perf_counter()
        output = self.session.run(None, {self.input_name: self._preprocess(frame)})[0]
        inference_ms = round((perf_counter() - started) * 1000.0, 2)
        if output.ndim != 3 or output.shape[1] != 5:
            raise RuntimeError(f"unexpected ONNX output shape: {output.shape}")

        candidates = output[0].T
        boxes_xywh: list[list[float]] = []
        scores: list[float] = []
        for center_x, center_y, width, height, score in candidates:
            confidence = float(score)
            if confidence < self.confidence_threshold:
                continue
            boxes_xywh.append(
                [
                    float(center_x - width / 2),
                    float(center_y - height / 2),
                    float(width),
                    float(height),
                ]
            )
            scores.append(confidence)

        selected = cv2.dnn.NMSBoxes(
            boxes_xywh, scores, self.confidence_threshold, self.iou_threshold
        )
        selected_indices = [int(index) for index in selected] if len(selected) else []
        objects = []
        for number, index in enumerate(selected_indices, 1):
            x, y, width, height = boxes_xywh[index]
            raw = scores[index]
            adjusted = adjust_confidence(raw, stability, quality)
            size = float(self.input_size)
            x_normalized = max(0.0, min(1.0, x / size))
            y_normalized = max(0.0, min(1.0, y / size))
            width_normalized = max(0.0, min(1.0 - x_normalized, width / size))
            height_normalized = max(0.0, min(1.0 - y_normalized, height / size))
            objects.append(
                {
                    "object_id": f"frame-{frame_id}-smoke-{number}",
                    "class_name": "smoke",
                    "confidence": round(raw, 3),
                    "adjusted_confidence": adjusted.adjusted,
                    "confidence_factors": {
                        "stability_index": stability,
                        "image_quality": quality,
                    },
                    "bounding_box": {
                        "x": round(x_normalized, 5),
                        "y": round(y_normalized, 5),
                        "width": round(width_normalized, 5),
                        "height": round(height_normalized, 5),
                    },
                    "selected": False,
                }
            )

        height, width = frame.shape[:2]
        return envelope(
            "detections",
            f"det-{frame_id:06d}",
            timestamp,
            {
                "frame_id": frame_id,
                "frame_timestamp": iso_z(timestamp),
                "frame_width": width,
                "frame_height": height,
                "detector": {
                    "mode": "onnx",
                    "model": "pyronear/yolo11s_sensitive-detector_v1.0.0",
                    "target_class": "smoke",
                    "supported_classes": ["smoke"],
                    "confidence_threshold": self.confidence_threshold,
                    "inference_ms": inference_ms,
                },
                "objects": objects,
            },
        )
