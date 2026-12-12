using System.Collections.Generic;
using System.Threading.Tasks;
using MySqlConnector;

namespace AnimalFighterServer
{
    /// <summary>
    /// 랭킹 — MySQL 에서 (8주차)
    ///
    ///  SQL   SELECT nickname, total_points, games_played, wins, total_kills
    ///        FROM players
    ///        ORDER BY total_points DESC, id
    ///        LIMIT 10
    ///
    ///  ★ 인덱스 idx_rank (total_points DESC, id) 가 있어야 10줄만 읽습니다.
    ///    정렬 방향이 섞이면(DESC · ASC) 인덱스를 못 써서 전체를 읽고 정렬합니다. (9주차 정정)
    ///
    ///  ★ TOP 10 은 MySQL 로도 빠르지만 "내 순위" 는 나보다 위인 사람을 전부 세야 해서 무겁습니다.
    ///    그래서 실시간 순위는 Redis Sorted Set 이 맡고 (RankingCache), 이 클래스는
    ///    Redis 가 없을 때 대신 읽기 · Redis 를 다시 채우기 용도입니다.
    /// </summary>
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

        /// <summary>Redis 랭킹을 다시 채울 때 — 한 판이라도 한 사람 전부</summary>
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

        /// <summary>TOP N — 여러 줄 읽기 (8주차 : reader 를 List 로 옮겨 담아 돌려줌)</summary>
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
