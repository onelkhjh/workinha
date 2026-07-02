# Python Backend

실제 YOLO, GPT, 드론 없이 데이터 계약 v1을 검증하는 결정론적 Backend입니다.

## 실행

```powershell
cd backend
python -m venv .venv
.venv\Scripts\python -m pip install -e ".[test]"
.venv\Scripts\python -m uvicorn gcs_backend.app:app --reload --port 8000
```

- Health: `http://127.0.0.1:8000/health`
- Browser GUI: `http://127.0.0.1:8000/`
- MJPEG: `http://127.0.0.1:8000/stream.mjpg`
- WebSocket: `ws://127.0.0.1:8000/ws`
- API 문서: `http://127.0.0.1:8000/docs`

기본 영상은 저장소의 `samples/videos/demo.mp4`이며 EOF에서 처음으로 돌아갑니다. 다른 영상을 사용할 때는 `GCS_VIDEO_PATH` 환경변수에 절대 경로를 지정합니다.

WebSocket은 0.5초마다 `telemetry`, `detections`, `incident.updated` 메시지를 순서대로 전송합니다. `analysis.request`를 보내면 시스템이 이미 생성한 근거만 인용하는 Mock `analysis.result`를 반환합니다.

MJPEG와 ONNX 추론은 하나의 Frame Broker를 공유합니다. MJPEG의 `X-Frame-Id`, `X-Stream-Epoch`, `X-Source-Frame` 헤더는 WebSocket detection payload의 `frame_id`, `stream_epoch`, `source_frame_index`와 대응합니다.

사건 추적은 같은 종류의 탐지라도 Bounding Box IoU와 중심점 거리를 검사합니다. 떨어진 연기 영역은 별도 사건으로 생성되고, 단발 탐지는 `dismissed`, 반복 확인된 뒤 사라진 사건은 `resolved`로 종료됩니다. 현재 실제 모델은 사람을 탐지하지 않으므로 인원 근거는 0명이 아니라 `unavailable`로 처리합니다.

```powershell
.venv\Scripts\python -m pytest
```

제한된 실행 환경에서 `anyio` 또는 pytest 캐시 플러그인이 종료를 지연시키면 다음 명령으로 동일 테스트를 실행합니다.

```powershell
.venv\Scripts\python -m pytest -p no:anyio -p no:cacheprovider
```

## 첫 이터레이션 기본값

- 기준 시각: `2026-06-28T00:00:00.000Z` (연결별 동일 시퀀스)
- 발행 주기: 2 Hz
- 신뢰도: `raw × (0.6 + 0.2 × stability + 0.2 × image_quality)`
- 사건: 같은 종류의 탐지를 하나의 사건으로 연결, 2회 확인 시 active
- 위험도: 지속 시간 30점, 신뢰도 30점, 사람 25점, 영역 증가 15점

첫 버전은 녹화 영상 MJPEG와 화재·연기 ONNX 탐지를 제공합니다. WebSocket은 `fire-smoke` 모델을 기본으로 사용하며 `GCS_DETECTOR_MODE=mock`을 지정한 경우에만 Mock 탐지를 사용합니다. GPT 등 외부 API는 아직 사용하지 않습니다.

## 실제 연기 탐지 실험

Pyronear YOLO11s CPU ONNX 모델로 데모 영상의 일부 프레임을 추론합니다.

```powershell
.venv\Scripts\python -m gcs_backend.infer `
  --video samples\videos\demo.mp4 `
  --model models\pyronear-smoke\best.onnx `
  --every 30 `
  --limit 30
```

## 범용 YOLO11 COCO 이미지 탐지

`models/yolo11-coco/yolo11n.onnx`에 YOLO11n COCO ONNX 모델을 준비한 뒤 실행합니다.
COCO 80개 클래스(사람, 자동차, 버스 등)를 지원하지만 `building`, `fire`, `smoke`는
COCO 클래스가 아니므로 별도 모델이 필요합니다.

```powershell
.venv\Scripts\python -m gcs_backend.infer_image `
  --image inputs\target.jpg `
  --model models\yolo11-coco\yolo11n.onnx `
  --output outputs\target_yolo11.jpg
```

## 통합 재난 장면 분석

COCO 객체, 화재·연기와 개방형 건물 탐지를 한 결과로 결합합니다. Pyronear 모델은
기본 탐지기가 낮은 보정 신뢰도의 연기를 검출했을 때만 선택적으로 재확인합니다.

```powershell
.venv\Scripts\python -m pip install -e ".[world]"
.venv\Scripts\python -m pip install -e ".[grounding]"
.venv\Scripts\python -m gcs_backend.analyze_image `
  --image inputs\target.jpg `
  --coco-model models\yolo11-coco\yolo11n.onnx `
  --fire-smoke-model models\fire-smoke\best.onnx `
  --early-smoke-model models\pyronear-smoke\best.onnx `
  --early-smoke-recheck-threshold 0.45 `
  --world-model models\yolo-world\building-fire-smoke.pt `
  --grounding-dino-model IDEA-Research/grounding-dino-tiny `
  --output outputs\target_disaster_analysis.jpg
```

탐지 0건은 해당 객체나 위험이 없다는 증거가 아닙니다. 특히 YOLO-World 건물
탐지는 실험 기능이므로 장면별 검증 없이 위험 근거로 사용하지 않습니다.

기본 임계값 `0.20`은 모델 카드의 권장값입니다. 탐지 결과를 만들기 위해 임계값을 임의로 낮추지 않습니다. 이 모델은 조기 산불 연기만 탐지하며 사람·차량·건물과 불꽃 클래스는 별도 모델이 필요합니다.

환경변수:

- `GCS_DETECTOR_MODE`: `onnx`(기본) 또는 `mock`
- `GCS_MODEL_PATH`: 화재·연기 ONNX 모델 경로(기본 `models/fire-smoke/best.onnx`)
- `GCS_VIDEO_PATH`: 입력 영상 경로

## 장면 단위 평가

```powershell
.venv\Scripts\python -m gcs_backend.evaluation `
  --manifest backend\evaluation\scenes.json `
  --model models\pyronear-smoke\best.onnx `
  --output backend\evaluation\latest-report.json
```

평가는 지정 간격마다 프레임을 샘플링하고 2회 연속 탐지를 하나의 경보로 확정합니다. 현재 데이터는 장면 단위 smoke 유무만 표시하므로 scene recall, 오탐/분, 최초 탐지 시간과 추론 속도만 보고합니다. Bounding Box AP와 프레임 단위 Precision은 정답 라벨을 만든 뒤 계산해야 합니다.

초기 5초 간격 기준선은 [latest-report.json](evaluation/latest-report.json)에 기록합니다. 양성 장면 Recall이 `0.0`이므로 현재 모델과 임계값을 제품 수준으로 간주해서는 안 됩니다. 데이터가 2개 장면뿐이므로 이 수치는 평가 파이프라인 검증용입니다.
