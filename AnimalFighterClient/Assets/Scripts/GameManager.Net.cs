using System.Collections.Generic;
using UnityEngine;

namespace AnimalFighter
{
    public partial class GameManager
    {
        private void ProcessServerMessages()
        {
            if (_network == null) return;

            while (_network.TryGetMessage(out string json))
            {
                int type = JsonUtilityWrapper.GetInt(json, "Type");

                switch (type)
                {
                    case 11: OnWelcome(json);   break;
                    case 12: OnChat(json);      break;
                    case 20: AddChat(JsonUtilityWrapper.GetString(json, "Message")); break;
                    case 21: OnPlayerOut(json); break;
                    case 22: OnLobby(json);     break;
                    case 30: OnTaken(json);     break;
                    case 31: OnScore(json);     break;
                    case 32: OnHit(json);       break;
                    case 33: OnKill(json);      break;
                    case 35: OnSkill(json);     break;
                    case 36: OnMapEvent(json);  break;
                    case 40: OnRoundStart(json); break;
                    case 41: OnRoundEnd(json);  break;
                    case 42: OnRanking(json);   break;
                }
            }
        }

        private void OnWelcome(string json)
        {
            AddChat(JsonUtilityWrapper.GetString(json, "Message"));

            string serverNick = JsonUtilityWrapper.GetString(json, "Nickname");
            if (!string.IsNullOrEmpty(serverNick)) _nickname = serverNick;

            _myPlayerId = JsonUtilityWrapper.GetInt(json, "PlayerId");
            _udpToken   = JsonUtilityWrapper.GetInt(json, "UdpToken");
            _me.PlayerId = _myPlayerId;
            _me.Nickname = _nickname;
            _me.Character = JsonUtilityWrapper.GetInt(json, "Character");

            GameConfig.ApplyStats(JsonUtilityWrapper.GetString(json, "Stats"));
            RefreshCardStats();
            _hudKeys[5] = _hudKeys[6] = int.MinValue;

#if UNITY_EDITOR
            PlayerPrefs.SetString("AnimalFighter.Nickname", _nickname);
#endif

            if (_myPlayerId > 0)
            {
                _udp?.Stop();
                _udp = new UdpNetworkClient();
                _udp.Start(_myPlayerId, _udpToken, _network.ServerAddress);
                _helloTimer = 2f;

                _pendingInputs.Clear();
                _corrections = 0;
                _lastAck     = 0;
                _ready       = false;
            }

            SetStatus($"● 서버 연결됨 · {_nickname}", new Color(0.18f, 0.75f, 0.44f));
            _phase = ClientPhase.Lobby;
            ShowLobbyPanel();
        }

        private void OnChat(string json)
        {
            string nick = JsonUtilityWrapper.GetString(json, "Nickname");
            string msg  = JsonUtilityWrapper.GetString(json, "Message");
            AddChat($"<b>{Escape(nick)}</b> : {Escape(msg)}");
        }

        private void OnPlayerOut(string json)
        {
            string msg = JsonUtilityWrapper.GetString(json, "Message");
            if (_myPlayerId == 0)
            {
                BackToLogin(msg);
                return;
            }
            AddChat(msg);
        }

