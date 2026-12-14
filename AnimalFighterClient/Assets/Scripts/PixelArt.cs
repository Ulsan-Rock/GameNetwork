using System.Collections.Generic;
using UnityEngine;

namespace AnimalFighter
{
    /// <summary>
    /// 도트 그래픽 불러오기
    ///
    ///   그림 : Assets/Resources/PixelArt/*.png  (tools/pixelart/make_pixelart.py 가 한 점씩 찍어서 만든 것)
    ///          못 찾으면 StreamingAssets/PixelArt/*.png 에서 (Build 폴더의 실행 파일)
    ///   크기 : 16 x 16 픽셀 = 맵 한 칸 (총알은 8 x 8 = 반 칸)
    ///
    ///   ★ 흐릿해지지 않게 점 필터(Point)로 바꾸고, 스프라이트도 여기서 직접 만듭니다.
    ///     가져오기 설정이 어떻게 되어 있든 똑같이 보이게 하려고요.
    ///
    ///   그림을 못 찾으면 null — 그때는 예전처럼 원 · 네모로 그립니다 (게임은 그대로 됨).
    /// </summary>
    public static class PixelArt
    {
        public const float PIXELS_PER_CELL = 16f;

        public static readonly string[] CharCodes = { "rabbit", "bear", "fox", "turtle" };

        private static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>();
        private static int _available = -1;

        /// <summary>도트 그래픽을 쓸 수 있나 (그림 하나를 시험 삼아 읽어 봄)</summary>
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

        /// <summary>
        /// 실행 파일 옆 폴더에서 PNG 읽기 — AnimalFighter_Data/StreamingAssets/PixelArt/이름.png
        ///   Unity 에디터에서 빌드하면 Resources 안에 들어가지만,
        ///   이미 빌드된 플레이어에 코드만 바꿔 넣은 실행 파일(Build 폴더)은 그림을 여기서 읽습니다.
        /// </summary>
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

        /// <summary>
        /// 캐릭터 그림 — 바라보는 방향 · 걷는 프레임
        ///   옆 그림은 오른쪽을 보고 있어서, 왼쪽은 뒤집어(flip) 씁니다.
        ///   대각선은 옆 그림으로.
        /// </summary>
        // 캐릭터 그림은 매 프레임 쓰므로 이름 문자열을 만들지 않고 배열에 담아 둠 [캐릭터, 방향, 프레임]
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

        /// <summary>총알 — 쏜 사람 캐릭터마다 다름 (0 = 맵 총알)</summary>
        public static Sprite Projectile(int ownerCharacter)
            => ownerCharacter < 0 ? Get("proj_env") : Get($"proj_{CharCodes[Mathf.Clamp(ownerCharacter, 0, 3)]}");

        /// <summary>맵마다 바닥 · 벽 (0 자기장 = 풀밭 · 1 총알 난사 = 돌바닥 · 2 땅 붕괴 = 흙)</summary>
        public static string Theme(int mapKind)
        {
            switch (mapKind)
            {
                case 1:  return "stone";
                case 2:  return "dirt";
                default: return "grass";
            }
        }

        /// <summary>칸마다 바닥 무늬를 섞되, 같은 칸은 항상 같은 무늬 (꽃 타일은 가끔)</summary>
        public static Sprite Floor(string theme, int x, int y)
        {
            int h = (x * 73856093) ^ (y * 19349663);
            h = (h ^ (h >> 13)) & 0x7fffffff;
            int variant = h % 10 == 0 ? 3 : h % 3;
            return Get($"tile_{theme}_{variant}");
        }
    }
}
