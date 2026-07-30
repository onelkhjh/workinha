# 스마트폰 로그 기반 Unity 통합 GCS 아키텍처

## 1. 목표와 범위

이 시스템은 스마트폰에서 기록한 카메라 영상과 센서 데이터를 하나의 비행 세션으로
정규화하고, 객체 탐지·추적 결과와 함께 Unity GCS에서 시간 동기화하여 재생한다.

초기 버전은 파일 기반 오프라인 처리에 집중한다. 다만 향후 실기체 UAV에서 들어오는
실시간 텔레메트리와 영상으로 교체할 수 있도록 입력 계층과 공통 데이터 계층을 분리한다.
스마트폰의 위치·자세를 초기에는 "가상 UAV" 상태로 해석하되, 데이터 모델에는
`platform_type`과 `source_type`을 두어 스마트폰과 실기체를 구분한다.

### 초기 범위

- Sensor Logger ZIP 가져오기 및 안전한 압축 해제
- GPS, 가속도계, 자이로, 지자기, 자세, 영상, metadata 자동 탐색
- 시간·단위·좌표계 정규화 및 센서 리샘플링
- 영상과 센서의 동기화
- 영상 객체 탐지·추적 및 이벤트 생성
- 선택적 LLM 상황 브리핑
- Unity에서 영상, 3D 위치·자세, 궤적, 센서, 탐지, 이벤트의 동기 재생

### 초기 비범위

- 실제 비행 제어 명령 전송
- 키보드/Rigidbody 기반 가상 비행과 실제 드론 운용
- 안전 필수 기능 또는 인증된 항법
- 스마트폰 센서만으로 정밀 SLAM/측량 품질을 보장하는 기능
- LLM 판단을 통한 자율 임무 제어

## 2. 핵심 아키텍처

```text
                           공통 데이터 계약
┌─────────────────┐      ┌──────────────────────┐
│ Sensor Logger   │      │ Normalized Session   │
│ ZIP + MP4       │──┐   │ time / pose / sensor │
└─────────────────┘  │   │ video / quality      │
                     ├──▶│                      │
┌─────────────────┐  │   └──────────┬───────────┘
│ Future UAV      │──┘              │
│ MAVLink/RTSP 등 │  입력 어댑터     ├──────────────┐
└─────────────────┘                 │              │
                           ┌────────▼───────┐  ┌───▼──────────┐
                           │ AI Analysis    │  │ Session      │
                           │ detect/track   │  │ Exporter     │
                           │ events/brief   │  └───┬──────────┘
                           └────────┬───────┘      │
                                    └──────┬───────┘
                                           ▼
                              ┌─────────────────────┐
                              │ Unity GCS           │
                              │ shared playback     │
                              │ clock + UI panels   │
                              └─────────────────────┘
```

핵심은 `Normalized Session`이다. 파일 입력과 실시간 입력은 서로 다른 어댑터이지만,
그 이후의 자세 표시, 지도, 궤적, 이벤트, AI 결과는 같은 도메인 모델을 사용한다.

### 2.1 시스템 구성도

아래 구성도에서 실선은 현재 구현된 경로, 점선은 동일한 데이터 계약으로 확장할 경로를 뜻한다.
Unity는 수집 장치나 원본 파일 형식을 알지 않으며, 정규화된 세션 또는 공통 실시간 스트림만 소비한다.

```mermaid
flowchart LR
    subgraph sources["입력 소스"]
        SL["Sensor Logger<br/>ZIP / CSV / MP4"]
        UAV["실기체 UAV<br/>telemetry / video"]
    end

    subgraph adapters["입력 어댑터"]
        OFF["Offline Adapter<br/>sensor_logger.py"]
        LIVE["Live Adapter<br/>향후 구현"]
    end

    subgraph pipeline["Python gcs_pipeline"]
        ING["Ingest<br/>검증 · provenance"]
        PRE["Preprocess<br/>UTC ns · SI · WGS84/ENU"]
        MODEL["Normalized Session<br/>공통 도메인 모델"]
        AI["AI Analysis<br/>detect · track · event · brief"]
        EXP["Session Export<br/>manifest · telemetry · media"]
    end

    subgraph unity["Unity GCS"]
        DS["IDataSource<br/>SessionDataSource / LiveDataSource"]
        REPO["SessionRepository"]
        CLOCK["PlaybackClock"]
        VIEW["3D Map · UAV · Trajectory"]
        UI["HUD · Graph · Mini-map · Event UI"]
        VIDEO["Video · Detection Overlay"]
    end

    SL --> OFF --> ING --> PRE --> MODEL
    UAV -.-> LIVE -.-> MODEL
    MODEL --> EXP
    MODEL --> AI --> EXP
    EXP -->|"session package"| DS
    LIVE -.->|"normalized stream"| DS
    DS --> REPO --> CLOCK
    CLOCK --> VIEW
    CLOCK --> UI
    CLOCK --> VIDEO
```

