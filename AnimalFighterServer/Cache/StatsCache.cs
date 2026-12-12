using System;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace AnimalFighterServer
{
    /// <summary>
    /// [9주차] 오늘 판 수 — Redis 문자열 + INCR + 만료
    ///
    ///   키   af:stats:matches:20261212   (날짜마다 키가 하나)
    ///   값   오늘 저장된 판 수
    ///
    ///   INCR   : 읽고-더하고-쓰기를 Redis 가 "한 번에" 합니다.
    ///            저장 작업자가 여러 개가 되어도 숫자가 틀리지 않습니다. (예제 R 3번 · 8주차 Interlocked 와 같은 이야기)
    ///   EXPIRE : 이틀 지나면 Redis 가 알아서 지웁니다. 지난 날짜 키를 치우는 코드가 필요 없습니다. (예제 R 2번)
    ///
    ///   잃어도 되는 숫자라서 Redis 에만 둡니다. (판 결과 원본은 MySQL)
    /// </summary>
    public static class StatsCache
    {
        private static string TodayKey => $"af:stats:matches:{DateTime.Now:yyyyMMdd}";

        /// <summary>판 하나 저장될 때마다 — 돌려주는 값 : 오늘 몇 번째 판인지</summary>
        public static async Task<long> CountMatchAsync()
        {
            IDatabase db = RedisCache.Db0;
            long n = await db.StringIncrementAsync(TodayKey);
            if (n == 1) await db.KeyExpireAsync(TodayKey, TimeSpan.FromDays(2));
            return n;
        }

        /// <summary>오늘 판 수 (없으면 0)</summary>
        public static async Task<long> TodayAsync()
        {
            RedisValue v = await RedisCache.Db0.StringGetAsync(TodayKey);
            return v.IsNull ? 0 : (long)v;
        }
    }
}
