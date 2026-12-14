namespace AnimalFighterServer
{
    /// <summary>
    /// TCP 패킷 종류 (3주차 : 길이 머리말 + JSON)
    ///
    /// ★ TCP 로 보내는 것 = 놓치면 안 되는 것
    ///   로그인 · 채팅 · 대기실 · 피격 · 킬 · 아이템 · 맵 이벤트 · 판 결과
    ///   한 번 놓치면 HP 표시나 순위가 영영 틀어집니다.
    ///
    /// ★ 클라이언트 JSON 파서가 단순해서(키로 값 찾기) 패킷은 전부 "한 층" 입니다.
    ///   목록은 "a,b,c|a,b,c" 처럼 문자열 하나로 보냅니다.
    /// </summary>
    public static class PacketType
    {
        // ── 클라이언트 → 서버 ──
        public const int LOGIN  = 1;   // 닉네임 + 고른 캐릭터
        public const int CHAT   = 2;   // 채팅
        public const int SELECT = 3;   // [애니멀 파이터] 캐릭터 고르기
        public const int READY  = 4;   // [애니멀 파이터] 준비 / 준비 취소

        // ── 서버 → 클라이언트 ──
        public const int WELCOME    = 11;
        public const int CHAT_ECHO  = 12;
        public const int PLAYER_IN  = 20;
        public const int PLAYER_OUT = 21;
        public const int LOBBY      = 22;  // [애니멀 파이터] 대기실 상태

        // 6주차부터 : 판정 결과는 TCP 로
        public const int TAKEN = 30;   // 누가 어떤 아이템을 먹었다
        public const int SCORE = 31;   // 점수판 (HP · 킬)
        public const int HIT   = 32;   // [애니멀 파이터] 누가 누구를 맞혔다
        public const int KILL  = 33;   // [애니멀 파이터] 누가 탈락했다
        public const int SKILL = 35;   // [애니멀 파이터] 스킬 사용 (화면 효과용)
        public const int MAP_EVENT = 36; // [애니멀 파이터] 자기장 · 붕괴 경고 · 구멍

        // 8주차부터 : 판은 서버가 시작하고 끝냅니다
        public const int ROUND_START = 40;
        public const int ROUND_END   = 41;
        public const int RANKING     = 42; // [애니멀 파이터] 판 저장 뒤 전체 랭킹 (Redis)
    }

    /// <summary>
    /// UDP 패킷 종류 (5주차 : 문자열, 6주차 : 좌표 대신 "의도")
    ///
    ///   클라 → 서버
    ///     HELLO|id|토큰          UDP 주소 등록 (WELCOME 에서 받은 토큰을 같이 보냄)
    ///     MOVE |id|seq|dx|dy     이쪽으로 갈래
    ///     FIRE |id|seq|dx|dy     이쪽으로 쏠래
    ///     SKILL|id|seq|dx|dy     스킬 쓸래 (보는 방향 · 0|0 이면 마지막으로 걸은 쪽)
    ///
    ///   서버 → 클라 (초당 30번)
    ///     STATE|틱|AckSeq|id,닉,x,y,hp,maxHp,캐릭터,상태,방향x,방향y|...    (매 틱)
    ///     BULLETS|틱|id,x,y,쏜사람,방향x,방향y|...                          (바뀌었을 때 + 0.5초마다)
    ///     ITEMS|틱|id,x,y,종류|...                                           (바뀌었을 때 + 0.5초마다)
    ///     틱 = 서버 틱 번호. 클라이언트는 이미 받은 것보다 작은 틱은 버립니다 (늦게 온 옛 패킷)
    ///
    ///   ★ 클라이언트는 결과(좌표 · HP · 맞았는지)를 보내지 않습니다. 의도만 보냅니다.
    /// </summary>
    public static class UdpPacket
    {
        public const string HELLO   = "HELLO";
        public const string MOVE    = "MOVE";
        public const string FIRE    = "FIRE";
        public const string SKILL   = "SKILL";
        public const string STATE   = "STATE";
        public const string BULLETS = "BULLETS";
        public const string ITEMS   = "ITEMS";
    }

    /// <summary>STATE 의 "상태" 칸 (비트 묶음)</summary>
    public static class StateFlag
    {
        public const int ALIVE      = 1;
        public const int SHIELD     = 2;
        public const int SPEED      = 4;
        public const int POWER      = 8;
        public const int INVINCIBLE = 16;
        public const int IN_MATCH   = 32;
        public const int READY      = 64;
    }

    // ═══════════════════════════════════════
    // 클라이언트 → 서버
    // ═══════════════════════════════════════

    public class LoginPacket
    {
        public int    Type      { get; set; } = PacketType.LOGIN;
        public string Nickname  { get; set; } = "";
        public int    Character { get; set; }          // [애니멀 파이터] 0~3
    }

    public class ChatPacket
    {
        public int    Type    { get; set; } = PacketType.CHAT;
        public string Message { get; set; } = "";
    }

    public class SelectPacket
    {
        public int Type      { get; set; } = PacketType.SELECT;
        public int Character { get; set; }
    }

    public class ReadyPacket
    {
        public int Type  { get; set; } = PacketType.READY;
        public int Ready { get; set; }                 // 1 준비 · 0 취소
    }

    // ═══════════════════════════════════════
    // 서버 → 클라이언트
    // ═══════════════════════════════════════

    public class WelcomePacket
    {
        public int    Type      { get; set; } = PacketType.WELCOME;
        public int    PlayerId  { get; set; }
        public string Message   { get; set; } = "";
        /// <summary>서버가 확정한 닉네임 (DB 에 있는 이름)</summary>
        public string Nickname  { get; set; } = "";
        /// <summary>
        /// [애니멀 파이터] UDP 토큰
        ///
        /// 6주차에는 "처음 MOVE 를 보낸 주소" 를 그 사람 주소로 등록했습니다.
        /// 그러면 남이 먼저 내 번호로 패킷을 보내면 내 주소 자리를 빼앗깁니다.
        /// TCP(로그인한 연결)로만 받은 번호를 HELLO 에 같이 보내야 주소가 등록됩니다.
        /// </summary>
        public int    UdpToken  { get; set; }
        public int    Character { get; set; }
        public int    TotalPoints { get; set; }      // DB 누적 포인트
    }

    public class ChatEchoPacket
    {
        public int    Type     { get; set; } = PacketType.CHAT_ECHO;
        public string Nickname { get; set; } = "";
        public string Message  { get; set; } = "";
    }

    public class NoticePacket
    {
        public int    Type    { get; set; }
        public string Message { get; set; } = "";
    }

    /// <summary>
    /// 대기실 상태
    ///
    /// Board 형식 : "id,닉네임,캐릭터,준비(0/1)|..."
    /// Countdown  : 카운트다운 중이면 남은 초, 아니면 0
    /// AutoStart  : 자동 시작까지 남은 초 (2명 이상일 때), 아니면 0
    /// </summary>
    public class LobbyPacket
    {
        public int    Type      { get; set; } = PacketType.LOBBY;
        public string Board     { get; set; } = "";
        public int    Countdown { get; set; }
        public int    AutoStart { get; set; }
        public int    Map       { get; set; }
        public string MapName   { get; set; } = "";
        public int    Need      { get; set; }        // 시작에 필요한 최소 인원
        public string Message   { get; set; } = "";
    }

    /// <summary>아이템 획득</summary>
    public class TakenPacket
    {
        public int    Type     { get; set; } = PacketType.TAKEN;
        public int    ItemId   { get; set; }
        public int    PlayerId { get; set; }
        public string Nickname { get; set; } = "";
        public int    ItemType { get; set; }         // ItemKind
        public int    Seconds  { get; set; }         // 효과 시간 (0 = 즉시 · 1회)
    }

    /// <summary>
    /// 점수판
    ///
    /// Board 형식 : "id,닉네임,캐릭터,hp,maxHp,킬,생존(0/1)|..."
    /// </summary>
    public class ScorePacket
    {
        public int    Type  { get; set; } = PacketType.SCORE;
        public string Board { get; set; } = "";
    }

    /// <summary>피격 — Blocked 가 있으면 막힌 것 (방패 · 껍질)</summary>
    public class HitPacket
    {
        public int    Type       { get; set; } = PacketType.HIT;
        public int    AttackerId { get; set; }       // 0 = 맵 (자기장 · 난사)
        public string Attacker   { get; set; } = "";
        public int    VictimId   { get; set; }
        public string Victim     { get; set; } = "";
        public int    Damage     { get; set; }
        public int    Hp         { get; set; }
        public string Cause      { get; set; } = ""; // bullet · roar · zone · barrage
        public string Blocked    { get; set; } = ""; // "" · 방패 · 껍질
    }

    /// <summary>탈락</summary>
    public class KillPacket
    {
        public int    Type     { get; set; } = PacketType.KILL;
        public int    KillerId { get; set; }         // 0 = 맵
        public string Killer   { get; set; } = "";
        public int    VictimId { get; set; }
        public string Victim   { get; set; } = "";
        public string Cause    { get; set; } = "";   // bullet · roar · zone · barrage · fall · leave
        public int    Order    { get; set; }         // 몇 번째 탈락인가
        public int    Alive    { get; set; }         // 남은 생존자 수
    }

    /// <summary>스킬 사용 — 화면 효과용 (판정은 이미 서버가 끝냈음)</summary>
    public class SkillPacket
    {
        public int    Type      { get; set; } = PacketType.SKILL;
        public int    PlayerId  { get; set; }
        public string Nickname  { get; set; } = "";
        public int    Character { get; set; }
        public int    X         { get; set; }
        public int    Y         { get; set; }
    }

    /// <summary>
    /// 맵 이벤트
    ///
    ///   Kind = zone      안전 구역 (X1,Y1)~(X2,Y2) 가 바뀜
    ///   Kind = warn      Cells 가 곧 무너짐 (1초 뒤)
    ///   Kind = break     Cells 가 구멍이 됨
    ///   Kind = snapshot  지금 맵 전체 (판 도중에 들어온 사람용) — 구역 + 구멍 + 경고
    ///
    ///   Cells 형식 : "x:y;x:y;..."
    /// </summary>
    public class MapEventPacket
    {
        public int    Type  { get; set; } = PacketType.MAP_EVENT;
        public string Kind  { get; set; } = "";
        public int    X1    { get; set; }
        public int    Y1    { get; set; }
        public int    X2    { get; set; }
        public int    Y2    { get; set; }
        public string Cells { get; set; } = "";
        public string Warn  { get; set; } = "";
    }

    /// <summary>
    /// 판 시작 (중간에 들어온 사람에게는 남은 시간으로 보냅니다)
    ///
    /// Players 형식 : "id,닉네임,캐릭터|..."  — 이번 판 참가자
    /// </summary>
    public class RoundStartPacket
    {
        public int    Type    { get; set; } = PacketType.ROUND_START;
        public int    RoundNo { get; set; }
        public int    Seconds { get; set; }
        public int    Map     { get; set; }
        public string MapName { get; set; } = "";
        public string Players { get; set; } = "";
    }

    /// <summary>
    /// 판 끝
    ///
    /// Board 형식 : "순위,id,닉네임,캐릭터,킬,남은HP,포인트,생존(0/1)|..."
    /// </summary>
    public class RoundEndPacket
    {
        public int    Type      { get; set; } = PacketType.ROUND_END;
        public int    RoundNo   { get; set; }
        public string Board     { get; set; } = "";
        public int    NextInSec { get; set; }
    }

    /// <summary>
    /// 전체 랭킹 (판 결과를 MySQL 에 저장하고 Redis 에 반영한 뒤 본인에게)
    ///
    /// Top 형식 : "순위,닉네임,포인트|..."
    /// </summary>
    public class RankingPacket
    {
        public int    Type     { get; set; } = PacketType.RANKING;
        public string Top      { get; set; } = "";
        public int    MyRank   { get; set; }        // 0 = 순위 없음
        public int    MyPoints { get; set; }
        public int    Gained   { get; set; }
        public int    Total    { get; set; }        // 랭킹에 있는 사람 수
    }
}
