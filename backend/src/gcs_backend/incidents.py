from __future__ import annotations

from dataclasses import dataclass, field
from datetime import datetime
from math import hypot

from .contracts import envelope, iso_z


def _iou(left: dict, right: dict) -> float:
    lx2, ly2 = left["x"] + left["width"], left["y"] + left["height"]
    rx2, ry2 = right["x"] + right["width"], right["y"] + right["height"]
    intersection = max(0.0, min(lx2, rx2) - max(left["x"], right["x"])) * max(
        0.0, min(ly2, ry2) - max(left["y"], right["y"])
    )
    union = left["width"] * left["height"] + right["width"] * right["height"] - intersection
    return intersection / union if union > 0 else 0.0


def _center_distance(left: dict, right: dict) -> float:
    return hypot(
        left["x"] + left["width"] / 2 - right["x"] - right["width"] / 2,
        left["y"] + left["height"] / 2 - right["y"] - right["height"] / 2,
    )


@dataclass
class IncidentState:
    incident_id: str
    kind: str
    first_seen: datetime
    last_seen: datetime
    last_box: dict
    confirmations: int = 0
    confidences: list[float] = field(default_factory=list)
    stabilities: list[float] = field(default_factory=list)
    image_qualities: list[float] = field(default_factory=list)
    areas: list[float] = field(default_factory=list)
    object_ids: list[str] = field(default_factory=list)
    max_people: int | None = None
    closed: bool = False


