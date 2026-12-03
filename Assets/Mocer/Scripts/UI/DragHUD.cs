using Mocer.Controls;
using Mocer.Race;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.UI;

namespace Mocer.Hud
{
    /// <summary>
    /// ドラッグレース（ゼロヨン）の表示。
    ///  ・上の中央: 勝負の名前・何本目・どちらの車線か・相手との差・タイム
    ///  ・その下: スタートの合図（信号の柱、または人が両手を振り下ろす形）と、待ち方の説明
    ///  ・下の中央: シフトのランプ（その車でいちばん速くなる回転で点く）と、反応時間・60ft
    ///  ・画面の中央: 1 本ごとの結果と、勝負の結果
    /// 速度・回転などの表示は TelemetryHUD がそのまま受け持つ。
    /// </summary>
    public class DragHUD : MonoBehaviour
    {
        public DragRace race;

        static readonly Color Green = new Color(0.35f, 1f, 0.45f);
        static readonly Color Red = new Color(1f, 0.3f, 0.25f);
        static readonly Color Amber = new Color(1f, 0.68f, 0.1f);
        static readonly Color Off = new Color(0.16f, 0.16f, 0.17f);
        static readonly Color Gray = new Color(0.75f, 0.77f, 0.8f);

        Font font;
        Canvas canvas;
        Text title, heatLine, gap, timer, hint, guide, goText, shiftLabel, runInfo;
        Text bannerTitle, bannerText, resultTitle, resultBody, resultPrize, resultHint;
        GameObject signalPanel, guidePanel, treeObject, flaggerObject, bannerPanel, resultPanel, shiftPanel;
        Image[] ambers = new Image[3];
        Image greenLamp, redLamp;
        RectTransform leftArm, rightArm;
        Image leftStick, rightStick;
        Image[] shiftLamps = new Image[5];
        PlayerDriverInput input;

        /// <summary>画面の Canvas（テストで撮影するときに使う）。</summary>
        public Canvas Canvas => canvas;

        void Start()
        {
            if (race == null) race = FindAnyObjectByType<DragRace>();
            Build();
        }

        void Update() { Refresh(); }

        /// <summary>表示を更新する（テストから撮影前に呼べる）。</summary>
        public void Refresh()
        {
            if (race == null || race.Signal == null || title == null) return;
            if (input == null && race.player != null) input = race.player.GetComponent<PlayerDriverInput>();
            DragRace.Phase state = race.State;

            title.text = $"ゼロヨン  vs {race.Skill.name}   {(race.Format == DragFormat.Single ? "1本勝負" : "3本勝負")}（勝ち {race.Wins}回）";
            string score = race.Format == DragFormat.BestOfThree ? $"   {race.PlayerWins} - {race.OpponentWins}" : "";
            heatLine.text = $"{race.Heat + 1}本目   あなた: {(race.PlayerOnLeft ? "左" : "右")}の車線{score}";

            float meters = race.PlayerDistance - race.OpponentDistance;
            bool running = state == DragRace.Phase.Running;
            gap.text = running ? $"相手が{(meters >= 0f ? "うしろ" : "まえ")} {Mathf.Abs(meters):0.0}m" : "400m";
            gap.color = running ? (meters >= 0f ? Green : Red) : Color.white;
            DragRun me = race.PlayerRun;
            if (me.finished) timer.text = $"ET {me.Elapsed:0.000}秒";
            else if (me.started && running) timer.text = Mocer.Race.LapTimer.Format(race.SinceGo - me.startTime);
            else timer.text = "スタート前";
            hint.text = "Enter=やり直し   Tab=相手の強さを変える   G=ガレージ";

            RefreshSignal(state);
            RefreshShiftLight(state);
            RefreshBanner(state);
            RefreshResult();
        }

