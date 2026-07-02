from __future__ import annotations

from time import perf_counter

import cv2
import numpy as np

from .confidence import adjust_confidence
from .detection import OnnxSmokeDetector


class GroundingDinoBuildingDetector:
    """Open-vocabulary building detector backed by Grounding DINO."""

    DEFAULT_REVISION = "e95baf97813aa3b7ac652323ffca8f3e6c0d308d"

    def __init__(
        self,
        model_id: str = "IDEA-Research/grounding-dino-tiny",
        revision: str = DEFAULT_REVISION,
        confidence_threshold: float = 0.40,
        text_threshold: float = 0.25,
        iou_threshold: float = 0.50,
    ) -> None:
        from transformers import AutoModelForZeroShotObjectDetection, AutoProcessor

        self.model_id = model_id
        self.revision = revision
        self.confidence_threshold = confidence_threshold
        self.text_threshold = text_threshold
        self.iou_threshold = iou_threshold
        self.processor = AutoProcessor.from_pretrained(model_id, revision=revision)
        self.model = AutoModelForZeroShotObjectDetection.from_pretrained(
            model_id, revision=revision
        ).to("cpu")
        self.model.eval()

    def detect(self, frame: np.ndarray, stability: float = 0.90) -> tuple[list[dict], dict]:
        import torch
        from PIL import Image

        if frame.size == 0:
            raise ValueError("frame must not be empty")
        image = Image.fromarray(cv2.cvtColor(frame, cv2.COLOR_BGR2RGB))
        inputs = self.processor(images=image, text=[["building"]], return_tensors="pt")
        started = perf_counter()
        with torch.no_grad():
            outputs = self.model(**inputs)
        result = self.processor.post_process_grounded_object_detection(
            outputs,
            inputs.input_ids,
            threshold=self.confidence_threshold,
            text_threshold=self.text_threshold,
            target_sizes=[image.size[::-1]],
        )[0]
        inference_ms = round((perf_counter() - started) * 1000.0, 2)

        boxes_xywh: list[list[float]] = []
        scores: list[float] = []
        for box, score in zip(result["boxes"], result["scores"]):
            x1, y1, x2, y2 = (float(value) for value in box.tolist())
            boxes_xywh.append([x1, y1, x2 - x1, y2 - y1])
            scores.append(float(score.item()))
        selected = cv2.dnn.NMSBoxes(
            boxes_xywh, scores, self.confidence_threshold, self.iou_threshold
        )

        height, width = frame.shape[:2]
        quality = OnnxSmokeDetector.image_quality(frame)
        objects = []
        for number, index in enumerate((int(value) for value in selected), 1):
            x, y, box_width, box_height = boxes_xywh[index]
            raw = scores[index]
            adjusted = adjust_confidence(raw, stability, quality)
            objects.append({
                "object_id": f"frame-0-building-grounding-{number}",
                "class_name": "building",
                "confidence": round(raw, 3),
                "adjusted_confidence": adjusted.adjusted,
                "confidence_factors": {
                    "stability_index": stability,
                    "image_quality": quality,
                },
                "bounding_box": {
                    "x": round(max(0.0, x) / width, 5),
                    "y": round(max(0.0, y) / height, 5),
                    "width": round(min(box_width, width - max(0.0, x)) / width, 5),
                    "height": round(min(box_height, height - max(0.0, y)) / height, 5),
                },
                "selected": False,
                "source_model": self.model_id,
            })
        metadata = {
            "model": self.model_id,
            "revision": self.revision,
            "supported_classes": ["building"],
            "confidence_threshold": self.confidence_threshold,
            "text_threshold": self.text_threshold,
            "inference_ms": inference_ms,
            "detections": len(objects),
        }
        return objects, metadata
