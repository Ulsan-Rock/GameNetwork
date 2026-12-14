using System;
using System.Threading.Tasks;
using StackExchange.Redis;

namespace AnimalFighterServer
{
    public static class StatsCache
    {
        private static string TodayKey => $"af:stats:matches:{DateTime.Now:yyyyMMdd}";

        public static async Task<long> CountMatchAsync()
        {
            IDatabase db = RedisCache.Db0;
            long n = await db.StringIncrementAsync(TodayKey);
            if (n == 1) await db.KeyExpireAsync(TodayKey, TimeSpan.FromDays(2));
            return n;
        }

        public static async Task<long> TodayAsync()
        {
            RedisValue v = await RedisCache.Db0.StringGetAsync(TodayKey);
            return v.IsNull ? 0 : (long)v;
        }
    }
}
