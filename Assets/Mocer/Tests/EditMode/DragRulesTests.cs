using NUnit.Framework;
using Mocer.Race;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>ドラッグレースの決まり・スタートの合図・いちばん速いシフトの回転。</summary>
    public class DragRulesTests
    {
        static DragRun Finished(float reaction, float finish) => new DragRun { started = true, startTime = reaction, finished = true, finishTime = finish, distance = DragRules.ZeroYon };

        [Test]
        public void 先にゴールした方の勝ちで_反応の速さも勝負に入る()
        {
            // プレイヤーはタイム（ET）が遅いが、反応が速いので先にゴールした
            DragRun player = Finished(reaction: 0.15f, finish: 0.15f + 14.30f);
            DragRun rival = Finished(reaction: 0.50f, finish: 0.50f + 14.10f);
            Assert.AreEqual(14.30f, player.Elapsed, 1e-4f, "ET は動き出してからゴールまで");
            DragHeatResult r = DragRules.Judge(player, rival);
            Assert.IsTrue(r.playerWon, "ET は 0.2 秒遅いが、反応が 0.35 秒速い");
            Assert.AreEqual(0.15f, r.margin, 1e-3f);

            Assert.IsFalse(DragRules.Judge(Finished(0.3f, 14.9f), Finished(0.3f, 14.5f)).playerWon, "相手が先にゴール");
        }

        [Test]
        public void フライングとはみ出しはその場で負け_両方なら先に反則した方の負け()
        {
            var jump = new DragRun { started = true, startTime = -0.05f, foul = DragFoul.JumpStart, foulTime = -0.05f };
            DragHeatResult r = DragRules.Judge(jump, Finished(0.4f, 15f));
            Assert.IsFalse(r.playerWon, "フライングはその場で負け");
            StringAssert.Contains("フライング", r.reason);

            var crossed = new DragRun { started = true, startTime = 0.2f, foul = DragFoul.CrossedCenter, foulTime = 6f };
            Assert.IsTrue(DragRules.Judge(Finished(0.4f, 15f), crossed).playerWon, "相手がはみ出したら、プレイヤーの勝ち");

            var laterJump = new DragRun { started = true, startTime = -0.01f, foul = DragFoul.JumpStart, foulTime = -0.01f };
            Assert.IsFalse(DragRules.Judge(jump, laterJump).playerWon, "両方フライングなら、先に動いた方の負け");
            Assert.IsTrue(DragRules.Judge(laterJump, jump).playerWon);
        }

        [Test]
        public void どちらもゴールできなければ遠くまで進んだ方の勝ち()
        {
            var a = new DragRun { started = true, startTime = 0.3f, distance = 250f };
            var b = new DragRun { started = true, startTime = 0.3f, distance = 120f };
            Assert.IsTrue(DragRules.Judge(a, b).playerWon);
            Assert.IsFalse(DragRules.Judge(b, a).playerWon);
            Assert.IsTrue(DragRules.Judge(Finished(0.3f, 15f), b).playerWon, "片方だけゴールしたら、ゴールした方の勝ち");
        }

        [Test]
        public void 一本勝負は1勝_三本勝負は2勝で決まり_賞金は強さと形で増える()
        {
            Assert.IsTrue(DragRules.IsDecided(DragFormat.Single, 1, 0));
            Assert.IsFalse(DragRules.IsDecided(DragFormat.BestOfThree, 1, 1), "1 勝 1 敗なら 3 本目");
            Assert.IsTrue(DragRules.IsDecided(DragFormat.BestOfThree, 0, 2));

            for (int level = 0; level < 2; level++)
                Assert.Less(DragRules.Prize(level, DragFormat.Single, true), DragRules.Prize(level + 1, DragFormat.Single, true), "強い相手ほど多い");
            Assert.Less(DragRules.Prize(1, DragFormat.Single, true), DragRules.Prize(1, DragFormat.BestOfThree, true), "3 本勝負は多い");
            Assert.Less(DragRules.Prize(2, DragFormat.BestOfThree, false), DragRules.Prize(0, DragFormat.Single, true), "負けは参加ぶんの少額");
            Assert.AreNotEqual(DragRules.RecordId("drag_wangan", DragFormat.Single, 1), DragRules.RecordId("drag_wangan", DragFormat.BestOfThree, 1), "勝負の形ごとに記録を分ける");
        }

        [Test]
        public void 信号の柱は黄色が0_5秒おきに3つ点いてから緑()
        {
            DragStartSignal tree = DragStartSignal.Tree();
            Assert.AreEqual(1, tree.AmbersLit(0.0f));
            Assert.AreEqual(2, tree.AmbersLit(0.6f));
            Assert.AreEqual(3, tree.AmbersLit(1.2f));
            Assert.IsFalse(tree.IsGo(1.49f));
            Assert.IsTrue(tree.IsGo(1.5f), "3 つ目の黄色の 0.5 秒あとに緑");
            Assert.AreEqual(0, tree.AmbersLit(1.6f), "緑のあとは黄色は消える");
        }

        [Test]
        public void 振り下ろしは構えてから待つ長さが毎回違い_振り下ろし始めが合図()
        {
            var random = new System.Random(1);
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < 50; i++)
            {
                DragStartSignal s = DragStartSignal.Flagger(random);
                min = Mathf.Min(min, s.goTime);
                max = Mathf.Max(max, s.goTime);
                Assert.That(s.goTime, Is.InRange(DragStartSignal.FlaggerRaise + DragStartSignal.FlaggerHoldMin, DragStartSignal.FlaggerRaise + DragStartSignal.FlaggerHoldMax));
                Assert.AreEqual(1f, s.FlaggerArms(s.goTime - 0.01f), 1e-4f, "合図の直前は、両手を上げて構えている");
                Assert.Less(s.FlaggerArms(s.goTime + DragStartSignal.FlaggerSwing * 0.5f), 1f, "合図の瞬間から振り下ろし始める");
                Assert.AreEqual(0f, s.FlaggerArms(s.goTime + DragStartSignal.FlaggerSwing), 1e-4f, "0.1 秒で振り下ろしきる");
            }
            Assert.Greater(max - min, 1.0f, "待つ長さが毎回違う（読めない）");
        }

        [Test]
        public void ゼロヨンのコースはまっすぐで_スタートから400mでゴール_そのあと止まれる長さがある()
        {
            TrackDefinition def = TrackLibrary.CreateDragStrip();
            var path = new TrackPath(def.controlPoints, def.closed, def.sampleSpacing);
            Assert.AreEqual(TrackKind.Drag, def.kind);
            Assert.AreEqual(1100f, path.Length, 1f, "全長");
            Assert.AreEqual(DragRules.ZeroYon, def.RunLength(path), 1e-3f, "スタートからゴールまで 400m");
            Assert.GreaterOrEqual(path.Length - (def.startDistance + def.RunLength(path)), 500f, "ゴールのあとに止まる区間が 500m 以上");
            Assert.Greater(def.HalfWidth, TrackLibrary.DragLaneOffset + 1.5f, "車線の中心から路面の端まで、車の幅より余裕がある");
            foreach (TrackFrame f in path.frames)
            {
                Assert.IsFalse(float.IsNaN(f.position.x) || float.IsNaN(f.position.z) || float.IsNaN(f.right.x), "点の位置と向きが数になっている");
                Assert.AreEqual(0f, f.curvature, 1e-4f, "まっすぐ");
                Assert.AreEqual(0f, f.position.x, 1e-3f, "横にずれない");
            }
        }

        [Test]
        public void いちばん速いシフトの回転は_回転の上限より手前か上限の手前()
        {
            var log = new System.Text.StringBuilder();
            foreach (CarModel model in CarCatalog.Models)
            {
                CarSpec spec = model.create();
                float limit = spec.engine.redlineRpm - ShiftPoint.LimiterMargin;
                log.Append($"{model.name}(上限{spec.engine.redlineRpm:0}):");
                for (int gear = 1; gear < spec.gearbox.ratios.Length; gear++)
                {
                    float rpm = ShiftPoint.BestUpshiftRpm(spec, gear);
                    log.Append($" {gear}→{gear + 1} {rpm:0}");
                    Assert.LessOrEqual(rpm, limit, $"{model.name} の {gear} 速は、回転の上限の手前までに上げる");
                    // 上げた直後の回転が、アイドリングより十分高い
                    float after = rpm * spec.gearbox.ratios[gear] / spec.gearbox.ratios[gear - 1];
                    Assert.Greater(after, spec.engine.idleRpm * 2f, $"{model.name} の {gear} 速から上げた直後の回転");
                }
                log.Append("\n");
                Object.DestroyImmediate(spec);
            }
            Debug.Log("[DRAG] いちばん速いシフトの回転:\n" + log);
        }
    }
}
