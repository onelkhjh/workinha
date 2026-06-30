from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path
from time import sleep
from typing import Iterator

import cv2
import numpy as np


@dataclass(frozen=True)
class VideoMetadata:
    width: int
    height: int
    fps: float
    frame_count: int


class VideoSourceError(RuntimeError):
    pass


class LoopingVideoSource:
    """Read a local video deterministically and restart at EOF."""

    def __init__(self, path: Path, jpeg_quality: int = 80) -> None:
        self.path = path.resolve()
        self.jpeg_quality = jpeg_quality
        self._capture: cv2.VideoCapture | None = None
        self._frame_delay = 0.1
        self.frame_id = 0

    def open(self) -> VideoMetadata:
        if not self.path.is_file():
            raise VideoSourceError(f"video file not found: {self.path}")
        self._capture = cv2.VideoCapture(str(self.path))
        if not self._capture.isOpened():
            self.close()
            raise VideoSourceError(f"video cannot be opened: {self.path}")
        metadata = VideoMetadata(
            width=int(self._capture.get(cv2.CAP_PROP_FRAME_WIDTH)),
            height=int(self._capture.get(cv2.CAP_PROP_FRAME_HEIGHT)),
            fps=float(self._capture.get(cv2.CAP_PROP_FPS)),
            frame_count=int(self._capture.get(cv2.CAP_PROP_FRAME_COUNT)),
        )
        if metadata.width <= 0 or metadata.height <= 0 or metadata.frame_count <= 0:
            self.close()
            raise VideoSourceError(f"video metadata is invalid: {self.path}")
        if metadata.fps > 0:
            self._frame_delay = 1.0 / metadata.fps
        return metadata

    def read_frame(self, skip_frames: int = 1) -> tuple[int, np.ndarray]:
        if self._capture is None:
            self.open()
        assert self._capture is not None
        if skip_frames <= 0:
            raise ValueError("skip_frames must be positive")
        frame = None
        current_id = self.frame_id
        for _ in range(skip_frames):
            ok, frame = self._capture.read()
            if not ok:
                self._capture.set(cv2.CAP_PROP_POS_FRAMES, 0)
                self.frame_id = 0
                ok, frame = self._capture.read()
            if not ok:
                raise VideoSourceError(f"video frame cannot be decoded: {self.path}")
            current_id = self.frame_id
            self.frame_id += 1
        assert frame is not None
        return current_id, frame

    def read_jpeg(self) -> tuple[int, bytes]:
        current_id, frame = self.read_frame()
        encoded, buffer = cv2.imencode(
            ".jpg", frame, [cv2.IMWRITE_JPEG_QUALITY, self.jpeg_quality]
        )
        if not encoded:
            raise VideoSourceError(f"video frame cannot be encoded: {self.path}")
        return current_id, buffer.tobytes()

    def mjpeg(self) -> Iterator[bytes]:
        try:
            while True:
                frame_id, jpeg = self.read_jpeg()
                yield (
                    b"--frame\r\n"
                    b"Content-Type: image/jpeg\r\n"
                    + f"X-Frame-Id: {frame_id}\r\n".encode("ascii")
                    + f"Content-Length: {len(jpeg)}\r\n\r\n".encode("ascii")
                    + jpeg
                    + b"\r\n"
                )
                sleep(self._frame_delay)
        finally:
            self.close()

    def close(self) -> None:
        if self._capture is not None:
            self._capture.release()
            self._capture = None

    def __enter__(self) -> "LoopingVideoSource":
        self.open()
        return self

    def __exit__(self, *_: object) -> None:
        self.close()
