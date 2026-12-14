using System.Collections.Generic;
using UnityEngine;

namespace AnimalFighter
{
    public partial class GameManager
    {
        private class PlayerView
        {
            public GameObject     Root;
            public SpriteRenderer Body;
            public SpriteRenderer Shadow;
            public SpriteRenderer Marker;
            public SpriteRenderer Bubble;
            public SpriteRenderer Ring;
            public SpriteRenderer Facing;
            public TextMesh       Letter;
            public TextMesh       Name;
            public Transform      HpFill;
            public SpriteRenderer HpFillSr;
            public GameObject     HpBack;
            public Vector3        Target;
            public float          FlashTime;
            public int            Character = -1;
            public bool           IsMe;
            public RemotePlayer   Last;
            public int            GridX = int.MinValue, GridY = int.MinValue;
            public float          MovedAt = -10f;
        }

        private class Fx
        {
            public GameObject Go;
            public float Life, MaxLife;
            public Vector3 Velocity;
            public float GrowTo;
            public TextMesh Text;
            public SpriteRenderer Sprite;
            public bool Pooled;
        }

        private Transform _boardRoot;
        private bool _pixel;
        private string _theme = "";
        private readonly Dictionary<int, PlayerView> _views   = new Dictionary<int, PlayerView>();
        private readonly Dictionary<int, GameObject> _items   = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, SpriteRenderer> _bullets = new Dictionary<int, SpriteRenderer>();
        private readonly Dictionary<int, Vector3>    _bulletTargets = new Dictionary<int, Vector3>();
        private readonly List<Fx> _fx = new List<Fx>();

        private readonly bool[,] _holes = new bool[GameConfig.MAP_WIDTH, GameConfig.MAP_HEIGHT];
        private readonly GameObject[,] _holeObjs = new GameObject[GameConfig.MAP_WIDTH, GameConfig.MAP_HEIGHT];
        private readonly GameObject[,] _warnObjs = new GameObject[GameConfig.MAP_WIDTH, GameConfig.MAP_HEIGHT];
        private readonly List<SpriteRenderer> _warnList = new List<SpriteRenderer>();
        private readonly GameObject[] _zoneStrips = new GameObject[4];

        private readonly SpriteRenderer[,] _tiles = new SpriteRenderer[GameConfig.MAP_WIDTH, GameConfig.MAP_HEIGHT];
        private readonly SpriteRenderer[,] _storm = new SpriteRenderer[GameConfig.MAP_WIDTH, GameConfig.MAP_HEIGHT];
        private readonly List<SpriteRenderer> _walls = new List<SpriteRenderer>();

        private bool IsHole(int x, int y) => GameConfig.IsInside(x, y) && _holes[x, y];

        private const int ORDER_TILE = -10, ORDER_HOLE = -8, ORDER_STORM = -6, ORDER_WARN = -5,
                          ORDER_ITEM = 4, ORDER_SHADOW = 6, ORDER_BODY = 9, ORDER_BUBBLE = 11,
                          ORDER_BULLET = 15, ORDER_HP = 18, ORDER_NAME = 20, ORDER_MARKER = 21;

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
            cam.backgroundColor    = GameConfig.ColorBackground;
            cam.clearFlags         = CameraClearFlags.SolidColor;
            _cam = cam;
            FitCamera();
        }

        private Camera _cam;
        private int _fitW, _fitH;

        private void FitCamera()
        {
            if (_cam == null || (_fitW == Screen.width && _fitH == Screen.height)) return;
            _fitW = Screen.width;
            _fitH = Screen.height;
            if (_fitW <= 0 || _fitH <= 0) return;

            if (_scaler != null) _scaler.matchWidthOrHeight = (float)_fitW / _fitH > 16f / 9f ? 1f : 0f;
            float s = Mathf.Min(_fitW / 1280f, _fitH / 720f);

            float side   = (SIDE_W + MARGIN * 2) * s;
            float top    = (TOP_H + MARGIN) * s;
            float bottom = 36f * s;
            float availW = _fitW - side * 2, availH = _fitH - top - bottom;

            float ppu = Mathf.Min(availW / (GameConfig.MAP_WIDTH + 2), availH / (GameConfig.MAP_HEIGHT + 2));
            if (ppu <= 1f) return;

            _cam.orthographicSize   = _fitH / (2f * ppu);
            float boardCenter       = bottom + availH * 0.5f;
            _cam.transform.position = new Vector3(0, (_fitH * 0.5f - boardCenter) / ppu, -10);
        }