### 2.2 모듈 및 책임 구조

```mermaid
flowchart TD
    subgraph py["python/src/gcs_pipeline"]
        I["ingest<br/>외부 입력 검증과 원본 식별"]
        P["preprocess<br/>시간 · 센서 · 좌표 · 동기화"]
        C["contracts<br/>공통 도메인 모델과 검증"]
        A["ai<br/>프레임 · 탐지 · 추적 · 브리핑"]
        E["export<br/>Unity 세션 패키지 생성"]
    end

    subgraph contract["버전 지정 데이터 계약"]
        S["schemas/session-manifest-v1.schema.json"]
        M["manifest + telemetry + quality flags"]
    end

    subgraph cs["unity/Assets/Scripts"]
        D["Data<br/>로딩 · 파싱 · 조회"]
        PC["Playback<br/>공통 재생 clock"]
        V["Visualization<br/>좌표 변환 · 3D 표현"]
        U["UI<br/>사용자 입력 · 상태 표시"]
        AR["AR<br/>콘텐츠 배치"]
    end

    I --> P --> C --> E
    C --> A --> E
    C --> S
    E --> M
    S --> D
    M --> D --> PC
    PC --> V
    PC --> U
    V --> AR
```

책임 경계는 다음과 같다.

- `ingest`는 ZIP 안전성, 파일/열 alias, 원본 해시와 metadata를 담당한다.
- `preprocess`는 `timestamp_ns`, SI 단위, WGS84와 ENU, 리샘플링 및 quality flag를 담당한다.
- `contracts`와 `schemas`는 Python producer와 Unity consumer가 공유하는 버전 계약이다.
- `ai`는 선택적 소비자다. 실패하거나 결과가 늦어도 telemetry export와 Unity 기본 재생은 계속된다.
- Unity `Data` 계층은 계약을 읽고, `PlaybackClock`은 모든 화면의 단일 시간 기준을 제공한다.
- ENU에서 Unity로의 `x=East`, `y=Up`, `z=North` 변환은 `Visualization` 경계에서 한 번만 수행한다.

### 2.3 전체 데이터 흐름 요약

1. 오프라인 어댑터가 Sensor Logger 입력을 검증하고 원본 provenance를 보존한다.
2. 전처리 계층이 서로 다른 센서 clock과 좌표축을 공통 UTC/ENU/SI 모델로 정규화한다.
3. AI 계층은 정규화된 시간과 영상 PTS를 기준으로 탐지·추적·이벤트를 생성한다.
4. exporter가 schema version과 파일 해시를 포함한 재생 가능한 세션 패키지를 만든다.
5. Unity `SessionDataSource`가 패키지를 읽고 `SessionRepository`에 제공한다.
6. 모든 시각화와 UI가 하나의 `PlaybackClock`을 구독하여 영상·궤적·센서·이벤트를 함께 이동한다.
7. 향후 `LiveDataSource`는 같은 공통 모델을 공급하므로 기존 지도와 UI를 그대로 재사용한다.

Unity의 재생 원점은 씬에 고정 좌표로 저장하지 않는다. `SessionDataSource`가 manifest의
`coordinates.origin_wgs84`를 읽고, `PlaybackSpatialMapper`가 세션 준비 후 A/B/C GPS 기준점의
표시 보정을 적용해 `GPS_LOG_ORIGIN`을 계산한다. 드론과 궤적은 이 계산이 성공한 뒤에만 배치된다.
새 오프라인 세션이나 향후 실시간 입력도 `IDataSource.TryGetOriginWgs84`로 동일한 원점 계약을 제공한다.

## 3. 처리 단계

### 3.1 수집 및 가져오기

스마트폰에서는 센서 로그와 영상을 한 세션으로 기록하고 ZIP으로 내보낸다. PC importer는
압축을 임시 세션 디렉터리에 안전하게 해제한 뒤 파일명과 헤더를 모두 이용해 파일 종류를
판별한다. `GPS.csv`처럼 특정 이름만 신뢰하지 않고 알려진 alias와 필수 열을 검사한다.

