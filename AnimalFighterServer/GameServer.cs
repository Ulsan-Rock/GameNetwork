using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace AnimalFighterServer
{
    /// <summary>
    /// 애니멀 파이터 게임 서버
    ///
    ///   TCP 7777  로그인 · 채팅 · 대기실 · 판정 결과   (3주차 길이 머리말 패킷, 4주차 async 다중 접속)
    ///   UDP 7778  이동 · 발사 · 스킬 입력, 30fps 상태  (5주차 UDP, 6주차 서버 권위)
    ///   MySQL     계정 · 캐릭터 스탯 · 판 결과          (7 · 8주차)
    ///   Redis     실시간 랭킹                           (9주차)
    ///   MongoDB   판 로그                               (10주차)
    ///
    /// 배틀아레나(3~10주차 실습)를 바탕으로 만들었습니다.
    /// </summary>
    public class GameServer
    {
        public static GameServer Instance { get; private set; } = null!;

        private const int PORT = 7777;

        private Socket? _listenSocket;
        private int _nextPlayerId = 0;

        private GameLoop? _gameLoop;
        private readonly System.Diagnostics.Stopwatch _uptime = new();

        // ── 8주차 추가 ──
        private readonly SaveQueue _saveQueue = new SaveQueue();

        /// <summary>게임 루프 (ClientSession 이 판 정보를 물어볼 때 씀)</summary>
        public GameLoop Loop => _gameLoop!;

        // 접속 중인 클라이언트 목록
        // ConcurrentDictionary : 여러 쓰레드가 동시에 접근해도 안전한 사전
        private readonly ConcurrentDictionary<int, ClientSession> _sessions = new();

        public GameServer()
        {
            Instance = this;
        }

        // ═══════════════════════════════════════
        // 서버 시작
        // ═══════════════════════════════════════
        public async Task StartAsync()
        {
            PrintBanner();
            _uptime.Start();

            // ── 8주차 : DB 확인 → 저장 작업자 시작 ──
            //   DB 가 없어도 서버는 뜹니다. 게임은 되고 저장만 안 됩니다.
            await Db.CheckAsync();
            _ = _saveQueue.RunAsync();

            // ── [애니멀 파이터] 캐릭터 스탯은 MySQL characters 가 원본 ──
            await CharacterRepository.LoadAsync();

            // ── 9주차 : Redis 연결 → 랭킹이 비어 있으면 MySQL 에서 채우기 ──
            //   Redis 가 없어도 서버는 뜹니다. 랭킹만 MySQL 에서 읽습니다.
            try
            {
                // ★ 서버를 켤 때마다 MySQL(원본) 기준으로 Redis 랭킹을 다시 맞춥니다.
                //   schema.sql 을 다시 실행해서 MySQL 이 초기화됐는데 Redis 에 옛 랭킹이 남아 있는 일을 막습니다.
                if (await RedisCache.ConnectAsync() && Db.IsAvailable)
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
            }
            catch (NotImplementedException ex)
            {
                Console.WriteLine($"[Redis] {ex.Message} 이 아직 비어 있습니다. Redis 없이 시작합니다.");
            }

            //   Redis 를 재시작하면 데이터가 비어 있을 수 있습니다 → 다시 붙는 순간 확인
            RedisCache.Reconnected += () => _ = RankingCache.EnsureFilledAsync("재연결");

            // ── 10주차 : MongoDB 연결 (판 로그) ──
            //   MongoDB 가 없어도 서버는 뜹니다. 판 로그만 남지 않습니다.
            try
            {
                if (await MongoStore.ConnectAsync())
                    Console.WriteLine($"[Mongo] 판 로그 {await MatchLogRepository.CountAsync()}개");
            }
            catch (NotImplementedException ex)
            {
                Console.WriteLine($"[Mongo] {ex.Message} 이 아직 비어 있습니다. MongoDB 없이 시작합니다.");
            }

            // ── 1단계 : 소켓 만들기 ──
            _listenSocket = new Socket(
                AddressFamily.InterNetwork,  // IPv4
                SocketType.Stream,           // TCP는 Stream
                ProtocolType.Tcp);

            // ── 2단계 : 주소에 묶기 (Bind) ──
            // 0.0.0.0 = 이 컴퓨터의 모든 네트워크로 들어오는 연결을 받겠다
            IPEndPoint endPoint = new IPEndPoint(IPAddress.Any, PORT);
            _listenSocket.Bind(endPoint);

            // ── 3단계 : 대기 시작 (Listen) ──
            // 100 = 동시에 대기시킬 수 있는 접속 요청 수
            _listenSocket.Listen(100);

            Console.WriteLine($"[TCP] 포트 {PORT}번에서 접속을 기다립니다...");

            // ── 5주차 추가 : UDP 서버도 같이 켭니다 ──
            //
            //   TCP 포트 7777 — 로그인, 채팅 (반드시 도착해야 함)
            //   UDP 포트 7778 — 위치        (최신 값만 중요)
            //
            //   await를 붙이지 않습니다.
            //   붙이면 UDP 루프에서 안 빠져나와서
            //   아래 Accept로 못 갑니다.
            // ── 6주차 : UDP 입출력과 게임 루프를 따로 띄웁니다 ──
            //
            //   UdpServer  받아서 큐에 넣기만
            //   GameLoop   큐를 꺼내 판정하고 뿌리기
            //
            //   받는 쪽과 판정하는 쪽을 떼어놓는 것이
            //   오늘 배우는 구조입니다.
            var udpServer = new UdpServer();
            _ = udpServer.StartAsync();

            _gameLoop = new GameLoop(udpServer, _saveQueue);
            _ = _gameLoop.RunAsync();

            _ = StatsLoopAsync();
            _ = ConsoleCommandLoopAsync();

            // ── 4단계 : 접속 받기 (Accept) 무한 반복 ──
            while (true)
            {
                // 클라이언트가 접속할 때까지 여기서 대기
                Socket clientSocket = await _listenSocket.AcceptAsync();

                // 플레이어 ID 발급
                int playerId = Interlocked.Increment(ref _nextPlayerId);

                // 세션 만들고 목록에 추가
                ClientSession session = new ClientSession(clientSocket, playerId);
                _sessions.TryAdd(playerId, session);

                Console.WriteLine($"[현재 접속자] {_sessions.Count}명");

                // 이 클라이언트 전용 처리를 시작 (기다리지 않고 바로 다음 접속 받으러 감)
                _ = session.RunAsync();
            }
        }

        // ═══════════════════════════════════════
        // 상태 출력 — 2초마다
        //
        //   거부   검증에 걸린 입력 (위조 · 과도한 거리 · 지난 번호)
        //   폐기   줄이 꽉 차서 버린 입력          ← 오늘의 새 지표
        //
        //   정상 클라이언트만 붙어 있으면 폐기는 0에 가깝습니다.
        //   속도핵(예제 G 6번)을 돌리면 폐기 숫자가 수십씩 오릅니다.
        //   "보내긴 보냈지만 서버가 안 써줬다" 는 뜻입니다.
        // ═══════════════════════════════════════
        private async Task StatsLoopAsync()
        {
            while (true)
            {
                await Task.Delay(3000);
                if (_gameLoop == null) continue;

                // 대기실에서 아무도 없을 때는 조용히
                if (_sessions.IsEmpty && _gameLoop.CurrentPhase == Phase.Lobby) continue;

                string phase = _gameLoop.CurrentPhase switch
                {
                    Phase.Lobby     => "대기실",
                    Phase.Countdown => $"카운트다운 {_gameLoop.RemainSeconds}s",
                    Phase.Playing   => $"{_gameLoop.RoundNo}판 {GameRules.MapNames[(int)_gameLoop.CurrentMap]} {_gameLoop.RemainSeconds,2}s 생존 {_gameLoop.AliveCount}",
                    _               => "결과",
                };

                Console.WriteLine(
                    (GameLoop.DefenseOff ? "[방어OFF] " : "") +
                    $"[통계] t={_uptime.Elapsed.TotalSeconds,5:F0}s | " +
                    $"접속 {_sessions.Count,2} | {phase} | " +
                    $"입력 {_gameLoop.InputCount,6} 거부 {_gameLoop.RejectCount,4} 폐기 {_gameLoop.DropCount,4} 연사차단 {_gameLoop.FireBlocked,4} | " +
                    $"총알 {_gameLoop.BulletCount,2} 아이템 {_gameLoop.ItemCount} | " +
                    $"UDP 보냄 {_gameLoop.UdpSent,7} 아낌 {_gameLoop.UdpSkipped,7} | " +
                    $"저장 {_saveQueue.Saved} 실패 {_saveQueue.Failed} 대기 {_saveQueue.Pending}");
            }
        }

        // ═══════════════════════════════════════
        // 서버 콘솔 명령
        //
        //   rank            랭킹 TOP 10 — Redis (9주차). Redis 가 없으면 MySQL
        //   rankdb          랭킹 TOP 10 — MySQL (8주차, 비교용)
        //   rebuild         Redis 랭킹을 MySQL 로 다시 채우기
        //   who             지금 접속자
        //   log 닉네임      최근 판 5개 — MongoDB (10주차)
        //   replay 판번호   그 판에 일어난 일 — MongoDB (10주차)
        //   map 1~3         다음 판 맵 (1 자기장 · 2 총알 난사 · 3 땅 붕괴)   [시연용]
        //   start           준비 안 기다리고 바로 시작 (1명이어도)             [시연용]
        //   cheat           지금까지 막은 치팅 시도
        // ═══════════════════════════════════════
        private async Task ConsoleCommandLoopAsync()
        {
            await Task.Yield();

            while (true)
            {
                string? line = await Task.Run(() => Console.ReadLine());
                if (line == null) return;            // 입력이 없는 환경(서비스 등)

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
                        _gameLoop!.SetNextMap((MapKind)(m - 1));
                        Console.WriteLine($"  다음 판 맵 : {GameRules.MapNames[m - 1]}");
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
                            Console.WriteLine($"  접속번호 {s.PlayerId,3} · DB id {s.DbPlayerId,4} · {s.Nickname} · " +
                                              $"{GameRules.Character(s.SelectedCharacter).Name} · {(s.Ready ? "준비" : "대기")}" +
                                              (s.InMatch ? $" · HP {s.Hp}/{s.MaxHp} · {s.Kills}킬{(s.Alive ? "" : " · 탈락")}" : "") +
                                              (s.UdpEndPoint == null ? " · UDP 미등록" : ""));
                        break;

                    case "start":
                        _gameLoop!.ForceStart();
                        Console.WriteLine("  준비를 기다리지 않고 시작합니다.");
                        break;

                    case "cheat":
                        Console.WriteLine($"  막은 치팅 시도 : {Cheat.Summary()}");
                        break;

                    case "":
                        break;

                    default:
                        Console.WriteLine("  명령 : rank · rankdb · rebuild · who · start · cheat · map 1~3");
                        Console.WriteLine("         log 닉네임 (최근 판 · MongoDB) · replay 판번호 (판 다시 보기 · MongoDB)");
                        break;
                }
            }
        }

        // ── 10주차 : 판 로그 (MongoDB) ──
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
            catch (NotImplementedException ex) { Console.WriteLine($"  {ex.Message} 이 비어 있습니다."); }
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
            catch (NotImplementedException ex) { Console.WriteLine($"  {ex.Message} 가 비어 있습니다."); }
            catch (Exception ex) { Console.WriteLine($"  읽지 못했습니다 : {ex.GetType().Name}"); }
        }

        // ── 9주차 : rank 는 Redis 에서 ──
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

                Console.WriteLine($"  ── 랭킹 TOP 10 (Redis · {total}명 중 · {sw.Elapsed.TotalMilliseconds:0.0}ms · 오늘 {await StatsCache.TodayAsync()}판) ──");
                foreach (var e in top)
                    Console.WriteLine($"  {e.Rank,2}위  {e.Nickname,-10} {e.Score,5}점");
            }
            catch (NotImplementedException ex)
            {
                Console.WriteLine($"  {ex.Message} 가 비어 있습니다. MySQL 에서 읽습니다.");
                await PrintRankingFromDbAsync();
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

        // ── 8주차 그대로 : MySQL 에서 ──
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

        // ═══════════════════════════════════════
        // 세션 관리
        // ═══════════════════════════════════════
        public void RemoveSession(int playerId)
        {
            _sessions.TryRemove(playerId, out _);
            Console.WriteLine($"[현재 접속자] {_sessions.Count}명");
        }

        // ═══════════════════════════════════════
        // [5주차 추가] UDP 서버가 쓰는 조회 함수
        // ═══════════════════════════════════════

        /// <summary>플레이어 ID로 세션 찾기</summary>
        public ClientSession? FindSession(int playerId)
        {
            _sessions.TryGetValue(playerId, out ClientSession? session);
            return session;
        }

        // ═══════════════════════════════════════
        // [8주차] 계정 중복 접속 막기
        //
        //   DB id → 접속 번호
        //   TryAdd 는 "없으면 넣기" 를 한 번에 합니다.
        //   두 명이 동시에 같은 계정으로 들어와도 한 명만 성공합니다.
        // ═══════════════════════════════════════
        private readonly ConcurrentDictionary<int, int> _accounts = new();

        public bool TryClaimAccount(int dbPlayerId, int playerId)
            => _accounts.TryAdd(dbPlayerId, playerId);

        public void ReleaseAccount(int dbPlayerId, int playerId)
            => _accounts.TryRemove(new System.Collections.Generic.KeyValuePair<int, int>(dbPlayerId, playerId));

        /// <summary>[9주차] DB id 로 접속 중인 세션 찾기 (없으면 null)</summary>
        public ClientSession? FindSessionByDbId(int dbPlayerId)
            => _accounts.TryGetValue(dbPlayerId, out int playerId) ? FindSession(playerId) : null;

        /// <summary>현재 접속 중인 세션 전체</summary>
        public System.Collections.Generic.List<ClientSession> GetSessions()
        {
            return new System.Collections.Generic.List<ClientSession>(_sessions.Values);
        }

        // ═══════════════════════════════════════
        // 브로드캐스트 — 모든 접속자에게 전송
        // ═══════════════════════════════════════
        public void Broadcast(object packet, int exceptPlayerId = -1)
        {
            byte[]? frame = null;                       // JSON 변환은 한 번만 (받을 사람이 있을 때)
            foreach (var pair in _sessions)
            {
                if (pair.Key == exceptPlayerId) continue;
                if (!pair.Value.LoggedIn) continue;     // 로그인(WELCOME) 전인 사람에게는 보내지 않음
                frame ??= PacketHelper.Frame(packet);
                _ = pair.Value.SendFrameAsync(frame);
            }
        }

        // ═══════════════════════════════════════
        // 시작 화면
        // ═══════════════════════════════════════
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

        // ═══════════════════════════════════════
        // 진입점
        // ═══════════════════════════════════════
        public static async Task Main(string[] args)
        {
            // ── 시연용 스위치 ──
            //   --nodefense 를 붙이면 속도핵 방어가 꺼집니다.
            //   1교시에 예제 G 6번이 뚫리는 걸 보여줄 때 씁니다.
            //   8주차 추가
            //     --unsafesql   로그인 SQL 을 문자열로 붙임   (예제 G 7번 시연)
            //     --slowdb      판 저장을 틱 안에서 기다림    (저장 큐가 왜 필요한지 시연)
            //     --round 30    한 판을 30초로                (저장 확인을 빨리 하고 싶을 때)
            //     --min 1       혼자서도 판 시작              (혼자 시험해 볼 때)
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
                Console.WriteLine("아무 키나 누르면 종료합니다.");
                Console.ReadKey();
            }
        }
    }
}
