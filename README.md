# AR-Based Intelligent GCS 
(with. 인하미래기술팀: 한주헌, 이수항, 박은호, 한태희) 

스마트폰과 향후 UAV에서 수집한 영상·GPS·IMU 데이터를 정규화하고, Unity 기반 AR Ground
Control Station에서 동기 재생·3D 시각화·분석하기 위한 프로젝트입니다.

현재 버전은 **저장된 스마트폰 센서 로그를 읽기 전용 UAV 비행으로 재생하는 오프라인 디지털
섀도**에 집중합니다. 실제 기체 제어나 자동 명령 전송은 구현 범위에 포함하지 않습니다.

## 주요 기능

- Sensor Logger ZIP 및 추출 디렉터리의 안전한 검사
- GPS·가속도·각속도·자세 데이터 정규화
- UTC Unix epoch 나노초 기반 타임라인
- WGS84 좌표 보존 및 로컬 ENU 좌표 생성
- Unity 공통 `PlaybackClock` 기반 동기 재생
- 3D 지도, UAV avatar, 비행 궤적 및 2D 미니맵 표시
- 위치·고도·RPY·센서 품질 HUD
- 로그 이동 범위에 따른 화면 표시 축척 자동 조절
- AR Foundation 기반 데스크톱 시뮬레이션 및 Android AR 확장 기반

## 시스템 흐름

실선은 현재 오프라인 구현, 점선은 같은 공통 데이터 모델을 사용하는 확장 경로입니다.

```mermaid
flowchart LR
    subgraph input["입력 소스와 어댑터"]
        SL["Sensor Logger<br/>ZIP · CSV · MP4"] --> OFF["Offline Adapter"]
        UAV["실기체 UAV<br/>telemetry · video"] -.-> LIVE["Live Adapter"]
    end

    subgraph python["Python gcs_pipeline"]
        OFF --> ING["Ingest<br/>검증 · provenance"]
        ING --> PRE["Preprocess<br/>UTC ns · SI · WGS84/ENU"]
        PRE --> MODEL["Normalized Session<br/>공통 데이터 모델"]
        LIVE -.-> MODEL
        MODEL --> EXP["Session Export"]
        MODEL -.-> AI["AI Analysis<br/>detect · track · event"]
        AI -.-> EXP
    end

    subgraph unity["Unity AR GCS"]
        EXP --> DS["IDataSource<br/>SessionDataSource / LiveDataSource"]
        DS --> REPO["SessionRepository"]
        REPO --> CLOCK["PlaybackClock"]
        CLOCK --> WORLD["3D map · UAV · trajectory"]
        CLOCK --> UI["HUD · graph · mini-map"]
        CLOCK -.-> VIDEO["video · detection overlay"]
    end
```

핵심 경계는 `Normalized Session`입니다. 오프라인 파일과 향후 실시간 UAV 입력은 서로 다른
어댑터를 사용하지만, 전처리 이후에는 같은 시간·좌표·단위·품질 계약을 사용합니다. Unity는
원본 수집 형식을 해석하지 않고 정규화된 데이터의 재생과 사용자 상호작용만 담당합니다.

### 위치 추정과 지도 정합

```mermaid
flowchart LR
    GPS["스마트폰 GPS<br/>절대 위치 · 정확도"] --> FUSION["센서 융합<br/>canonical ENU trajectory"]
    IMU["가속도 · 각속도 · 자세<br/>단기 이동"] --> FUSION
    FUSION --> RAW["WGS84 + ENU<br/>원본 물리 좌표 보존"]
    RAW --> MAP["A/B/C control points<br/>2D map display calibration"]
    MAP --> UNITY["Unity 표시 좌표<br/>x=East · y=Up · z=North"]
```

현재 구현은 GPS 필터링과 20 Hz 보간까지 제공하며 GPS·IMU 센서 융합은 후속 단계입니다.
융합 시 GPS는 절대 위치와 장기 오차 보정, IMU는 GPS 사이의 짧은 이동 추정에 사용합니다.
A/B/C 기준점 보정은 지도 표시 단계에만 적용하고 canonical WGS84/ENU 값은 변경하지 않습니다.
GPS 누락 또는 낮은 신뢰도는 임의의 0이 아니라 `position_valid`와 quality flag로 표현합니다.

## 현재 구현 상태

