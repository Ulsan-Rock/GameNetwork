using System;
using System.Collections.Concurrent;

namespace AnimalFighterServer
{
    /// <summary>
    /// [애니멀 파이터] 치팅 시도 기록
    ///
    /// 막는 것은 GameLoop 의 검사들이 합니다. 여기는 "막았다" 를 눈에 보이게 남기는 곳입니다.
    /// CheatClient 를 돌리면 서버 창에 [차단] 줄이 찍힙니다.
    ///
    /// 같은 사람의 같은 종류는 2초에 한 번만 찍습니다 (속도핵은 1초에 수백 번이라 화면이 덮임).
    /// </summary>
    public static class Cheat
    {
        private static readonly ConcurrentDictionary<string, DateTime> _lastPrinted = new();
        private static readonly ConcurrentDictionary<string, long> _counts = new();

        public static void Report(ClientSession s, string kind, string detail)
        {
            _counts.AddOrUpdate(kind, 1, (_, n) => n + 1);

            string key = $"{s.PlayerId}:{kind}";
            DateTime now = DateTime.Now;
            if (_lastPrinted.TryGetValue(key, out DateTime last) && (now - last).TotalSeconds < 2) return;
            _lastPrinted[key] = now;

            Console.ForegroundColor = ConsoleColor.Magenta;
            Console.WriteLine($"[차단] {s.Nickname}(ID:{s.PlayerId}) {kind} — {detail}");
            Console.ResetColor();
        }

        public static string Summary()
        {
            if (_counts.IsEmpty) return "없음";
            var parts = new System.Collections.Generic.List<string>();
            foreach (var kv in _counts) parts.Add($"{kv.Key} {kv.Value}");
            return string.Join(" · ", parts);
        }
    }
}
