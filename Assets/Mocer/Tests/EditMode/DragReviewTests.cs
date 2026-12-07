using System;
using System.Collections.Generic;
using NUnit.Framework;
using Mocer.Race;
using Mocer.Vehicle;

namespace Mocer.Tests
{
    /// <summary>
    /// ゼロヨンの振り返り（DragReview）。作り物の走り（1 ステップごとの車の状態）を流し込んで、
    /// シフトの早すぎ・遅れ、空転の時間、直すところの文、前の 1 本との比べ方を確かめる。
    /// </summary>
    public class DragReviewTests
    {
        const float Dt = 0.01f;
        const float Best = 7000f; // どのギアも、いちばん速いシフトの回転は 7000rpm（ランプが緑になる回転）

        [SetUp]
        public void SetUp() => DragReview.ForgetAll();

        [TearDown]
        public void TearDown() => DragReview.ForgetAll();

        /// <summary>作り物の走りを流し込む道具。時刻と距離を進めながら、1 ステップずつ記録させる。</summary>
        class Feeder
        {
            public readonly DragReview review = new DragReview { carId = "test", signal = DragSignalKind.Tree, heatNumber = 1 };
            public float time = -1f;     // 合図からの時間
            public float distance;
            public int gear = 1;
            public bool manual = true;

            /// <summary>seconds 秒のあいだ、make で作った状態を流す（引数は区間の中の経過時間）。</summary>
            public void Feed(float seconds, Func<float, DragSample> make)
            {
                for (float t = 0f; t < seconds - 1e-4f; t += Dt)
                {
                    DragSample s = make(t);
                    s.sinceGo = time;
                    s.gear = gear;
                    s.gearCount = 5;
                    s.autoShift = !manual;
                    s.bestUpshiftRpm = Best;
                    s.distance = distance;
                    review.Sample(s, Dt);
                    time += Dt;
                    if (s.moving) distance += Math.Max(1f, s.speedKmh / 3.6f) * Dt;
                }
            }

            /// <summary>回転 rpm で走る（空転なし・アクセル全開）。</summary>
            public void Drive(float seconds, float fromRpm, float toRpm, float throttle = 1f)
                => Feed(seconds, t => new DragSample { moving = true, roadRpm = Lerp(fromRpm, toRpm, t / seconds), engineRpm = Lerp(fromRpm, toRpm, t / seconds), speedKmh = 80f, throttle = throttle });

            /// <summary>シフトする（変速の途中を 0.2 秒流してから、ギアを変える）。</summary>
            public void Shift(int toGear, float rpm)
            {
                Feed(0.2f, t => new DragSample { moving = true, shifting = true, roadRpm = rpm, engineRpm = rpm, speedKmh = 80f, throttle = 1f });
                gear = toGear;
            }

            /// <summary>回転 rpm で待ち、合図の 0.1 秒あとまで止まっている（合図の瞬間の回転が rpm になる）。</summary>
            public void Wait(float rpm, bool launchControl)
                => Feed(1.1f, t => new DragSample { moving = false, engineRpm = rpm, launchControl = launchControl, clutchCut = true });

            public DragRun Run(float reaction, float sixty, float et)
                => new DragRun { started = true, startTime = reaction, sixtyFootTime = sixty, halfTime = et * 0.66f, finished = true, finishTime = reaction + et, trapSpeedKmh = 160f, distance = DragRules.ZeroYon };

            static float Lerp(float a, float b, float t) => a + (b - a) * Math.Min(1f, Math.Max(0f, t));
        }

