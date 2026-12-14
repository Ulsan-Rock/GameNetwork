using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AnimalFighterServer
{
    /// <summary>판 진행 단계</summary>
    public enum Phase
    {
        Lobby,       // 대기실 — 캐릭터 고르고 준비
        Countdown,   // 3초 카운트다운
        Playing,     // 전투 60초
        Result,      // 결과 5초
    }

    /// <summary>
    /// ═══════════════════════════════════════════════
    ///  게임 루프 — 서버가 심판 (6주차 TICKET-021 에서 시작)
    ///
    ///  배틀아레나(6~10주차)의 구조를 그대로 씁니다.
    ///
    ///      UdpServer   받아서 큐에 넣기만         (받는 쪽)
    ///      GameLoop    틱마다 꺼내서 판정·알리기   (판정하는 쪽)
    ///
    ///  [애니멀 파이터] 에서 틱 하나가 하는 일
    ///
    ///      0. 판 진행     대기실 → 카운트다운 → 전투 → 결과 (8주차 : 판은 서버가 정함)
    ///      1. 받기        MOVE · FIRE · SKILL 을 검사해서 사람별로 세움
    ///      2. 걸음        캐릭터별 걸음 쿨타임 · 대각선 보정 · 구멍 막기
    ///      3. 전투        발사 쿨타임 · 스킬 · 총알 이동 · 피격 · 탈락
    ///      4. 아이템      스폰 · 획득 · 버프
    ///      5. 맵 기믹     자기장 · 총알 난사 · 땅 붕괴
    ///      6. 판 끝 검사  생존자 1명 이하 또는 시간 끝
    ///      7. 알리기      STATE · BULLETS · ITEMS (UDP) + 사건 (TCP)
    ///
    ///  ★ 이 루프는 한 번에 하나만 돕니다. 그래서 lock 이 하나도 없습니다.
    ///    "두 명이 동시에 서로를 쏘면?" 같은 문제가 순서대로 처리됩니다.
    ///
    ///  ★ 클라이언트가 보내는 것은 "의도" 뿐입니다.
    ///    좌표 · HP · 맞았는지 · 아이템 효과 · 순위는 전부 여기서 정합니다.
    /// ═══════════════════════════════════════════════
    /// </summary>
    public partial class GameLoop
    {
        /// <summary>한 사람 줄에 쌓아둘 수 있는 이동 입력 개수 (6주차 MAX_PENDING)</summary>
        private const int MAX_PENDING = 5;

        /// <summary>쿨타임이 이만큼(틱) 남았을 때 온 FIRE 는 버리지 않고 기다렸다 쏩니다 (네트워크 흔들림 흡수)</summary>
        private const int FIRE_GRACE_TICKS = 3;

        /// <summary>시연용 스위치 — --nodefense 로 걸음 쿨타임 · 버퍼 상한 · 발사 쿨타임을 끕니다</summary>
        public static bool DefenseOff = false;

        /// <summary>시연용 스위치 — --slowdb 로 판 저장을 틱 안에서 기다립니다 (저장 큐가 왜 필요한지)</summary>
        public static bool SlowDbDemo = false;

        private readonly UdpServer _udp;
        private readonly SaveQueue _saveQueue;
        private readonly Random    _rng = new Random();

        // 틱 루프 안에서만 건드리므로 일반 컬렉션으로 충분합니다
        private readonly Dictionary<int, Item>   _items   = new Dictionary<int, Item>();
        private readonly List<Bullet>            _bullets = new List<Bullet>();
        private readonly Dictionary<int, Queue<InputCommand>> _pending = new Dictionary<int, Queue<InputCommand>>();
        private int _nextItemId;
        private int _nextBulletId;

        // ── 판 상태 ──
        private Phase    _phase = Phase.Lobby;
        private long     _phaseEndTick;
        private long     _autoStartTick;
        private int      _roundNo;
        private long     _roundStartTick;
        private DateTime _roundStartedAt;
        private int      _eliminated;
        private List<ClientSession> _participants = new List<ClientSession>();
        private List<RoundEvent>    _events       = new List<RoundEvent>();
        private volatile bool _lobbyDirty = true;
        private bool _scoreDirty;
        private volatile bool _forceStart;
        private bool _forcedCountdown;

        private long _tick;
        private long _inputCount;
        private long _rejectCount;
        private long _dropCount;
        private long _fireBlocked;

        public long  Tick        => _tick;
        public long  InputCount  => _inputCount;
        public long  RejectCount => _rejectCount;
        public long  DropCount   => _dropCount;
        public long  FireBlocked => _fireBlocked;
        public int   ItemCount   => _items.Count;
        public int   BulletCount => _bullets.Count;
        public int   RoundNo     => _roundNo;
        public Phase CurrentPhase => _phase;
        public int   AliveCount  => _participants.Count(p => p.Alive);
        public int   RemainSeconds => GameRules.ToSec(_phaseEndTick - _tick);

        public GameLoop(UdpServer udp, SaveQueue saveQueue)
        {
            _udp       = udp;
            _saveQueue = saveQueue;
        }

        /// <summary>TCP 쪽(로그인 · 준비 · 캐릭터 선택)이 "대기실 화면을 다시 보내 줘" 라고 표시</summary>
        public void MarkLobbyDirty() => _lobbyDirty = true;

        /// <summary>서버 콘솔 start 명령 — 준비 안 해도 바로 카운트다운</summary>
        public void ForceStart() => _forceStart = true;

        // ═══════════════════════════════════════
        // 루프
        //
        //  ★ Task.Delay(33) 만 반복하면 Windows 타이머 해상도(약 15.6ms) 때문에
        //    실제로는 40~47ms 마다 돌아서 게임이 느려집니다.
        //    "다음 틱이 와야 할 시각" 을 기준으로 남은 만큼만 기다리면
        //    평균 33ms 를 지킬 수 있습니다. (고정 틱)
        // ═══════════════════════════════════════
        public async Task RunAsync()
        {
            Console.WriteLine($"[게임] 틱 루프 시작 ({1000 / GameRules.TICK_MS}틱/초 · 맵 {GameRules.MAP_W}x{GameRules.MAP_H})");
            Console.WriteLine($"[게임] 한 판 {GameRules.RoundSeconds}초 · 최소 {GameRules.MinPlayers}명 · 최대 {GameRules.MAX_IN_MATCH}명");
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
                    nextAt = clock.ElapsedMilliseconds;   // 너무 밀렸으면 따라잡지 않고 다시 시작

                _tick++;

                // ★ 틱 하나에서 예외가 나도 루프는 죽지 않게 합니다.
                //   (던져놓은 Task 안의 예외는 아무도 모르게 사라집니다 — 4주차)
                try
                {
                    var sessions = GameServer.Instance.GetSessions();
                    RunTick(sessions);
                    await BroadcastAsync(sessions);
                }
                catch (Exception ex)
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine($"[게임] 틱 {_tick} 처리 중 에러 : {ex}");
                    Console.ResetColor();
                }
            }
        }

        private void RunTick(List<ClientSession> sessions)
        {
            // 0. 판 진행
            UpdatePhase(sessions);

            // 1. 받기
            IntakeInputs();

            // 2. 걸음
            StepPlayers(sessions);

            if (_phase == Phase.Playing)
            {
                // 참가자가 나갔으면 탈락 처리
                HandleLeavers();

                // 3. 전투
                ProcessActions();
                MoveBullets();

                // 4. 아이템
                if ((_tick - _roundStartTick) % GameRules.ITEM_SPAWN_TICKS == 0) SpawnItem();
                CheckPickups();
                ExpireBuffs();

                // 5. 맵 기믹 (GameLoop.Map.cs)
                UpdateMapGimmick();

                // 6. 판 끝 검사
                CheckRoundEnd(sessions);
            }

            if (_scoreDirty && _tick % 3 == 0)
            {
                _scoreDirty = false;
                BroadcastScore();
            }
        }

        // ═══════════════════════════════════════
        // 0. 판 진행
        // ═══════════════════════════════════════

        /// <summary>대기실에 있는 사람 = 로그인했고 UDP 주소가 등록된 사람</summary>
        private static List<ClientSession> LobbyPlayers(List<ClientSession> sessions)
        {
            var list = sessions.FindAll(s => s.LoggedIn && s.IsConnected && s.UdpEndPoint != null);
            list.Sort((a, b) => a.PlayerId.CompareTo(b.PlayerId));
            return list;
        }

        private void UpdatePhase(List<ClientSession> sessions)
        {
            switch (_phase)
            {
                case Phase.Lobby:
                {
                    var players = LobbyPlayers(sessions);

                    // 캐릭터 선택은 대기실에서는 바로 반영 (걷는 속도 미리 보기)
                    foreach (var s in players) s.Character = s.SelectedCharacter;

                    if (players.Count >= GameRules.MinPlayers)
                    {
                        bool allReady = players.TrueForAll(s => s.Ready);
                        if (_autoStartTick == 0)
                        {
                            _autoStartTick = _tick + GameRules.Sec(GameRules.AUTO_START_SEC);
                            _lobbyDirty = true;
                        }

                        if (allReady || _forceStart || _tick >= _autoStartTick)
                        {
                            _forcedCountdown = _forceStart;
                            _forceStart = false;
                            StartCountdown();
                            break;
                        }
                    }
                    else
                    {
                        if (_autoStartTick != 0) _lobbyDirty = true;
                        _autoStartTick = 0;
                        if (_forceStart && players.Count >= 1)
                        {
                            _forcedCountdown = true;     // 콘솔 start 명령 — 1명이어도 시작 (시험용)
                            _forceStart = false;
                            StartCountdown();
                            break;
                        }
                    }

                    // 자동 시작 남은 초가 바뀔 때마다 다시 보냄
                    if (_autoStartTick != 0 && (_autoStartTick - _tick) % GameRules.Sec(1) == 0) _lobbyDirty = true;

                    if (_lobbyDirty) BroadcastLobby(players, "");
                    break;
                }

                case Phase.Countdown:
                {
                    var players = LobbyPlayers(sessions);
                    if ((!_forcedCountdown && players.Count < GameRules.MinPlayers) || players.Count == 0)
                    {
                        _phase = Phase.Lobby;
                        _autoStartTick = 0;
                        BroadcastLobby(players, "인원이 부족해서 카운트다운을 멈췄습니다.");
                        break;
                    }

                    if (_tick >= _phaseEndTick)
                    {
                        StartRound(players);
                        break;
                    }

                    if ((_phaseEndTick - _tick) % GameRules.Sec(1) == 0 || _lobbyDirty)
                        BroadcastLobby(players, "");
                    break;
                }

                case Phase.Playing:
                    // 끝 검사는 CheckRoundEnd 에서
                    break;

                case Phase.Result:
                    if (_tick >= _phaseEndTick)
                    {
                        _phase = Phase.Lobby;
                        _autoStartTick = 0;
                        foreach (var s in sessions) s.InMatch = false;
                        _participants = new List<ClientSession>();
                        _lobbyDirty = true;
                    }
                    break;
            }
        }

        private void StartCountdown()
        {
            _phase        = Phase.Countdown;
            _phaseEndTick = _tick + GameRules.Sec(GameRules.COUNTDOWN_SEC);
            _lobbyDirty   = true;
            Console.WriteLine($"[판] {GameRules.COUNTDOWN_SEC}초 뒤 시작 — 맵 {GameRules.MapNames[(int)NextMap]}");
        }

        /// <summary>
        /// 대기실 상태 알리기
        ///
        /// Board : "id,닉네임,캐릭터,준비|..."
        /// </summary>
        private void BroadcastLobby(List<ClientSession> players, string message)
        {
            _lobbyDirty = false;

            var sb = new StringBuilder();
            foreach (var s in players)
            {
                if (sb.Length > 0) sb.Append('|');
                sb.Append($"{s.PlayerId},{s.Nickname},{s.SelectedCharacter},{(s.Ready ? 1 : 0)}");
            }

            GameServer.Instance.Broadcast(new LobbyPacket
            {
                Board     = sb.ToString(),
                Countdown = _phase == Phase.Countdown ? GameRules.ToSec(_phaseEndTick - _tick) : 0,
                AutoStart = (_phase == Phase.Lobby && _autoStartTick != 0) ? GameRules.ToSec(_autoStartTick - _tick) : 0,
                Map       = (int)NextMap,
                MapName   = GameRules.MapNames[(int)NextMap],
                Need      = GameRules.MinPlayers,
                Message   = message,
            });
        }

        private void StartRound(List<ClientSession> players)
        {
            _roundNo++;
            _phase          = Phase.Playing;
            _roundStartTick = _tick;
            _roundStartedAt = DateTime.Now;
            _phaseEndTick   = _tick + GameRules.Sec(GameRules.RoundSeconds);
            _eliminated     = 0;
            _events         = new List<RoundEvent>();
            _items.Clear();
            _bullets.Clear();
            _pending.Clear();

            // 최대 4명 — 준비한 사람 먼저, 그다음 먼저 들어온 사람
            players.Sort((a, b) => a.Ready != b.Ready ? (a.Ready ? -1 : 1) : a.PlayerId.CompareTo(b.PlayerId));
            _participants = players.Take(GameRules.MAX_IN_MATCH).ToList();

            foreach (var s in GameServer.Instance.GetSessions()) s.InMatch = false;

            // 시작 모서리는 판마다 섞음 — 들어온 순서대로 주면 늘 같은 사람끼리 먼저 붙어서 불공평
            //   (4인전 봇 시험에서 4번째로 들어온 캐릭터가 계속 유리하게 나와서 발견)
            int[] corners = Enumerable.Range(0, GameRules.SpawnPoints.Length).OrderBy(_ => Random.Shared.Next()).ToArray();

            for (int i = 0; i < _participants.Count; i++)
            {
                ClientSession s = _participants[i];
                CharacterStat c = GameRules.Character(s.SelectedCharacter);
                var spawn = GameRules.SpawnPoints[corners[i % corners.Length]];

                s.Character        = c.Index;
                s.InMatch          = true;
                s.Alive            = true;
                s.MaxHp            = c.MaxHp;
                s.Hp               = c.MaxHp;
                s.X = s.PrevX      = spawn.x;
                s.Y = s.PrevY      = spawn.y;
                s.FacingDx         = spawn.x < GameRules.MAP_W / 2 ? 1 : -1;
                s.FacingDy         = 0;
                s.NextStepTick     = _tick;
                s.NextFireTick     = _tick;
                s.NextSkillTick    = _tick + GameRules.Sec(2);    // 시작하자마자 스킬은 2초 뒤부터
                s.PendingFire      = false;
                s.PendingSkill     = false;
                s.SkillDx = s.SkillDy = 0;
                s.SpeedUntil       = 0;
                s.PowerUntil       = 0;
                s.InvincibleUntil  = 0;
                s.HasShield        = false;
                s.Kills            = 0;
                s.DamageDealt      = 0;
                s.EliminationOrder = 0;
                s.Ranking          = 0;
                s.Points           = 0;
                s.ItemsTaken       = 0;
            }

            // 맵 준비 (GameLoop.Map.cs)
            StartMap();

            string roster = string.Join("|", _participants.Select(s => $"{s.PlayerId},{s.Nickname},{s.Character}"));
            Console.WriteLine($"[판] {_roundNo}판 시작 — {GameRules.MapNames[(int)_map]} · {_participants.Count}명 : " +
                              string.Join(", ", _participants.Select(s => $"{s.Nickname}({GameRules.Character(s.Character).Name})")));

            GameServer.Instance.Broadcast(new RoundStartPacket
            {
                RoundNo = _roundNo,
                Seconds = GameRules.RoundSeconds,
                Map     = (int)_map,
                MapName = GameRules.MapNames[(int)_map],
                Players = roster,
            });

            BroadcastMapSnapshot(null);
            BroadcastScore();
        }

        /// <summary>
        /// 막 들어온 사람에게 지금 상황을 알려 줍니다
        ///   판 도중이면 남은 시간 · 맵 · 참가자 (본인은 관전)
        ///   그 외에는 대기실 상태
        /// </summary>
        public async Task SendCurrentStateAsync(ClientSession s)
        {
            if (_phase == Phase.Playing)
            {
                await s.SendAsync(new RoundStartPacket
                {
                    RoundNo = _roundNo,
                    Seconds = GameRules.ToSec(_phaseEndTick - _tick),
                    Map     = (int)_map,
                    MapName = GameRules.MapNames[(int)_map],
                    Players = string.Join("|", _participants.Select(p => $"{p.PlayerId},{p.Nickname},{p.Character}")),
                });
                BroadcastMapSnapshot(s);
                await s.SendAsync(new ScorePacket { Board = ScoreBoard() });
            }
            else
            {
                _lobbyDirty = true;
            }
        }

        /// <summary>참가자가 판 도중에 나가면 탈락</summary>
        private void HandleLeavers()
        {
            foreach (var s in _participants)
            {
                if (s.Alive && !s.IsConnected)
                    Eliminate(s, null, "leave");
            }
        }

        private void CheckRoundEnd(List<ClientSession> sessions)
        {
            int alive = _participants.Count(p => p.Alive);
            bool lastOne  = _participants.Count >= 2 && alive <= 1;
            bool nobody   = alive == 0;
            bool timeOver = _tick >= _phaseEndTick;

            if (lastOne || nobody || timeOver)
                EndRound(timeOver ? "시간 종료" : "최후의 1인");
        }

        /// <summary>
        /// 판 끝 — 순위를 매겨 알리고, DB 저장을 "맡긴다" (8주차 저장 큐)
        ///
        ///   순위
        ///     1. 살아남은 사람이 탈락한 사람보다 위
        ///     2. 생존자끼리 : HP 높은 순 → 킬 많은 순 → 준 피해 많은 순
        ///     3. 탈락자끼리 : 늦게 탈락한 순 → 킬 많은 순
        ///
        ///   포인트 : 1위 10 · 2위 6 · 3위 3 · 4위 1  +  킬마다 2
        /// </summary>
        private void EndRound(string why)
        {
            _phase        = Phase.Result;
            _phaseEndTick = _tick + GameRules.Sec(GameRules.RESULT_SEC);
            _bullets.Clear();
            _items.Clear();

            var ranked = new List<ClientSession>(_participants);
            ranked.Sort((a, b) =>
            {
                if (a.Alive != b.Alive) return a.Alive ? -1 : 1;
                if (a.Alive)
                {
                    if (a.Hp != b.Hp)                   return b.Hp.CompareTo(a.Hp);
                    if (a.Kills != b.Kills)             return b.Kills.CompareTo(a.Kills);
                    if (a.DamageDealt != b.DamageDealt) return b.DamageDealt.CompareTo(a.DamageDealt);
                    return a.PlayerId.CompareTo(b.PlayerId);
                }
                if (a.EliminationOrder != b.EliminationOrder) return b.EliminationOrder.CompareTo(a.EliminationOrder);
                if (a.Kills != b.Kills) return b.Kills.CompareTo(a.Kills);
                return a.PlayerId.CompareTo(b.PlayerId);
            });

            var board = new StringBuilder();
            for (int i = 0; i < ranked.Count; i++)
            {
                ClientSession s = ranked[i];
                s.Ranking = i + 1;
                s.Points  = (i < GameRules.RankPoints.Length ? GameRules.RankPoints[i] : 0) + s.Kills * GameRules.KILL_POINTS;

                if (board.Length > 0) board.Append('|');
                board.Append($"{s.Ranking},{s.PlayerId},{s.Nickname},{s.Character},{s.Kills},{Math.Max(0, s.Hp)},{s.Points},{(s.Alive ? 1 : 0)}");
            }

            double t = RoundTime();
            if (ranked.Count > 0)
                AddEvent(new RoundEvent { T = t, Type = "end", Who = ranked[0].Nickname, Cause = why });

            Console.WriteLine($"[판] {_roundNo}판 끝 ({why}) — " +
                              (ranked.Count > 0
                                  ? string.Join(" · ", ranked.Select(s => $"{s.Ranking}위 {s.Nickname} {s.Kills}킬 HP{Math.Max(0, s.Hp)} +{s.Points}점"))
                                  : "참가자 없음"));

            GameServer.Instance.Broadcast(new RoundEndPacket
            {
                RoundNo   = _roundNo,
                Board     = board.ToString(),
                NextInSec = GameRules.RESULT_SEC,
            });

            // ═══════════════════════════════════════
            // [8주차] 판 결과를 저장 큐에 넣기
            //
            //   ★ await MatchRepository.SaveAsync(...) 를 여기서 부르면 안 됩니다.
            //     이 함수는 틱 안에서 돕니다. 저장이 끝날 때까지 게임 전체가 멈춥니다.
            // ═══════════════════════════════════════
            var record = new MatchRecord
            {
                RoundNo   = _roundNo,
                Map       = (int)_map,
                StartedAt = _roundStartedAt,
                EndedAt   = DateTime.Now,
                Events    = _events,
            };

            var seen = new HashSet<int>();
            foreach (ClientSession s in ranked)
            {
                if (s.DbPlayerId == 0) continue;           // 손님은 저장하지 않음
                if (!seen.Add(s.DbPlayerId)) continue;

                record.Entries.Add(new MatchEntry
                {
                    PlayerId         = s.DbPlayerId,
                    Nickname         = s.Nickname,
                    Character        = s.Character,
                    Ranking          = s.Ranking,
                    Kills            = s.Kills,
                    DamageDealt      = s.DamageDealt,
                    RemainingHp      = Math.Max(0, s.Hp),
                    EliminationOrder = s.EliminationOrder,
                    ItemsTaken       = s.ItemsTaken,
                    Points           = s.Points,
                    Survived         = s.Alive,
                });
            }

            if (record.Entries.Count > 0)
            {
                if (SlowDbDemo)
                {
                    BlockingSaveForDemo(record);
                }
                else
                {
                    _saveQueue.Enqueue(record);            // ✓ 넣고 바로 다음 틱으로
                    Console.WriteLine($"[판] {_roundNo}판 결과를 저장 큐에 넣었습니다 ({record.Entries.Count}명)");
                }
            }

            AdvanceMap();
        }

        /// <summary>시연용 : 틱 안에서 저장을 기다리면 게임 전체가 멈춥니다 (--slowdb)</summary>
        private void BlockingSaveForDemo(MatchRecord record)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("[판] ✗ 틱 안에서 저장을 기다립니다 (--slowdb) — 게임이 멈춥니다");
            Console.ResetColor();

            var sw = Stopwatch.StartNew();
            System.Threading.Thread.Sleep(2000);
            try { MatchRepository.SaveAsync(record).GetAwaiter().GetResult(); }
            catch (Exception ex) { Console.WriteLine($"[판] 저장 실패 : {ex.Message}"); }

            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[판] ✗ 저장이 끝났습니다 — {sw.ElapsedMilliseconds}ms 동안 틱이 멈춰 있었습니다");
            Console.ResetColor();
        }

        private double RoundTime() => Math.Round((_tick - _roundStartTick) * GameRules.TICK_MS / 1000.0, 1);

        private void AddEvent(RoundEvent e)
        {
            // 판 로그가 끝없이 커지지 않게 (MongoDB 문서 하나는 16MB 까지)
            if (_events.Count < 2000) _events.Add(e);
        }

        // ═══════════════════════════════════════
        // 1. 받기 — 검사해서 줄에 세우기만 합니다 (6주차)
        // ═══════════════════════════════════════
        private void IntakeInputs()
        {
            while (_udp.Inputs.TryDequeue(out InputCommand cmd))
            {
                _inputCount++;

                // ── 검사 1 : 접속한 사람인가 ──
                //   HELLO 는 토큰으로 확인하므로 로그인 처리가 끝나기 직전에 와도 받습니다.
                //   (WELCOME 을 받자마자 보내는 HELLO 가 서버의 "로그인 완료" 표시보다 빠를 수 있음)
                ClientSession? s = GameServer.Instance.FindSession(cmd.PlayerId);
                if (s == null || (!s.LoggedIn && cmd.Kind != InputKind.Hello))
                {
                    _rejectCount++;
                    continue;
                }

                // ── HELLO : 토큰이 맞아야 UDP 주소를 등록합니다 ──
                if (cmd.Kind == InputKind.Hello)
                {
                    if (cmd.Seq != s.UdpToken)
                    {
                        _rejectCount++;
                        Cheat.Report(s, "토큰", $"토큰이 틀린 HELLO ({cmd.From}) — 이 사람 주소를 가로채려는 시도");
                        continue;
                    }
                    if (!Equals(s.UdpEndPoint, cmd.From))
                    {
                        bool first = s.UdpEndPoint == null;
                        s.UdpEndPoint = cmd.From;
                        s.LastSeq = 0;
                        Console.WriteLine($"[UDP] {s.Nickname} 주소 {(first ? "등록" : "변경")} : {cmd.From}");
                        _lobbyDirty = true;
                    }
                    continue;
                }

                // ── 검사 2 : 정말 그 사람이 보낸 건가 (등록된 주소와 같은가) ──
                if (s.UdpEndPoint == null || !Equals(s.UdpEndPoint, cmd.From))
                {
                    _rejectCount++;
                    Cheat.Report(s, "주소", $"다른 주소 {cmd.From} 에서 이 사람 번호로 {cmd.Kind} — 다른 사람 행세 시도");
                    continue;
                }

                // ── 검사 3 : 지난 번호인가 (5주차) ──
                if (cmd.Seq <= s.LastSeq)
                {
                    _rejectCount++;
                    continue;
                }
                s.LastSeq = cmd.Seq;

                // ── 검사 4 : 한 칸 · 한 방향인가 ──
                if (Math.Abs(cmd.Dx) > 1 || Math.Abs(cmd.Dy) > 1)
                {
                    _rejectCount++;
                    Cheat.Report(s, "거리", $"{cmd.Kind} 방향 값이 ({cmd.Dx},{cmd.Dy}) — 순간이동 시도");
                    continue;
                }

                switch (cmd.Kind)
                {
                    case InputKind.Move:
                        if (cmd.Dx == 0 && cmd.Dy == 0) break;
                        EnqueueMove(s, cmd);
                        break;

                    case InputKind.Fire:
                        if (_phase != Phase.Playing || !s.InMatch || !s.Alive) break;
                        // 아직 쿨타임이 한참 남았는데 또 쏜다 = 연사 시도
                        if (!DefenseOff && s.NextFireTick - _tick > FIRE_GRACE_TICKS)
                        {
                            _fireBlocked++;
                            Cheat.Report(s, "연사", $"발사 쿨타임이 {s.NextFireTick - _tick}틱 남았는데 FIRE — 버림");
                            break;
                        }
                        s.PendingFire = true;
                        s.FireDx = cmd.Dx;
                        s.FireDy = cmd.Dy;
                        break;

                    case InputKind.Skill:
                        if (_phase != Phase.Playing || !s.InMatch || !s.Alive) break;
                        s.PendingSkill = true;
                        s.SkillDx = cmd.Dx;      // 스킬 방향 (토끼 깡총 · 여우 부채꼴) — 위 4번 검사로 -1~1 만 들어옴
                        s.SkillDy = cmd.Dy;
                        break;
                }
            }
        }

        private void EnqueueMove(ClientSession s, InputCommand cmd)
        {
            if (!_pending.TryGetValue(s.PlayerId, out Queue<InputCommand>? q))
            {
                q = new Queue<InputCommand>();
                _pending[s.PlayerId] = q;
            }

            // 줄이 꽉 찼으면 가장 오래된 것을 버립니다 (6주차 — 입력은 최신이 중요)
            if (!DefenseOff && q.Count >= MAX_PENDING)
            {
                q.Dequeue();
                _dropCount++;
            }
            q.Enqueue(cmd);
        }

        // ═══════════════════════════════════════
        // 2. 걸음 — 서버가 시계를 갖는 지점 (6주차)
        //
        //   [애니멀 파이터]
        //     · 캐릭터마다 걸음 틱이 다름 (토끼 3 · 기본 4 · 곰 5)
        //     · 신발 버프 : 1틱 빠르게
        //     · 대각선   : 1.5배 — 대각선으로 가면 더 빠른 문제를 막음
        //     · 구멍(땅 붕괴 맵)으로는 못 감
        //     · 탈락한 사람 · 관전자 · 껍질 쓴 거북은 못 움직임
        //
        //   ★ 클라이언트 예측(GameManager.StepGrid)도 같은 계산을 합니다.
        // ═══════════════════════════════════════
        private void StepPlayers(List<ClientSession> sessions)
        {
            foreach (var s in sessions)
            {
                s.PrevX = s.X;
                s.PrevY = s.Y;

                if (!_pending.TryGetValue(s.PlayerId, out Queue<InputCommand>? q) || q.Count == 0) continue;

                // 전투 중에는 살아 있는 참가자만 움직임
                if (_phase == Phase.Playing && (!s.InMatch || !s.Alive)) { q.Clear(); continue; }

                // 껍질(무적) 동안은 제자리 — 입력은 버림
                if (_tick < s.InvincibleUntil) { q.Clear(); continue; }

                if (!DefenseOff && _tick < s.NextStepTick) continue;

                InputCommand cmd = q.Dequeue();

                CharacterStat c = GameRules.Character(s.Character);
                bool diag = cmd.Dx != 0 && cmd.Dy != 0;
                s.NextStepTick = _tick + GameRules.StepTicks(c.StepTicks, _tick < s.SpeedUntil, diag);

                int nx = Math.Clamp(s.X + cmd.Dx, 0, GameRules.MAP_W - 1);
                int ny = Math.Clamp(s.Y + cmd.Dy, 0, GameRules.MAP_H - 1);

                if (!IsHole(nx, ny))
                {
                    s.X = nx;
                    s.Y = ny;
                }

                s.FacingDx = cmd.Dx;
                s.FacingDy = cmd.Dy;

                // 어디까지 반영했는지 — 클라이언트 예측 맞추기용 영수증
                s.AckSeq = cmd.Seq;
            }

            // 나간 사람의 줄 치우기
            if (_pending.Count > sessions.Count)
            {
                var live = new HashSet<int>(sessions.Select(x => x.PlayerId));
                foreach (int id in _pending.Keys.Where(id => !live.Contains(id)).ToList())
                    _pending.Remove(id);
            }
        }

        // ═══════════════════════════════════════
        // 4. 아이템 — 서버가 뿌리고 서버가 판정 (6주차)
        // ═══════════════════════════════════════
        private void SpawnItem()
        {
            if (_items.Count >= GameRules.MAX_ITEMS) return;

            for (int attempt = 0; attempt < 30; attempt++)
            {
                int x = _rng.Next(0, GameRules.MAP_W);
                int y = _rng.Next(0, GameRules.MAP_H);

                if (IsHole(x, y) || IsWarned(x, y) || !InZone(x, y)) continue;
                if (_items.Values.Any(i => i.X == x && i.Y == y)) continue;
                if (_participants.Any(p => p.Alive && p.X == x && p.Y == y)) continue;

                int id = ++_nextItemId;
                _items[id] = new Item { Id = id, X = x, Y = y, Kind = (ItemKind)_rng.Next(0, 4) };
                return;
            }
        }

        private void CheckPickups()
        {
            if (_items.Count == 0) return;

            // ★ 참가자 순서대로 확인 — 틱 루프가 혼자 돌기 때문에 "동시에" 먹는 일은 없습니다
            foreach (var s in _participants)
            {
                if (!s.Alive) continue;

                Item? item = null;
                foreach (var it in _items.Values)
                    if (it.X == s.X && it.Y == s.Y) { item = it; break; }
                if (item == null) continue;

                _items.Remove(item.Id);
                ApplyItem(s, item);
            }
        }

        private void ApplyItem(ClientSession s, Item item)
        {
            int seconds = 0;
            switch (item.Kind)
            {
                case ItemKind.Heal:
                    s.Hp = Math.Min(s.MaxHp, s.Hp + GameRules.HEAL_AMOUNT);
                    _scoreDirty = true;
                    break;
                case ItemKind.Shoes:
                    s.SpeedUntil = _tick + GameRules.BUFF_TICKS;
                    seconds = GameRules.ToSec(GameRules.BUFF_TICKS);
                    break;
                case ItemKind.Chili:
                    s.PowerUntil = _tick + GameRules.BUFF_TICKS;
                    seconds = GameRules.ToSec(GameRules.BUFF_TICKS);
                    break;
                case ItemKind.Shield:
                    s.HasShield = true;
                    break;
            }
            s.ItemsTaken++;

            AddEvent(new RoundEvent
            {
                T = RoundTime(), Type = "pickup", Who = s.Nickname,
                Item = GameRules.ItemCodes[(int)item.Kind], X = item.X, Y = item.Y,
                Hp = item.Kind == ItemKind.Heal ? s.Hp : null,
            });

            GameServer.Instance.Broadcast(new TakenPacket
            {
                ItemId   = item.Id,
                PlayerId = s.PlayerId,
                Nickname = s.Nickname,
                ItemType = (int)item.Kind,
                Seconds  = seconds,
            });
        }

        private void ExpireBuffs()
        {
            // 버프는 "끝나는 틱" 만 비교하므로 따로 지울 것이 없습니다.
            // 화면 표시는 STATE 의 상태 칸으로 갑니다.
        }

        // ═══════════════════════════════════════
        // 점수판 (TCP)
        //
        //   Board : "id,닉네임,캐릭터,hp,maxHp,킬,생존|..."
        // ═══════════════════════════════════════
        private string ScoreBoard()
        {
            var sb = new StringBuilder();
            foreach (var s in _participants)
            {
                if (sb.Length > 0) sb.Append('|');
                sb.Append($"{s.PlayerId},{s.Nickname},{s.Character},{Math.Max(0, s.Hp)},{s.MaxHp},{s.Kills},{(s.Alive ? 1 : 0)}");
            }
            return sb.ToString();
        }

        private void BroadcastScore()
            => GameServer.Instance.Broadcast(new ScorePacket { Board = ScoreBoard() });

        // ═══════════════════════════════════════
        // 7. 알리기 (UDP, 초당 30번)
        //
        //   STATE|AckSeq|id,닉,x,y,hp,maxHp,캐릭터,상태,방향x,방향y|...
        //   BULLETS|id,x,y,쏜사람,방향x,방향y|...
        //   ITEMS|id,x,y,종류|...
        //
        //   전투 중에는 참가자만, 그 외에는 대기실 사람 전부를 보냅니다.
        //   AckSeq 는 받는 사람마다 다르므로 본문은 한 번만 만들고 앞머리만 바꿉니다. (6주차)
        // ═══════════════════════════════════════
        private async Task BroadcastAsync(List<ClientSession> sessions)
        {
            if (sessions.Count == 0) return;

            IEnumerable<ClientSession> shown = (_phase == Phase.Playing || _phase == Phase.Result)
                ? _participants
                : sessions.Where(s => s.LoggedIn && s.UdpEndPoint != null);

            var body = new StringBuilder();
            foreach (var s in shown)
            {
                int flags = 0;
                if (s.Alive || !s.InMatch)    flags |= StateFlag.ALIVE;
                if (s.HasShield)              flags |= StateFlag.SHIELD;
                if (_tick < s.SpeedUntil)     flags |= StateFlag.SPEED;
                if (_tick < s.PowerUntil)     flags |= StateFlag.POWER;
                if (_tick < s.InvincibleUntil) flags |= StateFlag.INVINCIBLE;
                if (s.InMatch)                flags |= StateFlag.IN_MATCH;
                if (s.Ready)                  flags |= StateFlag.READY;

                int hp    = s.InMatch ? Math.Max(0, s.Hp) : GameRules.Character(s.Character).MaxHp;
                int maxHp = s.InMatch ? s.MaxHp           : GameRules.Character(s.Character).MaxHp;

                body.Append($"|{s.PlayerId},{s.Nickname},{s.X},{s.Y},{hp},{maxHp},{s.Character},{flags},{s.FacingDx},{s.FacingDy}");
            }

            // 총알 · 아이템 — 줄 내용만 먼저 만들고, 지난번과 같으면 보내지 않음 (아래 설명)
            var bulletRows = new StringBuilder();
            foreach (var b in _bullets)
                bulletRows.Append($"|{b.Id},{b.X},{b.Y},{b.OwnerId},{b.Dx},{b.Dy}");

            var itemRows = new StringBuilder();
            foreach (var it in _items.Values)
                itemRows.Append($"|{it.Id},{it.X},{it.Y},{(int)it.Kind}");

            // ★ 바뀐 것만 보내기 (+ 0.5초마다 한 번은 그대로 다시)
            //   아이템은 몇 초에 한 번 바뀌고, 총알이 없으면 빈 패킷만 계속 나갑니다.
            //   그래서 내용이 그대로면 건너뜁니다 — 플레이어 한 명당 초당 90개 → 30개 남짓.
            //   UDP 는 사라질 수 있으니(5주차) 같은 내용이라도 RESEND_TICKS 마다 한 번 더 보내서 맞춥니다.
            //   새로 들어온 사람도 늦어도 0.5초 안에 받습니다.
            string bulletBody = bulletRows.ToString();
            string itemBody   = itemRows.ToString();
            bool sendBullets  = bulletBody != _lastBulletBody || _tick - _lastBulletSentTick >= RESEND_TICKS;
            bool sendItems    = itemBody   != _lastItemBody   || _tick - _lastItemSentTick   >= RESEND_TICKS;
            if (sendBullets) { _lastBulletBody = bulletBody; _lastBulletSentTick = _tick; }
            if (sendItems)   { _lastItemBody   = itemBody;   _lastItemSentTick   = _tick; }

            // 틱 번호를 붙여 보냄 — 클라이언트가 늦게 도착한 옛 패킷을 버릴 수 있게 (5주차 "오래된 패킷 버리기")
            string bodyMsg    = body.ToString();
            string bulletsMsg = $"{UdpPacket.BULLETS}|{_tick}{bulletBody}";
            string itemsMsg   = $"{UdpPacket.ITEMS}|{_tick}{itemBody}";

            foreach (var s in sessions)
            {
                if (s.UdpEndPoint == null || !s.LoggedIn) continue;

                await _udp.SendToAsync(s.UdpEndPoint, $"{UdpPacket.STATE}|{_tick}|{s.AckSeq}{bodyMsg}");
                _udpSent++;
                if (sendBullets) { await _udp.SendToAsync(s.UdpEndPoint, bulletsMsg); _udpSent++; } else _udpSkipped++;
                if (sendItems)   { await _udp.SendToAsync(s.UdpEndPoint, itemsMsg);   _udpSent++; } else _udpSkipped++;
            }
        }

        // 바뀐 것만 보내기
        private const int RESEND_TICKS = 15;          // 0.5초
        private string _lastBulletBody = "", _lastItemBody = "";
        private long   _lastBulletSentTick, _lastItemSentTick;
        private long   _udpSent, _udpSkipped;
        public  long   UdpSent    => _udpSent;
        public  long   UdpSkipped => _udpSkipped;
    }
}