        private void BuildBoard()
        {
            _boardRoot = new GameObject("Board").transform;
            _pixel = PixelArt.Available;

            GameObject bg = SpriteFactory.CreateSpriteObject("Background", SpriteFactory.Square,
                GameConfig.ColorBoard, Vector3.zero, 1f, -20, _boardRoot);
            bg.transform.localScale = new Vector3(GameConfig.MAP_WIDTH + 0.3f, GameConfig.MAP_HEIGHT + 0.3f, 1f);

            if (_pixel)
            {
                for (int y = 0; y < GameConfig.MAP_HEIGHT; y++)
                    for (int x = 0; x < GameConfig.MAP_WIDTH; x++)
                    {
                        _tiles[x, y] = MakeSprite($"Tile_{x}_{y}", null, PlayerState.GridToWorld(x, y), ORDER_TILE, _boardRoot);
                        _storm[x, y] = MakeSprite($"Storm_{x}_{y}", PixelArt.Get("tile_storm"), PlayerState.GridToWorld(x, y), ORDER_STORM, _boardRoot);
                        _storm[x, y].enabled = false;
                    }

                for (int x = -1; x <= GameConfig.MAP_WIDTH; x++)
                    for (int y = -1; y <= GameConfig.MAP_HEIGHT; y++)
                    {
                        bool edge = x == -1 || y == -1 || x == GameConfig.MAP_WIDTH || y == GameConfig.MAP_HEIGHT;
                        if (!edge) continue;
                        _walls.Add(MakeSprite($"Wall_{x}_{y}", null, PlayerState.GridToWorld(x, y), ORDER_TILE, _boardRoot));
                    }

                ApplyTheme(0);
            }
            else
            {
                for (int y = 0; y < GameConfig.MAP_HEIGHT; y++)
                    for (int x = 0; x < GameConfig.MAP_WIDTH; x++)
                        SpriteFactory.CreateSpriteObject($"Grid_{x}_{y}", SpriteFactory.Circle,
                            GameConfig.ColorGrid, PlayerState.GridToWorld(x, y), 0.12f, -15, _boardRoot);

                for (int i = 0; i < 4; i++)
                {
                    _zoneStrips[i] = SpriteFactory.CreateSpriteObject($"Zone_{i}", SpriteFactory.Square,
                        GameConfig.ColorZone, Vector3.zero, 1f, ORDER_STORM, _boardRoot);
                    _zoneStrips[i].SetActive(false);
                }
            }
        }

        private static SpriteRenderer MakeSprite(string name, Sprite sprite, Vector3 pos, int order, Transform parent)
        {
            GameObject go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = pos;
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            return sr;
        }

        private readonly Stack<SpriteRenderer> _spritePool = new Stack<SpriteRenderer>();
        private int _poolCreated, _poolReused;

        private SpriteRenderer RentSprite(Sprite sprite, Color color, Vector3 pos, float scale, int order)
        {
            SpriteRenderer sr = null;
            while (_spritePool.Count > 0 && sr == null) sr = _spritePool.Pop();
            if (sr != null) { sr.gameObject.SetActive(true); _poolReused++; }
            else            { sr = new GameObject("Pooled").AddComponent<SpriteRenderer>(); _poolCreated++; }

            Transform t = sr.transform;
            t.SetPositionAndRotation(pos, Quaternion.identity);
            t.localScale    = Vector3.one * scale;
            sr.sprite       = sprite;
            sr.color        = color;
            sr.flipX        = false;
            sr.sortingOrder = order;
            return sr;
        }

        private void ReturnSprite(SpriteRenderer sr)
        {
            if (sr == null) return;
            sr.gameObject.SetActive(false);
            _spritePool.Push(sr);
        }

