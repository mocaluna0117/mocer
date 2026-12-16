using UnityEngine;
using UnityEngine.UI;

namespace Mocer.Hud
{
    /// <summary>
    /// 針の回転計（タコメーター。2026-12-16 にゼロヨンの画面に入れた。docs/ui.md の 5 節「本物のメーター風」）。
    ///  ・盤: 0 から、回転の上限の少し上まで。1000rpm ごとに数字、250rpm ごとに目盛り。回転の上限から先は赤
    ///  ・針: 差し色の橙。0rpm が左下（7 時半）、いちばん上が右下（4 時半）で、270 度回る
    ///  ・印: 緑 = いまのギアから上げるのにいちばん速い回転（シフトのランプが緑になる回転）、橙 = 発進の回転（ローンチ）
    ///  ・盤の中: 上に AT / MT と TCS、下にギア（大きく）と速度。盤の外の上（シフトのランプの上）に、いまの様子（シフト！・空転中など）
    /// uGUI の Image と Text だけで組み立てる（画像のファイルは使わない）。速さを出す計算はしない（表示だけ）。
    /// </summary>
    public class Tachometer
    {
        /// <summary>回転計の大きさ（直径）[画面の点。1280×720 を基準]。</summary>
        public const float Size = 250f;

        const float Radius = Size * 0.5f;
        const float TickOuter = Radius - 9f; // 目盛りの外側（ふちの内側）

        RectTransform root, ticks, needle, shiftMarker, launchMarker, statusBack;
        Text gearText, speedText, modeText, statusText;
        Font font;
        float builtMax = -1f, builtRedline = -1f;

        /// <summary>回転計の一番外の枠（置き場所を変えるとき・テスト用）。</summary>
        public RectTransform Root => root;

        /// <summary>いまの針の角度 [度]（0 = 真上、+ = 左回り）。テスト用。</summary>
        public float NeedleAngle => needle == null ? 0f : Mathf.DeltaAngle(0f, needle.localEulerAngles.z);

        /// <summary>盤のいちばん上の回転 [rpm]（回転の上限の 500rpm 上を、1000 の倍数に切り上げた値）。</summary>
        public static float ScaleMax(float redline) => Mathf.Ceil((redline + 500f) / 1000f) * 1000f;

        /// <summary>その回転を指す針の角度 [度]（0 = 真上、+ = 左回り。0rpm で +135、いちばん上で -135）。</summary>
        public static float Angle(float rpm, float max) => 135f - 270f * Mathf.Clamp01(rpm / Mathf.Max(1f, max));

        /// <summary>角度の向き（長さ 1）。0 = 真上、+ = 左回り。</summary>
        static Vector2 Dir(float angle)
        {
            float a = angle * Mathf.Deg2Rad;
            return new Vector2(-Mathf.Sin(a), Mathf.Cos(a));
        }

        /// <summary>回転計を作る。corner は親のどの角に置くか（(1, 0) = 右下）、offset はそこからのずれ。</summary>
        public void Build(Transform parent, Font font, Vector2 corner, Vector2 offset)
        {
            this.font = font;
            var go = new GameObject("Tachometer", typeof(RectTransform));
            go.layer = 5;
            root = (RectTransform)go.transform;
            root.SetParent(parent, false);
            root.anchorMin = root.anchorMax = root.pivot = corner;
            root.anchoredPosition = offset;
            root.sizeDelta = new Vector2(Size, Size);

            // 盤: 外側のふち（少し明るい茶色がかった灰色）と、内側の黒い盤
            Disc(root, Size, new Color(0.26f, 0.23f, 0.2f, 0.95f));
            Disc(root, Size - 6f, new Color(0.055f, 0.048f, 0.042f, 0.92f));
            ticks = Child(root, "Ticks");

            // 盤の中の文字。真ん中は針の軸なので、上半分に AT / MT と単位、下半分にギア（大きく）と速度を置く
            modeText = Label(root, new Vector2(0f, 50f), 120f, 18f, 12, FontStyle.Bold, HudStyle.Muted);
            Label(root, new Vector2(0f, 30f), 120f, 14f, 10, FontStyle.Normal, HudStyle.Muted).text = "×1000rpm";
            gearText = Label(root, new Vector2(0f, -32f), 80f, 56f, 50, FontStyle.Bold, HudStyle.Text);
            speedText = Label(root, new Vector2(0f, -70f), 100f, 24f, 20, FontStyle.Bold, HudStyle.Text);
            Label(root, new Vector2(0f, -88f), 100f, 14f, 10, FontStyle.Normal, HudStyle.Muted).text = "km/h";

            // いまの様子（シフト！・空転中など）は、盤の外の上（シフトのランプのさらに上）に、小さな板に載せて出す
            // （盤の中は数字と針で混むので。ランプは DragHUD が回転計の上 6〜28 に置く）
            statusBack = Bar(root, new Vector2(StatusWidth, 26f), HudStyle.Panel(false, 0.85f), "StatusBack");
            statusBack.anchoredPosition = new Vector2(0f, Radius + StatusAbove);
            statusText = Label(statusBack, Vector2.zero, StatusWidth, 26f, 15, FontStyle.Bold, HudStyle.Text);

            // 印（緑 = シフトのいちばん速い回転、橙 = 発進の回転）。盤のふちの外側へ少しはみ出す、太い目盛り
            shiftMarker = Bar(root, new Vector2(6f, 20f), HudStyle.Good, "ShiftMarker");
            launchMarker = Bar(root, new Vector2(6f, 20f), HudStyle.Accent, "LaunchMarker");

            // 針（軸のまわりに回す。軸は盤の真ん中）と、真ん中の軸
            needle = Bar(root, new Vector2(5f, Radius * 0.8f), HudStyle.Accent, "Needle");
            needle.pivot = new Vector2(0.5f, 0.1f);
            needle.anchoredPosition = Vector2.zero;
            Disc(root, 16f, new Color(0.18f, 0.16f, 0.14f, 1f));
            Disc(root, 7f, HudStyle.Accent);
        }

