# AnimalFighterClient — 애니멀 파이터 Unity 클라이언트

- Unity **6000.0.23f1** · 씬 `Assets/Scenes/Main.unity` 하나
- 도트 그래픽 : `Assets/Resources/PixelArt/*.png` (16×16 = 맵 한 칸, `tools/pixelart/make_pixelart.py` 로 만듦). Resources 에 없으면 `StreamingAssets/PixelArt` 에서 읽고, 그래도 없으면 `SpriteFactory` 의 원 · 네모로 그립니다
- UI 는 코드로 만듭니다 (`UIBuilder`). 기준 1280×720 — 맵은 가운데 880px, 양옆 200px 은 UI 칸. 창 크기가 바뀌면 카메라가 맞춰집니다
- 네트워크 수신(TCP · UDP)은 백그라운드 쓰레드에서 큐에 넣고, 메인 쓰레드는 매 프레임 큐에서 꺼내 씁니다 (UDP 는 틱이 가장 큰 것만). UDP 는 TCP 로 실제 연결된 서버 주소로 보냅니다
- `Packages/manifest.json` 에 Image Conversion 모듈이 있어야 합니다 (`StreamingAssets` 의 도트 그림을 읽는 `LoadImage`)
- `Bootstrap` 이 씬을 열면 `GameManager` 를 자동으로 만듭니다

| 파일 | 하는 일 |
|---|---|
| `GameManager.cs` | 시작 · 키 입력 · 이동 예측과 보정 (6주차) |
| `GameManager.Net.cs` | 서버 패킷 처리 — TCP 사건 · UDP 상태 |
| `GameManager.View.cs` | 맵 · 자기장 · 구멍 · 캐릭터 · 총알 · 아이템 · 효과, 보간 (5주차) |
| `GameManager.UI.cs` | 로그인(닉네임 · 친구 방 코드) · 캐릭터 선택(대기실 · 남이 고른 카드 표시) · 방(빠른 매칭 · 방 만들기 · 코드 참가 · 공개 전환) · 결과/랭킹 · 내 정보 · 점수판 · 킬 피드 · 채팅 |
| `NetworkClient.cs` | TCP — 길이 머리말 + JSON (3주차) |
| `UdpNetworkClient.cs` | UDP — HELLO · MOVE · FIRE · SKILL 보내기, STATE · BULLETS · ITEMS 받기 (늦게 온 옛 패킷 버림) |
| `GameConfig.cs` | 캐릭터 수치 기본값 (걸음 틱 · 발사 쿨타임 · 대각선 보정 · HP …). 접속하면 서버가 WELCOME 으로 보낸 DB 값으로 바뀌어 예측 · 선택 화면이 서버와 같아짐 |
| `PixelArt.cs` | 도트 그래픽 불러오기 (점 필터 · 16픽셀 = 1칸 · 방향별 캐릭터 그림) |

빌드 : File → Build Profiles → Windows → Build → `AnimalFighterClient/Build/AnimalFighter.exe`
(Unity 에디터가 없으면 `tools/clientbuild/build_client.py` — 저장소 README 8장)

실행 인자 : `-nick 이름` · `-char 0~3` · `-ip 서버주소` · `-room 코드` (친구 방) · `-auto` (바로 접속) · `-screen-width 960 -screen-height 540`

자세한 설명은 저장소 맨 위 `README.md` 를 보세요.
