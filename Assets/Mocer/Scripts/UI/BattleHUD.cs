using Mocer.Race;
using UnityEngine;
using UnityEngine.UI;

namespace Mocer.Hud
{
    /// <summary>
    /// 峠バトルの表示。上の中央に「何本目・先行/後追い・相手との差」、画面の中央にカウントダウンと結果を出す。
    /// 速度などの表示は TelemetryHUD がそのまま受け持つ。
    /// </summary>
    public class BattleHUD : MonoBehaviour
    {
        public TougeBattle battle;

        static readonly Color Green = new Color(0.45f, 1f, 0.55f);
        static readonly Color Red = new Color(1f, 0.45f, 0.4f);
        static readonly Color Yellow = new Color(1f, 0.85f, 0.3f);

        Font font;
        Canvas canvas;
        Text title, role, gap, timer, hint, countdown, bannerTitle, bannerText, resultTitle, resultBody, resultPrize, resultHint;
        GameObject countdownObject, bannerPanel, resultPanel;

        /// <summary>画面のCanvas（テストで撮影するときに使う）。</summary>
        public Canvas Canvas => canvas;

        void Start()
        {
            if (battle == null) battle = FindAnyObjectByType<TougeBattle>();
            Build();
        }

        void Update() { Refresh(); }

        /// <summary>ストーリーの勝負の結果の欄に出す、次にすること（StoryBattle が入れる）。</summary>
        public string StoryResultHint;

        /// <summary>表示を更新する（テストから撮影前に呼べる）。</summary>
        public void Refresh()
        {
            if (battle == null || battle.PlayerProgress == null || title == null) return;
            title.text = battle.storyMode ? $"峠バトル  vs {battle.Skill.name}" : $"峠バトル  vs {battle.Skill.name}   （勝ち {battle.Wins}回）";
            role.text = $"{(battle.Heat == 0 ? "1本目" : "2本目")}   あなた: {(battle.PlayerLeads ? "先行（引き離せば勝ち）" : "後追い（付いていけば勝ち）")}";

            // 相手との差（m と、だいたいの秒）
            float meters = battle.GapMeters;
            float speed = Mathf.Max(8f, battle.player.SpeedKmh / 3.6f);
            bool ahead = meters >= 0f;
            gap.text = $"相手が{(ahead ? "うしろ" : "まえ")} {Mathf.Abs(meters):0}m（約{Mathf.Abs(meters) / speed:0.0}秒）";
            bool good = battle.PlayerLeads ? meters / speed >= BattleRules.WinGap : meters / speed > -BattleRules.WinGap;
            gap.color = battle.State == TougeBattle.Phase.Running ? (good ? Green : Red) : Color.white;
            timer.text = battle.State == TougeBattle.Phase.Countdown ? "スタート前" : Mocer.Race.LapTimer.Format(battle.HeatTime);
            hint.text = battle.storyMode ? "Enter=やり直し   Esc=一時停止" : "Enter=やり直し   Tab=相手の強さを変える   G=ガレージ";

            // カウントダウン
            bool counting = battle.State == TougeBattle.Phase.Countdown;
            bool go = battle.State == TougeBattle.Phase.Running && battle.HeatTime < 1f;
            countdownObject.SetActive(counting || go);
            if (counting) countdown.text = Mathf.CeilToInt(battle.CountdownLeft).ToString();
            else if (go) countdown.text = "GO!";
            countdown.color = go ? Green : Color.white;

            // 1本ごとの結果
            bannerPanel.SetActive(battle.State == TougeBattle.Phase.HeatResult && battle.Heats.Count > 0);
            if (bannerPanel.activeSelf)
            {
                HeatResult h = battle.Heats[battle.Heats.Count - 1];
                bannerTitle.text = $"{battle.Heats.Count}本目  {(h.playerWon ? "あなたが取った！" : "相手が取った")}";
                bannerTitle.color = h.playerWon ? Green : Red;
                bannerText.text = HeatText(h) + (battle.Heats.Count == 1 ? "\n次は先行と後追いを入れ替えて2本目" : "");
            }

            // バトルの結果
            resultPanel.SetActive(battle.Outcome.HasValue);
            if (battle.Outcome.HasValue)
            {
                BattleOutcome o = battle.Outcome.Value;
                resultTitle.text = o == BattleOutcome.Win ? "勝ち！" : o == BattleOutcome.Lose ? "負け" : "引き分け";
                resultTitle.color = o == BattleOutcome.Win ? Green : o == BattleOutcome.Lose ? Red : Yellow;
                var body = new System.Text.StringBuilder();
                for (int i = 0; i < battle.Heats.Count; i++)
                    body.Append($"{(battle.Heats[i].playerWon ? "○" : "×")} {i + 1}本目（{(battle.Heats[i].playerLeads ? "あなたが先行" : "相手が先行")}）  {ShortText(battle.Heats[i])}\n");
                body.Append($"2本の合計: あなたが {Mathf.Abs(battle.Total):0.0}秒 {(battle.Total >= 0f ? "有利" : "不利")}\n");
                body.Append($"（先行は {BattleRules.WinGap:0.0}秒以上の差でゴールすれば、その本の勝ち）");
                resultBody.text = body.ToString();
                resultPrize.text = $"賞金 ¥{battle.Prize:N0}" + (battle.Bonus > 0 ? $"  ＋ 初勝利ボーナス ¥{battle.Bonus:N0}" : "");
                resultHint.text = battle.storyMode ? StoryResultHint ?? "" : "Enter=もう一度   Tab=相手の強さを変える   G=ガレージ";
            }
        }

