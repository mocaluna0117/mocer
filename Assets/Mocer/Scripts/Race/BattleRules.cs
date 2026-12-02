using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Race
{
    public enum BattleOutcome { Win, Lose, Draw }

    /// <summary>先行・後追いの1本ぶんの結果。</summary>
    public class HeatResult
    {
        public bool playerLeads;      // この本でプレイヤーが先行だったか
        public float gap;             // 後追いが先行より何秒遅れてゴールしたか（マイナスなら後追いが抜いた）
        public bool leaderWon;        // 先行が引き離して勝ったか
        public bool playerWon;        // この本をプレイヤーが取ったか
        public float playerMargin;    // プレイヤーにとっての有利さ [秒]（＋ならプレイヤー有利）
        public bool playerFinished = true, opponentFinished = true;
    }

    /// <summary>
    /// 峠バトル（先行・後追い）の決まり。
    ///
    ///  ・2本走る。1本目はプレイヤーが先行、2本目はAIが先行。後追いは先行の 10m 後ろから同時にスタートする。
    ///  ・先行は、後追いより WinGap 秒以上先にゴールすれば（引き離せば）その本の勝ち。そうでなければ（付いていく・抜く）後追いの勝ち。
    ///  ・2本の合計で決める: プレイヤーの有利さ =（先行のとき: 差 - WinGap）+（後追いのとき: WinGap - 差）。
    ///    ＋ならプレイヤーの勝ち。両方の本を取れば必ず勝ち、1本ずつなら合計の差で決まる。
    ///  ・ゴールできなかった車は、相手がゴールしてから DnfSeconds 秒遅れたことにする。
    /// </summary>
    public static class BattleRules
    {
        public const float WinGap = 1.0f;
        public const float DnfSeconds = 15f;

        /// <summary>1本ぶんを判定する。finish は、スタートからゴールまでの秒数（ゴールできなければ負の値）。</summary>
        public static HeatResult Judge(bool playerLeads, float playerFinish, float opponentFinish)
        {
            var r = new HeatResult { playerLeads = playerLeads };
            r.playerFinished = playerFinish >= 0f;
            r.opponentFinished = opponentFinish >= 0f;
            if (!r.playerFinished && !r.opponentFinished) { playerFinish = opponentFinish = 0f; }
            else if (!r.playerFinished) playerFinish = opponentFinish + DnfSeconds;
            else if (!r.opponentFinished) opponentFinish = playerFinish + DnfSeconds;

            float leader = playerLeads ? playerFinish : opponentFinish;
            float chaser = playerLeads ? opponentFinish : playerFinish;
            r.gap = chaser - leader;
            r.leaderWon = r.gap >= WinGap;
            r.playerWon = playerLeads ? r.leaderWon : !r.leaderWon;
            r.playerMargin = playerLeads ? r.gap - WinGap : WinGap - r.gap;
            return r;
        }

        /// <summary>2本の合計（プレイヤーの有利さ [秒]）。</summary>
        public static float Total(IEnumerable<HeatResult> heats)
        {
            float total = 0f;
            foreach (HeatResult h in heats) total += h.playerMargin;
            return total;
        }

        public static BattleOutcome Outcome(float total)
        {
            if (total > 0.005f) return BattleOutcome.Win;
            if (total < -0.005f) return BattleOutcome.Lose;
            return BattleOutcome.Draw;
        }

        /// <summary>
        /// 賞金（円）。強い相手ほど多い。負けても完走ぶんの少額は出る。
        /// （峠を約3.5kmに延ばして1本が約2倍の長さになったので、勝ったときの賞金を1.5倍にした）
        /// </summary>
        public static long Prize(int level, BattleOutcome outcome)
        {
            long[] win = { 30000, 60000, 120000 };
            long w = win[Mathf.Clamp(level, 0, win.Length - 1)];
            switch (outcome)
            {
                case BattleOutcome.Win: return w;
                case BattleOutcome.Draw: return w / 2;
                default: return 3000;
            }
        }

        /// <summary>その強さの相手に初めて勝ったときのボーナスの割合。</summary>
        public const float FirstWinBonus = 0.5f;

        /// <summary>記録の名前（強さごと）。</summary>
        public static string RecordId(string trackId, int level) => $"{trackId}_battle_{level}";
    }
}
