# AR-Based Intelligent GCS 
(with. 인하미래기술팀: 한주헌, 이수항, 박은호, 한태희) 

스마트폰으로 수집한 영상, GPS, 자세 및 IMU 로그를 정규화하고 AI로 분석한 뒤 Unity 기반 Ground Control Station에서 동기 재생·시각화하는 프로젝트입니다.

현재 구현은 저장된 Sensor Logger 데이터를 사용하는 오프라인 재생을 중심으로 하며, 향후 실기체 UAV의 실시간 영상·텔레메트리도 동일한 공통 데이터 모델과 Unity UI에 연결할 수 있도록 어댑터 경계를 분리합니다. 실제 기체 제어와 자동 명령 전송은 현재 범위에 포함되지 않습니다.

## 주요 기능

- Sensor Logger ZIP 및 추출 디렉터리의 안전한 검증
- GPS, 가속도, 각속도, 자세 데이터 정규화
- UTC Unix epoch 나노초 기반 타임라인
- WGS84 보존 및 로컬 ENU 좌표 생성
- Unity `PlaybackClock` 기반 동기 재생
- 3D 지도, UAV 모델, 비행 궤적, HUD 및 2D 미니맵
- 데스크톱 재생과 모바일 AR 기능의 런타임 분리
- YOLO 기반 화재·연기 탐지 결과와 영상 bounding box 표시
- AI 결과가 없거나 잘못되어도 기본 텔레메트리 재생 유지

## 시스템 구조

```mermaid
flowchart LR
    SL["Sensor Logger<br/>ZIP · CSV · MP4"] --> OFF["Offline Adapter"]
    UAV["실기체 UAV<br/>telemetry · video"] -.-> LIVE["Live Adapter"]
    OFF --> PIPE["Python ingest / preprocess"]
    PIPE --> MODEL["Normalized Session"]
    LIVE -.-> MODEL
    MODEL --> EXP["Session Export"]
    MODEL -.-> AI["YOLO / tracking / briefing"]
    AI -.-> EXP
    EXP --> REPO["Unity SessionRepository"]
    REPO --> CLOCK["PlaybackClock"]
    CLOCK --> WORLD["3D map · UAV · trajectory"]
    CLOCK --> UI["HUD · mini-map"]
    CLOCK --> VIDEO["video · detection overlay"]
```

전처리 이후의 핵심 경계는 `Normalized Session`입니다. Unity는 원본 수집 형식을 직접 해석하지 않고 정규화된 세션과 선택적인 AI 파생 결과만 읽습니다.

## 요구 환경

- Python 3.11 이상
- Unity `6000.5.4f1`
- AR Foundation `6.5.0`
- Android AR 실행 시 ARCore 지원 기기
- 화재·연기 분석 실행 시 OpenCV, ONNX Runtime 및 별도 YOLO backend/model
- Unity 영상 재생에는 H.264/AAC MP4 권장

Python 전처리와 Unity export는 네트워크 또는 외부 AI API 없이 실행할 수 있습니다.

## Python 사용법

저장소 루트에서 모듈 경로를 설정합니다.

```powershell
$env:PYTHONPATH = "python/src"
```

Sensor Logger 입력을 검증하고 import manifest를 생성합니다.

```powershell
python -m gcs_pipeline import `
  --source "경로\SensorLogger.zip" `
  --output "artifacts\import-manifest.json"
```

추출된 Sensor Logger 디렉터리를 정규화합니다.

```powershell
python -m gcs_pipeline preprocess `
  --source "경로\SensorLogger" `
  --output-dir "artifacts\session" `
  --rate-hz 20
```

주요 산출물은 `session-manifest.json`과 `telemetry.csv`입니다. 실제 GPS와 기기 정보가 포함될 수 있으므로 `artifacts/`와 Unity의 로컬 세션 데이터는 Git에서 제외됩니다.

## 화재·연기 영상 분석

`tools/analyze_fire_video.py`는 영상을 샘플링하여 fire/smoke 탐지 결과를 Unity용 JSON으로 생성합니다. 모델 경로, 가중치 SHA-256, confidence threshold, 실행 장치와 시간 기준이 결과에 기록됩니다.

```powershell
python tools/analyze_fire_video.py `
  "경로\input.mp4" `
  "unity\Assets\StreamingAssets\HazardSession\detections.json" `
  --backend "경로\backend" `
  --model "경로\best.onnx" `
  --manifest "unity\Assets\StreamingAssets\Session\session-manifest.json"
```