        [Test]
        public void 早すぎたシフトと遅れたシフトを数え_上げないまま終わったのも遅れに入る()
        {
            var f = new Feeder();
            f.Wait(6500f, launchControl: true);
            f.Drive(1.5f, 1000f, Best - 1f);              // 1 速: 緑の手前まで
            f.Drive(0.5f, Best, Best);                     // 緑のまま 0.5 秒（遅れ）
            f.Shift(2, Best);
            f.Drive(1.0f, 4500f, 6000f);                   // 2 速: 6000rpm で上げる（1000rpm 早い = 早すぎ）
            f.Shift(3, 6000f);
            f.Drive(1.0f, 5000f, 6900f);                   // 3 速: 6900rpm で上げる（100rpm 早い = ちょうどいい）
            f.Shift(4, 6900f);
            f.Drive(1.0f, 5500f, Best - 1f);
            f.Drive(0.6f, Best, Best);                     // 4 速: 緑のまま上げずに終わる（遅れ）
            DragReview r = f.review;
            r.Finish(f.Run(0.5f, 2.2f, 14.0f), null);

            Assert.IsTrue(r.reachedGo && r.manual);
            Assert.AreEqual(6500f, r.launchRpm, 1f, "クラッチをつなぐ直前の回転");
            Assert.IsTrue(r.launchControlUsed);
            Assert.AreEqual(3, r.ManualUpshifts, "MT で 3 回上げた");
            Assert.AreEqual(1, r.EarlyShifts, "2→3 速が早すぎ");
            Assert.AreEqual(2, r.LateShifts, "1→2 速の遅れと、4 速のまま終わった遅れ");
            Assert.AreEqual(4, r.shifts.Count, "上げないまま終わったものも 1 つ入る");
            Assert.AreEqual(0, r.shifts[3].toGear);
            Assert.AreEqual(0.5f, r.shifts[0].lateSeconds, 0.02f, "緑になってから上げ始めるまで");
            Assert.AreEqual(0f, r.shifts[1].lateSeconds, 1e-4f, "緑になる前に上げたら遅れは 0");

            List<string> advice = r.Advice("E", "M", "左Shift");
            Assert.AreEqual(2, advice.Count, string.Join("\n", advice));
            StringAssert.Contains("2→3速を早く上げすぎた（6,000rpm。いちばん速いのは 7,000rpm）", advice[0], "早すぎが先");
            StringAssert.Contains("ランプが緑になってから E", advice[0]);
            StringAssert.Contains("4速のまま、ランプが緑で 0.60秒", advice[1], "いちばん遅かったものを例に出す");
            StringAssert.Contains("ほかにも 1回", advice[1]);

            string facts = string.Join("\n", r.FactLines());
            StringAssert.Contains("発進 6,500rpm（ローンチ）", facts);
            StringAssert.Contains("シフト MT 3回   早すぎ 1・遅れ 2", facts);
            StringAssert.DoesNotContain("前の1本", facts, "前の 1 本が無ければ比べない");
        }

        [Test]
        public void 空転の時間を_60ftまでとそのあとに分けて数え_アクセルを戻した時間も数える()
        {
            var f = new Feeder();
            f.Wait(5000f, launchControl: false);
            // 発進: 1 秒空転（60ft の手前）。速さ 3km/h 以下の空転は数えない（画面の「空転中」と同じ）
            f.Feed(0.2f, t => new DragSample { moving = true, drivenSlip = 2f, speedKmh = 2f, throttle = 1f, roadRpm = 500f, engineRpm = 6000f });
            f.Feed(1.0f, t => new DragSample { moving = true, drivenSlip = 1.5f, speedKmh = 30f, throttle = 1f, roadRpm = 2000f, engineRpm = 6800f });
            Assert.Less(f.distance, DragRules.SixtyFeet, "ここまでは 60ft の手前");
            f.distance = DragRules.SixtyFeet + 1f;
            // 60ft のあと: 0.5 秒空転、そのあと 0.5 秒アクセルを半分に戻す（変速の途中は数えない）
            f.Feed(0.5f, t => new DragSample { moving = true, drivenSlip = 0.5f, speedKmh = 60f, throttle = 1f, roadRpm = 5000f, engineRpm = 6800f });
            f.Feed(0.5f, t => new DragSample { moving = true, drivenSlip = 0.05f, speedKmh = 70f, throttle = 0.5f, roadRpm = 5500f, engineRpm = 5500f });
            f.Feed(0.3f, t => new DragSample { moving = true, shifting = true, speedKmh = 70f, throttle = 0f, roadRpm = 5500f, engineRpm = 5500f });
            DragReview r = f.review;
            Assert.AreEqual(1.5f, r.spinSeconds, 0.02f, "空転していた時間（3km/h より遅いときは入れない）");
            Assert.AreEqual(1.0f, r.spinSecondsTo60, 0.02f, "そのうち 60ft まで");
            Assert.AreEqual(0.5f, r.liftSeconds, 0.02f, "アクセルを戻していた時間（変速の途中は入れない）");

            r.Finish(f.Run(0.6f, 2.5f, 14.5f), null);
            string facts = string.Join("\n", r.FactLines());
            StringAssert.Contains("発進 5,000rpm（ローンチなし）", facts);
            StringAssert.Contains("空転 1.50秒（60ft まで 1.00秒）", facts);
            List<string> advice = r.Advice("E", "M", "左Shift");
            Assert.IsTrue(advice.Exists(a => a.Contains("アクセルを戻していた時間が 0.5秒")), string.Join("\n", advice));
            Assert.AreEqual(0.2f, r.bigSpinSeconds, 0.02f, "力が落ちる大きな空転（スリップ率 1.5 より大きい）は、はじめの 0.2 秒だけ");
            Assert.IsFalse(advice.Exists(a => a.Contains("空転")), "大きな空転が短ければ「直すところ」には出さない（小さな空転では、タイヤの力は落ちない）");
        }

