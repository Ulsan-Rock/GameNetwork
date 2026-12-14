using UnityEngine;

namespace AnimalFighter
{
    public static class GameConfig
    {
        public static string ServerIp = "127.0.0.1";
        public const int TCP_PORT = 7777;
        public const int UDP_PORT = 7778;

        public const int MAP_WIDTH  = 20;
        public const int MAP_HEIGHT = 12;

        public const float TICK = 0.033f;

        public const int MAX_PLAYERS = 4;

        public static readonly string[] CharNames   = { "토끼", "곰", "여우", "거북" };
        public static readonly string[] CharLetters = { "토", "곰", "여", "거" };
        public static readonly int[]    CharHp      = { 95, 135, 90, 100 };
        public static readonly int[]    StepTicks   = { 3, 5, 4, 4 };
        public static readonly int[]    FireTicks   = { 12, 18, 9, 15 };
        public static readonly int[]    SkillTicks  = { 152, 212, 182, 303 };
        public static readonly string[] SkillNames  = { "깡총", "포효", "부채꼴", "껍질" };
        public static readonly int[]    CharDamage  = { 16, 14, 13, 14 };
        public static readonly int[]    CharReduce  = { 0, 0, 0, 20 };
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

        public const int ROAR_RANGE = 2;

        public static void ApplyStats(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] rows = text.Split('|');
            int[] v = new int[6];
            for (int i = 0; i < rows.Length && i < CharHp.Length; i++)
            {
                string[] f = rows[i].Split(',');
                if (f.Length < 6) continue;
                bool ok = true;
                for (int k = 0; k < 6; k++) ok &= int.TryParse(f[k], out v[k]);
                if (!ok || v[0] <= 0 || v[1] < 2 || v[2] < 1 || v[5] < 1) continue;

                CharHp[i]     = v[0];
                StepTicks[i]  = v[1];
                FireTicks[i]  = v[2];
                CharDamage[i] = v[3];
                CharReduce[i] = Mathf.Clamp(v[4], 0, 90);
                SkillTicks[i] = v[5];
            }
        }

        public static float Dps(int c) => CharDamage[c] / (FireTicks[c] * TICK);

        public static float CellsPerSec(int c) => 1f / (StepTicks[c] * TICK);

        public static float Toughness(int c) => CharHp[c] / (1f - CharReduce[c] / 100f);

        public static readonly Color[] CharColors =
        {
            new Color(0.98f, 0.80f, 0.86f),
            new Color(0.62f, 0.42f, 0.26f),
            new Color(0.98f, 0.55f, 0.18f),
            new Color(0.36f, 0.72f, 0.42f),
        };

        public static int StepTicksFor(int character, bool speedBuff, bool diagonal)
        {
            int baseTicks = StepTicks[Mathf.Clamp(character, 0, 3)];
            int t = speedBuff ? Mathf.Max(2, baseTicks - 1) : baseTicks;
            return diagonal ? (t * 3 + 1) / 2 : t;
        }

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

        public static readonly string[] MapNames = { "자기장", "총알 난사", "땅 붕괴" };
        public static readonly string[] MapDesc  =
        {
            "15초부터 안전 구역이 좁아집니다 — 붉은 곳에 있으면 1초마다 10 피해",
            "테두리에서 주인 없는 총알이 날아옵니다 — 30초부터 두 배",
            "10초부터 바닥이 무너집니다 — 깜빡이는 칸에서 벗어나세요",
        };

        public const int FLAG_ALIVE      = 1;
        public const int FLAG_SHIELD     = 2;
        public const int FLAG_SPEED      = 4;
        public const int FLAG_POWER      = 8;
        public const int FLAG_INVINCIBLE = 16;
        public const int FLAG_IN_MATCH   = 32;
        public const int FLAG_READY      = 64;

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