가져오기 결과에는 다음 provenance가 남아야 한다.

- 원본 ZIP SHA-256
- 수집 앱과 버전, 기기/OS 정보(제공되는 경우)
- 발견한 파일과 각 파일의 SHA-256
- 원본 timestamp 종류, timezone, 단위, 좌표축 설명
- importer 버전과 경고 목록

### 3.2 전처리

전처리는 다음 순서를 권장한다.

1. 스키마 탐지 및 원본 열을 canonical field로 매핑
2. timestamp를 UTC `timestamp_ns`로 변환하고 안정적으로 정렬
3. 중복·결측·비정상값을 quality flag와 함께 처리
4. 단위를 SI로 변환
5. 센서별 적절한 방법으로 공통 timeline에 리샘플링
6. GPS WGS84를 세션 원점 기준 ENU로 변환
7. 기기 자세를 명시적인 frame 변환을 거쳐 canonical quaternion으로 변환
8. 영상 PTS와 센서 UTC timeline을 동기화
9. 품질 보고서와 Unity용 세션 패키지 생성

가속도·자이로처럼 고주파인 연속 신호는 저역 통과/anti-aliasing 후 보간할 수 있지만,
GPS는 긴 구간을 무조건 보간하지 않는다. 보간 가능한 최대 gap을 설정하고 초과 구간은
invalid로 유지한다. 모든 임계값은 실행 설정과 manifest에 기록한다.

위치 전처리 기본값은 수평 정확도 20 m 초과 샘플 제거와 연속 유효 샘플 기준 12 m/s 초과
순간 점프 제거다. 현재 실데이터 재생은 경로 형상 보존을 위해 median window 1을 사용한다.
제거 수와 설정값은
`preprocessing.position_filter`에 기록한다. 원본 GPS는 변경하지 않는다. Unity 가독성을 위한
telemetry 표시 축척은 `PlaybackSpatialMapper` 한 곳에서만 적용하며 canonical ENU 미터 값과
구분한다. 오프라인 세션은 유효한 전체 위치의 East/North 범위를 한 번 계산해 목표 표시
크기에 맞추고, 궤적·기체 위치·카메라가 동일한 계산 결과를 공유한다. 자동 축척은 지도
모델의 측량 축척이나 지리 정합을 변경하지 않으며, 지도 정합 정보가 없는 상태에서 실제
건물 위치와 일치한다고 해석하지 않는다.
씬에서 지정한 세션 시작 Transform(`LogStartPoint`)은 움직이지 않는다.
`PlaybackSpatialMapper`는 시작 Transform의 world position을 세션 콘텐츠의 local space로 한 번만
변환하고, 첫 유효 텔레메트리 위치를 그 지점에 맞춰 드론, 궤적, 카메라에 동일하게 적용한다.
명시적 Transform 참조가 없으면 설정된 이름으로 시작점을 찾아 사용한다.
고정 시작점과 재생 중 위치가 변경되는 UAV avatar는 서로 다른 Transform이어야 하며, 지도
시각 정렬 역시 콘텐츠의 `(0,0,0)`이 아니라 이 시작점의 표시 원점을 기준으로 수행한다.
AR 콘텐츠 배치가 `Start()`에서 변경될 수 있으므로 표시 원점의 world→local 변환은 세션
구성 시점에 다시 계산한다. 이 과정에서도 `LogStartPoint` 자체의 Transform은 변경하지 않는다.
에디터에서 맵과 `LogStartPoint`를 수동 정합한 데모 씬은 자동 AR 전방 배치와 런타임 맵
anchor 정렬, 터치 재배치를 비활성화한다. 각 기능은 명시적으로 켠 경우에만 수동 배치를
덮어쓸 수 있다.
로그의 자동 표시 축척에는 별도의 `logScaleCorrection` 배율을 적용할 수 있으며, 이 값은
원본 ENU 미터 값이 아니라 Unity 표시 크기만 보정한다. 3인칭 카메라는 드론의 수평 forward를
우선 사용해 비행체가 보는 방향을 보여주고, 유효한 방향을 얻지 못하면 이동 방향을 사용한다.
현재 모델 asset의 forward 축은 표시 yaw와 반대이므로 카메라 어댑터에서 이를 명시적으로
반전한다. iwlog2 데모는 두 지도 기준점 사이 `0.662713` Unity unit이 실측 거리 `335 m`에
대응하도록 자동 맞춤 결과에 `0.03556843` 표시 배율을 적용한다.
이 측정으로 얻은 지도 표시 환산은 `1 m = 0.001978247 Unity unit`, 역환산은
`1 Unity unit = 505.497959 m`이다. 현재 iwlog2 세션의 유효 ENU 수평 범위는
East `8.042721 m`, North `26.969652 m`이며, 자동 맞춤 전 scale은
`1.5 / 26.969652 = 0.055618070 Unity unit/m`이다. 여기에 보정 배율을 곱한 최종 로그
표시 scale은 지도 환산과 같은 `0.001978247 Unity unit/m`이다. 이 환산은 현재 두 기준점과
실측값에 대한 데모 정합값이며, 다른 지도·세션에 일반적인 물리 축척으로 적용하지 않는다.
iwlog2 데모의 원본 고도와 품질 정보는 데이터 모델과 UI에 보존하지만, 지도 위 재생에서는
`applyAltitudeChanges=false`로 설정해 시작점 기준의 수직 위치를 고정한다.

