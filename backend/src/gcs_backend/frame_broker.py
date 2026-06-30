from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path
from threading import Condition, Thread
from time import sleep

import numpy as np

from .video import LoopingVideoSource, VideoMetadata


@dataclass(frozen=True)
class FramePacket:
    frame_id: int
    stream_epoch: int
    source_frame_index: int
    source_pts_seconds: float
    frame: np.ndarray


class FrameBroker:
    """One video reader shared by MJPEG and detection consumers."""

    def __init__(self, path: Path) -> None:
        self.path = path.resolve()
        self._condition = Condition()
        self._latest: FramePacket | None = None
        self._error: Exception | None = None
        self._thread: Thread | None = None
        self._metadata: VideoMetadata | None = None

    @property
    def metadata(self) -> VideoMetadata | None:
        return self._metadata

    def start(self) -> None:
        with self._condition:
            if self._thread is not None and self._thread.is_alive():
                return
            source = LoopingVideoSource(self.path)
            self._metadata = source.open()
            self._error = None
            self._thread = Thread(target=self._run, args=(source,), daemon=True)
            self._thread.start()

    def _run(self, source: LoopingVideoSource) -> None:
        assert self._metadata is not None
        fps = self._metadata.fps if self._metadata.fps > 0 else 25.0
        delay = 1.0 / fps
        frame_id = 0
        stream_epoch = 0
        previous_source_index = -1
        try:
            while True:
                source_index, frame = source.read_frame()
                if previous_source_index >= 0 and source_index <= previous_source_index:
                    stream_epoch += 1
                previous_source_index = source_index
                packet = FramePacket(
                    frame_id=frame_id,
                    stream_epoch=stream_epoch,
                    source_frame_index=source_index,
                    source_pts_seconds=source_index / fps,
                    frame=frame,
                )
                with self._condition:
                    self._latest = packet
                    self._condition.notify_all()
                frame_id += 1
                sleep(delay)
        except Exception as error:
            with self._condition:
                self._error = error
                self._condition.notify_all()
        finally:
            source.close()

    def wait_for_frame(self, after_frame_id: int = -1, timeout: float = 5.0) -> FramePacket:
        self.start()
        with self._condition:
            ready = self._condition.wait_for(
                lambda: self._error is not None
                or (self._latest is not None and self._latest.frame_id > after_frame_id),
                timeout=timeout,
            )
            if self._error is not None:
                raise RuntimeError("frame broker stopped") from self._error
            if not ready or self._latest is None:
                raise TimeoutError("timed out waiting for a video frame")
            return self._latest
