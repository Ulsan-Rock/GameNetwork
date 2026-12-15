using System;
using System.Linq;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace AnimalFighterServer
{
    public class GameServer
    {
        public static GameServer Instance { get; private set; } = null!;

        private const int PORT = 7777;

        private Socket? _listenSocket;
        private int _nextPlayerId = 0;

        private RoomManager? _rooms;
        private readonly System.Diagnostics.Stopwatch _uptime = new();

        private readonly SaveQueue _saveQueue = new SaveQueue();

        public RoomManager Rooms => _rooms!;

        private readonly ConcurrentDictionary<int, ClientSession> _sessions = new();

        public GameServer()
        {
            Instance = this;
        }

        public async Task StartAsync()
        {
            PrintBanner();
            _uptime.Start();

            Db.LoadSettings();

            Task<bool> mysqlTask = Db.CheckAsync();
            Task<bool> redisTask = RedisCache.ConnectAsync();
            Task<bool> mongoTask = MongoStore.ConnectAsync();
            await Task.WhenAll(mysqlTask, redisTask, mongoTask);

            _ = _saveQueue.RunAsync();

            await CharacterRepository.LoadAsync();

            if (redisTask.Result && Db.IsAvailable)
            {
                try
                {
                    int n = await RankingCache.RebuildAsync();
                    Console.WriteLine($"[랭킹] MySQL 기준으로 Redis 랭킹을 맞췄습니다 ({n}명)");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[랭킹] Redis 랭킹을 맞추지 못했습니다 : {ex.Message}");
                }
            }

            RedisCache.Reconnected += () => _ = RankingCache.EnsureFilledAsync("재연결");

            if (mongoTask.Result)
            {
                try { Console.WriteLine($"[Mongo] 판 로그 {await MatchLogRepository.CountAsync()}개"); }
                catch (Exception ex) { Console.WriteLine($"[Mongo] 판 로그 수를 읽지 못했습니다 : {ex.GetType().Name}"); }
            }

            _listenSocket = new Socket(
                AddressFamily.InterNetwork,
                SocketType.Stream,
                ProtocolType.Tcp);

            IPEndPoint endPoint = new IPEndPoint(IPAddress.Any, PORT);
            _listenSocket.Bind(endPoint);

            _listenSocket.Listen(100);

            Console.WriteLine($"[TCP] 포트 {PORT}번에서 접속을 기다립니다...");

            var udpServer = new UdpServer();
            _ = udpServer.StartAsync();

            _rooms = new RoomManager(udpServer, _saveQueue);
            _ = _rooms.RunAsync();

            _ = StatsLoopAsync();
            _ = ConsoleCommandLoopAsync();

            while (true)
            {
                Socket clientSocket;
                try
                {
                    clientSocket = await _listenSocket.AcceptAsync();
                }
                catch (SocketException ex)
                {
                    Console.WriteLine($"[TCP] 접속을 받지 못했습니다 : {ex.SocketErrorCode}");
                    continue;
                }

                clientSocket.NoDelay = true;
                EnableKeepAlive(clientSocket);

                int playerId = Interlocked.Increment(ref _nextPlayerId);

                ClientSession session = new ClientSession(clientSocket, playerId);
                _sessions.TryAdd(playerId, session);

                Console.WriteLine($"[현재 접속자] {_sessions.Count}명");

                _ = session.RunAsync();
            }
        }

        private static void EnableKeepAlive(Socket socket)
        {
            try
            {
                socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
                socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 10);
                socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 2);
                socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 3);
            }
            catch (Exception)
            {
            }
        }

        private static string RoomText(GameLoop r) => r.CurrentPhase switch
        {
            Phase.Lobby     => $"{r.Code} 대기 {r.MemberCount}명",
            Phase.Countdown => $"{r.Code} 카운트다운 {r.RemainSeconds}s",
            Phase.Playing   => $"{r.Code} {r.RoundNo}판 {GameRules.MapNames[(int)r.CurrentMap]} {r.RemainSeconds,2}s 생존 {r.AliveCount}",
            _               => $"{r.Code} 결과",
        };

        private async Task StatsLoopAsync()
        {
            while (true)
            {
                await Task.Delay(3000);
                if (_rooms == null) continue;

                GameLoop[] rooms = _rooms.Rooms;
                if (_sessions.IsEmpty && rooms.Length == 0) continue;

                int bullets = 0, items = 0;
                foreach (GameLoop r in rooms) { bullets += r.BulletCount; items += r.ItemCount; }
                string roomText = rooms.Length == 0 ? "방 없음" : $"방 {rooms.Length}개 [{string.Join(" · ", rooms.Select(RoomText))}]";

                Console.WriteLine(
                    (GameLoop.DefenseOff ? "[방어OFF] " : "") +
                    $"[통계] t={_uptime.Elapsed.TotalSeconds,5:F0}s | " +
                    $"접속 {_sessions.Count,2} | {roomText} | " +
                    $"입력 {Counters.Input,6} 거부 {Counters.Reject,4} 폐기 {Counters.Drop,4} 연사차단 {Counters.FireBlocked,4} | " +
                    $"총알 {bullets,2} 아이템 {items} | " +
                    $"UDP 보냄 {Counters.UdpSent,7} 아낌 {Counters.UdpSkipped,7} | " +
                    $"저장 {_saveQueue.Saved} 실패 {_saveQueue.Failed} 대기 {_saveQueue.Pending}");
            }
        }

        private async Task ConsoleCommandLoopAsync()
        {
            await Task.Yield();

            while (true)
            {
                string? line = await Task.Run(() => Console.ReadLine());
                if (line == null) return;

                string trimmed = line.Trim();
                if (trimmed.StartsWith("log "))
                {
                    await PrintRecentLogsAsync(trimmed.Substring(4).Trim());
                    continue;
                }
                if (trimmed.StartsWith("replay "))
                {
                    if (long.TryParse(trimmed.Substring(7).Trim(), out long id)) await PrintReplayAsync(id);
                    else Console.WriteLine("  사용법 : replay 판번호   (예 : replay 7)");
                    continue;
                }
                if (trimmed.StartsWith("map "))
                {
                    if (int.TryParse(trimmed.Substring(4).Trim(), out int m) && m >= 1 && m <= 3)
                    {
                        _rooms!.SetNextMap((MapKind)(m - 1));
                        Console.WriteLine($"  모든 방의 다음 판 맵 : {GameRules.MapNames[m - 1]}");
                    }
                    else Console.WriteLine("  사용법 : map 1 (자기장) · map 2 (총알 난사) · map 3 (땅 붕괴)");
                    continue;
                }

                switch (trimmed.ToLower())
                {
                    case "rank":    await PrintRankingAsync();       break;
                    case "rankdb":  await PrintRankingFromDbAsync(); break;
                    case "rebuild": await RebuildRankingAsync();     break;

                    case "who":
                        foreach (var s in GetSessions())
                            Console.WriteLine($"  접속번호 {s.PlayerId,3} · DB id {s.DbPlayerId,4} · 방 {s.Room?.Code ?? "-"} · {s.Nickname} · " +
                                              $"{GameRules.Character(s.SelectedCharacter).Name} · {(s.Ready ? "준비" : "대기")}" +
                                              (s.InMatch ? $" · HP {s.Hp}/{s.MaxHp} · {s.Kills}킬{(s.Alive ? "" : " · 탈락")}" : "") +
                                              (s.UdpEndPoint == null ? " · UDP 미등록" : ""));
                        break;

                    case "rooms":
                        foreach (GameLoop r in _rooms!.Rooms)
                            Console.WriteLine($"  방 {r.Code} · {(r.Open ? "공개" : "비공개")} · {r.MemberCount}/{GameRules.MAX_IN_MATCH}명 · {RoomText(r)} · " +
                                              string.Join(", ", r.Members.Select(m => (m.PlayerId == r.HostId ? "★" : "") + m.Nickname)));
                        if (_rooms.Rooms.Length == 0) Console.WriteLine("  열린 방이 없습니다.");
                        break;

                    case "start":
                        _rooms!.ForceStart();
                        Console.WriteLine("  준비를 기다리지 않고 시작합니다.");
                        break;

                    case "cheat":
                        Console.WriteLine($"  막은 치팅 시도 : {Cheat.Summary()}");
                        break;

                    case "":
                        break;

                    default:
                        Console.WriteLine("  명령 : rank · rankdb · rebuild · who · rooms · start · cheat · map 1~3");
                        Console.WriteLine("         log 닉네임 (최근 판 · MongoDB) · replay 판번호 (판 다시 보기 · MongoDB)");
                        break;
                }
            }
        }

        private static async Task PrintRecentLogsAsync(string nickname)
        {
            if (!MongoStore.IsAvailable) { Console.WriteLine("  MongoDB 가 연결되어 있지 않습니다."); return; }
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var logs = await MatchLogRepository.RecentByNicknameAsync(nickname, 5);
                Console.WriteLine($"  ── {nickname} 의 최근 판 {logs.Count}개 (MongoDB · {sw.Elapsed.TotalMilliseconds:0.0}ms) ──");
                foreach (var log in logs)
                {
                    var me = log.Players.Find(p => p.Nickname == nickname);
                    if (me == null) continue;
                    Console.WriteLine($"  판번호 {log.MatchId,4} · {log.EndedAt.ToLocalTime():MM-dd HH:mm} · {log.MapName} · {me.Ranking}위/{log.Players.Count}명 · " +
                                      $"{me.Kills}킬 · 피해 {me.Damage} · +{me.Points}점 · 사건 {log.Events.Count}개");
                }
                if (logs.Count == 0) Console.WriteLine("  판 기록이 없습니다.");
            }
            catch (Exception ex) { Console.WriteLine($"  읽지 못했습니다 : {ex.GetType().Name}"); }
        }

        private static async Task PrintReplayAsync(long matchId)
        {
            if (!MongoStore.IsAvailable) { Console.WriteLine("  MongoDB 가 연결되어 있지 않습니다."); return; }
            try
            {
                MatchLog? log = await MatchLogRepository.FindByMatchIdAsync(matchId);
                if (log == null) { Console.WriteLine($"  판번호 {matchId} 의 로그가 없습니다."); return; }

                Console.WriteLine($"  ── 판번호 {log.MatchId} ({log.RoundNo}판 · {log.MapName}) · {log.StartedAt.ToLocalTime():HH:mm:ss} ~ {log.EndedAt.ToLocalTime():HH:mm:ss} ──");
                foreach (var e in log.Events)
                {
                    string what = e.Type switch
                    {
                        "hit"      => $"{e.Who} → {e.Target}  -{e.Damage} (HP {e.Hp}) [{e.Cause}]",
                        "block"    => $"{e.Who} → {e.Target}  막힘 ({e.Cause})",
                        "kill"     => $"✖ {e.Target} 탈락 ← {(string.IsNullOrEmpty(e.Who) ? e.Cause : e.Who)}",
                        "pickup"   => $"{e.Who} 이(가) {e.Item} 획득 ({e.X},{e.Y})" + (e.Hp != null ? $" HP {e.Hp}" : ""),
                        "skill"    => $"{e.Who} 스킬 {e.Item} ({e.X},{e.Y})",
                        "zone"     => $"자기장 축소 → 안전 구역 {e.Item} ({e.X},{e.Y} 부터)",
                        "collapse" => $"땅 {e.Count}칸 붕괴",
                        "end"      => $"■ 판 끝 ({e.Cause}) — 1위 {e.Who}",
                        _          => $"{e.Type} {e.Who}",
                    };
                    Console.WriteLine($"  {e.T,5:0.0}s  {what}");
                }
                Console.WriteLine("  결과 : " + string.Join(" · ", log.Players.ConvertAll(p => $"{p.Ranking}위 {p.Nickname}({p.Character}) {p.Kills}킬 +{p.Points}점")));
            }
            catch (Exception ex) { Console.WriteLine($"  읽지 못했습니다 : {ex.GetType().Name}"); }
        }

        private static async Task PrintRankingAsync()
        {
            if (!RedisCache.IsAvailable)
            {
                Console.WriteLine("  Redis 가 연결되어 있지 않아 MySQL 에서 읽습니다.");
                await PrintRankingFromDbAsync();
                return;
            }

            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var top = await RankingCache.TopAsync(10);
                long total = await RankingCache.CountAsync();
                sw.Stop();

                Console.WriteLine($"  ── 랭킹 TOP 10 (Redis · {total}명 중 · {sw.Elapsed.TotalMilliseconds:0.0}ms) ──");
                foreach (var e in top)
                    Console.WriteLine($"  {e.Rank,2}위  {e.Nickname,-10} {e.Score,5}점");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  Redis 에서 읽지 못했습니다 : {ex.Message}");
            }
        }

        private static async Task RebuildRankingAsync()
        {
            if (!RedisCache.IsAvailable || !Db.IsAvailable)
            {
                Console.WriteLine("  Redis 와 MySQL 이 둘 다 연결되어 있어야 합니다.");
                return;
            }
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                int n = await RankingCache.RebuildAsync();
                Console.WriteLine($"  [랭킹] MySQL 에서 {n}명을 다시 채웠습니다 ({sw.ElapsedMilliseconds}ms)");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  다시 채우지 못했습니다 : {ex.Message}");
            }
        }

        private static async Task PrintRankingFromDbAsync()
        {
            if (!Db.IsAvailable)
            {
                Console.WriteLine("  DB 없이 실행 중이라 랭킹이 없습니다.");
                return;
            }

            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var top = await RankingRepository.TopAsync(10);
                sw.Stop();

                Console.WriteLine($"  ── 랭킹 TOP 10 (MySQL · {sw.Elapsed.TotalMilliseconds:0.0}ms) ──");
                for (int i = 0; i < top.Count; i++)
                    Console.WriteLine($"  {i + 1,2}위  {top[i].Nickname,-10} {top[i].TotalPoints,5}점  ({top[i].GamesPlayed}판 {top[i].Wins}승 {top[i].TotalKills}킬)");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  랭킹을 읽지 못했습니다 : {ex.Message}");
            }
        }

        public void RemoveSession(int playerId)
        {
            _sessions.TryRemove(playerId, out _);
            Console.WriteLine($"[현재 접속자] {_sessions.Count}명");
        }

        public ClientSession? FindSession(int playerId)
        {
            _sessions.TryGetValue(playerId, out ClientSession? session);
            return session;
        }

        private readonly ConcurrentDictionary<int, int> _accounts = new();

        public bool TryClaimAccount(int dbPlayerId, int playerId)
            => _accounts.TryAdd(dbPlayerId, playerId);

        public void ReleaseAccount(int dbPlayerId, int playerId)
            => _accounts.TryRemove(new System.Collections.Generic.KeyValuePair<int, int>(dbPlayerId, playerId));

        public ClientSession? FindSessionByDbId(int dbPlayerId)
            => _accounts.TryGetValue(dbPlayerId, out int playerId) ? FindSession(playerId) : null;

        public System.Collections.Generic.List<ClientSession> GetSessions()
        {
            return new System.Collections.Generic.List<ClientSession>(_sessions.Values);
        }

        private void PrintBanner()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("╔══════════════════════════════════════╗");
            Console.WriteLine("║   🐾 애니멀 파이터 게임 서버          ║");
            Console.WriteLine("║   탑뷰 2D 배틀로얄 · 2~4인 · 60초     ║");
            Console.WriteLine("╠══════════════════════════════════════╣");
            Console.WriteLine("║  TCP 7777 (로그인·채팅·판정 결과)     ║");
            Console.WriteLine("║  UDP 7778 (이동·발사 입력 · 상태)     ║");
            Console.WriteLine("╚══════════════════════════════════════╝");
            Console.ResetColor();

            if (GameLoop.DefenseOff)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine();
                Console.WriteLine("  ★★  방어 OFF 모드로 실행 중입니다 (--nodefense)  ★★");
                Console.WriteLine("      입력 버퍼 상한 · 걸음 쿨타임 · 발사 쿨타임이 꺼져 있습니다.");
                Console.WriteLine("      CheatClient 의 속도핵 · 연사가 뚫립니다. 시연용입니다.");
                Console.ResetColor();
            }

            if (PlayerRepository.UnsafeSql)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine();
                Console.WriteLine("  ★★  SQL 을 문자열로 붙이는 모드입니다 (--unsafesql)  ★★");
                Console.WriteLine("      CheatClient 의 SQL 인젝션이 뚫립니다. 시연용입니다.");
                Console.ResetColor();
            }

            if (GameLoop.SlowDbDemo)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine();
                Console.WriteLine("  ★★  판 저장을 틱 안에서 기다리는 모드입니다 (--slowdb)  ★★");
                Console.WriteLine("      판이 끝날 때마다 게임 전체가 멈춥니다. 시연용입니다.");
                Console.ResetColor();
            }

            Console.WriteLine();
        }

        public static async Task Main(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];

                if (a == "--nodefense" || a == "-n")
                    GameLoop.DefenseOff = true;
                else if (a == "--unsafesql")
                    PlayerRepository.UnsafeSql = true;
                else if (a == "--slowdb")
                    GameLoop.SlowDbDemo = true;
                else if (a == "--round" && i + 1 < args.Length && int.TryParse(args[i + 1], out int sec) && sec >= 10)
                {
                    GameRules.RoundSeconds = sec;
                    i++;
                }
                else if (a == "--min" && i + 1 < args.Length && int.TryParse(args[i + 1], out int min) && min >= 1 && min <= 4)
                {
                    GameRules.MinPlayers = min;
                    i++;
                }
            }

            GameServer server = new GameServer();

            try
            {
                await server.StartAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[서버 에러] {ex.Message}");
                if (!Console.IsInputRedirected)
                {
                    Console.WriteLine("아무 키나 누르면 종료합니다.");
                    Console.ReadKey();
                }
            }
        }
    }
}
