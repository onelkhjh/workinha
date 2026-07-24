# AR·AI 기반 GCS 및 UAV 디지털 트윈 개발 계획

## 1. 문서 목적

이 문서는 프로젝트의 최종 방향, 현재 구현 범위, 단계별 개발 순서와 완료 기준을 한곳에서 관리한다.
데이터 계약과 모듈 경계의 기준은 `docs/ARCHITECTURE.md`이며, 이 문서는 그 아키텍처를 실제 작업
순서로 풀어낸 실행 계획이다. 구현 상태가 바뀌면 해당 작업과 같은 변경에서 이 문서도 갱신한다.

## 2. 프로젝트 목표

스마트폰 또는 UAV에서 수집한 영상·GPS·IMU 데이터를 이용해 현실 공간과 Unity 가상환경을
동기화한다. Unity GCS는 AR 형태로 비행·탐지 정보를 시각화하고, YOLO 탐지·추적 결과와 이를
근거로 한 LLM 상황 브리핑을 함께 제공한다.

현재는 저장된 스마트폰 로그를 재생하는 **오프라인 디지털 섀도**를 구현한다. 이후 준실시간 입력,
실기체 실시간 연동, 운영자 승인 기반 양방향 제어, 예측 시뮬레이션 순서로 확장한다.

현재 작업 범위에서는 실제 드론을 띄우거나 조종하지 않는다. Unity의 UAV는 저장된 로그의 위치와
상태를 표현하는 읽기 전용 avatar이며, Rigidbody 비행·키보드 조작·명령 송신은 보류한다.

권장 프로젝트 제목은 다음과 같다.

> 스마트폰 센서 로그 기반 AR·AI 통합형 GCS 및 UAV 디지털 트윈 확장 연구

## 3. 변하지 않는 설계 원칙

- 오프라인 `SessionDataSource`와 실시간 `LiveDataSource`는 같은 데이터 소스 계약을 구현한다.
- 전처리 이후에는 입력 장치와 무관한 normalized session 모델을 사용한다.
- 원본 ZIP·영상·로그는 변경하지 않고 파생 데이터는 재생성 가능하게 유지한다.
- 시간은 UTC Unix epoch `timestamp_ns: int64` 나노초, 계산 좌표는 ENU, 단위는 SI를 기준으로 한다.
- Unity 축 변환은 `x=East`, `y=Up`, `z=North`로 한 곳에서만 수행한다.
- 영상은 프레임 번호가 아니라 PTS와 UTC mapping을 통해 센서 timeline과 동기화한다.
- AI 분석 실패 또는 지연이 영상·센서 재생과 기본 GCS 기능을 막지 않아야 한다.
- 관측 당시 플랫폼 위치와 추정 대상 위치를 구분하고, 추정 위치에는 근거와 불확실도를 표시한다.
- LLM은 구조화된 탐지·추적 이벤트만 근거로 사용하고 관측되지 않은 사실을 단정하지 않는다.
- LLM이 실제 기체를 직접 제어하지 않는다. 모든 명령은 검증과 운영자 승인을 거친다.

## 4. 목표 시스템 구조

```text
현실 데이터 수집
  스마트폰 / 향후 UAV
  video · GPS · orientation · IMU · 상태 · timestamp
                 │
                 ▼
Python 데이터 통합
  안전한 ingest · 정규화 · 시간 동기화 · ENU 변환 · 센서 품질 처리
                 │
        ┌────────┴────────┐
        ▼                 ▼
AI 분석                  Session Export
YOLO · tracking          manifest · telemetry · video
events · briefing        detections · events · quality
        └────────┬────────┘
                 ▼
Unity AR·Digital Twin GCS
shared PlaybackClock · video overlay · 2D/3D map · UAV pose
trajectory · detection markers · event log · AI briefing
                 │
                 ▼
향후 실시간·제어
WebRTC · telemetry transport · live buffer · recorder
validated command · operator approval · UAV adapter
```

## 5. 핵심 기능 영역

### 5.1 AR 상황 시각화

- 카메라 영상과 비행정보 HUD
- YOLO bounding box, 객체명, 신뢰도, track ID
- 위치·고도·속도·자세·방위·경과시간·데이터 품질
- 2D·3D 지도상의 현재 위치, 진행 방향, 이동 궤적
- 탐지 시점의 플랫폼 위치와 별도 추정된 대상 위치
- 관심·위험 구역, 목표 지점, 시간별 이벤트 마커
- GPS/영상/AI 누락 또는 지연 상태 표시

AR은 두 표현을 구분한다.

