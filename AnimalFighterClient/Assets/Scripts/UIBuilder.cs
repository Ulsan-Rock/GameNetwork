using UnityEngine;
using UnityEngine.UI;

namespace AnimalFighter
{
    public static class UIBuilder
    {
        private static Font _defaultFont;

        private static readonly string[] KoreanFonts =
            { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "NanumGothic", "나눔고딕", "Noto Sans CJK KR", "Noto Sans KR" };

        public static Font DefaultFont
        {
            get
            {
                if (_defaultFont == null)
                {
                    try
                    {
                        var installed = new System.Collections.Generic.HashSet<string>(Font.GetOSInstalledFontNames());
                        var use = new System.Collections.Generic.List<string>();
                        foreach (string f in KoreanFonts) if (installed.Contains(f)) use.Add(f);
                        if (use.Count > 0)
                        {
                            use.Add("Arial");
                            _defaultFont = Font.CreateDynamicFontFromOSFont(use.ToArray(), 16);
                        }
                    }
                    catch { _defaultFont = null; }

                    if (_defaultFont == null)
                        _defaultFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

                    if (_defaultFont == null)
                        _defaultFont = Resources.GetBuiltinResource<Font>("Arial.ttf");

                    if (_defaultFont == null)
                        _defaultFont = Font.CreateDynamicFontFromOSFont("Arial", 16);

                    Debug.Log($"[UI] 폰트 : {(_defaultFont != null ? string.Join(", ", _defaultFont.fontNames ?? new string[0]) : "없음")}");
                }
                return _defaultFont;
            }
        }

        public static Canvas CreateCanvas(string name)
        {
            GameObject go = new GameObject(name);

            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            CanvasScaler scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode         = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight  = 0.5f;

            go.AddComponent<GraphicRaycaster>();

            return canvas;
        }

        public static Text CreateText(
            Transform parent, string name, string content,
            int fontSize, Color color,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 anchoredPos, Vector2 sizeDelta,
            TextAnchor alignment = TextAnchor.MiddleLeft,
            FontStyle style = FontStyle.Normal)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);

            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin        = anchorMin;
            rt.anchorMax        = anchorMax;
            rt.pivot            = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta        = sizeDelta;

            Text text = go.AddComponent<Text>();
            text.text      = content;
            text.font      = DefaultFont;
            text.raycastTarget = false;
            text.fontSize  = fontSize;
            text.color     = color;
            text.alignment = alignment;
            text.fontStyle = style;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow   = VerticalWrapMode.Overflow;

            return text;
        }

        public static Image CreatePanel(
            Transform parent, string name, Color color,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 anchoredPos, Vector2 sizeDelta)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);

            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin        = anchorMin;
            rt.anchorMax        = anchorMax;
            rt.pivot            = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta        = sizeDelta;

            Image img = go.AddComponent<Image>();
            img.color = color;

            return img;
        }

        public static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>() != null) return;

            GameObject go = new GameObject("EventSystem");
            go.AddComponent<UnityEngine.EventSystems.EventSystem>();
            go.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
        }

        public static InputField CreateInputField(
            Transform parent, string name, string placeholder, int fontSize,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 anchoredPos, Vector2 sizeDelta)
        {
            EnsureEventSystem();

            Image bg = CreatePanel(parent, name, new Color(0.03f, 0.04f, 0.09f, 0.85f),
                                   anchorMin, anchorMax, pivot, anchoredPos, sizeDelta);

            Text text = CreateText(bg.transform, "Text", "", fontSize, Color.white,
                                   Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f),
                                   Vector2.zero, new Vector2(-16, -4), TextAnchor.MiddleLeft);
            text.supportRichText    = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow   = VerticalWrapMode.Truncate;

            Text ph = CreateText(bg.transform, "Placeholder", placeholder, fontSize,
                                 new Color(0.55f, 0.60f, 0.72f),
                                 Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f),
                                 Vector2.zero, new Vector2(-16, -4), TextAnchor.MiddleLeft, FontStyle.Italic);
            ph.horizontalOverflow = HorizontalWrapMode.Wrap;

            InputField input = bg.gameObject.AddComponent<InputField>();
            input.textComponent  = text;
            input.placeholder    = ph;
            input.lineType       = InputField.LineType.SingleLine;
            input.characterLimit = 100;
            input.targetGraphic  = bg;
            return input;
        }

        public static Image CreateBar(Transform parent, string name, Color back, Color fill,
                                      Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
                                      Vector2 anchoredPos, Vector2 sizeDelta)
        {
            Image bg = CreatePanel(parent, name, back, anchorMin, anchorMax, pivot, anchoredPos, sizeDelta);
            Image fg = CreatePanel(bg.transform, "Fill", fill,
                                   Vector2.zero, Vector2.one, new Vector2(0, 0.5f), Vector2.zero, Vector2.zero);
            return fg;
        }

        public static void SetBar(Image fill, float ratio)
        {
            if (fill == null) return;
            RectTransform rt = fill.rectTransform;
            rt.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
        }

        public static Button CreateButton(
            Transform parent, string name, string label, int fontSize, Color color,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 anchoredPos, Vector2 sizeDelta, out Text text)
        {
            EnsureEventSystem();
            Image bg = CreatePanel(parent, name, color, anchorMin, anchorMax, pivot, anchoredPos, sizeDelta);
            Button btn = bg.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            ColorBlock cb = btn.colors;
            cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            cb.pressedColor     = new Color(0.8f, 0.8f, 0.8f, 1f);
            btn.colors = cb;

            text = CreateText(bg.transform, "Label", label, fontSize, Color.white,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            text.raycastTarget = false;
            return btn;
        }

        public static Image CreateImage(Transform parent, string name, Sprite sprite,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            Image img = CreatePanel(parent, name, Color.white, anchorMin, anchorMax, pivot, anchoredPos, sizeDelta);
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            img.enabled = sprite != null;
            return img;
        }
    }
}
