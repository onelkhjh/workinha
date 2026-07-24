from __future__ import annotations

import argparse
import json
from pathlib import Path

from gcs_pipeline.ingest.sensor_logger import import_sensor_logger
from gcs_pipeline.preprocess.telemetry import preprocess_sensor_logger


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(prog="gcs_pipeline")
    subparsers = parser.add_subparsers(dest="command", required=True)

    import_parser = subparsers.add_parser(
        "import", help="Inspect a Sensor Logger directory without copying raw data."
    )
    import_parser.add_argument("--source", type=Path, required=True)
    import_parser.add_argument("--output", type=Path, required=True)

    preprocess_parser = subparsers.add_parser(
        "preprocess", help="Create normalized Unity telemetry from Sensor Logger CSV files."
    )
    preprocess_parser.add_argument("--source", type=Path, required=True)
    preprocess_parser.add_argument("--output-dir", type=Path, required=True)
    preprocess_parser.add_argument("--rate-hz", type=float, default=20.0)
    preprocess_parser.add_argument("--max-horizontal-accuracy-m", type=float, default=20.0)
    preprocess_parser.add_argument("--max-position-speed-mps", type=float, default=12.0)
    preprocess_parser.add_argument("--position-median-window", type=int, default=5)
    return parser


def main() -> int:
    args = build_parser().parse_args()
    if args.command == "import":
        manifest = import_sensor_logger(args.source, args.output)
        print(
            json.dumps(
                {
                    "session_id": manifest["session_id"],
                    "output": str(args.output.resolve()),
                    "status": manifest["status"],
                    "warnings": len(manifest["warnings"]),
                },
                ensure_ascii=False,
                indent=2,
            )
        )
        return 0
    if args.command == "preprocess":
        manifest = preprocess_sensor_logger(
            args.source,
            args.output_dir,
            args.rate_hz,
            args.max_horizontal_accuracy_m,
            args.max_position_speed_mps,
            args.position_median_window,
        )
        print(
            json.dumps(
                {
                    "session_id": manifest["session_id"],
                    "output_dir": str(args.output_dir.resolve()),
                    "telemetry_rows": manifest["telemetry"]["rows"],
                    "rate_hz": manifest["telemetry"]["rate_hz"],
                    "warnings": len(manifest["warnings"]),
                },
                ensure_ascii=False,
                indent=2,
            )
        )
        return 0
    return 2


if __name__ == "__main__":
    raise SystemExit(main())
