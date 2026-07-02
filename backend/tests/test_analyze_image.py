from gcs_backend.analyze_image import merge_recheck_objects, should_recheck_early_smoke


def smoke(confidence: float, x: float = 0.1) -> dict:
    return {
        "class_name": "smoke",
        "adjusted_confidence": confidence,
        "bounding_box": {"x": x, "y": 0.1, "width": 0.4, "height": 0.4},
    }


def test_recheck_runs_only_for_low_confidence_primary_smoke() -> None:
    assert should_recheck_early_smoke([smoke(0.44)], 0.45)
    assert not should_recheck_early_smoke([smoke(0.45)], 0.45)
    assert not should_recheck_early_smoke([], 0.45)


def test_recheck_replaces_overlapping_smoke_with_stronger_result() -> None:
    primary = smoke(0.30)
    confirmation = smoke(0.70)

    assert merge_recheck_objects([primary], [confirmation]) == [confirmation]


def test_recheck_keeps_distinct_smoke_regions() -> None:
    primary = smoke(0.30)
    confirmation = smoke(0.70, x=0.6)

    assert merge_recheck_objects([primary], [confirmation]) == [primary, confirmation]
