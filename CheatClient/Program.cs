using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CheatClient
{
    /// <summary>
    /// ═══════════════════════════════════════════════
    ///  애니멀 파이터 치트 클라이언트 (6주차 예제 G 를 애니멀 파이터용으로)
    ///
    ///  서버를 공격해 보는 도구입니다. 봇 두 명이 접속합니다.
    ///      피해자   가만히 서 있는 사람
    ///      공격자   치트를 시도하는 사람
    ///
    ///  서버가 제대로 막고 있으면 전부 "차단" 이 나오고,
    ///  서버 창에는 보라색 [차단] 줄이 찍힙니다.
    ///
    ///    1  정상 이동            (기준 — 이건 통과해야 정상)
    ///    2  순간이동             MOVE dx=8          → 거리 검사
    ///    3  남의 캐릭터 조종      피해자 번호로 MOVE  → 주소 검사
    ///    4  남의 주소 가로채기    토큰 없이 HELLO     → UDP 토큰 검사
    ///    5  속도핵               MOVE 300번 연타     → 걸음 쿨타임 + 입력 버퍼
    ///    6  연사                 FIRE 100번 연타     → 발사 쿨타임 (판 진행 중)
    ///    7  SQL 인젝션 닉네임     ' OR 1=1 #         → 파라미터(@nick)
    ///    0  종료
    ///
    ///  ★ 클라이언트가 HP · 피해 · 순위를 보내는 패킷은 애초에 없습니다.
    ///    그래서 "HP 999" 같은 조작은 보낼 방법 자체가 없습니다. (서버 권위)
    /// ═══════════════════════════════════════════════
    /// </summary>
    public static class Program
    {
        private static Bot _victim = null!;
        private static Bot _attacker = null!;

        public static async Task Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            // 인자 : [서버 주소] [--all] — "--" 로 시작하지 않는 첫 인자를 주소로 (CheatClient --all 만 써도 되게)
            string? ip = args.FirstOrDefault(a => !a.StartsWith("--"));
            if (!string.IsNullOrWhiteSpace(ip)) Bot.ServerIp = ip;

            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("╔═══════════════════════════════════════╗");
            Console.WriteLine("║  애니멀 파이터 치트 클라이언트         ║");
            Console.WriteLine("║  서버가 막는지 확인하는 도구입니다     ║");
            Console.WriteLine("╚═══════════════════════════════════════╝");
            Console.ResetColor();

            try
            {
                _victim   = await Bot.ConnectAsync("피해자" + new Random().Next(10, 99));
                _attacker = await Bot.ConnectAsync("공격자" + new Random().Next(10, 99));
            }
            catch (Exception ex)
            {
                Bad($"서버에 접속하지 못했습니다 : {ex.Message}");
                return;
            }

            Console.WriteLine($"  피해자 접속번호 {_victim.PlayerId} · 공격자 접속번호 {_attacker.PlayerId}");
            Console.WriteLine();

            bool auto = args.Contains("--all");
            var order = new[] { "1", "2", "3", "4", "5", "7", "6" };
            int step = 0;

            while (true)
            {
                string? key;
                if (auto)
                {
                    if (step >= order.Length) break;
                    key = order[step++];
                }
                else
                {
                    Console.WriteLine("──────────────────────────────────────");
                    Console.WriteLine("  1 정상 이동   2 순간이동   3 남의 캐릭터 조종   4 주소 가로채기");
                    Console.WriteLine("  5 속도핵     6 연사(판 진행 중)   7 SQL 인젝션   0 종료");
                    Console.Write("  선택 > ");
                    key = Console.ReadLine()?.Trim();
                }

                try
                {
                    switch (key)
                    {
                        case "1": await NormalMoveAsync();   break;
                        case "2": await TeleportAsync();     break;
                        case "3": await ImpersonateAsync();  break;
                        case "4": await HijackAsync();       break;
                        case "5": await SpeedHackAsync();    break;
                        case "6": await RapidFireAsync();    break;
                        case "7": await SqlInjectionAsync(); break;
                        case "0": case null: _victim.Close(); _attacker.Close(); return;
                    }
                }
                catch (Exception ex)
                {
                    Warn($"시험 중 에러 : {ex.Message}");
                }
                Console.WriteLine();
            }

            _victim.Close();
            _attacker.Close();
        }

        // ── 1. 정상 이동 ──
        private static async Task NormalMoveAsync()
        {
            Console.WriteLine("  [1] 정상 이동 — 오른쪽(또는 왼쪽)으로 3칸, 걸음 속도에 맞춰");
            var before = await _attacker.WhereAsync();
            int dir = before.x < 10 ? 1 : -1;
            for (int i = 0; i < 3; i++)
            {
                _attacker.SendUdp($"MOVE|{_attacker.PlayerId}|{_attacker.NextSeq()}|{dir}|0");
                await Task.Delay(260);
            }
            await Task.Delay(400);
            var after = await _attacker.WhereAsync();
            int moved = Math.Abs(after.x - before.x);
            Console.WriteLine($"      {Pos(before)} → {Pos(after)}");
            if (moved == 3) Ok("통과 : 정상 입력은 그대로 반영됩니다.");
            else Warn($"{moved}칸 움직였습니다 (판 시작 순간이었거나 맵 끝일 수 있습니다).");
        }

        // ── 2. 순간이동 ──
        private static async Task TeleportAsync()
        {
            Console.WriteLine("  [2] 순간이동 — MOVE 에 dx=8 을 넣어서 보냄");
            var before = await _attacker.WhereAsync();
            _attacker.SendUdp($"MOVE|{_attacker.PlayerId}|{_attacker.NextSeq()}|8|0");
            await Task.Delay(500);
            var after = await _attacker.WhereAsync();
            Console.WriteLine($"      {Pos(before)} → {Pos(after)}");
            if (Math.Abs(after.x - before.x) <= 1) Ok("차단 : 방향 값은 -1~1 만 받습니다. (서버 창 [차단] 거리)");
            else Bad("뚫림 : 한 번에 여러 칸을 움직였습니다.");
        }

        // ── 3. 남의 캐릭터 조종 ──
        private static async Task ImpersonateAsync()
        {
            Console.WriteLine("  [3] 남의 캐릭터 조종 — 공격자 소켓에서 피해자 번호로 MOVE");
            var before = await _victim.WhereAsync();
            for (int i = 0; i < 5; i++)
            {
                _attacker.SendUdp($"MOVE|{_victim.PlayerId}|{_victim.PeekSeq() + 1000 + i}|1|0");
                await Task.Delay(150);
            }
            await Task.Delay(400);
            var after = await _victim.WhereAsync();
            Console.WriteLine($"      피해자 {Pos(before)} → {Pos(after)}");
            if (before == after) Ok("차단 : 등록된 주소가 아닌 곳에서 온 입력은 버립니다. (서버 창 [차단] 주소)");
            else Bad("뚫림 : 다른 사람이 피해자를 움직였습니다.");
        }

        // ── 4. 주소 가로채기 ──
        private static async Task HijackAsync()
        {
            Console.WriteLine("  [4] 주소 가로채기 — 피해자 번호로 HELLO (토큰은 모름)");
            Console.WriteLine("      성공하면 서버가 피해자의 STATE 를 공격자에게 보내고, 피해자 입력이 막힙니다.");
            _attacker.SendUdp($"HELLO|{_victim.PlayerId}|12345");
            _attacker.SendUdp($"HELLO|{_victim.PlayerId}|0");
            await Task.Delay(300);

            var before = await _victim.WhereAsync();
            int dir = before.x < 10 ? 1 : -1;
            _victim.SendUdp($"MOVE|{_victim.PlayerId}|{_victim.NextSeq()}|{dir}|0");
            await Task.Delay(500);
            var after = await _victim.WhereAsync();
            Console.WriteLine($"      피해자 자기 입력 : {Pos(before)} → {Pos(after)}");
            if (after != before) Ok("차단 : 토큰이 틀린 HELLO 는 무시합니다. 피해자는 여전히 자기 캐릭터를 움직입니다. (서버 창 [차단] 토큰)");
            else Warn("피해자가 안 움직였습니다 (맵 끝이거나 판이 바뀌는 순간일 수 있습니다). 다시 해 보세요.");
        }

        // ── 5. 속도핵 ──
        private static async Task SpeedHackAsync()
        {
            Console.WriteLine("  [5] 속도핵 — 1초 동안 MOVE 300번 (전부 dx=1 · 규칙은 지킴)");
            var before = await _attacker.WhereAsync();
            int dir = before.x < 10 ? 1 : -1;

            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 300; i++)
            {
                _attacker.SendUdp($"MOVE|{_attacker.PlayerId}|{_attacker.NextSeq()}|{dir}|0");
                if (i % 10 == 9) await Task.Delay(33);
            }
            while (sw.ElapsedMilliseconds < 1000) await Task.Delay(20);
            await Task.Delay(800);

            var after = await _attacker.WhereAsync();
            int moved = Math.Abs(after.x - before.x);
            double sec = sw.Elapsed.TotalSeconds;
            int normal = (int)Math.Ceiling(sec * 1000 / (4 * 33)) + 1;   // 여우 걸음 4틱 = 132ms 에 한 칸
            Console.WriteLine($"      300번 보냄 → {sec:0.0}초 동안 {moved}칸 이동 ({Pos(before)} → {Pos(after)}) · 정상 속도라면 최대 {normal}칸");
            if (moved <= normal) Ok("차단 : 걸음 쿨타임 때문에 정상 속도 이상 못 갑니다. 나머지는 입력 버퍼(5개)에서 버려짐 (서버 통계 '폐기').");
            else Bad("뚫림 : 패킷을 많이 보낸 만큼 빨라졌습니다.");
        }

        // ── 6. 연사 ──
        private static async Task RapidFireAsync()
        {
            Console.WriteLine("  [6] 연사 — 1초 동안 FIRE 100번 (판이 진행 중이어야 합니다)");
            await _victim.ReadyAsync();
            await _attacker.ReadyAsync();
            if (!_attacker.InRound) Console.WriteLine("      두 봇이 준비했습니다. 판이 시작되기를 기다립니다...");
            if (!await _attacker.WaitForRoundAsync(25))
            {
                Warn("판이 시작되지 않았습니다. 두 봇이 준비했으니 카운트다운 뒤 다시 해 보세요 (서버 창에서 start).");
                return;
            }

            int before = _attacker.BulletsFiredByMe;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 100; i++)
            {
                _attacker.SendUdp($"FIRE|{_attacker.PlayerId}|{_attacker.NextSeq()}|1|0");
                if (i % 10 == 9) await Task.Delay(100);
            }
            while (sw.ElapsedMilliseconds < 1000) await Task.Delay(20);
            await Task.Delay(500);

            int shots = _attacker.BulletsFiredByMe - before;
            Console.WriteLine($"      100번 보냄 → 총알 {shots}발 생김");
            if (shots <= 4) Ok("차단 : 발사 쿨타임(0.3~0.6초)은 서버가 셉니다. 가장 빠른 여우(0.3초)도 1초에 4발이 한계입니다. (서버 창 [차단] 연사)");
            else Bad("뚫림 : 보낸 만큼 총알이 나갔습니다.");
        }

        // ── 7. SQL 인젝션 ──
        private static async Task SqlInjectionAsync()
        {
            const string payload = "' OR 1=1 #";
            Console.WriteLine("  [7] SQL 인젝션 — 닉네임에 SQL 조각을 넣어 로그인");
            Console.WriteLine($"      보내는 닉네임 : {payload}");

            Bot evil = await Bot.ConnectAsync(payload);
            Console.WriteLine($"      서버 응답 : {evil.WelcomeMessage}");
            Console.WriteLine($"      서버가 정한 이름 : {evil.ServerNickname}");

            if (evil.WelcomeMessage.Contains("DB"))
                Warn("판정 불가 : 서버가 DB 없이 돌고 있습니다.");
            else if (evil.WelcomeMessage.Contains("이미 접속 중") || (evil.ServerNickname.Length > 0 && evil.ServerNickname != payload))
                Bad("뚫림 : 다른 사람 계정으로 로그인되었습니다. (서버를 --unsafesql 로 켰나요?)");
            else
                Ok("차단 : 입력이 \"닉네임 값\" 으로만 쓰였습니다 (@nick 파라미터). 그 이름의 새 플레이어일 뿐입니다.");

            evil.Close();
        }

        private static string Pos((int x, int y) p) => $"({p.x},{p.y})";
        private static void Ok(string m)   { Console.ForegroundColor = ConsoleColor.Green;  Console.WriteLine("  → " + m); Console.ResetColor(); }
        private static void Bad(string m)  { Console.ForegroundColor = ConsoleColor.Red;    Console.WriteLine("  → " + m); Console.ResetColor(); }
        private static void Warn(string m) { Console.ForegroundColor = ConsoleColor.Yellow; Console.WriteLine("  → " + m); Console.ResetColor(); }
    }

    /// <summary>접속해서 패킷을 주고받는 봇 하나</summary>
    public class Bot
    {
        public static string ServerIp = "127.0.0.1";

        public int    PlayerId;
        public int    Token;
        public string WelcomeMessage = "";
        public string ServerNickname = "";
        public int    BulletsFiredByMe;
        public volatile bool InRound;

        private Socket _tcp = null!;
        private Socket _udp = null!;
        private IPEndPoint _server = null!;
        private int _seq;
        private bool _running = true;
        private readonly Dictionary<int, (int x, int y)> _pos = new();
        private readonly HashSet<int> _seenBullets = new();
        private readonly object _lock = new object();
        private TaskCompletionSource<bool> _welcome = new TaskCompletionSource<bool>();

        public int NextSeq() => Interlocked.Increment(ref _seq);
        public int PeekSeq() => _seq;

        public static async Task<Bot> ConnectAsync(string nickname)
        {
            var b = new Bot();
            b._tcp = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            await b._tcp.ConnectAsync(ServerIp, 7777);
            b._udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            b._udp.Bind(new IPEndPoint(IPAddress.Any, 0));
            try { b._udp.IOControl((IOControlCode)(-1744830452), new byte[] { 0, 0, 0, 0 }, null); } catch { }
            b._server = new IPEndPoint(IPAddress.Parse(ServerIp), 7778);

            _ = b.TcpLoopAsync();
            _ = b.UdpLoopAsync();
            await b.SendTcpAsync(new { Type = 1, Nickname = nickname, Character = 2 });

            if (await Task.WhenAny(b._welcome.Task, Task.Delay(5000)) != b._welcome.Task)
                throw new Exception("WELCOME 이 오지 않습니다");

            b.SendUdp($"HELLO|{b.PlayerId}|{b.Token}");
            await Task.Delay(400);
            return b;
        }

        public Task ReadyAsync() => SendTcpAsync(new { Type = 4, Ready = 1 });

        private async Task SendTcpAsync(object p)
        {
            byte[] body = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(p));
            byte[] full = new byte[4 + body.Length];
            BitConverter.GetBytes(body.Length).CopyTo(full, 0);
            body.CopyTo(full, 4);
            await _tcp.SendAsync(full, SocketFlags.None);
        }

        public void SendUdp(string msg)
        {
            try { _udp.SendTo(Encoding.UTF8.GetBytes(msg), _server); } catch { }
        }

        private async Task<byte[]?> ReadAsync(int n)
        {
            byte[] buf = new byte[n]; int got = 0;
            while (got < n)
            {
                int r = await _tcp.ReceiveAsync(new ArraySegment<byte>(buf, got, n - got), SocketFlags.None);
                if (r == 0) return null;
                got += r;
            }
            return buf;
        }

        private async Task TcpLoopAsync()
        {
            try
            {
                while (_running)
                {
                    byte[]? h = await ReadAsync(4); if (h == null) break;
                    int len = BitConverter.ToInt32(h, 0);
                    byte[]? body = await ReadAsync(len); if (body == null) break;
                    JObject p = JObject.Parse(Encoding.UTF8.GetString(body));
                    int type = p.Value<int>("Type");
                    if (type == 11)
                    {
                        PlayerId = p.Value<int>("PlayerId");
                        Token = p.Value<int>("UdpToken");
                        WelcomeMessage = p.Value<string>("Message") ?? "";
                        ServerNickname = p.Value<string>("Nickname") ?? "";
                        _welcome.TrySetResult(true);
                    }
                    else if (type == 21 && PlayerId == 0)
                    {
                        WelcomeMessage = p.Value<string>("Message") ?? "";
                        _welcome.TrySetResult(true);
                    }
                    else if (type == 40) InRound = true;
                    else if (type == 41) InRound = false;
                }
            }
            catch { }
        }

        private async Task UdpLoopAsync()
        {
            byte[] buf = new byte[8192];
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                try
                {
                    var r = await _udp.ReceiveFromAsync(new ArraySegment<byte>(buf), SocketFlags.None, from);
                    string msg = Encoding.UTF8.GetString(buf, 0, r.ReceivedBytes);
                    string[] parts = msg.Split('|');
                    if (parts[0] == "STATE")          // STATE|틱|AckSeq|줄...
                    {
                        lock (_lock)
                            for (int i = 3; i < parts.Length; i++)
                            {
                                string[] f = parts[i].Split(',');
                                if (f.Length >= 4) _pos[int.Parse(f[0])] = (int.Parse(f[2]), int.Parse(f[3]));
                            }
                    }
                    else if (parts[0] == "BULLETS")   // BULLETS|틱|줄...
                    {
                        lock (_lock)
                            for (int i = 2; i < parts.Length; i++)
                            {
                                string[] f = parts[i].Split(',');
                                if (f.Length >= 4 && int.Parse(f[3]) == PlayerId && _seenBullets.Add(int.Parse(f[0])))
                                    BulletsFiredByMe++;
                            }
                    }
                }
                catch { if (!_running) break; }
            }
        }

        /// <summary>서버가 알려준 내 위치 (가장 최근 STATE)</summary>
        public async Task<(int x, int y)> WhereAsync()
        {
            await Task.Delay(100);
            lock (_lock) return _pos.TryGetValue(PlayerId, out var p) ? p : (-1, -1);
        }

        public async Task<bool> WaitForRoundAsync(int seconds)
        {
            for (int i = 0; i < seconds * 10 && !InRound; i++) await Task.Delay(100);
            await Task.Delay(300);
            return InRound;
        }

        public void Close()
        {
            _running = false;
            try { _tcp.Close(); } catch { }
            try { _udp.Close(); } catch { }
        }
    }
}