        private void OnLobby(string json)
        {
            var rows = new List<string[]>();
            string board = JsonUtilityWrapper.GetString(json, "Board");
            if (!string.IsNullOrEmpty(board))
                foreach (string row in board.Split('|'))
                {
                    string[] f = row.Split(',');
                    if (f.Length >= 4) rows.Add(f);
                }

            int countdown = JsonUtilityWrapper.GetInt(json, "Countdown");
            int autoStart = JsonUtilityWrapper.GetInt(json, "AutoStart");
            int need      = JsonUtilityWrapper.GetInt(json, "Need");
            string mapName = JsonUtilityWrapper.GetString(json, "MapName");
            string message = JsonUtilityWrapper.GetString(json, "Message");
            _mapKind = JsonUtilityWrapper.GetInt(json, "Map");

            string room = JsonUtilityWrapper.GetString(json, "Room");
            if (room != _roomCode) _hudKeys[0] = int.MinValue;
            _roomCode = room;
            _roomOpen = JsonUtilityWrapper.GetInt(json, "Open") == 1;
            _roomHost = JsonUtilityWrapper.GetInt(json, "Host");

            for (int c = 0; c < _takenBy.Length; c++) _takenBy[c] = null;
            foreach (var f in rows)
            {
                if (!int.TryParse(f[0], out int id) || !int.TryParse(f[2], out int ch) || ch < 0 || ch >= _takenBy.Length) continue;
                if (id != _myPlayerId) { _takenBy[ch] = f[1]; continue; }

                _ready = f[3] == "1";
                if (ch != _selectedChar && Time.unscaledTime - _selectSentAt > 0.5f)
                {
                    _selectedChar = ch;
                    if (!_inMatch) _me.Character = ch;
                }
            }

            if (_phase != ClientPhase.Playing || !_inMatch)
            {
                _phase = countdown > 0 ? ClientPhase.Countdown : ClientPhase.Lobby;
                _inMatch = false;
                _scoreRows.Clear();
                RefreshScoreBoard();
            }
            if (countdown > 0) _remainTime = countdown;

            if (_phase == ClientPhase.Lobby || _phase == ClientPhase.Countdown) ApplyTheme(_mapKind);
            UpdateLobbyPanel(rows, countdown, autoStart, need, mapName, message);
            if (!string.IsNullOrEmpty(message)) AddChat(message);
        }

        private void OnTaken(string json)
        {
            int who     = JsonUtilityWrapper.GetInt(json, "PlayerId");
            int kind    = JsonUtilityWrapper.GetInt(json, "ItemType");
            int seconds = JsonUtilityWrapper.GetInt(json, "Seconds");
            string nick = JsonUtilityWrapper.GetString(json, "Nickname");
            string name = ItemState.NameOf(kind);

            if (who == _myPlayerId)
            {
                AddChat($"{name} 획득! ({GameConfig.ItemDesc[Mathf.Clamp(kind, 0, 3)]})");
                if (seconds > 0) _buffUntil[Mathf.Clamp(kind, 0, 3)] = Time.time + seconds;
                FloatText(_me.WorldPosition, name, ItemState.ColorOf(kind));
            }
            else
            {
                AddFeed($"{nick} · {name}");
                if (_views.TryGetValue(who, out PlayerView v)) FloatText(v.Root.transform.position, name, ItemState.ColorOf(kind));
            }
        }

        private void OnScore(string json)
        {
            _scoreRows.Clear();
            string board = JsonUtilityWrapper.GetString(json, "Board");
            if (string.IsNullOrEmpty(board)) { RefreshScoreBoard(); return; }

            _aliveCount = 0;
            foreach (string row in board.Split('|'))
            {
                string[] f = row.Split(',');
                if (f.Length < 7) continue;
                _scoreRows.Add(f);
                if (f[6] == "1") _aliveCount++;
            }
            RefreshScoreBoard();
        }

        private void OnHit(string json)
        {
            int attackerId = JsonUtilityWrapper.GetInt(json, "AttackerId");
            int victimId   = JsonUtilityWrapper.GetInt(json, "VictimId");
            int damage     = JsonUtilityWrapper.GetInt(json, "Damage");
            string blocked = JsonUtilityWrapper.GetString(json, "Blocked");

            Vector3 pos = _views.TryGetValue(victimId, out PlayerView v) ? v.Root.transform.position : Vector3.zero;

            if (!string.IsNullOrEmpty(blocked))
            {
                FloatText(pos, $"막음 ({blocked})", new Color(0.6f, 0.8f, 1f));
                return;
            }

            FloatText(pos, $"-{damage}", attackerId == _myPlayerId ? GameConfig.ColorMe : new Color(1f, 0.45f, 0.45f));
            if (v != null) v.FlashTime = 0.15f;

            if (victimId == _myPlayerId)
            {
                DamageFlash();
                _me.Hp = Mathf.Max(0, JsonUtilityWrapper.GetInt(json, "Hp"));
            }
        }

