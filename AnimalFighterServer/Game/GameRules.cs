using System;
using System.Collections.Generic;

namespace AnimalFighterServer
{
    // ═══════════════════════════════════════════════
    //  [애니멀 파이터] 게임 규칙 표
    //
    //  모든 수치는 여기 한곳에 모읍니다.
    //  ★ 클라이언트 GameConfig.cs 에도 같은 값이 있습니다.
    //    이동 · 발사 쿨타임이 다르면 예측(6주차)이 틀어져서 화면이 튑니다.
    //
    //  캐릭터 스탯의 원본은 MySQL characters 테이블입니다 (5단계).
    //  DB 가 없을 때를 위해 아래에 같은 값을 기본값으로 둡니다.
    // ═══════════════════════════════════════════════

    /// <summary>캐릭터 한 종류의 능력치</summary>
    public class CharacterStat
    {
        public int    Index;            // 0 토끼 · 1 곰 · 2 여우 · 3 거북 (클라이언트와 같은 번호)
        public int    DbId;             // MySQL characters.id (DB 에서 읽으면 채워짐)
        public string Code      = "";   // RABBIT · BEAR · FOX · TURTLE
        public string Name      = "";
        public int    MaxHp;
        public int    StepTicks;        // 한 칸 걷는 데 필요한 틱 (작을수록 빠름)
        public int    FireTicks;        // 발사 쿨타임 (틱)
        public int    Damage;           // 총알 피해
        public int    ReducePct;        // 받는 피해 감소 (%)
        public int    SkillTicks;       // 스킬 쿨타임 (틱)
        public string SkillName = "";
    }

    /// <summary>아이템 종류 — 클라이언트 ItemType 과 같은 번호</summary>
    public enum ItemKind
    {
        Heal   = 0,   // 구급상자 : HP +30
        Shoes  = 1,   // 신발     : 5초간 이동 1틱 빨라짐
        Chili  = 2,   // 고추     : 5초간 피해 2배
        Shield = 3,   // 방패     : 다음 피격 1회 무효
    }

    /// <summary>맵 종류 — 판마다 돌아가며</summary>
    public enum MapKind
    {
        Zone    = 0,  // 자기장   : 안전 구역이 좁아짐
        Barrage = 1,  // 총알 난사 : 테두리에서 주인 없는 총알
        Crumble = 2,  // 땅 붕괴   : 바닥이 구멍으로 바뀜
    }

    public static class GameRules
    {
        // ── 맵 · 틱 ──
        public const int MAP_W   = 20;
        public const int MAP_H   = 12;
        public const int TICK_MS = 33;                     // 초당 약 30틱 (6주차)

        /// <summary>초 → 틱</summary>
        public static int Sec(double seconds) => (int)Math.Round(seconds * 1000.0 / TICK_MS);

        /// <summary>틱 → 초 (올림)</summary>
        public static int ToSec(long ticks) => (int)Math.Ceiling(Math.Max(0, ticks) * TICK_MS / 1000.0);

        // ── 판 진행 ──
        public static int RoundSeconds     = 60;           // --round 30 으로 바꿀 수 있음
        public const  int COUNTDOWN_SEC    = 3;
        public const  int RESULT_SEC       = 5;
        public const  int AUTO_START_SEC   = 20;           // 2명 이상이면 전원 준비 안 해도 20초 뒤 시작
        public const  int MAX_IN_MATCH     = 4;
        public static int MinPlayers       = 2;            // --min 1 로 혼자 시험해 볼 수 있음

        // ── 이동 ──
        public const int DEFAULT_STEP_TICKS = 4;           // 132ms 에 한 칸 (배틀아레나와 같음)

        /// <summary>
        /// 실제로 쓰는 걸음 틱 — 서버와 클라이언트가 같은 식을 씁니다
        ///
        ///   신발   : 1틱 빨라짐 (최소 2틱)
        ///   대각선 : 1.5배 (올림) — 칸 이동에서 대각선이 √2 배 빠르지 않게
        /// </summary>
        public static int StepTicks(int baseTicks, bool speedBuff, bool diagonal)
        {
            int t = speedBuff ? Math.Max(2, baseTicks - 1) : baseTicks;
            return diagonal ? (t * 3 + 1) / 2 : t;
        }

