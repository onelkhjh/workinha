from __future__ import annotations

import argparse
import json
from datetime import datetime, timedelta, timezone
from pathlib import Path

import cv2

from .detection import OnnxSmokeDetector


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Run real smoke inference on a video")
    parser.add_argument("--video", type=Path, required=True)
    parser.add_argument("--model", type=Path, required=True)
    parser.add_argument("--every", type=int, default=30, help="Process every Nth frame")
    parser.add_argument("--limit", type=int, default=30, help="Maximum processed frames")
    parser.add_argument("--confidence", type=float, default=0.20)
    parser.add_argument("--stability", type=float, default=0.90)
    return parser.parse_args()


def main() -> None:
    args = parse_args()
    if args.every <= 0 or args.limit <= 0:
        raise SystemExit("--every and --limit must be positive")
    detector = OnnxSmokeDetector(args.model, args.confidence)
    capture = cv2.VideoCapture(str(args.video))
    if not capture.isOpened():
        raise SystemExit(f"cannot open video: {args.video}")
    fps = capture.get(cv2.CAP_PROP_FPS) or 25.0
    base_time = datetime(2026, 6, 28, tzinfo=timezone.utc)
    frame_id = 0
    processed = 0
    detections = 0
    inference_ms = []
    try:
        while processed < args.limit:
            ok, frame = capture.read()
            if not ok:
                break
            if frame_id % args.every == 0:
                timestamp = base_time + timedelta(seconds=frame_id / fps)
                message = detector.message(frame_id, timestamp, args.stability, frame)
                count = len(message["payload"]["objects"])
                detections += count
                inference_ms.append(message["payload"]["detector"]["inference_ms"])
                print(json.dumps(message, ensure_ascii=False))
                processed += 1
            frame_id += 1
    finally:
        capture.release()
    summary = {
        "processed_frames": processed,
        "detections": detections,
        "mean_inference_ms": round(sum(inference_ms) / len(inference_ms), 2)
        if inference_ms
        else None,
        "confidence_threshold": args.confidence,
    }
    print(json.dumps({"summary": summary}, ensure_ascii=False))


if __name__ == "__main__":
    main()
