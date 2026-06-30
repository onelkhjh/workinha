from dataclasses import dataclass


@dataclass(frozen=True)
class ConfidenceResult:
    adjusted: float
    stability_index: float
    image_quality: float


def adjust_confidence(raw: float, stability: float, image_quality: float) -> ConfidenceResult:
    values = (raw, stability, image_quality)
    if any(value < 0.0 or value > 1.0 for value in values):
        raise ValueError("confidence inputs must be between 0.0 and 1.0")
    factor = 0.6 + 0.2 * stability + 0.2 * image_quality
    return ConfidenceResult(round(raw * factor, 3), stability, image_quality)

