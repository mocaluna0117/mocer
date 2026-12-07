using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Story
{
    /// <summary>台詞 1 つ（話す人と文）。</summary>
    public class StoryLine
    {
        public string speaker;
        public string text;
        /// <summary>表情（「灯(笑): 台詞」の「笑」）。書いていなければ空。</summary>
        public string expression = "";

        /// <summary>ナレーション（人物の絵を出さない地の文）か。</summary>
        public bool IsNarration => speaker == StoryScript.Narration;
    }

    /// <summary>場面 1 つ（「== 名前」から次の「==」まで）。</summary>
    public class StorySection
    {
        public string name;
        public string place = ""; // 「@場所」: 会話の画面の左上に出す場所の名前
        public string goal = "";  // 「@目標」: 走っている間に、画面の上に出す目標
        /// <summary>
        /// 「@説明」: 走っている間に、画面に出す操作や画面の説明（チュートリアル）。人物の台詞とは別の欄に出す。
        /// 走行ラインの色のように、登場人物が言うと不自然な（ゲームの画面についての）説明に使う（2026-12-07、ユーザーの指示）。
        /// 1 つの場面に複数あれば、改行でつなぐ。
        /// </summary>
        public string guide = "";
        public readonly List<StoryLine> lines = new List<StoryLine>();
    }

    /// <summary>
    /// ストーリーの台詞のファイル（Resources/Story/*.txt）を読む。
    /// 台詞はコードに書かず、このテキストのファイルに書く（ユーザーが直しやすいように。2026-12-07）。
    /// 書き方はファイルの先頭のメモを見る:
    ///   == 名前   場面のはじまり / @場所 ... / @目標 ... / @説明 ... / 人: 台詞 / 人(表情): 台詞 / # メモ
    /// </summary>
    public class StoryScript
    {
        public const string Narration = "ナレーション";

        public readonly Dictionary<string, StorySection> Sections = new Dictionary<string, StorySection>();

        /// <summary>場面を名前で探す（無ければ null）。</summary>
        public StorySection Get(string name) => name != null && Sections.TryGetValue(name, out StorySection s) ? s : null;

        /// <summary>Resources/Story/&lt;名前&gt;.txt を読む（無ければ空）。</summary>
        public static StoryScript Load(string resourceName)
        {
            TextAsset asset = Resources.Load<TextAsset>("Story/" + resourceName);
            if (asset == null)
            {
                Debug.LogWarning($"[Story] 台詞のファイル Resources/Story/{resourceName}.txt がありません");
                return new StoryScript();
            }
            return Parse(asset.text);
        }

        /// <summary>台詞のファイルの中身を読む。</summary>
        public static StoryScript Parse(string text)
        {
            var script = new StoryScript();
            StorySection section = null;
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;

                if (line.StartsWith("=="))
                {
                    section = new StorySection { name = line.Substring(2).Trim() };
                    script.Sections[section.name] = section;
                    continue;
                }
                if (section == null) continue; // 最初の「==」より前の行は使わない

                if (line.StartsWith("@場所")) { section.place = line.Substring(3).Trim(); continue; }
                if (line.StartsWith("@目標")) { section.goal = line.Substring(3).Trim(); continue; }
                if (line.StartsWith("@説明"))
                {
                    string guideLine = line.Substring(3).Trim();
                    section.guide = section.guide.Length == 0 ? guideLine : section.guide + "\n" + guideLine;
                    continue;
                }

                // 「人: 台詞」。コロンは半角でも全角でもよい。コロンの無い行はナレーションにする
                int colon = IndexOfColon(line);
                if (colon > 0 && colon <= 16)
                {
                    // 「人(表情)」なら、表情を分ける。かっこは半角でも全角でもよい
                    string who = line.Substring(0, colon).Trim(), expression = "";
                    int open = who.IndexOfAny(new[] { '(', '（' });
                    if (open > 0 && (who.EndsWith(")") || who.EndsWith("）")))
                    {
                        expression = who.Substring(open + 1, who.Length - open - 2).Trim();
                        who = who.Substring(0, open).Trim();
                    }
                    section.lines.Add(new StoryLine { speaker = who, expression = expression, text = line.Substring(colon + 1).Trim() });
                }
                else
                    section.lines.Add(new StoryLine { speaker = Narration, text = line });
            }
            return script;
        }

        static int IndexOfColon(string line)
        {
            int a = line.IndexOf(':');
            int b = line.IndexOf('：');
            if (a < 0) return b;
            if (b < 0) return a;
            return Mathf.Min(a, b);
        }
    }
}
