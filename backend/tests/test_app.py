from fastapi.testclient import TestClient

from gcs_backend.app import app


def test_dashboard_is_served():
    response = TestClient(app).get("/")
    assert response.status_code == 200
    assert "Evidence-Grounded Smart Drone GCS" in response.text


def test_health():
    response = TestClient(app).get("/health")
    assert response.status_code == 200
    payload = response.json()
    assert payload["status"] == "ok"
    assert payload["schema_version"] == "1.0"
    assert payload["mode"] == "real-onnx"
    assert payload["video"]["available"] is True
    assert payload["detector"]["available"] is True


def test_websocket_contract_and_real_detection(monkeypatch):
    monkeypatch.setenv("GCS_DETECTOR_MODE", "onnx")
    with TestClient(app).websocket_connect("/ws") as websocket:
        assert websocket.receive_json()["type"] == "telemetry"
        detections = websocket.receive_json()
        assert detections["type"] == "detections"
        assert detections["payload"]["detector"]["mode"] == "onnx"
        assert detections["payload"]["frame_id"] >= 0
        assert detections["payload"]["stream_epoch"] == 0
        assert detections["payload"]["source_frame_index"] >= 0


def test_websocket_mock_briefing(monkeypatch):
    monkeypatch.setenv("GCS_DETECTOR_MODE", "mock")
    with TestClient(app).websocket_connect("/ws") as websocket:
        assert websocket.receive_json()["type"] == "telemetry"
        assert websocket.receive_json()["type"] == "detections"
        incident = websocket.receive_json()
        assert incident["type"] == "incident.updated"
        evidence_id = incident["payload"]["evidence"][0]["evidence_id"]
        websocket.send_json({
            "schema_version": "1.0", "type": "analysis.request", "message_id": "req-001",
            "timestamp": "2026-06-28T00:00:00.000Z",
            "payload": {"incident_id": incident["payload"]["incident_id"], "evidence_ids": [evidence_id, "unknown"]},
        })
        result = websocket.receive_json()
        assert result["type"] == "analysis.result"
        assert result["payload"]["evidence_ids"] == [evidence_id]