        void RefreshSignal(DragRace.Phase state)
        {
            // フライングのときは、赤いランプ（赤い光る棒）を少し見せてから結果を出す
            bool show = state == DragRace.Phase.Staging || state == DragRace.Phase.Signal
                        || (state == DragRace.Phase.Running && race.SinceGo < 1.5f)
                        || (state == DragRace.Phase.HeatResult && JumpShowing);
            signalPanel.SetActive(show);
            guidePanel.SetActive(show && guide.text.Length > 0);
            if (!show) return;
            DragStartSignal s = race.Signal;
            float t = state == DragRace.Phase.Staging ? -1f : race.SignalClock;
            bool go = state != DragRace.Phase.Staging && s.IsGo(t);
            bool jumped = race.PlayerRun.foul == DragFoul.JumpStart;

            treeObject.SetActive(s.kind == DragSignalKind.Tree);
            flaggerObject.SetActive(s.kind == DragSignalKind.Flagger);
            if (s.kind == DragSignalKind.Tree)
            {
                int lit = t < 0f ? 0 : s.AmbersLit(t);
                for (int i = 0; i < ambers.Length; i++) ambers[i].color = i < lit ? Amber : Off;
                greenLamp.color = go && !jumped ? Green : Off;
                redLamp.color = jumped ? Red : Off;
            }
            else
            {
                // 腕の角度: 下ろしている（外へ 150 度）〜真上に構えている（外へ 10 度）
                float arms = t < 0f ? 0f : s.FlaggerArms(t);
                float angle = Mathf.Lerp(150f, 10f, arms);
                leftArm.localRotation = Quaternion.Euler(0f, 0f, angle);
                rightArm.localRotation = Quaternion.Euler(0f, 0f, -angle);
                // 光る棒: 構えている間は白、振り下ろした瞬間に緑（フライングは赤）
                Color stick = jumped ? Red : go ? Green : new Color(0.95f, 0.95f, 1f);
                leftStick.color = rightStick.color = t < 0f ? Off : stick;
            }

            goText.gameObject.SetActive(go || jumped);
            goText.text = jumped ? "フライング" : "GO";
            goText.fontSize = jumped ? 30 : 52;
            goText.color = jumped ? Red : Green;

            // 待ち方の説明（キー配置に合わせる。キーが 2 つあるときは 1 つ目だけ出す）
            bool keyboard = input == null || input.UsingKeyboard;
            string hold = keyboard && input != null && input.Layout.handbrake.Length > 0 ? KeyboardLayout.KeyName(input.Layout.handbrake[0]) : keyboard ? "Shift" : "A";
            string gas = keyboard && input != null && input.Layout.throttle.Length > 0 ? KeyboardLayout.KeyName(input.Layout.throttle[0]) : keyboard ? "↑" : "RT";
            guide.text = state == DragRace.Phase.Staging
                ? "スタートラインに並んでいます"
                : go || jumped ? "" : s.kind == DragSignalKind.Tree
                    ? $"{hold}（サイドブレーキ）＋ {gas} で回転を上げて待つ\n緑で {hold} を離す（黄色は 0.5 秒おき。3 つ目の 0.5 秒あとに緑）"
                    : $"{hold}（サイドブレーキ）＋ {gas} で回転を上げて待つ\n振り下ろした瞬間に {hold} を離す（待つ長さは毎回ちがう）";
            guidePanel.SetActive(guide.text.Length > 0);
        }

