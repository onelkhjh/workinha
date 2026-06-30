from gcs_backend.evaluation import SceneResult, count_confirmed_events, summarize


def test_temporal_confirmation_counts_runs_not_frames():
    assert count_confirmed_events([False, True, True, True, False, True, True], 2) == 2
    assert count_confirmed_events([True, False, True], 2) == 0


def test_scene_summary_reports_recall_and_false_alarm_rate():
    results = [
        SceneResult("positive", "positive", 30, 10, 2, 1, 4.0, [100, 120]),
        SceneResult("negative", "negative", 60, 20, 2, 1, 5.0, [80, 90]),
    ]
    report = summarize(results)
    assert report["scene_recall"] == 1.0
    assert report["false_alarms_per_minute"] == 1.0
    assert report["mean_inference_ms"] == 97.5
