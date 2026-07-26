# 참고 프로젝트 통합 및 YOLO 보완 계획

## 1. 목적

이 문서는 현재 저장소의 정규화된 오프라인 세션 재생 기반을 유지하면서 다음 두 참고 구현의
유용한 부분을 안전하게 통합하기 위한 실행 계획이다.

- `references/12345`: 드론 FBX·애니메이션, 미니맵과 telemetry UI의 시각적 참고
- `C:\workinha\test`: ONNX Runtime 기반 YOLO 전처리·후처리, 모델 manifest, frame broker,
  탐지·사건·근거 계약의 참고

참고 코드를 그대로 복제하지 않는다. 현재 저장소의 시간·좌표·단위·schema 계약과 모듈 경계를
우선하며, 모델 가중치와 실제 GPS·영상 데이터는 저장소에 커밋하지 않는다.

현재 구현 범위는 저장된 스마트폰/비행 로그의 오프라인 재생과 AI 분석이다. 실제 드론 연결,
키보드 비행, 물리 기반 6-DOF 시뮬레이션과 비행 명령 전송은 구현하지 않는다. Unity의 드론
모델은 `PlatformState`를 표시하는 읽기 전용 playback avatar일 뿐이다.

## 2. 채택 결정

### Unity 표현 계층

`references/12345`에서 다음을 선별해 현재 Unity 프로젝트에 맞게 이식한다.

- 드론 FBX와 프로펠러 애니메이션: 현재 임시 capsule을 읽기 전용 playback avatar로 대체한다.
- 미니맵과 RPY 그래프의 시각 구성: GCS 레이아웃과 색상·정보 배치 참고로 사용한다.
- 키보드 조작과 Rigidbody 비행 로직은 현재 범위에서 제외한다.

다음 구현 방식은 채택하지 않는다.

- `Transform`을 telemetry 원본으로 사용하는 방식
- `Update()`에서 선·점 UI 객체를 계속 생성하고 파괴하는 방식
- 수동 `mapScale`/`mapOffset`을 좌표 계약 대신 사용하는 방식
- 개별 패널이 자체 timer로 움직이는 방식

모든 오프라인 패널은 `SessionRepository`에서 데이터를 읽고 하나의 `PlaybackClock`을 구독한다.
궤적과 그래프는 mesh/graphic 갱신 또는 pooling을 사용한다.

### YOLO 탐지 계층

초기 지원 canonical class는 아래 네 종류로 제한한다.

| canonical class | 의미 | 초기 모델 역할 |
|---|---|---|
| `fire` | 불꽃·화염 | 화재·연기 전용 YOLO ONNX |
| `smoke` | 연기 | 화재·연기 전용 YOLO ONNX |
| `person` | 사람 | YOLO11 COCO ONNX |
| `vehicle` | 지상 차량 상위 분류 | YOLO11 COCO ONNX 결과 정규화 |

COCO의 `car`, `bus`, `truck`, `motorcycle`은 `class_name=vehicle`로 정규화하되 원래 클래스는
`source_class_name`에 보존한다. `bicycle`은 초기 위험·차량 집계에서 제외하고 설정으로 추가할 수
있게 한다. 모델이 지원하지 않는 클래스의 관측값은 0이 아니라 `null`/unavailable로 표현한다.

초기 구성은 두 detector를 조합한다.

1. COCO detector: `person`, 차량 하위 클래스만 allowlist로 통과
2. hazard detector: `fire`, `smoke`만 통과

두 detector는 `DetectionEngine` 인터페이스 뒤에 격리한다. ONNX Runtime CPU를 기본 실행기로
사용하고 GPU provider는 선택 설정으로 둔다. 모델 파일 경로, SHA-256, class 순서, 입력 크기,
threshold, 라이선스, 실행 provider를 model manifest와 분석 결과에 기록한다.

`C:\workinha\test`의 가중치는 참고·로컬 실행 자산이며 현재 저장소로 복사하지 않는다. 특히
모델 카드와 artifact 내부 라이선스가 다를 수 있으므로 배포 전 별도 검토가 필요하다.

## 3. 공통 탐지 계약

오프라인 산출물은 `detections.jsonl`을 기본으로 한다. 각 레코드는 최소한 다음 값을 갖는다.

