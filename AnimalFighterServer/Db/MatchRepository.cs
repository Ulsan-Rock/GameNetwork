using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MySqlConnector;

namespace AnimalFighterServer
{
    public class MatchEntry
    {
        public int    PlayerId         { get; set; }
        public string Nickname         { get; set; } = "";
        public int    Character        { get; set; }
        public int    Ranking          { get; set; }
        public int    Kills            { get; set; }
        public int    DamageDealt      { get; set; }
        public int    RemainingHp      { get; set; }
        public int    EliminationOrder { get; set; }
        public int    ItemsTaken       { get; set; }
        public int    Points           { get; set; }
        public bool   Survived         { get; set; }

        public int    TotalPointsAfter { get; set; }
    }

    public class MatchRecord
    {
        public string           RoomCode  { get; set; } = "";
        public int              RoundNo   { get; set; }
        public int              Map       { get; set; }
        public DateTime         StartedAt { get; set; }
        public DateTime         EndedAt   { get; set; }
        public List<MatchEntry> Entries   { get; set; } = new List<MatchEntry>();

        public List<RoundEvent> Events    { get; set; } = new List<RoundEvent>();
    }

    public class RoundEvent
    {
        public double  T      { get; set; }
        public string  Type   { get; set; } = "";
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

    public static class MatchRepository
    {
        public static async Task<long> SaveAsync(MatchRecord match)
        {
            await using MySqlConnection conn = await Db.OpenAsync();
            await using MySqlTransaction tx = await conn.BeginTransactionAsync();

            try
            {
                await using var insertMatch = new MySqlCommand(
                    "INSERT INTO matches (map_id, round_no, player_count, started_at, ended_at) " +
                    "VALUES (@map, @round, @count, @start, @end)", conn, tx);
                insertMatch.Parameters.AddWithValue("@map",   match.Map + 1);
                insertMatch.Parameters.AddWithValue("@round", match.RoundNo);
                insertMatch.Parameters.AddWithValue("@count", match.Entries.Count);
                insertMatch.Parameters.AddWithValue("@start", match.StartedAt);
                insertMatch.Parameters.AddWithValue("@end",   match.EndedAt);
                await insertMatch.ExecuteNonQueryAsync();

                long matchId = insertMatch.LastInsertedId;

                foreach (MatchEntry e in match.Entries)
                {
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
                throw;
            }
        }
    }
}