        /// <summary>大きく空転した走り（6500rpm で待って、発進で 0.6 秒、スリップ率 3）を作る。</summary>
        static Feeder BigSpinRun(LaunchPlan plan, float waitRpm = 6500f, bool tcs = false)
        {
            var f = new Feeder();
            f.review.plan = plan;
            f.review.hasPlan = true;
            f.Feed(1.1f, t => new DragSample { moving = false, engineRpm = waitRpm, clutchCut = true, tcs = tcs });
            f.Feed(0.6f, t => new DragSample { moving = true, drivenSlip = 3f, speedKmh = 20f, throttle = 1f, roadRpm = 1500f, engineRpm = 7000f, tcs = tcs });
            f.Feed(0.5f, t => new DragSample { moving = true, drivenSlip = 0.2f, speedKmh = 50f, throttle = 1f, roadRpm = 5000f, engineRpm = 5200f, tcs = tcs });
            f.review.Finish(f.Run(0.5f, 2.3f, 14.5f), null);
            return f;
        }

        [Test]
        public void 大きく空転したら_車ごとの目安と一緒に_発進の回転を下げるかTCSを入れるとすすめる()
        {
            // 力の強くない車（目安 3000rpm）: 発進の回転を下げる
            DragReview r = BigSpinRun(new LaunchPlan { rpm = 3000f }).review;
            Assert.AreEqual(0.6f, r.bigSpinSeconds, 0.02f);
            StringAssert.Contains("大きな空転 0.60秒", string.Join("\n", r.FactLines()));
            List<string> a = r.Advice("E", "M", "左Shift", "2");
            Assert.AreEqual(1, a.Count, string.Join("\n", a));
            StringAssert.Contains("大きく空転した（0.6秒）。タイヤが路面の 2.5 倍より速く回ると、力が落ちる。", a[0]);
            StringAssert.Contains("ガレージの「発進の回転」を下げる（この車の目安: 3,000rpm）", a[0]);

            // 力の強い車（目安 TCS 入・2000rpm）で、TCS を切っていた: TCS を入れる
            a = BigSpinRun(new LaunchPlan { rpm = 2000f, tcs = true }).review.Advice("E", "M", "左Shift", "十字キーの右");
            Assert.AreEqual(1, a.Count, string.Join("\n", a));
            StringAssert.Contains("十字キーの右 で TCS（空転を抑える装置）を入れ、発進の回転を下げる（目安: TCS 入・2,000rpm）", a[0]);

            // TCS は入れていたが、回転の上限で待った: 回転を下げる
            a = BigSpinRun(new LaunchPlan { rpm = 2000f, tcs = true }, tcs: true).review.Advice("E", "M", "左Shift", "2");
            Assert.AreEqual(1, a.Count, string.Join("\n", a));
            StringAssert.Contains("「発進の回転」を下げる（この車の目安: TCS 入・2,000rpm）", a[0]);

            // 目安が「回転の上限まで」の車（4WD など）や、目安どおりの回転で発進した車には、回転を下げろとは言わない
            Assert.IsEmpty(BigSpinRun(new LaunchPlan { rpm = 0f }).review.Advice("E", "M", "左Shift"));
            Assert.IsEmpty(BigSpinRun(new LaunchPlan { rpm = 3000f }, waitRpm: 3200f).review.Advice("E", "M", "左Shift"));

            // シフトの早すぎ・遅い反応があっても、大きな空転の助言がいちばん先（画面は 3 つまでなので、いちばん損の大きいものを先に）
            var many = new Feeder();
            many.review.plan = new LaunchPlan { rpm = 3000f };
            many.review.hasPlan = true;
            many.Feed(1.9f, t => new DragSample { moving = false, engineRpm = 6500f, clutchCut = true });
            many.Feed(0.6f, t => new DragSample { moving = true, drivenSlip = 3f, speedKmh = 20f, throttle = 1f, roadRpm = 1500f, engineRpm = 7000f });
            many.Drive(0.5f, 4000f, 5000f);
            many.Shift(2, 5000f);                          // 2000rpm 早い
            many.Drive(0.5f, 3500f, 5000f);
            many.Shift(3, 5000f);                          // 2000rpm 早い
            many.Drive(0.5f, 4000f, 5000f);
            many.review.Finish(many.Run(0.9f, 2.6f, 15.2f), null);
            a = many.review.Advice("E", "M", "左Shift", "2");
            Assert.GreaterOrEqual(a.Count, 3, string.Join("\n", a));
            StringAssert.Contains("大きく空転した", a[0], "大きな空転がいちばん先");
            StringAssert.Contains("早く上げすぎた", a[1]);
            StringAssert.Contains("反応が 0.900秒", a[2]);

            Assert.AreEqual("2,700rpm", DragReview.PlanText(new LaunchPlan { rpm = 2700f }));
            Assert.AreEqual("回転の上限まで", DragReview.PlanText(new LaunchPlan { rpm = 0f }));
        }