        private void ApplyTheme(int mapKind)
        {
            if (!_pixel) return;
            string theme = PixelArt.Theme(mapKind);
            if (theme == _theme) return;
            _theme = theme;

            for (int y = 0; y < GameConfig.MAP_HEIGHT; y++)
                for (int x = 0; x < GameConfig.MAP_WIDTH; x++)
                    _tiles[x, y].sprite = PixelArt.Floor(theme, x, y);

            Sprite wall = PixelArt.Get($"wall_{theme}");
            foreach (var w in _walls) w.sprite = wall;
        }

        private void SetZone(int x1, int y1, int x2, int y2)
        {
            if (_pixel)
            {
                for (int x = 0; x < GameConfig.MAP_WIDTH; x++)
                    for (int y = 0; y < GameConfig.MAP_HEIGHT; y++)
                        _storm[x, y].enabled = x < x1 || x > x2 || y < y1 || y > y2;
                return;
            }

            float left   = x1 - (GameConfig.MAP_WIDTH  - 1) * 0.5f - 0.5f;
            float right  = x2 - (GameConfig.MAP_WIDTH  - 1) * 0.5f + 0.5f;
            float bottom = y1 - (GameConfig.MAP_HEIGHT - 1) * 0.5f - 0.5f;
            float top    = y2 - (GameConfig.MAP_HEIGHT - 1) * 0.5f + 0.5f;
            float W = GameConfig.MAP_WIDTH * 0.5f, H = GameConfig.MAP_HEIGHT * 0.5f;

            SetStrip(0, -W, left, -H, H);
            SetStrip(1, right, W, -H, H);
            SetStrip(2, left, right, -H, bottom);
            SetStrip(3, left, right, top, H);
        }

