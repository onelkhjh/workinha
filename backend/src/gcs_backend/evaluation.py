from __future__ import annotations

import argparse
import json
from dataclasses import dataclass
from pathlib import Path
from statistics import mean

import cv2

from .detection import OnnxSmokeDetector


@dataclass(frozen=True)
class SceneResult:
    scene_id: str
    label: str
    duration_seconds: float
    sampled_frames: int
    positive_frames: int
    confirmed_events: int
    first_detection_seconds: float | None
    inference_ms: list[float]


def count_confirmed_events(flags: list[bool], required_consecutive: int) -> int:
    events = run = 0
    confirmed = False
    for flag in flags:
        if flag:
            run += 1
            if run >= required_consecutive and not confirmed:
                events += 1
                confirmed = True
        else:
            run = 0
            confirmed = False
    return events


def summarize(results: list[SceneResult]) -> dict:
    positives = [result for result in results if result.label == "positive"]
    negatives = [result for result in results if result.label == "negative"]
    true_positive_scenes = sum(result.confirmed_events > 0 for result in positives)
    false_events = sum(result.confirmed_events for result in negatives)
    negative_minutes = sum(result.duration_seconds for result in negatives) / 60.0
    inference = [value for result in results for value in result.inference_ms]
    sorted_inference = sorted(inference)
    p95_index = max(0, min(len(sorted_inference) - 1, round(len(sorted_inference) * 0.95) - 1)) if inference else 0
    return {
        "positive_scenes": len(positives),
        "negative_scenes": len(negatives),
        "scene_recall": round(true_positive_scenes / len(positives), 3) if positives else None,
        "false_alarms_per_minute": round(false_events / negative_minutes, 3) if negative_minutes else None,
        "mean_inference_ms": round(mean(inference), 2) if inference else None,
        "p95_inference_ms": round(sorted_inference[p95_index], 2) if inference else None,
        "limitations": "Scene-level smoke labels only; bounding-box AP and frame precision are not measured.",
    }


def evaluate_scene(
    spec: dict,
    detector: OnnxSmokeDetector,
    root: Path,
    sample_interval_seconds: float,
    required_consecutive: int,
) -> SceneResult:
    path = (root / spec["path"]).resolve()
    capture = cv2.VideoCapture(str(path))
    if not capture.isOpened():
        raise RuntimeError(f"cannot open evaluation video: {path}")
    fps = capture.get(cv2.CAP_PROP_FPS) or 25.0
    frame_count = int(capture.get(cv2.CAP_PROP_FRAME_COUNT))
    duration = frame_count / fps
    step = max(1, round(fps * sample_interval_seconds))
    flags: list[bool] = []
    inference: list[float] = []
    first_detection = None
    sampled = 0
    try:
        frame_id = 0
        while True:
            ok, frame = capture.read()
            if not ok:
                break
            if frame_id % step == 0:
                from datetime import datetime, timedelta, timezone

                timestamp = datetime(2026, 6, 28, tzinfo=timezone.utc) + timedelta(seconds=frame_id / fps)
                message = detector.message(frame_id, timestamp, 0.9, frame)
                detected = bool(message["payload"]["objects"])
                flags.append(detected)
                inference.append(message["payload"]["detector"]["inference_ms"])
                if detected and first_detection is None:
                    first_detection = frame_id / fps
                sampled += 1
            frame_id += 1
    finally:
        capture.release()
    return SceneResult(
        scene_id=spec["id"], label=spec["label"], duration_seconds=duration,
        sampled_frames=sampled, positive_frames=sum(flags),
        confirmed_events=count_confirmed_events(flags, required_consecutive),
        first_detection_seconds=round(first_detection, 3) if first_detection is not None else None,
        inference_ms=inference,
    )


def main() -> None:
    parser = argparse.ArgumentParser(description="Evaluate smoke detector on labeled scenes")
    parser.add_argument("--manifest", type=Path, required=True)
    parser.add_argument("--model", type=Path, required=True)
    parser.add_argument("--sample-interval", type=float, default=0.5)
    parser.add_argument("--consecutive", type=int, default=2)
    parser.add_argument("--confidence", type=float, default=0.20)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    if args.sample_interval <= 0 or args.consecutive <= 0:
        raise SystemExit("sample interval and consecutive count must be positive")
    manifest = json.loads(args.manifest.read_text(encoding="utf-8"))
    root = args.manifest.resolve().parents[2]
    detector = OnnxSmokeDetector(args.model, confidence_threshold=args.confidence)
    results = [
        evaluate_scene(spec, detector, root, args.sample_interval, args.consecutive)
        for spec in manifest["scenes"]
    ]
    report = {
        "config": {
            "model": str(args.model), "confidence": args.confidence,
            "sample_interval_seconds": args.sample_interval,
            "required_consecutive": args.consecutive,
        },
        "scenes": [
            {
                "scene_id": result.scene_id, "label": result.label,
                "duration_seconds": round(result.duration_seconds, 3),
                "sampled_frames": result.sampled_frames,
                "positive_frames": result.positive_frames,
                "confirmed_events": result.confirmed_events,
                "first_detection_seconds": result.first_detection_seconds,
            }
            for result in results
        ],
        "metrics": summarize(results),
    }
    rendered = json.dumps(report, ensure_ascii=False, indent=2)
    if args.output:
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(rendered + "\n", encoding="utf-8")
    print(rendered)


if __name__ == "__main__":
    main()