```json
{
  "schema_version": "1.0.0",
  "timestamp_ns": 1784768203544632200,
  "session_time_ns": 50000000,
  "frame_id": 1,
  "source_pts": 0,
  "source_time_base": "1/30",
  "image_width": 1920,
  "image_height": 1080,
  "objects": [
    {
      "detection_id": "det-000001-01",
      "class_name": "vehicle",
      "source_class_name": "car",
      "confidence": 0.88,
      "bbox_xywh_normalized": [0.41, 0.23, 0.12, 0.18],
      "track_id": null,
      "position_kind": "platform_position",
      "estimated_target_position": null,
      "quality_flags": []
    }
  ],
  "inference": {
    "model_id": "ultralytics/yolo11n-coco",
    "weights_sha256": "...",
    "provider": "CPUExecutionProvider",
    "confidence_threshold": 0.25,
    "iou_threshold": 0.45,
    "inference_ms": 0.0
  }
}
```

- bbox는 원본 영상 좌상단 원점의 정규화 `x,y,width,height`이다.
- 프레임 번호만으로 동기화하지 않고 PTS와 `timestamp_ns`를 함께 보존한다.
- 탐지 0건인 프레임도 빈 `objects`로 기록해 분석 수행 여부와 미관측을 구분한다.
- `confidence`는 모델 원본 값이다. 품질 기반 보정값을 쓰면 별도 필드와 공식 버전을 기록한다.
- 대상 지리 위치는 카메라 calibration과 자세 frame이 검증되기 전에는 생성하지 않는다.

실시간 메시지도 같은 payload를 사용하고 `sequence_number`, `received_timestamp_ns`,
`stream_epoch`, 지연과 연결 상태만 추가한다.

## 4. 구현 단계

### 단계 A — 비행로그 GCS 표현 보완

1. [완료] 참고 드론 FBX의 Unity Asset Store metadata 보존, 외부 배포 권리 확인은 보류
2. [완료] capsule을 읽기 전용 드론 playback avatar로 교체
3. [완료] ENU/EPSG 위치·상대고도·속도·RPY·GPS 정확도·가속도·각속도·quality HUD 구현
4. [완료] 2D 미니맵에 전체 궤적과 현재 재생 위치를 동일한 `PlaybackClock`으로 렌더링
5. 모든 패널을 `PlaybackClock` seek·pause·speed에 동기화

현재 지도 표시 기본값은 FBX Transform
`f_fac_building_28_202606_2/1/3_CHUNK_MESH_mesh_geometry`의 옥상 중심을 세션 ENU 원점에
맞추고 `displayScale=0.65`를 적용한다. 이는 데모 가독성을 위한 시각 정렬이며 GPS·ENU 값이나
물리 단위를 변경하지 않는다. 측량 수준의 정합으로 해석하지 않고 Inspector 설정으로 유지한다.

로그 수평 이동은 canonical ENU 값을 바꾸지 않고 세션의 East/North 전체 범위 중 큰 값을
`targetHorizontalSize=1.5` Unity unit에 맞추는 자동 표시 축척을 사용한다. 축척은 지나치게
짧거나 긴 로그에서도 안정적으로 보이도록 `0.0001`~`0.1` 범위로 제한한다. 고도는 같은
축척에 `altitudeExaggeration=1.0`을 적용하며, 자동 맞춤을 끄면 기존 수동 수평·고도 축척을
사용한다. 건물 기준 시각 정렬을 위해 수평 궤적에 200° 회전을 적용한다. 두 지도 기준점의
`0.662713` Unity unit을 실측 `335 m`에 맞춰 현재 데모 로그에는
`0.001978247 Unity unit/m` 환산을 사용한다. 이 회전과 축척은 표시 전용이며 원본 ENU 좌표를
변경하지 않는다. 드론 playback avatar의 최대 mesh 크기는 `0.015` Unity unit으로 맞춘다. 실제 GPS에는
수평 정확도 20 m, 최대 순간 속도 12 m/s gate와 5점 median filter를 적용해 파생 telemetry를
만들며, 설정과 제거된 샘플 수는 session manifest에 기록한다.

기본 카메라는 검증되지 않은 기체 quaternion 대신 연속 로그 위치의 수평 이동 방향을 사용해
드론 뒤를 따라가는 3인칭 추적 모드로 동작한다. 정지·짧은 위치 누락에서는 마지막 유효 방향을
유지하고 camera smoothing은 시각화에만 적용한다.

