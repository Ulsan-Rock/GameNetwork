using System;
using System.Collections.Generic;
using System.Text;

namespace AnimalFighterServer
{
    /// <summary>
    /// [애니멀 파이터] 맵 — 판마다 돌아가며 (자기장 → 총알 난사 → 땅 붕괴)
    ///
    /// 기믹은 4단계에서 채웁니다. 지금은 맵 순서와 판정 도우미만 있습니다.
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
        }

        /// <summary>판이 끝나면 다음 맵으로</summary>
        private void AdvanceMap() => _nextMap = (MapKind)(((int)_map + 1) % 3);

        private void UpdateMapGimmick()
        {
            // 4단계에서 채웁니다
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
