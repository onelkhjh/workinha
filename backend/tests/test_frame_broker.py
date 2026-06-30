from pathlib import Path

from gcs_backend.frame_broker import FrameBroker

VIDEO = Path(__file__).resolve().parents[2] / "samples" / "videos" / "demo.mp4"


def test_broker_emits_monotonic_shared_frame_keys():
    broker = FrameBroker(VIDEO)
    first = broker.wait_for_frame()
    second = broker.wait_for_frame(first.frame_id)
    assert second.frame_id > first.frame_id
    assert second.stream_epoch == first.stream_epoch == 0
    assert second.source_frame_index > first.source_frame_index
    assert second.source_pts_seconds > first.source_pts_seconds
