using System.Collections.Generic;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Race
{
    /// <summary>1 回のシフトアップ（振り返り用）。</summary>
    public class DragShift
    {
        /// <summary>上げる前のギア。</summary>
        public int fromGear;
        /// <summary>上げたあとのギア（0 なら「上げないまま走りが終わった」）。</summary>
        public int toGear;
        /// <summary>上げ始めた瞬間の、車速から求めた回転 [rpm]（シフトのランプと同じ回転）。</summary>
        public float roadRpm;
        /// <summary>そのギアから上げるのに、いちばん速くなる回転 [rpm]（ランプが緑になる回転）。</summary>
        public float bestRpm;
        /// <summary>ランプが緑になってから、上げ始めるまで [秒]（この間は回転の上限に当たって、ほとんど加速しない）。</summary>
        public float lateSeconds;
        /// <summary>上げ始めた瞬間に、駆動輪が空転していたか（空転で回転計だけ上がって、早く上げてしまう失敗がある）。</summary>
        public bool spinning;
        /// <summary>AT が上げたか（AT のシフトは、プレイヤーの腕ではないので評価しない）。</summary>
        public bool automatic;

        /// <summary>早すぎた: いちばん速い回転より EarlyShiftMargin 以上低い回転で上げた。</summary>
        public bool Early => !automatic && toGear > fromGear && roadRpm < bestRpm - DragReview.EarlyShiftMargin;

        /// <summary>遅れた: ランプが緑になってから LateShiftSeconds より長くかかった（上げないまま終わったときも）。</summary>
        public bool Late => !automatic && lateSeconds > DragReview.LateShiftSeconds;
    }

    /// <summary>
    /// 振り返りの記録に使う、1 ステップぶんの車の状態（DragRace が毎ステップ作って渡す）。
    /// Unity の部品に頼らない形にして、自動テストで作り物の状態を流し込めるようにしている。
    /// </summary>
    public struct DragSample
    {
        /// <summary>合図からの時間 [秒]（合図の前は負）。</summary>
        public float sinceGo;
        /// <summary>動き出してから、ゴール（または反則）までの間か。</summary>
        public bool moving;
        /// <summary>スタートから進んだ距離 [m]。</summary>
        public float distance;
        public int gear, gearCount;
        /// <summary>変速の途中か（クラッチが切れて、まだ次のギアが入っていない）。</summary>
        public bool shifting;
        /// <summary>AT か。</summary>
        public bool autoShift;
        /// <summary>車速から求めた、いまのギアでの回転 [rpm]。</summary>
        public float roadRpm;
        /// <summary>エンジンの回転 [rpm]（空転していると roadRpm より高い）。</summary>
        public float engineRpm;
        /// <summary>いまのギアから上げるのに、いちばん速くなる回転 [rpm]。</summary>
        public float bestUpshiftRpm;
        /// <summary>駆動輪の滑り率のいちばん大きい値。</summary>
        public float drivenSlip;
        public float speedKmh;
        /// <summary>アクセルの踏み具合（0〜1、プレイヤーの入力）。</summary>
        public float throttle;
        /// <summary>ローンチコントロールが効いているか。</summary>
        public bool launchControl;
        /// <summary>クラッチが切れているか（サイドブレーキ・クラッチのペダル・止まっていて回転が低い）。</summary>
        public bool clutchCut;
        /// <summary>TCS（空転を抑える装置）を入れているか。</summary>
        public bool tcs;
    }

    /// <summary>
    /// ゼロヨンの「走り終わったあとの振り返り」。プレイヤーの 1 本ぶんの走りを記録して、
    /// 数字（反応・60ft・発進の回転・空転・シフト）と、「直すと速くなるところ」を文にする。
    ///
    /// 方針（2026-12-05）:
    ///  ・「直すところ」には、測って確かめたことだけを出す（シフトが早すぎ・遅れ、反応、反則、アクセルを戻した、AT、TCS）。
    ///  ・空転と発進の回転は、事実（数字）と「前の 1 本との差」を出す。
    ///    2026-12-07 から、大きく空転する（駆動輪のスリップ率が spinLossStart を超える）とタイヤの力が落ちる（TireModel.SpinLossFactor）。
    ///    大きな空転が長かったときだけ「発進の回転を下げる」「（力の強い車は）TCS を入れる」を、その車の目安（LaunchAdvisor）と一緒に出す。
    ///    小さな空転は遅くならないので、出さない（drag-race.md 5 節）。
    ///  ・のちのチュートリアルの材料にする。
    /// </summary>
    public class DragReview
    {
        /// <summary>これより低い回転で上げたら「早すぎ」[rpm]（650rpm 早いと 0.04〜0.22 秒遅い。2026-12-03 に測った）。</summary>
        public const float EarlyShiftMargin = 500f;
        /// <summary>ランプが緑になってから、これより長くかかったら「遅れ」[秒]（人が光を見て押すまでが 0.2〜0.3 秒）。</summary>
        public const float LateShiftSeconds = 0.35f;
        /// <summary>空転とみなす駆動輪の滑り率と、車の速さ [km/h]（画面の「空転中」と同じ）。</summary>
        public const float SpinSlip = 0.3f, SpinMinSpeedKmh = 3f;
        /// <summary>力が落ちる大きな空転が、これより長ければ直すところに出す [秒]。</summary>
        public const float BigSpinAdviceSeconds = 0.3f;
        /// <summary>発進の回転が、目安よりこれ以上高ければ「下げる」と言う [rpm]。</summary>
        public const float LaunchRpmSlack = 300f;
        /// <summary>アクセルがこれより浅いと「戻していた」とみなす。</summary>
        public const float LiftThrottle = 0.9f;
        /// <summary>60ft のあとで、アクセルを戻していた時間がこれより長ければ、直すところに出す [秒]。</summary>
        public const float LiftAdviceSeconds = 0.3f;
        /// <summary>反応（合図から 0.3m 動くまで）がこれより遅ければ、直すところに出す [秒]（走り屋の AI は 0.45〜0.55 秒）。</summary>
        public const float SlowReaction = 0.7f;

        /// <summary>空転しているか（画面の「空転中」と同じ判断）。</summary>
        public static bool IsSpinning(float drivenSlip, float speedKmh) => drivenSlip > SpinSlip && speedKmh > SpinMinSpeedKmh;

        // ---- 走る前に決まること ----
        public string carId;
        public DragSignalKind signal;
        /// <summary>何本目か（1 から）。</summary>
        public int heatNumber;
        /// <summary>ガレージで決めた発進の回転 [rpm]（0 なら使わない）。</summary>
        public float launchSetting;
        /// <summary>タイヤの力が落ち始める駆動輪のスリップ率（TireParams.spinLossStartRatio。1.5 = タイヤが路面の 2.5 倍の速さで回る）。</summary>
        public float spinLossStart = 1.5f;
        /// <summary>その車の発進の目安（LaunchAdvisor.Plan）。hasPlan が false なら使わない。</summary>
        public LaunchPlan plan;
        public bool hasPlan;

        // ---- 走りながら記録すること ----
        /// <summary>合図の瞬間まで来たか（相手のフライングで、合図の前に決まることがある）。</summary>
        public bool reachedGo;
        /// <summary>合図の瞬間に MT だったか。</summary>
        public bool manual;
        /// <summary>合図の瞬間のギア・TCS。</summary>
        public int gearAtGo;
        public bool tcsAtGo;
        /// <summary>
        /// 発進の回転 [rpm]: 動き出す前に、クラッチを切っていた最後の瞬間（つなぐ直前）のエンジンの回転。
        /// 合図の少し前に離しても（車が 0.3m 動くまで約 0.3 秒かかるので、反則にならない）、離す直前の回転になる。
        /// クラッチを切らずに待っていたら、合図の瞬間の回転。
        /// </summary>
        public float launchRpm;
        /// <summary>つなぐ直前に、ローンチコントロールが効いていたか。</summary>
        public bool launchControlUsed;
        /// <summary>動き出してから、駆動輪が空転していた時間 [秒]（そのうち 60ft まで）。</summary>
        public float spinSeconds, spinSecondsTo60;
        /// <summary>動き出してから、タイヤの力が落ちるほど大きく空転していた時間 [秒]（スリップ率が spinLossStart を超えていた時間）。</summary>
        public float bigSpinSeconds;
        /// <summary>60ft のあとで、アクセルを戻していた時間 [秒]（変速の途中は数えない）。</summary>
        public float liftSeconds;
        /// <summary>走っている途中のシフトダウンの回数。</summary>
        public int downshifts;
        public readonly List<DragShift> shifts = new List<DragShift>();

        // ---- 走り終わったら入ること ----
        /// <summary>走りの数字（反応・60ft・ET・ゴールの速さ・反則）。</summary>
        public DragRun run;
        /// <summary>同じ車の、前の 1 本（反則なしでゴールしたもの。このゲームを起動してから。無ければ null）。</summary>
        public DragReview previous;
        public bool Finished => run != null;

        // 記録の途中で使う
        bool wasShifting;
        bool startedMoving, launchCaptured;
        DragShift pending;
        bool greenSeen;        // このギアで、ランプが緑になったことがあるか
        float pastShiftPoint;  // ランプが緑になってからの時間 [秒]（変速の途中は数えない）
        int lastGear, lastGearCount;
        float lastRoadRpm, lastBest;
        bool lastAuto;

        /// <summary>1 ステップぶん記録する。</summary>
        public void Sample(in DragSample s, float dt)
        {
            if (Finished) return;
            if (!reachedGo && s.sinceGo >= 0f)
            {
                reachedGo = true;
                manual = !s.autoShift;
                gearAtGo = s.gear;
                tcsAtGo = s.tcs;
                if (!launchCaptured)
                {
                    launchRpm = s.engineRpm;
                    launchControlUsed = s.launchControl;
                }
            }
            if (s.moving) startedMoving = true;
            // 発進の回転: 動き出す前は、クラッチを切っている間の回転を覚え直す（最後に覚えたものが、つなぐ直前の回転）
            if (!startedMoving && s.clutchCut)
            {
                launchRpm = s.engineRpm;
                launchControlUsed = s.launchControl;
                launchCaptured = true;
            }
            if (!s.moving)
            {
                // 動き出す前のシフト（止まっている間の操作）は、数えない
                wasShifting = s.shifting;
                pending = null;
                return;
            }

            if (s.drivenSlip > spinLossStart) bigSpinSeconds += dt;
            if (IsSpinning(s.drivenSlip, s.speedKmh))
            {
                spinSeconds += dt;
                if (s.distance < DragRules.SixtyFeet) spinSecondsTo60 += dt;
            }
            if (s.distance >= DragRules.SixtyFeet && !s.shifting && s.throttle < LiftThrottle) liftSeconds += dt;

            // ギアが変わったら、ランプが緑になってからの時間を数え直す
            if (s.gear != lastGear)
            {
                greenSeen = false;
                pastShiftPoint = 0f;
            }

            // シフト: 上げ始めた瞬間（変速の途中になった瞬間）の回転で評価する。
            // ギアが実際に変わるのは変速が終わったとき（Powertrain の shiftTime のあと）なので、そこで上げたのか下げたのかを決める
            if (s.shifting && !wasShifting)
            {
                pending = new DragShift
                {
                    fromGear = s.gear,
                    roadRpm = s.roadRpm,
                    bestRpm = s.bestUpshiftRpm,
                    lateSeconds = pastShiftPoint,
                    spinning = IsSpinning(s.drivenSlip, s.speedKmh),
                    automatic = s.autoShift
                };
            }
            else if (!s.shifting && wasShifting && pending != null)
            {
                // 変速の途中にもう一度押すと、2 つ上のギアまで上がる（1 回のシフトとして数える）
                if (s.gear > pending.fromGear)
                {
                    pending.toGear = s.gear;
                    shifts.Add(pending);
                }
                else if (s.gear < pending.fromGear) downshifts++;
                pending = null;
                pastShiftPoint = 0f;
                greenSeen = false;
            }
            // ランプが緑（車速から求めた回転が、いちばん速い回転に届いた）になってから、上げずにいる時間。
            // 回転の上限に当たると、回転が緑の回転のあたりを上下するので、「最初に緑になってから」で数える
            if (!s.shifting && s.gear >= 1 && s.gear < s.gearCount)
            {
                if (s.roadRpm >= s.bestUpshiftRpm) greenSeen = true;
                if (greenSeen) pastShiftPoint += dt;
            }
            wasShifting = s.shifting;
            lastGear = s.gear;
            lastGearCount = s.gearCount;
            lastRoadRpm = s.roadRpm;
            lastBest = s.bestUpshiftRpm;
            lastAuto = s.autoShift;
        }

        /// <summary>走りが終わったら呼ぶ（ゴール・反則・勝負が決まった）。</summary>
        public void Finish(DragRun result, DragReview previousRun)
        {
            if (Finished) return;
            run = result;
            previous = previousRun;
            // ランプが緑のまま上げずに走りが終わった（回転の上限に当たったまま）
            if (pending == null && pastShiftPoint > LateShiftSeconds && lastGear >= 1 && lastGear < lastGearCount)
                shifts.Add(new DragShift { fromGear = lastGear, toGear = 0, roadRpm = lastRoadRpm, bestRpm = lastBest, lateSeconds = pastShiftPoint, automatic = lastAuto });
        }

        /// <summary>画面に出すものがあるか（相手のフライングで合図の前に決まったときは無い。自分のフライングは「直すところ」を出す）。</summary>
        public bool HasContent => Finished && (reachedGo || run.foul == DragFoul.JumpStart);

        /// <summary>反則なしでゴールしたか（前の 1 本と比べられるか）。</summary>
        public bool CleanFinish => run != null && run.finished && run.foul == DragFoul.None;

        public int ManualUpshifts { get { int n = 0; foreach (DragShift s in shifts) if (!s.automatic && s.toGear > 0) n++; return n; } }
        public int EarlyShifts { get { int n = 0; foreach (DragShift s in shifts) if (s.Early) n++; return n; } }
        public int LateShifts { get { int n = 0; foreach (DragShift s in shifts) if (s.Late) n++; return n; } }

        /// <summary>MT で上げたときの、ランプが緑になってから上げ始めるまでの平均 [秒]（早すぎたシフトは 0 として入る）。</summary>
        public float AverageShiftDelay
        {
            get
            {
                float sum = 0f;
                int n = 0;
                foreach (DragShift s in shifts)
                {
                    if (s.automatic) continue;
                    sum += s.lateSeconds;
                    n++;
                }
                return n > 0 ? sum / n : 0f;
            }
        }

        // ---- 同じ車の、前の 1 本（このゲームを起動してから。セーブには残さない） ----

        static readonly Dictionary<string, DragReview> lastClean = new Dictionary<string, DragReview>();

        /// <summary>この車の、前の 1 本（反則なしでゴールしたもの）。無ければ null。</summary>
        public static DragReview PreviousFor(string carId)
            => carId != null && lastClean.TryGetValue(carId, out DragReview r) ? r : null;

        /// <summary>反則なしでゴールした 1 本を、次に比べるために覚える。</summary>
        public static void Remember(DragReview review)
        {
            if (review == null || review.carId == null || !review.CleanFinish) return;
            lastClean[review.carId] = review;
        }

        /// <summary>覚えている「前の 1 本」を全部忘れる（テスト用）。</summary>
        public static void ForgetAll() => lastClean.Clear();

        // ---- 画面に出す文 ----

        /// <summary>
        /// 数字の行（反応・60ft・ET、発進、シフト、前の 1 本との差）。
        /// 合図の前に決まった（相手のフライング）ときは空。
        /// </summary>
        public List<string> FactLines()
        {
            var lines = new List<string>();
            if (run == null || !reachedGo) return lines;
            if (run.foul == DragFoul.JumpStart) return lines; // フライングは「直すところ」だけ出す

            string times = run.started ? $"反応 {run.startTime:0.000}秒" : "動き出さなかった";
            if (run.sixtyFootTime > 0f) times += $"   60ft {run.sixtyFootTime:0.000}秒";
            if (run.halfTime > 0f) times += $"   200m {run.halfTime:0.000}秒";
            if (run.finished) times += $"   ET {run.Elapsed:0.000}秒（{run.trapSpeedKmh:0}km/h）";
            lines.Add(times);

            if (run.started)
            {
                // 発進の回転は、クラッチをつなぐ直前のエンジンの回転（launchRpm）
                string how = launchControlUsed ? "（ローンチ）" : launchSetting > 0f ? "（ローンチは効いていなかった）" : "（ローンチなし）";
                string launch = $"発進 {launchRpm:N0}rpm{how}";
                string spin = spinSeconds > 0.05f ? $"   空転 {spinSeconds:0.00}秒（60ft まで {spinSecondsTo60:0.00}秒）" : "   空転なし";
                if (bigSpinSeconds > 0.05f) spin += $"   大きな空転 {bigSpinSeconds:0.00}秒"; // タイヤの力が落ちるほどの空転（直すところで説明する）
                lines.Add(launch + spin);
            }

            if (run.started)
            {
                if (!manual) lines.Add($"シフト AT（{shifts.Count}回）");
                else
                {
                    int ups = ManualUpshifts;
                    string shift = $"シフト MT {ups}回   早すぎ {EarlyShifts}・遅れ {LateShifts}";
                    if (ups > 0) shift += $"   ランプが緑になってから平均 {AverageShiftDelay:0.00}秒";
                    lines.Add(shift);
                }
            }

            if (CleanFinish && previous != null && previous.CleanFinish)
            {
                DragRun p = previous.run;
                string diff = $"前の1本との差   60ft {Signed(run.sixtyFootTime - p.sixtyFootTime)}秒   ET {Signed(run.Elapsed - p.Elapsed)}秒";
                diff += $"（前は 発進 {previous.launchRpm:N0}rpm{(previous.launchControlUsed ? "・ローンチ" : "")}・{(previous.manual ? "MT" : "AT")}）";
                lines.Add(diff);
            }
            return lines;
        }

        /// <summary>
        /// 直すと速くなるところ（大事な順）。測って確かめたことだけを出す。
        /// 何も無ければ空（画面では「直すところは見つかりませんでした」と出す）。
        /// </summary>
        /// <param name="shiftUpKey">シフトアップのキーの名前（キーボードは E）</param>
        /// <param name="toggleKey">AT と MT を切り替えるキーの名前（キーボードは M）</param>
        /// <param name="releaseKey">合図で離すキーの名前（サイドブレーキ。キーボードは 左Shift など）</param>
        /// <param name="tcsKey">TCS を入れ切りするキーの名前（キーボードは 2）</param>
        public List<string> Advice(string shiftUpKey, string toggleKey, string releaseKey, string tcsKey = "2")
        {
            var advice = new List<string>();
            if (run == null) return advice;

            // 反則は、それだけを出す（ほかの数字は意味がない）。フライングは合図の前に勝負が決まるので、合図まで来ていなくても出す
            if (run.foul == DragFoul.JumpStart)
            {
                // 反応のこつ（緑を見てからでは遅い）と食い違わないように、「何秒早かったか」と合図のリズムを伝える
                string how = signal == DragSignalKind.Tree
                    ? $"信号の柱は、3つ目の黄色の 0.5 秒あとに緑。そのリズムに合わせて {releaseKey} を離す（離してから動き出すまで約 0.3 秒ある）"
                    : $"振り下ろしは待つ長さが毎回ちがうので、腕が下がり始めるのを見てから {releaseKey} を離す";
                advice.Add($"フライング: 合図より {Mathf.Max(0f, -run.startTime):0.000}秒 早く動いた。{how}");
                return advice;
            }
            if (run.foul == DragFoul.CrossedCenter)
            {
                advice.Add($"{run.distance:0}m 地点でセンターラインを越えた。空転で車が横を向いたら、ハンドルを少しだけ当てて、まっすぐに戻す");
                return advice;
            }
            if (!reachedGo) return advice; // 相手のフライングで、合図の前に決まった
            if (!run.started)
            {
                advice.Add($"動き出さなかった: 合図で {releaseKey} を離して、アクセルを踏む");
                return advice;
            }

            if (manual && gearAtGo > 1)
                advice.Add($"{gearAtGo}速で発進した。発進は 1速で（止まっている間にシフトダウンして 1速に）");

            // 大きな空転（2026-12-07）: タイヤが路面の 2.5 倍より速く回ると、タイヤの力が落ちて遅くなる。
            // 発進の仕方で 0.3〜0.6 秒変わる（シフトの早すぎは 0.04〜0.22 秒）ので、シフトや反応より先に出す（画面は 3 つまで）
            string target = hasPlan ? PlanText(plan) : null;
            if (bigSpinSeconds > BigSpinAdviceSeconds)
            {
                string head = $"大きく空転した（{bigSpinSeconds:0.0}秒）。タイヤが路面の 2.5 倍より速く回ると、力が落ちる。";
                if (hasPlan && plan.tcs && !tcsAtGo)
                    advice.Add(head + $"{tcsKey} で TCS（空転を抑える装置）を入れ、発進の回転を下げる（目安: {target}）");
                else if (!hasPlan || (plan.rpm > 0f && launchRpm > plan.rpm + LaunchRpmSlack))
                    // 目安が「回転の上限まで」の車（4WD など）や、もう目安どおりに発進した車には、回転を下げろとは言わない
                    advice.Add(head + "ガレージの「発進の回転」を下げる" + (hasPlan ? $"（この車の目安: {target}）" : ""));
            }
            else if (tcsAtGo && hasPlan && !plan.tcs)
            {
                // TCS は、空転が小さくてもアクセルを戻してしまうので、力の強くない車では遅くなる（全部の車で測った）
                // 回転の上限で待つなら TCS を入れたほうが速い車もあるので、「切る」と「回転を目安に合わせる」を一緒に言う
                advice.Add($"TCS（空転を抑える装置）が入っていた。この車は、{tcsKey} で TCS を切って、発進の回転を目安（{target}）に合わせると速い");
            }

            if (manual)
            {
                // 早すぎ: いちばん早かったものを例に出す
                DragShift early = null;
                foreach (DragShift s in shifts)
                    if (s.Early && (early == null || s.bestRpm - s.roadRpm > early.bestRpm - early.roadRpm)) early = s;
                if (early != null)
                {
                    string count = EarlyShifts > 1 ? $"（ほかにも {EarlyShifts - 1}回）" : "";
                    string why = early.spinning
                        ? "空転で回転計だけ上がっていた。ランプは車の速さで点くので、緑になるまで待つ"
                        : $"ランプが緑になってから {shiftUpKey}";
                    advice.Add($"{early.fromGear}→{early.toGear}速を早く上げすぎた（{early.roadRpm:N0}rpm。いちばん速いのは {early.bestRpm:N0}rpm）{count}。{why}");
                }

                // 遅れ: いちばん遅かったものを例に出す
                DragShift late = null;
                foreach (DragShift s in shifts)
                    if (s.Late && (late == null || s.lateSeconds > late.lateSeconds)) late = s;
                if (late != null)
                {
                    string count = LateShifts > 1 ? $"（ほかにも {LateShifts - 1}回）" : "";
                    string what = late.toGear > 0
                        ? $"{late.fromGear}→{late.toGear}速: ランプが緑になってから {late.lateSeconds:0.00}秒 かかった"
                        : $"{late.fromGear}速のまま、ランプが緑で {late.lateSeconds:0.00}秒 走った";
                    advice.Add($"{what}{count}。この間は回転の上限に当たって、ほとんど加速しない。黄・赤のランプが点いてきたら構えて、緑の瞬間に {shiftUpKey}");
                }
            }

            if (run.startTime > SlowReaction)
            {
                string tip = signal == DragSignalKind.Tree
                    ? "黄色は 0.5 秒おきで、3つ目の 0.5 秒あとに緑。緑を見てから離すと、そのぶん遅れる（早すぎるとフライング）"
                    : "振り下ろしは待つ長さが毎回ちがう。腕が下がり始めた瞬間に離す";
                advice.Add($"反応が {run.startTime:0.000}秒（速い人は 0.5 秒くらい）。{tip}");
            }

            if (liftSeconds > LiftAdviceSeconds)
                advice.Add($"60ft のあとで、アクセルを戻していた時間が {liftSeconds:0.0}秒。ゼロヨンはゴールまで全開");

            if (!manual)
                advice.Add($"AT で走った。{toggleKey} で MT にして、ランプが緑の瞬間に {shiftUpKey} で上げると、AT より少し速い（車によって 0.03〜0.17 秒）");

            return advice;
        }

        /// <summary>発進の目安を文にする（「2,700rpm」「回転の上限まで」「TCS 入・2,000rpm」）。</summary>
        public static string PlanText(LaunchPlan p)
        {
            string rpm = p.rpm > 0f ? $"{p.rpm:N0}rpm" : "回転の上限まで";
            return p.tcs ? $"TCS 入・{rpm}" : rpm;
        }

        /// <summary>差を「＋0.012」「−0.034」の形にする（速くなったら −）。</summary>
        static string Signed(float value) => value > 0f ? $"+{value:0.000}" : value < 0f ? $"−{-value:0.000}" : "±0.000";
    }
}
