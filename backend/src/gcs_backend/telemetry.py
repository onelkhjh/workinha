from __future__ import annotations

import math
from dataclasses import dataclass
from datetime import datetime

from .contracts import envelope


@dataclass(frozen=True)
class TelemetryConfig:
    latitude: float = 37.5665
    longitude: float = 126.9780
    interval_seconds: float = 0.5


class TelemetryGenerator:
    """Pure index-based generator: an index always produces the same values."""

    def __init__(self, config: TelemetryConfig | None = None) -> None:
        self.config = config or TelemetryConfig()

    def message(self, index: int, timestamp: datetime) -> dict:
        phase = index * 0.12
        roll = 3.0 * math.sin(phase)
        pitch = 2.0 * math.cos(phase * 0.8)
        stability = max(0.0, min(1.0, 1.0 - (abs(roll) + abs(pitch)) / 25.0))
        payload = {
            "latitude": round(self.config.latitude + index * 0.000002, 7),
            "longitude": round(self.config.longitude + index * 0.000003, 7),
            "altitude_m": round(40.0 + 2.0 * math.sin(phase * 0.5), 2),
            "speed_mps": round(5.5 + 0.5 * math.cos(phase), 2),
            "roll_deg": round(roll, 2),
            "pitch_deg": round(pitch, 2),
            "yaw_deg": round((175.0 + index * 0.7) % 360.0, 2),
            "stability_index": round(stability, 3),
            "battery_level": round(max(0.0, 0.95 - index * 0.0005), 3),
            "connection_status": "connected",
        }
        return envelope("telemetry", f"tel-{index:06d}", timestamp, payload)

