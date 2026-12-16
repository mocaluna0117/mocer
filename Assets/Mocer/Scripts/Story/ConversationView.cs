using Mocer.Hud;
using UnityEngine;
using UnityEngine.UI;

namespace Mocer.Story
{
    /// <summary>
    /// 会話の画面（docs/ui.md の 4 節: 画面の下に会話の箱、左右に人物の絵）。台詞のファイルの場面を 1 つ、順に見せる。
    /// 進め方: Enter・スペース・クリック・ゲームパッドの A。文字が出ている途中なら、残りを一度に出す。Tab を押している間は早送り。
    /// Esc を 2 回押すとタイトルへ戻る（StoryDirector が見る）。
    /// 人物の絵: 会話の絵（ユーザーが VRoid Studio で作った人を撮ったもの。StoryStyle.Portrait）があればそれを、
    /// 無ければ仮の絵（シルエット）を出す。話している人を明るく、ほかの人を暗くする。
    /// </summary>
    public class ConversationView : MonoBehaviour
    {
        const float CharsPerSecond = 45f;   // 文字が出る速さ
        const float InputDelay = 0.25f;     // 出てすぐは、前の画面で押したキーを拾わない

        StorySection section;
        int index = -1;
        float shown;          // いま出している文字の数（少しずつ増やす）
        float sinceStart;
        float fastTimer;

        Text nameText, bodyText, placeText, nextMark, titleText, guideText;

        /// <summary>画面の説明（ガイド）の色（人物の台詞の色と見分けやすい青。StoryDrive と同じ）。</summary>
        static readonly Color GuideColor = new Color(0.45f, 0.75f, 1f);

        /// <summary>いま出している画面の説明（@説明。無ければ空）。テスト用。</summary>
        public string GuideText => guideText != null ? guideText.text : "";
        Image left, right;    // 人物の絵（左 = 透、右 = ほかの人）
        RectTransform titleCard;
        float titleLeft;      // 章の名前を出しておく残りの秒数

        /// <summary>最後の台詞まで見終わったか。</summary>
        public bool Done { get; private set; }

        /// <summary>いま出している台詞（テスト用）。</summary>
        public StoryLine CurrentLine => section != null && index >= 0 && index < section.lines.Count ? section.lines[index] : null;

        /// <summary>会話の画面を作る。chapterTitle を渡すと、はじめに章の名前を出す。</summary>
        public static ConversationView Show(StorySection section, string chapterTitle = null)
        {
            var go = new GameObject("ConversationView");
            var view = go.AddComponent<ConversationView>();
            view.section = section ?? new StorySection { name = "(無い場面)" };
            view.Build(chapterTitle);
            view.Next();
            return view;
        }

