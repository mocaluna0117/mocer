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
    ///  ・その下: スタートの合図の小さな帯（黄・黄・黄・緑・赤のランプ、または振り下ろす人の様子）と「GO」。
    ///    合図そのものは、コースの上の信号の柱・振り下ろす人（DragStartProps）で見せる。ここは見落とさないための補助で、
    ///    コースの上の柱や人に重ならないよう、細い帯にしている
    ///  ・下の中央: 待ち方の説明と、反応時間・60ft
    ///  ・右下: 針の回転計（Tachometer。ギア・速度・シフトのいちばん速い回転と発進の回転の印）と、その上のシフトのランプ
    ///    （その車でいちばん速くなる回転で点く）
    ///  ・左上（ストーリーだけ）: 賭けのカード（相手・車・賭け金・鷲尾への借り。StoryDrag が StoryCard に入れる）
    ///  ・画面の中央: 1 本ごとの結果と、勝負の結果。勝負の結果には、最後の 1 本の振り返り（DragReview）を付ける:
    ///    数字（反応・60ft・ET・発進の回転・空転・シフト・前の 1 本との差）と、直すと速くなるところ
    /// 色は「裏」の場面の色（茶色がかった黒の板・差し色の橙。docs/ui.md。HudStyle）。2026-12-16 に上質化した。
    /// TelemetryHUD は、ゼロヨンでは並べ方を変える（compactLayout: 細かい計器とタイヤの欄を隠し、天気とお金を左上へ）。
    /// </summary>
    public class DragHUD : MonoBehaviour
    {
        public DragRace race;

        /// <summary>ストーリーの勝負で、結果の欄のいちばん下に出す案内（StoryDrag が入れる。「まもなく次へ進みます」など）。</summary>
        public string StoryResultHint;

        /// <summary>ストーリーの賭けのカード（相手・車・賭け金・鷲尾への借り。StoryDrag が入れる。空なら出さない）。</summary>
        public string StoryCard;

        static readonly Color Green = HudStyle.Good;
        static readonly Color Red = HudStyle.Bad;
        static readonly Color Amber = new Color(1f, 0.68f, 0.1f);
        static readonly Color Off = new Color(0.2f, 0.18f, 0.16f);
        static readonly Color Gray = HudStyle.Muted;

        Font font;
        Canvas canvas;
        Text title, stakeText, heatLine, gap, timer, hint, guide, goText, runInfo, flaggerText, storyCardText;
        Text bannerTitle, bannerText, resultTitle, resultBody, resultPrize, resultHint;
        Text reviewTitle, reviewFacts, adviceTitle, adviceBody;
        RectTransform resultRect, guideRect, runRect;
        TelemetryHUD telemetry;
        GameObject signalPanel, guidePanel, treeObject, flaggerObject, bannerPanel, resultPanel, shiftPanel, runPanel, storyCardPanel;
        readonly Tachometer tacho = new Tachometer();
        Image[] ambers = new Image[3];
        Image greenLamp, redLamp;
        Image[] shiftLamps = new Image[5];
        PlayerDriverInput input;

        /// <summary>画面の Canvas（テストで撮影するときに使う）。</summary>
        public Canvas Canvas => canvas;

        /// <summary>針の回転計（テスト用）。</summary>
        public Tachometer Tacho => tacho;

        /// <summary>賭けのカードを出しているか・その文（テスト用）。</summary>
        public bool StoryCardShowing => storyCardPanel != null && storyCardPanel.activeSelf;
        public string StoryCardText => storyCardText != null ? storyCardText.text : "";

        /// <summary>下の中央の、待ち方の説明の欄と反応時間の欄（テスト用。台詞の箱と重ならないかを見る）。</summary>
        public RectTransform GuidePanelRect => guideRect;
        public RectTransform RunPanelRect => runRect;

        void Start()
        {
            if (race == null) race = FindAnyObjectByType<DragRace>();
            Build();
            // 共通の計器をゼロヨンの並べ方に（細かい計器とタイヤの欄を隠し、天気とお金を左上へ。速度と回転は回転計が出す）
            telemetry = FindAnyObjectByType<TelemetryHUD>();
            if (telemetry != null) telemetry.compactLayout = true;
        }

        void Update() { Refresh(); }

        /// <summary>表示を更新する（テストから撮影前に呼べる）。</summary>
        public void Refresh()
        {
            if (race == null || race.Signal == null || title == null) return;
            if (input == null && race.player != null) input = race.player.GetComponent<PlayerDriverInput>();
            DragRace.Phase state = race.State;

            title.text = race.storyMode
                ? $"賭けのゼロヨン  vs {race.Skill.name}   1本勝負"
                : $"ゼロヨン  vs {race.Skill.name}   {(race.Format == DragFormat.Single ? "1本勝負" : "3本勝負")}（勝ち {race.Wins}回）";
            // 賭け金は、差し色の橙で右に分けて出す（いちばん大事な数字なので）
            stakeText.text = race.storyMode && race.storyStake > 0 ? $"¥{race.storyStake:N0}" : "";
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
            hint.text = race.storyMode ? $"Enter=やり直し   {ToggleKey}=AT/MT   Esc=一時停止"
                                       : $"Enter=やり直し   Tab=相手の強さ   {ToggleKey}=AT/MT   G=ガレージ";

            PlaceBottomPanels();
            RefreshSignal(state);
            RefreshShiftLight(state);
            RefreshStoryCard(state);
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
                // 振り下ろす人の様子（待つ長さは毎回ちがうので、いつ振り下ろすかは書かない）
                flaggerText.text = go || jumped ? ""
                    : t < 0f ? "スターターが前に立った"
                    : s.FlaggerArms(t) < 1f ? "スターターが腕を上げる…"
                    : "構えた！ 振り下ろしで GO";
            }

            goText.gameObject.SetActive(go || jumped);
            goText.text = jumped ? "フライング" : "GO";
            goText.fontSize = jumped ? 13 : 26;
            goText.color = jumped ? Red : Green;

            // 待ち方の説明（キー配置に合わせる。キーが 2 つあるときは 1 つ目だけ出す）
            string hold = HoldKey;
            string gas = GasKey;
            // 発進の回転（ローンチコントロール）を決めてあれば、アクセルは踏みきってよい（エンジンがその回転で止まる）
            float launch = LaunchRpm;
            string wait = launch > 0f
                ? $"{hold}（サイドブレーキ）＋ {gas} 全開で待つ（ローンチ {launch:0}rpm）"
                : $"{hold}（サイドブレーキ）＋ {gas} で回転を上げて待つ";
            guide.text = state == DragRace.Phase.Staging
                ? launch > 0f ? $"スタートラインに並んでいます（発進の回転 {launch:0}rpm）"
                              : "スタートラインに並んでいます\n（発進の回転は、ガレージの「セッティング」で決められます）"
                : go || jumped ? "" : s.kind == DragSignalKind.Tree
                    ? $"{wait}\n緑で {hold} を離す（黄色は 0.5 秒おき。3 つ目の 0.5 秒あとに緑）"
                    : $"{wait}\n振り下ろした瞬間に {hold} を離す（待つ長さは毎回ちがう）";
            guidePanel.SetActive(guide.text.Length > 0);
        }

        void RefreshShiftLight(DragRace.Phase state)
        {
            VehicleController car = race.player;
            bool show = car != null && car.IsReady && state != DragRace.Phase.Finished;
            shiftPanel.SetActive(show);
            tacho.Root.gameObject.SetActive(show);
            if (!show)
            {
                runPanel.SetActive(false);
                return;
            }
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
            // （振り返りの「空転していた時間」と同じ判断）
            bool spinning = state == DragRace.Phase.Running && DragReview.IsSpinning(DragRace.MaxDrivenSlip(car), car.SpeedKmh);
            // 回転計の上に出す様子: MT なら上げるキーも出す（AT は自分で上がるので「シフト！」は出さない）
            string status = shiftNow && !pt.AutoShift ? $"シフト！（{ShiftUpKey}）" : spinning ? "空転中"
                : pt.LaunchControlActive ? "ローンチ" : "";
            Color statusColor = shiftNow && !pt.AutoShift ? Green : spinning ? Amber : HudStyle.Accent;
            string tcs = !car.aids.tcs ? "TCS 切" : car.TcsActive ? "TCS 作動" : "TCS 入";
            string gearText = pt.IsShifting ? "-" : gear < 0 ? "R" : gear == 0 ? "N" : gear.ToString();
            // 針はエンジンの回転（本物の回転計と同じ）。緑の印はシフトのいちばん速い回転、橙の印は発進の回転
            tacho.Set(pt.EngineRpm, car.spec.engine.redlineRpm, gear >= 1 && gear < pt.GearCount ? best : 0f, LaunchRpm,
                      gearText, car.SpeedKmh, $"{(pt.AutoShift ? "AT" : "MT")}  ・  {tcs}", status, statusColor);

            DragRun me = race.PlayerRun;
            var info = new System.Text.StringBuilder();
            // 走り出す前は、シフトのしかたを出す（ゼロヨンはふだん MT）
            if (!me.started && (state == DragRace.Phase.Staging || state == DragRace.Phase.Signal))
                info.Append(pt.AutoShift ? $"AT で走ります（{ToggleKey} で MT にすると自分でシフトできます）"
                                         : $"ランプが緑になったら {ShiftUpKey} でシフトアップ（{ToggleKey} で AT）");
            if (me.started && me.foul == DragFoul.None) info.Append($"反応 {me.startTime:0.000}秒");
            if (me.sixtyFootTime > 0f) info.Append($"   60ft {me.sixtyFootTime:0.000}秒");
            if (me.halfTime > 0f) info.Append($"   200m {me.halfTime:0.000}秒");
            runInfo.text = info.ToString();
            runPanel.SetActive(runInfo.text.Length > 0 && !race.Won.HasValue);
        }

        /// <summary>ストーリーの賭けのカード: 走り出す前だけ出す（走っている間と結果の間は、じゃまにならないよう隠す）。</summary>
        void RefreshStoryCard(DragRace.Phase state)
        {
            bool before = state == DragRace.Phase.Staging || (state == DragRace.Phase.Signal && !race.PlayerRun.started);
            bool show = race.storyMode && !string.IsNullOrEmpty(StoryCard) && before && !race.Won.HasValue;
            storyCardPanel.SetActive(show);
            if (show) storyCardText.text = StoryCard;
        }

        /// <summary>
        /// プレイヤーの車の「発進の回転」（ローンチコントロール）[rpm]。使っていなければ 0。
        /// 回転の上限以上に決めてあるときも、エンジン側では使わない扱いなので 0 にする。
        /// </summary>
        float LaunchRpm
        {
            get
            {
                VehicleController car = race.player;
                if (car == null || car.spec == null) return 0f;
                float rpm = car.spec.engine.launchControlRpm;
                return rpm > 0f && rpm < car.spec.engine.redlineRpm ? rpm : 0f;
            }
        }

        bool UsingKeyboard => input == null || input.UsingKeyboard;
        /// <summary>合図まで押しておくキー（サイドブレーキ。キー配置に合わせる。キーが 2 つあるときは 1 つ目）。</summary>
        string HoldKey => UsingKeyboard && input != null && input.Layout.handbrake.Length > 0 ? KeyboardLayout.KeyName(input.Layout.handbrake[0]) : UsingKeyboard ? "Shift" : "A";
        /// <summary>アクセルのキー。</summary>
        string GasKey => UsingKeyboard && input != null && input.Layout.throttle.Length > 0 ? KeyboardLayout.KeyName(input.Layout.throttle[0]) : UsingKeyboard ? "↑" : "RT";
        /// <summary>シフトアップのキー（キーボードは E、ゲームパッドは右側の B / ○）。</summary>
        string ShiftUpKey => UsingKeyboard ? "E" : "B";
        /// <summary>AT と MT を切り替えるキー（キーボードは M、ゲームパッドは Y / △）。</summary>
        string ToggleKey => UsingKeyboard ? "M" : "Y";
        /// <summary>TCS（空転を抑える装置）を入れ切りするキー（キーボードは 2、ゲームパッドは十字キーの右）。</summary>
        string TcsKey => UsingKeyboard ? "2" : "十字キーの右";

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
            // 結果の間は、左下のタイヤの欄を隠す（結果の欄と重なるので）
            if (telemetry == null) telemetry = FindAnyObjectByType<TelemetryHUD>();
            if (telemetry != null) telemetry.hideTirePanel = race.Won.HasValue;
            if (!race.Won.HasValue) return;
            bool won = race.Won.Value;
            resultTitle.text = won ? "勝ち！" : "負け";
            resultTitle.color = won ? Green : Red;
            var body = new System.Text.StringBuilder();
            for (int i = 0; i < race.Heats.Count; i++)
                body.Append($"{(race.Heats[i].playerWon ? "○" : "×")} {i + 1}本目  {race.Heats[i].reason}\n");
            float best = race.BestEt;
            if (best > 0f && !race.storyMode) body.Append($"この車のいちばん速いタイム: {best:0.000}秒");
            resultBody.text = body.ToString();
            if (race.storyMode)
            {
                // 賭けのゼロヨン: 勝てば相手の賭け金をもらい、負ければ払う（足りない分は鷲尾への借り。StoryLogic.PayStake）
                resultPrize.text = race.storyStake <= 0 ? "" : won ? $"賭け金 ＋¥{race.storyStake:N0}" : $"賭け金 −¥{race.storyStake:N0}";
                resultHint.text = StoryResultHint ?? "";
            }
            else
            {
                resultPrize.text = $"賞金 ¥{race.Prize:N0}" + (race.Bonus > 0 ? $"  ＋ 初勝利ボーナス ¥{race.Bonus:N0}" : "");
                resultHint.text = "Enter=もう一度   Tab=相手の強さを変える   G=ガレージ";
            }
            RefreshReview(race.LastHeat?.review);
            LayoutResult();
        }

        /// <summary>勝負の結果の欄に、最後の 1 本の振り返りを出す。</summary>
        void RefreshReview(DragReview review)
        {
            bool show = review != null && review.HasContent;
            reviewTitle.gameObject.SetActive(show);
            reviewFacts.gameObject.SetActive(show);
            adviceTitle.gameObject.SetActive(show);
            adviceBody.gameObject.SetActive(show);
            if (!show) return;
            string which = race.Heats.Count > 1 ? $"{review.heatNumber}本目" : "この 1 本";
            reviewTitle.text = $"―― 振り返り（{which}） ――";
            reviewFacts.text = string.Join("\n", review.FactLines());
            reviewFacts.gameObject.SetActive(reviewFacts.text.Length > 0);
            var advice = review.Advice(ShiftUpKey, ToggleKey, HoldKey, TcsKey);
            adviceTitle.text = advice.Count > 0 ? "直すと速くなるところ" : "直すところは見つかりませんでした";
            var body = new System.Text.StringBuilder();
            // 多すぎると読まないので、大事な順に 3 つまで
            for (int i = 0; i < advice.Count && i < MaxAdvice; i++) body.Append(i > 0 ? "\n" : "").Append("・").Append(advice[i]);
            if (advice.Count == 0 && review.CleanFinish)
                body.Append("発進の回転（ガレージの「セッティング」）を変えて、60ft と ET が縮むか比べてみよう");
            adviceBody.text = body.ToString();
            adviceBody.gameObject.SetActive(adviceBody.text.Length > 0);
        }

        const int MaxAdvice = 3;

        /// <summary>
        /// 勝負の結果の欄の中身を、上から順に詰めて並べ、欄の高さを中身に合わせる
        /// （振り返りの文の長さは毎回ちがうので、決まった位置に置くと、はみ出したり空いたりする）。
        /// </summary>
        void LayoutResult()
        {
            float y = 8f;
            void Place(Text t, float gapAfter)
            {
                if (!t.gameObject.activeSelf) return;
                RectTransform rt = t.rectTransform;
                float height = Mathf.Ceil(t.preferredHeight);
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -y);
                rt.sizeDelta = new Vector2(rt.sizeDelta.x, height);
                y += height + gapAfter;
            }
            Place(resultTitle, 4f);
            Place(resultBody, 4f);
            Place(resultPrize, 10f);
            Place(reviewTitle, 4f);
            Place(reviewFacts, 8f);
            Place(adviceTitle, 2f);
            Place(adviceBody, 10f);
            Place(resultHint, 6f);
            resultRect.sizeDelta = new Vector2(resultRect.sizeDelta.x, y);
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

            // 上の中央（勝負の名前・何本目・相手との差・タイム）。大事な板なので、上のふちに差し色の線
            RectTransform top = Panel(root, new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(360f, 128f), 0.82f);
            HudStyle.AccentLine(top);
            title = Label(top, 12, 5, 250, 20, 13);
            title.color = HudStyle.Muted;
            stakeText = Label(top, 230, 3, 118, 22, 17, FontStyle.Bold, TextAnchor.MiddleRight);
            stakeText.color = HudStyle.Accent;
            heatLine = Label(top, 12, 25, 336, 20, 13);
            gap = Label(top, 0, 46, 360, 32, 22, FontStyle.Bold, TextAnchor.MiddleCenter);
            timer = Label(top, 0, 80, 360, 22, 15, FontStyle.Normal, TextAnchor.MiddleCenter);
            hint = Label(top, 0, 104, 360, 20, 11, FontStyle.Normal, TextAnchor.MiddleCenter);
            hint.color = Gray;

            // スタートの合図の帯（上の中央の下。コースの上の信号の柱・振り下ろす人に重ならない細さ）
            // （右の車線から見ると、信号の柱は画面の中央の少し左に見えるので、帯は細くする）
            RectTransform signal = Panel(root, new Vector2(0.5f, 1f), new Vector2(0f, -146f), new Vector2(250f, 38f), 0.72f);
            signalPanel = signal.gameObject;
            BuildTree(signal);
            BuildFlagger(signal);
            goText = Label(signal, 186, 0, 64, 38, 26, FontStyle.Bold, TextAnchor.MiddleCenter);

            // 待ち方の説明（下の中央、反応時間の欄の上）。使うキーはここに出る（台詞の「使うキーは、走る画面に出ます」）
            // （ストーリーでは台詞の箱の上へずらす。PlaceBottomPanels）
            guideRect = Panel(root, new Vector2(0.5f, 0f), new Vector2(0f, GuideY), new Vector2(480f, 46f), 0.8f);
            guidePanel = guideRect.gameObject;
            guide = Label(guideRect, 8, 4, 464, 40, 13, FontStyle.Normal, TextAnchor.MiddleCenter);
            guide.horizontalOverflow = HorizontalWrapMode.Wrap;

            // 反応時間・60ft（下の中央）
            RectTransform run = Panel(root, new Vector2(0.5f, 0f), new Vector2(0f, RunY), new Vector2(480f, 30f), 0.8f);
            runRect = run;
            runPanel = run.gameObject;
            runInfo = Label(run, 0, 4, 480, 22, 13, FontStyle.Normal, TextAnchor.MiddleCenter);

            // 右下: 針の回転計と、その上のシフトのランプ
            tacho.Build(root, font, new Vector2(1f, 0f), new Vector2(-16f, 16f));
            const float lampBarWidth = 232f;
            RectTransform shift = Panel(root, new Vector2(1f, 0f), new Vector2(-16f - (Tachometer.Size - lampBarWidth) * 0.5f, 22f + Tachometer.Size),
                                        new Vector2(lampBarWidth, 22f), 0.82f);
            shiftPanel = shift.gameObject;
            for (int i = 0; i < shiftLamps.Length; i++)
                shiftLamps[i] = Lamp(shift, 4f + i * 45.6f, 4f, 40f, 14f);

            // 左上（ストーリーだけ）: 賭けのカード。天気とお金の欄（TelemetryHUD をゼロヨンの並べ方にしたとき左上に来る）の下
            RectTransform card = Panel(root, new Vector2(0f, 1f), new Vector2(12f, -130f), new Vector2(300f, 88f), 0.85f);
            HudStyle.AccentLine(card);
            storyCardPanel = card.gameObject;
            storyCardText = Label(card, 12, 8, 280, 74, 14, FontStyle.Normal, TextAnchor.UpperLeft);
            storyCardText.lineSpacing = 1.2f;
            storyCardText.supportRichText = true;

            // 1 本ごとの結果
            RectTransform banner = Panel(root, new Vector2(0.5f, 0.5f), new Vector2(0f, 110f), new Vector2(600f, 170f), 0.88f);
            HudStyle.AccentLine(banner);
            bannerPanel = banner.gameObject;
            bannerTitle = Label(banner, 0, 10, 600, 40, 28, FontStyle.Bold, TextAnchor.MiddleCenter);
            bannerText = Label(banner, 20, 56, 560, 110, 14, FontStyle.Normal, TextAnchor.UpperLeft);
            bannerText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bannerText.lineSpacing = 1.15f;

            // 勝負の結果と振り返り（上の欄のすぐ下から。高さは中身に合わせて LayoutResult で決める）
            // 幅は、左上の速度の欄・右下のお金と天気の欄に重ならない大きさ
            RectTransform result = Panel(root, new Vector2(0.5f, 1f), new Vector2(0f, -148f), new Vector2(ResultWidth, 300f), 0.9f);
            HudStyle.AccentLine(result);
            resultRect = result;
            resultPanel = result.gameObject;
            const float inner = ResultWidth - 40f;
            resultTitle = Label(result, 0, 0, ResultWidth, 50, 40, FontStyle.Bold, TextAnchor.MiddleCenter);
            resultBody = WrappedLabel(result, 20, inner, 13, FontStyle.Normal);
            resultPrize = Label(result, 0, 0, ResultWidth, 26, 17, FontStyle.Bold, TextAnchor.MiddleCenter);
            resultPrize.color = Green;
            reviewTitle = Label(result, 0, 0, ResultWidth, 20, 14, FontStyle.Bold, TextAnchor.MiddleCenter);
            reviewTitle.color = HudStyle.Accent;
            reviewFacts = WrappedLabel(result, 20, inner, 13, FontStyle.Normal);
            adviceTitle = Label(result, 20, 0, inner, 20, 14, FontStyle.Bold, TextAnchor.MiddleLeft);
            adviceBody = WrappedLabel(result, 20, inner, 13, FontStyle.Normal);
            resultHint = Label(result, 0, 0, ResultWidth, 22, 13, FontStyle.Normal, TextAnchor.MiddleCenter);
            resultHint.color = Gray;

            signalPanel.SetActive(false);
            guidePanel.SetActive(false);
            bannerPanel.SetActive(false);
            resultPanel.SetActive(false);
            runPanel.SetActive(false);
            storyCardPanel.SetActive(false);
        }

        const float GuideY = 58f, RunY = 20f;

        /// <summary>
        /// ストーリーでは、画面の下の中央に相手の台詞の箱（StoryLineBox。下から 24〜98）が出るので、
        /// 待ち方の説明と反応時間の欄を、その上（StoryLift だけ上）へずらす。
        /// </summary>
        void PlaceBottomPanels()
        {
            float lift = race.storyMode ? StoryLift : 0f;
            guideRect.anchoredPosition = new Vector2(0f, GuideY + lift);
            runRect.anchoredPosition = new Vector2(0f, RunY + lift);
        }

        /// <summary>ストーリーで説明の欄をずらす高さ（台詞の箱の上端 98 ＋すきま 6 − 反応時間の欄の下端 20）。</summary>
        public const float StoryLift = 84f;

        /// <summary>
        /// 勝負の結果の欄の幅。画面の中央に置くと、左上の速度の欄（右端 332）に重ならない。
        /// 高さは中身で変わる。右下のお金の欄（上端 600）に届かないよう、448 より低く保つ（振り返りの「直すところ」は 3 つまで）。
        /// </summary>
        const float ResultWidth = 560f;

        /// <summary>折り返す文の欄（高さは LayoutResult で中身に合わせる）。</summary>
        Text WrappedLabel(RectTransform parent, float x, float width, int size, FontStyle style)
        {
            Text t = Label(parent, x, 0, width, 20, size, style, TextAnchor.UpperLeft);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.lineSpacing = 1.15f;
            return t;
        }

        /// <summary>信号の柱のランプを横に並べたもの: 黄・黄・黄・緑・赤（フライング）。</summary>
        void BuildTree(RectTransform parent)
        {
            var row = new GameObject("TreeRow", typeof(RectTransform));
            row.layer = 5;
            var rt = (RectTransform)row.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(186f, 38f);
            treeObject = row;
            for (int i = 0; i < 3; i++) ambers[i] = Lamp(rt, 8f + i * 36f, 6f, 30f, 26f);
            greenLamp = Lamp(rt, 116f, 6f, 30f, 26f);
            redLamp = Lamp(rt, 152f, 6f, 30f, 26f);
        }

        /// <summary>振り下ろす人の様子を、短い文で出す（人そのものはコースの上にいる）。</summary>
        void BuildFlagger(RectTransform parent)
        {
            flaggerText = Label(parent, 8, 0, 180, 38, 13, FontStyle.Bold, TextAnchor.MiddleLeft);
            flaggerObject = flaggerText.gameObject;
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
            image.color = HudStyle.Panel(false, alpha); // 裏の場面の板（茶色がかった黒）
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
            text.color = HudStyle.Text;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }
    }
}