1. **영상 좌표 AR:** 카메라 영상 위 HUD와 bounding box
2. **공간 정합 AR:** 보정된 카메라·지도·자세 정보로 실제 공간 위치에 고정하는 표시

초기 단계에서는 영상 좌표 AR과 플랫폼 위치 마커를 우선 구현한다. 대상의 실제 지리 위치를
표시하려면 카메라 intrinsic/extrinsic, 자세 frame, 지면 또는 깊이 모델이 검증되어야 한다.

### 5.2 AI 영상 분석

- 초기 canonical class는 `fire`, `smoke`, `person`, `vehicle`로 제한
- YOLO COCO 모델은 사람·차량, 화재·연기 전용 YOLO 모델은 위험 객체를 담당
- COCO `car`·`bus`·`truck`·`motorcycle`은 `vehicle`로 정규화하고 원본 class 보존
- 객체 추적과 동일 객체 중복 이벤트 억제
- 신뢰도, 최초/최종 관측 시각, 지속시간, 최대 신뢰도 집계
- 새 객체, 지속 관측, 객체 수 증가, 위험구역 진입, 추적 소실, 센서 이상 이벤트 생성
- 모델명, weights SHA-256, threshold, 실행 장치와 분석 버전 기록

구체적인 참고 구현 채택 범위와 데이터 계약은 `docs/INTEGRATION_PLAN.md`를 따른다.

### 5.3 LLM 상황 브리핑

- 이벤트 즉시 브리핑
- 일정 구간 정기 브리핑
- 임무 종료 종합보고
- 이벤트·위치·이동·센서 품질에 대한 자연어 질의응답
- 답변마다 근거 event ID와 생성 모델·template version 기록
- 네트워크/API 부재 시 브리핑만 비활성화하고 나머지 기능은 계속 동작

### 5.4 디지털 트윈 확장

- 현실 위치·자세·상태를 Unity 가상 UAV에 반영
- 실제 환경과 3D 지도 좌표 정합
- 실시간 데이터 상태, 지연, 누락, 연결 끊김 표시
- 임무 명령 전송과 session 동시 기록
- 경로·충돌·배터리·통신 위험 예측 및 대안 시뮬레이션

## 6. 현재 구현 상태

### 완료 또는 기반 구현

- [x] Sensor Logger 디렉터리 alias 기반 파일 탐색
- [x] timestamp 정렬과 중복 처리
- [x] GPS WGS84 → ENU 및 EPSG:5186 계산
- [x] orientation quaternion 정규화와 frame 미검증 품질 표시
- [x] 위치·자세·가속도·각속도 공통 timeline 리샘플링
- [x] `manifest.json`/`telemetry.csv` 생성과 SHA-256 기록
- [x] Unity manifest major version, 상대 경로, checksum, 시간 범위 검증
- [x] 공통 `PlaybackClock`, data source/repository 기본 계층
- [x] 가상 UAV 위치·자세, 궤적, 지도 정합 및 기본 재생 UI 기반
- [x] 공식 Unity 프로젝트를 `unity/`로 통합
- [x] Python 단위 테스트 6개 통과 및 Unity 스크립트 배치 컴파일 성공
- [x] `references/12345` 드론 모델을 로그 기반 읽기 전용 playback avatar로 이식
- [x] 위치·속도·GPS 정확도·RPY·가속도·각속도 비행로그 HUD 구현

### 아직 필요한 핵심 기능

- [ ] Sensor Logger ZIP의 안전한 제한 추출과 preprocess 연결
- [ ] 익명화된 end-to-end session fixture
- [ ] Python exporter → Unity importer 계약 자동화 테스트
- [ ] MP4 PTS 추출과 UTC mapping
- [ ] Unity 영상 패널과 seek/drift 보정
- [ ] YOLO 탐지 결과 계약과 batch inference
- [ ] 객체 추적, event rule, detection/event JSONL
- [ ] 영상 bounding box overlay와 지도 관측 마커
- [ ] 근거 기반 LLM briefing과 offline fallback
- [ ] 통합 GCS 화면과 임무 종료 보고서
- [ ] `references/12345` 드론 prefab·UI 시각 요소의 출처 확인 및 선별 이식
- [ ] COCO 사람·차량 + 화재·연기 전용 YOLO의 공통 `DetectionEngine`

## 7. 단계별 개발 로드맵

### Phase 1 — 로그 기반 재생 기반 완성 (현재 최우선)

목표는 임의의 로컬 파일에 의존하지 않고, 하나의 합성 session fixture가 Python에서 생성되어
Unity에서 검증·재생되는 최소 end-to-end 경로를 완성하는 것이다.

작업:

1. ZIP zip-slip, 압축 크기·파일 수 제한, 지원 확장자 검증
2. 작은 합성 Sensor Logger ZIP fixture 추가
3. session export 명령과 atomic output 작성
4. manifest schema와 Python producer 검증 테스트 강화
5. 같은 fixture를 사용하는 Unity EditMode importer 테스트
6. 누락 파일, 잘못된 hash, 경로 순회, 시간 불일치 오류 UI 검증

완료 기준:

- 한 명령으로 fixture에서 session package를 재생성할 수 있다.
- Python 테스트와 Unity EditMode 테스트가 모두 통과한다.
- Unity가 package를 열어 같은 clock으로 UAV 자세와 궤적을 재생한다.

### Phase 2 — 영상 동기화와 AR HUD

작업:

1. 영상 stream/codec/time base/PTS와 시작 UTC 수집
2. clock mapping의 offset, drift, quality, sync error 기록
3. Unity `VideoController`와 shared `PlaybackClock` 연결
4. 재생·정지·seek·배속 시 영상/telemetry 동기화
5. 위치·속도·고도·RPY·방위·품질 상태 HUD
6. 2D 지도 기본 패널과 3D view 동시 재생

완료 기준:

- 알려진 PTS fixture에서 seek 전후 동기 오차가 설정된 허용치 이내다.
- 영상이 없거나 손상돼도 telemetry와 지도 재생은 가능하다.
- frame semantics 미검증 자세는 화면에서 명확히 경고한다.

### Phase 3 — YOLO 탐지·추적·이벤트

작업:

1. detection, model manifest, track, event schema 정의
2. PTS 보존 frame extraction과 공통 `DetectionEngine` 정의
3. YOLO COCO `person`/`vehicle` adapter와 class allowlist
4. YOLO hazard `fire`/`smoke` adapter와 결과 병합
5. tracker와 track 요약 통계
6. 설정 가능한 event rule engine
7. detection/event JSONL export와 provenance 기록
8. Unity bounding box overlay, event log, 관측 위치 marker

완료 기준:

- 동일 fixture와 고정 설정에서 결정적 구조 결과를 생성한다.
- 같은 track이 프레임별 새 이벤트로 중복 기록되지 않는다.
- bbox는 정확한 PTS에만 나타나며 유효시간 후 사라진다.
- AI 실패 상태에서도 Phase 1·2 기능이 정상 동작한다.

### Phase 4 — LLM 브리핑과 임무 보고

작업:

1. event 근거만 받는 briefing input schema
2. 즉시·정기·종료 briefing template
3. evidence ID, model, template version, 생성 시각 기록
4. 네트워크 오류·timeout·invalid response 처리
5. Unity briefing panel과 근거 event 이동
6. 임무 요약 및 자연어 질의응답

완료 기준:

- 모든 사실 문장이 구조화 event 또는 session 통계로 추적된다.
- 근거가 없으면 모른다고 답하며 위치를 임의로 생성하지 않는다.
- LLM 비활성 상태에서도 결정적 template 기반 요약을 제공할 수 있다.

### Phase 5 — 통합 AR·AI GCS 화면

목표 화면:

```text
┌──────────────────────────────────────────────────────────┐
│ AI·AR GCS | 임무 선택 | 재생 | 배속 | 분석·연결 상태    │
├──────────────────────────────┬───────────────────────────┤
│ VIDEO + AR HUD               │ 3D DIGITAL SHADOW         │
│ telemetry + YOLO boxes       │ UAV · trajectory · marker │
├──────────────────────────────┼───────────────────────────┤
│ 2D MAP                       │ EVENTS + AI BRIEFING      │
│ GPS path · heading · zones   │ evidence · alert · report │
├──────────────────────────────┴───────────────────────────┤
│ GPS | speed | altitude | R/P/Y | sensor graph | quality │
└──────────────────────────────────────────────────────────┘
```

완료 기준:

- 모든 패널이 하나의 `PlaybackClock`을 구독한다.
- event 선택 시 영상·지도·센서가 같은 시점으로 이동한다.
- 일부 데이터가 없어도 UI 전체가 중단되지 않는다.
- 긴 session에서 구간 로딩과 pooling으로 안정적으로 동작한다.

### Phase 6 — 준실시간 디지털 섀도

- 5~10초 단위 영상 조각·telemetry ingest
- 신규 chunk 자동 탐지와 bounded buffer
- 분석 결과 증분 갱신
- 데이터 age, 처리 지연, 연결 상태 UI
- 들어온 live 데이터를 normalized session으로 동시 기록

### Phase 7 — 실시간 모니터링형 디지털 트윈