완료 기준: 현재 `iwlog` 세션의 1,088개 telemetry sample이 3D 지도, 미니맵, 수치 HUD와
그래프에서 같은 시점으로 재생되고 데이터 누락 상태가 명시된다.

### 단계 B — 영상/프레임 시간 계약

1. Camera 이미지와 향후 MP4를 공통 `FrameSource`로 추상화
2. 이미지 촬영 시각 또는 MP4 PTS를 UTC mapping과 연결
3. frame manifest와 checksum 생성
4. Unity 영상 패널, seek와 aspect-fit 구현
5. telemetry와 frame 동기 오차 fixture 테스트

### 단계 C — 오프라인 YOLO

1. `DetectionEngine`, COCO adapter, fire/smoke adapter 구현
2. letterbox 역변환, class-aware NMS, end-to-end output parser 분리
3. allowlist와 vehicle class normalization 구현
4. 모델 manifest 검증과 fail-closed class 순서 검사
5. `detections.jsonl` atomic export와 결정적 fixture 테스트
6. CPU 기준 FPS·지연·메모리와 클래스별 탐지 품질 보고

### 단계 D — Unity AI 표현

1. detection importer와 schema major 검증
2. 해당 PTS에서만 나타나는 bbox overlay
3. class별 색상: fire=red, smoke=orange, person=cyan, vehicle=yellow
4. 탐지 목록, confidence, 모델/AI 상태 패널
5. 플랫폼 위치 마커와 추정 대상 위치 마커를 시각적으로 구분

### 단계 E — 추적·사건·브리핑

1. track ID와 연속 관측 구간 생성
2. 화재·연기 지속, 인접 사람, 차량 수 변화 규칙 구현
3. event/evidence JSONL과 rule version 기록
4. event 선택 시 영상·지도·그래프 동시 seek
5. 근거 기반 template 요약 후 선택적 LLM briefing 추가

### 단계 F — 오프라인 통합 검증

동일한 session package에서 telemetry, frame, detection, track과 event를 재생한다. 표시와 탐지가
같은 frame/PTS 계약을 사용하게 하고, AI 결과가 누락되거나 손상돼도 비행로그·지도·센서 재생이
계속되는지 검증한다. 실시간 입력과 비행 제어는 별도 요구가 생기기 전까지 보류한다.

## 5. 테스트 전략

- Python: letterbox 왕복, bbox clipping, class ID 순서, allowlist, vehicle mapping, 빈 탐지,
  손상 모델 metadata, checksum 불일치, timestamp/PTS 경계 테스트
- 모델 smoke test: 작은 익명화 이미지에 대해 계약과 출력 범위만 검사
- 품질 평가: 클래스별 정답 fixture를 별도로 마련하기 전에는 AP/precision을 주장하지 않는다.
- Unity EditMode: detection JSONL parser, unknown major, bbox 좌표, 상대 경로와 hash 검증
- Unity PlayMode: seek 전후 bbox 수명, 패널 동기화, AI 파일 누락 시 telemetry 재생 유지
- 통합: 같은 Python export fixture를 Unity importer가 읽는 end-to-end 테스트

## 6. 보류 및 위험

- 현재 Camera 폴더가 소수 이미지라 영상 기반 AI 데모 품질을 대표하지 못할 수 있다.
- orientation source frame과 camera extrinsic이 미검증이므로 단안 지리 투영은 보류한다.
- GPS 고도 datum과 FBX EPSG:5186 원점·축·배율을 검증해야 정확한 지도 정합을 주장할 수 있다.
- 화재·연기 모델과 COCO 모델의 학습 도메인이 다르므로 confidence를 직접 비교하지 않는다.
- 모델 가중치·Ultralytics export artifact의 라이선스와 배포 조건을 출시 전에 재확인한다.
- `references/12345` 에셋의 소유권·라이선스를 외부 배포 전에 문서화한다.

## 7. 다음 실행 순서

1. 비행로그 HUD와 참고 드론 prefab 이식
2. 익명화된 frame+telemetry end-to-end fixture
3. PTS/UTC frame 계약과 Unity 영상 패널
4. detection schema와 model manifest schema
5. COCO `person`/`vehicle` 오프라인 inference
6. fire/smoke 오프라인 inference와 결과 병합
7. Unity bbox·탐지 목록
8. tracking·event·briefing
9. calibration 검증 후 단안 위치 추정
10. 오프라인 session 통합·회귀 테스트
