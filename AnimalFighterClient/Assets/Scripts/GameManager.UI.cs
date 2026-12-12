using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace AnimalFighter
{
    /// <summary>
    /// 화면 UI — 로그인 · 대기실 · 결과 · HUD · 점수판 · 킬 피드 · 채팅
    ///
    /// 전부 코드로 만듭니다 (UIBuilder). 기준 해상도 1280 x 720.
    /// </summary>
    public partial class GameManager
    {
        // 상단
        private Text _titleText, _timeText, _statusText, _aliveText, _bannerText;
        private float _bannerTimer;

        // HUD (왼쪽 아래)
        private Text  _hudName, _hudHp, _hudSkill, _hudBuff, _predictText;
        private Image _hudHpBar, _hudSkillBar, _hudPortrait;
        private int   _hudPortraitChar = -1;
        private readonly float[] _buffUntil = new float[4];

        // 오른쪽
        private Text _boardText, _feedText;
        private readonly List<string[]> _scoreRows = new List<string[]>();
        private readonly List<string>   _feedLines = new List<string>();

        // 채팅 (왼쪽)
        private Text _chatLogText;
        private InputField _chatInput;
        private readonly List<string> _chatLines = new List<string>();

        // 가운데 패널
        private GameObject _loginPanel, _lobbyPanel, _resultPanel;
        private Text _loginMsg, _lobbyTitle, _lobbyList, _lobbyInfo, _resultTitle, _resultBoard, _resultRank, _resultHint;
        private InputField _nickInput;
        private readonly Image[] _charCards = new Image[4];
        private readonly Image[] _loginCards = new Image[4];
        private float _resultNextIn;

        // 맞았을 때 화면 붉게
        private Image _damageOverlay;

        // ─────────────────────────────────────────
        // 만들기
        // ─────────────────────────────────────────
        private void BuildUI()
        {
            Canvas canvas = UIBuilder.CreateCanvas("GameCanvas");
            Transform root = canvas.transform;
            UIBuilder.EnsureEventSystem();

            _damageOverlay = UIBuilder.CreatePanel(root, "DamageOverlay", new Color(1f, 0.1f, 0.1f, 0f),
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _damageOverlay.raycastTarget = false;

            // ── 상단 바 ──
            UIBuilder.CreatePanel(root, "TopBar", new Color(0.07f, 0.09f, 0.16f, 0.95f),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(0, 64));

            _titleText = UIBuilder.CreateText(root, "Title", "애니멀 파이터", 24, new Color(1f, 0.9f, 0.55f),
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(24, -16), new Vector2(520, 34),
                TextAnchor.MiddleLeft, FontStyle.Bold);

            _timeText = UIBuilder.CreateText(root, "Time", "", 34, Color.white,
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -12), new Vector2(200, 40),
                TextAnchor.MiddleCenter, FontStyle.Bold);

            _aliveText = UIBuilder.CreateText(root, "Alive", "", 18, new Color(0.75f, 0.8f, 0.95f),
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -66), new Vector2(400, 26),
                TextAnchor.MiddleCenter);

            _statusText = UIBuilder.CreateText(root, "Status", "● 서버 미연결", 18, new Color(0.98f, 0.45f, 0.45f),
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -20), new Vector2(420, 28),
                TextAnchor.MiddleRight);

            _bannerText = UIBuilder.CreateText(root, "Banner", "", 40, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 170), new Vector2(1000, 60),
                TextAnchor.MiddleCenter, FontStyle.Bold);
            _bannerText.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);

            // ── HUD (왼쪽 아래) ──
            Image hud = UIBuilder.CreatePanel(root, "Hud", new Color(0.05f, 0.06f, 0.12f, 0.82f),
                new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0), new Vector2(16, 40), new Vector2(330, 112));
            _hudPortrait = UIBuilder.CreatePanel(hud.transform, "Portrait", Color.white,
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-6, -4), new Vector2(40, 40));
            _hudPortrait.preserveAspect = true;
            _hudPortrait.raycastTarget = false;
            _hudPortrait.enabled = false;
            _hudName = UIBuilder.CreateText(hud.transform, "Name", "", 20, Color.white,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -6), new Vector2(310, 26),
                TextAnchor.MiddleLeft, FontStyle.Bold);
            _hudHpBar = UIBuilder.CreateBar(hud.transform, "HpBar", new Color(0, 0, 0, 0.6f), new Color(0.3f, 0.9f, 0.4f),
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -36), new Vector2(230, 16));
            _hudHp = UIBuilder.CreateText(hud.transform, "HpText", "", 16, Color.white,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(250, -32), new Vector2(80, 22),
                TextAnchor.MiddleLeft);
            _hudSkillBar = UIBuilder.CreateBar(hud.transform, "SkillBar", new Color(0, 0, 0, 0.6f), new Color(0.55f, 0.7f, 1f),
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -60), new Vector2(230, 10));
            _hudSkill = UIBuilder.CreateText(hud.transform, "SkillText", "", 15, new Color(0.75f, 0.85f, 1f),
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(250, -54), new Vector2(80, 22),
                TextAnchor.MiddleLeft);
            _hudBuff = UIBuilder.CreateText(hud.transform, "Buff", "", 15, new Color(1f, 0.85f, 0.5f),
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -76), new Vector2(310, 22),
                TextAnchor.MiddleLeft);
            _predictText = UIBuilder.CreateText(hud.transform, "Predict", "", 13, new Color(0.55f, 0.85f, 0.98f),
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(12, -96), new Vector2(310, 18),
                TextAnchor.MiddleLeft);

            // ── 채팅 (왼쪽, HUD 위) ──
            _chatLogText = UIBuilder.CreateText(root, "ChatLog", "", 16, new Color(0.82f, 0.86f, 0.96f),
                new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0), new Vector2(18, 192), new Vector2(460, 150),
                TextAnchor.LowerLeft);
            _chatLogText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _chatLogText.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.7f);

            _chatInput = UIBuilder.CreateInputField(root, "ChatInput", "Enter 를 눌러 채팅", 16,
                new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0), new Vector2(16, 158), new Vector2(330, 30));
            _chatInput.onEndEdit.AddListener(OnChatSubmit);

            // ── 오른쪽 : 점수판 · 킬 피드 ──
            Image board = UIBuilder.CreatePanel(root, "Score", new Color(0.05f, 0.06f, 0.12f, 0.78f),
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -74), new Vector2(250, 150));
            _boardText = UIBuilder.CreateText(board.transform, "Text", "", 16, Color.white,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-20, -14),
                TextAnchor.UpperLeft);
            _boardText.horizontalOverflow = HorizontalWrapMode.Wrap;

            _feedText = UIBuilder.CreateText(root, "Feed", "", 16, new Color(0.95f, 0.9f, 0.9f),
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-16, -232), new Vector2(250, 150),
                TextAnchor.UpperRight);
            _feedText.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);

            // ── 아래 도움말 ──
            UIBuilder.CreateText(root, "Help",
                "방향키 이동 · Space 발사 · Shift 스킬 · 1~4 캐릭터 · F 준비 · Enter 채팅 · P 예측 · F5 재접속 · ESC 종료",
                15, new Color(0.55f, 0.6f, 0.75f),
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(150, 12), new Vector2(980, 24),
                TextAnchor.MiddleCenter);

            BuildLoginPanel(root);
            BuildLobbyPanel(root);
            BuildResultPanel(root);

            UpdateHud();
        }

        private Image CharacterCard(Transform parent, int i, Vector2 pos, Image[] store)
        {
            Image card = UIBuilder.CreatePanel(parent, $"Card{i}", new Color(0.12f, 0.14f, 0.24f, 1f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(160, 118));

            // 도트 그림이 있으면 얼굴, 없으면 색 점
            Sprite face = PixelArt.Available ? PixelArt.Portrait(i) : null;
            Image dot = UIBuilder.CreatePanel(card.transform, "Face", face != null ? Color.white : GameConfig.CharColors[i],
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(6, -4), face != null ? new Vector2(36, 36) : new Vector2(26, 26));
            if (face != null) { dot.sprite = face; dot.preserveAspect = true; }
            dot.raycastTarget = false;

            UIBuilder.CreateText(card.transform, "Name", $"{i + 1}  {GameConfig.CharNames[i]}", 20, Color.white,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(44, -8), new Vector2(110, 30),
                TextAnchor.MiddleLeft, FontStyle.Bold);
            Text desc = UIBuilder.CreateText(card.transform, "Desc", GameConfig.CharDesc[i], 13, new Color(0.8f, 0.85f, 0.95f),
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(10, -44), new Vector2(144, 70),
                TextAnchor.UpperLeft);
            desc.horizontalOverflow = HorizontalWrapMode.Wrap;

            // 마우스로도 고를 수 있게 (닉네임 칸에 글자를 치는 중에는 1~4 키가 글자로 들어가니까)
            int index = i;
            Button btn = card.gameObject.AddComponent<Button>();
            btn.targetGraphic = card;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => SelectCharacter(index));

            store[i] = card;
            return card;
        }

        private void BuildLoginPanel(Transform root)
        {
            Image p = UIBuilder.CreatePanel(root, "LoginPanel", new Color(0.04f, 0.05f, 0.11f, 0.95f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -10), new Vector2(720, 420));
            _loginPanel = p.gameObject;

            UIBuilder.CreateText(p.transform, "Title", "애니멀 파이터", 40, new Color(1f, 0.9f, 0.55f),
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -20), new Vector2(600, 50),
                TextAnchor.MiddleCenter, FontStyle.Bold);
            UIBuilder.CreateText(p.transform, "Sub", "탑뷰 2D 배틀로얄 · 2~4인 · 60초 · 마지막까지 살아남으세요", 16, new Color(0.7f, 0.75f, 0.9f),
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -70), new Vector2(640, 24),
                TextAnchor.MiddleCenter);

            UIBuilder.CreateText(p.transform, "NickLabel", "닉네임", 18, Color.white,
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-230, -112), new Vector2(100, 34),
                TextAnchor.MiddleLeft);
            _nickInput = UIBuilder.CreateInputField(p.transform, "Nick", "닉네임 (최대 20자)", 20,
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(30, -110), new Vector2(420, 38));
            _nickInput.characterLimit = 20;
            _nickInput.onEndEdit.AddListener(_ =>
            {
                if (Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter)) SubmitLogin();
            });

            UIBuilder.CreateText(p.transform, "CharLabel", "캐릭터 — 카드를 누르거나 1~4 키", 16, new Color(0.8f, 0.85f, 0.95f),
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -164), new Vector2(600, 24),
                TextAnchor.MiddleCenter);
            for (int i = 0; i < 4; i++)
                CharacterCard(p.transform, i, new Vector2(-255 + i * 170, -40), _loginCards);

            _loginMsg = UIBuilder.CreateText(p.transform, "Msg", "", 17, new Color(1f, 0.85f, 0.5f),
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(680, 50),
                TextAnchor.MiddleCenter);
            _loginMsg.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private void BuildLobbyPanel(Transform root)
        {
            Image p = UIBuilder.CreatePanel(root, "LobbyPanel", new Color(0.04f, 0.05f, 0.11f, 0.9f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(60, -10), new Vector2(720, 430));
            _lobbyPanel = p.gameObject;

            _lobbyTitle = UIBuilder.CreateText(p.transform, "Title", "대기실", 30, new Color(1f, 0.9f, 0.55f),
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(680, 44),
                TextAnchor.MiddleCenter, FontStyle.Bold);
            _lobbyInfo = UIBuilder.CreateText(p.transform, "Info", "", 17, new Color(0.75f, 0.85f, 1f),
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -60), new Vector2(680, 46),
                TextAnchor.MiddleCenter);
            _lobbyInfo.horizontalOverflow = HorizontalWrapMode.Wrap;
            _lobbyList = UIBuilder.CreateText(p.transform, "List", "", 18, Color.white,
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -110), new Vector2(560, 120),
                TextAnchor.UpperCenter);

            for (int i = 0; i < 4; i++)
                CharacterCard(p.transform, i, new Vector2(-255 + i * 170, -105), _charCards);

            UIBuilder.CreateText(p.transform, "Hint", "1~4 캐릭터 고르기 · F 준비 · 방향키로 돌아다니며 기다리기", 15, new Color(0.6f, 0.65f, 0.8f),
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 10), new Vector2(680, 24),
                TextAnchor.MiddleCenter);

            _lobbyPanel.SetActive(false);
        }

        private void BuildResultPanel(Transform root)
        {
            Image p = UIBuilder.CreatePanel(root, "ResultPanel", new Color(0.04f, 0.05f, 0.11f, 0.93f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(40, -10), new Vector2(760, 440));
            _resultPanel = p.gameObject;

            _resultTitle = UIBuilder.CreateText(p.transform, "Title", "", 30, new Color(1f, 0.9f, 0.55f),
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(700, 44),
                TextAnchor.MiddleCenter, FontStyle.Bold);
            _resultBoard = UIBuilder.CreateText(p.transform, "Board", "", 19, Color.white,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -70), new Vector2(420, 300),
                TextAnchor.UpperLeft);
            _resultRank = UIBuilder.CreateText(p.transform, "Rank", "", 17, new Color(0.8f, 0.9f, 1f),
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -70), new Vector2(270, 320),
                TextAnchor.UpperLeft);
            _resultRank.horizontalOverflow = HorizontalWrapMode.Wrap;
            _resultHint = UIBuilder.CreateText(p.transform, "Hint", "", 17, new Color(0.6f, 0.65f, 0.8f),
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(700, 26),
                TextAnchor.MiddleCenter);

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
            RefreshCharacterCards();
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
        // 대기실
        // ─────────────────────────────────────────
        private void ShowLobbyPanel()
        {
            _loginPanel.SetActive(false);
            _resultPanel.SetActive(false);
            _lobbyPanel.SetActive(true);
            RefreshCharacterCards();
        }

        private void UpdateLobbyPanel(List<string[]> rows, int countdown, int autoStart, int need, string mapName, string message)
        {
            if (_phase != ClientPhase.Lobby && _phase != ClientPhase.Countdown) return;
            if (!_lobbyPanel.activeSelf) ShowLobbyPanel();

            _lobbyTitle.text = countdown > 0 ? $"{countdown}초 뒤 시작!" : "대기실";

            var sb = new StringBuilder();
            foreach (var f in rows)
            {
                int.TryParse(f[2], out int ch);
                bool me = int.TryParse(f[0], out int id) && id == _myPlayerId;
                string name = me ? $"<color=#ffe94d>{Escape(f[1])}</color>" : Escape(f[1]);
                sb.Append($"{name}  ·  {GameConfig.CharNames[Mathf.Clamp(ch, 0, 3)]}  ·  {(f[3] == "1" ? "<color=#7dff9a>준비</color>" : "<color=#9aa3b8>대기</color>")}\n");
            }
            _lobbyList.text = sb.ToString();

            string info = $"다음 맵 : <b>{mapName}</b>  —  {GameConfig.MapDesc[Mathf.Clamp(_mapKind, 0, 2)]}\n";
            if (countdown > 0)          info += "곧 시작합니다!";
            else if (rows.Count < need) info += $"{need}명이 모이면 시작할 수 있어요 (지금 {rows.Count}명)";
            else if (autoStart > 0)     info += $"모두 준비하면 바로 시작 · {autoStart}초 뒤 자동 시작";
            _lobbyInfo.text = info;
        }

        private void RefreshCharacterCards()
        {
            for (int i = 0; i < 4; i++)
            {
                Color c = i == _selectedChar ? new Color(0.30f, 0.26f, 0.08f, 1f) : new Color(0.12f, 0.14f, 0.24f, 1f);
                if (_charCards[i] != null)  _charCards[i].color = c;
                if (_loginCards[i] != null) _loginCards[i].color = c;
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
            _resultTitle.text = $"{roundNo}판 결과 · {GameConfig.MapNames[Mathf.Clamp(_mapKind, 0, 2)]}";

            var sb = new StringBuilder();
            sb.Append("<color=#9aa3b8>순위  이름 (캐릭터)        킬   HP   포인트</color>\n\n");
            foreach (var f in rows)
            {
                int.TryParse(f[3], out int ch);
                bool me = int.TryParse(f[1], out int id) && id == _myPlayerId;
                string line = $"{f[0]}위  {Escape(f[2])} ({GameConfig.CharNames[Mathf.Clamp(ch, 0, 3)]})   {f[4]}킬   {f[5]}   +{f[6]}{(f[7] == "1" ? "  생존" : "")}";
                sb.Append(me ? $"<color=#ffe94d><b>{line}  ← 나</b></color>\n" : line + "\n");
            }
            if (rows.Count == 0) sb.Append("참가자 없음");
            _resultBoard.text = sb.ToString();

            _resultRank.text = "<b>전체 랭킹</b>\n\n<color=#9aa3b8>저장 중...</color>\n\n(판 결과가 MySQL 에 저장되고\nRedis 랭킹에 반영되면 나타납니다)";
            if (rows.Count > 0)
            {
                bool iWon = int.TryParse(rows[0][1], out int winner) && winner == _myPlayerId;
                Banner(iWon ? "승리!" : $"{rows[0][2]} 승리", iWon ? GameConfig.ColorMe : Color.white, 2.5f);
            }
        }

        /// <summary>RANKING — Redis Sorted Set 의 TOP 5 와 내 순위 (9주차)</summary>
        private void ShowRanking(string top, int myRank, int myPoints, int gained, int total)
        {
            var sb = new StringBuilder("<b>전체 랭킹</b>\n\n");
            if (!string.IsNullOrEmpty(top))
                foreach (string row in top.Split('|'))
                {
                    string[] f = row.Split(',');
                    if (f.Length < 3) continue;
                    bool me = f[1] == _nickname;
                    string line = $"{f[0]}위  {Escape(f[1])}  {f[2]}점";
                    sb.Append(me ? $"<color=#ffe94d>{line}</color>\n" : line + "\n");
                }

            sb.Append("\n");
            sb.Append(myRank > 0
                ? $"내 순위  <b>{myRank}위</b> / {total}명\n"
                : "내 순위  (Redis 없이 실행 중)\n");
            sb.Append($"누적 <b>{myPoints}점</b>  <color=#7dff9a>(+{gained})</color>");
            _resultRank.text = sb.ToString();
        }

        // ─────────────────────────────────────────
        // 점수판 · 킬 피드
        // ─────────────────────────────────────────
        private void RefreshScoreBoard()
        {
            if (_boardText == null) return;
            if (_scoreRows.Count == 0) { _boardText.text = "<color=#9aa3b8>판이 시작되면 참가자가 보입니다</color>"; return; }

            var sb = new StringBuilder();
            foreach (var f in _scoreRows)
            {
                // id,닉,캐릭터,hp,maxHp,킬,생존
                int.TryParse(f[2], out int ch);
                bool me = int.TryParse(f[0], out int id) && id == _myPlayerId;
                bool alive = f[6] == "1";
                string line = $"{Escape(f[1])} ({GameConfig.CharLetters[Mathf.Clamp(ch, 0, 3)]})  {(alive ? $"{f[3]}/{f[4]}" : "탈락")}  {f[5]}킬";
                if (!alive) line = $"<color=#7c8496>{line}</color>";
                else if (me) line = $"<color=#ffe94d>{line}</color>";
                sb.Append(line).Append('\n');
            }
            _boardText.text = sb.ToString();
        }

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
            if (_chatLines.Count > 7) _chatLines.RemoveAt(0);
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
            if (_damageOverlay != null) _damageOverlay.color = new Color(1f, 0.1f, 0.1f, 0.28f);
        }

        private void SetStatus(string text, Color color)
        {
            if (_statusText == null) return;
            _statusText.text  = text;
            _statusText.color = color;
        }

        private void UpdateHud()
        {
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
                c.a = Mathf.Max(0f, c.a - Time.deltaTime * 0.8f);
                _damageOverlay.color = c;
            }

            // 상단
            string mapName = GameConfig.MapNames[Mathf.Clamp(_mapKind, 0, 2)];
            _titleText.text = _phase switch
            {
                ClientPhase.Playing => $"애니멀 파이터 · {_roundNo}판 · {mapName}{(_inMatch ? "" : " (관전)")}",
                ClientPhase.Result  => $"애니멀 파이터 · {_roundNo}판 결과",
                ClientPhase.Login   => "애니멀 파이터",
                _                   => "애니멀 파이터 · 대기실",
            };

            if (_phase == ClientPhase.Playing || _phase == ClientPhase.Countdown)
            {
                int sec = Mathf.CeilToInt(_remainTime);
                _timeText.text = sec.ToString();
                _timeText.color = (_phase == ClientPhase.Playing && sec <= 10) ? new Color(0.98f, 0.38f, 0.40f) : Color.white;
            }
            else _timeText.text = "";

            _aliveText.text = _phase == ClientPhase.Playing ? $"생존 {_aliveCount}명" : "";

            if (_phase == ClientPhase.Result && _resultNextIn > 0f)
            {
                _resultNextIn -= Time.deltaTime;
                _resultHint.text = $"{Mathf.CeilToInt(Mathf.Max(0, _resultNextIn))}초 뒤 대기실 · 준비해 두면 바로 다음 판 (F)";
            }

            // HUD
            int ch = Mathf.Clamp(_phase == ClientPhase.Login ? _selectedChar : _me.Character, 0, 3);
            _hudName.text = $"{GameConfig.CharNames[ch]} · {Escape(_nickname)}";
            if (ch != _hudPortraitChar && PixelArt.Available)
            {
                _hudPortraitChar = ch;
                _hudPortrait.sprite = PixelArt.Portrait(ch);
                _hudPortrait.enabled = _hudPortrait.sprite != null;
            }

            bool playing = _phase == ClientPhase.Playing && _inMatch;
            int hp = playing ? _me.Hp : GameConfig.CharHp[ch];
            int maxHp = playing ? Mathf.Max(1, _me.MaxHp) : GameConfig.CharHp[ch];
            if (playing && !_me.Alive) hp = 0;
            float ratio = Mathf.Clamp01((float)hp / maxHp);
            UIBuilder.SetBar(_hudHpBar, ratio);
            _hudHpBar.color = ratio > 0.5f ? new Color(0.3f, 0.9f, 0.4f) : ratio > 0.25f ? new Color(1f, 0.8f, 0.2f) : new Color(1f, 0.3f, 0.3f);
            _hudHp.text = playing && !_me.Alive ? "탈락" : $"{hp}/{maxHp}";

            float skillTotal = GameConfig.SkillTicks[ch] * GameConfig.TICK;
            float left = Mathf.Max(0f, _skillTimer);
            UIBuilder.SetBar(_hudSkillBar, playing ? 1f - left / skillTotal : 1f);
            _hudSkill.text = playing && left > 0f ? $"{left:0.0}s" : GameConfig.SkillNames[ch];

            var buffs = new StringBuilder();
            if (playing)
            {
                for (int i = 1; i <= 2; i++)
                {
                    float t = _buffUntil[i] - Time.time;
                    if (t > 0f) buffs.Append($"{GameConfig.ItemNames[i]} {t:0.0}s   ");
                }
                if (_me.Shield) buffs.Append("방패   ");
                if (_me.Invincible) buffs.Append("껍질(무적)");
            }
            _hudBuff.text = buffs.Length > 0 ? buffs.ToString() : (_phase == ClientPhase.Playing && !_inMatch ? "관전 중 — 다음 판에 참가" : "");

            _predictText.text = _predictOn
                ? $"예측 ON · 확인 안 됨 {_pendingInputs.Count} · 보정 {_corrections}회 · ack {_lastAck}"
                : "예측 OFF (서버 답을 기다림)";
        }
    }
}