        void RefreshShiftLight(DragRace.Phase state)
        {
            VehicleController car = race.player;
            bool show = car != null && car.IsReady && state != DragRace.Phase.Finished;
            shiftPanel.SetActive(show);
            if (!show) return;
            Powertrain pt = car.Powertrain;
            int gear = pt.Gear;
            // いまのギアから上げるのにいちばん速い回転（いちばん上のギアなら回転の上限の手前）
            float best = ShiftPoint.BestUpshiftRpm(car.spec, Mathf.Max(1, gear));
            float rpm = state == DragRace.Phase.Running ? ShiftPoint.RoadRpm(car) : pt.EngineRpm;
            // ランプは 5 つ。いちばん速い回転の 1200rpm 手前から順に点き、届いたら全部が緑に光る
            float ratio = Mathf.InverseLerp(best - 1200f, best, rpm);
            bool shiftNow = state == DragRace.Phase.Running && gear >= 1 && gear < pt.GearCount && rpm >= best;
            for (int i = 0; i < shiftLamps.Length; i++)
            {
                bool lit = ratio >= (i + 1f) / shiftLamps.Length - 1e-4f || shiftNow;
                Color on = shiftNow ? Green : i < 3 ? Amber : Red;
                shiftLamps[i].color = lit ? on : Off;
            }
            // 空転していると、エンジンの回転だけが上がる（車速から求めた回転で判断しているので、ランプは点かない）
            float slip = 0f;
            foreach (WheelState w in car.Wheels) if (w.driven) slip = Mathf.Max(slip, w.slipRatio);
            bool spinning = state == DragRace.Phase.Running && slip > 0.3f && car.SpeedKmh > 3f;
            shiftLabel.text = shiftNow ? "シフト！" : spinning ? "空転中"
                : state == DragRace.Phase.Signal ? $"{(pt.AutoShift ? "AT" : "MT")}  {gear}速   {pt.EngineRpm:0}rpm"
                : $"{(pt.AutoShift ? "AT" : "MT")}  {gear}速";
            shiftLabel.color = shiftNow ? Green : spinning ? Amber : Color.white;

            DragRun me = race.PlayerRun;
            var info = new System.Text.StringBuilder();
            if (me.started && me.foul == DragFoul.None) info.Append($"反応 {me.startTime:0.000}秒");
            if (me.sixtyFootTime > 0f) info.Append($"   60ft {me.sixtyFootTime:0.000}秒");
            if (me.halfTime > 0f) info.Append($"   200m {me.halfTime:0.000}秒");
            runInfo.text = info.ToString();
        }

        /// <summary>フライングで決まった直後で、まだ合図の表示（赤）を見せている間か。</summary>
        bool JumpShowing => race.State == DragRace.Phase.HeatResult && race.SinceHeatEnd < JumpShowSeconds
                            && (race.PlayerRun.foul == DragFoul.JumpStart || race.OpponentRun.foul == DragFoul.JumpStart);

        const float JumpShowSeconds = 1.2f;

        void RefreshBanner(DragRace.Phase state)
        {
            DragHeatResult h = race.LastHeat;
            bannerPanel.SetActive(state == DragRace.Phase.HeatResult && h != null && !JumpShowing);
            if (!bannerPanel.activeSelf) return;
            bannerTitle.text = $"{race.Heats.Count}本目  {(h.playerWon ? "あなたの勝ち！" : "相手の勝ち")}";
            bannerTitle.color = h.playerWon ? Green : Red;
            var body = new System.Text.StringBuilder();
            body.Append(h.reason).Append('\n');
            bool beforeGo = race.SinceGo < 0f;
            body.Append("あなた  ").Append(RunText(race.PlayerRun, beforeGo)).Append('\n');
            body.Append("相手    ").Append(RunText(race.OpponentRun, beforeGo));
            if (race.NewBestEt) body.Append("\nこの車のいちばん速いタイム！");
            if (race.Format == DragFormat.BestOfThree && !DragRules.IsDecided(race.Format, race.PlayerWins, race.OpponentWins))
                body.Append($"\n{race.PlayerWins} - {race.OpponentWins}。車線を入れ替えて次の本へ");
            bannerText.text = body.ToString();
        }

        void RefreshResult()
        {
            resultPanel.SetActive(race.Won.HasValue);
            if (!race.Won.HasValue) return;
            bool won = race.Won.Value;
            resultTitle.text = won ? "勝ち！" : "負け";
            resultTitle.color = won ? Green : Red;
            var body = new System.Text.StringBuilder();
            for (int i = 0; i < race.Heats.Count; i++)
                body.Append($"{(race.Heats[i].playerWon ? "○" : "×")} {i + 1}本目  {race.Heats[i].reason}\n");
            float best = race.BestEt;
            if (best > 0f) body.Append($"この車のいちばん速いタイム: {best:0.000}秒");
            resultBody.text = body.ToString();
            resultPrize.text = $"賞金 ¥{race.Prize:N0}" + (race.Bonus > 0 ? $"  ＋ 初勝利ボーナス ¥{race.Bonus:N0}" : "");
            resultHint.text = "Enter=もう一度   Tab=相手の強さを変える   G=ガレージ";
        }