class IncidentTracker:
    def __init__(
        self,
        miss_timeout_seconds: float = 2.0,
        iou_threshold: float = 0.15,
        center_distance_threshold: float = 0.12,
        max_related_ids: int = 100,
    ) -> None:
        if miss_timeout_seconds <= 0:
            raise ValueError("miss_timeout_seconds must be positive")
        self.miss_timeout_seconds = miss_timeout_seconds
        self.iou_threshold = iou_threshold
        self.center_distance_threshold = center_distance_threshold
        self.max_related_ids = max_related_ids
        self._states: dict[str, IncidentState] = {}
        self._next_id = 1

    @staticmethod
    def _trend(values: list[float], tolerance: float = 0.15) -> str:
        if len(values) < 2 or values[0] <= 0:
            return "stable"
        ratio = values[-1] / values[0]
        return "increasing" if ratio > 1 + tolerance else "decreasing" if ratio < 1 - tolerance else "stable"

    def _new_state(self, kind: str, timestamp: datetime, box: dict) -> IncidentState:
        incident_id = f"incident-{kind}-{self._next_id:03d}"
        self._next_id += 1
        state = IncidentState(incident_id, kind, timestamp, timestamp, dict(box))
        self._states[incident_id] = state
        return state

    def _match(self, kind: str, box: dict, claimed: set[str]) -> IncidentState | None:
        candidates = [
            state for state in self._states.values()
            if state.kind == kind and not state.closed and state.incident_id not in claimed
        ]
        ranked = sorted(
            candidates,
            key=lambda state: (-_iou(state.last_box, box), _center_distance(state.last_box, box)),
        )
        if not ranked:
            return None
        best = ranked[0]
        if _iou(best.last_box, box) >= self.iou_threshold or _center_distance(best.last_box, box) <= self.center_distance_threshold:
            return best
        return None

    @staticmethod
    def _nearby_people(hazard_box: dict, people: list[dict]) -> int:
        return sum(_center_distance(hazard_box, person["bounding_box"]) <= 0.30 for person in people)

    def _payload(self, state: IncidentState, status: str) -> dict:
        duration = max(0.0, (state.last_seen - state.first_seen).total_seconds())
        confidence = round(sum(state.confidences) / len(state.confidences), 3)
        stability = round(sum(state.stabilities) / len(state.stabilities), 3)
        image_quality = round(sum(state.image_qualities) / len(state.image_qualities), 3)
        area_trend = self._trend(state.areas)
        confidence_trend = self._trend(state.confidences)
        instability = round(1 - stability, 3)
        people_score = 0 if state.max_people is None else min(state.max_people, 3) / 3 * 25
        score = max(0, min(100, round(
            min(duration / 10, 1) * 30 + confidence * 30 + people_score
            + (15 if area_trend == "increasing" else 0) - instability * 15
        )))
        level = "critical" if score >= 85 else "high" if score >= 65 else "medium" if score >= 35 else "low"
        prefix = f"ev-{state.incident_id}"
        evidence = [
            {"evidence_id": f"{prefix}-duration", "kind": "duration", "summary": f"{state.kind.title()} detected for {duration:.1f} seconds", "value": duration, "unit": "s"},
            {"evidence_id": f"{prefix}-confidence", "kind": "adjusted_confidence", "summary": "Mean stability-adjusted confidence", "value": confidence, "unit": "ratio"},
            {"evidence_id": f"{prefix}-area-trend", "kind": "area_trend", "summary": f"Detected area trend is {area_trend}", "value": area_trend, "unit": None},
            {"evidence_id": f"{prefix}-person-count", "kind": "nearby_person_count", "summary": "Person detector unavailable" if state.max_people is None else f"Up to {state.max_people} nearby people detected", "value": state.max_people, "unit": "count" if state.max_people is not None else None},
            {"evidence_id": f"{prefix}-instability", "kind": "flight_instability", "summary": "Mean flight instability penalty input", "value": instability, "unit": "ratio"},
        ]
        return {
            "incident_id": state.incident_id, "incident_type": state.kind, "status": status,
            "first_seen_at": iso_z(state.first_seen), "last_seen_at": iso_z(state.last_seen),
            "duration_seconds": duration, "related_object_ids": list(state.object_ids),
            "adjusted_confidence": confidence, "confidence_trend": confidence_trend,
            "area_trend": area_trend, "risk_score": score, "risk_level": level,
            "requires_recheck": confidence < 0.65 or image_quality < 0.5,
            "risk_rule_version": "1.2", "evidence": evidence,
        }

    def update(
        self,
        timestamp: datetime,
        objects: list[dict],
        message_index: int,
        available_classes: set[str] | None = None,
    ) -> list[dict]:
        people = [obj for obj in objects if obj["class_name"] == "person"]
        person_available = available_classes is None or "person" in available_classes
        hazards = [obj for obj in objects if obj["class_name"] in {"fire", "smoke"}]
        claimed: set[str] = set()
        output: list[dict] = []

        for obj in hazards:
            kind, box = obj["class_name"], obj["bounding_box"]
            state = self._match(kind, box, claimed) or self._new_state(kind, timestamp, box)
            claimed.add(state.incident_id)
            state.last_seen, state.last_box = timestamp, dict(box)
            state.confirmations += 1
            state.confidences.append(float(obj["adjusted_confidence"]))
            factors = obj.get("confidence_factors", {})
            state.stabilities.append(float(factors.get("stability_index", 1)))
            state.image_qualities.append(float(factors.get("image_quality", 1)))
            state.areas.append(float(box["width"]) * float(box["height"]))
            if obj["object_id"] not in state.object_ids:
                state.object_ids.append(obj["object_id"])
                state.object_ids = state.object_ids[-self.max_related_ids:]
            if person_available:
                nearby = self._nearby_people(box, people)
                state.max_people = max(state.max_people or 0, nearby)
            status = "active" if state.confirmations >= 2 else "candidate"
            output.append(envelope("incident.updated", f"inc-msg-{message_index:06d}-{state.incident_id}", timestamp, self._payload(state, status)))

        for state in self._states.values():
            if state.incident_id in claimed or state.closed:
                continue
            if (timestamp - state.last_seen).total_seconds() < self.miss_timeout_seconds:
                continue
            state.closed = True
            status = "resolved" if state.confirmations >= 2 else "dismissed"
            output.append(envelope("incident.updated", f"inc-msg-{message_index:06d}-{state.incident_id}-closed", timestamp, self._payload(state, status)))
        return output
