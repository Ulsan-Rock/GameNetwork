using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AnimalFighter
{
    public enum ClientPhase
    {
        Login,
        Lobby,
        Countdown,
        Playing,
        Result,
    }

    public partial class GameManager : MonoBehaviour
    {
        private ClientPhase _phase = ClientPhase.Login;
        private PlayerState _me = new PlayerState();

        private NetworkClient    _network;
        private UdpNetworkClient _udp;
        private int    _myPlayerId;
        private int    _udpToken;
        private string _nickname = "Player";
        private bool   _connecting;
        private float  _helloTimer;

        private int  _selectedChar;
        private float _selectSentAt = -10f;
        private string _loginRoom = "";
        private string _roomCode = "";
        private bool   _roomOpen;
        private int    _roomHost;
        private readonly string[] _takenBy = new string[4];
        private bool _ready;

        private int   _roundNo;
        private float _remainTime;
        private int   _mapKind;
        private bool  _inMatch;
        private int   _aliveCount;

        private float _moveTimer;
        private float _fireTimer;
        private float _skillTimer;

        private struct PendingInput
        {
            public int Seq;
            public int Dx;
            public int Dy;
        }

        private readonly List<PendingInput> _pendingInputs = new List<PendingInput>();
        private bool _predictOn = true;
        private int  _corrections;
        private int  _lastAck;

        private void Start()
        {
            Application.targetFrameRate = 60;
            Application.runInBackground = true;

            ReadCommandLine();

            if (!Application.isEditor && !HasArg("-screen-width") && !HasArg("-screen-fullscreen"))
                Screen.SetResolution(1280, 720, FullScreenMode.Windowed);

            SetupCamera();
            BuildBoard();
            BuildUI();

            ShowLogin("닉네임을 적고 Enter (또는 입장)");
            if (_autoLogin) SubmitLogin();
        }

        private bool _autoLogin;

        private static bool HasArg(string name)
            => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), name) >= 0;

        private void ReadCommandLine()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            _nickname = DefaultNickname();
            _autoLogin = System.Array.IndexOf(args, "-auto") >= 0;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-nick" && !string.IsNullOrWhiteSpace(args[i + 1])) _nickname = args[i + 1];
                if (args[i] == "-ip"   && !string.IsNullOrWhiteSpace(args[i + 1])) GameConfig.ServerIp = args[i + 1];
                if (args[i] == "-char" && int.TryParse(args[i + 1], out int c) && c >= 0 && c <= 3) _selectedChar = c;
                if (args[i] == "-room" && !string.IsNullOrWhiteSpace(args[i + 1])) _loginRoom = args[i + 1].Trim().ToUpperInvariant();
            }
        }

        private static string DefaultNickname()
        {
#if UNITY_EDITOR
            string saved = PlayerPrefs.GetString("AnimalFighter.Nickname", "");
            if (string.IsNullOrEmpty(saved))
            {
                saved = "동물" + Random.Range(100, 999);
                PlayerPrefs.SetString("AnimalFighter.Nickname", saved);
                PlayerPrefs.Save();
            }
            return saved;
#else
            return "동물" + Random.Range(100, 999);
#endif
        }

        private async void ConnectToServer()
        {
            if (_connecting) return;
            _connecting = true;

            _network?.Disconnect();
            _udp?.Stop();
            _udp        = null;
            _myPlayerId = 0;
            _roomCode   = "";
            for (int c = 0; c < _takenBy.Length; c++) _takenBy[c] = null;
            ClearWorld();

            SetLoginMessage($"{GameConfig.ServerIp}:{GameConfig.TCP_PORT} 에 접속하는 중...");

            _network = new NetworkClient();
            bool ok = await _network.ConnectAsync(_nickname, _selectedChar, _loginRoom);
            _connecting = false;

            if (ok)
            {
                SetStatus("● 서버 연결됨", new Color(0.18f, 0.75f, 0.44f));
            }
            else
            {
                SetStatus("● 서버 미연결", new Color(0.98f, 0.45f, 0.45f));
                SetLoginMessage("서버에 접속하지 못했습니다. AnimalFighterServer 를 켠 뒤 Enter 를 누르세요.");
            }
        }

        private void BackToLogin(string message)
        {
            _network?.Disconnect();
            _udp?.Stop();
            _udp = null;
            _myPlayerId = 0;
            ClearWorld();
            ShowLogin(message);
            SetStatus("● 서버 미연결", new Color(0.98f, 0.45f, 0.45f));
        }

        private void Update()
        {
            ProcessServerMessages();
            ProcessState();
            ProcessBullets();
            ProcessItems();

            FitCamera();
            UpdateView();
            UpdateTimers();
            UpdateHud();

            if (_phase != ClientPhase.Login && _network != null && !_network.IsConnected && !_connecting)
            {
                BackToLogin("서버와 연결이 끊겼습니다. Enter 로 다시 접속하세요.");
                return;
            }

            if (_udp != null && _udp.IsRunning)
            {
                _helloTimer -= Time.deltaTime;
                if (_helloTimer <= 0f) { _helloTimer = 2f; _udp.SendHello(); }
            }

            HandleKeys();
        }

        private void UpdateTimers()
        {
            if (_phase == ClientPhase.Playing || _phase == ClientPhase.Countdown)
                _remainTime = Mathf.Max(0f, _remainTime - Time.deltaTime);
            _fireTimer  -= Time.deltaTime;
            _skillTimer -= Time.deltaTime;
        }

        private void HandleKeys()
        {
            if (IsTyping())
            {
                if (Input.GetKeyDown(KeyCode.Escape)) CloseChat();
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
                return;
            }

            for (int i = 0; i < 4; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i))
                    SelectCharacter(i);
            }

            if (_phase == ClientPhase.Login)
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                    SubmitLogin();
                return;
            }

            if (Input.GetKeyDown(KeyCode.F5))
            {
                BackToLogin("F5 — 다시 접속하려면 Enter");
                return;
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                OpenChat();
                return;
            }

            if (_phase == ClientPhase.Lobby || _phase == ClientPhase.Countdown)
            {
                if (Input.GetKeyDown(KeyCode.LeftArrow)  || Input.GetKeyDown(KeyCode.A)) SelectCharacter((_selectedChar + 3) % 4);
                if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) SelectCharacter((_selectedChar + 1) % 4);
            }

            if (Input.GetKeyDown(KeyCode.F)) ToggleReady();

            if (Input.GetKeyDown(KeyCode.P))
            {
                _predictOn = !_predictOn;
                _corrections = 0;
                AddChat(_predictOn ? "예측 ON — 키를 누르면 바로 움직입니다" : "예측 OFF — 서버 답이 와야 움직입니다");
            }

            HandleMove();
            HandleFireAndSkill();
        }

        private void SelectCharacter(int c)
        {
            if (c == _selectedChar && _phase != ClientPhase.Login) { RefreshCharacterCards(); return; }
            if (_phase != ClientPhase.Login && !string.IsNullOrEmpty(_takenBy[c]))
            {
                AddChat($"{GameConfig.CharNames[c]}은(는) 이미 {_takenBy[c]}님이 골랐습니다.");
                return;
            }
            _selectedChar = c;
            _selectSentAt = Time.unscaledTime;
            RefreshCharacterCards();
            if (_phase == ClientPhase.Login) return;

            _ = _network?.SendAsync(new SelectMessage { Character = c });

            if (_phase == ClientPhase.Playing || _phase == ClientPhase.Result)
                AddChat($"다음 판 캐릭터 : {GameConfig.CharNames[c]}");
        }

        private void ToggleReady()
        {
            if (_phase == ClientPhase.Login || _network == null || !_network.IsConnected) return;
            if (_phase == ClientPhase.Playing && _inMatch) return;

            _ready = !_ready;
            _ = _network.SendAsync(new ReadyMessage { Ready = _ready ? 1 : 0 });
            RefreshReadyButton();
            if (_phase != ClientPhase.Lobby && _phase != ClientPhase.Countdown)
                AddChat(_ready ? "준비 완료! 다음 판에 바로 참가 (F 로 취소)" : "준비 취소");
        }

        private bool CanMove()
        {
            if (_udp == null || !_udp.IsRunning || _myPlayerId == 0) return false;
            if (_phase != ClientPhase.Playing) return false;
            if (!_inMatch || !_me.Alive) return false;
            if (_me.Invincible) return false;
            return true;
        }

        private void HandleMove()
        {
            int dx = 0, dy = 0;
            if (Input.GetKey(KeyCode.UpArrow)    || Input.GetKey(KeyCode.W)) dy =  1;
            if (Input.GetKey(KeyCode.DownArrow)  || Input.GetKey(KeyCode.S)) dy = -1;
            if (Input.GetKey(KeyCode.LeftArrow)  || Input.GetKey(KeyCode.A)) dx = -1;
            if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D)) dx =  1;

            _moveTimer -= Time.deltaTime;

            if (dx == 0 && dy == 0) return;
            if (!CanMove()) return;

            _me.FacingDx = dx;
            _me.FacingDy = dy;

            if (_moveTimer > 0f) return;

            bool diag = dx != 0 && dy != 0;
            _moveTimer = GameConfig.StepTicksFor(_me.Character, _me.Speed, diag) * GameConfig.TICK;

            int seq = _udp.SendDirection(dx, dy);
            if (seq == 0) return;

            _pendingInputs.Add(new PendingInput { Seq = seq, Dx = dx, Dy = dy });

            if (_predictOn)
            {
                StepGrid(_me, dx, dy);
                DrawLocalPlayer();
            }
        }

        private void HandleFireAndSkill()
        {
            if (_phase != ClientPhase.Playing || !_inMatch || !_me.Alive || _me.Invincible) return;

            if (Input.GetKey(KeyCode.Space) && _fireTimer <= 0f)
            {
                _fireTimer = GameConfig.FireTicks[Mathf.Clamp(_me.Character, 0, 3)] * GameConfig.TICK + 0.01f;
                int fdx = _me.FacingDx, fdy = _me.FacingDy;
                if (fdx == 0 && fdy == 0) fdx = 1;
                _udp.SendFire(fdx, fdy);
                MuzzleFlash(fdx, fdy);
            }

            if ((Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift)) && _skillTimer <= 0f)
            {
                _skillTimer = GameConfig.SkillTicks[Mathf.Clamp(_me.Character, 0, 3)] * GameConfig.TICK;
                _udp.SendSkill(_me.FacingDx, _me.FacingDy);
            }
        }

        private void StepGrid(PlayerState p, int dx, int dy)
        {
            int nx = Mathf.Clamp(p.X + dx, 0, GameConfig.MAP_WIDTH  - 1);
            int ny = Mathf.Clamp(p.Y + dy, 0, GameConfig.MAP_HEIGHT - 1);
            if (IsHole(nx, ny)) return;
            p.X = nx;
            p.Y = ny;
        }

        private void ReconcileLocal(int serverX, int serverY, int ackSeq)
        {
            _pendingInputs.RemoveAll(i => i.Seq <= ackSeq);

            if (!_predictOn || !CanMove())
            {
                _me.X = serverX;
                _me.Y = serverY;
                if (!CanMove()) _pendingInputs.Clear();
                DrawLocalPlayer();
                return;
            }

            int beforeX = _me.X, beforeY = _me.Y;

            _me.X = serverX;
            _me.Y = serverY;
            for (int i = 0; i < _pendingInputs.Count; i++)
                StepGrid(_me, _pendingInputs[i].Dx, _pendingInputs[i].Dy);

            if (_me.X != beforeX || _me.Y != beforeY) _corrections++;

            DrawLocalPlayer();
        }

        private void OnApplicationFocus(bool focus)
        {
            Application.targetFrameRate = focus ? 60 : 30;
        }

        private void OnApplicationQuit()
        {
            _network?.Disconnect();
            _udp?.Stop();
        }

        private void OnDestroy()
        {
            _network?.Disconnect();
            _udp?.Stop();
        }
    }
}
