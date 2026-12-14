using UnityEngine;

namespace AnimalFighter
{
    /// <summary>
    /// 애니멀 파이터 클라이언트 설정
    ///
    /// ★ 서버 GameRules.cs 와 같은 값이어야 하는 것들이 있습니다.
    ///   (걸음 틱 · 발사 쿨타임 · 대각선 보정)
    ///   다르면 예측(6주차)이 틀어져서 내 캐릭터가 자꾸 뒤로 튑니다.
    ///
    ///   판정에 쓰는 값(피해 · HP · 아이템 효과)은 서버만 압니다.
    ///   여기 있는 HP 등은 대기실 화면에 "보여주기" 용입니다.
    /// </summary>
    public static class GameConfig
    {
        // ── 서버 주소 ── (같은 PC 에서 서버를 켜면 127.0.0.1)
        public static string ServerIp = "127.0.0.1";
        public const int TCP_PORT = 7777;
        public const int UDP_PORT = 7778;

        // ── 맵 ──
        public const int MAP_WIDTH  = 20;
        public const int MAP_HEIGHT = 12;

        // ── 틱 ── 서버와 같음 (33ms ≒ 초당 30번)
        public const float TICK = 0.033f;

        public const int MAX_PLAYERS = 4;

        // ── 캐릭터 ── (서버 GameRules.DefaultCharacters · sql/schema.sql 과 같은 순서 · 같은 값)
        public static readonly string[] CharNames   = { "토끼", "곰", "여우", "거북" };
        public static readonly string[] CharLetters = { "토", "곰", "여", "거" };
        public static readonly int[]    CharHp      = { 95, 135, 90, 100 };
        public static readonly int[]    StepTicks   = { 3, 5, 4, 4 };       // 한 칸 걷는 틱
        public static readonly int[]    FireTicks   = { 12, 18, 9, 15 };    // 발사 쿨타임 틱 (0.4 · 0.6 · 0.3 · 0.5초)
        public static readonly int[]    SkillTicks  = { 152, 212, 182, 303 }; // 스킬 쿨타임 틱 (5 · 7 · 6 · 10초)
        public static readonly string[] SkillNames  = { "깡총", "포효", "부채꼴", "껍질" };
        public static readonly int[]    CharDamage  = { 16, 14, 13, 14 };   // 총알 피해 (보여주기용 · 판정은 서버)
        public static readonly int[]    CharReduce  = { 0, 0, 0, 20 };      // 받는 피해 감소 %
        public static readonly string[] CharRoles   = { "기동 · 회피", "탱커 · 근접", "딜러 · 연사", "방어 · 버티기" };
        public static readonly string[] SkillDesc   =
        {
            "보는 쪽으로 3칸 순간이동",
            "2칸 안의 적 모두에게 피해 25",
            "3방향으로 동시에 발사",
            "2초 무적 (그동안 이동 · 발사 불가)",
        };
        public static readonly string[] CharDesc    =
        {
            "가장 빠름 · 깡총으로 들어가고 빠지기",
            "가장 단단함 · 붙으면 포효",
            "초당 피해 최고 · 몸이 약함",
            "받는 피해 -20% · 껍질로 버티기",
        };

        public const int ROAR_RANGE = 2;   // 곰 포효 범위 (서버 GameRules.ROAR_RANGE)

        /// <summary>초당 피해 (대기실 능력치 막대용)</summary>
        public static float Dps(int c) => CharDamage[c] / (FireTicks[c] * TICK);

        /// <summary>초당 몇 칸 (대기실 능력치 막대용)</summary>
        public static float CellsPerSec(int c) => 1f / (StepTicks[c] * TICK);

        /// <summary>버티는 힘 = 체력 ÷ (1 - 피해 감소)</summary>
        public static float Toughness(int c) => CharHp[c] / (1f - CharReduce[c] / 100f);

        public static readonly Color[] CharColors =
        {
            new Color(0.98f, 0.80f, 0.86f),   // 토끼 분홍
            new Color(0.62f, 0.42f, 0.26f),   // 곰 갈색
            new Color(0.98f, 0.55f, 0.18f),   // 여우 주황
            new Color(0.36f, 0.72f, 0.42f),   // 거북 초록
        };

        /// <summary>
        /// 실제 걸음 틱 — 서버 GameRules.StepTicks 와 같은 식
        ///   신발 : 1틱 빠르게 (최소 2) · 대각선 : 1.5배 올림
        /// </summary>
        public static int StepTicksFor(int character, bool speedBuff, bool diagonal)
        {
            int baseTicks = StepTicks[Mathf.Clamp(character, 0, 3)];
            int t = speedBuff ? Mathf.Max(2, baseTicks - 1) : baseTicks;
            return diagonal ? (t * 3 + 1) / 2 : t;
        }

        // ── 아이템 ── (서버 ItemKind 와 같은 번호)
        public static readonly string[] ItemNames   = { "구급상자", "신발", "고추", "방패" };
        public static readonly string[] ItemLetters = { "+", "신", "고", "방" };
        public static readonly string[] ItemDesc    = { "HP +30", "5초간 빨라짐", "5초간 피해 2배", "피격 1회 무효" };
        public static readonly Color[]  ItemColors  =
        {
            new Color(0.95f, 0.30f, 0.32f),
            new Color(0.35f, 0.85f, 0.95f),
            new Color(0.98f, 0.45f, 0.12f),
            new Color(0.45f, 0.60f, 0.98f),
        };

        // ── 맵 ──
        public static readonly string[] MapNames = { "자기장", "총알 난사", "땅 붕괴" };
        public static readonly string[] MapDesc  =
        {
            "15초부터 안전 구역이 좁아집니다 — 붉은 곳에 있으면 1초마다 10 피해",
            "테두리에서 주인 없는 총알이 날아옵니다 — 30초부터 두 배",
            "10초부터 바닥이 무너집니다 — 깜빡이는 칸에서 벗어나세요",
        };

        // ── STATE 상태 칸 (서버 StateFlag 와 같음) ──
        public const int FLAG_ALIVE      = 1;
        public const int FLAG_SHIELD     = 2;
        public const int FLAG_SPEED      = 4;
        public const int FLAG_POWER      = 8;
        public const int FLAG_INVINCIBLE = 16;
        public const int FLAG_IN_MATCH   = 32;
        public const int FLAG_READY      = 64;

        // ── 색 ──
        public static readonly Color ColorBackground = new Color(0.10f, 0.12f, 0.20f);
        public static readonly Color ColorBoard      = new Color(0.16f, 0.21f, 0.18f);
        public static readonly Color ColorGrid       = new Color(0.24f, 0.30f, 0.26f);
        public static readonly Color ColorZone       = new Color(0.85f, 0.15f, 0.20f, 0.28f);
        public static readonly Color ColorHole       = new Color(0.02f, 0.02f, 0.04f, 1f);
        public static readonly Color ColorWarn       = new Color(1.00f, 0.55f, 0.10f, 0.75f);
        public static readonly Color ColorMe         = new Color(1.00f, 0.92f, 0.30f);
        public static readonly Color ColorBulletMine = new Color(1.00f, 0.95f, 0.45f);
        public static readonly Color ColorBullet     = new Color(1.00f, 1.00f, 1.00f);
        public static readonly Color ColorBulletEnv  = new Color(0.80f, 0.45f, 1.00f);

        public static bool IsInside(int x, int y)
        {
            return x >= 0 && x < MAP_WIDTH && y >= 0 && y < MAP_HEIGHT;
        }
    }
}
