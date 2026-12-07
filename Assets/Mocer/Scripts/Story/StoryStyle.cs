using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Story
{
    /// <summary>
    /// ストーリーの画面の色と、仮の絵（丸い形の画像）を作る。
    /// 色は docs/ui.md の方向: 落ち着いた上質な作り。「裏」の場面は夜の暖かい色、差し色は峠のトンネルの照明と同じ橙。
    /// 人物の絵は、ユーザーが VRoid Studio で 3D の人を作るまでの仮のもの（影絵のようなシルエット）。
    /// </summary>
    public static class StoryStyle
    {
        public static readonly Color Accent = new Color(1f, 0.58f, 0.22f);           // 差し色の橙（ナトリウム灯）
        public static readonly Color PanelColor = new Color(0.035f, 0.04f, 0.055f, 0.93f);
        public static readonly Color TextColor = new Color(0.95f, 0.94f, 0.92f);
        public static readonly Color NarrationColor = new Color(0.78f, 0.82f, 0.9f);
        public static readonly Color SubColor = new Color(0.62f, 0.64f, 0.68f);
        public static readonly Color BackTop = new Color(0.03f, 0.035f, 0.06f);       // 夜空の色
        public static readonly Color BackBottom = new Color(0.13f, 0.085f, 0.06f);    // 下の方は暖かい色（街灯の明かり）

        /// <summary>人物ごとの、仮の絵の色（話していないときは暗くする）。</summary>
        public static Color SilhouetteColor(string speaker)
        {
            switch (speaker)
            {
                case "透": return new Color(0.30f, 0.36f, 0.46f);   // 冷静 → 青みのある灰色
                case "鷲尾": return new Color(0.42f, 0.33f, 0.25f); // 職人 → 油の染みた茶色
                case "御堂": return new Color(0.55f, 0.56f, 0.62f);
                default: return new Color(0.35f, 0.35f, 0.38f);
            }
        }

        /// <summary>主人公（透）は左、ほかの人は右に立つ。</summary>
        public static bool StandsLeft(string speaker) => speaker == "透";

        static Sprite circle, gradient, glow;

        /// <summary>ふちのなめらかな白い丸（人物の頭と肩の形に使う）。</summary>
        public static Sprite Circle
        {
            get
            {
                if (circle == null) circle = MakeSprite(128, (x, y) => Mathf.Clamp01((1f - Mathf.Sqrt(x * x + y * y)) * 48f));
                return circle;
            }
        }

        /// <summary>中心ほど明るい、ぼんやりした丸（街灯の明かり）。</summary>
        public static Sprite Glow
        {
            get
            {
                if (glow == null) glow = MakeSprite(128, (x, y) => { float d = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)); return d * d; });
                return glow;
            }
        }

        /// <summary>上から下へ、夜空の色から暖かい色に変わる背景。</summary>
        public static Sprite Gradient
        {
            get
            {
                if (gradient == null)
                {
                    var tex = new Texture2D(1, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                    var pixels = new List<Color>();
                    for (int i = 0; i < 128; i++) pixels.Add(Color.Lerp(BackBottom, BackTop, i / 127f));
                    tex.SetPixels(pixels.ToArray());
                    tex.Apply();
                    gradient = Sprite.Create(tex, new Rect(0, 0, 1, 128), new Vector2(0.5f, 0.5f));
                }
                return gradient;
            }
        }

        /// <summary>-1〜1 の座標で明るさ（不透明度）を決めて、白い画像を作る。</summary>
        static Sprite MakeSprite(int size, System.Func<float, float, float> alpha)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha(u, v));
                }
            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        /// <summary>Enter・スペース・クリック・ゲームパッドの A（決定）を、いま押したか。</summary>
        public static bool AdvancePressed()
        {
            var keys = UnityEngine.InputSystem.Keyboard.current;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            return (keys != null && (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame || keys.spaceKey.wasPressedThisFrame))
                || (mouse != null && mouse.leftButton.wasPressedThisFrame)
                || (pad != null && pad.buttonSouth.wasPressedThisFrame);
        }

        /// <summary>早送り（Tab かゲームパッドの Y を押している間）。</summary>
        public static bool FastForwardHeld()
        {
            var keys = UnityEngine.InputSystem.Keyboard.current;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            return (keys != null && keys.tabKey.isPressed) || (pad != null && pad.buttonNorth.isPressed);
        }
    }
}
