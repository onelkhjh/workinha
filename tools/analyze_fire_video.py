from __future__ import annotations

import argparse
import hashlib
import json
import sys
from datetime import datetime, timezone
from pathlib import Path


def main() -> int:
    parser = argparse.ArgumentParser(description="Export fire/smoke YOLO detections for Unity.")
    parser.add_argument("video", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--backend", type=Path, required=True)
    parser.add_argument("--model", type=Path, required=True)
    parser.add_argument("--manifest", type=Path)
    parser.add_argument("--sample-fps", type=float, default=2.0)
    parser.add_argument("--confidence", type=float, default=0.25)
    args = parser.parse_args()
    if args.sample_fps <= 0 or not args.video.is_file() or not args.model.is_file():
        raise ValueError("video/model must exist and sample FPS must be positive")

    sys.path.insert(0, str(args.backend / "src"))
    import cv2  # type: ignore[import-not-found]
    from gcs_backend.detection import OnnxFireSmokeDetector  # type: ignore[import-not-found]

    start_ns = 0
    if args.manifest:
        start_ns = int(json.loads(args.manifest.read_text(encoding="utf-8"))["time"]["start_ns"])
    capture = cv2.VideoCapture(str(args.video))
    if not capture.isOpened():
        raise RuntimeError(f"cannot open video: {args.video}")
    fps = float(capture.get(cv2.CAP_PROP_FPS))
    frame_count = int(capture.get(cv2.CAP_PROP_FRAME_COUNT))
    width = int(capture.get(cv2.CAP_PROP_FRAME_WIDTH))
    height = int(capture.get(cv2.CAP_PROP_FRAME_HEIGHT))
    if fps <= 0 or frame_count <= 0:
        raise RuntimeError("invalid video timing metadata")
    detector = OnnxFireSmokeDetector(args.model, args.confidence)
    interval = max(1, round(fps / args.sample_fps))
    samples = []
    frame_index = 0
    try:
        while True:
            ok, frame = capture.read()
            if not ok:
                break
            if frame_index % interval == 0:
                relative_ns = round(frame_index / fps * 1_000_000_000)
                utc = datetime.fromtimestamp((start_ns + relative_ns) / 1e9, tz=timezone.utc)
                payload = detector.message(frame_index, utc, 1.0, frame)["payload"]
                samples.append({"session_time_ns": relative_ns,
                                "timestamp_ns": start_ns + relative_ns if start_ns else 0,
                                "objects": payload["objects"]})
            frame_index += 1
    finally:
        capture.release()

    digest = hashlib.sha256(args.model.read_bytes()).hexdigest()
    result = {
        "schema_version": "1.0.0", "time_basis": "session_time_ns",
        "timestamp_basis": "utc_unix_ns" if start_ns else "unknown",
        "video": {"path": str(args.video.resolve()), "width": width, "height": height,
                  "fps": fps, "frame_count": frame_count,
                  "duration_ns": round(frame_count / fps * 1e9)},
        "analysis": {"model": "DarshanM0di/fireandsmoke", "model_sha256": digest,
                     "classes": ["smoke", "fire"], "confidence_threshold": args.confidence,
                     "sample_fps": args.sample_fps, "device": "CPUExecutionProvider",
                     "generated_at_utc": datetime.now(timezone.utc).isoformat()},
        "samples": samples,
    }
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, ensure_ascii=False), encoding="utf-8")
    print(f"wrote {len(samples)} samples / {sum(len(x['objects']) for x in samples)} detections")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
