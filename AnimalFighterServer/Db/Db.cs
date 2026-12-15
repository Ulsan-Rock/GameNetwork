using System;
using System.IO;
using System.Threading.Tasks;
using MySqlConnector;
using Newtonsoft.Json;

namespace AnimalFighterServer
{
    public static class Db
    {
        private const string SETTINGS_FILE = "dbsettings.json";

        public static string ConnectionString { get; private set; } = "";

        public static bool IsAvailable { get; private set; }

        public static string RedisConfig { get; private set; } = "";

        public static string MongoConfig { get; private set; } = "";

        private class Settings
        {
            public string ConnectionString { get; set; } = "";
            public string MySql            { get; set; } = "";
            public string Redis            { get; set; } = "";
            public string Mongo            { get; set; } = "";
        }

        public const string DEFAULT_MYSQL =
            "Server=127.0.0.1;Port=3306;Database=animal_fighter;User ID=af_server;Password=af-server-2026;Connection Timeout=3;AllowPublicKeyRetrieval=True;";
        public const string DEFAULT_REDIS = "127.0.0.1:6379";
        public const string DEFAULT_MONGO = "mongodb://127.0.0.1:27017/?serverSelectionTimeoutMS=3000";

        public static bool LoadSettings()
        {
            string path = Path.Combine(AppContext.BaseDirectory, SETTINGS_FILE);

            Settings? s = null;
            if (File.Exists(path))
            {
                try
                {
                    s = JsonConvert.DeserializeObject<Settings>(File.ReadAllText(path));
                    Console.WriteLine($"[DB] 설정 파일 {SETTINGS_FILE} 을 읽었습니다");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[DB] {SETTINGS_FILE} 을 읽지 못했습니다 ({ex.Message}) — 기본값(localhost)을 씁니다");
                }
            }
            else
            {
                Console.WriteLine($"[DB] {SETTINGS_FILE} 가 없어서 기본값(localhost · af_server)을 씁니다");
            }

            string mysql = !string.IsNullOrWhiteSpace(s?.ConnectionString) ? s!.ConnectionString : s?.MySql ?? "";
            ConnectionString = string.IsNullOrWhiteSpace(mysql) ? DEFAULT_MYSQL : mysql;
            RedisConfig      = string.IsNullOrWhiteSpace(s?.Redis)            ? DEFAULT_REDIS : s!.Redis;
            MongoConfig      = string.IsNullOrWhiteSpace(s?.Mongo)            ? DEFAULT_MONGO : s!.Mongo;
            return true;
        }

        public static async Task<MySqlConnection> OpenAsync()
        {
            var conn = new MySqlConnection(ConnectionString);
            await conn.OpenAsync();
            return conn;
        }

        public static async Task<bool> CheckAsync()
        {
            try
            {
                await using MySqlConnection conn = await OpenAsync();
                await using var cmd = new MySqlCommand("SELECT VERSION()", conn);
                object? version = await cmd.ExecuteScalarAsync();

                lock (Console.Out)
                {
                    Console.ForegroundColor = ConsoleColor.Green;
                    Console.WriteLine($"[DB] 연결 성공 — MySQL {version}");
                    Console.ResetColor();
                }

                IsAvailable = true;
            }
            catch (MySqlException ex)
            {
                lock (Console.Out)
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine($"[DB] 연결 실패 ({ex.Number}) {ex.Message}");
                    Console.WriteLine(ex.Number switch
                    {
                        1045 => "     → 아이디나 비밀번호가 틀렸습니다. sql/schema.sql 을 실행했는지, dbsettings.json 을 확인하세요.",
                        1049 => "     → DB 가 없습니다. sql/schema.sql 을 먼저 실행하세요 (README 실행 순서 2번).",
                        1042 => "     → MySQL 서버가 꺼져 있습니다. 서비스(MySQL80 · MySQL84)를 확인하세요.",
                        _    => "     → 7주차 워크북의 에러 번호 표를 확인하세요.",
                    });
                    Console.WriteLine("     DB 없이 시작합니다. 게임은 되지만 결과는 저장되지 않습니다.");
                    Console.ResetColor();
                }

                IsAvailable = false;
            }
            catch (Exception ex)
            {
                lock (Console.Out)
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine($"[DB] 연결 실패 — {ex.GetType().Name} : {ex.Message}");
                    Console.WriteLine("     DB 없이 시작합니다. 게임은 되지만 결과는 저장되지 않습니다.");
                    Console.ResetColor();
                }
                IsAvailable = false;
            }

            return IsAvailable;
        }
    }
}
