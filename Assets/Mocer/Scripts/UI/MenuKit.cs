using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Mocer.Hud
{
    /// <summary>
    /// メニュー（タイトル・一時停止・設定）の画面の部品を作る道具。
    /// 位置は 1280×720 の画面を基準にした「左上からの距離」で指定する。
    /// </summary>
    public class MenuKit
    {
        public static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.08f, 0.9f);
        public static readonly Color ButtonColor = new Color(0.22f, 0.25f, 0.3f, 1f);
        public static readonly Color AccentColor = new Color(0.85f, 0.25f, 0.2f, 1f);
        public static readonly Color Grey = new Color(0.6f, 0.62f, 0.66f);

        static Font sharedFont;

        /// <summary>日本語を表示できるOSのフォント（Mac → Windows の順に探す）。</summary>
        public static Font JapaneseFont
        {
            get
            {
                if (sharedFont == null)
                    sharedFont = Font.CreateDynamicFontFromOSFont(new[] { "Hiragino Sans", "Hiragino Kaku Gothic ProN", "Yu Gothic UI", "Meiryo", "Arial" }, 16);
                return sharedFont;
            }
        }

        /// <summary>クリックやキー操作でボタンを押せるようにする仕組み（EventSystem）が無ければ作る。</summary>
        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null || Object.FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<InputSystemUIInputModule>();
        }

        /// <summary>全体の音量をセーブの値に合わせる（テスト中は 0）。</summary>
        public static void ApplyVolume()
        {
            AudioListener.volume = Mocer.Audio.GameAudio.Muted ? 0f : Mathf.Clamp01(Mocer.Save.GameProfile.Current.masterVolume);
        }

        /// <summary>画面いっぱいの Canvas を作る。sortingOrder が大きいほど手前に出る。</summary>
        public static RectTransform CreateCanvas(Transform parent, string name, int sortingOrder, out Canvas canvas)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.layer = 5;
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            return (RectTransform)go.transform;
        }

        /// <summary>画面全体をおおう半透明の幕。</summary>
        public static RectTransform Dim(RectTransform parent, float alpha)
        {
            var go = new GameObject("Dim", typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            go.AddComponent<Image>().color = new Color(0f, 0f, 0f, alpha);
            return rt;
        }

        /// <summary>画面の中央に置く枠。</summary>
        public static RectTransform CenterPanel(RectTransform parent, float width, float height, float offsetY = 0f)
        {
            var go = new GameObject("Panel", typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, offsetY);
            rt.sizeDelta = new Vector2(width, height);
            go.AddComponent<Image>().color = PanelColor;
            return rt;
        }

        public static RectTransform Place(GameObject go, RectTransform parent, float x, float y, float width, float height)
        {
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static Text Label(RectTransform parent, float x, float y, float width, float height, int size,
                                 FontStyle style = FontStyle.Normal, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            RectTransform rt = Place(new GameObject("Label", typeof(RectTransform)), parent, x, y, width, height);
            var text = rt.gameObject.AddComponent<Text>();
            text.font = JapaneseFont;
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = anchor;
            text.color = Color.white;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        public static Button Button(RectTransform parent, float x, float y, float width, float height, string label,
                                    UnityEngine.Events.UnityAction onClick, int fontSize = 16)
        {
            RectTransform rt = Place(new GameObject("Button", typeof(RectTransform)), parent, x, y, width, height);
            // 色の設定を済ませてから有効にする（先に有効にすると、最初の色が白のまま残る）
            rt.gameObject.SetActive(false);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = Color.white; // 色はボタンの状態ごとの色（下）で決める
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.normalColor = ButtonColor;
            colors.highlightedColor = new Color(0.34f, 0.38f, 0.45f, 1f);
            colors.selectedColor = AccentColor;   // キーボード・ゲームパッドで選んでいるボタンは赤
            colors.pressedColor = new Color(0.6f, 0.18f, 0.15f, 1f);
            colors.colorMultiplier = 1f;
            button.colors = colors;
            if (onClick != null) button.onClick.AddListener(onClick);
            Text text = Label(rt, 0, 0, width, height, fontSize, FontStyle.Bold, TextAnchor.MiddleCenter);
            text.text = label;
            rt.gameObject.SetActive(true);
            return button;
        }

        /// <summary>ボタンの文字を変える。</summary>
        public static void SetLabel(Button button, string label)
        {
            Text t = button.GetComponentInChildren<Text>();
            if (t != null) t.text = label;
        }

        public static Slider Slider(RectTransform parent, float x, float y, float width, float min, float max, float value,
                                    UnityEngine.Events.UnityAction<float> onChange)
        {
            RectTransform rt = Place(new GameObject("Slider", typeof(RectTransform)), parent, x, y, width, 22f);
            rt.gameObject.SetActive(false); // ボタンと同じく、色を決めてから有効にする
            var slider = rt.gameObject.AddComponent<Slider>();

            RectTransform background = Place(new GameObject("Background", typeof(RectTransform)), rt, 0, 8, width, 6);
            background.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.2f);

            RectTransform fillArea = Place(new GameObject("Fill Area", typeof(RectTransform)), rt, 0, 8, width, 6);
            RectTransform fill = Place(new GameObject("Fill", typeof(RectTransform)), fillArea, 0, 0, 0, 6);
            fill.anchorMin = new Vector2(0f, 0f);
            fill.anchorMax = new Vector2(0f, 1f);
            fill.pivot = new Vector2(0.5f, 0.5f);
            fill.anchoredPosition = Vector2.zero;
            fill.sizeDelta = Vector2.zero;
            fill.gameObject.AddComponent<Image>().color = AccentColor;

            RectTransform handleArea = Place(new GameObject("Handle Area", typeof(RectTransform)), rt, 0, 0, width, 22);
            RectTransform handle = Place(new GameObject("Handle", typeof(RectTransform)), handleArea, 0, 0, 16, 22);
            handle.pivot = new Vector2(0.5f, 0.5f);
            handle.anchoredPosition = Vector2.zero;
            handle.sizeDelta = new Vector2(16f, 0f);
            Image handleImage = handle.gameObject.AddComponent<Image>();
            handleImage.color = Color.white;

            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            ColorBlock colors = slider.colors;
            colors.selectedColor = new Color(1f, 0.6f, 0.5f);
            colors.highlightedColor = new Color(1f, 0.8f, 0.7f);
            slider.colors = colors;
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.SetValueWithoutNotify(value);
            slider.onValueChanged.AddListener(onChange);
            rt.gameObject.SetActive(true);
            return slider;
        }

        /// <summary>キーボードやゲームパッドで、上から順にボタンを選べるようにつなぐ。</summary>
        public static void LinkVertical(params Selectable[] items)
        {
            for (int i = 0; i < items.Length; i++)
            {
                Navigation n = items[i].navigation;
                n.mode = Navigation.Mode.Explicit;
                n.selectOnUp = items[(i - 1 + items.Length) % items.Length];
                n.selectOnDown = items[(i + 1) % items.Length];
                n.selectOnLeft = null;
                n.selectOnRight = null;
                items[i].navigation = n;
            }
        }

        /// <summary>この部品をキーボード・ゲームパッドで選んだ状態にする。</summary>
        public static void Select(Selectable item)
        {
            if (item == null) return;
            EventSystem es = EventSystem.current;
            if (es == null) return;
            es.SetSelectedGameObject(null);
            es.SetSelectedGameObject(item.gameObject);
        }
    }
}