        /// <summary>いまの様子の板の幅と、盤の中心からの高さ（シフトのランプ 6〜28 の上）。</summary>
        const float StatusWidth = 232f, StatusAbove = 47f;

        /// <summary>
        /// 表示を変える。shiftRpm・launchRpm が 0 以下なら、その印を出さない。
        /// </summary>
        public void Set(float rpm, float redline, float shiftRpm, float launchRpm, string gear, float speedKmh, string mode,
                        string status, Color statusColor)
        {
            if (root == null) return;
            float max = ScaleMax(redline);
            if (!Mathf.Approximately(max, builtMax) || !Mathf.Approximately(redline, builtRedline)) BuildTicks(max, redline);

            needle.localRotation = Quaternion.Euler(0f, 0f, Angle(rpm, max));
            PlaceMarker(shiftMarker, shiftRpm, max);
            PlaceMarker(launchMarker, launchRpm, max);
            gearText.text = gear;
            speedText.text = speedKmh.ToString("0");
            modeText.text = mode;
            statusText.text = status;
            statusText.color = statusColor;
            statusBack.gameObject.SetActive(!string.IsNullOrEmpty(status));
        }

        /// <summary>いまの様子（「シフト！（E）」など。出していなければ空）。テスト用。</summary>
        public string Status => statusBack != null && statusBack.gameObject.activeSelf ? statusText.text : "";

        void PlaceMarker(RectTransform marker, float rpm, float max)
        {
            bool show = rpm > 0f && rpm <= max;
            marker.gameObject.SetActive(show);
            if (!show) return;
            float a = Angle(rpm, max);
            marker.anchoredPosition = Dir(a) * (TickOuter - 4f);
            marker.localRotation = Quaternion.Euler(0f, 0f, a);
        }

        /// <summary>目盛りと数字を作り直す（車を替えて回転の上限が変わったとき）。</summary>
        void BuildTicks(float max, float redline)
        {
            builtMax = max;
            builtRedline = redline;
            for (int i = ticks.childCount - 1; i >= 0; i--) Object.Destroy(ticks.GetChild(i).gameObject);

            // 回転の上限から先の赤い帯（細かい目盛りを並べて、帯に見せる）
            for (float r = redline; r <= max + 1f; r += 50f)
            {
                RectTransform band = Bar(ticks, new Vector2(4f, 6f), new Color(HudStyle.Bad.r, HudStyle.Bad.g, HudStyle.Bad.b, 0.85f), "RedBand");
                float a = Angle(r, max);
                band.anchoredPosition = Dir(a) * (TickOuter - 3f);
                band.localRotation = Quaternion.Euler(0f, 0f, a);
            }
            // 目盛り（250rpm ごと。1000rpm ごとは長く、数字も付ける）
            for (float r = 0f; r <= max + 1f; r += 250f)
            {
                bool major = Mathf.RoundToInt(r) % 1000 == 0;
                bool red = r >= redline - 1f;
                float length = major ? 15f : 7f;
                Color color = red ? HudStyle.Bad : major ? HudStyle.Text : HudStyle.Muted;
                RectTransform tick = Bar(ticks, new Vector2(major ? 3f : 2f, length), color, "Tick");
                float a = Angle(r, max);
                tick.anchoredPosition = Dir(a) * (TickOuter - 7f - length * 0.5f);
                tick.localRotation = Quaternion.Euler(0f, 0f, a);
                if (major)
                {
                    Text n = Label(ticks, Dir(a) * (TickOuter - 36f), 30f, 20f, 15, FontStyle.Bold, red ? HudStyle.Bad : HudStyle.Text);
                    n.text = (Mathf.RoundToInt(r) / 1000).ToString();
                }
            }
        }

        // ---- 部品 ----

        static RectTransform Child(RectTransform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = Vector2.zero;
            return rt;
        }

        static void Disc(RectTransform parent, float diameter, Color color)
        {
            RectTransform rt = Child(parent, "Disc");
            rt.sizeDelta = new Vector2(diameter, diameter);
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = HudStyle.Circle;
            image.color = color;
            image.raycastTarget = false;
        }

        static RectTransform Bar(RectTransform parent, Vector2 size, Color color, string name)
        {
            RectTransform rt = Child(parent, name);
            rt.sizeDelta = size;
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rt;
        }

        Text Label(RectTransform parent, Vector2 position, float width, float height, int size, FontStyle style, Color color)
        {
            RectTransform rt = Child(parent, "Label");
            rt.anchoredPosition = position;
            rt.sizeDelta = new Vector2(width, height);
            var text = rt.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }
    }
}