        void Build(string chapterTitle)
        {
            MenuKit.EnsureEventSystem();
            RectTransform root = MenuKit.CreateCanvas(transform, "ConversationCanvas", 200, out _);

            // 背景: 夜空の色から暖かい色へ。真ん中の下に、街灯のぼんやりした明かり
            Image back = Stretch(new GameObject("Back", typeof(RectTransform)), root).gameObject.AddComponent<Image>();
            back.sprite = StoryStyle.Gradient;
            RectTransform glow = MenuKit.Place(new GameObject("Glow", typeof(RectTransform)), root, 240, 120, 800, 640);
            Image glowImage = glow.gameObject.AddComponent<Image>();
            glowImage.sprite = StoryStyle.Glow;
            glowImage.color = new Color(StoryStyle.Accent.r, StoryStyle.Accent.g, StoryStyle.Accent.b, 0.10f);
            glowImage.raycastTarget = false;

            // 人物の絵（頭の丸と、肩の大きな丸。画面の下で切れる）
            left = Silhouette(root, 120f);
            right = Silhouette(root, 800f);

            // 場所の名前（左上。橙の短い線と）
            RectTransform bar = MenuKit.Place(new GameObject("PlaceBar", typeof(RectTransform)), root, 48, 44, 4, 26);
            bar.gameObject.AddComponent<Image>().color = StoryStyle.Accent;
            placeText = MenuKit.Label(root, 62, 40, 700, 34, 20, FontStyle.Bold);
            placeText.color = StoryStyle.TextColor;
            placeText.text = section.place;
            bar.gameObject.SetActive(!string.IsNullOrEmpty(section.place));

            // 画面の説明（@説明。ガイド）: 走行ラインの色など、人物が言うと不自然なことを、上に青い縁の欄で出す（2026-12-08）
            if (!string.IsNullOrEmpty(section.guide))
            {
                RectTransform guide = MenuKit.Place(new GameObject("Guide", typeof(RectTransform)), root, 240, 84, 800, 96);
                guide.gameObject.AddComponent<Image>().color = new Color(0.03f, 0.06f, 0.10f, 0.9f);
                RectTransform edge = MenuKit.Place(new GameObject("Edge", typeof(RectTransform)), guide, 0, 0, 4, 96);
                edge.gameObject.AddComponent<Image>().color = GuideColor;
                Text title = MenuKit.Label(guide, 20, 8, 300, 22, 14, FontStyle.Bold);
                title.text = "ガイド";
                title.color = GuideColor;
                guideText = MenuKit.Label(guide, 20, 32, 764, 60, 16);
                guideText.color = StoryStyle.TextColor;
                guideText.alignment = TextAnchor.UpperLeft;
                guideText.horizontalOverflow = HorizontalWrapMode.Wrap;
                guideText.text = section.guide;
            }

            // 会話の箱（下）。上のふちに橙の細い線
            RectTransform box = MenuKit.Place(new GameObject("Box", typeof(RectTransform)), root, 90, 520, 1100, 172);
            box.gameObject.AddComponent<Image>().color = StoryStyle.PanelColor;
            RectTransform line = MenuKit.Place(new GameObject("Line", typeof(RectTransform)), box, 0, 0, 1100, 2);
            line.gameObject.AddComponent<Image>().color = new Color(StoryStyle.Accent.r, StoryStyle.Accent.g, StoryStyle.Accent.b, 0.8f);
            nameText = MenuKit.Label(box, 36, 14, 400, 32, 21, FontStyle.Bold);
            nameText.color = StoryStyle.Accent;
            bodyText = MenuKit.Label(box, 36, 50, 1030, 100, 23);
            bodyText.alignment = TextAnchor.UpperLeft;
            bodyText.lineSpacing = 1.15f;
            nextMark = MenuKit.Label(box, 1050, 132, 30, 30, 18, FontStyle.Bold, TextAnchor.MiddleCenter);
            nextMark.text = "▼";
            nextMark.color = StoryStyle.Accent;
            Text hint = MenuKit.Label(root, 90, 694, 1100, 20, 12, FontStyle.Normal, TextAnchor.MiddleRight);
            hint.text = "Enter / スペース / クリックで進む    Tab を押している間は早送り    Esc 2 回でタイトルへ";
            hint.color = StoryStyle.SubColor;

            // 章の名前（はじめに 2.5 秒、画面の真ん中に）
            if (!string.IsNullOrEmpty(chapterTitle))
            {
                titleCard = Stretch(new GameObject("TitleCard", typeof(RectTransform)), root);
                titleCard.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.02f, 0.03f, 1f);
                titleText = MenuKit.Label(titleCard, 0, 300, 1280, 80, 44, FontStyle.Bold, TextAnchor.MiddleCenter);
                GameFonts.ApplyHeading(titleText); // 見出しの字（Dela Gothic One）
                titleText.color = StoryStyle.TextColor;
                titleText.text = chapterTitle;
                titleLeft = 2.5f;
            }
        }

