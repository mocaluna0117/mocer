using UnityEngine;
using UnityEngine.UI;

namespace Mocer.Hud
{
    /// <summary>
    /// 画面（UI）の色と、板の作り（docs/ui.md の 2 節。2026-12-16 にゼロヨンの画面から使い始めた）。
    /// 形・文字・余白は共通で、色だけを「裏」（峠・埠頭・街。夜の暖かい色）と「表」（サーキット・公式の大会。整った紺）で変える。
    /// 差し色は橙（ナトリウム灯の色。峠のトンネルの照明と同じ #FF8C33）。
    /// </summary>
    public static class HudStyle
    {
        /// <summary>差し色の橙（#FF8C33）。大事な数字・賭け金・回転計の針に使う。</summary>
        public static readonly Color Accent = new Color(1f, 0.55f, 0.2f);
        /// <summary>文字の白（#F2F2F2）。</summary>
        public static readonly Color Text = new Color(0.95f, 0.95f, 0.95f);
        /// <summary>目立たせない文字の灰色（#9AA0A6）。</summary>
        public static readonly Color Muted = new Color(0.6f, 0.63f, 0.65f);
        /// <summary>良い知らせの緑・悪い知らせの赤（いまの画面と同じ色）。</summary>
        public static readonly Color Good = new Color(0.35f, 1f, 0.45f);
        public static readonly Color Bad = new Color(1f, 0.3f, 0.25f);

        /// <summary>裏の場面の板（少し茶色がかった黒、#1A1612）。</summary>
        public static readonly Color PanelUra = new Color(0.102f, 0.086f, 0.07f);
        /// <summary>表の場面の板（少し明るい紺、#16213A）。</summary>
        public static readonly Color PanelOmote = new Color(0.086f, 0.13f, 0.227f);

        /// <summary>板の色（裏か表か・透け具合）。</summary>
        public static Color Panel(bool omote, float alpha)
        {
            Color c = omote ? PanelOmote : PanelUra;
            c.a = alpha;
            return c;
        }

        /// <summary>
        /// 板の上のふちに、差し色の細い線を引く（大事な板だけ。上質に見せつつ、どれが大事な欄かを分かりやすくする）。
        /// </summary>
        public static Image AccentLine(RectTransform panel, float thickness = 2f)
        {
            var go = new GameObject("AccentLine", typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(panel, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, thickness);
            var image = go.AddComponent<Image>();
            image.color = Accent;
            image.raycastTarget = false;
            return image;
        }

        static Sprite circle;

        /// <summary>
        /// ふちのなめらかな丸（白）。回転計の盤・針の軸・ランプに使う。画像のファイルは作らず、ゲームを動かしたときにコードで描く
        /// （素材の使用許諾の心配がない）。
        /// </summary>
        public static Sprite Circle
        {
            get
            {
                if (circle != null) return circle;
                const int size = 128;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "HudCircle", wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color32[size * size];
                float r = size * 0.5f;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                        float a = Mathf.Clamp01(r - 1f - d + 0.5f); // ふちの 1 画素ぶんだけ、なめらかに透ける
                        pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                    }
                texture.SetPixels32(pixels);
                texture.Apply();
                circle = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
                circle.name = "HudCircle";
                return circle;
            }
        }
    }
}
