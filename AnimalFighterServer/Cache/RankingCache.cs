using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace AnimalFighterServer
{
    /// <summary>
    /// ═══════════════════════════════════════════════
    ///  [9주차] 실시간 랭킹 — Redis Sorted Set
    ///
    ///  ── 키 하나에 전체 랭킹 ──
    ///
    ///    키      af:rank:points        (게임:용도:종류 — 콜론으로 나누는 게 관례)
    ///    멤버    닉네임                 (이 게임은 닉네임 = 계정, 바뀌지 않음)
    ///    점수    누적 포인트            (판마다 순위 포인트 + 킬 포인트가 쌓임)
    ///
    ///    Sorted Set 은 넣는 순간 점수 순으로 자리를 잡습니다.
    ///    그래서 TOP 10 도, "내가 몇 등인지" 도 바로 나옵니다.
    ///
    ///  ── 명령과 C# 메서드 ──
    ///
    ///    Redis 명령                                C#
    ///    ───────────────────────────────────────   ──────────────────────────────────────────
    ///    ZADD af:rank:points 86 홍길동             SortedSetAddAsync(키, 닉, 점수)
    ///    ZREVRANGE af:rank:points 0 4 WITHSCORES   SortedSetRangeByRankWithScoresAsync(키, 0, 4, Order.Descending)
    ///    ZREVRANK af:rank:points 홍길동            SortedSetRankAsync(키, 닉, Order.Descending)
    ///    ZSCORE af:rank:points 홍길동              SortedSetScoreAsync(키, 닉)
    ///    ZCARD af:rank:points                      SortedSetLengthAsync(키)
    ///
    ///  ── 원본은 MySQL ──
    ///
    ///    판 결과를 MySQL 에 먼저 저장하고(트랜잭션), MySQL 이 계산한 누적 포인트를
    ///    Redis 에 "그대로" 넣습니다 (ZADD). 더하기(ZINCRBY)를 하지 않는 이유 —
    ///    저장을 재시도하거나 Redis 를 MySQL 로 다시 채운 직후에 더하면 두 번 더해질 수 있습니다.
    ///    값을 덮어쓰면 몇 번을 다시 해도 결과가 같습니다.
    ///
    ///    Redis 를 껐다 켜서 비어 있으면 MySQL 의 players.total_points 로 다시 채웁니다(RebuildAsync).
    ///    그래서 Redis 에는 "잃어도 되는 것" 만 둡니다.
    /// ═══════════════════════════════════════════════
    /// </summary>
    public static class RankingCache
    {
        public const string KEY = "af:rank:points";

        public class Entry
        {
            public int    Rank     { get; set; }
            public string Nickname { get; set; } = "";
            public int    Score    { get; set; }
        }

        /// <summary>
        /// 누적 포인트 반영 — 판이 MySQL 에 저장된 뒤 참가자마다 부릅니다
        ///
        ///   Redis   ZADD af:rank:points 누적포인트 닉네임
        ///   C#      await RedisCache.Db0.SortedSetAddAsync(KEY, nickname, totalPoints);
        /// </summary>
        public static async Task SetPointsAsync(string nickname, int totalPoints)
        {
            await RedisCache.Db0.SortedSetAddAsync(KEY, nickname, totalPoints);
        }

        /// <summary>내 점수 (랭킹에 없으면 null)</summary>
        public static async Task<int?> PointsOfAsync(string nickname)
        {
            double? v = await RedisCache.Db0.SortedSetScoreAsync(KEY, nickname);
            return v == null ? null : (int)v.Value;
        }

        /// <summary>TOP N — 점수 높은 순</summary>
        public static async Task<List<Entry>> TopAsync(int n)
        {
            // ═══════════════════════════════════════
            // [9주차 TODO 3 · 완성] TOP N
            //
            //   Redis   ZREVRANGE af:rank:points 0 (n-1) WITHSCORES
            //   C#      SortedSetRangeByRankWithScoresAsync(KEY, 0, n - 1, Order.Descending)
            //
            //   돌려받는 것 : SortedSetEntry[]   — e.Element (멤버, RedisValue) · e.Score (double)
            //   8주차 RankingRepository.TopAsync 처럼 List 로 옮겨 담습니다.
            //     Nickname = e.Element.ToString()
            //     Score    = (int)e.Score
            //     Rank     = i + 1        ← 배열 순서가 곧 순위
            // ═══════════════════════════════════════
            SortedSetEntry[] rows = await RedisCache.Db0.SortedSetRangeByRankWithScoresAsync(
                KEY, 0, n - 1, Order.Descending);

            var list = new List<Entry>();
            for (int i = 0; i < rows.Length; i++)
            {
                list.Add(new Entry
                {
                    Rank     = i + 1,
                    Nickname = rows[i].Element.ToString(),
                    Score    = (int)rows[i].Score,
                });
            }
            return list;
        }

        /// <summary>
        /// 내 순위 (1위부터). 랭킹에 없으면 null
        ///
        /// ★ ZREVRANK 는 0부터 셉니다. 1등이 0 입니다. 그래서 + 1.
        /// ★ 없는 멤버면 Redis 가 nil 을 주고, C# 에서는 null 이 옵니다. (8주차 NULL 과 같은 이야기)
        /// </summary>
        public static async Task<int?> RankOfAsync(string nickname)
        {
            // ═══════════════════════════════════════
            // [9주차 TODO 4 · 완성] 내 순위
            //
            //   Redis   ZREVRANK af:rank:points 닉네임
            //   C#      long? r = await SortedSetRankAsync(KEY, nickname, Order.Descending);
            //
            //   r 이 null 이면 null, 아니면 (int)r + 1
            // ═══════════════════════════════════════
            long? r = await RedisCache.Db0.SortedSetRankAsync(KEY, nickname, Order.Descending);
            return r == null ? null : (int)r.Value + 1;
        }

        /// <summary>랭킹에 몇 명 있나</summary>
        public static async Task<long> CountAsync()
            => await RedisCache.Db0.SortedSetLengthAsync(KEY);

        /// <summary>
        /// MySQL 에서 다시 채우기 — Redis 가 비어 있을 때 (처음 켰을 때, 재시작했을 때)
        ///
        /// 돌려주는 값 : 채운 사람 수
        /// </summary>
        public static async Task<int> RebuildAsync()
        {
            // ── MySQL 에서 읽기 (8주차와 같은 모양, 완성본) ──
            List<RankingRepository.PointRow> rows = await RankingRepository.AllPointsAsync();

            // ═══════════════════════════════════════
            // [9주차 TODO 5 · 완성] Redis 다시 채우기
            //
            //   1. 키를 지운다                    KeyDeleteAsync(KEY)
            //   2. 1000명씩 묶어서 넣는다         SortedSetAddAsync(KEY, SortedSetEntry[])
            //        new SortedSetEntry(닉네임, 점수)
            //
            //   ★ 한 명씩 10만 번 보내면 왕복이 10만 번입니다.
            //     묶어서 보내면 ZADD 한 번에 1000명 — 왕복이 100번으로 줄어듭니다.
            // ═══════════════════════════════════════
            IDatabase db = RedisCache.Db0;
            await db.KeyDeleteAsync(KEY);

            var batch = new List<SortedSetEntry>(1000);
            foreach (var row in rows)
            {
                batch.Add(new SortedSetEntry(row.Nickname, row.TotalPoints));
                if (batch.Count == 1000)
                {
                    await db.SortedSetAddAsync(KEY, batch.ToArray());
                    batch.Clear();
                }
            }
            if (batch.Count > 0)
                await db.SortedSetAddAsync(KEY, batch.ToArray());

            return rows.Count;
        }

        /// <summary>
        /// 서버 시작 · 재연결 때 — 비어 있으면 다시 채웁니다 (완성본)
        /// </summary>
        public static async Task EnsureFilledAsync(string why)
        {
            if (!RedisCache.IsAvailable || !Db.IsAvailable) return;

            try
            {
                if (await RedisCache.Db0.KeyExistsAsync(KEY))
                {
                    Console.WriteLine($"[랭킹] Redis 에 {await CountAsync()}명 있음 ({why})");
                    return;
                }

                var sw = Stopwatch.StartNew();
                int n = await RebuildAsync();
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"[랭킹] Redis 가 비어 있어 MySQL 에서 {n}명을 채웠습니다 ({sw.ElapsedMilliseconds}ms · {why})");
                Console.ResetColor();
            }
            catch (NotImplementedException ex)
            {
                Console.WriteLine($"[랭킹] {ex.Message} 가 비어 있습니다 — Redis 를 채우지 않았습니다.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[랭킹] 다시 채우기 실패 : {ex.Message}");
            }
        }
    }
}
