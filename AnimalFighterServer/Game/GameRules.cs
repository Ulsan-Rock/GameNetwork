using System;
using System.Collections.Generic;

namespace AnimalFighterServer
{
    public class CharacterStat
    {
        public int    Index;
        public int    DbId;
        public string Code      = "";
        public string Name      = "";
        public int    MaxHp;
        public int    StepTicks;
        public int    FireTicks;
        public int    Damage;
        public int    ReducePct;
        public int    SkillTicks;
        public string SkillName = "";
    }

    public enum ItemKind
    {
        Heal   = 0,
        Shoes  = 1,
        Chili  = 2,
        Shield = 3,
    }

    public enum MapKind
    {
        Zone    = 0,
        Barrage = 1,
        Crumble = 2,
    }

    public static class GameRules
    {
        public const int MAP_W   = 20;
        public const int MAP_H   = 12;
        public const int TICK_MS = 33;

        public static int Sec(double seconds) => (int)Math.Round(seconds * 1000.0 / TICK_MS);

        public static int ToSec(long ticks) => (int)Math.Ceiling(Math.Max(0, ticks) * TICK_MS / 1000.0);

        public static int RoundSeconds     = 60;
        public const  int COUNTDOWN_SEC    = 3;
        public const  int RESULT_SEC       = 5;
        public const  int AUTO_START_SEC   = 20;
        public const  int MAX_IN_MATCH     = 4;
        public static int MinPlayers       = 2;

        public const int DEFAULT_STEP_TICKS = 4;

        public static int StepTicks(int baseTicks, bool speedBuff, bool diagonal)
        {
            int t = speedBuff ? Math.Max(2, baseTicks - 1) : baseTicks;
            return diagonal ? (t * 3 + 1) / 2 : t;
        }

        public const int BULLET_STEP_TICKS = 2;
        public const int BULLET_RANGE      = 10;
        public const int MAX_BULLETS       = 200;

        public static readonly int ITEM_SPAWN_TICKS = Sec(3);
        public const int MAX_ITEMS = 4;
        public const int HEAL_AMOUNT = 30;
        public static readonly int BUFF_TICKS = Sec(5);

        public static readonly string[] ItemNames  = { "구급상자", "신발", "고추", "방패" };
        public static readonly string[] ItemCodes  = { "HEAL", "SHOES", "CHILI", "SHIELD" };

        public static readonly string[] MapNames = { "자기장", "총알 난사", "땅 붕괴" };
        public static readonly string[] MapCodes = { "ZONE", "BARRAGE", "CRUMBLE" };

        public static readonly int ZONE_START_TICKS  = Sec(15);
        public static readonly int ZONE_SHRINK_TICKS = Sec(8);
        public const int ZONE_MIN_W = 6, ZONE_MIN_H = 4;
        public static readonly int ZONE_DAMAGE_TICKS = Sec(1);
        public const int ZONE_DAMAGE = 10;

        public static readonly int BARRAGE_TICKS      = Sec(1.5);
        public static readonly int BARRAGE_FAST_TICKS = Sec(0.75);
        public static readonly int BARRAGE_FAST_AFTER = Sec(30);
        public const int BARRAGE_DAMAGE = 10;
        public const int BARRAGE_RANGE  = 25;

        public static readonly int CRUMBLE_START_TICKS = Sec(10);
        public static readonly int CRUMBLE_EVERY_TICKS = Sec(2);
        public static readonly int CRUMBLE_WARN_TICKS  = Sec(1);
        public const int CRUMBLE_CELLS = 3;
        public const int CRUMBLE_MAX_HOLES = 90;

        public static readonly int[] RankPoints = { 10, 6, 3, 1 };
        public const int KILL_POINTS = 2;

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

        public static CharacterStat[] Characters = DefaultCharacters;

        public static CharacterStat Character(int index)
            => Characters[Math.Clamp(index, 0, Characters.Length - 1)];

        public static string StatsText()
            => string.Join("|", Array.ConvertAll(Characters,
                   c => $"{c.MaxHp},{c.StepTicks},{c.FireTicks},{c.Damage},{c.ReducePct},{c.SkillTicks}"));

        public const int BLINK_CELLS = 3;
        public const int ROAR_DAMAGE = 25;
        public const int ROAR_RANGE  = 2;
        public static readonly int SHELL_TICKS = Sec(2);

        public static int ReduceDamage(int damage, int reducePct)
            => Math.Max(1, (damage * (100 - reducePct) + 50) / 100);

        public static readonly (int dx, int dy)[] Dirs =
        {
            (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1),
        };

        public static (int dx, int dy) Rotate(int dx, int dy, int steps)
        {
            int i = Array.IndexOf(Dirs, (dx, dy));
            if (i < 0) return (dx, dy);
            return Dirs[((i + steps) % 8 + 8) % 8];
        }

        public static readonly (int x, int y)[] SpawnPoints =
        {
            (1, 1), (MAP_W - 2, MAP_H - 2), (1, MAP_H - 2), (MAP_W - 2, 1),
        };

        public static bool Inside(int x, int y) => x >= 0 && x < MAP_W && y >= 0 && y < MAP_H;
    }

    public class Item
    {
        public int      Id;
        public int      X;
        public int      Y;
        public ItemKind Kind;
    }

    public class Bullet
    {
        public int  Id;
        public int  OwnerId;
        public int  X, Y;
        public int  PrevX, PrevY;
        public int  Dx, Dy;
        public int  Damage;
        public int  RangeLeft;
        public long NextMoveTick;
        public string Cause = "bullet";
    }
}
