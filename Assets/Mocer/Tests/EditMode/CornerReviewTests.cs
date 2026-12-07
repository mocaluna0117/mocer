using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using Mocer.Race;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>
    /// タイムアタックの、コーナーごとの振り返り（CornerReview）を確かめる:
    /// コースのコーナーの見つけ方・「ギアが高い」「深い角度のまま立ち上がった」「はみ出した」の見分け方・前の走りとの比べ方。
    /// </summary>
    public class CornerReviewTests
    {
        [SetUp]
        public void SetUp() => CornerReview.ForgetAll();

        [TearDown]
        public void TearDown() => CornerReview.ForgetAll();

        // ---- コーナーの見つけ方 ----

        [Test]
        public void サーキットと峠のコーナーの区切りは_スタートからゴールまですき間なくつながる()
        {
            var report = new StringBuilder();
            foreach (TrackDefinition def in new[] { TrackLibrary.CreateCircuit(), TrackLibrary.CreateTouge() })
            {
                var path = new TrackPath(def.controlPoints, def.closed, def.sampleSpacing);
                float runLength = def.RunLength(path);
                var line = new RacingLine(path, def.HalfWidth, 1.7f);
                List<CornerInfo> corners = CornerReview.FindCorners(line, def.startDistance, runLength, def.sectors);

                report.AppendLine($"{def.displayName}（{runLength:0}m）: {corners.Count}か所");
                foreach (CornerInfo c in corners)
                    report.AppendLine($"  {c.Name}  {c.from:0}〜{c.to:0}m  いちばん遅い所 {c.apex:0}m  目安 {c.apexSpeedKmh:0}km/h  半径 {c.apexRadius:0}m");

                Assert.That(corners.Count, Is.InRange(5, 40), $"{def.displayName}: コーナーの数");
                Assert.AreEqual(0f, corners[0].from, 1e-3f, "最初の区切りはスタートラインから");
                Assert.AreEqual(runLength, corners[corners.Count - 1].to, 1e-3f, "最後の区切りはゴール（1周）まで");
                for (int i = 0; i < corners.Count; i++)
                {
                    CornerInfo c = corners[i];
                    Assert.AreEqual(i + 1, c.number);
                    Assert.Less(c.from, c.to, "区切りに長さがある");
                    Assert.That(c.apex, Is.InRange(c.from, c.to), "いちばん遅い所は区切りの中");
                    Assert.That(c.sector, Is.InRange(1, def.sectors));
                    if (i > 0) Assert.AreEqual(corners[i - 1].to, c.from, 1e-3f, "区切りはすき間なくつながる");
                }
            }
            Debug.Log("[SCENARIO] コーナーの区切り\n" + report);
            // 走りの記録と見比べるため、ファイルにも残す（プロジェクトの Logs/）
            string dir = Path.Combine(Application.dataPath, "..", "Logs");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "corners.txt"), report.ToString());
        }

        // ---- 作り物の走りで、見分け方を確かめる ----

        /// <summary>200m ずつの 3 つのコーナー（1 周 600m）。</summary>
        static List<CornerInfo> ThreeCorners() => new List<CornerInfo>
        {
            new CornerInfo { number = 1, from = 0f, to = 200f, apex = 100f, shape = CornerShape.Right, sector = 1 },
            new CornerInfo { number = 2, from = 200f, to = 400f, apex = 300f, shape = CornerShape.LeftHairpin, sector = 2 },
            new CornerInfo { number = 3, from = 400f, to = 600f, apex = 500f, shape = CornerShape.SBend, sector = 3 },
        };

        static CornerReview NewReview(string car = "kazakiri") =>
            new CornerReview(ThreeCorners(), 600f, 6f, 2.5f, true) { carId = car, eventId = "circuit_ta" };

        /// <summary>グリップ走行のような、問題のない状態（3速・6000rpm・角度 3°・道の中）。</summary>
        static CornerSample Clean(float position, float speed = 100f) => new CornerSample
        {
            position = position, lateral = 1f, speedKmh = speed, gear = 3, autoShift = true, throttle = 1f,
            slipAngleDeg = 3f, rpm = 6000f, powerRatio = 0.92f, lowerRpm = 8100f, lowerPowerRatio = 0.6f, lowerRpmLimit = 6900f,
        };

        /// <summary>1 周を 1m ずつ、0.03 秒ずつ流し込む（区切りごとの時間は 200m × 0.03 = 6 秒）。make で区間ごとに状態を変える。</summary>
        static void DriveLap(CornerReview review, int lap, float lapTime, bool valid, System.Func<float, CornerSample> make)
        {
            review.BeginLap(lap);
            for (float x = 0f; x < 600f; x += 1f) review.Sample(make(x), 0.03f);
            review.EndLap(lapTime, valid);
        }

        [Test]
        public void 問題のない周では_直すところが出ない()
        {
            CornerReview review = NewReview();
            DriveLap(review, 1, 18f, true, x => Clean(x));
            review.Finish();
            Assert.IsTrue(review.HasContent);
            Assert.AreEqual(0, review.Advice().Count, string.Join("\n", review.Advice()));
            Assert.AreEqual(0, review.Tips("Q").Count, "直すところが無ければ、こつも出さない");
            Assert.AreEqual(1, review.FactLines().Count, "前の走りが無いときは、どの周を見たかだけ");
        }

        [Test]
        public void 踏んでいるのに力の出ない回転だと_ギアが高かったと出る_ATならそのわけも()
        {
            CornerReview review = NewReview();
            DriveLap(review, 1, 18f, true, x =>
            {
                CornerSample s = Clean(x);
                if (x >= 220f && x < 300f)
                {
                    // 第2コーナー: 4速・3000rpm（力が 4 割）、3速なら 4050rpm（力が 6 割）
                    s.gear = 4; s.rpm = 3000f; s.powerRatio = 0.4f; s.lowerRpm = 4050f; s.lowerPowerRatio = 0.6f;
                }
                return s;
            });
            review.Finish();
            List<string> advice = review.Advice();
            Assert.AreEqual(1, advice.Count, string.Join("\n", advice));
            StringAssert.Contains("第2コーナー（左のヘアピン・区間2）", advice[0]);
            StringAssert.Contains("4速", advice[0]);
            StringAssert.Contains("3速", advice[0]);
            List<string> tips = review.Tips("Q");
            Assert.AreEqual(1, tips.Count, string.Join("\n", tips));
            StringAssert.Contains("Q", tips[0], "どのキーで落とすかを伝える");
            StringAssert.Contains("AT", tips[0], "AT は滑っている間ギアを変えないことを伝える");
            Assert.AreEqual(80f * 0.03f, review.Chosen.stats[1].highGearTime, 1e-3f);
            Assert.AreEqual(1.5f, review.Chosen.stats[1].AverageGain(4), 1e-3f, "力が約 1.5 倍");
        }

        [Test]
        public void 下げると回りすぎるときや_アクセルを戻しているときは_ギアが高いとしない()
        {
            CornerSample s = Clean(100f);
            s.gear = 4; s.rpm = 3000f; s.powerRatio = 0.4f; s.lowerRpm = 4050f; s.lowerPowerRatio = 0.6f;
            Assert.IsTrue(CornerReview.IsHighGear(s));
            CornerSample overRev = s;
            overRev.lowerRpm = 7000f; // 上限 6900 を超える
            Assert.IsFalse(CornerReview.IsHighGear(overRev), "下げると回りすぎる");
            CornerSample lift = s;
            lift.throttle = 0.3f;
            Assert.IsFalse(CornerReview.IsHighGear(lift), "踏んでいない（ブレーキ中など）");
            CornerSample shifting = s;
            shifting.shifting = true;
            Assert.IsFalse(CornerReview.IsHighGear(shifting), "変速の途中");
            CornerSample first = s;
            first.gear = 1;
            Assert.IsFalse(CornerReview.IsHighGear(first), "1速より下は無い");
        }

        [Test]
        public void いちばん遅い所のあとも深い角度のまま踏むと_深い角度と出るが_遅くなる前の角度は数えない()
        {
            CornerReview review = NewReview();
            DriveLap(review, 1, 18f, true, x =>
            {
                CornerSample s = Clean(x);
                if (x >= 400f)
                {
                    // 第3コーナー: 500m がいちばん遅い。手前（ドリフトで向きを変える所）も、あとも 35°
                    s.speedKmh = 70f + Mathf.Abs(x - 500f) * 0.2f;
                    if (x >= 440f && x < 540f) s.slipAngleDeg = 35f;
                }
                return s;
            });
            review.Finish();
            CornerStats st = review.Chosen.stats[2];
            Assert.AreEqual(40f * 0.03f, st.deepTime, 0.031f, "いちばん遅い所（500m）のあとの 40m ぶんだけ");
            Assert.AreEqual(35f, st.deepMaxAngle, 1e-3f);
            List<string> advice = review.Advice();
            Assert.AreEqual(1, advice.Count, string.Join("\n", advice));
            StringAssert.Contains("第3コーナー（S字・区間3）", advice[0]);
            StringAssert.Contains("35°", advice[0]);
        }

        [Test]
        public void 道の端から1mより外へ出ると_はみ出したと出て_コースアウトまでの残りも伝える()
        {
            CornerReview review = NewReview();
            DriveLap(review, 1, 18f, true, x =>
            {
                CornerSample s = Clean(x);
                if (x >= 120f && x < 140f) s.lateral = -7.8f; // 道の端（6m）から 1.8m 外
                if (x >= 330f && x < 340f) s.lateral = 6.8f;  // 0.8m 外（縁石の上）は数えない
                return s;
            });
            review.Finish();
            List<string> advice = review.Advice();
            Assert.AreEqual(1, advice.Count, string.Join("\n", advice));
            StringAssert.Contains("第1コーナー", advice[0]);
            StringAssert.Contains("1.8m", advice[0]);
            StringAssert.Contains("あと 0.7m でコースアウト", advice[0]);
            Assert.AreEqual(0f, review.Chosen.stats[1].offTime, "縁石の上は数えない");
        }

        [Test]
        public void 振り返るのはいちばん速い有効な周で_有効な周が無ければ最後の周()
        {
            CornerReview review = NewReview();
            DriveLap(review, 1, 17f, false, x => Clean(x)); // 速いが無効
            DriveLap(review, 2, 19f, true, x => Clean(x));
            DriveLap(review, 3, 18f, true, x => Clean(x));
            review.Finish();
            Assert.AreEqual(3, review.Chosen.lapNumber);
            StringAssert.Contains("3周目（0:18.000）", review.FactLines()[0]);

            CornerReview allInvalid = NewReview("other");
            DriveLap(allInvalid, 1, 17f, false, x => Clean(x));
            DriveLap(allInvalid, 2, 16f, false, x => Clean(x));
            allInvalid.Finish();
            Assert.AreEqual(2, allInvalid.Chosen.lapNumber);
            StringAssert.Contains("無効の周", allInvalid.FactLines()[0]);
            Assert.IsNull(CornerReview.PreviousFor("other", "circuit_ta"), "無効の周は、次に比べるために覚えない");
        }

        [Test]
        public void 同じ車の前の走りと_コーナーごとのタイムを比べ_遅くなったコーナーを先に出す()
        {
            // 1 本目: グリップ（どのコーナーも問題なし）
            CornerReview first = NewReview();
            DriveLap(first, 1, 18f, true, x => Clean(x));
            first.Finish();
            Assert.IsFalse(first.CanCompare, "1 本目は比べるものが無い");

            // 2 本目: ドリフト。第1コーナーはギアが高い（でも前と同じ時間）、第3コーナーは深い角度で 1.2 秒遅い
            CornerReview second = NewReview();
            second.BeginLap(1);
            for (float x = 0f; x < 600f; x += 1f)
            {
                CornerSample s = Clean(x);
                float dt = 0.03f;
                if (x < 200f && x >= 50f) { s.gear = 4; s.rpm = 3000f; s.powerRatio = 0.4f; s.lowerRpm = 4050f; s.lowerPowerRatio = 0.6f; }
                if (x >= 400f)
                {
                    dt = 0.036f; // 200m × 0.006 = 1.2 秒遅い
                    s.speedKmh = 70f + Mathf.Abs(x - 500f) * 0.2f;
                    if (x >= 500f && x < 560f) s.slipAngleDeg = 38f;
                }
                second.Sample(s, dt);
            }
            second.EndLap(19.2f, true);
            second.Finish();

            Assert.IsTrue(second.CanCompare);
            Assert.AreEqual(1.2f, second.DiffFromPrevious(2).Value, 1e-3f);
            Assert.AreEqual(0f, second.DiffFromPrevious(0).Value, 1e-3f);
            List<string> facts = second.FactLines();
            Assert.AreEqual(2, facts.Count);
            StringAssert.Contains("前の走り（0:18.000）", facts[1]);
            StringAssert.Contains("第3コーナー +1.20秒", facts[1]);
            List<string> advice = second.Advice();
            Assert.AreEqual(2, advice.Count, string.Join("\n", advice));
            StringAssert.StartsWith("第3コーナー", advice[0], "前より遅くなったコーナーを先に出す");
            StringAssert.Contains("前の走りより +1.20秒", advice[0]);
            StringAssert.StartsWith("第1コーナー", advice[1]);
            List<string> tips = second.Tips("Q");
            Assert.AreEqual(2, tips.Count, "ギアと角度のこつ（はみ出しは無い）: " + string.Join("\n", tips));
            StringAssert.StartsWith("ギアが高い", tips[0]);
            StringAssert.StartsWith("深い角度", tips[1]);
        }

        [Test]
        public void ほかの車や_ほかのイベントの走りとは比べない()
        {
            CornerReview a = NewReview("kazakiri");
            DriveLap(a, 1, 18f, true, x => Clean(x));
            a.Finish();
            CornerReview b = NewReview("nowaki");
            DriveLap(b, 1, 18f, true, x => Clean(x));
            b.Finish();
            Assert.IsFalse(b.CanCompare, "車が違う");
            var c = new CornerReview(ThreeCorners(), 600f, 6f, 2.5f, true) { carId = "kazakiri", eventId = "touge_ta" };
            DriveLap(c, 1, 18f, true, x => Clean(x));
            c.Finish();
            Assert.IsFalse(c.CanCompare, "イベントが違う");
        }

        // ---- 力の割合 ----

        [Test]
        public void 力の割合は_高回転のKazakiriでは_3000rpmで半分より少なく_7000rpmでほぼ全部()
        {
            CarSpec spec = CarSpecFactory.CreateMRLightCoupe();
            float max = ShiftPoint.MaxPower(spec.engine);
            float at3000 = ShiftPoint.PowerRatio(spec.engine, 3000f, max);
            float at7000 = ShiftPoint.PowerRatio(spec.engine, 7000f, max);
            Debug.Log($"[SCENARIO] Kazakiri 16M の力の割合: 3000rpm {at3000:P0}・4400rpm {ShiftPoint.PowerRatio(spec.engine, 4400f, max):P0}・7000rpm {at7000:P0}");
            Assert.Less(at3000, 0.5f);
            Assert.Greater(at7000, 0.97f);
            Assert.AreEqual(at3000, ShiftPoint.PowerRatio(spec.engine, 3000f), 1e-5f, "先に求めた最大の力を使っても同じ");
        }
    }
}