        /// <summary>1 台ぶんの走りの数字（反応・60ft・ET・ゴールの速さ）。</summary>
        /// <param name="beforeGo">合図の前に勝負が決まったか（相手のフライング）</param>
        static string RunText(DragRun r, bool beforeGo)
        {
            if (r.foul == DragFoul.JumpStart) return "フライング";
            if (r.foul == DragFoul.CrossedCenter) return $"センターラインを越えた（{r.distance:0}m 地点）";
            if (!r.started) return beforeGo ? "（合図の前に決まった）" : "動き出さなかった";
            string text = $"反応 {r.startTime:0.000}  60ft {(r.sixtyFootTime > 0f ? r.sixtyFootTime.ToString("0.000") : "-")}";
            if (r.finished) text += $"  ET {r.Elapsed:0.000}秒  {r.trapSpeedKmh:0}km/h";
            else text += $"  ゴールできず（{r.distance:0}m）";
            return text;
        }

        // ---- 画面の組み立て --------------------------------------------------

        void Build()
        {
            font = Font.CreateDynamicFontFromOSFont(new[] { "Hiragino Sans", "Hiragino Kaku Gothic ProN", "Yu Gothic UI", "Meiryo", "Arial" }, 16);
            var canvasObject = new GameObject("DragCanvas");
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

            // 上の中央
            RectTransform top = Panel(root, new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(340f, 128f), 0.6f);
            title = Label(top, 10, 4, 320, 20, 13);
            heatLine = Label(top, 10, 24, 320, 20, 13);
            gap = Label(top, 0, 46, 340, 32, 22, FontStyle.Bold, TextAnchor.MiddleCenter);
            timer = Label(top, 0, 80, 340, 22, 15, FontStyle.Normal, TextAnchor.MiddleCenter);
            hint = Label(top, 0, 104, 340, 20, 11, FontStyle.Normal, TextAnchor.MiddleCenter);
            hint.color = Gray;

            // スタートの合図（上の中央の下。車に重ならない大きさ）
            RectTransform signal = Panel(root, new Vector2(0.5f, 1f), new Vector2(0f, -148f), new Vector2(300f, 196f), 0.55f);
            signalPanel = signal.gameObject;
            BuildTree(signal);
            BuildFlagger(signal);
            goText = Label(signal, 140, 50, 160, 80, 52, FontStyle.Bold, TextAnchor.MiddleCenter);

            // 待ち方の説明（下の中央、シフトのランプの上）
            // 幅は、左下のタイヤの欄に重ならない大きさ
            RectTransform guideRect = Panel(root, new Vector2(0.5f, 0f), new Vector2(0f, 112f), new Vector2(456f, 46f), 0.6f);
            guidePanel = guideRect.gameObject;
            guide = Label(guideRect, 8, 4, 440, 40, 13, FontStyle.Normal, TextAnchor.MiddleCenter);
            guide.horizontalOverflow = HorizontalWrapMode.Wrap;

            // シフトのランプ（下の中央）
            RectTransform shift = Panel(root, new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(360f, 86f), 0.6f);
            shiftPanel = shift.gameObject;
            for (int i = 0; i < shiftLamps.Length; i++)
                shiftLamps[i] = Lamp(shift, 30f + i * 62f, 10f, 52f, 18f);
            shiftLabel = Label(shift, 0, 32, 360, 28, 20, FontStyle.Bold, TextAnchor.MiddleCenter);
            runInfo = Label(shift, 0, 60, 360, 22, 13, FontStyle.Normal, TextAnchor.MiddleCenter);

            // 1 本ごとの結果
            RectTransform banner = Panel(root, new Vector2(0.5f, 0.5f), new Vector2(0f, 110f), new Vector2(600f, 170f), 0.8f);
            bannerPanel = banner.gameObject;
            bannerTitle = Label(banner, 0, 10, 600, 40, 28, FontStyle.Bold, TextAnchor.MiddleCenter);
            bannerText = Label(banner, 20, 56, 560, 110, 14, FontStyle.Normal, TextAnchor.UpperLeft);
            bannerText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bannerText.lineSpacing = 1.15f;

            // 勝負の結果
            RectTransform result = Panel(root, new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(560f, 280f), 0.84f);
            resultPanel = result.gameObject;
            resultTitle = Label(result, 0, 12, 560, 60, 48, FontStyle.Bold, TextAnchor.MiddleCenter);
            resultBody = Label(result, 20, 84, 520, 100, 14, FontStyle.Normal, TextAnchor.UpperLeft);
            resultBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            resultBody.lineSpacing = 1.2f;
            resultPrize = Label(result, 0, 196, 560, 30, 18, FontStyle.Bold, TextAnchor.MiddleCenter);
            resultPrize.color = Green;
            resultHint = Label(result, 0, 240, 560, 24, 13, FontStyle.Normal, TextAnchor.MiddleCenter);

            signalPanel.SetActive(false);
            guidePanel.SetActive(false);
            bannerPanel.SetActive(false);
            resultPanel.SetActive(false);
        }

