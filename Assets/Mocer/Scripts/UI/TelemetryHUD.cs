using System.Collections.Generic;
using Mocer.Controls;
using Mocer.Environment;
using Mocer.Race;
using Mocer.Save;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Mocer.Hud
{
    /// <summary>
    /// 走行中の数値（テレメトリ）を画面に表示する、調整用のHUD。
    /// 「なぜ滑ったのか」「どのタイヤが限界か」を数字と色で確認できる。
    ///
    /// T キーで表示/非表示、H キーで操作説明の表示/非表示。
    ///
    /// 画面の部品（Canvas・文字・棒グラフ）は、再生開始時にこのスクリプトが自動で作る。
    /// 1280×720 を基準に配置し、画面サイズに合わせて全体を拡大縮小するので、
    /// Gameビューの大きさが変わっても重ならない。
    /// </summary>
    public class TelemetryHUD : MonoBehaviour
    {
        public VehicleController vehicle;
        public bool visible = true;

        /// <summary>ほかの画面の結果（ゼロヨンの勝負の結果など）を出している間、左下のタイヤの欄を隠す。</summary>
        [System.NonSerialized] public bool hideTirePanel;

        /// <summary>
        /// 右下のお金と天気の欄を隠す（2026-12-16。ストーリーの公式戦 StoryRace が入れる）。
        /// 公式戦は天気が決まっていて、途中でタイヤを買えず、ガレージへも行けないので、欄の中身が使えない。
        /// 画面の下の台詞の箱とも重なるため。
        /// </summary>
        [System.NonSerialized] public bool hideMoneyAndWeather;

        /// <summary>
        /// 上の中央のタイムの欄の、自己ベストの行に代わりに出す文（null ならふだんどおり）。ストーリーのドリフト大会（StoryContest）が
        /// 「1 本目 / 2 本・コースアウト 0 回」を出す（大会は自己ベストと関係が無いため）。
        /// </summary>
        [System.NonSerialized] public string storyNote;

        /// <summary>ストーリーの走りで、タイムの欄のいちばん下に出す知らせ（null なら「R=コースに戻る」）。大会は R が罰則になることを出す。</summary>
        [System.NonSerialized] public string storyStatus;

        /// <summary>
        /// タイムの欄の左上の見出しに、イベントの名前の代わりに出す文（null ならイベントの名前）。
        /// ドリフト大会は 1 周なので、フリー走行の「ドリフト（2周）」ではなく大会の名前を出す。
        /// </summary>
        [System.NonSerialized] public string storyTitle;

        /// <summary>
        /// ゼロヨンの並べ方（2026-12-16。DragHUD が入れる）。左上の細かい計器（速度・回転・ブースト・入力など）と左下のタイヤの欄を隠し、
        /// 天気とお金の欄を左上へ移して、ゼロヨンの板の色（裏の暖かい黒）にする。速度・回転・ギアは、ゼロヨンの針の回転計が出す。
        /// </summary>
        [System.NonSerialized] public bool compactLayout;
        bool appliedCompact;
        public bool showHelp = true;

        [Tooltip("表示を更新する間隔 [秒]。毎フレーム更新すると数字がちらついて読みにくい")]
        public float refreshInterval = 0.05f;

        static readonly string[] WheelNames = { "左前", "右前", "左後", "右後" };
        static readonly Color Green = new Color(0.35f, 0.9f, 0.45f);
        static readonly Color Yellow = new Color(1f, 0.85f, 0.3f);
        static readonly Color Red = new Color(1f, 0.3f, 0.25f);
        static readonly Color Blue = new Color(0.3f, 0.8f, 1f);
        static readonly Color Amber = new Color(1f, 0.72f, 0.3f);

        Canvas canvas;
        GameObject helpPanel, weatherPanel, timingPanel, driftPanel, resultPanel, moneyPanel, toastPanel, tirePanel, mainPanel;
        Text helpText, driftTotal, driftChain, resultTitle, resultValue, resultRank, resultPrize, resultInfo, resultToast, moneyText, toastText;
        // 結果の欄の、コーナーごとの振り返り（タイムアタックのとき）
        Text resultRankCaption, reviewTitle, reviewFacts, adviceTitle, adviceBody, tipsBody;
        GameObject reviewPanel;
        RectTransform resultRect, reviewRect;
        string lastHelp;
        PlayerDriverInput playerInput;
        WeatherSystem weather;
        CourseSession session;
        bool weatherSearched, sessionSearched;
        bool tireWarned; // タイヤの交換どきのお知らせを、もう出したか
        const float ToastTextHeight = 40f; // お知らせの文字の欄の、ふだんの高さ（2行ぶん）
        const float RedSlipToPeak = 1.5f;  // タイヤの欄を赤（滑っている）にする滑り（限界の何倍か）
        Text weatherText, roadText, hydroText;
        Text timingTitle, timingTime, timingBest, timingStatus;
        float timer;
        float fps = 60f;

        /// <summary>画面の更新回数（1秒あたり、なめらかにした値）。</summary>
        public float Fps => fps;

        // 更新する部品
        Text speedText, gearText, modeText, rpmText, driftText, gText, clutchText, assistText, aidsText;
        Image rpmBar, throttleBar, brakeBar, steerBar, boostBar;
        readonly Image[] wheelStrip = new Image[4];
        readonly Image[] wheelBar = new Image[4];
        readonly Text[] wheelLoad = new Text[4];
        readonly Text[] wheelAngle = new Text[4];
        readonly Text[] wheelRatio = new Text[4];
        readonly Text[] wheelTemp = new Text[4];
        readonly Text[] wheelWear = new Text[4];
        readonly Image[] wearBar = new Image[4];

        /// <summary>このHUDのCanvas（テストから画面を撮影するときに使う）。</summary>
        public Canvas Canvas => canvas;

        void Start()
        {
            Build();
            // コースのシーンなら走行ラインも出す（シーン作成メニューが置いていない古いシーン用）
            // （まっすぐ走るだけのゼロヨンには出さない）
            if (vehicle != null && FindAnyObjectByType<DrivingLine>() == null && FindAnyObjectByType<Mocer.Tracks.TrackRuntime>() != null
                && FindAnyObjectByType<Mocer.Race.DragRace>() == null)
                new GameObject("DrivingLine").AddComponent<DrivingLine>().vehicle = vehicle;
            // 一時停止メニュー（Esc / Start）。古いシーンでも使えるように、ここで付ける
            if (vehicle != null && GetComponent<PauseMenu>() == null) gameObject.AddComponent<PauseMenu>();
            // タイヤの煙・スキッド痕・車の音（シーン作成メニューが置いていない古いシーン用）
            if (vehicle != null && FindAnyObjectByType<Mocer.Effects.CarEffects>() == null)
                new GameObject("CarEffects").AddComponent<Mocer.Effects.CarEffects>();
        }

        void Update()
        {
            Keyboard keys = Keyboard.current;
            float unscaled = Time.unscaledDeltaTime;
            if (unscaled > 0f) fps = Mathf.Lerp(fps, 1f / unscaled, 1f - Mathf.Exp(-unscaled / 0.5f));
            if (keys != null && !Mocer.Core.GamePause.InputBlocked)
            {
                if (keys.tKey.wasPressedThisFrame) visible = !visible;
                if (keys.hKey.wasPressedThisFrame) showHelp = !showHelp;
            }
            if (canvas == null) return;

            canvas.enabled = visible && vehicle != null && vehicle.IsReady;
            // 結果（と振り返り）を出している間は、右上の操作説明を隠す（結果の欄を広く使うため）。
            // やり直す前の走りの振り返りだけを出しているときも同じ
            helpPanel.SetActive(showHelp && !resultPanel.activeSelf && !reviewPanel.activeSelf);
            if (!canvas.enabled) return;

            timer -= Time.unscaledDeltaTime;
            if (timer > 0f) return;
            timer = refreshInterval;
            Refresh();
        }

        /// <summary>表示内容を最新の値に更新する。</summary>
        public void Refresh()
        {
            if (canvas == null || vehicle == null || !vehicle.IsReady) return;
            if (compactLayout != appliedCompact) ApplyLayout();
            if (playerInput == null) playerInput = vehicle.GetComponent<PlayerDriverInput>();

            Powertrain pt = vehicle.Powertrain;
            DriverCommand cmd = vehicle.command;

            speedText.text = vehicle.SpeedKmh.ToString("0");
            gearText.text = pt.IsShifting ? "-" : pt.Gear < 0 ? "R" : pt.Gear == 0 ? "N" : pt.Gear.ToString();
            modeText.text = pt.AutoShift ? "AT" : "MT";

            float redline = vehicle.spec.engine.redlineRpm;
            rpmText.text = $"回転数 {pt.EngineRpm:0} rpm";
            SetBar(rpmBar, pt.EngineRpm / (redline + 300f));
            rpmBar.color = pt.EngineRpm > redline - 500f ? Red : Blue;

            SetBar(boostBar, pt.Boost);
            SetBar(throttleBar, cmd.throttle);
            SetBar(brakeBar, Mathf.Max(cmd.brake, cmd.handbrake));
            SetCenterBar(steerBar, cmd.steer);

            driftText.text = $"ドリフト角 {vehicle.BodySlipAngleDeg:+0;-0;0}°   舵角 {vehicle.SteerAngleDeg:+0;-0;0}°";
            Vector3 g = vehicle.LocalAccelG;
            gText.text = $"横G {g.x:+0.00;-0.00;0.00}   前後G {g.z:+0.00;-0.00;0.00}";
            clutchText.text = $"クラッチ {pt.ClutchEngagement * 100f:0}%   トルク {pt.EngineTorque:0} N·m";

            // ABS・TCS: オンなら名前を表示し、作動中は「作動」と出して色を変える
            string abs = !vehicle.aids.abs ? "ABS 切" : vehicle.AbsActive ? "ABS 作動" : "ABS 入";
            string tcs = !vehicle.aids.tcs ? "TCS 切" : vehicle.TcsActive ? "TCS 作動" : "TCS 入";
            // ドリフト補助は、タイヤのすり減り・雨・熱ダレで後輪のグリップが落ちるとお休みする。
            // そのときに「入」と出すと、「入」でも「切」でも同じなのに気づけないので、「お休み」と出す
            string drift = playerInput == null || !playerInput.UsingKeyboard ? ""
                         : !playerInput.DriftAssist ? "   ドリフト補助 切"
                         : playerInput.DriftAssistActive ? "   ドリフト補助 作動"
                         : playerInput.DriftAssistPaused ? "   ドリフト補助 お休み" // 理由まで書くと、ABS・TCS が「作動」のとき欄からはみ出す
                         : "   ドリフト補助 入";
            aidsText.text = $"{abs}   {tcs}{drift}";
            aidsText.color = vehicle.AbsActive || vehicle.TcsActive || (playerInput != null && playerInput.DriftAssistActive) ? Yellow : Color.white;

            if (playerInput != null)
            {
                string device = playerInput.UsingKeyboard ? "キーボード" : "ゲームパッド";
                float cut = playerInput.SpinGuardCut;
                assistText.text = cut > 0.02f ? $"入力 {device}   補助がアクセルを戻し中 {cut * 100f:0}%" : $"入力 {device}   FPS {fps:0}";
                assistText.color = cut > 0.02f ? Yellow : Color.white;
            }
            else
            {
                assistText.text = $"FPS {fps:0}";
            }

            RefreshWeather();
            RefreshTiming();
            RefreshCommon();

            for (int i = 0; i < 4; i++)
            {
                WheelState w = vehicle.Wheels[i];
                // 滑りが「いちばんグリップする滑り」の何倍か。限界の手前は黄、はっきり超えて本当に滑っていたら赤。
                // ABS のブレーキは限界のすぐ上（1〜1.3 倍）を行き来するので黄になる
                // （以前は 1.15 倍で赤にしていて、ABS が働くとずっと赤になり、ロックしているように見えた）
                float slip = w.SlipToPeak;
                Color c = !w.grounded ? Color.gray : slip > RedSlipToPeak ? Red : slip > 0.75f ? Yellow : Green;

                wheelStrip[i].color = c;
                wheelBar[i].color = c;
                SetBar(wheelBar[i], w.GripUsage);
                wheelLoad[i].text = $"{WheelNames[i]}  荷重 {w.load / 1000f:0.0} kN";
                wheelAngle[i].text = $"スリップ角 {w.slipAngleRad * Mathf.Rad2Deg:+0.0;-0.0;0.0}°";
                wheelRatio[i].text = $"スリップ率 {w.slipRatio:+0.00;-0.00;0.00}";

                // 温度: 冷えすぎ=青、ちょうどよい=緑、熱すぎ=赤。グリップが何%落ちているかも出す
                TireState tire = vehicle.tires[i];
                float tempGrip = TireModel.TemperatureGripFactor(w.tire, tire.temperature);
                bool cold = tire.temperature < w.tire.optimalTemperature;
                wheelTemp[i].color = tempGrip > 0.98f ? Green : cold ? Blue : Red;
                wheelTemp[i].text = tempGrip > 0.995f
                    ? $"温度 {tire.temperature:0}℃"
                    : $"温度 {tire.temperature:0}℃  グリップ-{(1f - tempGrip) * 100f:0}%";

                // 摩耗: 残りの量を棒で表示（減るほど短く、色が緑→黄→赤に変わる）
                float remaining = 1f - tire.wear;
                Color wearColor = remaining < 0.2f ? Red : remaining < 0.5f ? Yellow : Green;
                wheelWear[i].text = $"残り {remaining * 100f:0}%";
                wheelWear[i].color = wearColor;
                wearBar[i].color = wearColor;
                SetBar(wearBar[i], remaining);
            }
        }

        /// <summary>右下の天候欄。シーンに WeatherSystem が無ければ表示しない。</summary>
        void RefreshWeather()
        {
            if (!weatherSearched)
            {
                weather = FindAnyObjectByType<WeatherSystem>();
                weatherSearched = true;
            }
            weatherPanel.SetActive(weather != null && weather.Simulation != null && !hideMoneyAndWeather);
            if (!weatherPanel.activeSelf) return;

            WeatherSimulation sim = weather.Simulation;
            WeatherSettings w = sim.Current;
            string name = sim.PatternRunning ? $"変化する天気（{sim.TargetName}）"
                        : sim.IsTransitioning ? $"→ {sim.TargetName}"
                        : sim.TargetName;
            int hour = Mathf.FloorToInt(w.timeOfDay);
            int minute = Mathf.FloorToInt((w.timeOfDay - hour) * 60f);
            weatherText.text = $"天候 {name}    {hour:00}:{minute:00}    気温 {w.ambientTemperature:0}℃";

            TrackWaterState road = sim.Surface;
            string state = road.waterDepthMm > 1.5f ? "水たまり" : road.waterDepthMm > 0.3f ? "水が浮いている"
                         : road.wetness > 0.7f ? "濡れ" : road.wetness > 0.15f ? "湿り" : "乾燥";
            string fog = w.fogDensity > 0.015f ? "濃い" : w.fogDensity > 0.005f ? "薄い" : "なし";
            roadText.text = $"路面 {state} {road.wetness * 100f:0}%    水深 {road.waterDepthMm:0.0}mm    霧 {fog}";

            float hydro = vehicle.MaxHydroplaning;
            hydroText.text = hydro > 0.25f ? $"ハイドロプレーニング！ タイヤが水に浮いています（{hydro * 100f:0}%）" : "";
        }

        /// <summary>上中央のタイム表示・ドリフトの得点・結果。シーンにコースのイベントが無ければ表示しない。</summary>
        void RefreshTiming()
        {
            if (!sessionSearched)
            {
                session = FindAnyObjectByType<CourseSession>();
                sessionSearched = true;
            }
            bool active = session != null && session.Timer != null;
            timingPanel.SetActive(active);
            if (!active)
            {
                driftPanel.SetActive(false);
                resultPanel.SetActive(false);
                tirePanel.SetActive(!hideTirePanel && !compactLayout);
                return;
            }

            LapTimer timer = session.Timer;
            CourseEvent ev = session.CurrentEvent;
            bool drift = ev.mode == EventMode.Drift;
            bool loop = session.Definition.closed;
            bool running = timer.Phase == TimingPhase.Running && session.Result == null;
            string place = !running ? ""
                : loop ? $"LAP {Mathf.Min(timer.Lap, session.Laps)}/{session.Laps}"
                : $"ゴールまで {session.RemainingDistance / 1000f:0.00}km";
            timingTitle.text = $"{storyTitle ?? ev.displayName}  {place}";

            EventRecord record = session.Record;
            if (drift)
            {
                timingTime.text = $"{session.Drift.Total:N0}";
                timingTime.color = Color.white;
                string best = record != null && record.bestScore >= 0 ? $"{record.bestScore:N0}点" : "なし";
                timingBest.text = $"自己ベスト {best}   タイム {LapTimer.Format(timer.Time)}";
            }
            else
            {
                timingTime.text = LapTimer.Format(timer.Time);
                timingTime.color = running && !timer.LapValid ? Red : Color.white;
                string best = record != null && record.bestTime >= 0f ? LapTimer.Format(record.bestTime) : "-:--.---";
                string last = timer.LastLap.HasValue ? LapTimer.Format(timer.LastLap.Value) + (timer.LastLapValid ? "" : "（無効）") : "-:--.---";
                timingBest.text = loop ? $"自己ベスト {best}  前回 {last}" : $"自己ベスト {best}";
            }

            if (storyNote != null) timingBest.text = storyNote; // ストーリーのドリフト大会: 何本目と、コースアウトの回数

            // いちばん大事な知らせを1つだけ出す
            string status;
            Color color = Color.white;
            if (session.Result != null) status = session.storyMode ? "ゴール" : "Enter=もう一度   Tab=モード切替";
            else if (session.WrongWay) { status = "逆走しています！"; color = Red; }
            else if (timer.Phase == TimingPhase.WaitingForStart) status = "スタートラインを越えると計測開始";
            else if (!drift && !timer.LapValid) { status = $"{timer.InvalidReason}：この周のタイムは記録されません"; color = Red; }
            else if (!drift && session.SinceLastEvent < 3f && timer.LastSplitIndex > 0 && timer.LastSplitDelta.HasValue)
            {
                float delta = timer.LastSplitDelta.Value;
                string label = session.LastEvent == TimingEvent.Lap || session.LastEvent == TimingEvent.Finished ? "ラップ" : $"区間{timer.LastSplitIndex}";
                status = $"{label}  {(delta <= 0f ? "-" : "+")}{Mathf.Abs(delta):0.000}（今日のベスト比）";
                color = delta <= 0f ? Green : Yellow;
            }
            else status = session.storyMode ? storyStatus ?? "R=コースに戻る" : "R=コースに戻る  Enter=やり直し  Tab=モード";
            timingStatus.text = status;
            timingStatus.color = color;

            RefreshDrift(drift && running);
            RefreshResult();
        }

        void RefreshDrift(bool show)
        {
            driftPanel.SetActive(show);
            if (!show) return;
            DriftScorer d = session.Drift;
            if (d.ChainActive)
            {
                driftTotal.text = $"+{d.PendingPoints:N0}";
                driftTotal.color = Yellow;
                driftChain.text = $"連続中  ×{d.Multiplier:0.0}   （切り返すと倍率アップ）";
                driftChain.color = Color.white;
            }
            else if (session.SinceDriftEvent < 2f && session.LastDriftEvent == DriftEvent.ChainBanked)
            {
                driftTotal.text = $"+{d.LastBanked:N0}";
                driftTotal.color = Green;
                driftChain.text = "確定！";
                driftChain.color = Green;
            }
            else if (session.SinceDriftEvent < 2f && session.LastDriftEvent == DriftEvent.ChainFailed)
            {
                driftTotal.text = "0";
                driftTotal.color = Red;
                driftChain.text = $"失敗：{d.LastFailReason}（この連続の点は入りません）";
                driftChain.color = Red;
            }
            else
            {
                driftTotal.text = "";
                driftChain.text = $"ドリフトで点数（角度{d.minAngleDeg:0}°以上・{d.minSpeedKmh:0}km/h以上）";
                driftChain.color = Color.white;
            }
        }

        void RefreshResult()
        {
            RunResult r = session.storyMode ? null : session.Result; // ストーリーの走りは結果の枠を出さない（台詞で終わる）
            // タイムアタックを途中でやり直したときは、結果の代わりに、やり直す前の走りの振り返りだけを出す
            // （スタートラインを越えるまで。CourseSession.RestartReview）
            CornerReview before = r == null && !session.storyMode ? session.RestartReview : null;
            bool reviewOnly = before != null && before.HasContent;
            resultPanel.SetActive(r != null);
            // 横幅の狭い画面で結果・振り返りと重ならないよう、出している間は左下のタイヤ欄を隠す
            tirePanel.SetActive(r == null && !reviewOnly && !hideTirePanel && !compactLayout);
            if (r == null)
            {
                if (reviewOnly) RefreshReview(before, true);
                else reviewPanel.SetActive(false);
                return;
            }
            CourseEvent ev = r.courseEvent;
            resultTitle.text = $"{session.Definition.displayName}  {ev.displayName}";
            if (ev.mode == EventMode.Drift)
                resultValue.text = $"得点 {r.score:N0}";
            else
                resultValue.text = r.valid ? $"タイム {LapTimer.Format(r.time)}" : "記録なし（コースアウト）";
            // ランクと横に並べているので、長い文（記録なし）は字を小さくして、ランクの字に重ならないようにする
            resultValue.fontSize = r.valid || ev.mode == EventMode.Drift ? 26 : 20;
            resultRank.text = EventCatalog.RankName(r.rank);
            resultRank.color = r.rank == Rank.S ? new Color(1f, 0.85f, 0.2f) : r.rank == Rank.A ? Green : r.rank == Rank.None ? Red : Color.white;
            resultPrize.text = r.bonus > 0
                ? $"賞金 ¥{r.prize:N0} ＋ ランク初達成ボーナス ¥{r.bonus:N0}"
                : $"賞金 ¥{r.prize:N0}";
            float? next = ev.NextTarget(r.rank);
            string nextText = !next.HasValue ? "最高ランクです！"
                : ev.mode == EventMode.Drift ? $"次のランクまで: {next.Value:N0}点以上"
                : $"次のランクまで: {LapTimer.Format(next.Value)} 以内";
            string laps = r.laps.Count > 1 ? $"各周 {string.Join(" / ", r.laps)}\n" : "";
            resultInfo.text = $"{(r.newBest ? "自己ベスト更新！\n" : "")}{laps}{nextText}   所持金 ¥{r.moneyAfter:N0}";
            RefreshReview(session.Review, false);
        }

        /// <summary>シフトダウンのキーの名前（振り返りの文に使う）。</summary>
        string ShiftDownKey => playerInput == null || playerInput.UsingKeyboard ? "Q" : "X(□)";

        /// <summary>
        /// タイムアタックのコーナーごとの振り返り（CornerReview）を出す。ふだんは結果の欄の下に出す。
        /// beforeRestart のときは、途中でやり直す前の走りの振り返りで、結果の欄なしで出す。
        /// </summary>
        void RefreshReview(CornerReview review, bool beforeRestart)
        {
            bool show = review != null && review.HasContent;
            reviewPanel.SetActive(show);
            if (!show) return;
            reviewTitle.text = beforeRestart
                ? "―― やり直す前の走りの、コーナーごとの振り返り（スタートラインを越えると消えます） ――"
                : "―― コーナーごとの振り返り ――";
            reviewFacts.text = string.Join("\n", review.FactLines());
            List<string> advice = review.Advice();
            adviceTitle.text = advice.Count > 0 ? "直すと速くなるところ" : "直すところは見つかりませんでした";
            var body = new System.Text.StringBuilder();
            for (int i = 0; i < advice.Count; i++) body.Append(i > 0 ? "\n" : "").Append("・").Append(advice[i]);
            if (advice.Count == 0)
                body.Append(review.CanCompare ? "前の走りとの差が大きいコーナーで、走り方を変えて比べてみよう"
                                              : "ドリフトとグリップで走り比べると、コーナーごとのタイムの差が出ます");
            adviceBody.text = body.ToString();
            List<string> tips = review.Tips(ShiftDownKey);
            tipsBody.text = tips.Count > 0 ? "こつ\n" + string.Join("\n", tips) : "";
            tipsBody.gameObject.SetActive(tips.Count > 0);
        }

        /// <summary>
        /// 結果の欄と振り返りの欄の中身を、上から順に詰めて並べ、欄の高さを中身に合わせる
        /// （振り返りの文の長さは毎回ちがうので、決まった位置に置くと、はみ出したり空いたりする）。
        /// 振り返りの欄は、結果の欄のすぐ下に置く。結果の欄が無いとき（やり直す前の走りの振り返り）は、
        /// 左上の速度の欄の下から置く。
        /// </summary>
        void LayoutResult()
        {
            float y = 10f;
            void Place(Text t, float gapAfter)
            {
                if (!t.gameObject.activeSelf) return;
                RectTransform rt = t.rectTransform;
                float height = Mathf.Ceil(t.preferredHeight);
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -y);
                rt.sizeDelta = new Vector2(rt.sizeDelta.x, height);
                y += height + gapAfter;
            }
            float reviewTop;
            if (resultPanel.activeSelf)
            {
                Place(resultTitle, 4f);
                // タイムとランクは横に並べる（縦に並べると、振り返りの欄が画面の下まで届くため）
                const float rowHeight = 52f;
                foreach (Text t in new[] { resultValue, resultRankCaption, resultRank })
                    t.rectTransform.anchoredPosition = new Vector2(t.rectTransform.anchoredPosition.x, -y);
                y += rowHeight + 6f;
                Place(resultPrize, 6f);
                Place(resultInfo, 6f);
                resultToast.gameObject.SetActive(resultToast.text.Length > 0);
                Place(resultToast, 6f);
                resultRect.sizeDelta = new Vector2(resultRect.sizeDelta.x, y);
                reviewTop = resultRect.anchoredPosition.y - y - 8f; // 結果の欄の 8 下から
            }
            else
            {
                // 振り返りの欄は横に広いので、左上の速度の欄（下端 324）に重ならないよう、その下から置く
                reviewTop = -ReviewOnlyTop;
            }

            if (!reviewPanel.activeSelf) return;
            reviewRect.anchoredPosition = new Vector2(0f, reviewTop);
            y = 8f;
            // すき間は、直すところが 3 つ・お知らせありでも画面の下に収まる大きさ（2026-12-16、Noto Sans JP にして少し詰めた）
            Place(reviewTitle, 6f);
            Place(reviewFacts, 6f);
            Place(adviceTitle, 4f);
            Place(adviceBody, 6f);
            Place(tipsBody, 6f);
            reviewRect.sizeDelta = new Vector2(reviewRect.sizeDelta.x, y);
        }


        /// <summary>
        /// 右下の所持金の欄。タイヤが交換どき（8割以上減った）なら、赤い字で交換をすすめる。
        /// 減ったタイヤは同じ走り方でもずっと滑りやすくなる（使い切ると、グリップが新品の 65%）のに、
        /// 左下のタイヤ欄の「残り 0%」だけでは気づきにくかったため（2026-12-02、すり減った後輪のまま
        /// 「スピンしやすい」と感じていた）。交換どきになったときに一度だけ、画面の上にもお知らせを出す。
        /// </summary>
        void RefreshTireWarning(PlayerProfile profile)
        {
            int worst = TireShop.MostWorn(vehicle, out float wear);
            bool replaceSoon = vehicle != null && wear >= TireShop.ReplaceSoonWear;
            if (!replaceSoon)
            {
                moneyText.text = $"所持金 ¥{profile.money:N0}    タイヤ交換(N) ¥{TireShop.Price:N0}    G=ガレージ";
                moneyText.color = Color.white;
                tireWarned = false; // 新品に替えたら、次に減ったときにまたお知らせする
                return;
            }

            int remaining = Mathf.RoundToInt((1f - wear) * 100f); // 左下のタイヤ欄と同じ丸め方
            string key = playerInput == null || playerInput.UsingKeyboard ? "N" : "十字キー上";
            bool canBuy = TireShop.BlockedReason == null; // ストーリーの公式戦の途中は買えない
            moneyText.text = canBuy ? $"所持金 ¥{profile.money:N0}    タイヤ残り {remaining}% → 交換({key}) ¥{TireShop.Price:N0}"
                                    : $"所持金 ¥{profile.money:N0}    タイヤ残り {remaining}%";
            moneyText.color = Red;

            if (!tireWarned)
            {
                tireWarned = true;
                // グリップがどれだけ落ちているか（摩耗だけの分。温度や雨の分は入れない）
                float loss = 1f - TireModel.WearGripFactor(vehicle.Wheels[worst].tire, wear);
                string where = worst >= 2 ? "後ろ" : "前";
                // 買えないとき（公式戦の途中）は、交換をすすめず、走り方で気をつけることだけ言う
                string advice = canBuy ? $"とても滑りやすいので、{key} で新品に交換しよう（¥{TireShop.Price:N0}）"
                                       : "とても滑りやすいので、ブレーキは早めに、アクセルはていねいに";
                GameMessages.Post($"{where}のタイヤが残り {remaining}%（グリップ -{loss * 100f:0}%）。{advice}",
                                  new Color(1f, 0.55f, 0.45f), 8f);
            }
        }

        /// <summary>所持金・お知らせ・操作説明（キー配置に合わせる）。</summary>
        void RefreshCommon()
        {
            PlayerProfile profile = GameProfile.Current;
            RefreshTireWarning(profile);

            // お知らせ。結果を表示している間は、結果の枠の一番下に出す（重ならないように）
            bool showingResult = resultPanel.activeSelf;
            toastPanel.SetActive(GameMessages.Visible && !showingResult);
            resultToast.text = GameMessages.Visible && showingResult ? GameMessages.Text : "";
            resultToast.color = GameMessages.Color;
            if (showingResult || reviewPanel.activeSelf) LayoutResult();
            // 振り返りを出している間は、右下のお金と天気の欄を隠す（振り返りの欄を画面の下まで使うため）
            bool reviewShown = reviewPanel.activeSelf;
            moneyPanel.SetActive(!reviewShown && !hideMoneyAndWeather);
            if (reviewShown) weatherPanel.SetActive(false);
            if (GameMessages.Visible && !showingResult)
            {
                toastText.text = GameMessages.Text;
                toastText.color = GameMessages.Color;
                // 長いお知らせ（タイヤの交換どきなど）は3行になることがあるので、枠の高さを文字に合わせる。
                // 短いお知らせは、これまでどおりの高さ（2行ぶん）
                float textHeight = Mathf.Max(ToastTextHeight, toastText.preferredHeight);
                toastText.rectTransform.sizeDelta = new Vector2(toastText.rectTransform.sizeDelta.x, textHeight);
                var panel = (RectTransform)toastPanel.transform;
                panel.sizeDelta = new Vector2(panel.sizeDelta.x, textHeight + 8f);
            }

            KeyboardLayout k = playerInput != null ? playerInput.Layout : KeyboardLayouts.Default;
            string help =
                $"操作（ゲームパッド / キーボード: {k.displayName}）\n" +
                $"ハンドル  左スティック / {KeyboardLayout.DescribePair(k.steerLeft, k.steerRight)}\n" +
                $"アクセル  RT / {KeyboardLayout.Describe(k.throttle)}\n" +
                $"ブレーキ  LT / {KeyboardLayout.Describe(k.brake)}\n" +
                $"サイドブレーキ  A(×) / {KeyboardLayout.Describe(k.handbrake)}\n" +
                $"クラッチ  LB(L1) / {KeyboardLayout.Describe(k.clutch)}\n" +
                "シフト  B(○)上げ X(□)下げ / E 上げ Q 下げ\n" +
                "AT・MT切替  Y(△) / M     キー配置の切替  K\n" +
                "ABS / TCS切替  十字キー左 / 右  ・  1 / 2\n" +
                "ドリフト補助の切替（キーボード）  F\n" +
                "走りの記録に印をつける  十字キー下 / B\n" +
                "タイヤを買う  十字キー上 / N     リセット  Select / R\n" +
                "ガレージへ  G     一時停止・設定  Esc / Start\n" +
                "天候  3晴れ 4曇り 5小雨 6大雨 7霧 8夜 9変化\n" +
                "コース  Enter=やり直し  Tab=モード切替\n" +
                "表示切替  T=数値  H=この説明  L=走行ライン";
            if (help != lastHelp)
            {
                helpText.text = help;
                lastHelp = help;
            }
        }

        // ---- 画面の組み立て --------------------------------------------------

        void Build()
        {
            var canvasObject = new GameObject("TelemetryCanvas");
            canvasObject.transform.SetParent(transform, false);
            canvasObject.layer = 5; // UI レイヤー
            canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            // 1280×720 を基準に、画面サイズに合わせて全体を拡大縮小する
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            BuildMainPanel(canvasObject.transform);
            BuildWeatherPanel(canvasObject.transform);
            BuildTimingPanel(canvasObject.transform);
            BuildEventPanels(canvasObject.transform);
            BuildTirePanel(canvasObject.transform);
            BuildHelpPanel(canvasObject.transform);
        }

        // 左上: 速度・ギア・回転数・入力
        void BuildMainPanel(Transform parent)
        {
            RectTransform panel = Panel(parent, "Main", new Vector2(0f, 1f), new Vector2(12f, -12f), new Vector2(320f, 312f));
            mainPanel = panel.gameObject;

            speedText = Label(panel, 14, 4, 110, 52, 42, FontStyle.Bold, TextAnchor.MiddleRight);
            Label(panel, 130, 28, 60, 24, 16).text = "km/h";
            gearText = Label(panel, 204, 4, 50, 52, 42, FontStyle.Bold, TextAnchor.MiddleCenter);
            modeText = Label(panel, 262, 28, 50, 24, 16);

            rpmText = Label(panel, 14, 62, 290, 22, 15);
            rpmBar = Bar(panel, 14, 86, 292, 12, Blue);

            Label(panel, 14, 104, 90, 20, 13).text = "ブースト";
            boostBar = Bar(panel, 100, 109, 206, 9, new Color(0.75f, 0.55f, 1f));
            Label(panel, 14, 124, 90, 20, 13).text = "アクセル";
            throttleBar = Bar(panel, 100, 129, 206, 9, Green);
            Label(panel, 14, 144, 90, 20, 13).text = "ブレーキ";
            brakeBar = Bar(panel, 100, 149, 206, 9, Red);
            Label(panel, 14, 164, 90, 20, 13).text = "ステア";
            steerBar = Bar(panel, 100, 169, 206, 9, Yellow);

            driftText = Label(panel, 14, 188, 300, 22, 15);
            gText = Label(panel, 14, 210, 300, 22, 15);
            clutchText = Label(panel, 14, 232, 300, 20, 13);
            aidsText = Label(panel, 14, 254, 300, 20, 13);
            assistText = Label(panel, 14, 276, 300, 20, 13);
        }

        // 上中央: タイム
        void BuildTimingPanel(Transform parent)
        {
            // 幅は、横幅の狭い画面で左上・右上の欄と重ならない大きさにしている
            RectTransform panel = Panel(parent, "Timing", new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(340f, 128f));
            timingPanel = panel.gameObject;
            timingTitle = Label(panel, 12, 4, 316, 22, 14);
            timingTime = Label(panel, 0, 24, 340, 46, 38, FontStyle.Bold, TextAnchor.MiddleCenter);
            timingBest = Label(panel, 0, 72, 340, 22, 13, FontStyle.Normal, TextAnchor.MiddleCenter);
            timingStatus = Label(panel, 0, 98, 340, 22, 13, FontStyle.Normal, TextAnchor.MiddleCenter);
            timingPanel.SetActive(false);
        }

        // ドリフトの得点（タイム表示の下）・結果（画面中央）・所持金（右下）・お知らせ（上の中央）
        void BuildEventPanels(Transform parent)
        {
            RectTransform drift = Panel(parent, "Drift", new Vector2(0.5f, 1f), new Vector2(0f, -146f), new Vector2(340f, 58f));
            driftPanel = drift.gameObject;
            driftTotal = Label(drift, 0, 2, 340, 30, 26, FontStyle.Bold, TextAnchor.MiddleCenter);
            driftChain = Label(drift, 0, 32, 340, 22, 13, FontStyle.Normal, TextAnchor.MiddleCenter);
            driftPanel.SetActive(false);

            // 結果（タイム表示のすぐ下から。高さは中身に合わせて LayoutResult で決める）。
            // 幅は、横幅の狭い画面（4:3）でも左上の速度の欄（右端 332）に重ならない大きさ
            RectTransform result = Panel(parent, "Result", new Vector2(0.5f, 1f), new Vector2(0f, -146f), new Vector2(ResultWidth, 220f));
            result.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.82f);
            resultRect = result;
            resultPanel = result.gameObject;
            const float inner = ResultWidth - 40f;
            resultTitle = Label(result, 0, 0, ResultWidth, 24, 16, FontStyle.Normal, TextAnchor.MiddleCenter);
            resultValue = Label(result, 10, 0, 270, 52, 26, FontStyle.Bold, TextAnchor.MiddleCenter);
            resultRankCaption = Label(result, 278, 0, 52, 52, 13, FontStyle.Normal, TextAnchor.MiddleRight);
            resultRankCaption.text = "ランク";
            resultRank = Label(result, 336, 0, 100, 52, 46, FontStyle.Bold, TextAnchor.MiddleLeft);
            resultPrize = Label(result, 0, 0, ResultWidth, 24, 16, FontStyle.Normal, TextAnchor.MiddleCenter);
            resultPrize.color = Green;
            resultInfo = WrappedLabel(result, 20, inner, 14, TextAnchor.UpperCenter);
            resultToast = WrappedLabel(result, 20, inner, 13, TextAnchor.UpperCenter);
            resultPanel.SetActive(false);

            // コーナーごとの振り返り（タイムアタック）。結果の欄のすぐ下に、横に広く置く（文が長いため）。
            // 左上の速度の欄（下端 324）より下から始まるので、幅を広くしても重ならない。
            // 出している間は、右下のお金と天気の欄を隠す（下まで使えるように。お金は結果の欄にも出ている）
            RectTransform review = Panel(parent, "Review", new Vector2(0.5f, 1f), new Vector2(0f, -400f), new Vector2(ReviewWidth, 200f));
            review.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.82f);
            reviewRect = review;
            reviewPanel = review.gameObject;
            const float reviewInner = ReviewWidth - 40f;
            reviewTitle = Label(review, 0, 0, ReviewWidth, 20, 14, FontStyle.Bold, TextAnchor.MiddleCenter);
            reviewTitle.color = Amber;
            reviewFacts = WrappedLabel(review, 20, reviewInner, 13, TextAnchor.UpperLeft);
            adviceTitle = Label(review, 20, 0, reviewInner, 20, 14, FontStyle.Bold, TextAnchor.MiddleLeft);
            adviceBody = WrappedLabel(review, 20, reviewInner, 13, TextAnchor.UpperLeft);
            tipsBody = WrappedLabel(review, 20, reviewInner, 13, TextAnchor.UpperLeft);
            tipsBody.color = new Color(0.85f, 0.92f, 1f);
            reviewPanel.SetActive(false);

            RectTransform money = Panel(parent, "Money", new Vector2(1f, 0f), new Vector2(-12f, 92f), new Vector2(370f, 28f));
            moneyPanel = money.gameObject;
            moneyText = Label(money, 12, 4, 350, 20, 13);

            RectTransform toast = Panel(parent, "Toast", new Vector2(0.5f, 1f), new Vector2(0f, -210f), new Vector2(380f, 48f));
            toastPanel = toast.gameObject;
            toastText = Label(toast, 10, 4, 360, ToastTextHeight, 14, FontStyle.Normal, TextAnchor.MiddleCenter);
            toastText.horizontalOverflow = HorizontalWrapMode.Wrap; // 長いお知らせは折り返す
            toastPanel.SetActive(false);
        }

        /// <summary>
        /// ゼロヨンの並べ方（compactLayout）と、ふだんの並べ方を切り替える。ふだんの並べ方は、作ったときと同じ位置・色に戻す。
        /// </summary>
        void ApplyLayout()
        {
            appliedCompact = compactLayout;
            mainPanel.SetActive(!compactLayout);
            if (compactLayout) tirePanel.SetActive(false);
            Move(weatherPanel, compactLayout ? new Vector2(0f, 1f) : new Vector2(1f, 0f), compactLayout ? new Vector2(12f, -12f) : new Vector2(-12f, 12f));
            Move(moneyPanel, compactLayout ? new Vector2(0f, 1f) : new Vector2(1f, 0f), compactLayout ? new Vector2(12f, -92f) : new Vector2(-12f, 92f));
            // 左上では、上の中央の勝負の欄（幅 360）と重ならないよう、天気の欄を少し細くする
            // （Mac の 16:10 の画面では、画面の幅が基準の 1280 より狭い 1190 前後になり、中央の欄の左端が 415 前後に来る）
            float weatherWidth = compactLayout ? CompactWeatherWidth : WeatherWidth;
            ((RectTransform)weatherPanel.transform).sizeDelta = new Vector2(weatherWidth, 74f);
            foreach (Text t in new[] { weatherText, roadText, hydroText })
                t.rectTransform.sizeDelta = new Vector2(weatherWidth - 20f, t.rectTransform.sizeDelta.y);

            void Move(GameObject panel, Vector2 corner, Vector2 offset)
            {
                var rt = (RectTransform)panel.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = corner;
                rt.anchoredPosition = offset;
                panel.GetComponent<Image>().color = compactLayout ? HudStyle.Panel(false, 0.82f) : new Color(0f, 0f, 0f, 0.6f);
            }
        }

        /// <summary>天気の欄の幅（ふだん・ゼロヨンの並べ方）。</summary>
        const float WeatherWidth = 440f, CompactWeatherWidth = 392f;

        // 右下: 天候（上の中央だと、横幅の狭い画面で左上・右上の欄と重なるため右下に置く）
        void BuildWeatherPanel(Transform parent)
        {
            RectTransform panel = Panel(parent, "Weather", new Vector2(1f, 0f), new Vector2(-12f, 12f), new Vector2(WeatherWidth, 74f));
            weatherPanel = panel.gameObject;
            weatherText = Label(panel, 14, 4, 420, 22, 15);
            roadText = Label(panel, 14, 26, 420, 20, 13);
            hydroText = Label(panel, 14, 48, 420, 20, 13);
            hydroText.color = Red;
            weatherPanel.SetActive(false);
        }

        // 左下: タイヤ4本
        void BuildTirePanel(Transform parent)
        {
            RectTransform panel = Panel(parent, "Tires", new Vector2(0f, 0f), new Vector2(12f, 12f), new Vector2(400f, 310f));
            tirePanel = panel.gameObject;
            Label(panel, 14, 6, 380, 20, 13).text = "タイヤ（緑=余裕 / 黄=限界付近 / 赤=滑っている）";

            for (int i = 0; i < 4; i++)
            {
                float x = 14 + (i % 2) * 194;
                float y = 34 + (i / 2) * 138;
                wheelStrip[i] = Box(panel, x, y, 6, 126, Green);
                wheelLoad[i] = Label(panel, x + 14, y - 2, 172, 20, 13);
                wheelAngle[i] = Label(panel, x + 14, y + 19, 172, 20, 13);
                wheelRatio[i] = Label(panel, x + 14, y + 40, 172, 20, 13);
                Label(panel, x + 14, y + 61, 60, 20, 13).text = "使用率";
                wheelBar[i] = Bar(panel, x + 66, y + 67, 108, 8, Green);
                wheelTemp[i] = Label(panel, x + 14, y + 82, 172, 20, 13);
                wheelWear[i] = Label(panel, x + 14, y + 103, 80, 20, 13);
                wearBar[i] = Bar(panel, x + 88, y + 109, 86, 8, Green);
            }
        }

        // 右上: 操作説明（中身はキー配置に合わせて RefreshCommon で書く）
        void BuildHelpPanel(Transform parent)
        {
            RectTransform panel = Panel(parent, "Help", new Vector2(1f, 1f), new Vector2(-12f, -12f), new Vector2(350f, 318f));
            helpPanel = panel.gameObject;
            helpText = Label(panel, 14, 8, 326, 304, 12);
            helpText.alignment = TextAnchor.UpperLeft;
            helpText.lineSpacing = 1.12f;
        }

        // ---- 部品を作る小道具 -------------------------------------------------
        // 座標は「パネルの左上を原点に、右へx・下へy」で指定する。

        /// <summary>結果の欄の幅（画面の中央に置くと、横幅の狭い画面でも左上の速度の欄の右端 332 に重ならない）。</summary>
        const float ResultWidth = 440f;

        /// <summary>振り返りの欄の幅（左上の速度の欄より下に置くので、広くしてよい。横幅の狭い画面（4:3）でも収まる大きさ）。</summary>
        const float ReviewWidth = 1000f;

        /// <summary>結果の欄なしで振り返りの欄だけを出すときの上端（左上の速度の欄の下端 324 の、少し下）。</summary>
        const float ReviewOnlyTop = 332f;

        /// <summary>折り返す文の欄（高さは LayoutResult で中身に合わせる）。</summary>
        Text WrappedLabel(RectTransform parent, float x, float width, int size, TextAnchor anchor)
        {
            Text t = Label(parent, x, 0, width, 20, size, FontStyle.Normal, anchor);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            // 日本語の長い文は、行の間を少し広げると読みやすい。Noto Sans JP は字そのものの行の間が広いので、
            // 前の字（ヒラギノ）の 1.2 より狭くして、だいたい同じ見た目にする（2026-12-16。GameFonts）
            t.lineSpacing = 1.05f;
            return t;
        }

        /// <summary>半透明の黒い下地。corner は画面のどの角に寄せるか（(0,1)=左上, (1,1)=右上, (0,0)=左下）。</summary>
        RectTransform Panel(Transform parent, string name, Vector2 corner, Vector2 offset, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = corner;
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
            var image = go.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0.6f);
            image.raycastTarget = false;
            return rt;
        }

        /// <summary>単色の四角。</summary>
        Image Box(RectTransform parent, float x, float y, float width, float height, Color color)
        {
            var go = new GameObject("Rect", typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(width, height);
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>棒グラフ。薄い下地の上に、伸び縮みする色付きの棒を重ねる。戻り値は色付きの棒。</summary>
        Image Bar(RectTransform parent, float x, float y, float width, float height, Color color)
        {
            Image background = Box(parent, x, y, width, height, new Color(1f, 1f, 1f, 0.18f));
            Image fill = Box((RectTransform)background.transform, 0f, 0f, 0f, height, color);
            return fill;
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
            // 枠に収まらない文字を切り捨てず、そのままはみ出して表示する（数字が欠けるのを防ぐ）
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        // 左から伸びる棒（value は 0〜1）
        static void SetBar(Image fill, float value)
        {
            var rt = (RectTransform)fill.transform;
            float full = ((RectTransform)rt.parent).sizeDelta.x;
            rt.anchoredPosition = new Vector2(0f, 0f);
            rt.sizeDelta = new Vector2(full * Mathf.Clamp01(value), rt.sizeDelta.y);
        }

        // 中央から左右に伸びる棒（value は -1〜1）
        static void SetCenterBar(Image fill, float value)
        {
            var rt = (RectTransform)fill.transform;
            float half = ((RectTransform)rt.parent).sizeDelta.x * 0.5f;
            float width = half * Mathf.Clamp(value, -1f, 1f);
            rt.anchoredPosition = new Vector2(width >= 0f ? half : half + width, 0f);
            rt.sizeDelta = new Vector2(Mathf.Abs(width), rt.sizeDelta.y);
        }
    }
}
