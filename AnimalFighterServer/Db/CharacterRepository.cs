using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MySqlConnector;

namespace AnimalFighterServer
{
    public static class CharacterRepository
    {
        public static async Task<bool> LoadAsync()
        {
            if (!Db.IsAvailable) return false;

            try
            {
                var loaded = new List<CharacterStat>();

                await using MySqlConnection conn = await Db.OpenAsync();
                await using var cmd = new MySqlCommand(
                    "SELECT id, code, name, max_hp, step_ticks, fire_ticks, damage, reduce_pct, skill_name, skill_ticks " +
                    "FROM characters ORDER BY id", conn);

                await using MySqlDataReader r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    loaded.Add(new CharacterStat
                    {
                        DbId       = r.GetInt32(0),
                        Code       = r.GetString(1),
                        Name       = r.GetString(2),
                        MaxHp      = r.GetInt32(3),
                        StepTicks  = r.GetInt32(4),
                        FireTicks  = r.GetInt32(5),
                        Damage     = r.GetInt32(6),
                        ReducePct  = r.GetInt32(7),
                        SkillName  = r.GetString(8),
                        SkillTicks = r.GetInt32(9),
                    });
                }

                var table = new CharacterStat[GameRules.DefaultCharacters.Length];
                for (int i = 0; i < table.Length; i++)
                {
                    CharacterStat def = GameRules.DefaultCharacters[i];
                    CharacterStat? row = loaded.Find(x => x.Code == def.Code);

                    if (row == null || row.MaxHp <= 0 || row.StepTicks < 2 || row.FireTicks < 1 || row.Damage < 0
                        || row.ReducePct < 0 || row.ReducePct > 90)
                    {
                        Console.WriteLine($"[DB] characters 에 {def.Code} 가 없거나 값이 이상해서 기본값을 씁니다");
                        table[i] = def;
                        continue;
                    }

                    row.Index = i;
                    table[i] = row;
                }

                GameRules.Characters = table;
                Console.WriteLine("[DB] 캐릭터 스탯 읽음 — " + string.Join(" · ",
                    Array.ConvertAll(table, c => $"{c.Name} HP{c.MaxHp}")));
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[DB] 캐릭터 스탯을 못 읽어서 기본값을 씁니다 : {ex.Message}");
                return false;
            }
        }
    }
}
