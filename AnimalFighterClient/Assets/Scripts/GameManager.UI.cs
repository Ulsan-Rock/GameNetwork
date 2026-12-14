using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace AnimalFighter
{
    /// <summary>
    /// 화면 UI — 로그인 · 캐릭터 선택(대기실) · 결과 · HUD · 점수판 · 킬 피드 · 채팅
    ///
    /// 전부 코드로 만듭니다 (UIBuilder). 기준 해상도 1280 x 720.
    ///
    ///   ┌──────────────────── 상단 바 (52) ────────────────────┐
    ///   │ 내 정보 │                                  │ 참가자  │
    ///   │ (HUD)   │          맵 (880 x 560)          │ 점수판  │
    ///   │─────────│                                  │─────────│
    ///   │  채팅   │                                  │ 킬 피드 │
    ///   │ 176px   │                                  │ 176px   │
    ///   └──────────────────── 도움말 한 줄 ────────────────────┘
    ///
    ///   맵은 가운데 880px 만 씁니다 (카메라 orthographicSize 9 · 한 칸 40px).
    ///   양쪽 200px 은 UI 자리라서 UI 가 맵을 가리지 않습니다.
    ///   대기실에서는 가운데 + 오른쪽을 캐릭터 선택 화면이 덮고, 왼쪽 채팅은 그대로 씁니다.
    /// </summary>
    public partial class GameManager
    {
        // ── 배치 (px) ──
        private const float SIDE_W = 176f;      // 양쪽 칸 너비
        private const float MARGIN = 12f;
        private const float TOP_H  = 52f;       // 상단 바

        private static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.12f, 0.88f);
        private static readonly Color DarkColor  = new Color(0.03f, 0.04f, 0.08f, 0.9f);
        private static readonly Color Gold       = new Color(1f, 0.85f, 0.3f);
        private static readonly Color Gray       = new Color(0.6f, 0.65f, 0.78f);
        private static readonly Color ReadyGreen = new Color(0.25f, 0.72f, 0.42f);

        // 상단
        private Text _titleText, _timeText, _statusText, _aliveText, _bannerText, _helpText;
        private float _bannerTimer;

        // 왼쪽 : 내 정보 (HUD)
        private GameObject _hudRoot;
        private Text  _hudName, _hudRole, _hudHp, _hudSkill, _hudBuff, _predictText;
        private Image _hudHpBar, _hudSkillBar, _hudPortrait;
        private int   _hudPortraitChar = -1;
        private readonly int[] _hudKeys = { int.MinValue, int.MinValue, int.MinValue, int.MinValue, int.MinValue,
                                            int.MinValue, int.MinValue, int.MinValue, int.MinValue };   // 글자를 마지막으로 바꿀 때의 값
        private string _hudNick;
        private readonly float[] _buffUntil = new float[4];

        // 왼쪽 : 채팅
        private GameObject _chatRoot;
        private Text _chatLogText;
        private InputField _chatInput;
        private readonly List<string> _chatLines = new List<string>();
        private const int CHAT_LINES = 16;

        // 오른쪽 : 점수판 · 킬 피드
        private GameObject _scoreRoot;
        private Text _scoreEmpty, _feedText;
        private readonly List<string[]> _scoreRows = new List<string[]>();
        private readonly List<string>   _feedLines = new List<string>();

        private class ScoreRow
        {
            public GameObject Root;
            public Image Portrait, HpBar;
            public Text  Name, Kills, Hp;
        }
        private readonly ScoreRow[] _scoreUi = new ScoreRow[GameConfig.MAX_PLAYERS];

        // 가운데 : 로그인
        private GameObject _loginPanel;
        private Text _loginMsg;
        private InputField _nickInput;

        // 가운데 : 캐릭터 선택 (대기실)
        private GameObject _lobbyPanel;
        private Text _lobbyMap, _lobbyMapDesc, _lobbyHeader, _lobbyStatus, _readyLabel;
        private Image _readyButtonImage;
        private Button _readyButton;

        private class PickCard
        {
            public Image Frame, Inner;
            public Text  Name, PickedBy;
        }
        private readonly PickCard[] _pickCards = new PickCard[4];

        private class LobbyRow
        {
            public GameObject Root;
            public Image Portrait;
            public Text  Name, State;
        }
        private const int LOBBY_ROWS = 6;
        private readonly LobbyRow[] _lobbyRows = new LobbyRow[LOBBY_ROWS];

        // 가운데 : 결과
        private GameObject _resultPanel;
        private Text _resultTitle, _resultRank, _resultHint;
        private float _resultNextIn;

        private class ResultRow
        {
            public GameObject Root;
            public Image Back, Portrait;
            public Text  Rank, Name, Sub, Kills, Hp, Points;
        }
        private readonly ResultRow[] _resultUi = new ResultRow[GameConfig.MAX_PLAYERS];

        // 맞았을 때 화면 붉게
        private Image _damageOverlay;
        private CanvasScaler _scaler;

        // ─────────────────────────────────────────
        // 작은 도우미 — 앵커 하나(anchorMin = anchorMax)로 붙이는 경우가 대부분이라
        // ─────────────────────────────────────────
        private static readonly Vector2 TL = new Vector2(0, 1), TR = new Vector2(1, 1), TC = new Vector2(0.5f, 1);
        private static readonly Vector2 BL = new Vector2(0, 0), BR = new Vector2(1, 0), BC = new Vector2(0.5f, 0);
        private static readonly Vector2 CC = new Vector2(0.5f, 0.5f), ML = new Vector2(0, 0.5f), MR = new Vector2(1, 0.5f);

        private static Text Txt(Transform parent, string name, string text, int size, Color color,
                                Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 box,
                                TextAnchor align = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
            => UIBuilder.CreateText(parent, name, text, size, color, anchor, anchor, pivot, pos, box, align, style);

        private static Image Pnl(Transform parent, string name, Color color, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 box)
        {
            Image img = UIBuilder.CreatePanel(parent, name, color, anchor, anchor, pivot, pos, box);
            img.raycastTarget = false;
            return img;
        }

        /// <summary>칸보다 긴 글자(긴 닉네임)는 한 줄만 보이고 나머지는 잘림 — 옆 칸을 침범하지 않게</summary>
        private static Text Clip(Text t)
        {
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow   = VerticalWrapMode.Truncate;
            return t;
        }

        /// <summary>가로 · 세로로 꽉 채우는 패널 (부모 가장자리에서 left · right · top · bottom 만큼 띄움)</summary>
        private static Image Stretch(Transform parent, string name, Color color, float left, float right, float top, float bottom)
        {
            Image img = UIBuilder.CreatePanel(parent, name, color, Vector2.zero, Vector2.one, CC, Vector2.zero, Vector2.zero);
            img.rectTransform.offsetMin = new Vector2(left, bottom);
            img.rectTransform.offsetMax = new Vector2(-right, -top);
            return img;
        }

        /// <summary>캐릭터 얼굴 — 도트 그림이 없으면 캐릭터 색 네모</summary>
        private static Image Portrait(Transform parent, string name, int ch, Vector2 anchor, Vector2 pivot, Vector2 pos, float size)
        {
            Image img = UIBuilder.CreateImage(parent, name, null, anchor, anchor, pivot, pos, new Vector2(size, size));
            SetPortrait(img, ch, false);
            return img;
        }

        private static void SetPortrait(Image img, int ch, bool dead)
        {
            if (img == null) return;
            ch = Mathf.Clamp(ch, 0, 3);
            Sprite s = PixelArt.Available ? (dead ? PixelArt.Get("char_ghost") : PixelArt.Portrait(ch)) : null;
            img.enabled = true;
            img.sprite  = s;
            img.color   = s != null ? (dead ? new Color(1f, 1f, 1f, 0.7f) : Color.white)
                                    : (dead ? new Color(0.35f, 0.38f, 0.45f) : GameConfig.CharColors[ch]);
        }

        // ─────────────────────────────────────────
        // 만들기
        // ─────────────────────────────────────────
        private void BuildUI()
        {
            Canvas canvas = UIBuilder.CreateCanvas("GameCanvas");
            _scaler = canvas.GetComponent<CanvasScaler>();
            _fitW = 0;           // UI 비율 기준이 생겼으니 카메라도 다시 맞춤
            FitCamera();
            Transform root = canvas.transform;
            UIBuilder.EnsureEventSystem();

            _damageOverlay = Stretch(root, "DamageOverlay", new Color(1f, 0.1f, 0.1f, 0f), 0, 0, 0, 0);
            _damageOverlay.raycastTarget = false;

            BuildTopBar(root);
            BuildHud(root);
            BuildChat(root);
            BuildScoreBoard(root);

            _helpText = Txt(root, "Help", "", 13, new Color(0.55f, 0.6f, 0.75f),
                BC, BC, new Vector2(0, 8), new Vector2(880, 20), TextAnchor.MiddleCenter);

            BuildLoginPanel(root);
            BuildLobbyPanel(root);
            BuildResultPanel(root);

            // 배너는 패널들 위에
            _bannerText = Txt(root, "Banner", "", 40, Color.white,
                CC, CC, new Vector2(0, 170), new Vector2(880, 60), TextAnchor.MiddleCenter, FontStyle.Bold);
            _bannerText.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.85f);
            _bannerText.raycastTarget = false;

            UpdateHud();
        }

        private void BuildTopBar(Transform root)
        {
            Image bar = UIBuilder.CreatePanel(root, "TopBar", new Color(0.07f, 0.09f, 0.16f, 0.96f),
                new Vector2(0, 1), new Vector2(1, 1), TC, Vector2.zero, new Vector2(0, TOP_H));
            bar.raycastTarget = false;

            _titleText = Txt(bar.transform, "Title", "애니멀 파이터", 20, new Color(1f, 0.9f, 0.55f),
                ML, ML, new Vector2(16, 0), new Vector2(420, 30), TextAnchor.MiddleLeft, FontStyle.Bold);
            _timeText = Txt(bar.transform, "Time", "", 32, Color.white,
                CC, CC, Vector2.zero, new Vector2(120, 44), TextAnchor.MiddleCenter, FontStyle.Bold);
            _aliveText = Txt(bar.transform, "Alive", "", 16, new Color(0.75f, 0.8f, 0.95f),
                CC, ML, new Vector2(70, 0), new Vector2(160, 28), TextAnchor.MiddleLeft);
            _statusText = Txt(bar.transform, "Status", "● 서버 미연결", 15, new Color(0.98f, 0.45f, 0.45f),
                MR, MR, new Vector2(-16, 0), new Vector2(380, 28), TextAnchor.MiddleRight);
        }

        /// <summary>왼쪽 위 — 내 캐릭터 · HP · 스킬 · 버프</summary>
        private void BuildHud(Transform root)
        {
            Image hud = Pnl(root, "Hud", PanelColor, TL, TL, new Vector2(MARGIN, -(TOP_H + MARGIN)), new Vector2(SIDE_W, 156));
            _hudRoot = hud.gameObject;
            Transform t = hud.transform;

            _hudPortrait = Portrait(t, "Portrait", 0, TL, TL, new Vector2(8, -8), 48);
            _hudName = Clip(Txt(t, "Name", "", 16, Color.white, TL, TL, new Vector2(62, -10), new Vector2(108, 22),
                TextAnchor.MiddleLeft, FontStyle.Bold));
            _hudRole = Txt(t, "Role", "", 12, Gray, TL, TL, new Vector2(62, -34), new Vector2(108, 18));

            _hudHpBar = UIBuilder.CreateBar(t, "HpBar", new Color(0, 0, 0, 0.6f), new Color(0.3f, 0.9f, 0.4f),
                TL, TL, TL, new Vector2(8, -66), new Vector2(160, 16));
            _hudHp = Txt(t, "HpText", "", 12, Color.white, TL, TL, new Vector2(8, -66), new Vector2(160, 16),
                TextAnchor.MiddleCenter, FontStyle.Bold);
            _hudHp.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);

            _hudSkillBar = UIBuilder.CreateBar(t, "SkillBar", new Color(0, 0, 0, 0.6f), new Color(0.55f, 0.7f, 1f),
                TL, TL, TL, new Vector2(8, -88), new Vector2(160, 8));
            _hudSkill = Txt(t, "SkillText", "", 12, new Color(0.75f, 0.85f, 1f), TL, TL, new Vector2(8, -98), new Vector2(160, 18));

            _hudBuff = Txt(t, "Buff", "", 12, new Color(1f, 0.85f, 0.5f), TL, TL, new Vector2(8, -116), new Vector2(160, 18));
            _hudBuff.horizontalOverflow = HorizontalWrapMode.Wrap;
            _predictText = Txt(t, "Predict", "", 11, new Color(0.55f, 0.85f, 0.98f), TL, TL, new Vector2(8, -136), new Vector2(160, 16));
        }

        /// <summary>왼쪽 아래 — 채팅 (HUD 아래부터 화면 아래까지)</summary>
        private void BuildChat(Transform root)
        {
            float top = TOP_H + MARGIN + 156 + 10;     // HUD 아래
            float bottom = 36;                          // 도움말 위
            Image chat = Pnl(root, "Chat", new Color(0.05f, 0.06f, 0.12f, 0.7f), BL, BL,
                new Vector2(MARGIN, bottom), new Vector2(SIDE_W, 720 - top - bottom));
            _chatRoot = chat.gameObject;
            Transform t = chat.transform;

            Txt(t, "Header", "채팅", 12, Gray, TL, TL, new Vector2(8, -4), new Vector2(160, 18));
            _chatLogText = Txt(t, "Log", "", 13, new Color(0.85f, 0.88f, 0.96f), BL, BL,
                new Vector2(8, 40), new Vector2(160, 720 - top - bottom - 66), TextAnchor.LowerLeft);
            _chatLogText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _chatLogText.verticalOverflow   = VerticalWrapMode.Truncate;

            _chatInput = UIBuilder.CreateInputField(t, "ChatInput", "Enter 로 채팅", 13,
                BL, BL, BL, new Vector2(6, 6), new Vector2(164, 28));
            _chatInput.onEndEdit.AddListener(OnChatSubmit);
        }

        /// <summary>오른쪽 — 참가자 점수판 + 킬 피드</summary>
        private void BuildScoreBoard(Transform root)
        {
            Image board = Pnl(root, "Score", PanelColor, TR, TR, new Vector2(-MARGIN, -(TOP_H + MARGIN)), new Vector2(SIDE_W, 34 + 4 * 48));
            _scoreRoot = board.gameObject;
            Transform t = board.transform;

            Txt(t, "Header", "참가자", 13, Gray, TL, TL, new Vector2(8, -6), new Vector2(160, 20));
            _scoreEmpty = Txt(t, "Empty", "판이 시작되면\n참가자가 보입니다", 13, Gray, TL, TL,
                new Vector2(8, -40), new Vector2(160, 60), TextAnchor.UpperLeft);

            for (int i = 0; i < _scoreUi.Length; i++)
            {
                float y = -30 - i * 48;
                var r = new ScoreRow();
                Image row = Pnl(t, $"Row{i}", new Color(0, 0, 0, 0), TL, TL, new Vector2(0, y), new Vector2(SIDE_W, 46));
                r.Root = row.gameObject;
                r.Portrait = Portrait(row.transform, "Face", 0, TL, TL, new Vector2(6, -6), 34);
                r.Name  = Clip(Txt(row.transform, "Name", "", 13, Color.white, TL, TL, new Vector2(46, -4), new Vector2(92, 18)));
                r.Kills = Txt(row.transform, "Kills", "", 12, Gray, TR, TR, new Vector2(-6, -4), new Vector2(40, 18), TextAnchor.MiddleRight);
                r.HpBar = UIBuilder.CreateBar(row.transform, "Hp", new Color(0, 0, 0, 0.6f), new Color(0.3f, 0.9f, 0.4f),
                    TL, TL, TL, new Vector2(46, -26), new Vector2(124, 12));
                r.Hp = Txt(row.transform, "HpText", "", 10, Color.white, TL, TL, new Vector2(46, -26), new Vector2(124, 12),
                    TextAnchor.MiddleCenter, FontStyle.Bold);
                r.Hp.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);
                r.Root.SetActive(false);
                _scoreUi[i] = r;
            }

            _feedText = Txt(root, "Feed", "", 13, new Color(0.95f, 0.9f, 0.9f), TR, TR,
                new Vector2(-MARGIN - 4, -(TOP_H + MARGIN + 34 + 4 * 48 + 12)), new Vector2(SIDE_W - 8, 200), TextAnchor.UpperRight);
            _feedText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _feedText.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);
        }

        // ─────────────────────────────────────────
        // 로그인 — 닉네임만 (캐릭터는 다음 화면에서)
        // ─────────────────────────────────────────
        private void BuildLoginPanel(Transform root)
        {
            Image p = Pnl(root, "LoginPanel", new Color(0.04f, 0.05f, 0.11f, 0.95f), CC, CC, new Vector2(0, -10), new Vector2(560, 430));
            p.raycastTarget = true;
            _loginPanel = p.gameObject;
            Transform t = p.transform;

            Txt(t, "Title", "애니멀 파이터", 44, new Color(1f, 0.9f, 0.55f), TC, TC, new Vector2(0, -26), new Vector2(520, 56),
                TextAnchor.MiddleCenter, FontStyle.Bold);
            Txt(t, "Sub", "탑뷰 2D 배틀로얄 · 2~4명 · 60초 · 마지막까지 살아남기", 15, Gray, TC, TC,
                new Vector2(0, -86), new Vector2(520, 22), TextAnchor.MiddleCenter);

            for (int i = 0; i < 4; i++)
                Portrait(t, $"Face{i}", i, TC, TC, new Vector2(-126 + i * 84, -122), 64);

            Txt(t, "NickLabel", "닉네임", 14, Gray, TC, TC, new Vector2(0, -204), new Vector2(360, 20), TextAnchor.MiddleCenter);
            _nickInput = UIBuilder.CreateInputField(t, "Nick", "닉네임 (최대 20자)", 20, TC, TC, TC,
                new Vector2(0, -228), new Vector2(360, 42));
            _nickInput.characterLimit = 20;
            _nickInput.onEndEdit.AddListener(_ =>
            {
                if (Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter)) SubmitLogin();
            });

            Button enter = UIBuilder.CreateButton(t, "Enter", "입장", 20, ReadyGreen, TC, TC, TC,
                new Vector2(0, -286), new Vector2(200, 46), out _);
            enter.onClick.AddListener(SubmitLogin);

            _loginMsg = Txt(t, "Msg", "", 14, new Color(1f, 0.85f, 0.5f), TC, TC, new Vector2(0, -344), new Vector2(520, 44),
                TextAnchor.MiddleCenter);
            _loginMsg.horizontalOverflow = HorizontalWrapMode.Wrap;

            Txt(t, "Foot", "캐릭터는 입장한 뒤 고릅니다", 12, new Color(0.45f, 0.5f, 0.62f), BC, BC,
                new Vector2(0, 12), new Vector2(520, 18), TextAnchor.MiddleCenter);
        }

        // ─────────────────────────────────────────
        // 캐릭터 선택 (대기실)
        //
        //   ┌ 캐릭터 선택 ─────────────────────── 다음 맵 ┐
        //   │ [토끼] [곰] [여우] [거북]   ← 카드 4장        │
        //   │ 대기실 참가자 (준비/대기)   │  상태 · 준비 버튼 │
        //   └──────────────────────────────────────────────┘
        // ─────────────────────────────────────────
        private void BuildLobbyPanel(Transform root)
        {
            // 왼쪽 채팅 칸만 남기고 덮음
            Image p = Stretch(root, "LobbyPanel", new Color(0.04f, 0.05f, 0.11f, 1f),
                MARGIN + SIDE_W + MARGIN, MARGIN, TOP_H + MARGIN, 36);
            _lobbyPanel = p.gameObject;
            Transform t = p.transform;

            Txt(t, "Title", "캐릭터 선택", 26, new Color(1f, 0.9f, 0.55f), TL, TL, new Vector2(24, -14), new Vector2(400, 36),
                TextAnchor.MiddleLeft, FontStyle.Bold);
            Txt(t, "Hint", "카드를 누르거나  ← →  /  1~4", 13, Gray, TL, TL, new Vector2(24, -50), new Vector2(400, 20));
            _lobbyMap = Txt(t, "Map", "", 18, Color.white, TR, TR, new Vector2(-24, -16), new Vector2(520, 28),
                TextAnchor.MiddleRight, FontStyle.Bold);
            _lobbyMapDesc = Txt(t, "MapDesc", "", 13, Gray, TR, TR, new Vector2(-24, -48), new Vector2(520, 20), TextAnchor.MiddleRight);

            // 카드 4장 — 246 x 300, 사이 12
            for (int i = 0; i < 4; i++)
                _pickCards[i] = BuildPickCard(t, i, new Vector2(24 + i * 258, -82));

            // 아래 왼쪽 : 참가자
            Image players = Pnl(t, "Players", DarkColor, TL, TL, new Vector2(24, -396), new Vector2(612, 196));
            _lobbyHeader = Txt(players.transform, "Header", "대기실", 15, Color.white, TL, TL, new Vector2(12, -8), new Vector2(588, 22),
                TextAnchor.MiddleLeft, FontStyle.Bold);
            for (int i = 0; i < LOBBY_ROWS; i++)
            {
                float x = 8 + (i / 3) * 304, y = -40 - (i % 3) * 50;
                var r = new LobbyRow();
                Image row = Pnl(players.transform, $"Row{i}", new Color(1, 1, 1, 0.04f), TL, TL, new Vector2(x, y), new Vector2(296, 44));
                r.Root = row.gameObject;
                r.Portrait = Portrait(row.transform, "Face", 0, ML, ML, new Vector2(6, 0), 34);
                r.Name  = Clip(Txt(row.transform, "Name", "", 14, Color.white, ML, ML, new Vector2(48, 0), new Vector2(170, 22)));
                r.State = Txt(row.transform, "State", "", 13, Gray, MR, MR, new Vector2(-10, 0), new Vector2(70, 22),
                    TextAnchor.MiddleRight, FontStyle.Bold);
                r.Root.SetActive(false);
                _lobbyRows[i] = r;
            }

            // 아래 오른쪽 : 상태 + 준비 버튼
            Image ready = Pnl(t, "ReadyBox", DarkColor, TR, TR, new Vector2(-24, -396), new Vector2(396, 196));
            _lobbyStatus = Txt(ready.transform, "Status", "대기실 정보를 받는 중...", 16, new Color(0.8f, 0.88f, 1f), TC, TC,
                new Vector2(0, -10), new Vector2(370, 48), TextAnchor.MiddleCenter);
            _lobbyStatus.horizontalOverflow = HorizontalWrapMode.Wrap;
            _readyButton = UIBuilder.CreateButton(ready.transform, "Ready", "준비  (F)", 24, ReadyGreen, TC, TC, TC,
                new Vector2(0, -66), new Vector2(300, 70), out _readyLabel);
            _readyButtonImage = _readyButton.targetGraphic as Image;
            _readyButton.onClick.AddListener(ToggleReady);
            Txt(ready.transform, "Foot", "Enter 채팅 · F5 다시 접속 · ESC 종료", 12, new Color(0.45f, 0.5f, 0.62f), BC, BC,
                new Vector2(0, 12), new Vector2(370, 18), TextAnchor.MiddleCenter);

            _lobbyPanel.SetActive(false);
        }

        private PickCard BuildPickCard(Transform parent, int i, Vector2 pos)
        {
            var c = new PickCard();

            // 테두리(Frame) 안에 카드(Inner) — 고르면 테두리가 금색
            c.Frame = UIBuilder.CreatePanel(parent, $"Card{i}", new Color(0.2f, 0.23f, 0.34f), TL, TL, TL, pos, new Vector2(246, 300));
            Transform f = c.Frame.transform;
            c.Inner = Stretch(f, "Inner", new Color(0.1f, 0.12f, 0.2f), 3, 3, 3, 3);
            c.Inner.raycastTarget = false;
            Transform t = c.Inner.transform;

            Txt(t, "Key", $"{i + 1}", 14, new Color(0.45f, 0.5f, 0.62f), TL, TL, new Vector2(10, -6), new Vector2(20, 20), TextAnchor.MiddleLeft, FontStyle.Bold);
            c.PickedBy = Clip(Txt(t, "PickedBy", "", 11, Gray, TR, TR, new Vector2(-8, -6), new Vector2(150, 18), TextAnchor.MiddleRight));

            Portrait(t, "Face", i, TC, TC, new Vector2(0, -14), 96);
            c.Name = Txt(t, "Name", GameConfig.CharNames[i], 22, Color.white, TC, TC, new Vector2(0, -112), new Vector2(220, 30),
                TextAnchor.MiddleCenter, FontStyle.Bold);
            Txt(t, "Role", GameConfig.CharRoles[i], 13, GameConfig.CharColors[i], TC, TC, new Vector2(0, -140), new Vector2(220, 18),
                TextAnchor.MiddleCenter);

            // 능력치 막대 — 가장 높은 캐릭터를 꽉 찬 막대로
            float maxHp = 0, maxSpd = 0, maxDps = 0;
            for (int k = 0; k < 4; k++)
            {
                maxHp  = Mathf.Max(maxHp,  GameConfig.Toughness(k));
                maxSpd = Mathf.Max(maxSpd, GameConfig.CellsPerSec(k));
                maxDps = Mathf.Max(maxDps, GameConfig.Dps(k));
            }
            string hpText = GameConfig.CharReduce[i] > 0 ? $"{GameConfig.CharHp[i]} -{GameConfig.CharReduce[i]}%" : $"{GameConfig.CharHp[i]}";
            StatBar(t, "체력", GameConfig.Toughness(i) / maxHp, hpText, -164, new Color(0.35f, 0.85f, 0.45f));
            StatBar(t, "속도", GameConfig.CellsPerSec(i) / maxSpd, $"{GameConfig.CellsPerSec(i):0.#}칸/s", -184, new Color(0.45f, 0.75f, 1f));
            StatBar(t, "공격", GameConfig.Dps(i) / maxDps, $"{GameConfig.Dps(i):0}/s", -204, new Color(1f, 0.55f, 0.4f));

            // 스킬
            Image skill = Pnl(t, "Skill", new Color(0, 0, 0, 0.35f), TL, TL, new Vector2(8, -228), new Vector2(224, 58));
            float cd = GameConfig.SkillTicks[i] * GameConfig.TICK;
            Txt(skill.transform, "Name", $"Shift  {GameConfig.SkillNames[i]}  <color=#8a93a8>· {cd:0}초</color>", 13,
                new Color(0.75f, 0.85f, 1f), TL, TL, new Vector2(8, -4), new Vector2(210, 18), TextAnchor.MiddleLeft, FontStyle.Bold);
            Text desc = Txt(skill.transform, "Desc", GameConfig.SkillDesc[i], 12, new Color(0.82f, 0.86f, 0.95f), TL, TL,
                new Vector2(8, -24), new Vector2(210, 32), TextAnchor.UpperLeft);
            desc.horizontalOverflow = HorizontalWrapMode.Wrap;

            int index = i;
            Button btn = c.Frame.gameObject.AddComponent<Button>();
            btn.targetGraphic = c.Frame;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => SelectCharacter(index));
            return c;
        }

        private static void StatBar(Transform t, string label, float ratio, string value, float y, Color color)
        {
            Txt(t, label, label, 12, Gray, TL, TL, new Vector2(12, y), new Vector2(36, 16));
            Image fill = UIBuilder.CreateBar(t, label + "Bar", new Color(0, 0, 0, 0.5f), color, TL, TL, TL,
                new Vector2(50, y - 4), new Vector2(110, 8));
            UIBuilder.SetBar(fill, ratio);
            Txt(t, label + "Value", value, 12, Color.white, TL, TL, new Vector2(164, y), new Vector2(70, 16), TextAnchor.MiddleRight);
        }

        // ─────────────────────────────────────────
        // 결과 — 맵 자리(가운데 880px)를 덮음
        // ─────────────────────────────────────────
        private void BuildResultPanel(Transform root)
        {
            Image p = Pnl(root, "ResultPanel", new Color(0.04f, 0.05f, 0.11f, 1f), CC, CC, new Vector2(0, -12), new Vector2(860, 420));
            _resultPanel = p.gameObject;
            Transform t = p.transform;

            _resultTitle = Txt(t, "Title", "", 28, new Color(1f, 0.9f, 0.55f), TC, TC, new Vector2(0, -16), new Vector2(800, 40),
                TextAnchor.MiddleCenter, FontStyle.Bold);

            // 머리줄
            Color head = new Color(0.5f, 0.55f, 0.68f);
            Txt(t, "HRank", "순위", 13, head, TL, TL, new Vector2(28, -74), new Vector2(50, 18));
            Txt(t, "HName", "이름", 13, head, TL, TL, new Vector2(132, -74), new Vector2(150, 18));
            Txt(t, "HKills", "킬", 13, head, TL, TL, new Vector2(340, -74), new Vector2(50, 18), TextAnchor.MiddleCenter);
            Txt(t, "HHp", "HP", 13, head, TL, TL, new Vector2(400, -74), new Vector2(60, 18), TextAnchor.MiddleCenter);
            Txt(t, "HPts", "포인트", 13, head, TL, TL, new Vector2(470, -74), new Vector2(60, 18), TextAnchor.MiddleCenter);

            for (int i = 0; i < _resultUi.Length; i++)
            {
                float y = -96 - i * 64;
                var r = new ResultRow();
                r.Back = Pnl(t, $"Row{i}", new Color(1, 1, 1, 0.04f), TL, TL, new Vector2(16, y), new Vector2(524, 58));
                r.Root = r.Back.gameObject;
                Transform rt = r.Back.transform;
                r.Rank     = Txt(rt, "Rank", "", 26, Color.white, ML, ML, new Vector2(10, 0), new Vector2(54, 40), TextAnchor.MiddleCenter, FontStyle.Bold);
                r.Portrait = Portrait(rt, "Face", 0, ML, ML, new Vector2(68, 0), 44);
                r.Name     = Clip(Txt(rt, "Name", "", 17, Color.white, ML, ML, new Vector2(118, 9), new Vector2(200, 22), TextAnchor.MiddleLeft, FontStyle.Bold));
                r.Sub      = Txt(rt, "Sub", "", 12, Gray, ML, ML, new Vector2(118, -12), new Vector2(200, 18));
                r.Kills    = Txt(rt, "Kills", "", 18, Color.white, ML, ML, new Vector2(324, 0), new Vector2(50, 30), TextAnchor.MiddleCenter);
                r.Hp       = Txt(rt, "Hp", "", 16, Color.white, ML, ML, new Vector2(384, 0), new Vector2(60, 30), TextAnchor.MiddleCenter);
                r.Points   = Txt(rt, "Pts", "", 18, new Color(0.49f, 1f, 0.6f), ML, ML, new Vector2(454, 0), new Vector2(60, 30), TextAnchor.MiddleCenter, FontStyle.Bold);
                r.Root.SetActive(false);
                _resultUi[i] = r;
            }

            Image rank = Pnl(t, "RankBox", DarkColor, TR, TR, new Vector2(-16, -70), new Vector2(288, 276));
            _resultRank = Txt(rank.transform, "Rank", "", 14, new Color(0.85f, 0.9f, 1f), TL, TL, new Vector2(14, -12),
                new Vector2(260, 252), TextAnchor.UpperLeft);
            _resultRank.horizontalOverflow = HorizontalWrapMode.Wrap;

            _resultHint = Txt(t, "Hint", "", 15, Gray, BC, BC, new Vector2(0, 18), new Vector2(800, 24), TextAnchor.MiddleCenter);

            _resultPanel.SetActive(false);
        }

        // ─────────────────────────────────────────
        // 로그인
        // ─────────────────────────────────────────
        private void ShowLogin(string message)
        {
            _phase = ClientPhase.Login;
            _inMatch = false;
            _loginPanel.SetActive(true);
            _lobbyPanel.SetActive(false);
            _resultPanel.SetActive(false);
            _nickInput.text = _nickname;
            SetLoginMessage(message);
            _nickInput.Select();
            _nickInput.ActivateInputField();
        }

        private void SetLoginMessage(string m) { if (_loginMsg != null) _loginMsg.text = m; }

        private void SubmitLogin()
        {
            if (_phase != ClientPhase.Login || _connecting) return;
            string nick = (_nickInput.text ?? "").Trim();
            if (nick.Length == 0) { SetLoginMessage("닉네임을 적어 주세요"); return; }
            _nickname = nick;
            _nickInput.DeactivateInputField();
            ConnectToServer();
        }

        // ─────────────────────────────────────────
        // 캐릭터 선택 (대기실)
        // ─────────────────────────────────────────
        private void ShowLobbyPanel()
        {
            _loginPanel.SetActive(false);
            _resultPanel.SetActive(false);
            _lobbyPanel.SetActive(true);
            RefreshCharacterCards();
        }

        /// <summary>LOBBY 패킷 — rows : id,닉,캐릭터,준비</summary>
        private void UpdateLobbyPanel(List<string[]> rows, int countdown, int autoStart, int need, string mapName, string message)
        {
            if (_phase != ClientPhase.Lobby && _phase != ClientPhase.Countdown) return;
            if (!_lobbyPanel.activeSelf) ShowLobbyPanel();

            int mk = Mathf.Clamp(_mapKind, 0, 2);
            _lobbyMap.text = $"다음 맵  <color=#ffe58a>{mapName}</color>";
            _lobbyMapDesc.text = GameConfig.MapDesc[mk];

            // 참가자 목록 — 6칸이 넘으면 마지막 칸은 "외 n명"
            int readyCount = 0;
            foreach (var f in rows) if (f[3] == "1") readyCount++;

            bool overflow = rows.Count > LOBBY_ROWS;
            int shown = overflow ? LOBBY_ROWS - 1 : rows.Count;
            for (int i = 0; i < LOBBY_ROWS; i++)
            {
                LobbyRow r = _lobbyRows[i];
                if (i < shown)
                {
                    string[] f = rows[i];
                    int.TryParse(f[2], out int ch);
                    bool me = int.TryParse(f[0], out int id) && id == _myPlayerId;
                    bool ready = f[3] == "1";
                    r.Root.SetActive(true);
                    SetPortrait(r.Portrait, ch, false);
                    r.Name.text   = me ? $"<color=#ffe94d>{Escape(f[1])}</color>  <color=#8a93a8>나</color>" : Escape(f[1]);
                    r.State.text  = ready ? "준비" : "대기";
                    r.State.color = ready ? new Color(0.49f, 1f, 0.6f) : Gray;
                }
                else if (i == shown && overflow)
                {
                    r.Root.SetActive(true);
                    r.Portrait.enabled = false;
                    r.Name.text  = $"<color=#8a93a8>외 {rows.Count - shown}명</color>";
                    r.State.text = "";
                }
                else r.Root.SetActive(false);
            }

            _lobbyHeader.text = $"대기실  {rows.Count}명 · 준비 {readyCount}명" +
                                (rows.Count > GameConfig.MAX_PLAYERS ? $"  <color=#8a93a8>(한 판 {GameConfig.MAX_PLAYERS}명 · 준비한 사람 먼저)</color>" : "");

            // 카드 위 "누가 골랐나"
            for (int c = 0; c < 4; c++)
            {
                var names = new List<string>();
                foreach (var f in rows)
                {
                    if (int.TryParse(f[0], out int id) && id == _myPlayerId) continue;
                    if (int.TryParse(f[2], out int ch) && ch == c) names.Add(Escape(f[1]));
                }
                _pickCards[c].PickedBy.text = names.Count == 0 ? "" : names.Count == 1 ? names[0] : $"{names[0]} 외 {names.Count - 1}";
            }

            // 상태 한 줄
            if (countdown > 0)
                _lobbyStatus.text = $"<size=30><b>{countdown}</b></size>\n곧 시작합니다!";
            else if (rows.Count < need)
                _lobbyStatus.text = $"{need}명이 모이면 시작할 수 있어요\n<color=#8a93a8>지금 {rows.Count}명</color>";
            else if (autoStart > 0)
                _lobbyStatus.text = $"모두 준비하면 바로 시작\n<color=#8a93a8>{autoStart}초 뒤 자동 시작</color>";
            else
                _lobbyStatus.text = "모두 준비하면 바로 시작";

            RefreshReadyButton(countdown);
        }

        private void RefreshReadyButton(int countdown = 0)
        {
            if (_readyButton == null) return;
            if (countdown > 0 || _phase == ClientPhase.Countdown)
            {
                _readyLabel.text = "곧 시작!";
                _readyButtonImage.color = new Color(0.75f, 0.6f, 0.2f);
                return;
            }
            _readyLabel.text = _ready ? "준비 취소  (F)" : "준비  (F)";
            _readyButtonImage.color = _ready ? new Color(0.3f, 0.33f, 0.42f) : ReadyGreen;
        }

        private void RefreshCharacterCards()
        {
            for (int i = 0; i < 4; i++)
            {
                PickCard c = _pickCards[i];
                if (c == null) continue;
                bool on = i == _selectedChar;
                c.Frame.color = on ? Gold : new Color(0.2f, 0.23f, 0.34f);
                c.Inner.color = on ? new Color(0.2f, 0.18f, 0.1f) : new Color(0.1f, 0.12f, 0.2f);
                c.Name.color  = on ? Gold : Color.white;
            }
        }

        private void HideCenterPanels()
        {
            _loginPanel.SetActive(false);
            _lobbyPanel.SetActive(false);
            _resultPanel.SetActive(false);
        }

        // ─────────────────────────────────────────
        // 결과 — 순위는 서버가 정해서 보냅니다 (8주차)
        //   rows : 순위,id,닉,캐릭터,킬,HP,포인트,생존
        // ─────────────────────────────────────────
        private void ShowResultPanel(int roundNo, List<string[]> rows)
        {
            _lobbyPanel.SetActive(false);
            _resultPanel.SetActive(true);
            // 제목에 승자까지 — 배너를 따로 띄우면 결과 표와 겹침
            string title = $"{roundNo}판 결과 · {GameConfig.MapNames[Mathf.Clamp(_mapKind, 0, 2)]}";
            if (rows.Count > 0)
            {
                bool iWon = int.TryParse(rows[0][1], out int winner) && winner == _myPlayerId;
                title += iWon ? "  ·  <color=#ffe94d>승리!</color>" : $"  ·  {Escape(rows[0][2])} 승리";
            }
            _resultTitle.text = title;
            _bannerTimer = 0f;
            _bannerText.text = "";

            for (int i = 0; i < _resultUi.Length; i++)
            {
                ResultRow r = _resultUi[i];
                r.Root.SetActive(i < rows.Count);
                if (i >= rows.Count) continue;

                string[] f = rows[i];
                int.TryParse(f[3], out int ch);
                ch = Mathf.Clamp(ch, 0, 3);
                bool me = int.TryParse(f[1], out int id) && id == _myPlayerId;
                bool alive = f[7] == "1";

                r.Back.color = me ? new Color(1f, 0.85f, 0.3f, 0.16f) : new Color(1, 1, 1, 0.04f);
                r.Rank.text  = f[0];
                r.Rank.color = f[0] == "1" ? Gold : Color.white;
                SetPortrait(r.Portrait, ch, false);
                r.Name.text  = me ? $"{Escape(f[2])} <color=#8a93a8><size=12>나</size></color>" : Escape(f[2]);
                r.Name.color = me ? new Color(1f, 0.91f, 0.3f) : Color.white;
                r.Sub.text   = $"{GameConfig.CharNames[ch]} · {(alive ? "<color=#7dff9a>생존</color>" : "탈락")}";
                r.Kills.text = f[4];
                r.Hp.text    = alive ? f[5] : "-";
                r.Points.text = $"+{f[6]}";
            }

            _resultRank.text = "<b>전체 랭킹</b>\n\n<color=#9aa3b8>저장 중...</color>\n\n<size=12><color=#8a93a8>판 결과가 MySQL 에 저장되고\nRedis 랭킹에 반영되면 나타납니다</color></size>";
        }

        /// <summary>RANKING — Redis Sorted Set 의 TOP 5 와 내 순위 (9주차)</summary>
        private void ShowRanking(string top, int myRank, int myPoints, int gained, int total)
        {
            var sb = new StringBuilder("<b>전체 랭킹</b>  <size=11><color=#8a93a8>Redis</color></size>\n\n");
            if (!string.IsNullOrEmpty(top))
                foreach (string row in top.Split('|'))
                {
                    string[] f = row.Split(',');
                    if (f.Length < 3) continue;
                    bool me = f[1] == _nickname;
                    string line = $"{f[0]}위   {Escape(f[1])}   {f[2]}점";
                    sb.Append(me ? $"<color=#ffe94d><b>{line}</b></color>\n" : line + "\n");
                }

            sb.Append("\n");
            sb.Append(myRank > 0
                ? $"내 순위  <b>{myRank}위</b> / {total}명\n"
                : "내 순위  <color=#8a93a8>(Redis 없이 실행 중)</color>\n");
            sb.Append($"누적  <b>{myPoints}점</b>  <color=#7dff9a>(+{gained})</color>");
            _resultRank.text = sb.ToString();
        }

        // ─────────────────────────────────────────
        // 점수판 · 킬 피드
        //   _scoreRows : id,닉,캐릭터,hp,maxHp,킬,생존
        // ─────────────────────────────────────────
        private void RefreshScoreBoard()
        {
            if (_scoreUi[0] == null) return;
            _scoreEmpty.gameObject.SetActive(_scoreRows.Count == 0);

            for (int i = 0; i < _scoreUi.Length; i++)
            {
                ScoreRow r = _scoreUi[i];
                r.Root.SetActive(i < _scoreRows.Count);
                if (i >= _scoreRows.Count) continue;

                string[] f = _scoreRows[i];
                int.TryParse(f[2], out int ch);
                int.TryParse(f[3], out int hp);
                int.TryParse(f[4], out int maxHp);
                bool me = int.TryParse(f[0], out int id) && id == _myPlayerId;
                bool alive = f[6] == "1";

                SetPortrait(r.Portrait, ch, !alive);
                r.Name.text  = Escape(f[1]);
                r.Name.color = !alive ? new Color(0.5f, 0.53f, 0.6f) : me ? new Color(1f, 0.91f, 0.3f) : Color.white;
                r.Kills.text = $"{f[5]}킬";

                float ratio = alive && maxHp > 0 ? Mathf.Clamp01((float)hp / maxHp) : 0f;
                UIBuilder.SetBar(r.HpBar, ratio);
                r.HpBar.color = HpColor(ratio);
                r.Hp.text = alive ? $"{hp}/{maxHp}" : "탈락";
            }
        }

        private static Color HpColor(float ratio)
            => ratio > 0.5f ? new Color(0.3f, 0.9f, 0.4f) : ratio > 0.25f ? new Color(1f, 0.8f, 0.2f) : new Color(1f, 0.3f, 0.3f);

        private void AddFeed(string line)
        {
            _feedLines.Add(line);
            if (_feedLines.Count > 6) _feedLines.RemoveAt(0);
            RefreshFeed();
        }

        private void RefreshFeed()
        {
            if (_feedText != null) _feedText.text = string.Join("\n", _feedLines);
        }

        // ─────────────────────────────────────────
        // 채팅
        // ─────────────────────────────────────────
        private void AddChat(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            _chatLines.Add(line);
            if (_chatLines.Count > CHAT_LINES) _chatLines.RemoveAt(0);
            if (_chatLogText != null) _chatLogText.text = string.Join("\n", _chatLines);
        }

        private bool IsTyping()
            => (_chatInput != null && _chatInput.isFocused) || (_nickInput != null && _nickInput.isFocused && _phase == ClientPhase.Login);

        private void OpenChat()
        {
            if (_chatInput == null || Time.frameCount - _chatClosedFrame <= 1) return;
            _chatInput.Select();
            _chatInput.ActivateInputField();
        }

        /// <summary>채팅을 막 닫은 프레임 — 같은 Enter 로 바로 다시 열리지 않게</summary>
        private int _chatClosedFrame = -1;

        private void CloseChat()
        {
            _chatClosedFrame = Time.frameCount;
            if (_chatInput == null) return;
            _chatInput.text = "";
            _chatInput.DeactivateInputField();
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
        }

        private void OnChatSubmit(string text)
        {
            _chatClosedFrame = Time.frameCount;
            bool enter = Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter);
            string msg = (text ?? "").Trim();
            if (enter && msg.Length > 0 && _network != null && _network.IsConnected)
                _ = _network.SendAsync(new ChatMessage { Message = msg });
            _chatInput.text = "";
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
        }

        // ─────────────────────────────────────────
        // 배너 · 상태 · HUD
        // ─────────────────────────────────────────
        private void Banner(string text, Color color, float seconds)
        {
            _bannerText.text = text;
            _bannerText.color = color;
            _bannerTimer = seconds;
        }

        private void DamageFlash()
        {
            // 여러 발을 연달아 맞아도 화면 전체가 빨갛게 덮이지 않게 옅게 · 빨리 사라지게
            if (_damageOverlay != null) _damageOverlay.color = new Color(1f, 0.1f, 0.1f, 0.15f);
        }

        private void SetStatus(string text, Color color)
        {
            if (_statusText == null) return;
            _statusText.text  = text;
            _statusText.color = color;
        }

        /// <summary>단계마다 보일 것 · 아래 도움말</summary>
        private void UpdateLayout()
        {
            bool login   = _phase == ClientPhase.Login;
            bool lobby   = _phase == ClientPhase.Lobby || _phase == ClientPhase.Countdown;
            bool playing = _phase == ClientPhase.Playing;

            SetActive(_hudRoot, !login);
            SetActive(_chatRoot, !login);
            SetActive(_scoreRoot, !login && !lobby);
            SetActive(_feedText.gameObject, !login && !lobby);
            if (lobby && !_lobbyPanel.activeSelf) ShowLobbyPanel();

            _helpText.text =
                login                    ? "닉네임을 적고 Enter · ESC 종료" :
                lobby                    ? "← → / 1~4 캐릭터 · F 준비 · Enter 채팅 · F5 다시 접속 · ESC 종료" :
                playing && _inMatch      ? "방향키 이동 · Space 발사 · Shift 스킬 · Enter 채팅 · P 예측 켜기/끄기 · ESC 종료" :
                playing                  ? "관전 중 · 1~4 다음 판 캐릭터 · F 준비 · Enter 채팅" :
                                           "F 준비 · 1~4 캐릭터 · Enter 채팅";
        }

        private static void SetActive(GameObject go, bool on)
        {
            if (go != null && go.activeSelf != on) go.SetActive(on);
        }

        private void UpdateHud()
        {
            UpdateLayout();

            // 배너 · 붉은 화면 서서히 사라짐
            if (_bannerTimer > 0f)
            {
                _bannerTimer -= Time.deltaTime;
                Color c = _bannerText.color;
                c.a = Mathf.Clamp01(_bannerTimer / 0.5f);
                _bannerText.color = c;
            }
            if (_damageOverlay != null && _damageOverlay.color.a > 0f)
            {
                Color c = _damageOverlay.color;
                c.a = Mathf.Max(0f, c.a - Time.deltaTime * 0.6f);
                _damageOverlay.color = c;
            }

            // ─────────────────────────────────────────
            // 글자는 "바뀌었을 때만" 새로 만듭니다
            //   매 프레임 $"..." 로 문자열을 만들면 초당 수백 개의 쓰레기가 생겨 GC 가 돕니다.
            //   그래서 숫자(키)를 비교해서 달라졌을 때만 글자를 바꿉니다.
            // ─────────────────────────────────────────

            // 상단 — 판 · 맵 · 관전
            int titleKey = ((int)_phase * 1000 + _roundNo) * 10 + _mapKind * 2 + (_inMatch ? 1 : 0);
            if (titleKey != _hudKeys[0])
            {
                _hudKeys[0] = titleKey;
                string mapName = GameConfig.MapNames[Mathf.Clamp(_mapKind, 0, 2)];
                _titleText.text = _phase switch
                {
                    ClientPhase.Playing => $"애니멀 파이터 · {_roundNo}판 · {mapName}{(_inMatch ? "" : " (관전)")}",
                    ClientPhase.Result  => $"애니멀 파이터 · {_roundNo}판 결과",
                    ClientPhase.Login   => "애니멀 파이터",
                    _                   => "애니멀 파이터 · 대기실",
                };
            }

            bool timed = _phase == ClientPhase.Playing || _phase == ClientPhase.Countdown;
            int sec = timed ? Mathf.CeilToInt(_remainTime) : -1;
            if (sec != _hudKeys[1])
            {
                _hudKeys[1] = sec;
                _timeText.text  = timed ? sec.ToString() : "";
                _timeText.color = (_phase == ClientPhase.Playing && sec <= 10) ? new Color(0.98f, 0.38f, 0.40f) : Color.white;
            }

            int alive = _phase == ClientPhase.Playing ? _aliveCount : -1;
            if (alive != _hudKeys[2])
            {
                _hudKeys[2] = alive;
                _aliveText.text = alive >= 0 ? $"생존 {alive}명" : "";
            }

            if (_phase == ClientPhase.Result && _resultNextIn > 0f)
            {
                _resultNextIn -= Time.deltaTime;
                int left = Mathf.CeilToInt(Mathf.Max(0, _resultNextIn)) * 2 + (_ready ? 1 : 0);
                if (left != _hudKeys[3])
                {
                    _hudKeys[3] = left;
                    _resultHint.text = $"{left / 2}초 뒤 대기실 · 준비해 두면 바로 다음 판 (F){(_ready ? "  <color=#7dff9a>준비됨</color>" : "")}";
                }
            }

            if (_phase == ClientPhase.Login) return;

            // ── 내 정보 ──
            bool playing = _phase == ClientPhase.Playing && _inMatch;
            bool spectating = _phase == ClientPhase.Playing && !_inMatch;
            int ch = Mathf.Clamp(playing ? _me.Character : _selectedChar, 0, 3);
            bool dead = playing && !_me.Alive;

            if (!ReferenceEquals(_hudNick, _nickname)) { _hudNick = _nickname; _hudName.text = Escape(_nickname); }

            int roleKey = ch * 2 + (spectating ? 1 : 0);
            if (roleKey != _hudKeys[4])
            {
                _hudKeys[4] = roleKey;
                _hudRole.text = $"{GameConfig.CharNames[ch]} · {(spectating ? "다음 판" : GameConfig.CharRoles[ch])}";
            }

            int portraitKey = dead ? 100 + ch : ch;
            if (portraitKey != _hudPortraitChar)
            {
                _hudPortraitChar = portraitKey;
                SetPortrait(_hudPortrait, ch, dead);
            }

            int hp = playing ? _me.Hp : GameConfig.CharHp[ch];
            int maxHp = playing ? Mathf.Max(1, _me.MaxHp) : GameConfig.CharHp[ch];
            if (dead) hp = 0;
            int hpKey = dead ? -1 : hp * 1000 + maxHp;
            if (hpKey != _hudKeys[5])
            {
                _hudKeys[5] = hpKey;
                float ratio = Mathf.Clamp01((float)hp / maxHp);
                UIBuilder.SetBar(_hudHpBar, ratio);
                _hudHpBar.color = HpColor(ratio);
                _hudHp.text = dead ? "탈락" : $"{hp} / {maxHp}";
            }

            // 스킬 — 막대는 매 프레임, 글자는 0.1초 단위가 바뀔 때만
            float skillTotal = GameConfig.SkillTicks[ch] * GameConfig.TICK;
            float skillLeft = Mathf.Max(0f, _skillTimer);
            bool cooling = playing && !dead && skillLeft > 0f;
            UIBuilder.SetBar(_hudSkillBar, dead ? 0f : cooling ? 1f - skillLeft / skillTotal : 1f);
            int skillKey = dead ? -2 : cooling ? Mathf.CeilToInt(skillLeft * 10f) * 4 + ch : -10 - ch;
            if (skillKey != _hudKeys[6])
            {
                _hudKeys[6] = skillKey;
                _hudSkillBar.color = cooling ? new Color(0.4f, 0.5f, 0.75f) : new Color(0.55f, 0.7f, 1f);
                _hudSkill.text = dead ? "" : cooling ? $"{GameConfig.SkillNames[ch]}  {skillLeft:0.0}초" : $"Shift  {GameConfig.SkillNames[ch]}  준비";
            }

            // 버프 — 남은 초가 바뀔 때만
            int speedLeft = playing ? Mathf.CeilToInt(Mathf.Max(0f, _buffUntil[1] - Time.time)) : 0;
            int powerLeft = playing ? Mathf.CeilToInt(Mathf.Max(0f, _buffUntil[2] - Time.time)) : 0;
            int buffKey = ((speedLeft * 100 + powerLeft) * 2 + (playing && _me.Shield ? 1 : 0)) * 2 + (playing && _me.Invincible ? 1 : 0);
            buffKey = buffKey * 2 + (spectating ? 1 : 0);
            if (buffKey != _hudKeys[7])
            {
                _hudKeys[7] = buffKey;
                var buffs = new StringBuilder();
                if (speedLeft > 0) buffs.Append($"{GameConfig.ItemNames[1]} {speedLeft}s  ");
                if (powerLeft > 0) buffs.Append($"{GameConfig.ItemNames[2]} {powerLeft}s  ");
                if (playing && _me.Shield) buffs.Append("방패  ");
                if (playing && _me.Invincible) buffs.Append("껍질");
                _hudBuff.text = buffs.Length > 0 ? buffs.ToString() : (spectating ? "관전 중" : "");
            }

            // 예측 상태 (6주차 시연용) + 늦게 와서 버린 UDP 패킷 수 (5주차)
            int stale = _udp != null ? _udp.StaleDropped : 0;
            int predictKey = !playing ? -1 : ((_predictOn ? 1 : 0) * 100 + _pendingInputs.Count) * 100000 + _corrections * 100 + Mathf.Min(stale, 99);
            if (predictKey != _hudKeys[8])
            {
                _hudKeys[8] = predictKey;
                _predictText.text = !playing ? "" : _predictOn
                    ? $"예측 ON · 대기 {_pendingInputs.Count} · 보정 {_corrections} · 늦은 패킷 {stale}"
                    : $"예측 OFF (P) · 늦은 패킷 {stale}";
            }
        }
    }
}
