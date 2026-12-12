using System.Collections.Generic;
using UnityEngine;

namespace AnimalFighter
{
    /// <summary>
    /// 그리기 — 맵 · 캐릭터 · 총알 · 아이템 · 효과
    ///
    /// 그림 파일 없이 전부 코드로 그립니다 (SpriteFactory 의 원 · 네모).
    /// </summary>
    public partial class GameManager
    {
        /// <summary>캐릭터 하나의 화면 오브젝트</summary>
        private class PlayerView
        {
            public GameObject     Root;
            public SpriteRenderer Body;
            public SpriteRenderer Ring;      // 나 = 노란 테두리 · 방패 = 파란 테두리
            public SpriteRenderer Facing;    // 바라보는 방향 점
            public TextMesh       Letter;    // 토 · 곰 · 여 · 거
            public TextMesh       Name;
            public Transform      HpFill;
            public SpriteRenderer HpFillSr;
            public GameObject     HpBack;
            public Vector3        Target;
            public float          FlashTime;
            public int            Character = -1;
            public bool           IsMe;
            public RemotePlayer   Last;
        }

        private class Fx
        {
            public GameObject Go;
            public float Life, MaxLife;
            public Vector3 Velocity;
            public float GrowTo;            // 0 이면 크기 그대로
            public TextMesh Text;
            public SpriteRenderer Sprite;
        }

        private Transform _boardRoot;
        private readonly Dictionary<int, PlayerView> _views   = new Dictionary<int, PlayerView>();
        private readonly Dictionary<int, GameObject> _items   = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, GameObject> _bullets = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, Vector3>    _bulletTargets = new Dictionary<int, Vector3>();
        private readonly List<Fx> _fx = new List<Fx>();

        // 맵 상태
        private readonly bool[,] _holes = new bool[GameConfig.MAP_WIDTH, GameConfig.MAP_HEIGHT];
        private readonly GameObject[,] _holeObjs = new GameObject[GameConfig.MAP_WIDTH, GameConfig.MAP_HEIGHT];
        private readonly GameObject[,] _warnObjs = new GameObject[GameConfig.MAP_WIDTH, GameConfig.MAP_HEIGHT];
        private readonly GameObject[] _zoneStrips = new GameObject[4];

        private bool IsHole(int x, int y) => GameConfig.IsInside(x, y) && _holes[x, y];

        // ─────────────────────────────────────────
        // 카메라 · 맵
        // ─────────────────────────────────────────
        private void SetupCamera()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                GameObject camObj = new GameObject("Main Camera");
                camObj.tag = "MainCamera";
                cam = camObj.AddComponent<Camera>();
            }