### 3.3 AI 분석

AI 파이프라인은 영상 decoder의 presentation timestamp(PTS)를 보존하여 프레임을 추출한다.
탐지 결과는 픽셀 bounding box와 confidence, class를 가지며 tracker가 `track_id`를 부여한다.

```text
Video frame + PTS
      ↓
DetectionEngine
      ├─ YOLO COCO: person, car/bus/truck/motorcycle
      └─ YOLO hazard: fire, smoke
      ↓
Canonical class mapping (person, vehicle, fire, smoke)
      ↓
Multi-object tracking
      ↓
Temporal event rules
      ↓
Structured events ──▶ Optional LLM briefing
```

초기 탐지 범위는 `fire`, `smoke`, `person`, `vehicle`로 제한한다. COCO의 `car`, `bus`,
`truck`, `motorcycle`은 canonical `vehicle`로 통합하되 `source_class_name`을 보존한다.
탐지기는 공통 `DetectionEngine` 인터페이스를 구현하며 COCO와 화재·연기 전용 ONNX 모델을
서로 독립된 adapter로 실행한다. 한 모델의 실패나 미지원 class를 다른 모델의 0건 관측으로
해석하지 않는다.

각 탐지 레코드는 `timestamp_ns`, `session_time_ns`, frame ID, 원본 PTS/time base, 원본 영상
크기, 정규화 bbox, 모델 ID, weights SHA-256, threshold, provider와 추론 시간을 보존한다.
탐지 결과가 없는 분석 프레임도 빈 객체 목록으로 기록한다. 모델 파일은 runtime asset이며
세션 package나 저장소에 포함하지 않는다.

LLM은 원시 영상에 대한 유일한 판정자가 아니라 구조화된 탐지/추적 이벤트의 요약기로 둔다.
브리핑에는 근거 event ID, 생성 모델, prompt/template 버전, 생성 시각을 포함한다. LLM 호출이
실패하거나 비활성화되어도 나머지 세션은 정상적으로 열려야 한다.

영상만으로 탐지된 객체의 정확한 지리 위치는 알 수 없다. 초기 버전의 `detection marker`는
다음 두 종류를 구분해야 한다.

- `platform_position`: 탐지 시점의 카메라/UAV 위치로 표시한 근사 마커
- `estimated_target_position`: 카메라 calibration, 자세, 지면/깊이 모델을 사용해 별도로 계산한 추정 위치

둘을 UI에서 같은 의미로 표시하지 않으며, 위치 추정 방식과 불확실도를 함께 보존한다.

## 4. 시간 모델과 동기화

### Canonical clock

- 저장 형식: UTC Unix epoch 기준 `timestamp_ns: int64`
- 영상 내부 기준: `pts`와 `time_base`를 원본 그대로 보존
- 재생 기준: 세션 시작을 0으로 둔 `session_time_ns`
- UI 기준: 하나의 `PlaybackClock`이 영상, 센서, 궤적, 이벤트를 구동

```text
sensor/device clock ─┐
GPS/UTC clock ───────┼─ clock mapping(offset, drift, confidence) ─▶ timestamp_ns
video PTS ───────────┘
```

