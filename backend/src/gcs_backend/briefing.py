from __future__ import annotations

from datetime import datetime

from .contracts import envelope, iso_z


class MockBriefingService:
    def create(self, request: dict, incident: dict, timestamp: datetime) -> dict:
        requested = request.get("payload", {}).get("evidence_ids", [])
        available = {item["evidence_id"] for item in incident["payload"]["evidence"]}
        evidence_ids = [item for item in requested if item in available]
        risk_level = incident["payload"]["risk_level"]
        priority = "high" if risk_level in {"high", "critical"} else risk_level
        payload = {
            "request_id": request.get("message_id"),
            "incident_id": incident["payload"]["incident_id"], "status": "completed",
            "situation_summary": "Persistent image-based hazard detection requires operator review.",
            "risk_factors": ["Risk is calculated from duration, confidence, nearby people and area trend."],
            "recommended_checks": ["Reconfirm the area from a stable viewpoint."],
            "reconnaissance_notes": ["Continue observation; this mock does not make response decisions."],
            "priority": priority,
            "uncertainty": {"level": "high", "statement": "Image-based mock estimate; field verification required."},
            "cached": False, "evidence_ids": evidence_ids, "generated_at": iso_z(timestamp),
        }
        return envelope("analysis.result", f"res-{request.get('message_id', 'unknown')}", timestamp, payload)
