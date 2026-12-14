using System;
using System.Collections.Concurrent;

namespace AnimalFighterServer
{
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
