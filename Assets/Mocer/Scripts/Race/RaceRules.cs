using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Race
{
    /// <summary>サーキットレース（複数台・周回）の決まり。賞金と順位の付け方。</summary>
    public static class RaceRules
    {
        /// <summary>優勝したときの賞金（クラスごと: ルーキー, 中級, 走り屋）。</summary>
        static readonly long[] WinPrize = { 30000, 60000, 120000 };

        /// <summary>順位ごとの賞金の割合（1位, 2位, 3位, ...）。</summary>
        static readonly float[] PositionShare = { 1f, 0.5f, 0.3f, 0.15f, 0.1f, 0.05f };

        /// <summary>そのクラスで初めて優勝したときのボーナスの割合。</summary>
        public const float FirstWinBonus = 0.5f;

        public static long Prize(int level, int position)
        {
            if (position < 1) return 0;
            long win = WinPrize[Mathf.Clamp(level, 0, WinPrize.Length - 1)];
            float share = position <= PositionShare.Length ? PositionShare[position - 1] : PositionShare[PositionShare.Length - 1];
            return (long)Mathf.Round(win * share);
        }

        public static string RecordId(string trackId, int level) => $"{trackId}_race_{level}";

        /// <summary>
        /// 順位を決める。ゴールした車はゴールした時間の早い順、まだの車は進んだ距離の長い順（ゴールした車より後ろ）。
        /// 戻り値は、順位の順に並べた番号（entries の何番目か）。
        /// </summary>
        public static List<int> Order(IList<(float finishTime, float progress)> entries)
        {
            var order = new List<int>();
            for (int i = 0; i < entries.Count; i++) order.Add(i);
            order.Sort((a, b) =>
            {
                bool fa = entries[a].finishTime >= 0f, fb = entries[b].finishTime >= 0f;
                if (fa && fb) return entries[a].finishTime.CompareTo(entries[b].finishTime);
                if (fa != fb) return fa ? -1 : 1;
                return entries[b].progress.CompareTo(entries[a].progress);
            });
            return order;
        }
    }
}
