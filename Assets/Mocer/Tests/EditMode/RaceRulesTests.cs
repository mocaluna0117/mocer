using System.Collections.Generic;
using NUnit.Framework;
using Mocer.Race;

namespace Mocer.Tests
{
    /// <summary>サーキットレースの順位と賞金の決まり。</summary>
    public class RaceRulesTests
    {
        [Test]
        public void ゴールした車は時間順_まだの車は進んだ距離の順でその後ろ()
        {
            var entries = new List<(float, float)>
            {
                (-1f, 6500f),   // 0: まだゴールしていない（6500m）
                (271.5f, 6900f),// 1: 2番目にゴール
                (-1f, 6800f),   // 2: まだ（6800m）
                (268.2f, 6900f) // 3: 1番目にゴール
            };
            CollectionAssert.AreEqual(new[] { 3, 1, 2, 0 }, RaceRules.Order(entries));
        }

        [Test]
        public void 公式戦のコースアウト_4輪とも外へ出て速さを保って戻ると罰則_減速したら罰則なし()
        {
            const float half = 6f; // 道幅 12m
            var limits = new TrackLimits();
            // 片側の車輪だけ外（車の真ん中が白線から 0.5m 外）: まだコースアウトではない
            Assert.AreEqual(TrackLimits.Result.None, limits.Update(half + 0.5f, half, 30f, false));
            Assert.IsFalse(limits.Off);
            // 4 輪とも外（車の真ん中が白線から 1.2m 外）: コースアウト
            Assert.AreEqual(TrackLimits.Result.Left, limits.Update(half + 1.2f, half, 30f, false));
            Assert.IsTrue(limits.Off);
            Assert.AreEqual(TrackLimits.Result.None, limits.Update(half + 2f, half, 28f, false), "外にいる間は何も起きない");
            // 境目のすぐ内側では、まだ戻ったことにしない（ばたつかないため）
            Assert.AreEqual(TrackLimits.Result.None, limits.Update(half + TrackLimits.CarHalfWidth - 0.1f, half, 28f, false));
            // 戻った。速さを 8 割より多く保った → 罰則
            Assert.AreEqual(TrackLimits.Result.Penalty, limits.Update(half - 1f, half, 27f, false));
            Assert.AreEqual(1, limits.Penalties);
            Assert.AreEqual(TrackLimits.PenaltySeconds, limits.PenaltyTime, 1e-4f);

            // 左側（- の向き）でも同じ。外で大きく減速した → 罰則なし
            Assert.AreEqual(TrackLimits.Result.Left, limits.Update(-(half + 1.5f), half, 30f, false));
            limits.Update(-(half + 2f), half, 12f, false); // 芝で減速
            Assert.AreEqual(TrackLimits.Result.NoPenalty, limits.Update(-(half - 1f), half, 15f, false));
            Assert.AreEqual(2, limits.Excursions);
            Assert.AreEqual(1, limits.Penalties, "減速したときは数えない");

            // R でコースに戻した（位置が大きく飛んだ）ときは数えない
            limits.Update(half + 1.5f, half, 30f, false);
            Assert.AreEqual(TrackLimits.Result.None, limits.Update(0f, half, 0f, true));
            Assert.IsFalse(limits.Off);
            Assert.AreEqual(1, limits.Penalties);

            // 止まりかけの車（回ったあと・ヘアピンをゆっくり）が外へ出たときは数えない。
            // 出たあとに外で加速して、速さを保って戻っても、罰則にしない（出た瞬間の速さで決める）
            Assert.AreEqual(TrackLimits.Result.None, limits.Update(half + 1.5f, half, 3f, false), "遅く出たので知らせない");
            Assert.AreEqual(TrackLimits.Result.None, limits.Update(half + 1.5f, half, 12f, false), "外で加速した");
            Assert.AreEqual(TrackLimits.Result.None, limits.Update(half - 1f, half, 15f, false), "戻っても罰則にしない");
            Assert.IsFalse(limits.Off);
            Assert.AreEqual(3, limits.Excursions, "遅く出た 1 回は、コースアウトの回数にも入れない（ここまでは、右・左・R で戻した 1 回の 3 回）");
            Assert.AreEqual(1, limits.Penalties);
            // そのあと、速く出た 1 回はふつうに数える（遅く出たときの覚えが残らない）
            Assert.AreEqual(TrackLimits.Result.Left, limits.Update(half + 1.5f, half, 30f, false));
            Assert.AreEqual(TrackLimits.Result.Penalty, limits.Update(half - 1f, half, 29f, false));
            Assert.AreEqual(2, limits.Penalties);
            // R で戻した直後に遅く出ても、覚えが残らない
            limits.Update(half + 1.5f, half, 3f, false);
            limits.Update(0f, half, 0f, true);
            Assert.AreEqual(TrackLimits.Result.Left, limits.Update(half + 1.5f, half, 30f, false), "R のあと、速く出た 1 回は数える");

            limits.Reset();
            Assert.AreEqual(0, limits.Penalties);
            Assert.AreEqual(0, limits.Excursions);
            Assert.IsTrue(TrackLimits.AllWheelsOff(half + 1f, half));
            Assert.IsFalse(TrackLimits.AllWheelsOff(half + 0.5f, half));
        }

        [Test]
        public void 罰則を足したタイムで順位を決める()
        {
            // ゴールした順は 0 → 1。0 は罰則 3 秒で、1 より遅くなる
            var entries = new List<(float, float)>
            {
                (270.0f + TrackLimits.PenaltySeconds, 6900f),
                (271.5f, 6900f),
            };
            CollectionAssert.AreEqual(new[] { 1, 0 }, RaceRules.Order(entries));
        }

        [Test]
        public void 賞金は順位とクラスで決まる()
        {
            Assert.AreEqual(60000, RaceRules.Prize(1, 1), "中級で優勝");
            Assert.AreEqual(30000, RaceRules.Prize(1, 2), "2位は半分");
            Assert.AreEqual(18000, RaceRules.Prize(1, 3));
            Assert.Greater(RaceRules.Prize(1, 6), 0, "最下位でも少し出る");
            Assert.Less(RaceRules.Prize(0, 1), RaceRules.Prize(1, 1));
            Assert.Less(RaceRules.Prize(1, 1), RaceRules.Prize(2, 1));
            Assert.AreEqual(0, RaceRules.Prize(1, 0), "順位なし（記録なし）は0");
        }
    }
}
