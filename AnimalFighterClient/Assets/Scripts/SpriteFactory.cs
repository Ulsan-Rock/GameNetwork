using UnityEngine;

namespace AnimalFighter
{
    public static class SpriteFactory
    {
        private static Sprite _circleSprite;
        private static Sprite _squareSprite;

        public static Sprite Circle
        {
            get
            {
                if (_circleSprite == null)
                    _circleSprite = CreateCircle(64);
                return _circleSprite;
            }
        }

        public static Sprite Square
        {
            get
            {
                if (_squareSprite == null)
                    _squareSprite = CreateSquare();
                return _squareSprite;
            }
        }

        private static Sprite CreateCircle(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            float center = size * 0.5f;
            float radius = center - 1f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - center;
                    float dy = y + 0.5f - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    float alpha = Mathf.Clamp01(radius - dist);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite CreateSquare()
        {
            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;

            Color[] pixels = new Color[16];
            for (int i = 0; i < 16; i++) pixels[i] = Color.white;
            tex.SetPixels(pixels);
            tex.Apply();

            return Sprite.Create(tex, new Rect(0, 0, 4, 4),
                new Vector2(0.5f, 0.5f), 4);
        }

        public static GameObject CreateSpriteObject(
            string name, Sprite sprite, Color color,
            Vector3 position, float scale, int sortingOrder, Transform parent = null)
        {
            GameObject go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);

            go.transform.position   = position;
            go.transform.localScale = Vector3.one * scale;

            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite       = sprite;
            sr.color        = color;
            sr.sortingOrder = sortingOrder;

            return go;
        }
    }
}