| 영역 | 상태 |
|---|---|
| Sensor Logger 입력 검사 | 구현됨 |
| GPS·IMU 전처리 및 ENU 변환 | 구현됨 |
| Unity session 로딩 및 재생 clock | 구현됨 |
| 3D 궤적·UAV·HUD·미니맵 | 구현됨 |
| 로그 범위 기반 자동 화면 맞춤 | 구현됨 |
| 영상 PTS와 telemetry 동기화 | 예정 |
| YOLO 탐지·추적·이벤트 | 예정 |
| 근거 기반 AI 브리핑 | 예정 |
| 실시간 UAV 연결 및 제어 | 장기 계획 |

## 요구 환경

- Python 3.11 이상
- Unity `6000.5.4f1`
- AR Foundation `6.5.0`
- Android AR 실행 시 ARCore 지원 기기

Python 전처리는 외부 API나 네트워크 연결 없이 실행할 수 있습니다.

## Python 사용법

저장소 루트에서 Python 모듈 경로를 설정합니다.

PowerShell:

```powershell
$env:PYTHONPATH = "python/src"
```

Sensor Logger ZIP 또는 추출 디렉터리를 안전하게 검사하고 manifest를 생성합니다.

```powershell
python -m gcs_pipeline import `
  --source "경로\SensorLogger.zip" `
  --output "artifacts\import-manifest.json"
```

전처리는 현재 추출된 Sensor Logger 디렉터리를 입력으로 사용합니다.

```powershell
python -m gcs_pipeline preprocess `
  --source "경로\SensorLogger" `
  --output-dir "artifacts\session" `
  --rate-hz 20
```

생성되는 주요 파일:

```text
artifacts/session/
├─ session-manifest.json
└─ telemetry.csv
```

실제 GPS와 기기 정보가 포함될 수 있으므로 `artifacts/`, 원본 로그 및 생성된 session 데이터는
Git에 커밋하지 않습니다.

## Unity 실행법

1. Unity Hub에서 `unity/` 디렉터리를 프로젝트로 추가합니다.
2. Unity Editor `6000.5.4f1`로 프로젝트를 엽니다.
3. `Assets/Scenes/ARMapDemo.unity` 씬을 엽니다.
4. 전처리 결과를 `unity/Assets/StreamingAssets/Session/`에 복사합니다.
5. Play Mode를 실행해 궤적, UAV, HUD와 재생 컨트롤을 확인합니다.

`StreamingAssets/Session/`은 실제 위치 정보가 포함될 수 있어 Git에서 제외됩니다.

## 테스트

```powershell
$env:PYTHONPATH = "python/src"
python -m pytest python/tests -q
```

현재 Python 테스트는 timestamp 정규화, 좌표 처리, 위치 필터와 Sensor Logger 입력 검사를
검증합니다. Unity importer 계약 테스트는 후속 작업으로 추가할 예정입니다.

## 좌표 및 데이터 계약

- 정규화 시간: UTC Unix epoch `timestamp_ns` (`int64`, nanoseconds)
- 지리 좌표: WGS84 latitude/longitude (`degree`) 및 altitude (`m`)
- 로컬 좌표: ENU — East, North, Up (`m`)
- Unity 좌표: `x=East`, `y=Up`, `z=North`
- 자세: unit quaternion, `(x, y, z, w)`
- 단위: SI 단위 우선
- 결측 또는 불확실한 값: 임의의 `0` 대신 null 또는 quality flag

화면 가독성을 위한 확대·축소와 회전은 Unity 표시 계층에서만 적용하며 원본 좌표를 변경하지
않습니다. 3D 지도와 GPS의 측량 수준 정합에는 별도의 기준점·북쪽 방향·지도 축척 정보가
필요합니다.

## 저장소 구조

```text
.
├─ docs/          # 아키텍처, 통합 계획, 개발 로드맵
├─ python/        # ingest, 전처리, 공통 계약 및 테스트
├─ schemas/       # 버전이 지정된 데이터 스키마
└─ unity/         # Unity AR GCS 프로젝트
```

상세 설계는 [아키텍처 문서](docs/ARCHITECTURE.md), 단계별 개발 방향은
[프로젝트 계획](docs/PROJECT_PLAN.md)을 참고하세요.

## 보안 및 개인정보

- 실제 GPS, 영상, 기기 식별자 및 API 키를 커밋하지 않습니다.
- 원본 데이터는 변경하지 않고 파생 결과는 재생성 가능하게 유지합니다.
- 외부 ZIP의 경로 순회, 비정상 압축 크기 및 지원하지 않는 형식을 검사합니다.
- AI 기능 실패가 기본 telemetry 재생을 중단시키지 않도록 분리합니다.

## 라이선스

현재 저장소에는 별도의 오픈소스 라이선스가 지정되어 있지 않습니다. 코드나 포함된 3D asset을
재사용·재배포하기 전에 각각의 권리와 배포 조건을 확인하세요.
