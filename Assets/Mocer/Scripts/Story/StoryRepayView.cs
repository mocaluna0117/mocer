using Mocer.Hud;
using Mocer.Save;
using UnityEngine;
using UnityEngine.UI;

namespace Mocer.Story
{
    /// <summary>
    /// 鷲尾への借金を返す画面（2 章。賭けのゼロヨンで稼いだあと、工場で）。
    /// 借金（序章で車を買ったときの借り・賭けに負けて足りなかった分）と、持っているお金を見せ、返す額を選ぶ:
    ///   「半分を返す」（持っているお金の半分）・「全部返す」（持っているお金か借金の少ない方）・「今は返さない」
    /// どれを押しても先へ進める（返さなくても話は進む。2026-12-16 ユーザーが「勝ったお金で、少しずつ返す」案を選んだ）。
    /// 下に鷲尾のひとこと（台詞のファイルの「返す_半分」「返す_全部」「返す_返さない」。無ければ出さない）。
    /// </summary>
    public class StoryRepayView : MonoBehaviour
    {
        /// <summary>どれかを押して、次へ進んでよいか。</summary>
        public bool Done { get; private set; }

        /// <summary>この画面で返した額（テスト用）。</summary>
        public long Repaid { get; private set; }

        StoryScript script;
        Text infoText, commentText;
        Button halfButton, allButton, noneButton;
        float closeAt = -1f;

        public static StoryRepayView Show(StoryScript script)
        {
            var go = new GameObject("StoryRepayView");
            var view = go.AddComponent<StoryRepayView>();
            view.script = script ?? new StoryScript();
            view.Build();
            return view;
        }

        void Build()
        {
            PlayerProfile p = GameProfile.Current;
            MenuKit.EnsureEventSystem();
            RectTransform root = MenuKit.CreateCanvas(transform, "StoryRepayCanvas", 200, out _);

            // 場所の名前（左上）
            RectTransform bar = MenuKit.Place(new GameObject("PlaceBar", typeof(RectTransform)), root, 48, 44, 4, 26);
            bar.gameObject.AddComponent<Image>().color = StoryStyle.Accent;
            Text place = MenuKit.Label(root, 62, 40, 700, 34, 20, FontStyle.Bold);
            place.text = "鷲尾の工場 ・ 借りを返す";
            place.color = StoryStyle.TextColor;

            // 真ん中の欄: 借金と、持っているお金。その下に 3 つのボタン
            RectTransform panel = MenuKit.Place(new GameObject("Panel", typeof(RectTransform)), root, 340, 150, 600, 330);
            panel.gameObject.AddComponent<Image>().color = StoryStyle.PanelColor;
            infoText = MenuKit.Label(panel, 30, 20, 540, 90, 20, FontStyle.Bold);
            infoText.color = StoryStyle.TextColor;
            infoText.alignment = TextAnchor.UpperLeft;

            long half = StoryLogic.HalfRepayment(p);
            long all = System.Math.Min(p.money, p.story.debt);
            halfButton = MenuKit.Button(panel, 60, 120, 480, 46, $"半分を返す（¥{half:N0}）", () => Choose(half, "返す_半分"), 18);
            allButton = MenuKit.Button(panel, 60, 178, 480, 46, $"全部返す（¥{all:N0}）", () => Choose(all, "返す_全部"), 18);
            noneButton = MenuKit.Button(panel, 60, 236, 480, 46, "今は返さない", () => Choose(0, "返す_返さない"), 18);
            halfButton.interactable = half > 0;
            allButton.interactable = all > 0;
            MenuKit.LinkVertical(halfButton, allButton, noneButton);
            MenuKit.Select(half > 0 ? halfButton : noneButton);

            // 下: 鷲尾のひとこと
            RectTransform box = MenuKit.Place(new GameObject("Comment", typeof(RectTransform)), root, 90, 540, 1100, 110);
            box.gameObject.AddComponent<Image>().color = StoryStyle.PanelColor;
            commentText = MenuKit.Label(box, 30, 18, 1040, 76, 20);
            commentText.color = StoryStyle.TextColor;
            commentText.alignment = TextAnchor.UpperLeft;
            commentText.text = p.story.debt > 0 ? "鷲尾: ……急がなくていい。" : "鷲尾: もう、借りは無い。";

            Refresh();
        }

        void Refresh()
        {
            PlayerProfile p = GameProfile.Current;
            infoText.text = $"鷲尾への借り   ¥{p.story.debt:N0}\n持っているお金 ¥{p.money:N0}";
        }

        /// <summary>返す額を決める（テストからも呼ぶ）。少しのあいだ鷲尾のひとことを見せてから閉じる。</summary>
        public void Choose(long amount, string commentSection)
        {
            if (Done || closeAt >= 0f) return;
            Repaid = StoryLogic.Repay(GameProfile.Current, amount);
            GameProfile.Save();
            Refresh();
            StorySection s = script.Get(commentSection);
            if (s != null && s.lines.Count > 0)
            {
                StoryLine l = s.lines[0];
                commentText.text = (l.IsNarration ? "" : l.speaker + ": ") + l.text;
            }
            halfButton.interactable = allButton.interactable = noneButton.interactable = false;
            closeAt = Time.unscaledTime + 1.6f;
        }

        void Update()
        {
            if (closeAt >= 0f && Time.unscaledTime >= closeAt) Done = true;
        }
    }
}
