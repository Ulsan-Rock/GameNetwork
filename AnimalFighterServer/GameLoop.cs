using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AnimalFighterServer
{
    public enum Phase
    {
        Lobby,
        Countdown,
        Playing,
        Result,
    }

    public partial class GameLoop
    {
        private const int MAX_PENDING = 5;

        private const int FIRE_GRACE_TICKS = 3;

        public static bool DefenseOff = false;

        public static bool SlowDbDemo = false;

        private readonly UdpServer _udp;
        private readonly SaveQueue _saveQueue;
        private readonly Random    _rng = new Random();

        private readonly Dictionary<int, Item>   _items   = new Dictionary<int, Item>();
        private readonly List<Bullet>            _bullets = new List<Bullet>();
        private readonly Dictionary<int, Queue<InputCommand>> _pending = new Dictionary<int, Queue<InputCommand>>();
        private int _nextItemId;
        private int _nextBulletId;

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

        public string Code { get; }
        public bool   Open { get; private set; }
        public int    HostId { get; private set; }

        private ClientSession[] _members = Array.Empty<ClientSession>();
        private readonly List<ClientSession> _sessionList = new List<ClientSession>();

        public ClientSession[] Members => _members;
        public int  MemberCount => _members.Length;
        public bool IsFull      => _members.Length >= GameRules.MAX_IN_MATCH;

        public int   ItemCount   => _items.Count;
        public int   BulletCount => _bullets.Count;
        public int   RoundNo     => _roundNo;
        public Phase CurrentPhase => _phase;
        public int   AliveCount  => _participants.Count(p => p.Alive);
        public int   RemainSeconds => GameRules.ToSec(_phaseEndTick - _tick);

        public GameLoop(UdpServer udp, SaveQueue saveQueue, string code, bool open)
        {
            _udp       = udp;
            _saveQueue = saveQueue;
            Code       = code;
            Open       = open;
        }

        public void MarkLobbyDirty() => _lobbyDirty = true;

        public void ForceStart() => _forceStart = true;

        public void Broadcast(object packet, int exceptPlayerId = -1)
        {
            byte[]? frame = null;
            foreach (ClientSession m in _members)
            {
                if (m.PlayerId == exceptPlayerId || !m.LoggedIn) continue;
                frame ??= PacketHelper.Frame(packet);
                _ = m.SendFrameAsync(frame);
            }
        }

        private void Notice(string message, int exceptPlayerId = -1)
            => Broadcast(new NoticePacket { Type = PacketType.PLAYER_IN, Message = message }, exceptPlayerId);

        public bool CanLeave(ClientSession s) => !(_phase == Phase.Playing && _participants.Contains(s));

        public void AddMember(ClientSession s)
        {
            var list = new List<ClientSession>(_members) { s };
            _members = list.ToArray();

            s.Room    = this;
            s.Ready   = false;
            s.InMatch = false;
            s.SelectedCharacter = FreeCharacter(s, s.SelectedCharacter);
            s.Character         = s.SelectedCharacter;
            s.X = s.PrevX = _rng.Next(4, GameRules.MAP_W - 4);
            s.Y = s.PrevY = _rng.Next(3, GameRules.MAP_H - 3);

            if (HostId == 0) HostId = s.PlayerId;
            _lobbyDirty = true;

            Console.WriteLine($"[방 {Code}] {s.Nickname} 들어옴 ({_members.Length}/{GameRules.MAX_IN_MATCH}명)");

            Notice($"{s.Nickname}님이 들어왔습니다.", s.PlayerId);
            _ = s.SendAsync(new NoticePacket
            {
                Type    = PacketType.PLAYER_IN,
                Message = Open
                    ? $"방 {Code} 에 들어왔습니다 (공개 방 — 빈자리는 빠른 매칭으로 채워집니다)."
                    : $"방 {Code} 에 들어왔습니다 (비공개 방 — 친구에게 코드 {Code} 를 알려 주세요).",
            });

            if (_phase == Phase.Playing) SendRoundState(s);
        }

        public void RemoveMember(ClientSession s)
        {
            if (Array.IndexOf(_members, s) < 0) return;

            _members = Array.FindAll(_members, m => m != s);
            _pending.Remove(s.PlayerId);
            if (s.Room == this) s.Room = null;

            if (HostId == s.PlayerId) HostId = _members.Length > 0 ? _members[0].PlayerId : 0;
            _lobbyDirty = true;

            Console.WriteLine($"[방 {Code}] {s.Nickname} 나감 ({_members.Length}/{GameRules.MAX_IN_MATCH}명)");

            if (s.IsConnected)
            {
                s.Ready   = false;
                s.InMatch = false;
                Notice($"{s.Nickname}님이 다른 방으로 갔습니다.");
            }
        }

        private void PruneDisconnected()
        {
            foreach (ClientSession m in _members)
                if (!m.IsConnected) RemoveMember(m);
        }

        private int FreeCharacter(ClientSession s, int want)
        {
            bool Taken(int c) => Array.Exists(_members, m => m != s && m.SelectedCharacter == c);

            if (!Taken(want)) return want;
            for (int c = 0; c < GameRules.Characters.Length; c++)
                if (!Taken(c)) return c;
            return want;
        }

        public void TrySelect(ClientSession s, int ch)
        {
            if (ch < 0 || ch >= GameRules.Characters.Length) return;
            _lobbyDirty = true;
            if (s.SelectedCharacter == ch) return;

            ClientSession? owner = Array.Find(_members, m => m != s && m.SelectedCharacter == ch);
            if (owner != null)
            {
                _ = s.SendAsync(new NoticePacket
                {
                    Type    = PacketType.PLAYER_IN,
                    Message = $"{GameRules.Character(ch).Name}은(는) 이미 {owner.Nickname}님이 골랐습니다.",
                });
                return;
            }

            s.SelectedCharacter = ch;
        }

        public void ToggleOpen(ClientSession s)
        {
            if (s.PlayerId != HostId)
            {
                _ = s.SendAsync(new NoticePacket { Type = PacketType.PLAYER_IN, Message = "방장만 공개 여부를 바꿀 수 있습니다." });
                return;
            }

            Open = !Open;
            _lobbyDirty = true;
            Console.WriteLine($"[방 {Code}] {(Open ? "공개" : "비공개")}로 바꿈");
            Notice(Open
                ? $"방 {Code}이(가) 공개로 바뀌었습니다 — 빈자리는 빠른 매칭으로 채워집니다."
                : $"방 {Code}이(가) 비공개로 바뀌었습니다 — 코드로만 들어올 수 있습니다.");
        }

        public void TakeFire(ClientSession s, InputCommand cmd)
        {
            if (_phase != Phase.Playing || !s.InMatch || !s.Alive) return;
            if (!DefenseOff && s.NextFireTick - _tick > FIRE_GRACE_TICKS)
            {
                Counters.FireBlocked++;
                Cheat.Report(s, "연사", $"발사 쿨타임이 {s.NextFireTick - _tick}틱 남았는데 FIRE — 버림");
                return;
            }
            s.PendingFire = true;
            s.FireDx = cmd.Dx;
            s.FireDy = cmd.Dy;
        }

        public void TakeSkill(ClientSession s, InputCommand cmd)
        {
            if (_phase != Phase.Playing || !s.InMatch || !s.Alive) return;
            s.PendingSkill = true;
            s.SkillDx = cmd.Dx;
            s.SkillDy = cmd.Dy;
        }

        public void RunTick(long tick)
        {
            _tick = tick;
            PruneDisconnected();

            _sessionList.Clear();
            _sessionList.AddRange(_members);
            RunTick(_sessionList);
        }

        public Task BroadcastAsync() => BroadcastAsync(_sessionList);

        private void RunTick(List<ClientSession> sessions)
        {
            UpdatePhase(sessions);

            StepPlayers(sessions);

            if (_phase == Phase.Playing)
            {
                HandleLeavers();

                ProcessActions();
                MoveBullets();

                if ((_tick - _roundStartTick) % GameRules.ITEM_SPAWN_TICKS == 0) SpawnItem();
                CheckPickups();

                UpdateMapGimmick();

                CheckRoundEnd(sessions);
            }

            if (_scoreDirty && _tick % 3 == 0)
            {
                _scoreDirty = false;
                BroadcastScore();
            }
        }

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
                            _forcedCountdown = true;
                            _forceStart = false;
                            StartCountdown();
                            break;
                        }
                    }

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
            Console.WriteLine($"[판 {Code}] {GameRules.COUNTDOWN_SEC}초 뒤 시작 — 맵 {GameRules.MapNames[(int)NextMap]}");
        }

        private void BroadcastLobby(List<ClientSession> players, string message)
        {
            _lobbyDirty = false;

            var sb = new StringBuilder();
            foreach (var s in players)
            {
                if (sb.Length > 0) sb.Append('|');
                sb.Append($"{s.PlayerId},{s.Nickname},{s.SelectedCharacter},{(s.Ready ? 1 : 0)}");
            }

            Broadcast(new LobbyPacket
            {
                Board     = sb.ToString(),
                Countdown = _phase == Phase.Countdown ? GameRules.ToSec(_phaseEndTick - _tick) : 0,
                AutoStart = (_phase == Phase.Lobby && _autoStartTick != 0) ? GameRules.ToSec(_autoStartTick - _tick) : 0,
                Map       = (int)NextMap,
                MapName   = GameRules.MapNames[(int)NextMap],
                Need      = GameRules.MinPlayers,
                Message   = message,
                Room      = Code,
                Open      = Open ? 1 : 0,
                Host      = HostId,
                Max       = GameRules.MAX_IN_MATCH,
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

            players.Sort((a, b) => a.Ready != b.Ready ? (a.Ready ? -1 : 1) : a.PlayerId.CompareTo(b.PlayerId));
            _participants = players.Take(GameRules.MAX_IN_MATCH).ToList();

            foreach (var s in _members) s.InMatch = false;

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
                s.NextSkillTick    = _tick + GameRules.Sec(2);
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

            StartMap();

            string roster = string.Join("|", _participants.Select(s => $"{s.PlayerId},{s.Nickname},{s.Character}"));
            Console.WriteLine($"[판 {Code}] {_roundNo}판 시작 — {GameRules.MapNames[(int)_map]} · {_participants.Count}명 : " +
                              string.Join(", ", _participants.Select(s => $"{s.Nickname}({GameRules.Character(s.Character).Name})")));

            Broadcast(new RoundStartPacket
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

        private void SendRoundState(ClientSession s)
        {
            _ = s.SendAsync(new RoundStartPacket
            {
                RoundNo = _roundNo,
                Seconds = GameRules.ToSec(_phaseEndTick - _tick),
                Map     = (int)_map,
                MapName = GameRules.MapNames[(int)_map],
                Players = string.Join("|", _participants.Select(p => $"{p.PlayerId},{p.Nickname},{p.Character}")),
            });
            BroadcastMapSnapshot(s);
            _ = s.SendAsync(new ScorePacket { Board = ScoreBoard() });
        }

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
                EndRound(timeOver ? "시간 종료" : nobody ? "전원 탈락" : "최후의 1인");
        }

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

            Console.WriteLine($"[판 {Code}] {_roundNo}판 끝 ({why}) — " +
                              (ranked.Count > 0
                                  ? string.Join(" · ", ranked.Select(s => $"{s.Ranking}위 {s.Nickname} {s.Kills}킬 HP{Math.Max(0, s.Hp)} +{s.Points}점"))
                                  : "참가자 없음"));

            Broadcast(new RoundEndPacket
            {
                RoundNo   = _roundNo,
                Board     = board.ToString(),
                NextInSec = GameRules.RESULT_SEC,
            });

            var record = new MatchRecord
            {
                RoomCode  = Code,
                RoundNo   = _roundNo,
                Map       = (int)_map,
                StartedAt = _roundStartedAt,
                EndedAt   = DateTime.Now,
                Events    = _events,
            };

            var seen = new HashSet<int>();
            foreach (ClientSession s in ranked)
            {
                if (s.DbPlayerId == 0) continue;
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
                    _saveQueue.Enqueue(record);
                    Console.WriteLine($"[판 {Code}] {_roundNo}판 결과를 저장 큐에 넣었습니다 ({record.Entries.Count}명)");
                }
            }

            AdvanceMap();
        }

        private void BlockingSaveForDemo(MatchRecord record)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[판 {Code}] ✗ 틱 안에서 저장을 기다립니다 (--slowdb) — 게임이 멈춥니다");
            Console.ResetColor();

            var sw = Stopwatch.StartNew();
            System.Threading.Thread.Sleep(2000);
            try { MatchRepository.SaveAsync(record).GetAwaiter().GetResult(); }
            catch (Exception ex) { Console.WriteLine($"[판 {Code}] 저장 실패 : {ex.Message}"); }

            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[판 {Code}] ✗ 저장이 끝났습니다 — {sw.ElapsedMilliseconds}ms 동안 틱이 멈춰 있었습니다");
            Console.ResetColor();
        }

        private double RoundTime() => Math.Round((_tick - _roundStartTick) * GameRules.TICK_MS / 1000.0, 1);

        private void AddEvent(RoundEvent e)
        {
            if (_events.Count < 2000) _events.Add(e);
        }

        public void EnqueueMove(ClientSession s, InputCommand cmd)
        {
            if (!_pending.TryGetValue(s.PlayerId, out Queue<InputCommand>? q))
            {
                q = new Queue<InputCommand>();
                _pending[s.PlayerId] = q;
            }

            if (!DefenseOff && q.Count >= MAX_PENDING)
            {
                q.Dequeue();
                Counters.Drop++;
            }
            q.Enqueue(cmd);
        }

        private void StepPlayers(List<ClientSession> sessions)
        {
            foreach (var s in sessions)
            {
                s.PrevX = s.X;
                s.PrevY = s.Y;

                if (!_pending.TryGetValue(s.PlayerId, out Queue<InputCommand>? q) || q.Count == 0) continue;

                if (_phase == Phase.Playing && (!s.InMatch || !s.Alive)) { q.Clear(); continue; }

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

                s.AckSeq = cmd.Seq;
            }

            if (_pending.Count > sessions.Count)
            {
                var live = new HashSet<int>(sessions.Select(x => x.PlayerId));
                foreach (int id in _pending.Keys.Where(id => !live.Contains(id)).ToList())
                    _pending.Remove(id);
            }
        }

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

            Broadcast(new TakenPacket
            {
                ItemId   = item.Id,
                PlayerId = s.PlayerId,
                Nickname = s.Nickname,
                ItemType = (int)item.Kind,
                Seconds  = seconds,
            });
        }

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
            => Broadcast(new ScorePacket { Board = ScoreBoard() });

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

            var bulletRows = new StringBuilder();
            foreach (var b in _bullets)
                bulletRows.Append($"|{b.Id},{b.X},{b.Y},{b.OwnerId},{b.Dx},{b.Dy}");

            var itemRows = new StringBuilder();
            foreach (var it in _items.Values)
                itemRows.Append($"|{it.Id},{it.X},{it.Y},{(int)it.Kind}");

            string bulletBody = bulletRows.ToString();
            string itemBody   = itemRows.ToString();
            bool sendBullets  = bulletBody != _lastBulletBody || _tick - _lastBulletSentTick >= RESEND_TICKS;
            bool sendItems    = itemBody   != _lastItemBody   || _tick - _lastItemSentTick   >= RESEND_TICKS;
            if (sendBullets) { _lastBulletBody = bulletBody; _lastBulletSentTick = _tick; }
            if (sendItems)   { _lastItemBody   = itemBody;   _lastItemSentTick   = _tick; }

            string bodyMsg    = body.ToString();
            string bulletsMsg = $"{UdpPacket.BULLETS}|{_tick}{bulletBody}";
            string itemsMsg   = $"{UdpPacket.ITEMS}|{_tick}{itemBody}";

            foreach (var s in sessions)
            {
                if (s.UdpEndPoint == null || !s.LoggedIn) continue;

                await _udp.SendToAsync(s.UdpEndPoint, $"{UdpPacket.STATE}|{_tick}|{s.AckSeq}{bodyMsg}");
                Counters.UdpSent++;
                if (sendBullets) { await _udp.SendToAsync(s.UdpEndPoint, bulletsMsg); Counters.UdpSent++; } else Counters.UdpSkipped++;
                if (sendItems)   { await _udp.SendToAsync(s.UdpEndPoint, itemsMsg);   Counters.UdpSent++; } else Counters.UdpSkipped++;
            }
        }

        private const int RESEND_TICKS = 15;
        private string _lastBulletBody = "", _lastItemBody = "";
        private long   _lastBulletSentTick, _lastItemSentTick;
    }
}