        static RectTransform Stretch(GameObject go, RectTransform parent)
        {
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        /// <summary>仮の人物の絵（頭と肩）。x は絵の左の端（基準の画面 1280×720）。</summary>
        static Image Silhouette(RectTransform root, float x)
        {
            RectTransform holder = MenuKit.Place(new GameObject("Person", typeof(RectTransform)), root, x, 150, 360, 570);
            // 会話の箱（上の端が 520）より下は切る。会話の絵は色が明るいので、箱の下から透けて見えて、文字が読みにくかった（2026-12-08）
            var mask = holder.gameObject.AddComponent<RectMask2D>();
            mask.padding = new Vector4(0f, 720f - 520f, 0f, 0f); // 左・下・右・上
            // 会話の絵（あれば、影絵の代わりに出す）。絵は 720×1140 で、枠（360×570）にぴったり入る
            Image portrait = Stretch(new GameObject("Portrait", typeof(RectTransform)), holder).gameObject.AddComponent<Image>();
            portrait.preserveAspect = true;
            portrait.raycastTarget = false;
            portrait.enabled = false;
            Image shoulders = MenuKit.Place(new GameObject("Shoulders", typeof(RectTransform)), holder, 0, 260, 360, 420).gameObject.AddComponent<Image>();
            shoulders.sprite = StoryStyle.Circle;
            Image head = MenuKit.Place(new GameObject("Head", typeof(RectTransform)), holder, 105, 60, 150, 176).gameObject.AddComponent<Image>();
            head.sprite = StoryStyle.Circle;
            // 色は頭と肩でそろえるので、親の CanvasGroup ではなく、2 つの Image を同じ色にする（Tint で変える）
            var tint = holder.gameObject.AddComponent<SilhouetteTint>();
            tint.parts = new[] { shoulders, head };
            tint.portrait = portrait;
            holder.gameObject.SetActive(false);
            return shoulders;
        }

        void Next()
        {
            index++;
            if (index >= section.lines.Count)
            {
                Done = true;
                return;
            }
            shown = 0f;
            StoryLine l = section.lines[index];
            nameText.text = l.IsNarration ? "" : l.speaker;
            bodyText.color = l.IsNarration ? StoryStyle.NarrationColor : StoryStyle.TextColor;

            // 話している人を明るく、ほかの人を暗く。ナレーションのときは、出ている人をみな暗く
            if (!l.IsNarration)
            {
                Image side = StoryStyle.StandsLeft(l.speaker) ? left : right;
                SilhouetteTint t = side.transform.parent.GetComponent<SilhouetteTint>();
                t.gameObject.SetActive(true);
                t.speaker = l.speaker;
                t.SetPortrait(StoryStyle.Portrait(l.speaker, l.expression), StoryStyle.StandsLeft(l.speaker));
            }
            foreach (Image img in new[] { left, right })
            {
                SilhouetteTint t = img.transform.parent.GetComponent<SilhouetteTint>();
                if (!t.gameObject.activeSelf) continue;
                bool speaking = !l.IsNarration && t.speaker == l.speaker;
                t.Apply(StoryStyle.SilhouetteColor(t.speaker), speaking ? 1f : 0.45f);
            }
        }

        void Update()
        {
            if (Done) return;
            sinceStart += Time.unscaledDeltaTime;

            if (titleLeft > 0f)
            {
                titleLeft -= Time.unscaledDeltaTime;
                titleCard.gameObject.SetActive(titleLeft > 0f);
                if (sinceStart > InputDelay && StoryStyle.AdvancePressed()) titleLeft = 0f;
                if (titleLeft > 0f) return;
                titleCard.gameObject.SetActive(false);
                sinceStart = 0f; // 章の名前を飛ばしたキーで、1 つめの台詞まで飛ばさない
                return;
            }

            StoryLine l = section.lines[index];
            shown = Mathf.Min(l.text.Length, shown + CharsPerSecond * Time.unscaledDeltaTime);
            bodyText.text = l.text.Substring(0, Mathf.FloorToInt(shown));
            bool complete = shown >= l.text.Length;
            nextMark.enabled = complete && Mathf.Repeat(Time.unscaledTime, 0.8f) < 0.5f;

            if (StoryStyle.FastForwardHeld())
            {
                fastTimer += Time.unscaledDeltaTime;
                if (fastTimer >= 0.07f) { fastTimer = 0f; Next(); }
                return;
            }
            if (sinceStart < InputDelay || !StoryStyle.AdvancePressed()) return;
            if (!complete) shown = l.text.Length; // 途中なら、残りを一度に出す
            else Next();
        }

        /// <summary>次の台詞へ進める（テスト用。キーを押したのと同じ）。</summary>
        public void Advance() => Next();

        /// <summary>左（true）か右の人物の絵（テスト用）。出ていなければ null。</summary>
        public SilhouetteTint Person(bool leftSide)
        {
            SilhouetteTint t = (leftSide ? left : right).transform.parent.GetComponent<SilhouetteTint>();
            return t.gameObject.activeSelf ? t : null;
        }

        /// <summary>最後まで飛ばす（テスト用）。</summary>
        public void SkipAll()
        {
            index = section.lines.Count;
            Done = true;
        }
    }

    /// <summary>人物の絵 1 つ分。会話の絵があればそれを、無ければ仮の絵（頭と肩の影絵）を出し、明るさを変える。</summary>
    public class SilhouetteTint : MonoBehaviour
    {
        public Image[] parts;
        public Image portrait;
        public string speaker;

        /// <summary>会話の絵があるか（テスト用）。</summary>
        public bool HasPortrait => portrait != null && portrait.enabled;

        /// <summary>
        /// 会話の絵を替える（null なら影絵）。絵は顔が画面の左を向くように撮ってあるので、左に立つ人（透）は左右を反転して、
        /// 画面の真ん中の方を向かせる。
        /// </summary>
        public void SetPortrait(Sprite sprite, bool mirror)
        {
            if (portrait == null) return;
            portrait.sprite = sprite;
            portrait.enabled = sprite != null;
            portrait.rectTransform.localScale = new Vector3(mirror ? -1f : 1f, 1f, 1f);
            foreach (Image p in parts) p.enabled = sprite == null;
        }

        public void Apply(Color color, float brightness)
        {
            Color c = new Color(color.r * brightness, color.g * brightness, color.b * brightness, 1f);
            foreach (Image p in parts) p.color = c;
            // 会話の絵は色を変えず、明るさだけを下げる（話していない人は暗く）
            // 影絵より暗く見えるので、少し明るめにする（話していない人は 0.45 → 0.64）
            float b = 0.35f + 0.65f * brightness;
            if (portrait != null) portrait.color = new Color(b, b, b, 1f);
        }
    }
}
