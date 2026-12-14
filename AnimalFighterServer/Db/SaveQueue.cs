using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace AnimalFighterServer
{
    public class SaveQueue
    {
        private const int MAX_TRY = 3;

        private const int RETRY_DELAY_MS = 2000;

        private readonly Channel<MatchRecord> _channel = Channel.CreateUnbounded<MatchRecord>();

        private int _pending;
        private long _saved;
        private long _failed;

        public int  Pending => Volatile.Read(ref _pending);
        public long Saved   => Interlocked.Read(ref _saved);
        public long Failed  => Interlocked.Read(ref _failed);

        public void Enqueue(MatchRecord match)
        {
            Interlocked.Increment(ref _pending);
            _channel.Writer.TryWrite(match);
        }

        public async Task RunAsync()
        {
            await foreach (MatchRecord m in _channel.Reader.ReadAllAsync())
            {
                bool ok = false;

                for (int attempt = 1; attempt <= MAX_TRY && !ok; attempt++)
                {
                    try
                    {
                        long matchId = await MatchRepository.SaveAsync(m);

                        Console.ForegroundColor = ConsoleColor.Green;
                        Console.WriteLine($"[저장] {m.RoundNo}판 → matches.id {matchId} ({m.Entries.Count}명)");
                        Console.ResetColor();

                        Interlocked.Increment(ref _saved);
                        ok = true;

                        await UpdateRankingAsync(m);

                        await SaveLogAsync(m, matchId);
                    }
                    catch (Exception ex)
                    {
                        Console.ForegroundColor = ConsoleColor.Yellow;
                        Console.WriteLine($"[저장] {m.RoundNo}판 실패 ({attempt}/{MAX_TRY}) : {ex.Message}");
                        Console.ResetColor();

                        if (attempt < MAX_TRY)
                            await Task.Delay(RETRY_DELAY_MS);
                    }
                }

                if (!ok)
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine($"[저장 실패] {m.RoundNo}판을 끝내 저장하지 못했습니다.");
                    Console.ResetColor();
                    Interlocked.Increment(ref _failed);
                }

                Interlocked.Decrement(ref _pending);
            }
        }

        private static async Task SaveLogAsync(MatchRecord m, long matchId)
        {
            if (!MongoStore.IsAvailable) return;

            try
            {
                MatchLog log = MatchLog.From(m, matchId);
                await MatchLogRepository.InsertAsync(log);
                Console.WriteLine($"[로그] {m.RoundNo}판 → MongoDB (사건 {log.Events.Count}개 · _id {log.Id})");
            }
            catch (MongoDB.Driver.MongoWriteException ex) when (ex.WriteError.Category == MongoDB.Driver.ServerErrorCategory.DuplicateKey)
            {
                Console.WriteLine($"[로그] {m.RoundNo}판 로그는 이미 있습니다 (match_id {matchId} · 11000)");
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"[로그] MongoDB 저장 실패 (판 결과는 MySQL 에 저장됨) : {ex.GetType().Name}");
                Console.ResetColor();
            }
        }

        private static async Task UpdateRankingAsync(MatchRecord m)
        {
            try
            {
                string topText = "";
                long total = 0;
                bool fromRedis = RedisCache.IsAvailable;

                var ranks = new int?[m.Entries.Count];

                if (fromRedis)
                {
                    await Task.WhenAll(m.Entries.ConvertAll(e => RankingCache.SetPointsAsync(e.Nickname, e.TotalPointsAfter)));

                    var topTask   = RankingCache.TopAsync(5);
                    var totalTask = RankingCache.CountAsync();
                    var rankTasks = m.Entries.ConvertAll(e => RankingCache.RankOfAsync(e.Nickname));
                    await Task.WhenAll(Task.WhenAll(rankTasks), topTask, totalTask);

                    total   = totalTask.Result;
                    topText = string.Join("|", topTask.Result.ConvertAll(t => $"{t.Rank},{t.Nickname},{t.Score}"));
                    for (int i = 0; i < ranks.Length; i++) ranks[i] = rankTasks[i].Result;
                }
                else if (Db.IsAvailable)
                {
                    var top = await RankingRepository.TopAsync(5);
                    var rows = new List<string>();
                    for (int i = 0; i < top.Count; i++) rows.Add($"{i + 1},{top[i].Nickname},{top[i].TotalPoints}");
                    topText = string.Join("|", rows);
                }

                var log = new System.Text.StringBuilder();
                for (int i = 0; i < m.Entries.Count; i++)
                {
                    MatchEntry e = m.Entries[i];
                    int? rank = ranks[i];

                    if (log.Length > 0) log.Append(" · ");
                    log.Append($"{e.Nickname} {(rank?.ToString() ?? "-")}위({e.TotalPointsAfter}점)");

                    ClientSession? s = GameServer.Instance.FindSessionByDbId(e.PlayerId);
                    if (s != null)
                    {
                        s.TotalPoints = e.TotalPointsAfter;
                        _ = s.SendAsync(new RankingPacket
                        {
                            Top      = topText,
                            MyRank   = rank ?? 0,
                            MyPoints = e.TotalPointsAfter,
                            Gained   = e.Points,
                            Total    = (int)total,
                        });
                    }
                }

                Console.WriteLine($"[랭킹] {m.RoundNo}판 반영 ({(fromRedis ? "Redis" : "MySQL")}) — {log}");
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"[랭킹] Redis 갱신 실패 (판은 저장됨) : {ex.Message}");
                Console.ResetColor();
            }
        }
    }
}
