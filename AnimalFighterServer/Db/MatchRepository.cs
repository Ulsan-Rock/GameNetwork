using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MySqlConnector;

namespace AnimalFighterServer
{
    /// <summary>판 결과 한 줄 (한 사람)</summary>
    public class MatchEntry
    {
        public int    PlayerId         { get; set; }   // ★ DB 의 players.id (접속 번호가 아님)
        public string Nickname         { get; set; } = "";
        public int    Character        { get; set; }   // 0~3 (GameRules 번호)
        public int    Ranking          { get; set; }
        public int    Kills            { get; set; }
        public int    DamageDealt      { get; set; }
        public int    RemainingHp      { get; set; }
        public int    EliminationOrder { get; set; }   // 0 = 끝까지 생존 → DB 에는 NULL
        public int    ItemsTaken       { get; set; }
        public int    Points           { get; set; }
        public bool   Survived         { get; set; }

        /// <summary>저장 뒤 채워짐 — MySQL 이 계산한 누적 포인트 (Redis 에 그대로 넣음)</summary>
        public int    TotalPointsAfter { get; set; }
    }

    /// <summary>판 하나</summary>
    public class MatchRecord
    {
        public int              RoundNo   { get; set; }
        public int              Map       { get; set; }   // MapKind
        public DateTime         StartedAt { get; set; }
        public DateTime         EndedAt   { get; set; }
        public List<MatchEntry> Entries   { get; set; } = new List<MatchEntry>();

        /// <summary>[10주차] 판 안에서 일어난 일 — MySQL 에는 넣지 않고 MongoDB 판 로그로 갑니다</summary>
        public List<RoundEvent> Events    { get; set; } = new List<RoundEvent>();
    }

    /// <summary>
    /// 판 안의 사건 하나
    ///
    /// 사건마다 필요한 칸이 다릅니다 (피격은 피해량, 아이템은 종류, 붕괴는 칸 수 …).
    /// MySQL 표로 만들면 대부분 칸이 NULL 이 됩니다 → 그래서 MongoDB 문서로 남깁니다. (10주차)
    /// </summary>
    public class RoundEvent
    {
        public double  T      { get; set; }          // 판 시작부터 몇 초
        public string  Type   { get; set; } = "";    // hit · block · kill · pickup · skill · zone · collapse · end
        public string  Who    { get; set; } = "";
        public string? Target { get; set; }
        public int?    Damage { get; set; }
        public int?    Hp     { get; set; }
        public string? Cause  { get; set; }
        public string? Item   { get; set; }
        public int?    X      { get; set; }
        public int?    Y      { get; set; }
        public int?    Count  { get; set; }
    }

    /// <summary>
    /// 판 결과 저장 (8주차 트랜잭션)
    ///
    ///   판 하나 = SQL 세 종류
    ///     1. INSERT matches              판 한 줄
    ///     2. INSERT match_results × N    사람마다 한 줄
    ///     3. UPDATE players × N          누적 포인트 · 킬 · 승 · 판 수
    ///
    ///   ★ 셋 중 하나라도 실패하면 전부 없던 일로 (ROLLBACK)
    ///     "판은 있는데 결과가 없다" · "결과는 있는데 누적이 안 올랐다" 를 막습니다.
    /// </summary>
    public static class MatchRepository
    {
        public static async Task<long> SaveAsync(MatchRecord match)
        {
            await using MySqlConnection conn = await Db.OpenAsync();
            await using MySqlTransaction tx = await conn.BeginTransactionAsync();

            try
            {
                // 1. 판
                await using var insertMatch = new MySqlCommand(
                    "INSERT INTO matches (map_id, round_no, player_count, started_at, ended_at) " +
                    "VALUES (@map, @round, @count, @start, @end)", conn, tx);
                insertMatch.Parameters.AddWithValue("@map",   match.Map + 1);          // maps.id 는 1부터
                insertMatch.Parameters.AddWithValue("@round", match.RoundNo);
                insertMatch.Parameters.AddWithValue("@count", match.Entries.Count);
                insertMatch.Parameters.AddWithValue("@start", match.StartedAt);
                insertMatch.Parameters.AddWithValue("@end",   match.EndedAt);
                await insertMatch.ExecuteNonQueryAsync();

                long matchId = insertMatch.LastInsertedId;

                foreach (MatchEntry e in match.Entries)
                {
                    // 2. 결과
                    await using var insertResult = new MySqlCommand(
                        "INSERT INTO match_results " +
                        "(match_id, player_id, character_id, ranking, kills, damage_dealt, remaining_hp, " +
                        " elimination_order, items_taken, reward_points) " +
                        "VALUES (@m, @p, @c, @r, @k, @d, @hp, @elim, @items, @pts)", conn, tx);
                    insertResult.Parameters.AddWithValue("@m",     matchId);
                    insertResult.Parameters.AddWithValue("@p",     e.PlayerId);
                    insertResult.Parameters.AddWithValue("@c",     GameRules.Character(e.Character).DbId > 0
                                                                   ? GameRules.Character(e.Character).DbId
                                                                   : e.Character + 1);
                    insertResult.Parameters.AddWithValue("@r",     e.Ranking);
                    insertResult.Parameters.AddWithValue("@k",     e.Kills);
                    insertResult.Parameters.AddWithValue("@d",     e.DamageDealt);
                    insertResult.Parameters.AddWithValue("@hp",    e.RemainingHp);
                    insertResult.Parameters.AddWithValue("@elim",  e.EliminationOrder == 0 ? DBNull.Value : e.EliminationOrder);
                    insertResult.Parameters.AddWithValue("@items", e.ItemsTaken);
                    insertResult.Parameters.AddWithValue("@pts",   e.Points);
                    await insertResult.ExecuteNonQueryAsync();

                    // 3. 누적
                    await using var updatePlayer = new MySqlCommand(
                        "UPDATE players SET " +
                        "  total_points = total_points + @pts, " +
                        "  total_kills  = total_kills  + @k, " +
                        "  wins         = wins + @win, " +
                        "  games_played = games_played + 1 " +
                        "WHERE id = @p", conn, tx);
                    updatePlayer.Parameters.AddWithValue("@pts", e.Points);
                    updatePlayer.Parameters.AddWithValue("@k",   e.Kills);
                    updatePlayer.Parameters.AddWithValue("@win", e.Ranking == 1 ? 1 : 0);
                    updatePlayer.Parameters.AddWithValue("@p",   e.PlayerId);
                    int changed = await updatePlayer.ExecuteNonQueryAsync();
                    if (changed != 1)
                        throw new InvalidOperationException($"players.id {e.PlayerId} 가 없습니다 — 판 저장을 취소합니다");

                    // 같은 트랜잭션 안에서 바뀐 누적 포인트를 읽어 둡니다 (Redis 에 그대로 넣음)
                    await using var readTotal = new MySqlCommand(
                        "SELECT total_points FROM players WHERE id = @p", conn, tx);
                    readTotal.Parameters.AddWithValue("@p", e.PlayerId);
                    e.TotalPointsAfter = Convert.ToInt32(await readTotal.ExecuteScalarAsync());
                }

                await tx.CommitAsync();
                return matchId;
            }
            catch
            {
                await tx.RollbackAsync();
                throw;      // 저장 큐에 실패를 알립니다 (재시도)
            }
        }
    }
}
