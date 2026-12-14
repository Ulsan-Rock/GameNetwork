using System;
using System.Threading.Tasks;
using MySqlConnector;

namespace AnimalFighterServer
{
    public class PlayerRecord
    {
        public int    Id          { get; set; }
        public string Nickname    { get; set; } = "";
        public int    TotalPoints { get; set; }
        public int    TotalKills  { get; set; }
        public int    Wins        { get; set; }
        public int    GamesPlayed { get; set; }
    }

    public static class PlayerRepository
    {
        public static bool UnsafeSql = false;

        public static async Task<PlayerRecord> LoginAsync(string nickname)
        {
            PlayerRecord? player = await FindByNicknameAsync(nickname);

            if (player == null)
            {
                try
                {
                    player = await CreateAsync(nickname);
                    Console.WriteLine($"[DB] 새 플레이어 가입 : {nickname} (id {player.Id})");
                }
                catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
                {
                    player = await FindByNicknameAsync(nickname)
                             ?? throw new InvalidOperationException("가입 직후인데 플레이어를 못 찾았습니다.");
                }
            }

            await TouchLoginAsync(player.Id);
            return player;
        }

        public static async Task<PlayerRecord?> FindByNicknameAsync(string nickname)
        {
            await using MySqlConnection conn = await Db.OpenAsync();

            MySqlCommand cmd;
            if (UnsafeSql)
            {
                cmd = new MySqlCommand(
                    "SELECT id, nickname, total_points, total_kills, wins, games_played " +
                    "FROM players WHERE nickname = '" + nickname + "'", conn);
            }
            else
            {
                cmd = new MySqlCommand(
                    "SELECT id, nickname, total_points, total_kills, wins, games_played " +
                    "FROM players WHERE nickname = @nick", conn);
                cmd.Parameters.AddWithValue("@nick", nickname);
            }

            await using (cmd)
            {
                await using MySqlDataReader reader = await cmd.ExecuteReaderAsync();

                if (!await reader.ReadAsync())
                    return null;

                return new PlayerRecord
                {
                    Id          = reader.GetInt32(0),
                    Nickname    = reader.GetString(1),
                    TotalPoints = reader.GetInt32(2),
                    TotalKills  = reader.GetInt32(3),
                    Wins        = reader.GetInt32(4),
                    GamesPlayed = reader.GetInt32(5),
                };
            }
        }

        public static async Task<PlayerRecord> CreateAsync(string nickname)
        {
            await using MySqlConnection conn = await Db.OpenAsync();
            await using var cmd = new MySqlCommand(
                "INSERT INTO players (nickname) VALUES (@nick)", conn);
            cmd.Parameters.AddWithValue("@nick", nickname);

            await cmd.ExecuteNonQueryAsync();

            return new PlayerRecord
            {
                Id       = (int)cmd.LastInsertedId,
                Nickname = nickname,
            };
        }

        public static async Task TouchLoginAsync(int playerId)
        {
            await using MySqlConnection conn = await Db.OpenAsync();
            await using var cmd = new MySqlCommand(
                "UPDATE players SET last_login_at = NOW() WHERE id = @id", conn);
            cmd.Parameters.AddWithValue("@id", playerId);

            int changed = await cmd.ExecuteNonQueryAsync();
            if (changed != 1)
                Console.WriteLine($"[DB] 경고 : 접속 시각 기록이 {changed}줄 바뀌었습니다 (id {playerId})");
        }
    }
}