Unity에서 사용할 영상은 다음 위치에 둡니다.

```text
unity/Assets/StreamingAssets/HazardSession/
├─ detections.json
└─ video.mp4
```

HEVC/H.265 영상은 Windows의 Unity VideoPlayer에서 디코더 설치 상태에 따라 정지 화면이나 재생 오류가 발생할 수 있습니다. 이 경우 H.264/YUV420p MP4로 변환합니다.

```powershell
ffmpeg -i "input.mp4" -c:v libx264 -crf 18 -pix_fmt yuv420p `
  -movflags +faststart -c:a aac "video.mp4"
```

영상과 탐지 결과에는 개인정보가 포함될 수 있어 `HazardSession/` 전체가 Git에서 제외됩니다.

## Unity 실행법

1. Unity Hub에서 `unity/` 디렉터리를 프로젝트로 추가합니다.
2. Unity Editor `6000.5.4f1`로 프로젝트를 엽니다.
3. `Assets/Scenes/ARMapDemo.unity` 씬을 엽니다.
4. 정규화 세션을 `Assets/StreamingAssets/Session/`에 배치합니다.
5. 선택적으로 화재·연기 분석 파일을 `Assets/StreamingAssets/HazardSession/`에 배치합니다.
6. Play Mode에서 궤적, UAV, HUD, 영상과 탐지 overlay의 동기화를 확인합니다.

데스크톱 Editor에서는 AR 카메라 추적 기능을 비활성화하고 일반 재생 카메라를 사용합니다. 지원 모바일 빌드에서는 AR 배치 설정에 따라 AR Foundation 구성 요소가 활성화됩니다.

## 테스트

```powershell
$env:PYTHONPATH = "python/src"
python -m pytest python/tests -q
```

테스트는 timestamp 정규화, 좌표 변환, 위치 필터와 Sensor Logger 입력 검증 등을 다룹니다.

## 데이터 계약

- 정규화 시간: UTC Unix epoch `timestamp_ns` (`int64`, nanoseconds)
- 지리 좌표: WGS84 latitude/longitude (`degree`), altitude (`m`)
- 로컬 좌표: ENU의 East, North, Up (`m`)
- Unity 좌표: `x=East`, `y=Up`, `z=North`
- 자세: 단위 quaternion `(x, y, z, w)`
- 물리량: SI 단위 우선
- 결측 또는 불확실한 값: 임의의 `0` 대신 null 또는 quality flag

화면 가독성을 위한 평행 이동, 회전과 축척은 Unity 표시 계층에서만 적용하며 원본 WGS84/ENU 값을 변경하지 않습니다.

## 저장소 구조

```text
.
├─ docs/       # 아키텍처, 통합 계획과 개발 로드맵
├─ python/     # ingest, 전처리, 공통 계약과 테스트
├─ schemas/    # 버전이 지정된 데이터 스키마
├─ tools/      # 분석 및 검증 보조 도구
└─ unity/      # Unity AR GCS 프로젝트
```

자세한 설계는 [아키텍처 문서](docs/ARCHITECTURE.md), 단계별 개발 방향은 [프로젝트 계획](docs/PROJECT_PLAN.md)을 참고하세요.

## 보안 및 개인정보

- 실제 GPS, 영상, 기기 식별자, API 키와 모델 가중치를 커밋하지 않습니다.
- 원본 데이터는 변경하지 않고 파생 결과는 재생성 가능하게 유지합니다.
- 외부 ZIP은 경로 순회, 비정상적인 압축 크기와 지원하지 않는 형식을 검사합니다.
- AI 분석 실패가 기본 텔레메트리와 GCS 재생을 중단하지 않도록 분리합니다.

## 라이선스

현재 저장소에는 별도의 오픈소스 라이선스가 지정되어 있지 않습니다. 코드, 모델 및 3D asset을 복사하거나 재배포하기 전에 각각의 권리와 배포 조건을 확인하세요.