            cam.orthographic       = true;
            cam.orthographicSize   = GameConfig.MAP_HEIGHT * 0.5f + 2.2f;
            cam.transform.position = new Vector3(0, -0.3f, -10);
            cam.backgroundColor    = GameConfig.ColorBackground;
            cam.clearFlags         = CameraClearFlags.SolidColor;
        }

        private void BuildBoard()
        {
            _boardRoot = new GameObject("Board").transform;

            GameObject bg = SpriteFactory.CreateSpriteObject("Background", SpriteFactory.Square,
                GameConfig.ColorBoard, new Vector3(0, 0, 0), 1f, -10, _boardRoot);
            bg.transform.localScale = new Vector3(GameConfig.MAP_WIDTH + 0.3f, GameConfig.MAP_HEIGHT + 0.3f, 1f);

            for (int y = 0; y < GameConfig.MAP_HEIGHT; y++)
                for (int x = 0; x < GameConfig.MAP_WIDTH; x++)
                    SpriteFactory.CreateSpriteObject($"Grid_{x}_{y}", SpriteFactory.Circle,
                        GameConfig.ColorGrid, PlayerState.GridToWorld(x, y), 0.12f, -5, _boardRoot);

            // 자기장 바깥 띠 4개 (처음엔 크기 0)
            for (int i = 0; i < 4; i++)
            {
                _zoneStrips[i] = SpriteFactory.CreateSpriteObject($"Zone_{i}", SpriteFactory.Square,
                    GameConfig.ColorZone, Vector3.zero, 1f, -3, _boardRoot);
                _zoneStrips[i].SetActive(false);
            }
        }

        // ─────────────────────────────────────────
        // 자기장 · 구멍 · 경고
        // ─────────────────────────────────────────
        private void SetZone(int x1, int y1, int x2, int y2)
        {
            float left   = x1 - (GameConfig.MAP_WIDTH  - 1) * 0.5f - 0.5f;   // 안전 구역 왼쪽 끝 (월드)
            float right  = x2 - (GameConfig.MAP_WIDTH  - 1) * 0.5f + 0.5f;
            float bottom = y1 - (GameConfig.MAP_HEIGHT - 1) * 0.5f - 0.5f;
            float top    = y2 - (GameConfig.MAP_HEIGHT - 1) * 0.5f + 0.5f;
            float W = GameConfig.MAP_WIDTH * 0.5f, H = GameConfig.MAP_HEIGHT * 0.5f;

            SetStrip(0, -W, left, -H, H);          // 왼쪽
            SetStrip(1, right, W, -H, H);          // 오른쪽
            SetStrip(2, left, right, -H, bottom);  // 아래
            SetStrip(3, left, right, top, H);      // 위
        }

        private void SetStrip(int i, float x0, float x1, float y0, float y1)
        {
            GameObject g = _zoneStrips[i];
            if (x1 - x0 < 0.01f || y1 - y0 < 0.01f) { g.SetActive(false); return; }
            g.SetActive(true);
            g.transform.position   = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, 0);
            g.transform.localScale = new Vector3(x1 - x0, y1 - y0, 1);
        }

        private void SetHole(int x, int y)
        {
            if (!GameConfig.IsInside(x, y) || _holes[x, y]) return;
            _holes[x, y] = true;
            _holeObjs[x, y] = SpriteFactory.CreateSpriteObject($"Hole_{x}_{y}", SpriteFactory.Square,
                GameConfig.ColorHole, PlayerState.GridToWorld(x, y), 0.96f, -2, _boardRoot);
        }

        private void SetWarn(int x, int y, bool on)
        {
            if (!GameConfig.IsInside(x, y)) return;
            if (on && _warnObjs[x, y] == null)
                _warnObjs[x, y] = SpriteFactory.CreateSpriteObject($"Warn_{x}_{y}", SpriteFactory.Square,
                    GameConfig.ColorWarn, PlayerState.GridToWorld(x, y), 0.9f, -1, _boardRoot);
            else if (!on && _warnObjs[x, y] != null)
            {
                Destroy(_warnObjs[x, y]);
                _warnObjs[x, y] = null;
            }
        }

        private void ClearMapState()
        {
            for (int x = 0; x < GameConfig.MAP_WIDTH; x++)
                for (int y = 0; y < GameConfig.MAP_HEIGHT; y++)
                {
                    _holes[x, y] = false;
                    if (_holeObjs[x, y] != null) { Destroy(_holeObjs[x, y]); _holeObjs[x, y] = null; }
                    if (_warnObjs[x, y] != null) { Destroy(_warnObjs[x, y]); _warnObjs[x, y] = null; }
                }
            SetZone(0, 0, GameConfig.MAP_WIDTH - 1, GameConfig.MAP_HEIGHT - 1);
        }

        // ─────────────────────────────────────────
        // 캐릭터
        // ─────────────────────────────────────────
        private PlayerView GetOrCreateView(RemotePlayer p)
        {
            if (_views.TryGetValue(p.PlayerId, out PlayerView v)) return v;

            v = new PlayerView { IsMe = p.PlayerId == _myPlayerId };
            Vector3 pos = PlayerState.GridToWorld(p.X, p.Y);

            v.Root = new GameObject($"Player_{p.PlayerId}");
            v.Root.transform.position = pos;
            v.Target = pos;

            v.Ring = SpriteFactory.CreateSpriteObject("Ring", SpriteFactory.Circle,
                v.IsMe ? GameConfig.ColorMe : new Color(0, 0, 0, 0.45f), Vector3.zero, 0.98f, 8, v.Root.transform)
                .GetComponent<SpriteRenderer>();
            v.Ring.transform.localPosition = Vector3.zero;

            v.Body = SpriteFactory.CreateSpriteObject("Body", SpriteFactory.Circle,
                Color.white, Vector3.zero, 0.82f, 9, v.Root.transform).GetComponent<SpriteRenderer>();
            v.Body.transform.localPosition = Vector3.zero;

            v.Facing = SpriteFactory.CreateSpriteObject("Facing", SpriteFactory.Circle,
                new Color(0.1f, 0.1f, 0.1f, 0.85f), Vector3.zero, 0.2f, 11, v.Root.transform).GetComponent<SpriteRenderer>();

            v.Letter = MakeText(v.Root.transform, "Letter", "", 56, 0.075f, new Color(0.12f, 0.1f, 0.1f), 12);
            v.Letter.transform.localPosition = new Vector3(0, -0.02f, 0);

            v.Name = MakeText(v.Root.transform, "Name", p.Nickname, 44, 0.065f,
                v.IsMe ? GameConfig.ColorMe : new Color(0.92f, 0.94f, 1f), 20);
            v.Name.transform.localPosition = new Vector3(0, 0.88f, 0);

            v.HpBack = SpriteFactory.CreateSpriteObject("HpBack", SpriteFactory.Square,
                new Color(0, 0, 0, 0.7f), Vector3.zero, 1f, 18, v.Root.transform);
            v.HpBack.transform.localPosition = new Vector3(0, 0.6f, 0);
            v.HpBack.transform.localScale = new Vector3(0.9f, 0.13f, 1);

            GameObject fill = SpriteFactory.CreateSpriteObject("HpFill", SpriteFactory.Square,
                new Color(0.3f, 0.9f, 0.4f), Vector3.zero, 1f, 19, v.Root.transform);
            v.HpFill = fill.transform;
            v.HpFillSr = fill.GetComponent<SpriteRenderer>();
            v.HpFill.localPosition = new Vector3(0, 0.6f, 0);
            v.HpFill.localScale = new Vector3(0.86f, 0.09f, 1);

            _views[p.PlayerId] = v;
            return v;
        }

        private static TextMesh MakeText(Transform parent, string name, string text, int fontSize, float charSize, Color color, int order)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.fontSize = fontSize;
            tm.characterSize = charSize;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null) mr.sortingOrder = order;
            return tm;
        }

        /// <summary>STATE 한 줄을 화면에 반영 — HP 바 · 생존 · 방패 · 무적 · 방향</summary>
        private void ApplyPlayerVisual(PlayerView v, RemotePlayer p)
        {
            v.Last = p;
            if (v.Character != p.Character)
            {
                v.Character = p.Character;
                v.Letter.text = GameConfig.CharLetters[Mathf.Clamp(p.Character, 0, 3)];
            }
            if (v.Name.text != p.Nickname) v.Name.text = p.Nickname;

            bool alive = p.Alive;
            bool shield = (p.Flags & GameConfig.FLAG_SHIELD) != 0;
            bool inv    = (p.Flags & GameConfig.FLAG_INVINCIBLE) != 0;
            bool power  = (p.Flags & GameConfig.FLAG_POWER) != 0;
            bool ready  = (p.Flags & GameConfig.FLAG_READY) != 0;

            Color body = GameConfig.CharColors[Mathf.Clamp(p.Character, 0, 3)];
            if (!alive) body = new Color(0.45f, 0.45f, 0.5f, 0.45f);
            else if (inv) body = Color.Lerp(body, new Color(0.6f, 0.6f, 0.65f), 0.6f);
            v.Body.color = body;
            v.Letter.color = alive ? new Color(0.12f, 0.1f, 0.1f) : new Color(1f, 1f, 1f, 0.5f);
            if (!alive) v.Letter.text = "×";
            else v.Letter.text = GameConfig.CharLetters[Mathf.Clamp(p.Character, 0, 3)];

            Color ring = v.IsMe ? GameConfig.ColorMe : new Color(0, 0, 0, 0.45f);
            if (shield) ring = new Color(0.45f, 0.65f, 1f);
            if (power)  ring = new Color(1f, 0.35f, 0.15f);
            v.Ring.color = alive ? ring : new Color(0, 0, 0, 0.2f);
            v.Ring.transform.localScale = Vector3.one * (shield || power ? 1.08f : 0.98f);

            // HP 바 — 대기실(참가 전)에는 숨김
            bool showHp = alive && (p.InMatch || _phase == ClientPhase.Playing || _phase == ClientPhase.Result);
            v.HpBack.SetActive(showHp);
            v.HpFill.gameObject.SetActive(showHp);
            float ratio = p.MaxHp > 0 ? Mathf.Clamp01((float)p.Hp / p.MaxHp) : 0f;
            v.HpFill.localScale = new Vector3(0.86f * ratio, 0.09f, 1);
            v.HpFill.localPosition = new Vector3(-0.43f * (1f - ratio), 0.6f, 0);
            v.HpFillSr.color = ratio > 0.5f ? new Color(0.3f, 0.9f, 0.4f) : ratio > 0.25f ? new Color(1f, 0.8f, 0.2f) : new Color(1f, 0.3f, 0.3f);

            // 대기실에서는 이름 뒤에 준비 표시
            string label = p.Nickname;
            if (!p.InMatch && (_phase == ClientPhase.Lobby || _phase == ClientPhase.Countdown)) label += ready ? " [준비]" : "";
            if (v.Name.text != label) v.Name.text = label;

            // 방향 점 (내 캐릭터는 예측한 방향)
            int fdx = v.IsMe ? _me.FacingDx : p.FacingDx;
            int fdy = v.IsMe ? _me.FacingDy : p.FacingDy;
            Vector3 dir = new Vector3(fdx, fdy, 0);
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.right;
            v.Facing.transform.localPosition = dir.normalized * 0.38f;
            v.Facing.enabled = alive;
        }

        private void DrawLocalPlayer()
        {
            if (_views.TryGetValue(_myPlayerId, out PlayerView v))
            {
                v.Target = _me.WorldPosition;
                v.Root.transform.position = v.Target;
                if (v.Last != null) ApplyPlayerVisual(v, v.Last);
            }
        }

        private void RemoveMissingViews(HashSet<int> seen)
        {
            var gone = new List<int>();
            foreach (var id in _views.Keys) if (!seen.Contains(id)) gone.Add(id);
            foreach (int id in gone)
            {
                if (_views[id].Root != null) Destroy(_views[id].Root);
                _views.Remove(id);
            }
        }

        // ─────────────────────────────────────────
        // 총알 · 아이템
        // ─────────────────────────────────────────
        private void SyncBullets(List<RemoteBullet> bullets)
        {
            var alive = new HashSet<int>();
            foreach (var b in bullets)
            {
                alive.Add(b.BulletId);
                Vector3 pos = PlayerState.GridToWorld(b.X, b.Y);
                _bulletTargets[b.BulletId] = pos;

                if (_bullets.ContainsKey(b.BulletId)) continue;

                Color c = b.OwnerId == 0 ? GameConfig.ColorBulletEnv
                        : b.OwnerId == _myPlayerId ? GameConfig.ColorBulletMine : GameConfig.ColorBullet;
                _bullets[b.BulletId] = SpriteFactory.CreateSpriteObject($"Bullet_{b.BulletId}", SpriteFactory.Circle,
                    c, pos, 0.28f, 15, null);
            }

            var gone = new List<int>();
            foreach (var id in _bullets.Keys) if (!alive.Contains(id)) gone.Add(id);
            foreach (int id in gone)
            {
                if (_bullets[id] != null) Destroy(_bullets[id]);
                _bullets.Remove(id);
                _bulletTargets.Remove(id);
            }
        }

        private void ClearBullets()
        {
            foreach (var g in _bullets.Values) if (g != null) Destroy(g);
            _bullets.Clear();
            _bulletTargets.Clear();
        }

        private void SyncItems(List<RemoteItem> items)
        {
            var alive = new HashSet<int>();
            foreach (var it in items)
            {
                alive.Add(it.ItemId);
                if (_items.ContainsKey(it.ItemId)) continue;

                Vector3 pos = PlayerState.GridToWorld(it.X, it.Y);
                GameObject go = SpriteFactory.CreateSpriteObject($"Item_{it.ItemId}", SpriteFactory.Square,
                    ItemState.ColorOf(it.Kind), pos, 0.55f, 5, null);
                TextMesh tm = MakeText(go.transform, "Letter", ItemState.LetterOf(it.Kind), 48, 0.11f, Color.white, 6);
                tm.transform.localPosition = Vector3.zero;
                _items[it.ItemId] = go;
            }

            var gone = new List<int>();
            foreach (var id in _items.Keys) if (!alive.Contains(id)) gone.Add(id);
            foreach (int id in gone)
            {
                if (_items[id] != null) Destroy(_items[id]);
                _items.Remove(id);
            }
        }

        private void ClearWorld()
        {
            foreach (var v in _views.Values) if (v.Root != null) Destroy(v.Root);
            _views.Clear();
            foreach (var g in _items.Values) if (g != null) Destroy(g);
            _items.Clear();
            ClearBullets();
            ClearMapState();
            foreach (var f in _fx) if (f.Go != null) Destroy(f.Go);
            _fx.Clear();
        }

        // ─────────────────────────────────────────
        // 효과
        // ─────────────────────────────────────────
        private void FloatText(Vector3 pos, string text, Color color)
        {
            GameObject go = new GameObject("FloatText");
            go.transform.position = pos + new Vector3(0, 0.9f, 0);
            TextMesh tm = MakeText(go.transform, "T", text, 48, 0.07f, color, 30);
            _fx.Add(new Fx { Go = go, Life = 0.9f, MaxLife = 0.9f, Velocity = new Vector3(0, 1.2f, 0), Text = tm });
        }

        private void Ring(Vector3 pos, Color color, float grow, float life)
        {
            GameObject go = SpriteFactory.CreateSpriteObject("Ring", SpriteFactory.Circle, color, pos, 0.4f, 7, null);
            _fx.Add(new Fx { Go = go, Life = life, MaxLife = life, GrowTo = grow, Sprite = go.GetComponent<SpriteRenderer>() });
        }

        private void SkillEffect(int character, Vector3 pos)
        {
            switch (character)
            {
                case 0: Ring(pos, new Color(1f, 0.85f, 0.95f, 0.6f), 1.4f, 0.35f); break;   // 깡총
                case 1: Ring(pos, new Color(1f, 0.55f, 0.25f, 0.45f), 3.2f, 0.45f); break;  // 포효 — 주변 8칸
                case 2: Ring(pos, new Color(1f, 0.6f, 0.2f, 0.5f), 1.2f, 0.25f); break;     // 부채꼴
                case 3: Ring(pos, new Color(0.7f, 0.75f, 0.8f, 0.6f), 1.3f, 2.0f); break;   // 껍질
            }
        }

        private void MuzzleFlash(int dx, int dy)
        {
            Vector3 pos = _me.WorldPosition + new Vector3(dx, dy, 0).normalized * 0.5f;
            Ring(pos, new Color(1f, 0.95f, 0.5f, 0.7f), 0.6f, 0.08f);
        }

        /// <summary>매 프레임 — 보간 · 효과 · 경고 깜빡임</summary>
        private void UpdateView()
        {
            // 다른 사람은 보간 (5주차) — 초당 30번 오는 위치 사이를 부드럽게
            foreach (var kv in _views)
            {
                PlayerView v = kv.Value;
                if (v.Root == null) continue;
                if (!v.IsMe)
                    v.Root.transform.position = Vector3.Lerp(v.Root.transform.position, v.Target, Time.deltaTime * 14f);

                if (v.FlashTime > 0f)
                {
                    v.FlashTime -= Time.deltaTime;
                    v.Body.color = Color.white;
                }
                else if (v.Last != null && v.Last.Alive && (v.Last.Flags & GameConfig.FLAG_INVINCIBLE) == 0)
                {
                    v.Body.color = GameConfig.CharColors[Mathf.Clamp(v.Last.Character, 0, 3)];
                }
            }

            foreach (var kv in _bullets)
            {
                if (kv.Value == null) continue;
                if (_bulletTargets.TryGetValue(kv.Key, out Vector3 t))
                    kv.Value.transform.position = Vector3.Lerp(kv.Value.transform.position, t, Time.deltaTime * 22f);
            }

            // 붕괴 경고 깜빡임
            float a = 0.35f + 0.4f * Mathf.Abs(Mathf.Sin(Time.time * 10f));
            for (int x = 0; x < GameConfig.MAP_WIDTH; x++)
                for (int y = 0; y < GameConfig.MAP_HEIGHT; y++)
                    if (_warnObjs[x, y] != null)
                    {
                        var sr = _warnObjs[x, y].GetComponent<SpriteRenderer>();
                        Color c = GameConfig.ColorWarn; c.a = a; sr.color = c;
                    }

            // 효과
            for (int i = _fx.Count - 1; i >= 0; i--)
            {
                Fx f = _fx[i];
                f.Life -= Time.deltaTime;
                if (f.Go == null || f.Life <= 0f)
                {
                    if (f.Go != null) Destroy(f.Go);
                    _fx.RemoveAt(i);
                    continue;
                }

                float t = 1f - f.Life / f.MaxLife;
                f.Go.transform.position += f.Velocity * Time.deltaTime;
                if (f.GrowTo > 0f) f.Go.transform.localScale = Vector3.one * Mathf.Lerp(0.4f, f.GrowTo, t);
                if (f.Text != null) { Color c = f.Text.color; c.a = 1f - t; f.Text.color = c; }
                if (f.Sprite != null) { Color c = f.Sprite.color; c.a = Mathf.Min(c.a, 1f - t); f.Sprite.color = c; }
            }
        }
    }
}