        [Test]
        public void 空転で回転計だけ上がって早く上げたら_そのことを教える()
        {
            var f = new Feeder();
            f.Wait(6000f, launchControl: false);
            f.Feed(0.5f, t => new DragSample { moving = true, drivenSlip = 1.2f, speedKmh = 22f, throttle = 1f, roadRpm = 3000f, engineRpm = 7100f });
            f.Feed(0.2f, t => new DragSample { moving = true, shifting = true, drivenSlip = 1.2f, speedKmh = 22f, throttle = 1f, roadRpm = 3000f, engineRpm = 7100f });
            f.gear = 2;
            f.Drive(0.5f, 2000f, 3000f);
            DragReview r = f.review;
            r.Finish(f.Run(0.5f, 2.6f, 14.8f), null);
            Assert.AreEqual(1, r.EarlyShifts);
            Assert.IsTrue(r.shifts[0].spinning);
            StringAssert.Contains("空転で回転計だけ上がっていた", r.Advice("E", "M", "左Shift")[0]);
        }

        [Test]
        public void 直すところ_反則はそれだけを出し_良い走りなら何も出さず_ATならMTをすすめる()
        {
            // フライング: 合図より前に動いた
            var jump = new Feeder();
            jump.Feed(0.5f, t => new DragSample { moving = false, engineRpm = 6000f });
            jump.review.Finish(new DragRun { started = true, startTime = -0.08f, foul = DragFoul.JumpStart, foulTime = -0.08f }, null);
            // フライングは合図の前に勝負が決まる。合図の瞬間まで来ていなくても、フライングの文は出す
            Assert.IsFalse(jump.review.reachedGo);
            Assert.IsTrue(jump.review.HasContent);
            List<string> a = jump.review.Advice("E", "M", "左Shift");
            Assert.AreEqual(1, a.Count);
            StringAssert.Contains("フライング: 合図より 0.080秒 早く動いた。", a[0]);
            StringAssert.Contains("3つ目の黄色の 0.5 秒あとに緑。そのリズムに合わせて 左Shift を離す", a[0]);
            Assert.IsEmpty(jump.review.FactLines(), "フライングは数字を出さない");

            // 良い走り: 緑になってすぐ上げた
            var good = new Feeder();
            good.Wait(6000f, false);
            for (int g = 1; g < 5; g++)
            {
                good.Drive(1.0f, 4500f, Best - 1f);
                good.Drive(0.2f, Best, Best);
                good.Shift(g + 1, Best);
            }
            good.review.Finish(good.Run(0.5f, 2.0f, 13.5f), null);
            Assert.AreEqual(0, good.review.EarlyShifts);
            Assert.AreEqual(0, good.review.LateShifts, "0.2 秒は人の反応の速さなので、遅れにしない");
            Assert.IsEmpty(good.review.Advice("E", "M", "左Shift"));

            // 反応が遅い・TCS・AT
            var slow = new Feeder { manual = false };
            slow.review.plan = new LaunchPlan { rpm = 3000f }; // 力の強くない車（目安は TCS 切）
            slow.review.hasPlan = true;
            slow.Feed(1.1f, t => new DragSample { moving = false, engineRpm = 3000f, tcs = true });
            slow.Drive(1f, 3000f, 6000f);
            slow.review.Finish(slow.Run(0.85f, 2.6f, 15f), null);
            List<string> b = slow.review.Advice("E", "M", "左Shift", "2");
            Assert.AreEqual(3, b.Count, string.Join("\n", b));
            StringAssert.Contains("TCS（空転を抑える装置）が入っていた。この車は、2 で TCS を切って、発進の回転を目安（3,000rpm）に合わせると速い", b[0], "発進のことは、反応より先");
            StringAssert.Contains("反応が 0.850秒", b[1]);
            StringAssert.Contains("3つ目の 0.5 秒あとに緑", b[1], "信号の柱のこつ");
            StringAssert.Contains("M で MT にして", b[2]);

            // 相手のフライングで、合図の前に決まった: 振り返りは無い
            var early = new Feeder();
            early.Feed(0.5f, t => new DragSample { moving = false, engineRpm = 6000f });
            early.review.Finish(new DragRun(), null);
            Assert.IsFalse(early.review.reachedGo);
            Assert.IsFalse(early.review.HasContent);
            Assert.IsEmpty(early.review.FactLines());
            Assert.IsEmpty(early.review.Advice("E", "M", "左Shift"));
        }