        private void OnKill(string json)
        {
            int victimId = JsonUtilityWrapper.GetInt(json, "VictimId");
            int killerId = JsonUtilityWrapper.GetInt(json, "KillerId");
            string victim = JsonUtilityWrapper.GetString(json, "Victim");
            string killer = JsonUtilityWrapper.GetString(json, "Killer");
            string cause  = JsonUtilityWrapper.GetString(json, "Cause");
            _aliveCount   = JsonUtilityWrapper.GetInt(json, "Alive");

            string line = cause switch
            {
                "fall"  => $"{victim} 낙사",
                "zone"  => $"{victim} ← 자기장",
                "leave" => $"{victim} 나감",
                _       => $"{killer} → {victim}",
            };
            AddFeed("<color=#ff7070>×</color> " + Escape(line));

            if (victimId == _myPlayerId)
            {
                Banner("탈락! 관전 중입니다", new Color(1f, 0.45f, 0.45f), 3f);
                _pendingInputs.Clear();
                _me.Hp = 0;
                _me.Flags &= ~GameConfig.FLAG_ALIVE;
            }
            else if (killerId == _myPlayerId)
            {
                Banner($"{victim} 처치!", GameConfig.ColorMe, 1.5f);
            }
        }

        private void OnSkill(string json)
        {
            int ch = JsonUtilityWrapper.GetInt(json, "Character");
            int x  = JsonUtilityWrapper.GetInt(json, "X");
            int y  = JsonUtilityWrapper.GetInt(json, "Y");
            SkillEffect(ch, PlayerState.GridToWorld(x, y));
        }

        private void OnMapEvent(string json)
        {
            string kind = JsonUtilityWrapper.GetString(json, "Kind");
            switch (kind)
            {
                case "zone":
                    SetZone(JsonUtilityWrapper.GetInt(json, "X1"), JsonUtilityWrapper.GetInt(json, "Y1"),
                            JsonUtilityWrapper.GetInt(json, "X2"), JsonUtilityWrapper.GetInt(json, "Y2"));
                    Banner("자기장이 좁아집니다!", new Color(1f, 0.5f, 0.5f), 1.5f);
                    break;

                case "warn":
                    foreach (var c in ParseCells(JsonUtilityWrapper.GetString(json, "Cells"))) SetWarn(c.x, c.y, true);
                    break;

                case "break":
                    foreach (var c in ParseCells(JsonUtilityWrapper.GetString(json, "Cells"))) { SetWarn(c.x, c.y, false); SetHole(c.x, c.y); }
                    break;

                case "snapshot":
                    ClearMapState();
                    SetZone(JsonUtilityWrapper.GetInt(json, "X1"), JsonUtilityWrapper.GetInt(json, "Y1"),
                            JsonUtilityWrapper.GetInt(json, "X2"), JsonUtilityWrapper.GetInt(json, "Y2"));
                    foreach (var c in ParseCells(JsonUtilityWrapper.GetString(json, "Cells"))) SetHole(c.x, c.y);
                    foreach (var c in ParseCells(JsonUtilityWrapper.GetString(json, "Warn")))  SetWarn(c.x, c.y, true);
                    break;
            }
        }

        private static List<(int x, int y)> ParseCells(string cells)
        {
            var list = new List<(int, int)>();
            if (string.IsNullOrEmpty(cells)) return list;
            foreach (string c in cells.Split(';'))
            {
                string[] xy = c.Split(':');
                if (xy.Length == 2 && int.TryParse(xy[0], out int x) && int.TryParse(xy[1], out int y))
                    list.Add((x, y));
            }
            return list;
        }

