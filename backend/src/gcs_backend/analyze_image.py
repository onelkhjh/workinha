from __future__ import annotations

import argparse
import json
from datetime import datetime, timezone
from pathlib import Path
from time import perf_counter

import cv2

from .detection import OnnxCocoDetector, OnnxFireSmokeDetector, OnnxSmokeDetector


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Run multi-model disaster-scene analysis")
    parser.add_argument("--image", type=Path, required=True)
    parser.add_argument("--coco-model", type=Path, required=True)
    parser.add_argument("--fire-smoke-model", type=Path, required=True)
    parser.add_argument(
        "--early-smoke-model",
        type=Path,
        help="Optional Pyronear model used only to recheck low-confidence smoke",
    )
    parser.add_argument("--early-smoke-recheck-threshold", type=float, default=0.45)
    parser.add_argument("--world-model", type=Path)
    parser.add_argument("--grounding-dino-model")
    parser.add_argument(
        "--grounding-dino-revision",
        default="e95baf97813aa3b7ac652323ffca8f3e6c0d308d",
    )
    parser.add_argument("--output", type=Path)
    parser.add_argument("--confidence", type=float, default=0.25)
    parser.add_argument("--world-confidence", type=float, default=0.05)
    parser.add_argument("--building-confidence", type=float, default=0.40)
    parser.add_argument("--stability", type=float, default=0.90)
    return parser.parse_args()


def _world_objects(model_path: Path, frame, confidence: float) -> tuple[list[dict], dict]:
    from ultralytics import YOLO

    started = perf_counter()
    model = YOLO(str(model_path))
    result = model.predict(frame, imgsz=640, conf=confidence, device="cpu", verbose=False)[0]
    elapsed = round((perf_counter() - started) * 1000.0, 2)
    height, width = frame.shape[:2]
    objects = []
    for number, box in enumerate(result.boxes, 1):
        class_name = model.names[int(box.cls.item())]
        if class_name != "building":
            continue
        x1, y1, x2, y2 = (float(value) for value in box.xyxy[0].tolist())
        objects.append({
            "object_id": f"frame-0-building-{number}",
            "class_name": "building",
            "confidence": round(float(box.conf.item()), 3),
            "adjusted_confidence": round(float(box.conf.item()), 3),
            "confidence_factors": {"stability_index": None, "image_quality": None},
            "bounding_box": {
                "x": round(x1 / width, 5), "y": round(y1 / height, 5),
                "width": round((x2 - x1) / width, 5),
                "height": round((y2 - y1) / height, 5),
            },
            "selected": False,
            "source_model": "yolov8s-worldv2",
        })
    return objects, {
        "model": "ultralytics/yolov8s-worldv2",
        "supported_classes": ["building", "fire", "smoke"],
        "confidence_threshold": confidence,
        "inference_ms": elapsed,
        "detections": len(objects),
    }


def should_recheck_early_smoke(objects: list[dict], threshold: float) -> bool:
    """Recheck only smoke that the primary hazard model found with weak evidence."""
    smoke_confidences = [
        float(item["adjusted_confidence"])
        for item in objects
        if item.get("class_name") == "smoke"
    ]
    return bool(smoke_confidences) and max(smoke_confidences) < threshold


def _box_iou(left: dict, right: dict) -> float:
    lx2, ly2 = left["x"] + left["width"], left["y"] + left["height"]
    rx2, ry2 = right["x"] + right["width"], right["y"] + right["height"]
    intersection = max(0.0, min(lx2, rx2) - max(left["x"], right["x"])) * max(
        0.0, min(ly2, ry2) - max(left["y"], right["y"])
    )
    union = left["width"] * left["height"] + right["width"] * right["height"] - intersection
    return intersection / union if union > 0 else 0.0


