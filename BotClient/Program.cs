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

namespace BotClient
{
    public static class Program
    {
        public static string ServerIp = "127.0.0.1";
        public const int TCP_PORT = 7777;
        public const int UDP_PORT = 7778;

        public static int RoundsToPlay = 0;
        public static bool Passive;
        public static int[]? Chars;
        public static string RoomCode = "";
        public static int RoundsSeen;
        private static readonly object _printLock = new object();

        public static async Task Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            int count = 2;
            string prefix = "봇";
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--nick" && i + 1 < args.Length) prefix = args[++i];
                else if (args[i] == "--rounds" && i + 1 < args.Length && int.TryParse(args[i + 1], out int r)) { RoundsToPlay = r; i++; }
                else if (args[i] == "--ip" && i + 1 < args.Length) ServerIp = args[++i];
                else if (args[i] == "--passive") Passive = true;
                else if (args[i] == "--room" && i + 1 < args.Length) RoomCode = args[++i].Trim().ToUpperInvariant();
                else if (args[i] == "--chars" && i + 1 < args.Length)
                    Chars = Array.ConvertAll(args[++i].Split(','), x => Math.Clamp(int.Parse(x), 0, 3));
                else if (int.TryParse(args[i], out int n) && n >= 1 && n <= 12) count = n;
            }

            Print(ConsoleColor.Cyan, $"[봇] {count}마리 접속 — 서버 {ServerIp}:{TCP_PORT}" +
                                     (RoomCode.Length > 0 ? $" · 방 {RoomCode}" : " · 빠른 매칭") + " (종료 : Ctrl+C)");

            var rng = new Random();
            var bots = new List<Bot>();
            for (int i = 0; i < count; i++)
            {
                int ch = Chars != null && i < Chars.Length ? Chars[i] : rng.Next(0, 4);
                var bot = new Bot($"{prefix}{rng.Next(10, 99)}{i + 1}", ch, i);
                if (await bot.ConnectAsync()) bots.Add(bot);
                await Task.Delay(200);
            }

            if (bots.Count == 0)
            {
                Print(ConsoleColor.Red, "[봇] 서버에 접속하지 못했습니다. AnimalFighterServer 가 켜져 있는지 확인하세요.");
                return;
            }

