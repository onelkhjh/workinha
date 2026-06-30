# Backend–Unity 데이터 계약 v1

## 공통 규칙

- 스키마 버전: `1.0`
- 시간: UTC ISO 8601, 밀리초 포함, `Z` 접미사
- 각도: degree
- 고도: meter
- 속도: meter/second
- 위치: WGS84 decimal degree
- 배터리, 신뢰도와 안정성: `0.0` 이상 `1.0` 이하
- Bounding Box: 원본 영상 기준 정규화 좌표, 좌상단 원점
- 원본 신뢰도와 보정 신뢰도를 별도 보관
- 위험도: Backend의 버전이 명시된 규칙으로만 계산
- 근거: 메시지 안에서 안정적으로 참조할 수 있는 `evidence_id` 부여
- 알 수 없는 값: 필드를 생략하지 않고 `null` 사용
- 호환되지 않는 변경: `schema_version` major 증가

## 공통 메시지 봉투

```json
{
  "schema_version": "1.0",
  "type": "telemetry",
  "message_id": "tel-000124",
  "timestamp": "2026-06-28T13:30:15.123Z",
  "payload": {}
}
```

## 텔레메트리

```json
{
  "schema_version": "1.0",
  "type": "telemetry",
  "message_id": "tel-000124",
  "timestamp": "2026-06-28T13:30:15.123Z",
  "payload": {
    "latitude": 37.5665,
    "longitude": 126.978,
    "altitude_m": 42.3,
    "speed_mps": 6.8,
    "roll_deg": -2.1,
    "pitch_deg": 4.5,
    "yaw_deg": 178.0,
    "stability_index": 0.91,
    "battery_level": 0.76,
    "connection_status": "connected"
  }
}
```

`connection_status` 허용값은 `connected`, `degraded`, `disconnected`이다.

## 객체 탐지

```json
{
  "schema_version": "1.0",
  "type": "detections",
  "message_id": "det-000087",
  "timestamp": "2026-06-28T13:30:15.140Z",
  "payload": {
    "frame_id": 87,
    "frame_timestamp": "2026-06-28T13:30:15.100Z",
    "frame_width": 1280,
    "frame_height": 720,
    "objects": [
      {
        "object_id": "frame-87-object-1",
        "class_name": "person",
        "confidence": 0.92,
        "adjusted_confidence": 0.71,
        "confidence_factors": {
          "stability_index": 0.62,
          "image_quality": 0.74
        },
        "bounding_box": {
          "x": 0.418,
          "y": 0.236,
          "width": 0.103,
          "height": 0.421
        },
        "selected": false
      }
    ]
  }
}
```

`x`, `y`는 Bounding Box 좌상단 좌표다. 객체 추적 전 `object_id`는 프레임 범위에서만 유효하다.

## 사건 상태

```json
{
  "schema_version": "1.0",
  "type": "incident.updated",
  "message_id": "inc-msg-001",
  "timestamp": "2026-06-28T13:30:19.000Z",
  "payload": {
    "incident_id": "incident-fire-01",
    "incident_type": "fire",
    "status": "active",
    "first_seen_at": "2026-06-28T13:30:01.000Z",
    "last_seen_at": "2026-06-28T13:30:19.000Z",
    "duration_seconds": 18.0,
    "related_object_ids": ["track-14", "track-19"],
    "adjusted_confidence": 0.84,
    "confidence_trend": "stable",
    "area_trend": "increasing",
    "risk_score": 78,
    "risk_level": "high",
    "requires_recheck": false,
    "risk_rule_version": "1.2",
    "evidence": [
      {
        "evidence_id": "ev-duration",
        "kind": "duration",
        "summary": "Fire detected continuously for 18 seconds",
        "value": 18.0,
        "unit": "s"
      },
      {
        "evidence_id": "ev-person-count",
        "kind": "nearby_person_count",
        "summary": "Three people detected near the incident",
        "value": 3,
        "unit": "count"
      }
    ]
  }
}
```

`status` 허용값은 `candidate`, `active`, `resolved`, `dismissed`이다. `risk_level` 허용값은 `low`, `medium`, `high`, `critical`이다. 위험 점수 범위는 `0` 이상 `100` 이하이다.

사건은 같은 클래스이면서 Bounding Box IoU 또는 중심점 거리가 설정 임계값을 충족할 때만 연결한다. 공간적으로 떨어진 탐지는 별도 `incident_id`를 가진다. 탐지기가 `person` 클래스를 지원하지 않으면 인원 근거 값은 `0`이 아니라 `null`이다.

## 객체 분석 요청

```json
{
  "schema_version": "1.0",
  "type": "analysis.request",
  "message_id": "req-001",
  "timestamp": "2026-06-28T13:30:17.000Z",
  "payload": {
    "incident_id": "incident-fire-01",
    "evidence_ids": ["ev-duration", "ev-person-count"]
  }
}
```

## 객체 분석 결과

```json
{
  "schema_version": "1.0",
  "type": "analysis.result",
  "message_id": "res-001",
  "timestamp": "2026-06-28T13:30:18.500Z",
  "payload": {
    "request_id": "req-001",
    "incident_id": "incident-fire-01",
    "status": "completed",
    "situation_summary": "Persistent fire with people detected nearby",
    "risk_factors": ["fire duration is increasing", "people are present nearby"],
    "recommended_checks": ["Reconfirm the area from a stable viewpoint"],
    "reconnaissance_notes": ["Maintain observation until the incident is resolved"],
    "priority": "high",
    "uncertainty": {
      "level": "high",
      "statement": "Image-based estimate; field verification required."
    },
    "cached": false,
    "evidence_ids": ["ev-duration", "ev-person-count"],
    "generated_at": "2026-06-28T13:30:18.450Z"
  }
}
```

`priority` 허용값은 `low`, `medium`, `high`이며, `status` 허용값은 `pending`, `completed`, `failed`이다.

## 오류

```json
{
  "schema_version": "1.0",
  "type": "error",
  "message_id": "err-001",
  "timestamp": "2026-06-28T13:30:18.500Z",
  "payload": {
    "request_id": "req-001",
    "code": "ANALYSIS_UNAVAILABLE",
    "message": "Analysis service is temporarily unavailable",
    "retryable": true
  }
}
```

## 구현 전 확정할 항목

- Python 및 Unity LTS 버전
- 기본 포트와 환경변수 이름
- WebSocket heartbeat 주기와 연결 타임아웃
- 텔레메트리 발행 주기
- MJPEG 기본 해상도, 품질과 목표 FPS
- Stability Index 계산식 또는 입력 책임
- 영상 품질 측정식과 신뢰도 보정 공식
- 사건 연결 조건, 종료 시간과 위험 점수 규칙
- 근거 보존 기간과 브리핑 캐시 무효화 조건
