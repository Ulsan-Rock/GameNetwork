# 🐾 애니멀 파이터 — 2026 2학기 게임서버 프로그래밍 기말 프로젝트

> **GitHub** : https://github.com/Ulsan-Rock/GameNetwork

탑뷰 2D 배틀로얄 슈팅 게임입니다. 2~4명이 동물 캐릭터를 골라 60초 동안 싸우고, 마지막까지 살아남거나 시간이 끝났을 때 HP가 많은 사람이 이깁니다.
수업에서 매주 만든 **배틀아레나 서버·클라이언트(3~10주차)** 를 바탕으로 애니멀 파이터에 맞게 바꾸고 키웠습니다.

**팀원** : 이지호 · 홍규현 · 서필창 · 정채원

---

## 목차

1. [게임 소개](#1-게임-소개)
2. [실행 방법 (교수님 확인 순서)](#2-실행-방법-교수님-확인-순서)
3. [배운 내용 사용처](#3-배운-내용-사용처)
4. [프로젝트 구조](#4-프로젝트-구조)
5. [통신 설계](#5-통신-설계)
6. [서버 권위와 치팅 방어](#6-서버-권위와-치팅-방어)
7. [데이터베이스](#7-데이터베이스)
8. [클라이언트 빌드 · 제출 파일 만들기](#8-클라이언트-빌드--제출-파일-만들기)
9. [AI 사용](#9-ai-사용)
10. [기획 단계 문서](#10-기획-단계-문서)

---

## 1. 게임 소개

### 한 판의 흐름

**대기실 → 3초 카운트다운 → 전투 60초 → 결과 5초 → 대기실**

- **대기실** : 닉네임으로 접속 → 1~4 키(또는 카드 클릭)로 캐릭터 선택 → **F** 로 준비. 2명 이상이 모두 준비하면 바로, 아니면 20초 뒤 자동으로 시작합니다. 판 도중에 들어온 사람은 관전하다가 다음 판에 참가합니다.
- **전투** : 생존자가 1명 이하가 되거나 60초가 지나면 끝납니다.
- **결과** : 이번 판 순위 · 받은 포인트 · 전체 랭킹 TOP 5 · 내 순위를 보여 줍니다.

### 규칙과 수치

| 항목 | 값 |
|---|---|
| 맵 · 틱 | 20×12칸, 서버 틱 33ms (초당 30번) |
| 이동 | 기본 4틱에 1칸. 대각선은 1.5배(6틱) — 대각선이 더 빠르지 않게 |
| 발사 | 바라보는 8방향, 쿨타임 0.5초 (여우 0.3초) |
| 총알 | 2틱에 1칸, 사거리 10칸, 기본 피해 20 |
| 아이템 | 3초마다 빈 칸에 생성, 맵에 최대 4개, 같은 칸에 서면 획득 |
| 순위 | 생존자 > 탈락자. 생존자끼리 HP → 킬 → 준 피해 순, 탈락자끼리 늦게 탈락한 순 |
| 포인트 | 1위 10 · 2위 6 · 3위 3 · 4위 1, 킬마다 +2 |

### 캐릭터 4종 (스탯 원본 : MySQL `characters` 테이블)

| 캐릭터 | HP | 이동 | 발사 쿨 | 피해 | 특성 | 스킬 (Shift) |
|---|---|---|---|---|---|---|
| 토끼 | 80 | 3틱 (빠름) | 0.5초 | 20 | 가장 빠름 | 깡총 : 앞으로 3칸 순간이동 (6초) |
| 곰 | 150 | 5틱 (느림) | 0.5초 | 20 | 가장 튼튼함 | 포효 : 주변 8칸에 피해 25 (8초) |
| 여우 | 100 | 4틱 | 0.3초 | 15 | 연사 | 부채꼴 : 3방향 동시 발사 (6초) |
| 거북 | 100 | 4틱 | 0.5초 | 20 | 받는 피해 −30% | 껍질 : 2초 무적, 대신 이동·발사 불가 (8초) |

### 아이템 4종

| 아이템 | 화면 표시 | 효과 |
|---|---|---|
| 구급상자 | 빨간 `+` | HP +30 (최대 HP까지) |
| 신발 | 하늘색 `신` | 5초간 이동 1틱 빨라짐 |
| 고추 | 주황 `고` | 5초간 피해 2배 |
| 방패 | 파란 `방` | 다음 피격 1회 무효 |

### 맵 3종 (판마다 돌아가며 : 자기장 → 총알 난사 → 땅 붕괴)

| 맵 | 기믹 |
|---|---|
| 자기장 | 15초부터 8초마다 안전 구역이 1칸씩 좁아짐 (최소 6×4). 붉은 곳에 있으면 1초마다 10 피해 |
| 총알 난사 | 1.5초마다 테두리에서 주인 없는 보라색 총알 (피해 10). 30초부터는 0.75초마다 |
| 땅 붕괴 | 10초부터 2초마다 바닥 3칸이 1초 깜빡인 뒤 구멍이 됨. 구멍 위에 있으면 낙사, 구멍으로는 못 감 |

### 도트 그래픽

캐릭터 · 맵 · 아이템 · 총알을 16×16 도트로 한 점씩 찍어 만들었습니다 (`tools/pixelart/make_pixelart.py` → `AnimalFighterClient/Assets/Resources/PixelArt/`).
캐릭터는 앞 · 뒤 · 옆 3방향 × 걷기 2프레임이고, 탈락하면 유령, 거북 스킬을 쓰면 껍질 그림으로 바뀝니다. 바닥은 맵마다 다릅니다 (자기장 = 풀밭 · 총알 난사 = 돌바닥 · 땅 붕괴 = 흙).

![도트 그래픽 모음](docs/pixelart_preview.png)

![도트 그래픽 예시 장면](docs/pixelart_scene.png)

### 조작

| 키 | 동작 |
|---|---|
| 방향키 / WASD | 이동 (대각선 가능) |
| Space (누르고 있기) | 발사 |
| Shift | 캐릭터 스킬 |
| 1 ~ 4 | 캐릭터 선택 (판 도중이면 다음 판부터) |
| F | 준비 / 준비 취소 |
| Enter | 채팅 |
| P | 클라이언트 예측 켜기/끄기 (6주차 시연) |
| F5 | 연결 끊고 처음 화면으로 |
| ESC | 종료 |

---

## 2. 실행 방법 (교수님 확인 순서)

### 준비물

| 프로그램 | 주소 | 비고 |
|---|---|---|
| .NET 8 SDK (Visual Studio 2022) | — | 서버 · 봇 · 치트 클라이언트 |
| MySQL 8 | `localhost:3306` | 수업에서 설치한 MySQL (Workbench) |
| Redis | `127.0.0.1:6379` | 수업에서 설치한 MSOpenTech Redis 3.0 |
| MongoDB | `127.0.0.1:27017` | 수업에서 설치한 Community Server + Compass |
| Unity 6000.0.23f1 | — | 클라이언트를 프로젝트로 열 때만 (실행 파일은 `Run\Client`) |

### 순서

1. **압축 풀기**
2. **MySQL · Redis · MongoDB 를 localhost 로 켜기** (Windows 서비스 MySQL80/84 · Redis · MongoDB)
3. **DB 만들기** — MySQL Workbench 에서 root 로 접속 → `sql/schema.sql` 을 열어 전체 실행
   - DB 이름 : **`animal_fighter`**
   - 테이블 6개 + 기본 데이터(캐릭터 · 맵 · 아이템 · 샘플 플레이어) + 게임 서버 전용 계정 `af_server` 를 만듭니다
   - Redis · MongoDB 는 미리 만들 것이 없습니다 (서버가 처음 쓸 때 생기고, Mongo 인덱스는 서버가 시작할 때 만듭니다)
4. **서버 실행** — `run_server.bat` (또는 `AnimalFighter.sln` 을 열고 `AnimalFighterServer` 시작)
   - 서버 창에 `[DB] 연결 성공` · `[Redis] 연결 성공` · `[Mongo] 연결 성공` 이 나오면 준비 끝
5. **클라이언트 2개 접속** — `run_two_clients.bat` (또는 `Run\Client\AnimalFighter.exe` 를 두 번 실행)
   - 닉네임을 적고 **Enter** → 두 창에서 **F**(준비) → 3초 뒤 1판 시작
   - 혼자 확인할 때 : 클라이언트 1개 + `run_bots.bat 1` (봇 1마리)

### DB 접속 설정

접속 정보는 두 가지 방법을 **모두** 지원합니다 (기말 공지 6쪽 A · B).

- **A** : 코드의 기본값이 전부 localhost 입니다 (`AnimalFighterServer/Db/Db.cs` 의 `DEFAULT_MYSQL` · `DEFAULT_REDIS` · `DEFAULT_MONGO`)
- **B** : `AnimalFighterServer/dbsettings.json` 이 있으면 그 값을 씁니다 (제출 압축 파일에만 넣고 GitHub 에는 올리지 않음)

```json
{
  "ConnectionString": "Server=127.0.0.1;Port=3306;Database=animal_fighter;User ID=af_server;Password=af-server-2026;Connection Timeout=3;",
  "Redis": "127.0.0.1:6379",
  "Mongo": "mongodb://127.0.0.1:27017/?serverSelectionTimeoutMS=3000"
}
```

`af_server` 는 `schema.sql` 이 만드는 로컬 전용 계정이고, SELECT · INSERT · UPDATE 권한만 있습니다 (8주차 최소 권한).
DB 가 하나도 안 켜져 있어도 서버는 뜨고 게임은 됩니다. 저장 · 랭킹 · 판 로그만 남지 않습니다.

### 서버 옵션 · 콘솔 명령

| 실행 옵션 | 설명 |
|---|---|
| `--round 30` | 한 판을 30초로 (확인을 빨리 하고 싶을 때) |
| `--min 1` | 혼자서도 판 시작 |
| `--nodefense` | 걸음 · 발사 쿨타임과 입력 버퍼를 끔 (치트가 뚫리는 걸 보여주는 시연용) |
| `--unsafesql` | 로그인 SQL 을 문자열로 붙임 (SQL 인젝션 시연용) |
| `--slowdb` | 판 저장을 틱 안에서 기다림 (저장 큐가 왜 필요한지 시연용) |

| 서버 창 명령 | 설명 |
|---|---|
| `who` | 접속자 · 캐릭터 · HP |
| `start` | 준비를 기다리지 않고 바로 시작 (1명이어도) |
| `map 1` / `map 2` / `map 3` | 다음 판 맵 (자기장 · 총알 난사 · 땅 붕괴) |
| `rank` | 전체 랭킹 TOP 10 — Redis (없으면 MySQL) |
| `rankdb` | 전체 랭킹 TOP 10 — MySQL |
| `rebuild` | Redis 랭킹을 MySQL 로 다시 채우기 |
| `log 닉네임` | 그 사람의 최근 판 5개 — MongoDB |
| `replay 판번호` | 그 판에 일어난 일을 시간순으로 — MongoDB (판번호 = MySQL `matches.id`) |
| `cheat` | 지금까지 막은 치팅 시도 |

---

## 3. 배운 내용 사용처

기말 공지 3쪽의 6가지를 모두 넣었습니다.

| No. | 배운 내용 | 애니멀 파이터에서 | 코드 위치 | 확인 방법 |
|---|---|---|---|---|
| 1 | **TCP 서버 · 길이 머리말 패킷 · async 다중 접속** (3 · 4주차) | 로그인 · 채팅 · 대기실 · 피격/탈락/아이템/맵 알림 · 판 결과 · 랭킹 | `PacketHelper.cs` (4바이트 길이 + JSON) · `GameServer.cs` (AcceptAsync 루프, `_ = session.RunAsync()`) · `ClientSession.cs` (사람별 수신 루프, 보내기 잠금) · 클라 `NetworkClient.cs` | 클라 2개로 채팅 · 킬 피드 |
| 2 | **UDP 위치 동기화 · 보간** (5주차) | 이동 · 총알 · 아이템 위치를 초당 30번 | `UdpServer.cs` (받아서 큐에만) · `GameLoop.cs` `BroadcastAsync` (STATE · BULLETS · ITEMS) · 클라 `UdpNetworkClient.cs` (최신 것만) · `GameManager.View.cs` `UpdateView` (Lerp 보간) | 상대 캐릭터 · 총알이 부드럽게 움직임 |
| 3 | **서버 권위 · 틱 루프 · 치팅 방어 · 클라 예측** (6주차) | 이동 · 발사 · 피격 · 아이템 · 맵 기믹 · 순위를 전부 서버가 판정 | `GameLoop.cs` (고정 33ms 틱, 입력 검사 4종, 걸음 쿨타임, 입력 버퍼) · `GameLoop.Combat.cs` (발사 쿨타임 · 총알 · 피격 · 탈락) · `GameLoop.Map.cs` (기믹) · `Game/Cheat.cs` · 클라 `GameManager.cs` (`StepGrid` 예측 · `ReconcileLocal` 보정) | `run_cheat.bat --all` → 전부 "차단", 서버 창에 보라색 `[차단]` |
| 4 | **MySQL 설계 · C# 연동 · 트랜잭션 · 저장 큐** (7 · 8주차) | 계정 · 캐릭터 스탯(원본) · 판 결과 · 누적 포인트 | `sql/schema.sql` (테이블 6개 · FK · CHECK · 인덱스 · 최소 권한 계정) · `Db/PlayerRepository.cs` (@파라미터 · 1062) · `Db/MatchRepository.cs` (트랜잭션 · ROLLBACK) · `Db/CharacterRepository.cs` · `Db/SaveQueue.cs` (Channel 저장 큐 · 재시도) | 판이 끝나면 서버 창 `[저장] N판 → matches.id ..` · Workbench 에서 `match_results` |
| 5 | **Redis — 랭킹 (Sorted Set) · 캐시** (9주차) | 누적 포인트 랭킹 TOP 5 · 내 순위 (결과 화면 · 로그인 인사) · 오늘 판 수 | `Cache/RankingCache.cs` (ZADD · ZREVRANGE · ZREVRANK · MySQL 로 다시 채우기) · `Cache/StatsCache.cs` (INCR · EXPIRE) · `Cache/RedisCache.cs` (연결 하나를 공유 · 재연결) | 결과 화면 오른쪽 "전체 랭킹" · 서버 창 `rank` |
| 6 | **MongoDB — 판 로그 · 문서 저장** (10주차) | 판 하나 = 문서 하나 (참가자 임베드 + 사건 배열), 다시 보기 | `Mongo/MatchLog.cs` (문서 모양 · BsonIgnoreIfNull) · `Mongo/MatchLogRepository.cs` (InsertOne · 배열 안 찾기 · 정렬/제한) · `Mongo/MongoStore.cs` (ping · 인덱스) · `Db/SaveQueue.cs` `SaveLogAsync` | 서버 창 `log 닉네임` · `replay 판번호` · Compass 에서 `animal_fighter.match_logs` · 로그인 인사 "지난 판 N위" |

**DB 가 죽어도 게임은 계속** (8~10주차 공통) — MySQL · Redis · MongoDB 중 무엇이 꺼져도 서버는 뜨고 판은 진행됩니다. 저장은 저장 큐가 재시도하고, Redis 가 없으면 랭킹을 MySQL 에서 읽습니다.

---

## 4. 프로젝트 구조

```
AnimalFighter.sln
├─ AnimalFighterServer/        게임 서버 (.NET 8 콘솔)
│  ├─ GameServer.cs            TCP 접속 받기 · 서버 시작 · 콘솔 명령
│  ├─ ClientSession.cs         한 명과의 TCP 연결 · 로그인 · 채팅 · 캐릭터 선택 · 준비
│  ├─ PacketHelper.cs          길이 머리말 패킷
│  ├─ Packets.cs               패킷 종류 · 모양
│  ├─ UdpServer.cs             UDP 입력 받기 (큐에 넣기만)
│  ├─ GameLoop.cs              틱 루프 · 판 진행 · 입력 검사 · 이동 · 아이템 · 알리기
│  ├─ GameLoop.Combat.cs       발사 · 스킬 · 총알 · 피격 · 탈락
│  ├─ GameLoop.Map.cs          자기장 · 총알 난사 · 땅 붕괴
│  ├─ Game/GameRules.cs        모든 수치 · 캐릭터 기본값 · 아이템 · 맵
│  ├─ Game/Cheat.cs            치팅 차단 기록
│  ├─ Db/                      MySQL (연결 · 플레이어 · 판 결과 · 캐릭터 · 랭킹 · 저장 큐)
│  ├─ Cache/                   Redis (연결 · 랭킹 · 오늘 판 수)
│  ├─ Mongo/                   MongoDB (연결 · 판 로그 문서 · 저장소)
│  └─ dbsettings.sample.json   DB 접속 설정 예시
├─ AnimalFighterClient/        Unity 6 클라이언트 (도트 그래픽)
│  └─ Assets/
│     ├─ Resources/PixelArt/   도트 그래픽 PNG (캐릭터 · 타일 · 아이템 · 총알)
│     └─ Scripts/
│     ├─ PixelArt.cs           도트 그래픽 불러오기
│     ├─ GameManager.cs        시작 · 입력 · 예측
│     ├─ GameManager.Net.cs    서버 패킷 처리
│     ├─ GameManager.View.cs   맵 · 캐릭터 · 총알 · 아이템 · 효과
│     ├─ GameManager.UI.cs     로그인 · 대기실 · 결과 · HUD · 채팅
│     ├─ NetworkClient.cs      TCP
│     ├─ UdpNetworkClient.cs   UDP
│     └─ GameConfig.cs         클라 쪽 수치 (서버와 같아야 하는 값)
├─ BotClient/                  봇 클라이언트 (혼자 시험 · 여러 판 자동 진행)
├─ CheatClient/                치트 클라이언트 (서버가 막는지 시험)
├─ sql/schema.sql              MySQL 테이블 만드는 SQL
├─ run_server.bat · run_two_clients.bat · run_bots.bat · run_cheat.bat
├─ tools/make_submission.ps1   제출 압축 파일 만들기
├─ tools/pixelart/             도트 그래픽을 만드는 스크립트 (Python + Pillow)
└─ docs/                       README 그림
```

`4주차_실습자료_학생용` · `5주차_실습자료_학생용` 은 학기 중에 올린 주차 실습 기록입니다 (기말 프로젝트와 별개).

---

## 5. 통신 설계

| 포트 | 보내는 것 | 이유 |
|---|---|---|
| **TCP 7777** (길이 머리말 + JSON) | 로그인 · 채팅 · 캐릭터 선택 · 준비 / 대기실 · 피격 · 탈락 · 아이템 · 스킬 · 맵 이벤트 · 판 시작/끝 · 랭킹 | 놓치면 HP 표시 · 구멍 위치 · 순위가 영영 틀어짐 |
| **UDP 7778** (문자열) | 클라→서버 : 이동 · 발사 · 스킬 의도 / 서버→클라 : 위치 · HP · 총알 · 아이템 (초당 30번) | 계속 바뀌는 값은 최신 것만 중요 |

### TCP 패킷

| Type | 방향 | 이름 | 내용 |
|---|---|---|---|
| 1 | C→S | LOGIN | 닉네임 · 캐릭터 |
| 2 | C→S | CHAT | 메시지 |
| 3 | C→S | SELECT | 캐릭터 0~3 |
| 4 | C→S | READY | 1 준비 · 0 취소 |
| 11 | S→C | WELCOME | 접속 번호 · **UDP 토큰** · 인사말(MySQL 통산 + Redis 순위 + MongoDB 지난 판) |
| 12 | S→C | CHAT_ECHO | 채팅 · 서버 알림 |
| 20 / 21 | S→C | PLAYER_IN / OUT | 입장 · 퇴장 · 로그인 거부 |
| 22 | S→C | LOBBY | 대기실 명단(캐릭터 · 준비) · 카운트다운 · 자동 시작 · 다음 맵 |
| 30 | S→C | TAKEN | 아이템 획득 |
| 31 | S→C | SCORE | 점수판 (HP · 킬 · 생존) |
| 32 | S→C | HIT | 피격 (피해 · 남은 HP · 원인 · 막힘) |
| 33 | S→C | KILL | 탈락 (처치자 · 원인 · 순번 · 남은 인원) |
| 35 | S→C | SKILL | 스킬 사용 (화면 효과용) |
| 36 | S→C | MAP_EVENT | 자기장 구역 · 붕괴 경고 · 구멍 · 전체 상태 |
| 40 | S→C | ROUND_START | 판 번호 · 시간 · 맵 · 참가자 |
| 41 | S→C | ROUND_END | 순위 · 킬 · 남은 HP · 포인트 |
| 42 | S→C | RANKING | 판 저장 뒤 Redis TOP 5 · 내 순위 · 누적 포인트 |

### UDP 패킷

```
클라 → 서버
  HELLO|id|토큰               UDP 주소 등록 (토큰이 맞아야 등록)
  MOVE|id|seq|dx|dy           이쪽으로 갈래
  FIRE|id|seq|dx|dy           이쪽으로 쏠래
  SKILL|id|seq|0|0            스킬 쓸래

서버 → 클라 (초당 30번)
  STATE|ack|id,닉,x,y,hp,maxHp,캐릭터,상태,방향x,방향y|...
  BULLETS|id,x,y,쏜사람,방향x,방향y|...
  ITEMS|id,x,y,종류|...
```

클라이언트는 **의도만** 보냅니다. 좌표 · HP · 맞았는지 · 순위는 보내는 패킷 자체가 없습니다.

---

## 6. 서버 권위와 치팅 방어

| 치팅 시도 | 서버의 대응 | 코드 |
|---|---|---|
| 남의 번호로 입력 보내기 | UDP 주소가 로그인한 사람의 등록 주소와 같아야 함 | `GameLoop.IntakeInputs` 검사 2 |
| 남의 UDP 주소 자리 가로채기 | WELCOME(TCP)으로만 받은 **UDP 토큰**이 맞아야 HELLO 등록 | `GameLoop.IntakeInputs` HELLO |
| 순간이동 (dx=8) | 방향 값은 −1~1 만 | 검사 4 |
| 이동 연타 (속도핵) | 캐릭터별 걸음 쿨타임 + 입력 버퍼 최대 5개 | `StepPlayers` · `EnqueueMove` |
| 연사 | 발사 쿨타임을 서버가 셈 · 일찍 온 FIRE 는 버림 | `IntakeInputs` FIRE · `ProcessActions` |
| 오래된 · 중복 패킷 | 시퀀스 번호 검사 | 검사 3 |
| HP · 피해 · 순위 조작 | 보낼 패킷이 없음. 피해 계산 · 순위는 서버만 | `GameLoop.Combat.cs` · `EndRound` |
| 아이템 자가 신고 | 서버가 같은 칸일 때만 획득 처리 | `CheckPickups` |
| 닉네임에 구분자(쉼표 · 세로줄)를 넣어 패킷 깨기 | 구분자 글자를 빼고 저장 | `ClientSession.CleanNickname` |
| SQL 인젝션 | `@nick` 파라미터 | `PlayerRepository.FindByNicknameAsync` |

`run_cheat.bat --all` 실행 결과 (실제 출력) :

```
  [1] 정상 이동 — 오른쪽(또는 왼쪽)으로 3칸, 걸음 속도에 맞춰
      (10,7) → (7,7)
  → 통과 : 정상 입력은 그대로 반영됩니다.
  [2] 순간이동 — MOVE 에 dx=8 을 넣어서 보냄
  → 차단 : 방향 값은 -1~1 만 받습니다. (서버 창 [차단] 거리)
  [3] 남의 캐릭터 조종 — 공격자 소켓에서 피해자 번호로 MOVE
  → 차단 : 등록된 주소가 아닌 곳에서 온 입력은 버립니다. (서버 창 [차단] 주소)
  [4] 주소 가로채기 — 피해자 번호로 HELLO (토큰은 모름)
  → 차단 : 토큰이 틀린 HELLO 는 무시합니다. 피해자는 여전히 자기 캐릭터를 움직입니다. (서버 창 [차단] 토큰)
  [5] 속도핵 — 1초 동안 MOVE 300번 (전부 dx=1 · 규칙은 지킴)
  → 차단 : 걸음 쿨타임 때문에 정상 속도 이상 못 갑니다. 나머지는 입력 버퍼(5개)에서 버려짐 (서버 통계 '폐기').
  [7] SQL 인젝션 — 닉네임에 SQL 조각을 넣어 로그인
  → 차단 : 입력이 "닉네임 값" 으로만 쓰였습니다 (@nick 파라미터). 그 이름의 새 플레이어일 뿐입니다.
  [6] 연사 — 1초 동안 FIRE 100번 (판이 진행 중이어야 합니다)
      100번 보냄 → 총알 4발 생김
  → 차단 : 발사 쿨타임(0.3~0.5초)은 서버가 셉니다.
```

### 클라이언트 예측 (6주차)

내 캐릭터 이동만 서버를 기다리지 않고 먼저 움직입니다. 서버와 **같은 규칙**(캐릭터별 걸음 틱 · 신발 버프 · 대각선 1.5배 · 구멍)으로 계산하고,
STATE 의 AckSeq 로 "서버가 처리한 입력" 을 지운 뒤 남은 입력을 서버 좌표에 다시 적용합니다 (`GameManager.ReconcileLocal`).
화면 왼쪽 아래에 확인 안 된 입력 수 · 보정 횟수가 보이고, **P** 로 예측을 끄면 서버 답을 기다리는 차이를 볼 수 있습니다.

---

## 7. 데이터베이스

### 무엇을 어디에

| 저장소 | 저장하는 것 | 이유 |
|---|---|---|
| **MySQL** `animal_fighter` | 계정 · 캐릭터/맵/아이템 기준 정보 · 판 · 판 결과 · 누적 포인트 | 틀리면 안 되는 원본 · 관계가 있는 표 |
| **Redis** | 누적 포인트 랭킹 (Sorted Set) · 오늘 판 수 | 빨라야 하는 것 · 잃어도 MySQL 로 다시 만들 수 있는 것 |
| **MongoDB** `animal_fighter.match_logs` | 판 하나에 일어난 사건 (피격 · 탈락 · 아이템 · 스킬 · 자기장 · 붕괴) | 사건마다 모양이 다름 · 판 단위로 통째로 쓰고 읽음 |
| 서버 메모리 | 좌표 · 총알 · 쿨타임 · 버프 · 구멍 · 자기장 구역 | 틱마다 바뀌는 값 — DB 에 쓰지 않음 |

### MySQL 테이블 (`sql/schema.sql`)

| 테이블 | 내용 |
|---|---|
| `characters` | 캐릭터 스탯 원본 (HP · 걸음 틱 · 발사 쿨 · 피해 · 피해 감소 · 스킬) — 서버가 시작할 때 읽음 |
| `maps` · `item_types` | 맵 · 아이템 기준 정보 |
| `players` | 닉네임(UNIQUE) · 누적 포인트 · 킬 · 승 · 판 수 · 가입/접속 시각 · 랭킹 인덱스 `idx_rank (total_points DESC, id)` |
| `matches` | 판 (맵 · 판 번호 · 인원 · 시작/끝) |
| `match_results` | 판 결과 (players ↔ matches N:M) — 캐릭터 · 순위 · 킬 · 준 피해 · 남은 HP · 탈락 순번(NULL = 생존) · 아이템 수 · 포인트 |

**판 저장 = 트랜잭션 하나** : `INSERT matches` → 사람마다 `INSERT match_results` + `UPDATE players` (누적) → `COMMIT`. 하나라도 실패하면 `ROLLBACK` 하고 저장 큐가 2초 뒤 재시도합니다.
게임 루프는 저장을 기다리지 않고 큐에 넣기만 합니다 (틱 33ms 를 지키려고).

7주차 ERD 에서 바뀐 점 : `match_players` 와 `match_results` 를 하나로 합쳤고(참가 = 결과 한 줄), `item_pickups` 는 MongoDB 판 로그로 옮겼고, `rooms` · `room_members` 는 대기실을 서버 메모리에서 관리해서 쓰지 않습니다.

### Redis 키

| 키 | 종류 | 내용 |
|---|---|---|
| `af:rank:points` | Sorted Set | 멤버 = 닉네임, 점수 = 누적 포인트. TOP 5 (`ZREVRANGE`) · 내 순위 (`ZREVRANK`) |
| `af:stats:matches:YYYYMMDD` | String | 오늘 저장된 판 수 (`INCR`, 이틀 뒤 자동 삭제 `EXPIRE`) |

랭킹은 MySQL 이 계산한 누적 포인트를 그대로 넣습니다(`ZADD`). 더하기(`ZINCRBY`)가 아니라 덮어쓰기라서 저장을 재시도해도 두 번 더해지지 않습니다.
서버를 켤 때마다 MySQL 기준으로 다시 맞추고, Redis 가 재시작되어 비어 있으면 다시 채웁니다.

### MongoDB 판 로그 문서

```js
{ _id: ObjectId("…"), match_id: 7, round_no: 3, map: 0, map_name: "자기장",
  started_at: ISODate("…"), ended_at: ISODate("…"),
  players: [ { db_id: 1, nickname: "곰돌이", character: "BEAR", ranking: 1, kills: 2, damage: 85, hp: 40, points: 14, survived: true }, … ],
  events:  [ { t: 3.2,  type: "hit",    who: "곰돌이", target: "토순이", damage: 20, hp: 60, cause: "bullet" },
             { t: 7.0,  type: "pickup", who: "토순이", item: "SHIELD", x: 4, y: 9 },
             { t: 15.0, type: "zone",   who: "", item: "18x10", x: 1, y: 1 },
             { t: 21.4, type: "kill",   who: "곰돌이", target: "토순이", cause: "bullet", x: 5, y: 9 } ] }
```

인덱스 : `uq_match_id` (match_id, unique — MySQL `matches.id` 와 1:1) · `ix_player_recent` (players.nickname, ended_at −1 — "이 사람의 최근 판").

**저장 순서** : MySQL(원본) 저장 → Redis 랭킹 반영 → 결과 화면에 랭킹 패킷 → MongoDB 판 로그. 뒤의 둘이 실패해도 판 결과는 이미 MySQL 에 있습니다.

---

## 8. 클라이언트 빌드 · 제출 파일 만들기

### Unity 클라이언트 빌드

1. Unity Hub → **Add** → `AnimalFighterClient` 폴더 (Unity **6000.0.23f1**)
2. `Assets/Scenes/Main.unity` 를 열고 ▶ 로 바로 시험할 수 있습니다 (서버를 먼저 켜기)
3. **File → Build Profiles → Windows** → **Build** → 폴더 `AnimalFighterClient/Build` → 이름 `AnimalFighter.exe`

클라이언트 실행 인자 : `-nick 이름` (닉네임 미리 채우기) · `-char 0~3` (캐릭터) · `-ip 주소` (다른 PC 의 서버)

### 제출 압축 파일

```powershell
powershell -ExecutionPolicy Bypass -File tools\make_submission.ps1 -StudentId 학번 -Name 이름
```

`submit\학번_이름_AnimalFighter.zip` 이 만들어집니다 — 소스 전체 + `dbsettings.json` + `Run\` (서버 · 봇 · 치트 클라이언트 실행 파일 + Unity 빌드).

---

## 9. AI 사용

AI 를 사용했습니다. 사용한 프롬프트는 제출 압축 파일에 `prompts.md` 로 함께 냅니다.

---

## 10. 기획 단계 문서

학기 중(9~11월)에 팀에서 만든 기획 자료입니다. 기말 프로젝트에서 실제로 구현한 내용은 위 1~7장이 기준입니다.

<img width="2000" height="1600" alt="image" src="https://github.com/user-attachments/assets/03c74520-a236-46e2-b5ef-e8054faf7d63" />

<img width="2160" height="2514" alt="image" src="https://github.com/user-attachments/assets/65a48a79-40aa-4fed-ae60-7728eae6b954" />

### 🖥️ 서버 명세서

#### 1. 게임을 켰다
- 로그인/인증 처리
- 4인 매칭 대기열 등록
- 매치 참가자 목록 및 준비 상태 동기화

#### 2. 친구랑 같이 하고 싶다
- 초대 코드/링크 생성 → 같은 방에 배정
- 빈자리는 랜덤 매칭으로 자동 충원
- 파티원 준비 상태 실시간 동기화

#### 3. 캐릭터를 골랐다
- 플레이어별 선택 캐릭터 정보 저장
- 동일 캐릭터 중복 선택 가능 여부 판정 (막을 경우 동시 선택 충돌 처리)
- 전원 선택 완료 여부 확인 후 게임 시작 트리거

#### 4. 캐릭터를 움직였다
- 방향키 입력을 서버가 검증 후 위치 확정 (서버 권위 모델)
- 대각 이동 시 속도 정규화 처리
- 전원 위치 정보를 매 틱 브로드캐스트

#### 5. 아이템을 먹었다
- 획득 판정은 서버가 거리/충돌로 직접 계산 (클라이언트 자가신고 금지)
- 아이템 효과 적용 및 버프 상태 갱신
- 획득된 아이템 제거 및 랜덤 위치 리스폰 관리

#### 6. 총알을 발사했다
- 발사 요청 유효성 검증 (쿨다운 등)
- 투사체 생성·이동을 서버가 직접 계산
- 총알 정보를 전원에게 브로드캐스트

#### 7. 총알에 맞았다
- 피격 판정을 서버가 직접 계산 (클라이언트 판정 신뢰 안 함)
- 데미지 계산 및 HP 갱신
- HP 0 이하 시 사망 처리 및 탈락 순번 기록

#### 8. 60초가 지났다
- 매치 타이머를 서버 절대 시각 기준으로 관리 (클라이언트 타이머는 표시용)
- 시간 종료 시 생존자들의 잔여 HP 비교 후 순위 산정

#### 9. 게임이 끝났다
- 최종 순위 결과를 전원에게 동시 전송
- 전적·보상 데이터 갱신
- 매치 리소스 정리 및 재매칭 대기열 복귀 처리
#### 맵 (3종)

- **땅이 부서지는 맵** — 시간이 지나며 바닥 타일이 하나씩 파괴되어 낙사 위험이 커진다
- **자기장 맵** — 안전 구역이 시간에 따라 계속 좁아진다
- **총알 난사 맵** — 맵 자체에서 환경 투사체가 날아온다


### 📦 클라이언트 ↔ 서버 패킷 정의

각 상황에서 클라이언트와 서버가 주고받는 패킷의 방향, 타입, 페이로드를 정의한다.

#### 1. 접속 · 로비 · 매칭
<img width="2080" height="1908" alt="패킷정의_1_접속로비매칭" src="https://github.com/user-attachments/assets/bd303504-6160-498a-8950-c30734697373" />


#### 2. 인게임 전투 — 이동 · 능력 · 아이템 · 발사
<img width="2080" height="1894" alt="image" src="https://github.com/user-attachments/assets/23ed5421-b274-4d09-bb10-24ea7202f005" />


#### 3. 인게임 전투 — 피격 판정 · 맵 기믹
<img width="2080" height="1744" alt="image" src="https://github.com/user-attachments/assets/8085e90b-c136-4be5-bdb4-62a460f2ce16" />

#### 4. 종료 · 예외 처리
<img width="2080" height="1892" alt="image" src="https://github.com/user-attachments/assets/dee40662-5a02-442a-a0e5-7d21ffecd5a4" />


### 🗄️ 데이터베이스 설계 (ERD)

참가 정보와 결과, 아이템 기록, 방 운영을 나눠 관계형 DB로 설계했다.

#### 1. 핵심 ERD — 테이블 관계도

<img width="2114" height="1186" alt="ERD_1_핵심" src="https://github.com/user-attachments/assets/a95eb950-a439-4d20-ad6f-a94c3f7951cf" />

- `players`·`characters`·`maps`·`matches`를 기준 테이블로 두고, 매치 참가 정보(`match_players`)와 최종 결과(`match_results`)를 분리했다.
- 참가자 1명당 결과는 0..1개라서, 진행 중이거나 비정상 종료된 매치는 결과 없이 참가 기록만 남는다.

#### 2. 아이템 ERD — 종류와 획득 기록

<img width="2114" height="1190" alt="ERD_2_아이템" src="https://github.com/user-attachments/assets/e3fb80ab-e273-4580-bb99-63a750d2fda6" />

- 아이템 종류와 효과는 `item_types`에서 따로 관리하고, 획득할 때마다 `item_pickups`에 새 행을 추가한다.
- 즉시 적용되는 버프는 서버 메모리에서 처리하며, 획득 로그 저장은 선택 기능으로 둔다.

#### 3. 방 운영 확장 ERD — 초대방과 준비 상태

<img width="2120" height="1190" alt="ERD_3_방운영" src="https://github.com/user-attachments/assets/9251487a-ca6e-4609-bf37-2ed77fa2d507" />

- 친구 초대 코드(`rooms`)와 4인 방 구성·준비 상태(`room_members`)를 DB에 남길 때 쓰는 확장안이다.
- 실시간 방 상태 동기화는 메모리/Redis로 처리하고, 기록이 필요한 경우에만 두 테이블을 도입한다.