            await Task.WhenAll(bots.Select(b => b.RunAsync()));
        }

        public static void Print(ConsoleColor color, string msg)
        {
            lock (_printLock)
            {
                Console.ForegroundColor = color;
                Console.WriteLine(msg);
                Console.ResetColor();
            }
        }
    }

    public class Bot
    {
        private static readonly string[] CharNames = { "토끼", "곰", "여우", "거북" };
        private static readonly int[] StepTicks = { 3, 5, 4, 4 };
        private static readonly int[] FireMs    = { 400, 600, 300, 500 };
        private static readonly int[] SkillMs   = { 5000, 7000, 6000, 10000 };

        private readonly string _nickname;
        private int _character;
        private string _roomCode = "";
        private readonly int _index;
        private readonly Random _rng;

        private Socket _tcp = null!;
        private Socket _udp = null!;
        private IPEndPoint _server = null!;
        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);

        private int _playerId;
        private int _token;
        private int _seq;
        private volatile bool _running = true;
        private volatile bool _playing;

        private readonly object _stateLock = new object();
        private Dictionary<int, (int x, int y, int hp, int maxHp, int ch, bool alive, bool inMatch)> _players = new();
        private long _lastStateTick = -1;
        private readonly HashSet<(int, int)> _holes = new();

        public Bot(string nickname, int character, int index)
        {
            _nickname = nickname;
            _character = character;
            _index = index;
            _rng = new Random(Environment.TickCount + index * 7919);
        }

        private void Log(ConsoleColor c, string msg) => Program.Print(c, $"[{_nickname}] {msg}");

        public async Task<bool> ConnectAsync()
        {
            try
            {
                _tcp = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                await _tcp.ConnectAsync(Program.ServerIp, Program.TCP_PORT);

                _udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                _udp.Bind(new IPEndPoint(IPAddress.Any, 0));
                try { _udp.IOControl((IOControlCode)(-1744830452), new byte[] { 0, 0, 0, 0 }, null); } catch { }
                _server = new IPEndPoint(IPAddress.Parse(Program.ServerIp), Program.UDP_PORT);

                await SendTcpAsync(new { Type = 1, Nickname = _nickname, Character = _character, Room = Program.RoomCode });
                Log(ConsoleColor.Gray, $"접속 ({CharNames[_character]})");
                return true;
            }
            catch (Exception ex)
            {
                Log(ConsoleColor.Red, $"접속 실패 : {ex.Message}");
                return false;
            }
        }

        public async Task RunAsync()
        {
            _ = TcpReceiveLoopAsync();
            _ = UdpReceiveLoopAsync();
            _ = HelloLoopAsync();
            await BrainLoopAsync();
        }

        private async Task SendTcpAsync(object packet)
        {
            byte[] body = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(packet));
            byte[] full = new byte[4 + body.Length];
            BitConverter.GetBytes(body.Length).CopyTo(full, 0);
            body.CopyTo(full, 4);

            await _sendLock.WaitAsync();
            try { await _tcp.SendAsync(full, SocketFlags.None); }
            finally { _sendLock.Release(); }
        }

        private async Task<byte[]?> ReadExactAsync(int n)
        {
            byte[] buf = new byte[n];
            int got = 0;
            while (got < n)
            {
                int r = await _tcp.ReceiveAsync(new ArraySegment<byte>(buf, got, n - got), SocketFlags.None);
                if (r == 0) return null;
                got += r;
            }
            return buf;
        }

        private async Task TcpReceiveLoopAsync()
        {
            try
            {
                while (_running)
                {
                    byte[]? head = await ReadExactAsync(4);
                    if (head == null) break;
                    int len = BitConverter.ToInt32(head, 0);
                    if (len <= 0 || len > 65535) break;
                    byte[]? body = await ReadExactAsync(len);
                    if (body == null) break;
                    await HandleTcpAsync(JObject.Parse(Encoding.UTF8.GetString(body)));
                }
            }
            catch (Exception ex) { Log(ConsoleColor.Red, $"TCP 끊김 : {ex.Message}"); }
            _running = false;
            Log(ConsoleColor.DarkGray, "연결 종료");
        }

        private static void ApplyStats(string? text)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] rows = text.Split('|');
            for (int i = 0; i < rows.Length && i < StepTicks.Length; i++)
            {
                string[] f = rows[i].Split(',');
                if (f.Length < 6) continue;
                if (!int.TryParse(f[1], out int step) || !int.TryParse(f[2], out int fire) || !int.TryParse(f[5], out int skill)) continue;
                if (step < 2 || fire < 1 || skill < 1) continue;
                StepTicks[i] = step;
                FireMs[i]    = fire * 33;
                SkillMs[i]   = skill * 33;
            }
        }

        private void TakeMyCharacter(string? board, int column)
        {
            if (string.IsNullOrEmpty(board)) return;
            foreach (string row in board.Split('|'))
            {
                string[] f = row.Split(',');
                if (f.Length > column && int.TryParse(f[0], out int id) && id == _playerId &&
                    int.TryParse(f[column], out int ch) && ch >= 0 && ch < CharNames.Length)
                    _character = ch;
            }
        }

        private async Task HandleTcpAsync(JObject p)
        {
            int type = p.Value<int>("Type");
            switch (type)
            {
                case 11:
                    _playerId = p.Value<int>("PlayerId");
                    _token    = p.Value<int>("UdpToken");
                    Log(ConsoleColor.Green, p.Value<string>("Message") ?? "");
                    ApplyStats(p.Value<string>("Stats"));
                    await SendUdpAsync($"HELLO|{_playerId}|{_token}");
                    await SendTcpAsync(new { Type = 4, Ready = 1 });
                    break;

                case 21:
                    if (_playerId == 0) Log(ConsoleColor.Yellow, p.Value<string>("Message") ?? "");
                    break;

                case 22:
                    TakeMyCharacter(p.Value<string>("Board"), 2);
                    string room = p.Value<string>("Room") ?? "";
                    if (room != _roomCode)
                    {
                        _roomCode = room;
                        Log(ConsoleColor.DarkCyan, $"방 {room} ({(p.Value<int>("Open") == 1 ? "공개" : "비공개")}) · {CharNames[_character]}");
                    }
                    if (_index == 0)
                    {
                        int cd = p.Value<int>("Countdown");
                        int auto = p.Value<int>("AutoStart");
                        string msg = p.Value<string>("Message") ?? "";
                        if (cd > 0) Log(ConsoleColor.Cyan, $"카운트다운 {cd} — 맵 {p.Value<string>("MapName")}");
                        else if (msg.Length > 0) Log(ConsoleColor.Yellow, msg);
                        else if (auto > 0 && auto % 5 == 0) Log(ConsoleColor.DarkCyan, $"대기실 — 자동 시작 {auto}초 전");
                    }
                    break;

                case 40:
                    TakeMyCharacter(p.Value<string>("Players"), 2);
                    _playing = true;
                    lock (_stateLock) _holes.Clear();
                    if (_index == 0)
                        Log(ConsoleColor.Cyan, $"── {p.Value<int>("RoundNo")}판 시작 · {p.Value<string>("MapName")} · {p.Value<int>("Seconds")}초 · 참가 {p.Value<string>("Players")}");
                    break;

                case 41:
                    _playing = false;
                    if (_index == 0)
                    {
                        Log(ConsoleColor.Cyan, $"── {p.Value<int>("RoundNo")}판 끝");
                        foreach (string row in (p.Value<string>("Board") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
                        {
                            string[] f = row.Split(',');
                            if (f.Length >= 8)
                                Log(ConsoleColor.White, $"   {f[0]}위 {f[2]}({CharNames[int.Parse(f[3])]}) {f[4]}킬 HP{f[5]} +{f[6]}점{(f[7] == "1" ? " 생존" : "")}");
                        }
                        Program.RoundsSeen++;
                        if (Program.RoundsToPlay > 0 && Program.RoundsSeen >= Program.RoundsToPlay)
                        {
                            await Task.Delay(1500);
                            Log(ConsoleColor.Cyan, $"{Program.RoundsSeen}판 끝 — 봇 종료");
                            Environment.Exit(0);
                        }
                    }
                    break;

                case 42:
                    Log(ConsoleColor.Green, $"랭킹 {p.Value<int>("MyRank")}위 / {p.Value<int>("Total")}명 · 누적 {p.Value<int>("MyPoints")}점 (+{p.Value<int>("Gained")}) · TOP {p.Value<string>("Top")}");
                    break;

                case 32:
                    if (p.Value<int>("VictimId") == _playerId)
                    {
                        string blocked = p.Value<string>("Blocked") ?? "";
                        Log(ConsoleColor.DarkYellow, blocked.Length > 0
                            ? $"{p.Value<string>("Attacker")} 의 공격을 {blocked}(으)로 막음"
                            : $"{p.Value<string>("Attacker")} 에게 맞음 -{p.Value<int>("Damage")} (HP {p.Value<int>("Hp")}) [{p.Value<string>("Cause")}]");
                    }
                    break;

                case 33:
                    if (_index == 0)
                        Log(ConsoleColor.Red, $"✖ {p.Value<string>("Victim")} 탈락 ← {p.Value<string>("Killer")} [{p.Value<string>("Cause")}] · 남은 {p.Value<int>("Alive")}명");
                    break;

                case 30:
                    if (p.Value<int>("PlayerId") == _playerId)
                        Log(ConsoleColor.Magenta, $"아이템 {new[] { "구급상자", "신발", "고추", "방패" }[Math.Clamp(p.Value<int>("ItemType"), 0, 3)]} 획득");
                    break;

                case 36:
                {
                    string kind = p.Value<string>("Kind") ?? "";
                    string cells = p.Value<string>("Cells") ?? "";
                    lock (_stateLock)
                    {
                        if (kind == "snapshot") _holes.Clear();
                        if (kind == "break" || kind == "snapshot")
                            foreach (string c in cells.Split(';', StringSplitOptions.RemoveEmptyEntries))
                            {
                                string[] xy = c.Split(':');
                                _holes.Add((int.Parse(xy[0]), int.Parse(xy[1])));
                            }
                    }
                    if (_index == 0 && kind == "zone")
                        Log(ConsoleColor.DarkMagenta, $"자기장 축소 → ({p.Value<int>("X1")},{p.Value<int>("Y1")})~({p.Value<int>("X2")},{p.Value<int>("Y2")})");
                    if (_index == 0 && kind == "break")
                        Log(ConsoleColor.DarkMagenta, $"땅 붕괴 {cells.Split(';').Length}칸");
                    break;
                }
            }
        }

        private async Task SendUdpAsync(string msg)
        {
            try { await _udp.SendToAsync(Encoding.UTF8.GetBytes(msg), SocketFlags.None, _server); } catch { }
        }

        private async Task HelloLoopAsync()
        {
            while (_running)
            {
                await Task.Delay(2000);
                if (_playerId != 0) await SendUdpAsync($"HELLO|{_playerId}|{_token}");
            }
        }

        private async Task UdpReceiveLoopAsync()
        {
            byte[] buf = new byte[8192];
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                try
                {
                    var r = await _udp.ReceiveFromAsync(new ArraySegment<byte>(buf), SocketFlags.None, from);
                    string msg = Encoding.UTF8.GetString(buf, 0, r.ReceivedBytes);
                    if (!msg.StartsWith("STATE|")) continue;

                    var map = new Dictionary<int, (int, int, int, int, int, bool, bool)>();
                    string[] parts = msg.Split('|');
                    if (parts.Length < 3 || !long.TryParse(parts[1], out long tick) || tick <= _lastStateTick) continue;
                    _lastStateTick = tick;
                    for (int i = 3; i < parts.Length; i++)
                    {
                        string[] f = parts[i].Split(',');
                        if (f.Length < 8) continue;
                        int flags = int.Parse(f[7]);
                        map[int.Parse(f[0])] = (int.Parse(f[2]), int.Parse(f[3]), int.Parse(f[4]), int.Parse(f[5]), int.Parse(f[6]), (flags & 1) != 0, (flags & 32) != 0);
                    }
                    lock (_stateLock) _players = map;
                }
                catch (SocketException) { }
                catch (Exception) { }
            }
        }

        private async Task BrainLoopAsync()
        {
            long lastMove = 0, lastFire = 0, lastSkill = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();

            while (_running)
            {
                await Task.Delay(40);
                if (_playerId == 0 || !_playing) continue;

                Dictionary<int, (int x, int y, int hp, int maxHp, int ch, bool alive, bool inMatch)> players;
                HashSet<(int, int)> holes;
                lock (_stateLock) { players = _players; holes = new HashSet<(int, int)>(_holes); }

                if (!players.TryGetValue(_playerId, out var me) || !me.alive || !me.inMatch) continue;

                var enemies = players.Where(kv => kv.Key != _playerId && kv.Value.alive && kv.Value.inMatch)
                                     .Select(kv => kv.Value).ToList();
                if (enemies.Count == 0) continue;

                var target = enemies.OrderBy(e => Math.Max(Math.Abs(e.x - me.x), Math.Abs(e.y - me.y))).First();
                int dx = Math.Sign(target.x - me.x), dy = Math.Sign(target.y - me.y);
                long now = clock.ElapsedMilliseconds;

                bool aligned = target.x == me.x || target.y == me.y || Math.Abs(target.x - me.x) == Math.Abs(target.y - me.y);
                int dist = Math.Max(Math.Abs(target.x - me.x), Math.Abs(target.y - me.y));
                if (!Program.Passive && aligned && dist <= 10 && now - lastFire >= FireMs[_character] + 20)
                {
                    lastFire = now;
                    await SendUdpAsync($"FIRE|{_playerId}|{++_seq}|{dx}|{dy}");
                }

                if (!Program.Passive && now - lastSkill > SkillMs[_character] + 100 && _rng.Next(100) < 25)
                {
                    bool use = _character switch
                    {
                        0 => dist <= 2,
                        1 => dist <= 2,
                        2 => aligned && dist <= 8,
                        _ => dist <= 5 && me.hp * 2 < me.maxHp,
                    };
                    if (use)
                    {
                        lastSkill = now;
                        int sdx = _character == 0 ? -dx : dx, sdy = _character == 0 ? -dy : dy;
                        if (sdx == 0 && sdy == 0) sdx = 1;
                        await SendUdpAsync($"SKILL|{_playerId}|{++_seq}|{sdx}|{sdy}");
                    }
                }

                bool diag = dx != 0 && dy != 0;
                int stepMs = (diag ? (StepTicks[_character] * 3 + 1) / 2 : StepTicks[_character]) * 33 + 10;
                if (now - lastMove >= stepMs)
                {
                    bool faster = StepTicks[_character] < StepTicks[Math.Clamp(target.ch, 0, 3)];
                    (int minD, int maxD) = _character switch
                    {
                        1 => (0, 2),
                        0 => faster ? (4, 7) : (2, 6),
                        2 => faster ? (3, 7) : (2, 6),
                        _ => (2, 5),
                    };

                    int ex = target.x - me.x, ey = target.y - me.y;
                    int mx, my;
                    if (Program.Passive || _rng.Next(100) < 15) { mx = _rng.Next(-1, 2); my = _rng.Next(-1, 2); }
                    else if (dist < minD)  { mx = -dx; my = -dy; }
                    else if (dist > maxD)  { mx = dx;  my = dy;  }
                    else if (!aligned)
                    {
                        if (Math.Abs(ex) < Math.Abs(ey)) { mx = Math.Sign(ex); my = 0; }
                        else                             { mx = 0; my = Math.Sign(ey); }
                    }
                    else { mx = 0; my = 0; }

                    if (mx != 0 || my != 0)
                    {
                        int nx = me.x + mx, ny = me.y + my;
                        bool blocked = nx < 0 || nx >= 20 || ny < 0 || ny >= 12 || holes.Contains((nx, ny));
                        bool edge = nx <= 0 || nx >= 19 || ny <= 0 || ny >= 11;
                        if (blocked || edge)
                        {
                            mx = me.x < 10 ? 1 : -1;
                            my = me.y < 6 ? 1 : -1;
                            if (_rng.Next(2) == 0) mx = 0; else my = 0;
                            if (holes.Contains((me.x + mx, me.y + my))) { mx = -mx; my = -my; }
                        }
                    }
                    if (mx == 0 && my == 0) { lastMove = now; continue; }

                    lastMove = now;
                    await SendUdpAsync($"MOVE|{_playerId}|{++_seq}|{mx}|{my}");
                }
            }
        }
    }
}
