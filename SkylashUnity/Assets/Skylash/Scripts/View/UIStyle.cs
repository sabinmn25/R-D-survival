using UnityEngine;

namespace Skylash
{
    /// <summary>
    /// Shared IMGUI look: a Korean-capable OS font, rounded panels and a 1920x1080 virtual canvas scaled to the screen.
    /// </summary>
    public static class UIStyle
    {
        public static Font Font;
        public static Texture2D Pixel, Rounded, RoundedOutline, Vignette;
        public static GUIStyle Title, H1, H2, Body, Small, Tiny, Center, CenterBig, Button, ButtonBig, Field, Panel, Box, Num, Toggle;

        public static readonly Color Accent = Util.Hex("#FF7A2F");
        public static readonly Color Accent2 = Util.Hex("#2EC4B6");
        public static readonly Color PanelColor = new Color(0.06f, 0.07f, 0.1f, 0.82f);
        public static readonly Color Text = new Color(0.95f, 0.96f, 0.98f);
        public static readonly Color Muted = new Color(0.68f, 0.72f, 0.8f);
        public static readonly Color Danger = Util.Hex("#FF4D5E");

        public static float Scale { get; private set; } = 1f;
        public static float W { get; private set; } = 1920f;
        public static float H { get; private set; } = 1080f;

        static bool s_Ready;

        public static void Ensure()
        {
            if (s_Ready) return;
            s_Ready = true;

            // OS fonts with Hangul first; the built-in fallback has no Korean glyphs.
            string[] names = { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "AppleGothic", "Noto Sans CJK KR", "Noto Sans KR", "NanumGothic", "Arial Unicode MS", "Arial" };
            try { Font = Font.CreateDynamicFontFromOSFont(names, 20); }
            catch (System.Exception) { Font = null; }

            Pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            Pixel.SetPixel(0, 0, Color.white);
            Pixel.Apply();
            Rounded = RoundedTex(32, 10, false);
            RoundedOutline = RoundedTex(32, 10, true);
            Vignette = MakeVignette(128);

            Title = Make(96, FontStyle.Bold, TextAnchor.MiddleLeft);
            H1 = Make(40, FontStyle.Bold, TextAnchor.MiddleLeft);
            H2 = Make(28, FontStyle.Bold, TextAnchor.MiddleLeft);
            Body = Make(22, FontStyle.Normal, TextAnchor.UpperLeft);
            Body.wordWrap = true;
            Small = Make(18, FontStyle.Normal, TextAnchor.UpperLeft);
            Small.wordWrap = true;
            Tiny = Make(15, FontStyle.Normal, TextAnchor.UpperLeft);
            Center = Make(24, FontStyle.Bold, TextAnchor.MiddleCenter);
            CenterBig = Make(64, FontStyle.Bold, TextAnchor.MiddleCenter);
            Num = Make(30, FontStyle.Bold, TextAnchor.MiddleCenter);

            Button = new GUIStyle(GUI.skin != null ? GUI.skin.button : new GUIStyle())
            {
                font = Font,
                fontSize = 22,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(10, 10, 10, 10),
                padding = new RectOffset(12, 12, 8, 8),
            };
            Button.normal.background = Rounded;
            Button.hover.background = Rounded;
            Button.active.background = Rounded;
            Button.focused.background = Rounded;
            Button.normal.textColor = Button.hover.textColor = Button.active.textColor = Button.focused.textColor = Text;

            ButtonBig = new GUIStyle(Button) { fontSize = 26 };

            Field = new GUIStyle(GUI.skin != null ? GUI.skin.textField : new GUIStyle())
            {
                font = Font,
                fontSize = 24,
                alignment = TextAnchor.MiddleLeft,
                border = new RectOffset(10, 10, 10, 10),
                padding = new RectOffset(14, 14, 6, 6),
            };
            Field.normal.background = Field.focused.background = Field.hover.background = Field.active.background = Rounded;
            Field.normal.textColor = Field.focused.textColor = Field.hover.textColor = Field.active.textColor = Color.white;

            Toggle = new GUIStyle(GUI.skin != null ? GUI.skin.toggle : new GUIStyle()) { font = Font, fontSize = 18 };
            Toggle.normal.textColor = Toggle.onNormal.textColor = Toggle.hover.textColor = Toggle.onHover.textColor = Muted;

            Panel = new GUIStyle { border = new RectOffset(10, 10, 10, 10) };
            Panel.normal.background = Rounded;
            Box = new GUIStyle { border = new RectOffset(10, 10, 10, 10) };
            Box.normal.background = RoundedOutline;
        }

        static GUIStyle Make(int size, FontStyle style, TextAnchor anchor)
        {
            var s = new GUIStyle { font = Font, fontSize = size, fontStyle = style, alignment = anchor, richText = true };
            s.normal.textColor = Text;
            return s;
        }

        /// <summary>Call at the top of OnGUI: sets the virtual 1920x1080 canvas.</summary>
        public static void Begin()
        {
            Ensure();
            Scale = Mathf.Max(0.5f, Mathf.Min(Screen.width / 1920f, Screen.height / 1080f));
            W = Screen.width / Scale;
            H = Screen.height / Scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(Scale, Scale, 1f));
            if (Font != null) GUI.skin.font = Font;
        }

        public static Vector2 ScreenToGui(Vector3 screen) => new Vector2(screen.x / Scale, (Screen.height - screen.y) / Scale);

        public static void Rect(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Pixel);
            GUI.color = old;
        }

        public static void PanelRect(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.Box(r, GUIContent.none, Panel);
            GUI.color = old;
        }

        public static void Outline(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.Box(r, GUIContent.none, Box);
            GUI.color = old;
        }

        public static void Label(Rect r, string text, GUIStyle style, Color c, bool shadow = true)
        {
            var old = style.normal.textColor;
            if (shadow)
            {
                style.normal.textColor = new Color(0f, 0f, 0f, c.a * 0.7f);
                GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), text, style);
            }
            style.normal.textColor = c;
            GUI.Label(r, text, style);
            style.normal.textColor = old;
        }

        public static bool Btn(Rect r, string text, Color tint, GUIStyle style = null)
        {
            var old = GUI.backgroundColor;
            bool hover = r.Contains(Event.current.mousePosition);
            GUI.backgroundColor = hover ? Color.Lerp(tint, Color.white, 0.18f) : tint;
            bool clicked = GUI.Button(r, text, style ?? Button);
            GUI.backgroundColor = old;
            if (clicked) Sfx.Play2D(SfxId.Click, 0.6f);
            return clicked;
        }

        public static void Bar(Rect r, float value01, Color fill, Color back)
        {
            Rect(r, back);
            Rect(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value01), r.height), fill);
        }

        public static void Line(Vector2 a, Vector2 b, float width, Color c)
        {
            var matrix = GUI.matrix;
            Vector2 d = b - a;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            float len = d.magnitude;
            GUIUtility.RotateAroundPivot(angle, a);
            Rect(new Rect(a.x, a.y - width * 0.5f, len, width), c);
            GUI.matrix = matrix;
        }

        static Texture2D RoundedTex(int size, int radius, bool outline)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                    float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    float a = Mathf.Clamp01(radius - d + 0.5f);
                    if (outline) a *= Mathf.Clamp01(d - (radius - 2.5f) + 0.5f) + (x < 2 || y < 2 || x >= size - 2 || y >= size - 2 ? 1f : 0f);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(a)));
                }
            t.Apply();
            return t;
        }

        static Texture2D MakeVignette(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) / 1.414f;
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((r - 0.45f) / 0.55f))));
                }
            t.Apply();
            return t;
        }
    }
}