        [Test]
        public void 合図の少し前に離しても_発進の回転は離す直前の回転になる()
        {
            // 4500rpm（ローンチ）で待ち、合図の 0.2 秒前にサイドブレーキを離す（車が動き出すまで約 0.3 秒かかるので反則ではない）
            var f = new Feeder();
            f.Feed(0.8f, t => new DragSample { moving = false, engineRpm = 4500f, launchControl = true, clutchCut = true });
            // 離したあと: クラッチがつながり、ローンチは外れ、回転は下がっていく
            f.Feed(0.3f, t => new DragSample { moving = false, engineRpm = 4500f - 2000f * t, launchControl = false, clutchCut = false });
            Assert.IsTrue(f.review.reachedGo, "ここで合図を過ぎている");
            f.Drive(1f, 2000f, 5000f);
            DragReview r = f.review;
            r.Finish(f.Run(0.12f, 2.2f, 14f), null);
            Assert.AreEqual(4500f, r.launchRpm, 1f, "離す直前の回転（合図の瞬間の、下がり始めた回転ではない）");
            Assert.IsTrue(r.launchControlUsed, "離す直前にはローンチが効いていた");
            StringAssert.Contains("発進 4,500rpm（ローンチ）", string.Join("\n", r.FactLines()));

            // クラッチを切らずに待っていたら、合図の瞬間の回転
            var noCut = new Feeder();
            noCut.Feed(1.1f, t => new DragSample { moving = false, engineRpm = 1500f });
            Assert.AreEqual(1500f, noCut.review.launchRpm, 1f);
        }

        [Test]
        public void 同じ車の前の1本は_反則なしでゴールしたものだけ覚え_差を出す()
        {
            var first = new Feeder();
            first.Wait(7000f, false);
            first.Drive(1f, 3000f, 6000f);
            first.review.Finish(first.Run(0.5f, 2.40f, 14.30f), DragReview.PreviousFor("test"));
            DragReview.Remember(first.review);
            Assert.IsNull(first.review.previous);
            Assert.AreSame(first.review, DragReview.PreviousFor("test"));
            Assert.IsNull(DragReview.PreviousFor("other"), "車ごとに覚える");

            // フライングした 1 本は覚えない
            var jump = new Feeder();
            jump.Wait(7000f, false);
            jump.review.Finish(new DragRun { started = true, startTime = -0.1f, foul = DragFoul.JumpStart }, DragReview.PreviousFor("test"));
            DragReview.Remember(jump.review);
            Assert.AreSame(first.review, DragReview.PreviousFor("test"), "反則した 1 本は比べる相手にしない");

            var second = new Feeder();
            second.Wait(2500f, true);
            second.Drive(1f, 3000f, 6000f);
            second.review.Finish(second.Run(0.5f, 2.28f, 14.35f), DragReview.PreviousFor("test"));
            Assert.AreSame(first.review, second.review.previous);
            string facts = string.Join("\n", second.review.FactLines());
            StringAssert.Contains("前の1本との差   60ft −0.120秒   ET +0.050秒（前は 発進 7,000rpm・MT）", facts);
        }
    }
}