        /// <summary>信号の柱: 上から黄・黄・黄・緑・赤（フライング）。</summary>
        void BuildTree(RectTransform parent)
        {
            RectTransform tree = Panel(parent, new Vector2(0f, 1f), new Vector2(45f, -9f), new Vector2(70f, 178f), 0.9f);
            treeObject = tree.gameObject;
            for (int i = 0; i < 3; i++) ambers[i] = Lamp(tree, 15f, 6f + i * 34f, 40f, 28f);
            greenLamp = Lamp(tree, 15f, 108f, 40f, 30f);
            redLamp = Lamp(tree, 15f, 144f, 40f, 28f);
        }

        /// <summary>人が両手を振り下ろす形: 体と、光る棒を持った左右の腕。</summary>
        void BuildFlagger(RectTransform parent)
        {
            var figure = new GameObject("Flagger", typeof(RectTransform));
            figure.layer = 5;
            var rt = (RectTransform)figure.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(10f, -4f);
            rt.sizeDelta = new Vector2(140f, 188f);
            flaggerObject = figure;
            // 体は暗い色にして、手に持った光る棒（白 → 緑）が目立つようにする
            Color body = new Color(0.32f, 0.35f, 0.42f);
            Lamp(rt, 62f, 52f, 26f, 26f).color = body;  // 頭
            Lamp(rt, 60f, 82f, 30f, 62f).color = body;  // 胴
            Lamp(rt, 62f, 144f, 10f, 42f).color = body; // 左足
            Lamp(rt, 78f, 144f, 10f, 42f).color = body; // 右足
            leftArm = Arm(rt, new Vector2(62f, -86f), body, out leftStick);
            rightArm = Arm(rt, new Vector2(88f, -86f), body, out rightStick);
        }

        /// <summary>肩を軸に回る腕。先に光る棒を持つ。</summary>
        RectTransform Arm(RectTransform parent, Vector2 shoulder, Color color, out Image stick)
        {
            var arm = new GameObject("Arm", typeof(RectTransform));
            arm.layer = 5;
            var rt = (RectTransform)arm.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0f); // 肩（下の端）を軸に回す
            rt.anchoredPosition = shoulder;
            rt.sizeDelta = new Vector2(8f, 46f);
            var image = arm.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            var s = new GameObject("Stick", typeof(RectTransform));
            s.layer = 5;
            var srt = (RectTransform)s.transform;
            srt.SetParent(rt, false);
            srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 1f);
            srt.pivot = new Vector2(0.5f, 0f);
            srt.anchoredPosition = Vector2.zero;
            srt.sizeDelta = new Vector2(10f, 30f);
            stick = s.AddComponent<Image>();
            stick.raycastTarget = false;
            return rt;
        }

        Image Lamp(RectTransform parent, float x, float y, float width, float height)
        {
            var go = new GameObject("Lamp", typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(width, height);
            var image = go.AddComponent<Image>();
            image.color = Off;
            image.raycastTarget = false;
            return image;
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
