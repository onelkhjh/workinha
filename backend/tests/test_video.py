from pathlib import Path

import pytest

from gcs_backend.video import LoopingVideoSource, VideoSourceError

DEMO = Path(__file__).resolve().parents[2] / "samples" / "videos" / "demo.mp4"


def test_demo_video_decodes_and_encodes_jpeg():
    source = LoopingVideoSource(DEMO)
    metadata = source.open()
    try:
        frame_id, jpeg = source.read_jpeg()
    finally:
        source.close()
    assert metadata.width > 0
    assert metadata.height > 0
    assert metadata.fps > 0
    assert metadata.frame_count > 0
    assert frame_id == 0
    assert jpeg.startswith(b"\xff\xd8")
    assert jpeg.endswith(b"\xff\xd9")


def test_missing_video_is_explicit(tmp_path):
    with pytest.raises(VideoSourceError, match="video file not found"):
        LoopingVideoSource(tmp_path / "missing.mp4").open()