        // ── 총알 ──
        public const int BULLET_STEP_TICKS = 2;            // 2틱에 한 칸 (걷기의 2배)
        public const int BULLET_RANGE      = 10;           // 사거리 10칸
        public const int MAX_BULLETS       = 200;          // 안전장치

        // ── 아이템 ──
        public static readonly int ITEM_SPAWN_TICKS = Sec(3);
        public const int MAX_ITEMS = 4;
        public const int HEAL_AMOUNT = 30;
        public static readonly int BUFF_TICKS = Sec(5);

        public static readonly string[] ItemNames  = { "구급상자", "신발", "고추", "방패" };
        public static readonly string[] ItemCodes  = { "HEAL", "SHOES", "CHILI", "SHIELD" };

        // ── 맵 ──
        public static readonly string[] MapNames = { "자기장", "총알 난사", "땅 붕괴" };
        public static readonly string[] MapCodes = { "ZONE", "BARRAGE", "CRUMBLE" };

        //   자기장
        public static readonly int ZONE_START_TICKS  = Sec(15);
        public static readonly int ZONE_SHRINK_TICKS = Sec(8);
        public const int ZONE_MIN_W = 6, ZONE_MIN_H = 4;
        public static readonly int ZONE_DAMAGE_TICKS = Sec(1);
        public const int ZONE_DAMAGE = 10;

        //   총알 난사
        public static readonly int BARRAGE_TICKS      = Sec(1.5);
        public static readonly int BARRAGE_FAST_TICKS = Sec(0.75);
        public static readonly int BARRAGE_FAST_AFTER = Sec(30);
        public const int BARRAGE_DAMAGE = 10;
        public const int BARRAGE_RANGE  = 25;

        //   땅 붕괴
        public static readonly int CRUMBLE_START_TICKS = Sec(10);
        public static readonly int CRUMBLE_EVERY_TICKS = Sec(2);
        public static readonly int CRUMBLE_WARN_TICKS  = Sec(1);
        public const int CRUMBLE_CELLS = 3;
        public const int CRUMBLE_MAX_HOLES = 90;

        // ── 포인트 ──
        public static readonly int[] RankPoints = { 10, 6, 3, 1 };
        public const int KILL_POINTS = 2;

        // ── 캐릭터 ──
        //   ★ 같은 값이 sql/schema.sql 의 characters 기본 데이터에도 있습니다
        //     (서버는 DB 값을 먼저 읽고, DB 가 없을 때만 아래 값을 씁니다)
        //
        //   밸런스 (README "캐릭터 밸런스" 참고) — 두 가지 싸움을 같이 봅니다
        //     ① 줄이 잠깐씩만 맞는 싸움 (멀리서 · 움직이며) → "몇 방에 죽나" (명중 수) 가 승패를 가름
        //     ② 붙어서 계속 쏘는 싸움                     → "몇 초에 죽나" (초당 피해) 가 승패를 가름
        //     ①에서 유리한 캐릭터는 ②에서 불리하게, 또는 둘 다 비슷하게 맞춥니다.
        //     곰    체력 최고 · 한 방은 약함 (①강 ②약) + 붙으면 포효
        //     여우  초당 피해 최고 · 체력 낮음 (①약 ②강)
        //     토끼  가장 빠르고 깡총 → 종이 위에서는 조금 불리하게
        //     거북  피해 20% 감소 + 껍질 → 초당 피해는 낮게
        //           (4인전에서는 남이 싸우는 동안 버티는 거북이 너무 잘 이겨서 껍질 쿨타임 8초 → 10초)
        public static readonly CharacterStat[] DefaultCharacters =
        {
            new CharacterStat { Index = 0, Code = "RABBIT", Name = "토끼", MaxHp =  95, StepTicks = 3,
                                FireTicks = Sec(0.4), Damage = 16, ReducePct =  0, SkillTicks = Sec(5), SkillName = "깡총" },
            new CharacterStat { Index = 1, Code = "BEAR",   Name = "곰",   MaxHp = 135, StepTicks = 5,
                                FireTicks = Sec(0.6), Damage = 14, ReducePct =  0, SkillTicks = Sec(7), SkillName = "포효" },
            new CharacterStat { Index = 2, Code = "FOX",    Name = "여우", MaxHp =  90, StepTicks = 4,
                                FireTicks = Sec(0.3), Damage = 13, ReducePct =  0, SkillTicks = Sec(6), SkillName = "부채꼴" },
            new CharacterStat { Index = 3, Code = "TURTLE", Name = "거북", MaxHp = 100, StepTicks = 4,
                                FireTicks = Sec(0.5), Damage = 14, ReducePct = 20, SkillTicks = Sec(10), SkillName = "껍질" },
        };

