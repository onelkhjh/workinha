from __future__ import annotations

import argparse
import json
from datetime import datetime, timezone
from pathlib import Path

import cv2

from .detection import OnnxCocoDetector


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Run YOLO11 COCO inference on an image")
    parser.add_argument("--image", type=Path, required=True)
    parser.add_argument("--model", type=Path, required=True)
    parser.add_argument("--output", type=Path)
    parser.add_argument("--confidence", type=float, default=0.25)
    parser.add_argument("--stability", type=float, default=0.90)
    return parser.parse_args()


def main() -> None:
    args = parse_args()
    frame = cv2.imread(str(args.image))
    if frame is None:
        raise SystemExit(f"cannot open image: {args.image}")
    detector = OnnxCocoDetector(args.model, args.confidence)
    message = detector.message(0, datetime.now(timezone.utc), args.stability, frame)
    if args.output:
        height, width = frame.shape[:2]
        for item in message["payload"]["objects"]:
            box = item["bounding_box"]
            x1, y1 = int(box["x"] * width), int(box["y"] * height)
            x2 = int((box["x"] + box["width"]) * width)
            y2 = int((box["y"] + box["height"]) * height)
            cv2.rectangle(frame, (x1, y1), (x2, y2), (0, 200, 0), 4)
            label = f'{item["class_name"]} {item["confidence"]:.2f}'
            cv2.putText(
                frame, label, (x1, max(30, y1 - 8)), cv2.FONT_HERSHEY_SIMPLEX,
                0.9, (0, 200, 0), 2,
            )
        args.output.parent.mkdir(parents=True, exist_ok=True)
        if not cv2.imwrite(str(args.output), frame):
            raise SystemExit(f"cannot write output image: {args.output}")
    print(json.dumps(message, ensure_ascii=False))


if __name__ == "__main__":
    main()
