# AnimalFighterClient — 애니멀 파이터 Unity 클라이언트

- Unity **6000.0.23f1** · 씬 `Assets/Scenes/Main.unity` 하나
- 도트 그래픽 : `Assets/Resources/PixelArt/*.png` (16×16 = 맵 한 칸, `tools/pixelart/make_pixelart.py` 로 만듦). 그림을 못 읽으면 `SpriteFactory` 의 원 · 네모로 그립니다
- UI 는 코드로 만듭니다 (`UIBuilder`)
- `Bootstrap` 이 씬을 열면 `GameManager` 를 자동으로 만듭니다

| 파일 | 하는 일 |
|---|---|
| `GameManager.cs` | 시작 · 키 입력 · 이동 예측과 보정 (6주차) |
| `GameManager.Net.cs` | 서버 패킷 처리 — TCP 사건 · UDP 상태 |
| `GameManager.View.cs` | 맵 · 자기장 · 구멍 · 캐릭터 · 총알 · 아이템 · 효과, 보간 (5주차) |
| `GameManager.UI.cs` | 로그인 · 대기실 · 결과/랭킹 · HUD · 점수판 · 킬 피드 · 채팅 |
| `NetworkClient.cs` | TCP — 길이 머리말 + JSON (3주차) |
| `UdpNetworkClient.cs` | UDP — HELLO · MOVE · FIRE · SKILL 보내기, STATE · BULLETS · ITEMS 받기 |
| `GameConfig.cs` | 서버와 같아야 하는 수치 (걸음 틱 · 발사 쿨타임 · 대각선 보정) |
| `PixelArt.cs` | 도트 그래픽 불러오기 (점 필터 · 16픽셀 = 1칸 · 방향별 캐릭터 그림) |

빌드 : File → Build Profiles → Windows → Build → `AnimalFighterClient/Build/AnimalFighter.exe`

실행 인자 : `-nick 이름` · `-char 0~3` · `-ip 서버주소`

자세한 설명은 저장소 맨 위 `README.md` 를 보세요.
