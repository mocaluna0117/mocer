using Mocer.Race;
using UnityEngine;
using UnityEngine.UI;

namespace Mocer.Hud
{
    /// <summary>
    /// サーキットレースの表示。上の中央に「順位・周回・タイム」、右上に順位表、画面の中央にカウントダウンと結果を出す。
    /// 速度などの表示は TelemetryHUD がそのまま受け持つ。
    /// </summary>
    public class RaceHUD : MonoBehaviour
    {
        public CircuitRace race;

        static readonly Color Green = new Color(0.45f, 1f, 0.55f);
        static readonly Color Yellow = new Color(1f, 0.85f, 0.3f);
        static readonly Color Grey = new Color(0.75f, 0.77f, 0.8f);

        Canvas canvas;
        Text title, position, lapTime, hint, countdown, resultTitle, resultPrize, resultHint;
        Text[] rows, resultRows;
        GameObject countdownObject, resultPanel;
        RectTransform board;
        TelemetryHUD telemetry;

        public Canvas Canvas => canvas;

        /// <summary>ストーリーのとき、結果の欄のいちばん下に出す案内（StoryRace が入れる。「まもなく次へ進みます」など）。</summary>
        [System.NonSerialized] public string StoryResultHint = "";

        void Start()
        {
            if (race == null) race = FindAnyObjectByType<CircuitRace>();
            Build();
        }

        void Update() { Refresh(); }

        public void Refresh()
        {
            if (race == null || race.PlayerEntrant == null || title == null) return;
            RaceEntrant me = race.PlayerEntrant;
            title.text = race.storyMode ? race.storyTitle : $"サーキットレース  {race.ClassName}クラス   （優勝 {race.Wins}回）";
            position.text = $"{me.position} 位 / {race.Entrants.Count}";
            int lap = Mathf.Clamp(me.lapsDone + 1, 1, race.laps);
            // 公式戦の罰則があれば、タイムの横に出す
            string penalty = me.Penalty > 0f ? $"   罰則 +{me.Penalty:0} 秒" : "";
            lapTime.text = race.State == CircuitRace.Phase.Countdown ? $"{race.laps}周   スタート前"
                         : me.Finished ? $"ゴール  {LapTimer.Format(me.TotalTime)}{penalty}"
                         : $"{lap} 周目 / {race.laps}   {LapTimer.Format(race.RaceTime)}{penalty}";
            lapTime.color = me.Penalty > 0f ? Yellow : Color.white;
            hint.text = race.storyMode
                ? (race.trackLimits ? "公式戦: 4 輪とも白線の外で得をしたら +3 秒   Enter=やり直し" : "Enter=やり直し")
                : "Enter=やり直し   Tab=クラスを変える   G=ガレージ";

            // 順位表（操作説明 H を出している間は、その下へずらして重ならないようにする）
            if (telemetry == null) telemetry = FindAnyObjectByType<TelemetryHUD>();
            board.anchoredPosition = new Vector2(-12f, telemetry != null && telemetry.showHelp ? -342f : -12f);
            for (int i = 0; i < rows.Length; i++)
            {
                if (i >= race.Standings.Count) { rows[i].text = ""; continue; }
                RaceEntrant e = race.Standings[i];
                string state = e.Finished ? "ゴール" : $"{Mathf.Clamp(e.lapsDone + 1, 1, race.laps)}周目";
                rows[i].text = $"{i + 1}  {e.name}  {state}";
                rows[i].color = e.isPlayer ? Yellow : Color.white;
            }

            // カウントダウン
            bool counting = race.State == CircuitRace.Phase.Countdown;
            bool go = race.State == CircuitRace.Phase.Running && race.RaceTime < 1f;
            countdownObject.SetActive(counting || go);
            if (counting) countdown.text = Mathf.CeilToInt(race.CountdownLeft).ToString();
            else if (go) countdown.text = "GO!";
            countdown.color = go ? Green : Color.white;

            // 結果
            resultPanel.SetActive(race.State == CircuitRace.Phase.Finished);
            if (race.State == CircuitRace.Phase.Finished)
            {
                int pos = me.Finished ? me.position : race.Entrants.Count;
                resultTitle.text = pos == 1 ? "優勝！" : me.Finished ? $"{pos} 位" : "完走できず";
                resultTitle.color = pos == 1 ? Green : pos <= 3 ? Yellow : Color.white;
                RaceEntrant winner = race.Standings[0];
                for (int i = 0; i < resultRows.Length; i++)
                {
                    if (i >= race.Standings.Count) { resultRows[i].text = ""; continue; }
                    RaceEntrant e = race.Standings[i];
                    // タイムは罰則を足したもの（順位もこれで決まる）
                    string time = !e.Finished ? "完走できず"
                                : i == 0 ? LapTimer.Format(e.TotalTime)
                                : $"+{e.TotalTime - winner.TotalTime:0.000}";
                    string best = e.bestLap > 0f ? LapTimer.Format(e.bestLap) : "-";
                    string pen = e.Penalty > 0f ? $"（罰則 +{e.Penalty:0} 秒）" : "";
                    resultRows[i].text = $"{i + 1}位   {e.name,-4}   {time}{pen}   ベストラップ {best}";
                    resultRows[i].color = e.isPlayer ? Yellow : Color.white;
                }
                resultPrize.text = $"賞金 ¥{race.Prize:N0}" + (race.Bonus > 0 ? $"  ＋ 初優勝ボーナス ¥{race.Bonus:N0}" : "");
                resultHint.text = race.storyMode ? StoryResultHint : "Enter=もう一度   Tab=クラスを変える   G=ガレージ";
            }
        }