def merge_recheck_objects(primary: list[dict], recheck: list[dict]) -> list[dict]:
    """Merge Pyronear confirmations without emitting duplicate smoke boxes."""
    merged = list(primary)
    for candidate in recheck:
        duplicate_index = next(
            (
                index
                for index, current in enumerate(merged)
                if current.get("class_name") == candidate.get("class_name") == "smoke"
                and _box_iou(current["bounding_box"], candidate["bounding_box"]) >= 0.5
            ),
            None,
        )
        if duplicate_index is None:
            merged.append(candidate)
        elif candidate["adjusted_confidence"] > merged[duplicate_index]["adjusted_confidence"]:
            merged[duplicate_index] = candidate
    return merged


def main() -> None:
    args = parse_args()
    frame = cv2.imread(str(args.image))
    if frame is None:
        raise SystemExit(f"cannot open image: {args.image}")
    now = datetime.now(timezone.utc)
    components = []
    objects = []
    for detector in (
        OnnxCocoDetector(args.coco_model, args.confidence),
        OnnxFireSmokeDetector(args.fire_smoke_model, args.confidence),
    ):
        message = detector.message(0, now, args.stability, frame)
        payload = message["payload"]
        component = payload["detector"] | {"detections": len(payload["objects"])}
        components.append(component)
        for item in payload["objects"]:
            item.setdefault("source_model", component["model"])
            objects.append(item)
    if args.early_smoke_model and should_recheck_early_smoke(
        objects, args.early_smoke_recheck_threshold
    ):
        detector = OnnxSmokeDetector(args.early_smoke_model, 0.20)
        message = detector.message(0, now, args.stability, frame)
        payload = message["payload"]
        component = payload["detector"] | {
            "detections": len(payload["objects"]),
            "role": "low-confidence-smoke-recheck",
        }
        components.append(component)
        for item in payload["objects"]:
            item.setdefault("source_model", component["model"])
        objects = merge_recheck_objects(objects, payload["objects"])
    if args.world_model:
        world_objects, component = _world_objects(
            args.world_model, frame, args.world_confidence
        )
        objects.extend(world_objects)
        components.append(component)
    if args.grounding_dino_model:
        from .grounding import GroundingDinoBuildingDetector

        building_detector = GroundingDinoBuildingDetector(
            model_id=args.grounding_dino_model,
            revision=args.grounding_dino_revision,
            confidence_threshold=args.building_confidence,
        )
        building_objects, component = building_detector.detect(frame, args.stability)
        objects.extend(building_objects)
        components.append(component)

    summary = {
        name: sum(item["class_name"] == name for item in objects)
        for name in ("building", "fire", "smoke", "person", "car")
    }
    payload = {
        "schema_version": "1.0",
        "type": "multi_model_analysis",
        "timestamp": now.isoformat().replace("+00:00", "Z"),
        "image": {"path": str(args.image), "width": frame.shape[1], "height": frame.shape[0]},
        "summary": summary,
        "detectors": components,
        "objects": objects,
        "limitations": [
            "A zero detection does not prove that an object or hazard is absent.",
            "Building detection uses an open-vocabulary model and requires scene-specific validation.",
            "This output must not replace disaster-response decisions.",
        ],
    }
    if args.output:
        colors = {"building": (255, 160, 0), "fire": (0, 0, 255), "smoke": (120, 120, 120)}
        height, width = frame.shape[:2]
        for item in objects:
            box = item["bounding_box"]
            x1, y1 = int(box["x"] * width), int(box["y"] * height)
            x2 = int((box["x"] + box["width"]) * width)
            y2 = int((box["y"] + box["height"]) * height)
            color = colors.get(item["class_name"], (0, 200, 0))
            cv2.rectangle(frame, (x1, y1), (x2, y2), color, 2)
            label = f'{item["class_name"]} {item["confidence"]:.2f}'
            cv2.putText(frame, label, (x1, max(30, y1 - 8)), cv2.FONT_HERSHEY_SIMPLEX, 0.9, color, 2)
        args.output.parent.mkdir(parents=True, exist_ok=True)
        cv2.imwrite(str(args.output), frame)
    print(json.dumps(payload, ensure_ascii=False))


if __name__ == "__main__":
    main()
