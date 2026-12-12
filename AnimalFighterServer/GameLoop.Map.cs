using System;
using System.Collections.Generic;
using System.Text;

namespace AnimalFighterServer
{
    /// <summary>
    /// ═══════════════════════════════════════════════
    ///  [애니멀 파이터] 맵 기믹 — 판마다 돌아가며 (자기장 → 총알 난사 → 땅 붕괴)
    ///
    ///  ★ 기믹도 서버가 진행합니다 (8주차 : 판 시간은 서버가 갖는다)
    ///    클라이언트 시계로 자기장을 줄이면 사람마다 구역이 다르게 보이고,
    ///    "나는 안에 있었는데 맞았다" 가 됩니다.
    ///
    ///    자기장   15초부터 8초마다 안전 구역이 1칸씩 좁아짐 · 밖은 1초마다 10 피해
    ///    난사     1.5초마다 테두리에서 주인 없는 총알 (30초부터 0.75초마다)
    ///    붕괴     10초부터 2초마다 3칸 경고 → 1초 뒤 구멍 · 구멍 위는 낙사 · 구멍으로는 못 감
    ///
    ///  ★ 알리기는 TCP (MAP_EVENT) — 구멍 하나 놓치면 클라 예측이 계속 틀립니다.
    ///    난사 총알은 일반 총알과 같이 BULLETS(UDP) 로 갑니다.
    /// ═══════════════════════════════════════════════
    /// </summary>
    public partial class GameLoop
    {
        private MapKind _map;
        private MapKind _nextMap = MapKind.Zone;

        // 자기장 안전 구역 (포함)
        private int _zoneX1, _zoneY1, _zoneX2 = GameRules.MAP_W - 1, _zoneY2 = GameRules.MAP_H - 1;

        // 땅 붕괴 — 구멍과 경고 칸
        private readonly bool[,] _holes = new bool[GameRules.MAP_W, GameRules.MAP_H];
        private readonly bool[,] _warn  = new bool[GameRules.MAP_W, GameRules.MAP_H];
        private readonly List<(int x, int y, long breakTick)> _warnList = new List<(int, int, long)>();
        private int _holeCount;

        // 다음 일이 일어날 틱
        private long _nextZoneShrink, _nextZoneDamage, _nextBarrage, _nextCrumble;

        public MapKind NextMap => _nextMap;
        public MapKind CurrentMap => _map;

        /// <summary>서버 콘솔 map 1~3 — 다음 판 맵 지정 (시연용)</summary>
        public void SetNextMap(MapKind kind) => _nextMap = kind;

        private bool IsHole(int x, int y)   => GameRules.Inside(x, y) && _holes[x, y];
        private bool IsWarned(int x, int y) => GameRules.Inside(x, y) && _warn[x, y];
        private bool InZone(int x, int y)   => x >= _zoneX1 && x <= _zoneX2 && y >= _zoneY1 && y <= _zoneY2;

        private void StartMap()
        {
            _map = _nextMap;
            _zoneX1 = 0; _zoneY1 = 0; _zoneX2 = GameRules.MAP_W - 1; _zoneY2 = GameRules.MAP_H - 1;
            Array.Clear(_holes);
            Array.Clear(_warn);
            _warnList.Clear();
            _holeCount = 0;

            _nextZoneShrink = _tick + GameRules.ZONE_START_TICKS;
            _nextZoneDamage = _tick + GameRules.ZONE_DAMAGE_TICKS;
            _nextBarrage    = _tick + GameRules.BARRAGE_TICKS;
            _nextCrumble    = _tick + GameRules.CRUMBLE_START_TICKS;
        }

        /// <summary>판이 끝나면 다음 맵으로</summary>
        private void AdvanceMap() => _nextMap = (MapKind)(((int)_map + 1) % 3);

        private void UpdateMapGimmick()
        {
            switch (_map)
            {
                case MapKind.Zone:    UpdateZone();    break;
                case MapKind.Barrage: UpdateBarrage(); break;
                case MapKind.Crumble: UpdateCrumble(); break;
            }
        }

        // ── 자기장 ──
        private void UpdateZone()
        {
            if (_tick >= _nextZoneShrink)
            {
                _nextZoneShrink += GameRules.ZONE_SHRINK_TICKS;

                bool changed = false;
                if (_zoneX2 - _zoneX1 + 1 > GameRules.ZONE_MIN_W) { _zoneX1++; _zoneX2--; changed = true; }
                if (_zoneY2 - _zoneY1 + 1 > GameRules.ZONE_MIN_H) { _zoneY1++; _zoneY2--; changed = true; }

                if (changed)
                {
                    int w = _zoneX2 - _zoneX1 + 1, h = _zoneY2 - _zoneY1 + 1;
                    Console.WriteLine($"[맵] 자기장 축소 → {w}x{h}");

                    AddEvent(new RoundEvent { T = RoundTime(), Type = "zone", Who = "", X = _zoneX1, Y = _zoneY1, Item = $"{w}x{h}" });

                    GameServer.Instance.Broadcast(new MapEventPacket
                    {
                        Kind = "zone", X1 = _zoneX1, Y1 = _zoneY1, X2 = _zoneX2, Y2 = _zoneY2,
                    });

                    // 구역 밖으로 밀려난 아이템은 치움
                    foreach (var it in new List<Item>(_items.Values))
                        if (!InZone(it.X, it.Y)) _items.Remove(it.Id);
                }
            }

            if (_tick >= _nextZoneDamage)
            {
                _nextZoneDamage += GameRules.ZONE_DAMAGE_TICKS;
                foreach (var p in new List<ClientSession>(_participants))
                    if (p.Alive && !InZone(p.X, p.Y))
                        Hit(p, null, GameRules.ZONE_DAMAGE, "zone");
            }
        }

