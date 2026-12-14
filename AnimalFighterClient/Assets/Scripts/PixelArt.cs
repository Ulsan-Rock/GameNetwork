using System.Collections.Generic;
using UnityEngine;

namespace AnimalFighter
{
    public static class PixelArt
    {
        public const float PIXELS_PER_CELL = 16f;

        public static readonly string[] CharCodes = { "rabbit", "bear", "fox", "turtle" };

        private static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>();
        private static int _available = -1;

        public static bool Available
        {
            get
            {
                if (_available < 0) _available = Get("tile_grass_0") != null ? 1 : 0;
                return _available == 1;
            }
        }

        public static Sprite Get(string name)
        {
            if (_cache.TryGetValue(name, out Sprite cached)) return cached;

            Sprite sprite = null;
            Texture2D tex = Resources.Load<Texture2D>("PixelArt/" + name);
            if (tex == null) tex = LoadFromStreamingAssets(name);
            if (tex != null)
            {
                tex.filterMode = FilterMode.Point;
                tex.wrapMode   = TextureWrapMode.Clamp;
                sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                                       new Vector2(0.5f, 0.5f), PIXELS_PER_CELL);
                sprite.name = name;
            }
            else
            {
                Debug.LogWarning($"[도트] PixelArt/{name} 을(를) 찾지 못했습니다");
            }

            _cache[name] = sprite;
            return sprite;
        }

        private static Texture2D LoadFromStreamingAssets(string name)
        {
            try
            {
                string path = System.IO.Path.Combine(Application.streamingAssetsPath, "PixelArt", name + ".png");
                if (!System.IO.File.Exists(path)) return null;

                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(System.IO.File.ReadAllBytes(path))) return null;
                tex.name = name;
                return tex;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[도트] {name}.png 읽기 실패 : {ex.Message}");
                return null;
            }
        }

        private static readonly string[] Views = { "down", "up", "side" };
        private static readonly Sprite[] _charSprites = new Sprite[4 * 3 * 2];
        private static readonly bool[]   _charLoaded  = new bool[4 * 3 * 2];

        public static Sprite Character(int character, int dx, int dy, int frame, out bool flipX)
        {
            int c = Mathf.Clamp(character, 0, 3);
            int view;
            flipX = false;

            if (dx != 0)      { view = 2; flipX = dx < 0; }
            else if (dy > 0)  view = 1;
            else              view = 0;

            int f = frame & 1;
            int i = (c * 3 + view) * 2 + f;
            if (!_charLoaded[i])
            {
                _charSprites[i] = Get($"char_{CharCodes[c]}_{Views[view]}_{f}");
                _charLoaded[i] = true;
            }
            return _charSprites[i];
        }

        public static Sprite Portrait(int character)
            => Get($"char_{CharCodes[Mathf.Clamp(character, 0, 3)]}_down_0");

        public static Sprite Item(int kind)
        {
            switch (kind)
            {
                case 0:  return Get("item_heal");
                case 1:  return Get("item_shoes");
                case 2:  return Get("item_chili");
                default: return Get("item_shield");
            }
        }

        public static Sprite Projectile(int ownerCharacter)
            => ownerCharacter < 0 ? Get("proj_env") : Get($"proj_{CharCodes[Mathf.Clamp(ownerCharacter, 0, 3)]}");

        public static string Theme(int mapKind)
        {
            switch (mapKind)
            {
                case 1:  return "stone";
                case 2:  return "dirt";
                default: return "grass";
            }
        }

        public static Sprite Floor(string theme, int x, int y)
        {
            int h = (x * 73856093) ^ (y * 19349663);
            h = (h ^ (h >> 13)) & 0x7fffffff;
            int variant = h % 10 == 0 ? 3 : h % 3;
            return Get($"tile_{theme}_{variant}");
        }
    }
}