        private void OnRoundStart(string json)
        {
            _roundNo    = JsonUtilityWrapper.GetInt(json, "RoundNo");
            _remainTime = JsonUtilityWrapper.GetInt(json, "Seconds");
            _mapKind    = JsonUtilityWrapper.GetInt(json, "Map");
            string players = JsonUtilityWrapper.GetString(json, "Players");

            _inMatch = false;
            int count = 0;
            if (!string.IsNullOrEmpty(players))
                foreach (string row in players.Split('|'))
                {
                    string[] f = row.Split(',');
                    if (f.Length < 3) continue;
                    count++;
                    if (int.TryParse(f[0], out int id) && id == _myPlayerId)
                    {
                        _inMatch = true;
                        if (int.TryParse(f[2], out int ch)) _me.Character = ch;
                    }
                }
            _aliveCount = count;

            _phase = ClientPhase.Playing;
            _pendingInputs.Clear();
            _moveTimer  = 0f;
            _fireTimer  = 0f;
            _skillTimer = 2f;
            for (int i = 0; i < _buffUntil.Length; i++) _buffUntil[i] = 0f;
            _feedLines.Clear();
            RefreshFeed();

            ClearMapState();
            ApplyTheme(_mapKind);
            HideCenterPanels();

            string mapName = GameConfig.MapNames[Mathf.Clamp(_mapKind, 0, 2)];
            Banner(_inMatch ? $"{_roundNo}판 시작!  {mapName}" : $"관전 중 — {mapName} (다음 판에 참가)",
                   _inMatch ? Color.white : new Color(0.7f, 0.8f, 1f), 3f);
            AddChat($"── {_roundNo}판 · {mapName} : {GameConfig.MapDesc[Mathf.Clamp(_mapKind, 0, 2)]}");
        }

        private void OnRoundEnd(string json)
        {
            _phase = ClientPhase.Result;
            _remainTime = 0f;
            _resultNextIn = JsonUtilityWrapper.GetInt(json, "NextInSec");

            var rows = new List<string[]>();
            string board = JsonUtilityWrapper.GetString(json, "Board");
            if (!string.IsNullOrEmpty(board))
                foreach (string row in board.Split('|'))
                {
                    string[] f = row.Split(',');
                    if (f.Length >= 8) rows.Add(f);
                }

            ShowResultPanel(JsonUtilityWrapper.GetInt(json, "RoundNo"), rows);
            ClearBullets();
        }

        private void OnRanking(string json)
        {
            string top   = JsonUtilityWrapper.GetString(json, "Top");
            int myRank   = JsonUtilityWrapper.GetInt(json, "MyRank");
            int myPoints = JsonUtilityWrapper.GetInt(json, "MyPoints");
            int gained   = JsonUtilityWrapper.GetInt(json, "Gained");
            int total    = JsonUtilityWrapper.GetInt(json, "Total");
            ShowRanking(top, myRank, myPoints, gained, total);
        }

        private void ProcessState()
        {
            if (_udp == null || !_udp.IsRunning) return;
            if (!_udp.TryGetLatestState(out List<RemotePlayer> players, out int ackSeq)) return;

            _lastAck = ackSeq;
            HashSet<int> seen = _seenIds;
            seen.Clear();

            foreach (var p in players)
            {
                seen.Add(p.PlayerId);
                PlayerView view = GetOrCreateView(p);

                if (p.PlayerId == _myPlayerId)
                {
                    _me.Character = p.Character;
                    _me.Hp        = p.Hp;
                    _me.MaxHp     = p.MaxHp;
                    _me.Flags     = p.Flags;
                    ReconcileLocal(p.X, p.Y, ackSeq);
                    view.Target = _me.WorldPosition;
                }
                else
                {
                    view.Target = PlayerState.GridToWorld(p.X, p.Y);
                }

                ApplyPlayerVisual(view, p);
            }

            RemoveMissingViews(seen);
        }

        private void ProcessBullets()
        {
            if (_udp == null || !_udp.IsRunning) return;
            if (!_udp.TryGetLatestBullets(out List<RemoteBullet> bullets)) return;
            SyncBullets(bullets);
        }

        private void ProcessItems()
        {
            if (_udp == null || !_udp.IsRunning) return;
            if (!_udp.TryGetLatestItems(out List<RemoteItem> items)) return;
            SyncItems(items);
        }

        private static string Escape(string s)
            => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "(").Replace(">", ")");
    }
}
