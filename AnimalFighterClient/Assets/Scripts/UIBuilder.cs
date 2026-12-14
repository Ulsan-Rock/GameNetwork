using UnityEngine;
using UnityEngine.UI;

namespace AnimalFighter
{
    /// <summary>
    /// 코드로 UI를 만들어주는 유틸리티
    /// Canvas, Text 등을 런타임에 생성합니다.
    /// </summary>
    public static class UIBuilder
    {
        private static Font _defaultFont;

        /// <summary>
        /// 한글이 확실히 나오는 OS 폰트를 먼저 씁니다
        ///   Unity 내장 폰트(LegacyRuntime = Arial)에는 한글이 없어서, 한글은 OS 폰트로 "대신" 그려집니다.
        ///   그 대신 그리기가 안 되는 환경이 있어서(글자가 통째로 안 보임) 처음부터 한글 폰트를 고릅니다.
        ///   Windows 에는 "맑은 고딕"이 기본으로 깔려 있습니다.
        /// </summary>
        private static readonly string[] KoreanFonts =
            { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "NanumGothic", "나눔고딕", "Noto Sans CJK KR", "Noto Sans KR" };

        public static Font DefaultFont
        {
            get
            {
                if (_defaultFont == null)
                {
                    // 1. 이 PC 에 있는 한글 폰트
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

                    // 2. Unity 6 내장 폰트
                    if (_defaultFont == null)
                        _defaultFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

                    // 구버전 대응
                    if (_defaultFont == null)
                        _defaultFont = Resources.GetBuiltinResource<Font>("Arial.ttf");

                    // 그래도 없으면 OS 폰트
                    if (_defaultFont == null)
                        _defaultFont = Font.CreateDynamicFontFromOSFont("Arial", 16);

                    Debug.Log($"[UI] 폰트 : {(_defaultFont != null ? string.Join(", ", _defaultFont.fontNames ?? new string[0]) : "없음")}");
                }
                return _defaultFont;
            }
        }

        /// <summary>화면 전체를 덮는 Canvas 생성</summary>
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

        /// <summary>텍스트 생성</summary>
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
            text.raycastTarget = false;     // 글자는 클릭 대상이 아님 — 마우스를 움직일 때마다 검사할 대상을 줄임 (버튼은 배경이 받음)
            text.fontSize  = fontSize;
            text.color     = color;
            text.alignment = alignment;
            text.fontStyle = style;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow   = VerticalWrapMode.Overflow;

            return text;
        }

        /// <summary>배경 패널 생성</summary>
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

        // ═══════════════════════════════════════
        // [애니멀 파이터] 입력칸 (닉네임 · 채팅)
        //
        //   InputField 를 쓰면 한글 조합(IME)이 Windows 에서 그대로 됩니다.
        //   InputField 는 EventSystem 이 있어야 키보드 입력을 받습니다.
        // ═══════════════════════════════════════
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

        /// <summary>
        /// 가로 막대 (HP 바 · 쿨타임 바) — 바탕 + 채움
        /// 채움 비율은 SetBar 로 바꿉니다 (anchorMax.x 를 0~1 로)
        /// </summary>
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

        /// <summary>
        /// [애니멀 파이터] 누를 수 있는 버튼 (준비 버튼 등)
        /// </summary>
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

        /// <summary>그림 하나 (도트 초상화 등) — 픽셀이 뭉개지지 않게 비율 유지</summary>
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
