from __future__ import annotations

import ast
from datetime import datetime
from pathlib import Path
from time import perf_counter

import cv2
import numpy as np
import onnxruntime as ort

from .confidence import adjust_confidence
from .contracts import envelope, iso_z


COCO_CLASSES = (
    "person", "bicycle", "car", "motorcycle", "airplane", "bus", "train", "truck",
    "boat", "traffic light", "fire hydrant", "stop sign", "parking meter", "bench",
    "bird", "cat", "dog", "horse", "sheep", "cow", "elephant", "bear", "zebra",
    "giraffe", "backpack", "umbrella", "handbag", "tie", "suitcase", "frisbee",
    "skis", "snowboard", "sports ball", "kite", "baseball bat", "baseball glove",
    "skateboard", "surfboard", "tennis racket", "bottle", "wine glass", "cup", "fork",
    "knife", "spoon", "bowl", "banana", "apple", "sandwich", "orange", "broccoli",
    "carrot", "hot dog", "pizza", "donut", "cake", "chair", "couch", "potted plant",
    "bed", "dining table", "toilet", "tv", "laptop", "mouse", "remote", "keyboard",
    "cell phone", "microwave", "oven", "toaster", "sink", "refrigerator", "book",
    "clock", "vase", "scissors", "teddy bear", "hair drier", "toothbrush",
)


def onnx_class_names(session: ort.InferenceSession) -> tuple[str, ...]:
    """Return an ONNX model's ordered class names, failing closed on bad metadata."""
    raw_names = session.get_modelmeta().custom_metadata_map.get("names")
    if not raw_names:
        raise RuntimeError("ONNX model metadata is missing ordered class names")
    try:
        names = ast.literal_eval(raw_names)
    except (SyntaxError, ValueError) as exc:
        raise RuntimeError("ONNX model metadata contains invalid class names") from exc
    if not isinstance(names, dict) or set(names) != set(range(len(names))):
        raise RuntimeError("ONNX model class IDs must be contiguous and start at zero")
    if not all(isinstance(names[index], str) for index in range(len(names))):
        raise RuntimeError("ONNX model class names must be strings")
    return tuple(names[index] for index in range(len(names)))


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


