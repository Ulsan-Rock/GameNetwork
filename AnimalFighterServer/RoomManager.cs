using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace AnimalFighterServer
{
    public static class Counters
    {
        public static long Input;
        public static long Reject;
        public static long Drop;
        public static long FireBlocked;
        public static long UdpSent;
        public static long UdpSkipped;
    }

    public enum RoomRequestKind
    {
        Login,
        Quick,
        Create,
        Join,
        Open,
        Select,
    }

    public readonly struct RoomRequest
    {
        public readonly ClientSession   Session;
        public readonly RoomRequestKind Kind;
        public readonly string          Code;
        public readonly int             Value;

        public RoomRequest(ClientSession session, RoomRequestKind kind, string code, int value)
        {
            Session = session;
            Kind    = kind;
            Code    = code;
            Value   = value;
        }
    }

    public class RoomManager
    {
        private const string CODE_CHARS = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        private const int    CODE_LEN   = 4;

        private readonly UdpServer _udp;
        private readonly SaveQueue _saveQueue;
        private readonly List<GameLoop> _rooms = new List<GameLoop>();
        private readonly ConcurrentQueue<RoomRequest> _requests = new ConcurrentQueue<RoomRequest>();
        private readonly Random _rng = new Random();

        private volatile GameLoop[] _snapshot = Array.Empty<GameLoop>();
        private volatile bool _forceStart;
        private volatile int  _nextMap = -1;
        private long _tick;

        public long       Tick  => _tick;
        public GameLoop[] Rooms => _snapshot;

        public RoomManager(UdpServer udp, SaveQueue saveQueue)
        {
            _udp       = udp;
            _saveQueue = saveQueue;
        }

        public void Request(ClientSession s, RoomRequestKind kind, string code = "", int value = 0)
            => _requests.Enqueue(new RoomRequest(s, kind, NormalizeCode(code), value));

        public void ForceStart() => _forceStart = true;

        public void SetNextMap(MapKind map) => _nextMap = (int)map;

        public static string NormalizeCode(string? raw)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in (raw ?? "").Trim().ToUpperInvariant())
                if (char.IsLetterOrDigit(c) && c < 128) sb.Append(c);
            string code = sb.ToString();
            return code.Length > 8 ? code.Substring(0, 8) : code;
        }

        public async Task RunAsync()
        {
            Console.WriteLine($"[게임] 틱 루프 시작 ({1000 / GameRules.TICK_MS}틱/초 · 맵 {GameRules.MAP_W}x{GameRules.MAP_H})");
            Console.WriteLine($"[게임] 한 판 {GameRules.RoundSeconds}초 · 최소 {GameRules.MinPlayers}명 · 방 하나에 최대 {GameRules.MAX_IN_MATCH}명");
            Console.WriteLine();

            var clock = Stopwatch.StartNew();
            long nextAt = 0;

            while (true)
            {
                nextAt += GameRules.TICK_MS;
                long wait = nextAt - clock.ElapsedMilliseconds;
                if (wait > 0)
                    await Task.Delay((int)wait);
                else if (wait < -500)
                    nextAt = clock.ElapsedMilliseconds;

                _tick++;

                try
                {
                    ApplyConsoleRequests();
                    ProcessRequests();
                    IntakeInputs();
                }
                catch (Exception ex)
                {
                    PrintError($"틱 {_tick} 요청 처리", ex);
                }

                foreach (GameLoop room in _rooms)
                {
                    try
                    {
                        room.RunTick(_tick);
                        await room.BroadcastAsync();
                    }
                    catch (Exception ex)
                    {
                        PrintError($"방 {room.Code} 틱 {_tick}", ex);
                    }
                }

                RemoveEmptyRooms();
            }
        }

        private static void PrintError(string where, Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[게임] {where} 처리 중 에러 : {ex}");
            Console.ResetColor();
        }

        private void ApplyConsoleRequests()
        {
            if (_forceStart)
            {
                _forceStart = false;
                foreach (GameLoop room in _rooms) room.ForceStart();
            }

            int map = _nextMap;
            if (map >= 0)
            {
                _nextMap = -1;
                foreach (GameLoop room in _rooms) room.SetNextMap((MapKind)map);
            }
        }

        private void ProcessRequests()
        {
            while (_requests.TryDequeue(out RoomRequest r))
            {
                ClientSession s = r.Session;
                if (!s.IsConnected || !s.LoggedIn) continue;

                switch (r.Kind)
                {
                    case RoomRequestKind.Login:
                    {
                        GameLoop? target = null;
                        if (r.Code.Length > 0)
                        {
                            target = FindByCode(r.Code);
                            if (target == null)     { Tell(s, $"방 코드 {r.Code} 를 찾을 수 없어서 빠른 매칭으로 들어갑니다."); }
                            else if (target.IsFull) { Tell(s, $"방 {r.Code}이(가) 가득 차서 빠른 매칭으로 들어갑니다."); target = null; }
                        }
                        MoveTo(s, target ?? FindOpenRoom(null) ?? CreateRoom(open: true));
                        break;
                    }

                    case RoomRequestKind.Quick:
                        if (!CanLeave(s)) break;
                        MoveTo(s, FindOpenRoom(s.Room) ?? CreateRoom(open: true));
                        break;

                    case RoomRequestKind.Create:
                        if (!CanLeave(s)) break;
                        MoveTo(s, CreateRoom(open: false));
                        break;

                    case RoomRequestKind.Join:
                    {
                        GameLoop? room = r.Code.Length > 0 ? FindByCode(r.Code) : null;
                        if (room == null)   { Tell(s, $"방 코드 '{r.Code}' 를 찾을 수 없습니다."); break; }
                        if (room == s.Room) { Tell(s, $"이미 방 {room.Code} 에 있습니다."); break; }
                        if (room.IsFull)    { Tell(s, $"방 {room.Code}이(가) 가득 찼습니다 (최대 {GameRules.MAX_IN_MATCH}명)."); break; }
                        if (!CanLeave(s)) break;
                        MoveTo(s, room);
                        break;
                    }

                    case RoomRequestKind.Open:
                        s.Room?.ToggleOpen(s);
                        break;

                    case RoomRequestKind.Select:
                        s.Room?.TrySelect(s, r.Value);
                        break;
                }
            }
        }

        private static bool CanLeave(ClientSession s)
        {
            if (s.Room == null || s.Room.CanLeave(s)) return true;
            Tell(s, "판이 끝나면 방을 옮길 수 있습니다.");
            return false;
        }

        private static void Tell(ClientSession s, string message)
            => _ = s.SendAsync(new NoticePacket { Type = PacketType.PLAYER_IN, Message = message });

        private void MoveTo(ClientSession s, GameLoop target)
        {
            GameLoop? old = s.Room;
            if (old == target) return;

            old?.RemoveMember(s);
            target.AddMember(s);
        }

        private GameLoop? FindByCode(string code)
        {
            foreach (GameLoop room in _rooms)
                if (room.Code == code) return room;
            return null;
        }

        private GameLoop? FindOpenRoom(GameLoop? except)
        {
            GameLoop? best = null;
            int bestScore = int.MaxValue;

            foreach (GameLoop room in _rooms)
            {
                if (room == except || !room.Open || room.IsFull) continue;

                int phaseRank = room.CurrentPhase switch
                {
                    Phase.Lobby     => 0,
                    Phase.Countdown => 1,
                    Phase.Result    => 2,
                    _               => 3,
                };
                int score = phaseRank * 10 + (GameRules.MAX_IN_MATCH - room.MemberCount);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = room;
                }
            }
            return best;
        }

        private GameLoop CreateRoom(bool open)
        {
            string code;
            do
            {
                var chars = new char[CODE_LEN];
                for (int i = 0; i < CODE_LEN; i++) chars[i] = CODE_CHARS[_rng.Next(CODE_CHARS.Length)];
                code = new string(chars);
            }
            while (FindByCode(code) != null);

            var room = new GameLoop(_udp, _saveQueue, code, open);
            _rooms.Add(room);
            _snapshot = _rooms.ToArray();

            Console.WriteLine($"[방 {code}] 만듦 — {(open ? "공개 (빠른 매칭)" : "비공개 (코드로만)")} · 방 {_rooms.Count}개");
            return room;
        }

        private void RemoveEmptyRooms()
        {
            bool changed = false;
            for (int i = _rooms.Count - 1; i >= 0; i--)
            {
                GameLoop room = _rooms[i];
                if (room.MemberCount > 0) continue;
                if (room.CurrentPhase != Phase.Lobby && room.CurrentPhase != Phase.Countdown) continue;

                _rooms.RemoveAt(i);
                changed = true;
                Console.WriteLine($"[방 {room.Code}] 닫음 — 남은 방 {_rooms.Count}개");
            }
            if (changed) _snapshot = _rooms.ToArray();
        }

        private void IntakeInputs()
        {
            while (_udp.Inputs.TryDequeue(out InputCommand cmd))
            {
                Counters.Input++;

                ClientSession? s = GameServer.Instance.FindSession(cmd.PlayerId);
                if (s == null || (!s.LoggedIn && cmd.Kind != InputKind.Hello))
                {
                    Counters.Reject++;
                    continue;
                }

                if (cmd.Kind == InputKind.Hello)
                {
                    if (cmd.Seq != s.UdpToken)
                    {
                        Counters.Reject++;
                        Cheat.Report(s, "토큰", $"토큰이 틀린 HELLO ({cmd.From}) — 이 사람 주소를 가로채려는 시도");
                        continue;
                    }
                    if (!Equals(s.UdpEndPoint, cmd.From))
                    {
                        bool first = s.UdpEndPoint == null;
                        s.UdpEndPoint = cmd.From;
                        s.LastSeq = 0;
                        Console.WriteLine($"[UDP] {s.Nickname} 주소 {(first ? "등록" : "변경")} : {cmd.From}");
                        s.Room?.MarkLobbyDirty();
                    }
                    continue;
                }

                if (s.UdpEndPoint == null || !Equals(s.UdpEndPoint, cmd.From))
                {
                    Counters.Reject++;
                    Cheat.Report(s, "주소", $"다른 주소 {cmd.From} 에서 이 사람 번호로 {cmd.Kind} — 다른 사람 행세 시도");
                    continue;
                }

                if (cmd.Seq <= s.LastSeq)
                {
                    Counters.Reject++;
                    continue;
                }
                s.LastSeq = cmd.Seq;

                if (Math.Abs(cmd.Dx) > 1 || Math.Abs(cmd.Dy) > 1)
                {
                    Counters.Reject++;
                    Cheat.Report(s, "거리", $"{cmd.Kind} 방향 값이 ({cmd.Dx},{cmd.Dy}) — 순간이동 시도");
                    continue;
                }

                GameLoop? room = s.Room;
                if (room == null) continue;

                switch (cmd.Kind)
                {
                    case InputKind.Move:
                        if (cmd.Dx == 0 && cmd.Dy == 0) break;
                        room.EnqueueMove(s, cmd);
                        break;

                    case InputKind.Fire:
                        room.TakeFire(s, cmd);
                        break;

                    case InputKind.Skill:
                        room.TakeSkill(s, cmd);
                        break;
                }
            }
        }
    }
}