metadata에 영상 시작 UTC가 있으면 이를 우선 사용한다. 없으면 수집 이벤트, 파일 metadata,
센서 변화와 영상 단서 등을 이용한 보정이 필요하지만 추정임을 명시한다. clock mapping은
단순 offset뿐 아니라 긴 세션에서 발생할 수 있는 drift도 표현할 수 있어야 한다.

동기화 품질 예시는 `exact`, `metadata`, `estimated`, `unknown`으로 구분하고 예상 오차를
`sync_error_ms`에 기록한다.

## 5. 좌표계와 자세

### 위치

- 원본 지리 좌표: WGS84 latitude/longitude/altitude
- 계산 좌표: 세션 기준점 `origin_wgs84`를 원점으로 한 ENU
- Unity 월드: `x=East`, `y=Up`, `z=North`

지도 FBX의 표시 중심과 배율은 `MapAlignmentPresenter` 한 곳에서만 적용한다. 현재 데모는 명시된
건물 mesh의 옥상 중심을 세션 원점에 맞추고 표시 배율을 적용하지만, telemetry의 ENU 미터 값은
변경하지 않는다. 이 수동 표시 정렬은 검증된 EPSG 정합 또는 측량 결과로 간주하지 않는다.

고도는 수집 앱이 제공하는 ellipsoid altitude인지 mean sea level인지 구분해야 한다. 불명확하면
`altitude_reference: unknown`으로 기록한다. 세션 원점은 기본적으로 첫 번째 품질이 유효한 GPS
샘플을 사용하되 사용자 지정 원점도 지원한다.

### 자세

자세 변환은 아래 frame을 명시적으로 구분한다.

- 센서/기기 body frame
- 카메라 optical frame
- ENU world frame
- Unity world frame

canonical 자세는 body-to-ENU 회전을 나타내는 단위 quaternion `(x, y, z, w)`로 정의한다.
Unity importer에서 ENU→Unity 축 변환을 한 번만 적용한다. Android/iOS 또는 Sensor Logger의
축 정의가 확인되지 않은 경우 경험적으로 부호를 맞추지 말고 해당 샘플을 uncalibrated로 표시한다.

RPY 패널은 저장 계약이 아니라 표시용 파생값이다. 단위 quaternion에서 intrinsic ZYX
(roll-pitch-yaw) 순서로 계산하며 내부 계산은 rad, UI 표시는 명시적으로 deg를 사용한다.
현재 Unity 기체 표시는 source frame 검증 전 임시 동작으로 yaw만 적용한다. ENU의
East→North yaw를 Unity Y축의 North→East 회전으로 변환하며, 직렬화된 offset으로 모델의
forward 축 차이를 보정할 수 있다. roll/pitch와 canonical body-to-ENU 전체 자세 적용은
source frame 검증 후 활성화한다.
`orientation_quality=source_frame_unverified`인 값은 패널에 검증 전 상태를 함께 표시하고,
검증 전 임시 yaw 표시가 활성화된 경우에도 이를 확정된 기체 자세로 간주하지 않는다.

실기체에서는 autopilot body frame(대개 FRD/NED 계열)과 카메라 gimbal frame이 추가되므로,
frame graph 형태의 변환 체인을 유지하는 것이 좋다.

## 6. 공통 데이터 모델

최소 도메인 엔터티는 다음과 같다.

| 엔터티 | 주요 필드 |
|---|---|
| Session | session_id, schema_version, source_type, platform_type, start/end time |
| ClockMapping | source_clock, offset, drift, quality, error estimate |
| GeoOrigin | latitude, longitude, altitude, altitude_reference |
| PlatformState | timestamp_ns, ENU position, quaternion, velocity, quality |
| SensorSample | timestamp_ns, sensor_type, vector/scalar value, unit, quality |
| VideoStream | file/stream URI, codec, PTS mapping, camera calibration |
| Detection | timestamp_ns, frame/PTS, bbox, class, confidence, track_id |
| ModelProvenance | model_id, weights hash, class order, threshold, provider, license |
| Event | event_id, time range, type, severity, evidence IDs, position estimate |
| Briefing | time range, text, evidence event IDs, model/template metadata |

실시간 시스템에서도 같은 엔터티를 message로 전달하되 `sequence_number`, 수신 시각, 지연,
연결 상태를 추가한다.

## 7. Unity 세션 패키지

초기 구현은 디버깅이 쉽고 Unity에서 읽기 쉬운 파일 묶음으로 시작한다.