        private void SetStrip(int i, float x0, float x1, float y0, float y1)
        {
            GameObject g = _zoneStrips[i];
            if (g == null) return;
            if (x1 - x0 < 0.01f || y1 - y0 < 0.01f) { g.SetActive(false); return; }
            g.SetActive(true);
            g.transform.position   = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, 0);
            g.transform.localScale = new Vector3(x1 - x0, y1 - y0, 1);
        }

        private void SetHole(int x, int y)
        {
            if (!GameConfig.IsInside(x, y) || _holes[x, y]) return;
            _holes[x, y] = true;

            if (_pixel)
                _holeObjs[x, y] = MakeSprite($"Hole_{x}_{y}", PixelArt.Get("tile_hole"), PlayerState.GridToWorld(x, y), ORDER_HOLE, _boardRoot).gameObject;
            else
                _holeObjs[x, y] = SpriteFactory.CreateSpriteObject($"Hole_{x}_{y}", SpriteFactory.Square,
                    GameConfig.ColorHole, PlayerState.GridToWorld(x, y), 0.96f, ORDER_HOLE, _boardRoot);

            Ring(PlayerState.GridToWorld(x, y), new Color(0.75f, 0.6f, 0.45f, 0.6f), 1.2f, 0.3f);
        }

        private void SetWarn(int x, int y, bool on)
        {
            if (!GameConfig.IsInside(x, y)) return;
            if (on && _warnObjs[x, y] == null)
            {
                GameObject warn = SpriteFactory.CreateSpriteObject($"Warn_{x}_{y}", SpriteFactory.Square,
                    GameConfig.ColorWarn, PlayerState.GridToWorld(x, y), 0.92f, ORDER_WARN, _boardRoot);
                if (_pixel)
                {
                    SpriteRenderer crack = MakeSprite("Crack", PixelArt.Get("tile_crack"), PlayerState.GridToWorld(x, y), ORDER_WARN + 1, warn.transform);
                    crack.transform.localScale = Vector3.one / 0.92f;
                }
                _warnObjs[x, y] = warn;
                _warnList.Add(warn.GetComponent<SpriteRenderer>());
            }
            else if (!on && _warnObjs[x, y] != null)
            {
                _warnList.Remove(_warnObjs[x, y].GetComponent<SpriteRenderer>());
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
            _warnList.Clear();
            SetZone(0, 0, GameConfig.MAP_WIDTH - 1, GameConfig.MAP_HEIGHT - 1);
        }

        private PlayerView GetOrCreateView(RemotePlayer p)
        {
            if (_views.TryGetValue(p.PlayerId, out PlayerView v)) return v;

            v = new PlayerView { IsMe = p.PlayerId == _myPlayerId };
            Vector3 pos = PlayerState.GridToWorld(p.X, p.Y);

            v.Root = new GameObject($"Player_{p.PlayerId}");
            v.Root.transform.position = pos;
            v.Target = pos;
            Transform t = v.Root.transform;

            if (_pixel)
            {
                v.Shadow = MakeSprite("Shadow", PixelArt.Get("shadow"), pos, ORDER_SHADOW, t);
                v.Body   = MakeSprite("Body", PixelArt.Character(p.Character, 0, -1, 0, out _), pos, ORDER_BODY, t);
                v.Bubble = MakeSprite("Bubble", PixelArt.Get("bubble"), pos, ORDER_BUBBLE, t);
                v.Bubble.transform.localScale = Vector3.one * 1.1f;
                v.Bubble.enabled = false;
                if (v.IsMe)
                {
                    v.Marker = MakeSprite("Marker", PixelArt.Get("marker"), pos + new Vector3(0, 1.25f, 0), ORDER_MARKER, t);
                }
            }
            else
            {
                v.Ring = SpriteFactory.CreateSpriteObject("Ring", SpriteFactory.Circle,
                    v.IsMe ? GameConfig.ColorMe : new Color(0, 0, 0, 0.45f), pos, 0.98f, 8, t).GetComponent<SpriteRenderer>();
                v.Body = SpriteFactory.CreateSpriteObject("Body", SpriteFactory.Circle,
                    Color.white, pos, 0.82f, ORDER_BODY, t).GetComponent<SpriteRenderer>();
                v.Facing = SpriteFactory.CreateSpriteObject("Facing", SpriteFactory.Circle,
                    new Color(0.1f, 0.1f, 0.1f, 0.85f), pos, 0.2f, 11, t).GetComponent<SpriteRenderer>();
                v.Letter = MakeText(t, "Letter", "", 56, 0.075f, new Color(0.12f, 0.1f, 0.1f), 12);
                v.Letter.transform.localPosition = new Vector3(0, -0.02f, 0);
            }

            v.Name = MakeText(t, "Name", p.Nickname, 44, 0.065f,
                v.IsMe ? GameConfig.ColorMe : new Color(0.95f, 0.96f, 1f), ORDER_NAME);
            v.Name.transform.localPosition = new Vector3(0, 0.95f, 0);

            v.HpBack = SpriteFactory.CreateSpriteObject("HpBack", SpriteFactory.Square,
                new Color(0, 0, 0, 0.7f), pos, 1f, ORDER_HP, t);
            v.HpBack.transform.localPosition = new Vector3(0, 0.66f, 0);
            v.HpBack.transform.localScale = new Vector3(0.9f, 0.13f, 1);

            GameObject fill = SpriteFactory.CreateSpriteObject("HpFill", SpriteFactory.Square,
                new Color(0.3f, 0.9f, 0.4f), pos, 1f, ORDER_HP + 1, t);
            v.HpFill = fill.transform;
            v.HpFillSr = fill.GetComponent<SpriteRenderer>();
            v.HpFill.localPosition = new Vector3(0, 0.66f, 0);
            v.HpFill.localScale = new Vector3(0.86f, 0.09f, 1);

            v.GridX = p.X; v.GridY = p.Y;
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
            tm.font = UIBuilder.DefaultFont;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                if (tm.font != null) mr.sharedMaterial = tm.font.material;
                mr.sortingOrder = order;
            }
            return tm;
        }

        private void ApplyPlayerVisual(PlayerView v, RemotePlayer p)
        {
            v.Last = p;
            v.Character = p.Character;

            int gx = v.IsMe ? _me.X : p.X, gy = v.IsMe ? _me.Y : p.Y;
            if (gx != v.GridX || gy != v.GridY) { v.GridX = gx; v.GridY = gy; v.MovedAt = Time.time; }

            bool alive  = p.Alive;
            bool shield = (p.Flags & GameConfig.FLAG_SHIELD) != 0;
            bool inv    = (p.Flags & GameConfig.FLAG_INVINCIBLE) != 0;
            bool ready  = (p.Flags & GameConfig.FLAG_READY) != 0;

            if (_pixel) ApplyPixelBody(v, p, alive, shield, inv);
            else        ApplyShapeBody(v, p, alive, shield, inv);

            bool showHp = alive && (p.InMatch || _phase == ClientPhase.Playing || _phase == ClientPhase.Result);
            v.HpBack.SetActive(showHp);
            v.HpFill.gameObject.SetActive(showHp);
            float ratio = p.MaxHp > 0 ? Mathf.Clamp01((float)p.Hp / p.MaxHp) : 0f;
            v.HpFill.localScale = new Vector3(0.86f * ratio, 0.09f, 1);
            v.HpFill.localPosition = new Vector3(-0.43f * (1f - ratio), 0.66f, 0);
            v.HpFillSr.color = ratio > 0.5f ? new Color(0.3f, 0.9f, 0.4f) : ratio > 0.25f ? new Color(1f, 0.8f, 0.2f) : new Color(1f, 0.3f, 0.3f);

            string label = p.Nickname;
            if (!p.InMatch && (_phase == ClientPhase.Lobby || _phase == ClientPhase.Countdown)) label += ready ? " [준비]" : "";
            if (v.Name.text != label) v.Name.text = label;
            Color nameColor = v.IsMe ? GameConfig.ColorMe : new Color(0.95f, 0.96f, 1f);
            if (!alive) nameColor.a = 0.5f;
            v.Name.color = nameColor;
        }

        private void ApplyPixelBody(PlayerView v, RemotePlayer p, bool alive, bool shield, bool inv)
        {
            int fdx = v.IsMe ? _me.FacingDx : p.FacingDx;
            int fdy = v.IsMe ? _me.FacingDy : p.FacingDy;
            bool walking = Time.time - v.MovedAt < 0.25f;
            int frame = walking ? (int)(Time.time * 8f) & 1 : 0;

            Sprite sprite;
            bool flip = false;
            if (!alive)     sprite = PixelArt.Get("char_ghost");
            else if (inv)   sprite = PixelArt.Get("char_turtle_shell");
            else            sprite = PixelArt.Character(p.Character, fdx, fdy, frame, out flip);

            if (sprite != null) v.Body.sprite = sprite;
            v.Body.flipX = flip;
            v.Shadow.enabled = alive;
            v.Bubble.enabled = alive && shield;
            if (v.Marker != null) v.Marker.enabled = alive;
        }

        private void ApplyShapeBody(PlayerView v, RemotePlayer p, bool alive, bool shield, bool inv)
        {
            bool power = (p.Flags & GameConfig.FLAG_POWER) != 0;

            Color body = GameConfig.CharColors[Mathf.Clamp(p.Character, 0, 3)];
            if (!alive) body = new Color(0.45f, 0.45f, 0.5f, 0.45f);
            else if (inv) body = Color.Lerp(body, new Color(0.6f, 0.6f, 0.65f), 0.6f);
            v.Body.color = body;
            v.Letter.text = alive ? GameConfig.CharLetters[Mathf.Clamp(p.Character, 0, 3)] : "×";
            v.Letter.color = alive ? new Color(0.12f, 0.1f, 0.1f) : new Color(1f, 1f, 1f, 0.5f);

            Color ring = v.IsMe ? GameConfig.ColorMe : new Color(0, 0, 0, 0.45f);
            if (shield) ring = new Color(0.45f, 0.65f, 1f);
            if (power)  ring = new Color(1f, 0.35f, 0.15f);
            v.Ring.color = alive ? ring : new Color(0, 0, 0, 0.2f);

            int fdx = v.IsMe ? _me.FacingDx : p.FacingDx;
            int fdy = v.IsMe ? _me.FacingDy : p.FacingDy;
            Vector3 dir = new Vector3(fdx, fdy, 0);
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.right;
            v.Facing.transform.localPosition = dir.normalized * 0.38f;
            v.Facing.enabled = alive;
        }

        private Color BodyTint(PlayerView v)
        {
            if (v.Last == null) return Color.white;
            if (!v.Last.Alive) return new Color(1f, 1f, 1f, 0.7f);
            if (v.FlashTime > 0f) return new Color(1f, 0.35f, 0.35f);
            if ((v.Last.Flags & GameConfig.FLAG_POWER) != 0)
            {
                float k = 0.5f + 0.5f * Mathf.Sin(Time.time * 12f);
                return Color.Lerp(Color.white, new Color(1f, 0.55f, 0.45f), k);
            }
            return Color.white;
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

        private readonly HashSet<int> _seenIds = new HashSet<int>();

        private void RemoveMissingViews(HashSet<int> seen)
        {
            List<int> gone = _goneIds;
            gone.Clear();
            foreach (var id in _views.Keys) if (!seen.Contains(id)) gone.Add(id);
            foreach (int id in gone)
            {
                if (_views[id].Root != null) Destroy(_views[id].Root);
                _views.Remove(id);
            }
        }

        private readonly HashSet<int> _aliveIds = new HashSet<int>();
        private readonly List<int>    _goneIds  = new List<int>();

        private void SyncBullets(List<RemoteBullet> bullets)
        {
            HashSet<int> alive = _aliveIds;
            alive.Clear();
            foreach (var b in bullets)
            {
                alive.Add(b.BulletId);
                Vector3 pos = PlayerState.GridToWorld(b.X, b.Y);
                _bulletTargets[b.BulletId] = pos;

                if (_bullets.ContainsKey(b.BulletId)) continue;

                SpriteRenderer sr;
                if (_pixel)
                {
                    int ownerChar = -1;
                    if (b.OwnerId != 0 && _views.TryGetValue(b.OwnerId, out PlayerView owner)) ownerChar = owner.Character;
                    if (b.OwnerId == _myPlayerId) ownerChar = _me.Character;

                    sr = RentSprite(PixelArt.Projectile(ownerChar), Color.white, pos, 1.15f, ORDER_BULLET);
                    if (b.Dx != 0 || b.Dy != 0)
                        sr.transform.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(b.Dy, b.Dx) * Mathf.Rad2Deg);
                }
                else
                {
                    Color c = b.OwnerId == 0 ? GameConfig.ColorBulletEnv
                            : b.OwnerId == _myPlayerId ? GameConfig.ColorBulletMine : GameConfig.ColorBullet;
                    sr = RentSprite(SpriteFactory.Circle, c, pos, 0.28f, ORDER_BULLET);
                }
                _bullets[b.BulletId] = sr;
            }

            _goneIds.Clear();
            foreach (var id in _bullets.Keys) if (!alive.Contains(id)) _goneIds.Add(id);
            foreach (int id in _goneIds)
            {
                ReturnSprite(_bullets[id]);
                _bullets.Remove(id);
                _bulletTargets.Remove(id);
            }
        }

        private void ClearBullets()
        {
            foreach (var sr in _bullets.Values) ReturnSprite(sr);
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
                GameObject go;
                if (_pixel)
                {
                    go = MakeSprite($"Item_{it.ItemId}", PixelArt.Item(it.Kind), pos, ORDER_ITEM, null).gameObject;
                    go.transform.localScale = Vector3.one * 0.85f;
                }
                else
                {
                    go = SpriteFactory.CreateSpriteObject($"Item_{it.ItemId}", SpriteFactory.Square,
                        ItemState.ColorOf(it.Kind), pos, 0.55f, ORDER_ITEM, null);
                    TextMesh tm = MakeText(go.transform, "Letter", ItemState.LetterOf(it.Kind), 48, 0.11f, Color.white, ORDER_ITEM + 1);
                    tm.transform.localPosition = Vector3.zero;
                }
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
            foreach (var f in _fx) EndFx(f);
            _fx.Clear();
            ApplyTheme(0);
        }

        private void FloatText(Vector3 pos, string text, Color color)
        {
            GameObject go = new GameObject("FloatText");
            go.transform.position = pos + new Vector3(0, 1.1f, 0);
            TextMesh tm = MakeText(go.transform, "T", text, 48, 0.07f, color, 30);
            _fx.Add(new Fx { Go = go, Life = 0.9f, MaxLife = 0.9f, Velocity = new Vector3(0, 1.2f, 0), Text = tm });
        }

        private void Ring(Vector3 pos, Color color, float grow, float life)
        {
            SpriteRenderer sr = RentSprite(SpriteFactory.Circle, color, pos, 0.4f, 7);
            _fx.Add(new Fx { Go = sr.gameObject, Life = life, MaxLife = life, GrowTo = grow, Sprite = sr, Pooled = true });
        }

        private void SkillEffect(int character, Vector3 pos)
        {
            switch (character)
            {
                case 0: Ring(pos, new Color(1f, 0.85f, 0.95f, 0.6f), 1.4f, 0.35f); break;
                case 1: Ring(pos, new Color(1f, 0.55f, 0.25f, 0.45f), GameConfig.ROAR_RANGE * 2 + 1.2f, 0.45f); break;
                case 2: Ring(pos, new Color(1f, 0.6f, 0.2f, 0.5f), 1.2f, 0.25f); break;
                case 3: Ring(pos, new Color(0.7f, 0.75f, 0.8f, 0.6f), 1.3f, 0.6f); break;
            }
        }

        private void MuzzleFlash(int dx, int dy)
        {
            Vector3 pos = _me.WorldPosition + new Vector3(dx, dy, 0).normalized * 0.5f;
            Ring(pos, new Color(1f, 0.95f, 0.5f, 0.7f), 0.6f, 0.08f);
        }

        private void EndFx(Fx f)
        {
            if (f.Go == null) return;
            if (f.Pooled) ReturnSprite(f.Sprite);
            else Destroy(f.Go);
        }

        private void UpdateView()
        {
            float follow       = 1f - Mathf.Exp(-14f * Time.deltaTime);
            float bulletFollow = 1f - Mathf.Exp(-22f * Time.deltaTime);

            foreach (var kv in _views)
            {
                PlayerView v = kv.Value;
                if (v.Root == null) continue;

                if (!v.IsMe)
                    v.Root.transform.position = Vector3.Lerp(v.Root.transform.position, v.Target, follow);

                if (v.FlashTime > 0f) v.FlashTime -= Time.deltaTime;

                if (_pixel)
                {
                    if (v.Last != null) ApplyPixelBody(v, v.Last, v.Last.Alive,
                        (v.Last.Flags & GameConfig.FLAG_SHIELD) != 0, (v.Last.Flags & GameConfig.FLAG_INVINCIBLE) != 0);
                    v.Body.color = BodyTint(v);

                    bool walking = Time.time - v.MovedAt < 0.25f;
                    float bob = walking ? Mathf.Abs(Mathf.Sin(Time.time * 16f)) * 0.06f : 0f;
                    v.Body.transform.localPosition = new Vector3(0, bob, 0);
                    if (v.Marker != null)
                        v.Marker.transform.localPosition = new Vector3(0, 1.3f + Mathf.Sin(Time.time * 4f) * 0.06f, 0);
                }
                else if (v.FlashTime > 0f)
                {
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
                    kv.Value.transform.position = Vector3.Lerp(kv.Value.transform.position, t, bulletFollow);
            }

            if (_pixel)
                foreach (var kv in _items)
                    if (kv.Value != null)
                        kv.Value.transform.localScale = Vector3.one * (0.85f + Mathf.Sin(Time.time * 3f + kv.Key) * 0.04f);

            if (_warnList.Count > 0)
            {
                Color c = GameConfig.ColorWarn;
                c.a = 0.25f + 0.45f * Mathf.Abs(Mathf.Sin(Time.time * 10f));
                foreach (var sr in _warnList) if (sr != null) sr.color = c;
            }

            for (int i = _fx.Count - 1; i >= 0; i--)
            {
                Fx f = _fx[i];
                f.Life -= Time.deltaTime;
                if (f.Go == null || f.Life <= 0f)
                {
                    EndFx(f);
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
