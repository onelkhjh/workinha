# IW GCS Unity AR Prototype

Unity 6000.5.4f1과 AR Foundation 6.5.0을 사용하는 테이블탑 AR 프로토타입이다.
이 저장소에서 유지·개발하는 공식 Unity 프로젝트는 이 `unity/` 디렉터리다.

## 열기

1. Unity Hub에서 이 `unity` 폴더를 연다.
2. `Assets/Scenes/ARMapDemo.unity`를 연다.
3. Editor Play Mode에서는 맵이 카메라 앞에 자동 배치된다.
4. Android AR에서는 탐지된 평면을 탭해 맵을 한 번 배치한다.

`Assets/StreamingAssets/Session`의 데이터는 실제 GPS에서 파생되므로 Git 대상이 아니다.

## EPSG:5186 정합

텔레메트리는 WGS84(EPSG:4326) GPS를 EPSG:5186 easting/northing으로 투영한다.
FBX가 EPSG:5186 수치를 vertex에 그대로 유지했다면 같은 원점을 빼서 직접 정합할 수 있다.
Blender export 과정에서 원점 이동을 했다면 그 easting/northing offset을 추가로 기록해야 한다.
FBX 축은 일반적으로 Blender X=easting, Y=northing, Z=height이지만 실제 export 설정을 확인한다.