```text
session_<id>/
├─ manifest.json              # 스키마, provenance, 시간/좌표, 파일 인덱스
├─ telemetry.csv              # 공통 timeline의 위치·자세·핵심 센서
├─ sensors/                   # 선택적 고주파 센서 파일
├─ video/
│  └─ camera.mp4
├─ detections.jsonl
├─ events.jsonl
├─ briefing.json              # 선택 사항
└─ quality_report.json
```

대용량 세션에서 CSV/JSONL 성능이 문제가 되면 내부 저장을 Parquet 등으로 바꿀 수 있지만,
Unity runtime이 직접 복잡한 분석 포맷을 해석하게 만들기보다는 export 단계에서 재생 친화적인
chunk/binary 포맷을 추가한다. `manifest.json`이 파일 포맷과 버전을 선언한다.

### Manifest 필수 항목 예시

```json
{
  "schema_version": "1.0.0",
  "session_id": "2026-07-23-demo-001",
  "source_type": "sensor_logger_zip",
  "platform_type": "smartphone_proxy_uav",
  "time": {
    "basis": "utc_unix_ns",
    "start_ns": 0,
    "end_ns": 0,
    "sync_quality": "metadata"
  },
  "coordinates": {
    "geodetic": "WGS84",
    "local": "ENU",
    "unity_mapping": "x=east,y=up,z=north"
  },
  "files": []
}
```

위 값의 0은 문서 예시일 뿐 실제 exporter에서는 유효한 epoch 값을 넣는다. 정식 계약은
`schemas/session-manifest-v1.schema.json`이며, Python exporter는 외부 패키지 없이 핵심 불변 조건을
검사한 뒤 manifest를 기록한다. `files`에는 세션 패키지 기준 상대 경로, 역할, 형식, SHA-256을
기록하며 상위 디렉터리를 참조하는 경로는 허용하지 않는다.

## 8. Unity GCS 구성

```text
SessionDataSource / LiveDataSource
              ↓
       SessionRepository
              ↓
        PlaybackClock
     ┌────────┼───────────────┐
     ▼        ▼               ▼
VideoPanel  WorldView     Timeline/Event Store
 + boxes    UAV/track       ├─ SensorGraph
                           ├─ EventLog
                           └─ BriefingPanel
```

### 런타임 컴포넌트

- `IDataSource`: 오프라인 세션과 실시간 연결의 공통 인터페이스
- `SessionRepository`: manifest와 chunk를 로드하고 시간 범위 query 제공. 오프라인 importer는
  telemetry를 읽기 전에 manifest major version, UTC 시간 범위, ENU→Unity 축 계약, 상대 경로와
  SHA-256을 검증한다.
- `PlaybackClock`: play/pause/seek/speed 및 현재 `session_time_ns` 관리
- `VideoController`: clock에 맞는 video time 설정 및 drift 보정
- `PlatformPresenter`: 보간된 위치·자세로 가상 UAV 표시
- `TrajectoryRenderer`: 전체 또는 구간 궤적 렌더링
- `DetectionOverlay`: 현재 프레임과 연결된 bbox 표시
- `Map/WorldView`: ENU 기반 3D 공간과 탐지 위치 마커 표시
- `SensorGraphPanel`: 선택 센서를 window 단위로 표시
- `EventLogPanel`: event 선택 시 해당 시각으로 seek
- `BriefingPanel`: event 근거와 함께 브리핑 표시

Unity UI Toolkit 또는 uGUI 중 하나를 프로젝트 초기에 선택한다. 데이터/재생 계층은 UI 기술에
의존하지 않아야 한다.

### 8.6 2D 비행 경로 표시

Unity의 2D 미니맵은 정규화된 telemetry를 다시 파싱하거나 좌표 변환하지 않는다.
`SessionRepository`의 위치 표본을 `PlaybackSpatialMapper`로 표시 좌표에 투영해 전체 경로를 한 번
생성하고, 현재 위치 표식만 공통 `PlaybackClock`의 `TimeChanged` 이벤트에 맞춰 갱신한다. 따라서
3D 기체, 궤적, 수치 HUD와 2D 경로가 같은 재생 시점을 공유한다. 미니맵 정규화는 화면 표시 전용이며
세션의 canonical ENU 값이나 물리 단위를 변경하지 않는다.

## 9. 실기체 확장 경로