        /// <summary>실제로 쓰는 캐릭터 표 — 시작할 때 DB(characters)에서 읽어 바꿔 끼웁니다</summary>
        public static CharacterStat[] Characters = DefaultCharacters;

        public static CharacterStat Character(int index)
            => Characters[Math.Clamp(index, 0, Characters.Length - 1)];

        // ── 스킬 ──
        public const int BLINK_CELLS = 3;                  // 토끼 : 바라보는 쪽으로 3칸
        public const int ROAR_DAMAGE = 25;                 // 곰   : 2칸 안 (5x5) 의 적 모두
        public const int ROAR_RANGE  = 2;
        public static readonly int SHELL_TICKS = Sec(2);   // 거북 : 2초 무적 + 이동·발사 불가

        /// <summary>
        /// 받는 피해 (거북 피해 감소) — 반올림
        ///   16 x 80% = 12.8 → 버리면 12, 반올림하면 13
        ///   버림만 쓰면 거북이 표에 적힌 것보다 늘 더 단단해집니다.
        /// </summary>
        public static int ReduceDamage(int damage, int reducePct)
            => Math.Max(1, (damage * (100 - reducePct) + 50) / 100);

        // ── 방향 8개 (오른쪽부터 반시계) ──
        public static readonly (int dx, int dy)[] Dirs =
        {
            (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1),
        };

        /// <summary>방향을 45도씩 돌립니다 (+1 반시계, -1 시계)</summary>
        public static (int dx, int dy) Rotate(int dx, int dy, int steps)
        {
            int i = Array.IndexOf(Dirs, (dx, dy));
            if (i < 0) return (dx, dy);
            return Dirs[((i + steps) % 8 + 8) % 8];
        }

        /// <summary>시작 위치 — 네 모서리</summary>
        public static readonly (int x, int y)[] SpawnPoints =
        {
            (1, 1), (MAP_W - 2, MAP_H - 2), (1, MAP_H - 2), (MAP_W - 2, 1),
        };

        public static bool Inside(int x, int y) => x >= 0 && x < MAP_W && y >= 0 && y < MAP_H;
    }

    /// <summary>맵에 떨어져 있는 아이템 하나</summary>
    public class Item
    {
        public int      Id;
        public int      X;
        public int      Y;
        public ItemKind Kind;
    }

    /// <summary>
    /// 날아가는 총알 하나
    ///
    /// ★ 총알은 서버만 움직입니다. 클라이언트는 BULLETS 패킷을 받아 그리기만 합니다.
    ///   "맞았다" 를 클라이언트가 정하면 벽 너머의 적도 맞출 수 있게 됩니다. (6주차 원칙)
    /// </summary>
    public class Bullet
    {
        public int  Id;
        public int  OwnerId;          // 쏜 사람의 접속 번호 (0 = 맵이 쏜 총알)
        public int  X, Y;
        public int  PrevX, PrevY;     // 한 칸 전 — 서로 엇갈려 지나가는 경우를 잡기 위해
        public int  Dx, Dy;
        public int  Damage;
        public int  RangeLeft;
        public long NextMoveTick;
        public string Cause = "bullet";
    }
}