        /// <summary>結果の一覧用の短い説明。</summary>
        static string ShortText(HeatResult h)
        {
            if (!h.playerFinished) return "あなたはゴールできず";
            if (!h.opponentFinished) return "相手はゴールできず";
            if (h.gap < 0f) return $"後追いが抜いて {-h.gap:0.0}秒先着";
            return $"先行が {h.gap:0.0}秒差でゴール";
        }

        static string HeatText(HeatResult h)
        {
            string who = h.playerLeads ? "あなた" : "相手";
            if (!h.playerFinished) return "あなたはゴールできなかった";
            if (!h.opponentFinished) return "相手はゴールできなかった";
            if (h.gap < 0f) return $"後追いが抜いて {-h.gap:0.0}秒先にゴール";
            return $"先行の{who}が {h.gap:0.0}秒差でゴール（{BattleRules.WinGap:0.0}秒以上で先行の勝ち）";
        }

        // ---- 画面の組み立て --------------------------------------------------

        void Build()
        {
            font = Font.CreateDynamicFontFromOSFont(new[] { "Hiragino Sans", "Hiragino Kaku Gothic ProN", "Yu Gothic UI", "Meiryo", "Arial" }, 16);
            var canvasObject = new GameObject("BattleCanvas");
            canvasObject.transform.SetParent(transform, false);
            canvasObject.layer = 5;
            canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 101;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            Transform root = canvasObject.transform;

            // 上の中央（タイム計測の表示と同じ場所。バトルではタイム計測は出ない）
            RectTransform top = Panel(root, new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(340f, 128f), 0.6f);
            title = Label(top, 10, 4, 320, 20, 13);
            role = Label(top, 10, 24, 320, 20, 13);
            gap = Label(top, 0, 46, 340, 32, 22, FontStyle.Bold, TextAnchor.MiddleCenter);
            timer = Label(top, 0, 80, 340, 22, 15, FontStyle.Normal, TextAnchor.MiddleCenter);
            hint = Label(top, 0, 104, 340, 20, 11, FontStyle.Normal, TextAnchor.MiddleCenter);
            hint.color = new Color(0.75f, 0.77f, 0.8f);

            RectTransform cd = Panel(root, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(220f, 130f), 0.45f);
            countdownObject = cd.gameObject;
            countdown = Label(cd, 0, 0, 220, 130, 96, FontStyle.Bold, TextAnchor.MiddleCenter);

            RectTransform banner = Panel(root, new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(520f, 120f), 0.78f);
            bannerPanel = banner.gameObject;
            bannerTitle = Label(banner, 0, 12, 520, 40, 28, FontStyle.Bold, TextAnchor.MiddleCenter);
            bannerText = Label(banner, 10, 58, 500, 54, 14, FontStyle.Normal, TextAnchor.UpperCenter);
            bannerText.horizontalOverflow = HorizontalWrapMode.Wrap;

            RectTransform result = Panel(root, new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(560f, 300f), 0.82f);
            resultPanel = result.gameObject;
            resultTitle = Label(result, 0, 12, 560, 60, 48, FontStyle.Bold, TextAnchor.MiddleCenter);
            resultBody = Label(result, 20, 84, 520, 120, 14, FontStyle.Normal, TextAnchor.UpperLeft);
            resultBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            resultBody.lineSpacing = 1.2f;
            resultPrize = Label(result, 0, 214, 560, 30, 18, FontStyle.Bold, TextAnchor.MiddleCenter);
            resultPrize.color = Green;
            resultHint = Label(result, 0, 260, 560, 24, 13, FontStyle.Normal, TextAnchor.MiddleCenter);

            countdownObject.SetActive(false);
            bannerPanel.SetActive(false);
            resultPanel.SetActive(false);
        }

        RectTransform Panel(Transform parent, Vector2 corner, Vector2 offset, Vector2 size, float alpha)
        {
            var go = new GameObject("Panel", typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = corner;
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
            var image = go.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, alpha);
            image.raycastTarget = false;
            return rt;
        }

        Text Label(RectTransform parent, float x, float y, float width, float height, int size,
                   FontStyle style = FontStyle.Normal, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            var go = new GameObject("Label", typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(width, height);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = anchor;
            text.color = Color.white;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }
    }
}