        // ── 총알 난사 ──
        private void UpdateBarrage()
        {
            if (_tick < _nextBarrage) return;

            bool fast = _tick - _roundStartTick >= GameRules.BARRAGE_FAST_AFTER;
            _nextBarrage = _tick + (fast ? GameRules.BARRAGE_FAST_TICKS : GameRules.BARRAGE_TICKS);

            // 테두리 바깥 한 칸에서 안쪽으로 (대각선도 섞어서)
            int side = _rng.Next(4);
            int fx, fy, dx, dy;
            switch (side)
            {
                case 0:  fx = -1;              fy = _rng.Next(GameRules.MAP_H); dx = 1;  dy = _rng.Next(-1, 2); break;
                case 1:  fx = GameRules.MAP_W; fy = _rng.Next(GameRules.MAP_H); dx = -1; dy = _rng.Next(-1, 2); break;
                case 2:  fx = _rng.Next(GameRules.MAP_W); fy = -1;              dx = _rng.Next(-1, 2); dy = 1;  break;
                default: fx = _rng.Next(GameRules.MAP_W); fy = GameRules.MAP_H; dx = _rng.Next(-1, 2); dy = -1; break;
            }

            SpawnBullet(null, dx, dy, GameRules.BARRAGE_DAMAGE, fx, fy, GameRules.BARRAGE_RANGE, "barrage");
        }

        // ── 땅 붕괴 ──
        private void UpdateCrumble()
        {
            // ① 경고 시간이 끝난 칸 → 구멍
            if (_warnList.Count > 0)
            {
                var broken = new List<(int x, int y)>();
                for (int i = _warnList.Count - 1; i >= 0; i--)
                {
                    var w = _warnList[i];
                    if (_tick < w.breakTick) continue;

                    _warnList.RemoveAt(i);
                    _warn[w.x, w.y] = false;
                    if (_holes[w.x, w.y]) continue;

                    _holes[w.x, w.y] = true;
                    _holeCount++;
                    broken.Add((w.x, w.y));
                }

                if (broken.Count > 0)
                {
                    var sb = new StringBuilder();
                    foreach (var c in broken)
                    {
                        if (sb.Length > 0) sb.Append(';');
                        sb.Append(c.x).Append(':').Append(c.y);
                    }

                    AddEvent(new RoundEvent { T = RoundTime(), Type = "collapse", Who = "", Count = broken.Count });
                    GameServer.Instance.Broadcast(new MapEventPacket { Kind = "break", Cells = sb.ToString() });

                    // 구멍 위의 아이템은 떨어짐
                    foreach (var it in new List<Item>(_items.Values))
                        if (_holes[it.X, it.Y]) _items.Remove(it.Id);

                    // 구멍 위에 서 있던 사람은 낙사 — 방패 · 껍질로도 못 막음
                    foreach (var p in new List<ClientSession>(_participants))
                        if (p.Alive && _holes[p.X, p.Y])
                            Eliminate(p, null, "fall");
                }
            }

            // ② 새 경고
            if (_tick >= _nextCrumble)
            {
                _nextCrumble += GameRules.CRUMBLE_EVERY_TICKS;
                if (_holeCount + _warnList.Count >= GameRules.CRUMBLE_MAX_HOLES) return;

                var sb = new StringBuilder();
                int made = 0;
                for (int attempt = 0; attempt < 60 && made < GameRules.CRUMBLE_CELLS; attempt++)
                {
                    int x = _rng.Next(GameRules.MAP_W), y = _rng.Next(GameRules.MAP_H);
                    if (_holes[x, y] || _warn[x, y]) continue;

                    _warn[x, y] = true;
                    _warnList.Add((x, y, _tick + GameRules.CRUMBLE_WARN_TICKS));
                    if (sb.Length > 0) sb.Append(';');
                    sb.Append(x).Append(':').Append(y);
                    made++;
                }

                if (made > 0)
                    GameServer.Instance.Broadcast(new MapEventPacket { Kind = "warn", Cells = sb.ToString() });
            }
        }

        private static string CellsText(bool[,] grid)
        {
            var sb = new StringBuilder();
            for (int x = 0; x < GameRules.MAP_W; x++)
                for (int y = 0; y < GameRules.MAP_H; y++)
                    if (grid[x, y])
                    {
                        if (sb.Length > 0) sb.Append(';');
                        sb.Append(x).Append(':').Append(y);
                    }
            return sb.ToString();
        }

        /// <summary>지금 맵 상태 전체 — to 가 null 이면 모두에게</summary>
        private void BroadcastMapSnapshot(ClientSession? to)
        {
            var p = new MapEventPacket
            {
                Kind  = "snapshot",
                X1 = _zoneX1, Y1 = _zoneY1, X2 = _zoneX2, Y2 = _zoneY2,
                Cells = CellsText(_holes),
                Warn  = CellsText(_warn),
            };
            if (to == null) GameServer.Instance.Broadcast(p);
            else _ = to.SendAsync(p);
        }
    }
}
