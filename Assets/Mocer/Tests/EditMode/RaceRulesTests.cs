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
