using System.Collections.Generic;
using UnityEngine;

namespace AnimalFighter
{
    /// <summary>
    /// 서버 패킷 처리
    ///
    ///   TCP (놓치면 안 되는 사건) — 로그인 · 대기실 · 피격 · 탈락 · 아이템 · 맵 · 판 결과 · 랭킹
    ///   UDP (계속 바뀌는 상태)    — STATE · BULLETS · ITEMS, 최신 것만 씀
    ///
    ///   수신은 백그라운드 쓰레드에서 큐에 넣고, 처리는 여기 메인 쓰레드에서 합니다.
    ///   Unity 는 다른 쓰레드에서 화면을 건드릴 수 없기 때문입니다. (3주차)
    /// </summary>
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

        // ── 11 환영 ──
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

#if UNITY_EDITOR
            PlayerPrefs.SetString("AnimalFighter.Nickname", _nickname);
#endif

            if (_myPlayerId > 0)
            {
                // ★ 재접속 대비 : 이전 UDP 소켓을 반드시 닫습니다
                _udp?.Stop();
                _udp = new UdpNetworkClient();
                _udp.Start(_myPlayerId, _udpToken);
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

        // ── 12 채팅 · 서버 알림 ──
        private void OnChat(string json)
        {
            string nick = JsonUtilityWrapper.GetString(json, "Nickname");
            string msg  = JsonUtilityWrapper.GetString(json, "Message");
            AddChat($"<b>{Escape(nick)}</b> : {Escape(msg)}");
        }

        // ── 21 퇴장 · 로그인 거부 ──
        private void OnPlayerOut(string json)
        {
            string msg = JsonUtilityWrapper.GetString(json, "Message");
            if (_myPlayerId == 0)
            {
                // 로그인 전에 온 21 = 거부 (같은 닉네임이 이미 접속 중)
                BackToLogin(msg);
                return;
            }
            AddChat(msg);
        }

        // ── 22 대기실 ──
        //   Board : "id,닉네임,캐릭터,준비|..."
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

            foreach (var f in rows)
                if (int.TryParse(f[0], out int id) && id == _myPlayerId)
                    _ready = f[3] == "1";

            if (_phase != ClientPhase.Playing || !_inMatch)
            {
                _phase = countdown > 0 ? ClientPhase.Countdown : ClientPhase.Lobby;
                _inMatch = false;
                _scoreRows.Clear();
                RefreshScoreBoard();
            }
            if (countdown > 0) _remainTime = countdown;

            if (_phase == ClientPhase.Lobby || _phase == ClientPhase.Countdown) ApplyTheme(_mapKind);   // 대기실 바닥 = 다음 맵
            UpdateLobbyPanel(rows, countdown, autoStart, need, mapName, message);
            if (!string.IsNullOrEmpty(message)) AddChat(message);
        }

        // ── 30 아이템 획득 ──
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

        // ── 31 점수판 ──  "id,닉,캐릭터,hp,maxHp,킬,생존|..."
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

        // ── 32 피격 ──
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
                // HIT 는 TCP 라 STATE(UDP)보다 먼저 올 수 있음 — 내 HP 칸이 숫자 뜨는 것과 같이 줄게 바로 반영
                _me.Hp = Mathf.Max(0, JsonUtilityWrapper.GetInt(json, "Hp"));
            }
        }

        // ── 33 탈락 ──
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
                // 탈락은 TCP(놓치지 않음)로 오니 바로 반영 — 다음 STATE 를 기다리는 동안 "살아 있는" 화면이 안 보이게
                _me.Hp = 0;
                _me.Flags &= ~GameConfig.FLAG_ALIVE;
            }
            else if (killerId == _myPlayerId)
            {
                Banner($"{victim} 처치!", GameConfig.ColorMe, 1.5f);
            }
        }

        // ── 35 스킬 (화면 효과) ──
        private void OnSkill(string json)
        {
            int ch = JsonUtilityWrapper.GetInt(json, "Character");
            int x  = JsonUtilityWrapper.GetInt(json, "X");
            int y  = JsonUtilityWrapper.GetInt(json, "Y");
            SkillEffect(ch, PlayerState.GridToWorld(x, y));
        }

        // ── 36 맵 이벤트 ──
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

        // ── 40 판 시작 ──  Players : "id,닉,캐릭터|..."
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
            _skillTimer = 2f;      // 서버도 시작 2초 동안은 스킬을 막습니다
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

        // ── 41 판 끝 ──  Board : "순위,id,닉,캐릭터,킬,HP,포인트,생존|..."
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

        // ── 42 전체 랭킹 (판 저장 → Redis 반영 뒤 본인에게) ──
        private void OnRanking(string json)
        {
            string top   = JsonUtilityWrapper.GetString(json, "Top");
            int myRank   = JsonUtilityWrapper.GetInt(json, "MyRank");
            int myPoints = JsonUtilityWrapper.GetInt(json, "MyPoints");
            int gained   = JsonUtilityWrapper.GetInt(json, "Gained");
            int total    = JsonUtilityWrapper.GetInt(json, "Total");
            ShowRanking(top, myRank, myPoints, gained, total);
        }

        // ═══════════════════════════════════════
        // UDP 상태
        // ═══════════════════════════════════════

        /// <summary>STATE — 위치 · HP · 상태 (내 캐릭터는 예측 맞추기)</summary>
        private void ProcessState()
        {
            if (_udp == null || !_udp.IsRunning) return;
            if (!_udp.TryGetLatestState(out List<RemotePlayer> players, out int ackSeq)) return;

            _lastAck = ackSeq;
            var seen = new HashSet<int>();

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

        /// <summary>닉네임 · 채팅에 들어온 &lt; &gt; 가 서식으로 읽히지 않게</summary>
        private static string Escape(string s)
            => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "(").Replace(">", ")");
    }
}
