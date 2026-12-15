using System.Collections.Generic;
using Mocer.Hud;
using UnityEngine;
using UnityEngine.UI;

namespace Mocer.Story
{
    /// <summary>
    /// 走っている間に、画面の下に短い台詞を 1 つずつ出す欄（峠バトルの StoryBattle と、ゼロヨンの StoryDrag で使う）。
    /// 台詞は順番に出し、1 文字 0.11 秒（短くても 2.5 秒）出したら次へ。全部出し終えたら欄を隠す。
    /// 見た目は StoryDrive の台詞の欄と同じ（暗い箱・左に橙の線・人の名前は橙）。
    /// </summary>
    public class StoryLineBox
    {
        readonly Queue<StoryLine> lines = new Queue<StoryLine>();
        StoryLine showing;
        float lineLeft;
        RectTransform box;
        Text nameText, bodyText;

        /// <summary>いま出している台詞（無ければ null）。</summary>
        public StoryLine Showing => showing;

        /// <summary>出している台詞も、待っている台詞も無いか。</summary>
        public bool Idle => showing == null && lines.Count == 0;

        /// <summary>欄を作る（parent の下に、自分の Canvas を作る）。</summary>
        public void Build(Transform parent, string canvasName)
        {
            RectTransform root = MenuKit.CreateCanvas(parent, canvasName, 150, out _);
            var go = new GameObject("Line", typeof(RectTransform)) { layer = 5 };
            box = (RectTransform)go.transform;
            box.SetParent(root, false);
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 0f);
            box.anchoredPosition = new Vector2(0f, 24f);
            box.sizeDelta = new Vector2(760f, 74f);
            go.AddComponent<Image>().color = StoryStyle.PanelColor;
            RectTransform edge = MenuKit.Place(new GameObject("Edge", typeof(RectTransform)), box, 0, 0, 4, 74);
            edge.gameObject.AddComponent<Image>().color = StoryStyle.Accent;
            nameText = MenuKit.Label(box, 20, 6, 300, 24, 16, FontStyle.Bold);
            nameText.color = StoryStyle.Accent;
            bodyText = MenuKit.Label(box, 20, 30, 724, 40, 19);
            bodyText.color = StoryStyle.TextColor;
            bodyText.alignment = TextAnchor.UpperLeft;
            box.gameObject.SetActive(false);
        }

        /// <summary>台詞のファイルの場面を、順番待ちに足す。場面が無ければ警告だけ出す。</summary>
        public void Say(StoryScript script, string section)
        {
            StorySection s = script != null ? script.Get(section) : null;
            if (s == null)
            {
                Debug.LogWarning($"[Story] 台詞の場面「{section}」がありません");
                return;
            }
            foreach (StoryLine l in s.lines) lines.Enqueue(l);
        }

        /// <summary>毎フレーム呼ぶ（dt はゲームの時間。一時停止中は 0）。</summary>
        public void Update(float dt)
        {
            if (box == null) return;
            if (showing != null)
            {
                lineLeft -= dt;
                if (lineLeft > 0f) return;
                showing = null;
            }
            if (lines.Count == 0)
            {
                box.gameObject.SetActive(false);
                return;
            }
            showing = lines.Dequeue();
            lineLeft = Mathf.Max(2.5f, showing.text.Length * 0.11f); // 1 文字 0.11 秒、短くても 2.5 秒
            box.gameObject.SetActive(true);
            nameText.text = showing.IsNarration ? "" : showing.speaker;
            bodyText.text = showing.text;
        }
    }
}
