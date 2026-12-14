using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AnimalFighter
{
    /// <summary>클라이언트가 보는 판 단계 (서버 Phase 를 따라감)</summary>
    public enum ClientPhase
    {
        Login,       // 닉네임 적고 접속
        Lobby,       // 대기실 = 캐릭터 선택 화면 (준비)
        Countdown,   // 3초 카운트다운
        Playing,     // 전투 (참가 또는 관전)
        Result,      // 결과
    }

    /// <summary>
    /// ═══════════════════════════════════════════════════
    ///  애니멀 파이터 게임 매니저 (배틀아레나 클라이언트 v5 를 바탕으로)
    ///
    ///  ★ 이 클라이언트는 "보여주기" 와 "의도 보내기" 만 합니다
    ///
    ///    보내는 것   이동 방향 · 발사 방향 · 스킬 · 채팅 · 캐릭터 선택 · 준비
    ///    받는 것     위치 · HP · 총알 · 아이템 · 맞음 · 탈락 · 자기장 · 구멍 · 순위 · 랭킹
    ///
    ///    맞았는지, 몇 데미지인지, 누가 이겼는지는 전부 서버가 정합니다.
    ///    (6주차 서버 권위 — 클라가 정하면 패킷 한 줄로 조작됩니다)
    ///
    ///  ★ 단 하나 클라가 미리 계산하는 것 : 내 캐릭터 이동 (예측 · 6주차)
    ///    서버와 똑같은 규칙(걸음 틱 · 대각선 · 구멍)으로 먼저 움직이고,
    ///    STATE 의 AckSeq 로 맞춰봅니다.
    ///
    ///  파일 나눔
    ///    GameManager.cs       시작 · 매 프레임 · 접속 · 입력 · 예측
    ///    GameManager.Net.cs   서버 패킷 처리 (TCP 사건 · UDP 상태)
    ///    GameManager.View.cs  맵 · 캐릭터 · 총알 · 아이템 · 효과 그리기
    ///    GameManager.UI.cs    화면 UI (대기실 · 결과 · HUD · 채팅)
    /// ═══════════════════════════════════════════════════
    /// </summary>
    public partial class GameManager : MonoBehaviour
    {
        // ── 상태 ──
        private ClientPhase _phase = ClientPhase.Login;
        private PlayerState _me = new PlayerState();

        // ── 네트워크 (3주차 TCP · 5주차 UDP) ──
        private NetworkClient    _network;
        private UdpNetworkClient _udp;
        private int    _myPlayerId;
        private int    _udpToken;
        private string _nickname = "Player";
        private bool   _connecting;
        private float  _helloTimer;

        // ── 대기실 ──
        private int  _selectedChar;
        private bool _ready;

        // ── 판 ──
        private int   _roundNo;
        private float _remainTime;
        private int   _mapKind;
        private bool  _inMatch;           // 이번 판 참가자인가 (아니면 관전)
        private int   _aliveCount;

        // ── 입력 타이머 ──
        private float _moveTimer;
        private float _fireTimer;
        private float _skillTimer;

        // ═══════════════════════════════════════════════
        //  클라이언트 예측 (6주차)
        //
        //   키를 누름 → 화면을 먼저 움직임 (예측) → 서버로 보냄
        //            → STATE 가 오면 맞춰봄 (보정)
        //
        //   예측은 "서버도 같은 결과를 낼 것이다" 라는 가정입니다.
        //   그래서 서버와 같은 규칙으로 계산해야 합니다.
        // ═══════════════════════════════════════════════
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

        // ═══════════════════════════════════════
        // 시작
        // ═══════════════════════════════════════
        private void Start()
        {
            Application.targetFrameRate = 60;
            Application.runInBackground = true;   // 창 두 개를 띄워도 둘 다 돌아가게

            ReadCommandLine();

            // 실행 파일은 1280 x 720 창으로 (한 PC 에서 두 개 띄워 시험하기 좋게)
            //   -screen-width 같은 Unity 기본 인자를 주면 그쪽을 따름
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

        /// <summary>
        /// 실행 인자
        ///   -nick 홍길동    닉네임 미리 채우기
        ///   -ip 192.168.0.5 서버 주소 (기본 127.0.0.1)
        ///   -char 2         캐릭터 미리 고르기 (0 토끼 · 1 곰 · 2 여우 · 3 거북)
        ///   -auto           로그인 화면을 건너뛰고 바로 접속 (시험용)
        /// </summary>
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
            }
        }

        /// <summary>
        /// 기본 닉네임 — 에디터에서는 한 번 정한 이름을 계속,
        /// 빌드한 exe 는 실행할 때마다 새 이름 (같은 PC 에서 두 개 띄울 수 있게)
        /// </summary>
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

        // ═══════════════════════════════════════
        // 접속
        // ═══════════════════════════════════════
        private async void ConnectToServer()
        {
            if (_connecting) return;
            _connecting = true;

            // ★ 재접속이면 이전 연결을 먼저 정리합니다
            //   안 하면 서버에 옛 세션이 유령으로 남습니다.
            _network?.Disconnect();
            _udp?.Stop();
            _udp        = null;
            _myPlayerId = 0;
            ClearWorld();

            SetLoginMessage($"{GameConfig.ServerIp}:{GameConfig.TCP_PORT} 에 접속하는 중...");

            _network = new NetworkClient();
            bool ok = await _network.ConnectAsync(_nickname, _selectedChar);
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

        /// <summary>F5 — 연결을 끊고 처음 화면으로</summary>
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

        // ═══════════════════════════════════════
        // 매 프레임
        // ═══════════════════════════════════════
        private void Update()
        {
            // 서버에서 온 것 먼저
            ProcessServerMessages();   // TCP 사건
            ProcessState();            // UDP 위치 · HP
            ProcessBullets();          // UDP 총알
            ProcessItems();            // UDP 아이템

            FitCamera();               // 창 크기가 바뀌었을 때만 카메라 다시 맞춤
            UpdateView();              // 보간 · 효과 · 깜빡임
            UpdateTimers();
            UpdateHud();

            // 연결이 끊겼으면 처음 화면으로
            if (_phase != ClientPhase.Login && _network != null && !_network.IsConnected && !_connecting)
            {
                BackToLogin("서버와 연결이 끊겼습니다. Enter 로 다시 접속하세요.");
                return;
            }

            // UDP 주소 등록은 2초마다 다시 (UDP 는 사라질 수 있으니까)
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

        // ═══════════════════════════════════════
        // 키 입력
        // ═══════════════════════════════════════
        private void HandleKeys()
        {
            // ── 입력칸에 글자를 치는 중이면 게임 키는 쉰다 ──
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

            // ── 캐릭터 고르기 1~4 ──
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

            // ── 아래는 접속한 뒤 ──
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

            // 대기실 : ← → 로 캐릭터 넘기기 (대기실에서는 걷지 않음 — 캐릭터 선택 화면)
            if (_phase == ClientPhase.Lobby || _phase == ClientPhase.Countdown)
            {
                if (Input.GetKeyDown(KeyCode.LeftArrow)  || Input.GetKeyDown(KeyCode.A)) SelectCharacter((_selectedChar + 3) % 4);
                if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) SelectCharacter((_selectedChar + 1) % 4);
            }

            // 준비 / 준비 취소
            if (Input.GetKeyDown(KeyCode.F)) ToggleReady();

            // 예측 켜기/끄기 (6주차 시연)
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
            _selectedChar = c;
            RefreshCharacterCards();
            if (_phase == ClientPhase.Login) return;

            _ = _network?.SendAsync(new SelectMessage { Character = c });

            // 대기실에서는 카드가 바로 빛나니까 채팅에 안 남김 — 판 중에 바꾼 것만 알려줌
            if (_phase == ClientPhase.Playing || _phase == ClientPhase.Result)
                AddChat($"다음 판 캐릭터 : {GameConfig.CharNames[c]}");
        }

        /// <summary>준비 / 준비 취소 (F 키 · 준비 버튼) — 판에 참가 중일 때는 안 됨</summary>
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

        /// <summary>지금 내 캐릭터가 움직일 수 있나 — 서버 StepPlayers 와 같은 조건</summary>
        private bool CanMove()
        {
            if (_udp == null || !_udp.IsRunning || _myPlayerId == 0) return false;
            if (_phase != ClientPhase.Playing) return false;      // 대기실은 캐릭터 선택 화면 · 결과 화면에서도 안 걸음
            if (!_inMatch || !_me.Alive) return false;
            if (_me.Invincible) return false;     // 거북 껍질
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

            // 바라보는 방향은 바로 바꿉니다 (발사 방향)
            _me.FacingDx = dx;
            _me.FacingDy = dy;

            if (_moveTimer > 0f) return;

            // ── 서버와 같은 걸음 쿨타임 (캐릭터 · 신발 · 대각선) ──
            bool diag = dx != 0 && dy != 0;
            _moveTimer = GameConfig.StepTicksFor(_me.Character, _me.Speed, diag) * GameConfig.TICK;

            // 1. 보내고 번호를 받아둡니다
            int seq = _udp.SendDirection(dx, dy);
            if (seq == 0) return;

            // 2. 아직 확인 안 된 입력으로 적어둡니다
            _pendingInputs.Add(new PendingInput { Seq = seq, Dx = dx, Dy = dy });

            // 3. 예측 : 서버를 기다리지 않고 먼저 움직입니다
            if (_predictOn)
            {
                StepGrid(_me, dx, dy);
                DrawLocalPlayer();
            }
        }

        private void HandleFireAndSkill()
        {
            if (_phase != ClientPhase.Playing || !_inMatch || !_me.Alive || _me.Invincible) return;

            // ── 발사 : Space 를 누르고 있으면 쿨타임마다 ──
            //   쿨타임은 서버도 따로 셉니다. 여기서 빨리 보내도 서버가 버립니다.
            if (Input.GetKey(KeyCode.Space) && _fireTimer <= 0f)
            {
                _fireTimer = GameConfig.FireTicks[Mathf.Clamp(_me.Character, 0, 3)] * GameConfig.TICK + 0.01f;
                int fdx = _me.FacingDx, fdy = _me.FacingDy;
                if (fdx == 0 && fdy == 0) fdx = 1;
                _udp.SendFire(fdx, fdy);
                MuzzleFlash(fdx, fdy);
            }

            // ── 스킬 : Shift ──
            if ((Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift)) && _skillTimer <= 0f)
            {
                _skillTimer = GameConfig.SkillTicks[Mathf.Clamp(_me.Character, 0, 3)] * GameConfig.TICK;
                _udp.SendSkill(_me.FacingDx, _me.FacingDy);
            }
        }

        /// <summary>
        /// 서버와 똑같은 이동 계산 (서버 GameLoop.StepPlayers)
        ///
        ///   맵 밖으로 못 나감 · 구멍으로 못 감
        ///   이 함수와 서버 계산이 달라지는 순간 예측이 틀리기 시작합니다.
        /// </summary>
        private void StepGrid(PlayerState p, int dx, int dy)
        {
            int nx = Mathf.Clamp(p.X + dx, 0, GameConfig.MAP_WIDTH  - 1);
            int ny = Mathf.Clamp(p.Y + dy, 0, GameConfig.MAP_HEIGHT - 1);
            if (IsHole(nx, ny)) return;
            p.X = nx;
            p.Y = ny;
        }

        // ─────────────────────────────────────────
        // 보정 (Server Reconciliation) — 6주차
        //
        //   1. 서버가 처리했다는 입력은 목록에서 지운다
        //   2. 서버가 알려준 좌표를 출발점으로 삼는다      ← 서버가 진실
        //   3. 아직 확인 안 된 입력을 다시 적용한다
        // ─────────────────────────────────────────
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

        /// <summary>
        /// 창이 뒤에 있으면 초당 30프레임으로 — 한 PC 에서 클라이언트 두 개를 띄울 때 CPU 를 덜 씀
        ///   (runInBackground 라 네트워크 처리는 계속 됨)
        /// </summary>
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
