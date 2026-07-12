# Evidence-Grounded Smart Drone GCS

녹화 영상과 가상 비행 데이터를 사용하여 실제 드론 없이 검증할 수 있는 AI 기반 Ground Control Station 프로토타입입니다. 비행 안정성과 영상 품질로 탐지 신뢰도를 보정하고, 연속 탐지를 사건 단위로 추적하며, 계산 근거를 제시하는 재난 브리핑을 제공합니다. 

## 첫 번째 이터레이션

다음 최소 수직 슬라이스를 구현합니다.

- OpenCV 녹화 영상 입력 및 MJPEG 송출
- 결정론적 가상 비행 데이터 재생
- WebSocket 기반 텔레메트리 전송
- Unity 영상, HUD 및 연결 상태 표시
- Mock 객체 탐지 결과와 Bounding Box 표시
- 비행 안정성·영상 품질 기반 신뢰도 보정
- 화재·연기 탐지의 시계열 사건 추적과 규칙 기반 위험 점수
- 위험 근거를 사용하는 Mock 브리핑
- 연결 종료, 재연결 및 영상 누락 검증

첫 이터레이션에서는 Mock 탐지와 Mock 브리핑으로 신뢰도 보정, 사건 추적과 근거 전달을 먼저 검증합니다. 실제 YOLO와 GPT는 계약과 테스트가 안정된 후 연동합니다. 3D GIS 투영과 비행 제어는 범위에 포함하지 않습니다.

## 문서

- [프로젝트 요구사항](AGENTS.md)
- [시스템 아키텍처](docs/architecture.md)
- [Backend–Unity 데이터 계약](docs/contracts.md)
- [선행 프로젝트 참고 사항](docs/references/prior-project.md)
- [데모 영상 출처 및 검증 정보](samples/README.md)

## 구현 현황

Python Backend의 첫 수직 슬라이스가 `backend/`에 구현되어 있습니다.

- 결정론적 가상 비행 데이터
- 안정성·영상 품질 기반 신뢰도 보정
- 실제 Pyronear ONNX 연기 탐지와 선택 가능한 Mock 화재·사람 탐지
- 시계열 사건과 규칙 기반 위험 근거
- 근거 제한형 Mock 브리핑
- FastAPI health 및 WebSocket
- 도메인·전송 자동 테스트

설치와 실행 방법은 [Backend README](backend/README.md)를 확인합니다. 실제 영상/MJPEG와 YOLO11s 연기 탐지는 구현됐으며, GPT와 Unity는 아직 구현되지 않았습니다.

## 완료 기준

- 문서화된 절차로 새 환경에서 실행할 수 있다.
- 영상과 텔레메트리가 2분 이상 연속 갱신된다.
- Backend 종료 시 Unity가 멈추지 않고 연결 상태를 표시한 뒤 재연결한다.
- 영상 누락과 잘못된 메시지가 명시적인 오류로 처리된다.
- 영상 FPS, 상태 갱신 지연과 재연결 시간을 기록한다.
- 동일 입력에 대한 보정 신뢰도, 사건과 위험 점수가 결정론적으로 재현된다.
- 브리핑의 각 핵심 판단이 시스템에서 생성한 근거를 참조한다.