class OnnxCocoDetector:
    """CPU inference for a YOLO11 COCO detection ONNX model."""

    def __init__(
        self,
        model_path: Path,
        confidence_threshold: float = 0.25,
        iou_threshold: float = 0.45,
        input_size: int = 640,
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

    def _preprocess(self, frame: np.ndarray) -> tuple[np.ndarray, float, float, float]:
        height, width = frame.shape[:2]
        scale = min(self.input_size / width, self.input_size / height)
        resized_width, resized_height = round(width * scale), round(height * scale)
        resized = cv2.resize(frame, (resized_width, resized_height))
        pad_x = (self.input_size - resized_width) / 2
        pad_y = (self.input_size - resized_height) / 2
        left, top = round(pad_x - 0.1), round(pad_y - 0.1)
        right = self.input_size - resized_width - left
        bottom = self.input_size - resized_height - top
        padded = cv2.copyMakeBorder(
            resized, top, bottom, left, right, cv2.BORDER_CONSTANT, value=(114, 114, 114)
        )
        rgb = cv2.cvtColor(padded, cv2.COLOR_BGR2RGB)
        tensor = rgb.transpose(2, 0, 1)[None].astype(np.float32) / 255.0
        return tensor, scale, float(left), float(top)

    def message(
        self, frame_id: int, timestamp: datetime, stability: float, frame: np.ndarray
    ) -> dict:
        if frame.size == 0:
            raise ValueError("frame must not be empty")
        quality = OnnxSmokeDetector.image_quality(frame)
        tensor, scale, pad_x, pad_y = self._preprocess(frame)
        started = perf_counter()
        output = self.session.run(None, {self.input_name: tensor})[0]
        inference_ms = round((perf_counter() - started) * 1000.0, 2)
        if output.ndim != 3 or output.shape[1] != 4 + len(COCO_CLASSES):
            raise RuntimeError(f"unexpected ONNX output shape: {output.shape}")

        boxes: list[list[float]] = []
        scores: list[float] = []
        class_ids: list[int] = []
        for candidate in output[0].T:
            class_id = int(np.argmax(candidate[4:]))
            confidence = float(candidate[4 + class_id])
            if confidence < self.confidence_threshold:
                continue
            center_x, center_y, width, height = map(float, candidate[:4])
            boxes.append([center_x - width / 2, center_y - height / 2, width, height])
            scores.append(confidence)
            class_ids.append(class_id)

        selected_indices: list[int] = []
        for class_id in sorted(set(class_ids)):
            indices = [i for i, value in enumerate(class_ids) if value == class_id]
            class_boxes = [boxes[i] for i in indices]
            class_scores = [scores[i] for i in indices]
            selected = cv2.dnn.NMSBoxes(
                class_boxes, class_scores, self.confidence_threshold, self.iou_threshold
            )
            selected_indices.extend(indices[int(index)] for index in selected)
        selected_indices.sort(key=lambda index: scores[index], reverse=True)

        frame_height, frame_width = frame.shape[:2]
        objects = []
        for number, index in enumerate(selected_indices, 1):
            x, y, width, height = boxes[index]
            x1 = max(0.0, min(float(frame_width), (x - pad_x) / scale))
            y1 = max(0.0, min(float(frame_height), (y - pad_y) / scale))
            x2 = max(x1, min(float(frame_width), (x + width - pad_x) / scale))
            y2 = max(y1, min(float(frame_height), (y + height - pad_y) / scale))
            raw = scores[index]
            adjusted = adjust_confidence(raw, stability, quality)
            class_name = COCO_CLASSES[class_ids[index]]
            objects.append({
                "object_id": f"frame-{frame_id}-{class_name.replace(' ', '-')}-{number}",
                "class_name": class_name,
                "confidence": round(raw, 3),
                "adjusted_confidence": adjusted.adjusted,
                "confidence_factors": {
                    "stability_index": stability,
                    "image_quality": quality,
                },
                "bounding_box": {
                    "x": round(x1 / frame_width, 5),
                    "y": round(y1 / frame_height, 5),
                    "width": round((x2 - x1) / frame_width, 5),
                    "height": round((y2 - y1) / frame_height, 5),
                },
                "selected": False,
            })

        return envelope("detections", f"det-{frame_id:06d}", timestamp, {
            "frame_id": frame_id,
            "frame_timestamp": iso_z(timestamp),
            "frame_width": frame_width,
            "frame_height": frame_height,
            "detector": {
                "mode": "onnx",
                "model": "ultralytics/yolo11n-coco",
                "supported_classes": list(COCO_CLASSES),
                "confidence_threshold": self.confidence_threshold,
                "inference_ms": inference_ms,
            },
            "objects": objects,
        })


class OnnxFireSmokeDetector:
    """CPU inference for an end-to-end fire/smoke ONNX detector."""

    expected_classes = ("smoke", "fire")

    def __init__(self, model_path: Path, confidence_threshold: float = 0.25) -> None:
        if not model_path.is_file():
            raise FileNotFoundError(f"ONNX model not found: {model_path}")
        self.model_path = model_path.resolve()
        self.confidence_threshold = confidence_threshold
        self.input_size = 640
        self.session = ort.InferenceSession(
            str(self.model_path), providers=["CPUExecutionProvider"]
        )
        self.classes = onnx_class_names(self.session)
        if self.classes != self.expected_classes:
            raise RuntimeError(
                "unexpected fire/smoke ONNX classes: "
                f"expected {self.expected_classes}, got {self.classes}"
            )
        self.input_name = self.session.get_inputs()[0].name

    def message(
        self, frame_id: int, timestamp: datetime, stability: float, frame: np.ndarray
    ) -> dict:
        if frame.size == 0:
            raise ValueError("frame must not be empty")
        helper = OnnxCocoDetector.__new__(OnnxCocoDetector)
        helper.input_size = self.input_size
        tensor, scale, pad_x, pad_y = helper._preprocess(frame)
        quality = OnnxSmokeDetector.image_quality(frame)
        started = perf_counter()
        output = self.session.run(None, {self.input_name: tensor})[0]
        inference_ms = round((perf_counter() - started) * 1000.0, 2)
        if output.ndim != 3 or output.shape[2] != 6:
            raise RuntimeError(f"unexpected ONNX output shape: {output.shape}")

        frame_height, frame_width = frame.shape[:2]
        objects = []
        for number, (x1, y1, x2, y2, score, class_id_raw) in enumerate(output[0], 1):
            confidence = float(score)
            class_id = int(class_id_raw)
            if confidence < self.confidence_threshold or class_id not in range(len(self.classes)):
                continue
            left = max(0.0, min(float(frame_width), (float(x1) - pad_x) / scale))
            top = max(0.0, min(float(frame_height), (float(y1) - pad_y) / scale))
            right = max(left, min(float(frame_width), (float(x2) - pad_x) / scale))
            bottom = max(top, min(float(frame_height), (float(y2) - pad_y) / scale))
            adjusted = adjust_confidence(confidence, stability, quality)
            class_name = self.classes[class_id]
            objects.append({
                "object_id": f"frame-{frame_id}-{class_name}-hazard-{number}",
                "class_name": class_name,
                "confidence": round(confidence, 3),
                "adjusted_confidence": adjusted.adjusted,
                "confidence_factors": {
                    "stability_index": stability,
                    "image_quality": quality,
                },
                "bounding_box": {
                    "x": round(left / frame_width, 5),
                    "y": round(top / frame_height, 5),
                    "width": round((right - left) / frame_width, 5),
                    "height": round((bottom - top) / frame_height, 5),
                },
                "selected": False,
                "source_model": "fire-smoke-yolo26n",
            })

        return envelope("detections", f"hazard-{frame_id:06d}", timestamp, {
            "frame_id": frame_id,
            "frame_timestamp": iso_z(timestamp),
            "frame_width": frame_width,
            "frame_height": frame_height,
            "detector": {
                "mode": "onnx",
                "model": "DarshanM0di/fireandsmoke",
                "supported_classes": list(self.classes),
                "confidence_threshold": self.confidence_threshold,
                "inference_ms": inference_ms,
            },
            "objects": objects,
        })