        // ---- 画面の組み立て --------------------------------------------------

        void Build()
        {
            var canvasObject = new GameObject("RaceCanvas");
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

            // 上の中央（タイム計測の表示と同じ場所。レースではタイム計測は出ない）
            RectTransform top = Panel(root, new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(340f, 128f), 0.6f);
            title = Label(top, 10, 4, 320, 20, 13);
            position = Label(top, 0, 24, 340, 46, 36, FontStyle.Bold, TextAnchor.MiddleCenter);
            lapTime = Label(top, 0, 74, 340, 24, 15, FontStyle.Normal, TextAnchor.MiddleCenter);
            hint = Label(top, 0, 104, 340, 20, 11, FontStyle.Normal, TextAnchor.MiddleCenter);
            hint.color = Grey;

            // 右上の順位表
            board = Panel(root, new Vector2(1f, 1f), new Vector2(-12f, -12f), new Vector2(210f, 148f), 0.6f);
            Label(board, 10, 4, 190, 18, 12).text = "順位";
            rows = new Text[6];
            for (int i = 0; i < rows.Length; i++) rows[i] = Label(board, 12, 24 + i * 20, 190, 20, 13);

            RectTransform cd = Panel(root, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(220f, 130f), 0.45f);
            countdownObject = cd.gameObject;
            countdown = Label(cd, 0, 0, 220, 130, 96, FontStyle.Bold, TextAnchor.MiddleCenter);

            RectTransform result = Panel(root, new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(560f, 320f), 0.82f);
            resultPanel = result.gameObject;
            resultTitle = Label(result, 0, 10, 560, 56, 44, FontStyle.Bold, TextAnchor.MiddleCenter);
            GameFonts.ApplyHeading(resultTitle); // 見出しの字（Dela Gothic One）
            resultRows = new Text[6];
            for (int i = 0; i < resultRows.Length; i++) resultRows[i] = Label(result, 40, 74 + i * 26, 500, 24, 15);
            resultPrize = Label(result, 0, 238, 560, 30, 18, FontStyle.Bold, TextAnchor.MiddleCenter);
            resultPrize.color = Green;
            resultHint = Label(result, 0, 280, 560, 24, 13, FontStyle.Normal, TextAnchor.MiddleCenter);

            countdownObject.SetActive(false);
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
            text.fontSize = size;
            GameFonts.Apply(text, style); // 字（Noto Sans JP）。太字は太字のファイルを使う
            text.alignment = anchor;
            text.color = Color.white;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }
    }
}
