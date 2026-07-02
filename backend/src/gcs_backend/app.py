from __future__ import annotations

import asyncio
import os
from datetime import datetime, timedelta, timezone
from pathlib import Path

from fastapi import FastAPI, HTTPException, WebSocket, WebSocketDisconnect
from fastapi.responses import StreamingResponse
from fastapi.responses import FileResponse
import cv2

from .briefing import MockBriefingService
from .contracts import envelope
from .detection import MockDetector, OnnxFireSmokeDetector
from .frame_broker import FrameBroker
from .incidents import IncidentTracker
from .telemetry import TelemetryGenerator
from .video import VideoSourceError

app = FastAPI(title="Smart Drone GCS Backend", version="0.1.0")
BASE_TIME = datetime(2026, 6, 28, tzinfo=timezone.utc)
INTERVAL_SECONDS = 0.5
DEFAULT_VIDEO_PATH = Path(__file__).resolve().parents[3] / "samples" / "videos" / "demo.mp4"
DEFAULT_MODEL_PATH = Path(__file__).resolve().parents[3] / "models" / "fire-smoke" / "best.onnx"
_broker: FrameBroker | None = None
STATIC_DIR = Path(__file__).resolve().parent / "static"


def video_path() -> Path:
    return Path(os.getenv("GCS_VIDEO_PATH", str(DEFAULT_VIDEO_PATH)))


def model_path() -> Path:
    return Path(os.getenv("GCS_MODEL_PATH", str(DEFAULT_MODEL_PATH)))


def detector_mode() -> str:
    return os.getenv("GCS_DETECTOR_MODE", "onnx").lower()


def frame_broker() -> FrameBroker:
    global _broker
    path = video_path().resolve()
    if _broker is None or _broker.path != path:
        _broker = FrameBroker(path)
    return _broker


@app.get("/", include_in_schema=False)
def dashboard() -> FileResponse:
    return FileResponse(STATIC_DIR / "index.html")


@app.get("/health")
async def health() -> dict:
    path = video_path()
    model = model_path()
    mode = detector_mode()
    return {
        "status": "ok" if path.is_file() and (mode == "mock" or model.is_file()) else "degraded",
        "schema_version": "1.0",
        "mode": "real-onnx" if mode == "onnx" else "deterministic-mock",
        "video": {"available": path.is_file(), "path": str(path)},
        "detector": {
            "mode": mode,
            "available": mode == "mock" or model.is_file(),
            "model_path": str(model) if mode == "onnx" else None,
        },
    }


@app.get("/stream.mjpg")
def video_stream() -> StreamingResponse:
    try:
        broker = frame_broker()
        broker.start()
    except (VideoSourceError, RuntimeError) as error:
        raise HTTPException(status_code=503, detail=str(error)) from error

    def stream():
        last_id = -1
        while True:
            packet = broker.wait_for_frame(last_id)
            last_id = packet.frame_id
            encoded, buffer = cv2.imencode(".jpg", packet.frame, [cv2.IMWRITE_JPEG_QUALITY, 80])
            if not encoded:
                continue
            jpeg = buffer.tobytes()
            yield (
                b"--frame\r\nContent-Type: image/jpeg\r\n"
                + f"X-Frame-Id: {packet.frame_id}\r\n".encode("ascii")
                + f"X-Stream-Epoch: {packet.stream_epoch}\r\n".encode("ascii")
                + f"X-Source-Frame: {packet.source_frame_index}\r\n".encode("ascii")
                + f"Content-Length: {len(jpeg)}\r\n\r\n".encode("ascii")
                + jpeg + b"\r\n"
            )
    return StreamingResponse(
        stream(), media_type="multipart/x-mixed-replace; boundary=frame"
    )


@app.websocket("/ws")
async def websocket_endpoint(websocket: WebSocket) -> None:
    await websocket.accept()
    telemetry = TelemetryGenerator()
    mode = detector_mode()
    try:
        if mode == "onnx":
            detector = OnnxFireSmokeDetector(model_path())
            broker = frame_broker()
            broker.start()
        elif mode == "mock":
            detector = MockDetector()
        else:
            raise ValueError(f"unsupported detector mode: {mode}")
    except (FileNotFoundError, VideoSourceError, ValueError) as error:
        await websocket.send_json(envelope("error", "err-detector-init", BASE_TIME, {
            "request_id": None, "code": "DETECTOR_UNAVAILABLE",
            "message": str(error), "retryable": False,
        }))
        await websocket.close(code=1011)
        return
    tracker = IncidentTracker()
    briefing = MockBriefingService()
    latest_incident: dict | None = None
    index = 0
    last_frame_id = -1
    try:
        while True:
            timestamp = BASE_TIME + timedelta(seconds=index * INTERVAL_SECONDS)
            if mode == "onnx":
                packet = await asyncio.to_thread(broker.wait_for_frame, -1 if index == 0 else last_frame_id)
                last_frame_id = packet.frame_id
                timestamp = BASE_TIME + timedelta(seconds=packet.source_pts_seconds)
            telemetry_message = telemetry.message(index, timestamp)
            await websocket.send_json(telemetry_message)
            if mode == "onnx":
                detection_message = await asyncio.to_thread(
                    detector.message, packet.frame_id, timestamp,
                    telemetry_message["payload"]["stability_index"], packet.frame,
                )
                detection_message["payload"]["stream_epoch"] = packet.stream_epoch
                detection_message["payload"]["source_frame_index"] = packet.source_frame_index
                detection_message["payload"]["source_pts_seconds"] = packet.source_pts_seconds
            else:
                detection_message = detector.message(
                    index, timestamp, telemetry_message["payload"]["stability_index"]
                )
            await websocket.send_json(detection_message)
            supported = set(detection_message["payload"].get("detector", {}).get("supported_classes", []))
            incidents = tracker.update(
                timestamp, detection_message["payload"]["objects"], index, supported
            )
            for latest_incident in incidents:
                await websocket.send_json(latest_incident)
            try:
                request = await asyncio.wait_for(websocket.receive_json(), timeout=INTERVAL_SECONDS)
                if request.get("type") == "analysis.request" and latest_incident:
                    await websocket.send_json(briefing.create(request, latest_incident, timestamp))
            except asyncio.TimeoutError:
                pass
            index += 1
    except WebSocketDisconnect:
        return
    finally:
        pass