- WebRTC/RTSP 계열 영상 adapter
- WebSocket/MAVLink/ROS 2 계열 telemetry adapter
- clock drift와 out-of-order message 처리
- 실시간 YOLO, 지연된 AI 결과, reconnect 정상 처리
- 다중 UAV 식별자와 독립 상태 관리

구체 transport는 실기체·네트워크 요구사항을 확인한 ADR 이후 결정한다.

### Phase 8 — 운영자 승인 기반 양방향 제어

- 이륙·착륙·복귀·임무 시작/중지·목표점·경로·카메라 명령 계약
- 인증·권한·재전송·중복 방지·timeout·acknowledgement
- 명령 유효성 및 geofence 검증
- LLM 제안과 실행 명령의 분리
- 운영자 명시 승인, 비상 중단, immutable audit log

제어 기능은 관측 pipeline과 별도 보안 경계로 구현하고 현장 안전 요구사항을 별도로 검증한다.

### Phase 9 — 예측형 디지털 트윈

- 이동 경로와 도달시간 예측
- 충돌·배터리·통신 단절 위험 예측
- 센서 이상 탐지
- 여러 대체 경로의 가상 시뮬레이션과 비교
- 예측 근거·불확실도 표시 및 운영자 승인 후 적용

## 8. 다음 작업 백로그

아래 순서대로 진행한다.

1. **P0:** `references/12345` 드론 prefab을 읽기 전용 avatar로, 비행로그 HUD를 현재 재생 계층에 이식
2. **P0:** 안전한 ZIP ingest 공격/경계 테스트와 익명화 end-to-end fixture
3. **P0:** Python exporter → Unity importer EditMode 계약 테스트
4. **P0:** Camera image/MP4 PTS→UTC mapping 계약과 Unity 영상 패널
5. **P1:** detection/model manifest schema와 `DetectionEngine` 인터페이스
6. **P1:** COCO 사람·차량 및 hazard 화재·연기 YOLO batch adapter
7. **P1:** Unity bbox·탐지 목록·event·marker 표현
8. **P1:** tracking, rule event와 근거 기반 offline briefing
9. **P2:** calibration 검증 후 단안 대상 위치 추정
10. **P2:** 오프라인 통합 화면, 성능·품질 보고서와 회귀 테스트

## 9. 마일스톤 산출물

| 마일스톤 | 시스템 성격 | 핵심 산출물 |
|---|---|---|
| M1 | 로그 기반 디지털 섀도 | 검증된 session package와 동기 telemetry 재생 |
| M2 | AR 디지털 섀도 | 영상·센서 동기화, HUD, 2D/3D 지도 |
| M3 | AI 통합 GCS | YOLO·tracking·events·LLM briefing |
| M4 | 준실시간 디지털 섀도 | chunk ingest, latency UI, session recorder |
| M5 | 모니터링형 디지털 트윈 | 실시간 영상·telemetry와 다중 UAV |
| M6 | 제어형 디지털 트윈 | 운영자 승인 명령과 안전 경계 |
| M7 | 예측형 디지털 트윈 | 경로·배터리·위험 예측과 대안 시뮬레이션 |

## 10. 주요 위험과 선행 결정

- Sensor Logger 실제 ZIP의 timestamp 단위, timezone, 영상 시작 metadata 확인
- orientation의 device/world frame과 quaternion 방향 확인
- GPS altitude reference와 accuracy field 확인
- 카메라 calibration 없이 대상 지리 위치를 단정하지 않도록 UI 범위 제한
- FBX EPSG:5186 export offset과 축·scale 검증
- 목표 OS, session 최대 길이, 영상 해상도, 센서 주기 결정
- YOLO 모델·라이선스·배포 위치와 GPU/CPU 성능 예산 결정
- COCO와 화재·연기 모델의 class별 평가 fixture 및 서로 다른 confidence calibration 결정
- `references/12345` 드론·UI 에셋의 소유권과 외부 배포 조건 확인
- LLM의 local/API 실행 방식, 개인정보 반출 정책, 비용·timeout 결정
- 실시간 transport와 실기체 프로토콜은 요구사항 확정 후 ADR 작성
- 제어 단계 진입 전 인증, 안전, 법규, 운영자 책임 범위 별도 검토

## 11. 현재 한 문장 요약

현재는 **스마트폰 로그를 안전하게 정규화해 Unity에서 재생하는 기반**이 있으며, 다음 목표는
**합성 ZIP부터 Unity 재생까지 자동 검증되는 end-to-end 경로**를 완성한 뒤 영상 동기화,
YOLO·tracking·event, 근거 기반 LLM briefing 순으로 AR·AI GCS를 구축하는 것이다.
