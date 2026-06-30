# 시스템 아키텍처

## 설계 원칙

- 첫 버전은 하나의 Python 프로세스로 구성한 모듈형 모놀리스를 사용한다.
- 영상과 상태 데이터를 서로 다른 채널로 전송한다.
- 외부 모델과 API는 인터페이스 뒤에 격리하여 Mock 구현으로 교체할 수 있게 한다.
- Backend와 Unity는 `contracts.md`의 버전 명시 계약만 공유한다.
- 실제 드론, GPU, GPT API와 지도 SDK 없이 최소 데모를 실행할 수 있어야 한다.

## 데이터 흐름

```text
녹화 영상/IP 카메라
        |
        v
Python Backend
  +-- Video Source ---- OpenCV 프레임
  +-- Detector -------- Mock 또는 YOLO 탐지 결과
  +-- Flight Replay --- 가상 텔레메트리
  +-- Quality --------- 영상 품질·안정성 기반 신뢰도 보정
  +-- Incident Engine - 시계열 사건 추적·규칙 기반 위험 평가
  +-- Briefing -------- 근거 기반 Mock 또는 GPT 설명과 캐시
  +-- Transport
        +-- HTTP MJPEG /stream.mjpg ---> Unity Video
        +-- WebSocket /ws <------------> Unity 상태·이벤트·명령
        +-- HTTP /health --------------> 상태 점검

Unity GCS
  +-- Video + Bounding Box
  +-- Telemetry HUD
  +-- Connection Status
  +-- Map placeholder
  +-- Object/GPT Information placeholder
  +-- Incident Timeline + Evidence
```

## Backend 모듈

- `video`: 파일, 카메라와 URL을 공통 `FrameSource` 인터페이스로 제공한다.
- `detection`: 프레임을 입력받아 정규화 Bounding Box 목록을 반환한다.
- `telemetry`: JSON 시나리오를 결정론적으로 재생한다.
- `quality`: 영상 선명도, 자세 변화와 Stability Index를 이용해 탐지 신뢰도를 보정한다.
- `incidents`: 연속 탐지를 사건으로 연결하고 추세, 위험 점수와 근거를 생성한다.
- `briefing`: 선택 사건의 검증된 근거를 설명하며 구조화 출력 검증과 캐시를 담당한다.
- `contracts`: 메시지 모델, enum과 버전을 관리한다.
- `transport`: health, MJPEG와 WebSocket 엔드포인트를 제공한다.
- `orchestration`: 모듈 생명주기와 데이터 흐름을 조정한다.

## Unity 모듈

- `Transport`: MJPEG와 WebSocket 연결, 역직렬화와 재연결을 담당한다.
- `State`: 최신 텔레메트리, 탐지와 연결 상태를 보관한다.
- `Video`: 프레임 렌더링과 화면 비율을 관리한다.
- `Overlay`: 정규화 좌표를 영상 UI 좌표로 변환한다.
- `HUD`: 비행 상태와 경고를 표시한다.
- `Map`: 위치를 표시하며 첫 이터레이션에서는 placeholder를 허용한다.
- `Analysis`: 객체 선택과 분석의 loading, error, result 상태를 처리한다.
- `Incidents`: 사건 목록, 지속 시간, 위험도, 재확인 상태와 근거를 표시한다.

## 전송 방식

- 영상: HTTP MJPEG `GET /stream.mjpg`
- 상태와 이벤트: WebSocket JSON `WS /ws`
- 상태 확인: HTTP `GET /health`
- 객체 분석 요청: WebSocket 양방향 메시지

영상 바이트를 JSON 또는 Base64로 WebSocket에 포함하지 않는다.

## 첫 번째 이터레이션 게이트

1. 데이터 계약 v1 확정
2. Backend health, MJPEG와 telemetry WebSocket 구현
3. Unity 연결 계층과 영상·HUD·연결 상태 구현
4. Mock detection을 이용한 Bounding Box 좌표 검증
5. 신뢰도 보정, 사건 추적과 위험 근거의 결정론적 검증
6. Mock 브리핑에서 근거 ID 연결 검증
7. 장애 및 재연결 통합 테스트

이 게이트를 통과하기 전에는 실제 YOLO, GPT 또는 지도 SDK를 통합하지 않는다. 3D GIS 투영과 비행 제어는 후속 기능이 아니라 현재 프로젝트 범위 밖이다.
