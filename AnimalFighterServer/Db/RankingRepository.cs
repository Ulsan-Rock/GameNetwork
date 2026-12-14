using System.Collections.Generic;
using System.Threading.Tasks;
using MySqlConnector;

namespace AnimalFighterServer
{
    public static class RankingRepository
    {
        public class RankRow
        {
            public string Nickname    { get; set; } = "";
            public int    TotalPoints { get; set; }
            public int    GamesPlayed { get; set; }
            public int    Wins        { get; set; }
            public int    TotalKills  { get; set; }
        }

        public class PointRow
        {
            public string Nickname    { get; set; } = "";
            public int    TotalPoints { get; set; }
        }

        public static async Task<List<PointRow>> AllPointsAsync()
        {
            var list = new List<PointRow>();

            await using MySqlConnection conn = await Db.OpenAsync();
            await using var cmd = new MySqlCommand(
                "SELECT nickname, total_points FROM players WHERE games_played > 0", conn);

            await using MySqlDataReader reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new PointRow
                {
                    Nickname    = reader.GetString(0),
                    TotalPoints = reader.GetInt32(1),
                });
            }
            return list;
        }

        public static async Task<List<RankRow>> TopAsync(int n)
        {
            var list = new List<RankRow>();

            await using MySqlConnection conn = await Db.OpenAsync();
            await using var cmd = new MySqlCommand(
                "SELECT nickname, total_points, games_played, wins, total_kills " +
                "FROM players WHERE games_played > 0 ORDER BY total_points DESC, id LIMIT @n", conn);
            cmd.Parameters.AddWithValue("@n", n);

            await using MySqlDataReader reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new RankRow
                {
                    Nickname    = reader.GetString(0),
                    TotalPoints = reader.GetInt32(1),
                    GamesPlayed = reader.GetInt32(2),
                    Wins        = reader.GetInt32(3),
                    TotalKills  = reader.GetInt32(4),
                });
            }
            return list;
        }
    }
}