실기체 적용은 기존 파일 파이프라인을 폐기하지 않고 live adapter를 추가하는 방식으로 진행한다.

| 오프라인 현재 | 실기체 확장 |
|---|---|
| Sensor Logger ZIP importer | MAVLink/ROS 2/vendor telemetry adapter |
| MP4 file + PTS | RTSP/WebRTC 등 live video + RTP timestamp |
| batch preprocessing | bounded buffer 기반 streaming normalization |
| session files | live message bus + 동시 session recorder |
| `SessionDataSource` | `LiveDataSource` |
| 재생 clock | wall/vehicle clock, 지연 보정이 포함된 live clock |

실시간 입력도 동시에 canonical session으로 기록하여, 비행 후 같은 Unity 화면에서 replay할 수
있게 한다. 제어 명령 채널은 관측/시각화 채널과 별도 보안 경계로 두며 초기 프로젝트 범위에는
포함하지 않는다.

## 10. 장애 및 품질 처리

- 일부 센서 누락: 가능한 패널만 활성화하고 manifest warning 표시
- GPS 품질 저하: 위치를 순간 이동시키지 말고 invalid 구간과 accuracy를 시각화
- 영상 지연/누락: 마지막 bbox를 무기한 유지하지 않고 유효 기간 적용
- AI 지연/실패: 분석 상태를 표시하되 원본 재생은 계속
- 손상된 세션: schema와 checksum 검사 후 사용자에게 구체적인 파일 오류 제공
- 실시간 연결 끊김: reconnect 상태와 마지막 수신 시각 표시, 기존 궤적 보존

## 11. 단계별 구현 제안

### Phase 1 — 데이터 계약과 최소 재생

- 작은 익명화/합성 Sensor Logger fixture 확보
- manifest schema와 Python canonical model 정의
- ZIP 탐색, timestamp 정규화, GPS→ENU 변환
- Unity에서 영상, UAV 위치, 궤적을 동일 clock으로 재생

### Phase 2 — 센서·자세·품질

- 센서 리샘플링과 quality flag
- 기기 frame 검증 및 quaternion 변환
- 센서 그래프, 자세 표시, quality report UI

### Phase 3 — AI 분석

- 프레임 PTS 보존 추출, YOLO 탐지, tracker
- bbox overlay, 이벤트 로그, 근사/추정 위치 마커 구분
- 선택적 LLM 브리핑과 evidence 연결

### Phase 4 — 실시간 준비

- `IDataSource`와 live clock/buffer 구현
- 녹화된 live message를 기존 session package로 export
- 지연, 순서 뒤바뀜, 연결 끊김 시뮬레이션 테스트

### Phase 5 — 실기체 연동

- 선택한 autopilot/영상 프로토콜 adapter
- frame graph에 autopilot, airframe, gimbal, camera calibration 추가
- 현장 테스트 전 안전·보안·개인정보 요구사항 별도 검토

## 12. 우선 확정해야 할 설계 결정

구현 시작 전에 실제 Sensor Logger 샘플 하나를 기준으로 다음을 확인한다.

1. 각 CSV의 timestamp 의미와 단위, 영상 시작 시각 metadata 유무
2. Orientation 값의 표현(Euler/quaternion)과 world/device frame 정의
3. GPS altitude와 accuracy 필드 의미
4. 대상 Unity 버전과 UI Toolkit/uGUI 선택
5. 목표 OS, 최대 세션 길이, 센서 주기, 영상 해상도
6. YOLO 배치 실행 위치(Python 사전 분석 또는 향후 실시간 inference server)
7. 실제 객체 지리 위치 추정이 필요한지, 탐지 당시 플랫폼 위치만 필요한지

이 결정들은 `docs/adr/`에 한 항목씩 기록하면 구현 중 좌표계와 포맷이 흔들리는 것을 줄일 수 있다.

## 13. 오프라인 화재·연기 영상 분석 어댑터

`tools/analyze_fire_video.py`는 별도 설치된 YOLO backend를 오프라인 입력 어댑터로 호출한다.
결과는 버전, 모델 해시, threshold, 실행 장치, `session_time_ns`, UTC `timestamp_ns`와
좌상단 원점의 정규화 bbox를 기록한다. Unity는 이를 선택적 파생 데이터로 읽으므로 분석 파일이
없거나 잘못되어도 telemetry와 지도 재생은 계속한다. 영상과 bbox는 공통 `PlaybackClock`을 구독한다.
