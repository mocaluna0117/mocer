using NUnit.Framework;
using Mocer.Race;

namespace Mocer.Tests
{
    /// <summary>峠バトル（先行・後追い）の勝ち負けの決まり。</summary>
    public class BattleRulesTests
    {
        [Test]
        public void 先行は1秒以上引き離せば勝ち_それ以下なら後追いの勝ち()
        {
            HeatResult away = BattleRules.Judge(playerLeads: true, playerFinish: 75f, opponentFinish: 76.5f);
            Assert.AreEqual(1.5f, away.gap, 1e-4f);
            Assert.IsTrue(away.leaderWon);
            Assert.IsTrue(away.playerWon, "先行のプレイヤーが1.5秒引き離した");

            HeatResult stuck = BattleRules.Judge(playerLeads: true, playerFinish: 75f, opponentFinish: 75.6f);
            Assert.IsFalse(stuck.leaderWon);
            Assert.IsFalse(stuck.playerWon, "0.6秒しか離せず、後追いのAIに付いてこられた");

            HeatResult passed = BattleRules.Judge(playerLeads: false, playerFinish: 74f, opponentFinish: 75f);
            Assert.AreEqual(-1f, passed.gap, 1e-4f, "後追いのプレイヤーが抜いた");
            Assert.IsTrue(passed.playerWon);
        }

        [Test]
        public void 二本とも取れば勝ち_一本ずつなら合計の差で決まる()
        {
            var both = new[]
            {
                BattleRules.Judge(true, 75f, 76.2f),  // プレイヤー先行: 1.2秒離した → 取った
                BattleRules.Judge(false, 75.5f, 75f)  // AI先行: 0.5秒差で付いていった → 取った
            };
            Assert.AreEqual(BattleOutcome.Win, BattleRules.Outcome(BattleRules.Total(both)));

            var split = new[]
            {
                BattleRules.Judge(true, 75f, 78f),    // プレイヤー先行: 3秒離した（+2.0）
                BattleRules.Judge(false, 77f, 75f)    // AI先行: 2秒離された（-1.0）
            };
            Assert.IsTrue(split[0].playerWon);
            Assert.IsFalse(split[1].playerWon);
            Assert.AreEqual(1f, BattleRules.Total(split), 1e-4f);
            Assert.AreEqual(BattleOutcome.Win, BattleRules.Outcome(BattleRules.Total(split)), "1本ずつなら、合計でより有利なほうの勝ち");

            var lost = new[] { BattleRules.Judge(true, 75f, 75.3f), BattleRules.Judge(false, 78f, 75f) };
            Assert.AreEqual(BattleOutcome.Lose, BattleRules.Outcome(BattleRules.Total(lost)));
        }

        [Test]
        public void ゴールできなかった車は15秒遅れ扱い()
        {
            HeatResult dnf = BattleRules.Judge(true, -1f, 76f);
            Assert.IsFalse(dnf.playerFinished);
            Assert.AreEqual(-15f, dnf.gap, 1e-4f, "先行のプレイヤーがゴールできず、AIが15秒先着したことになる");
            Assert.IsFalse(dnf.playerWon);
        }

        [Test]
        public void 賞金は強い相手ほど多く_負けても少し出る()
        {
            Assert.Less(BattleRules.Prize(0, BattleOutcome.Win), BattleRules.Prize(1, BattleOutcome.Win));
            Assert.Less(BattleRules.Prize(1, BattleOutcome.Win), BattleRules.Prize(2, BattleOutcome.Win));
            Assert.Greater(BattleRules.Prize(2, BattleOutcome.Lose), 0);
            Assert.Less(BattleRules.Prize(2, BattleOutcome.Lose), BattleRules.Prize(0, BattleOutcome.Win));
        }
    }
}
