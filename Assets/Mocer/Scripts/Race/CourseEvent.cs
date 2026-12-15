using System;
using System.Collections.Generic;
using Mocer.Tracks;
using UnityEngine;

namespace Mocer.Race
{
    public enum EventMode
    {
        /// <summary>タイムアタック（速く走る）。</summary>
        TimeAttack,
        /// <summary>ドリフト（ドリフトの点数を競う）。</summary>
        Drift
    }

    public enum Rank { None, C, B, A, S }

    /// <summary>
    /// コースで行うイベント（タイムアタック・ドリフト）の決まりごと。ランクの基準と賞金。
    /// </summary>
    [Serializable]
    public class CourseEvent
    {
        public string id;
        public string displayName;
        public EventMode mode;

        [Tooltip("周回コースで何周走るか（峠は1）")]
        public int laps = 1;

        [Tooltip("ランクの基準。タイムアタックは秒（これ以下で達成）、ドリフトは点（これ以上で達成）。S, A, B の順")]
        public float thresholdS, thresholdA, thresholdB;

        [Tooltip("賞金（円）。S, A, B, C の順")]
        public long prizeS, prizeA, prizeB, prizeC;

        [Tooltip("そのランクを初めて取ったときのボーナスの割合（0.5 = 賞金の5割を追加）")]
        public float firstRankBonus = 0.5f;

        /// <summary>結果からランクを決める。valid=false（コースアウトなど）なら None。</summary>
        public Rank Evaluate(float value, bool valid)
        {
            if (!valid) return Rank.None;
            if (mode == EventMode.TimeAttack)
            {
                if (value <= thresholdS) return Rank.S;
                if (value <= thresholdA) return Rank.A;
                if (value <= thresholdB) return Rank.B;
                return Rank.C;
            }
            if (value >= thresholdS) return Rank.S;
            if (value >= thresholdA) return Rank.A;
            if (value >= thresholdB) return Rank.B;
            return Rank.C;
        }

        public long Prize(Rank rank)
        {
            switch (rank)
            {
                case Rank.S: return prizeS;
                case Rank.A: return prizeA;
                case Rank.B: return prizeB;
                case Rank.C: return prizeC;
                default: return 0;
            }
        }

        /// <summary>次のランクまでの目標（表示用）。S なら null。</summary>
        public float? NextTarget(Rank rank)
        {
            switch (rank)
            {
                case Rank.None:
                case Rank.C: return thresholdB;
                case Rank.B: return thresholdA;
                case Rank.A: return thresholdS;
                default: return null;
            }
        }
    }

    /// <summary>コースごとのイベント一覧。</summary>
    public static class EventCatalog
    {
        // 峠（約3.5km）のタイムアタックのランクの基準 [秒]。
        // AI の単独走行から決めた（S = 走り屋より約3秒速い、A = 中級より約3秒速い、B = ルーキーと同じくらい）。
        // 2026-12-02: 走り屋 2:24.3 / 中級 2:32.9 / ルーキー 2:44.6 → S 141 / A 150 / B 165。
        // 2026-12-05: 駆動ロスを入れて AI が約 1.3 秒遅くなった（走り屋 2:25.7 / 中級 2:34.2 / ルーキー 2:45.7）ので、それぞれ 1 秒ゆるめた
        // 2026-12-16: 霧坂にコーナーを足した（v4）。上の決まり（S = 走り屋 − 3 秒）は、AI が道の真ん中を走っていたころのもの。
        //   2026-12-10 から AI は走行ラインを走って速くなった（12m の霧坂で走り屋 2:13.1）が、基準は 142 / 151 / 166 のままで、
        //   ユーザーはそれで S（135.5 秒）を取っていた。v4 で同じ決まりを当てると S 146 になり、前よりずっと難しくなる。
        //   そこで、ユーザーが遊んでいた基準を、AI のタイムの比（2:13.1 → v4 の 2:28.5、1.116 倍）でのばした: S 158 / A 168 / B 185
        const float TougeThresholdS = 158f, TougeThresholdA = 168f, TougeThresholdB = 185f;

        /// <summary>
        /// そのコースのイベント（タイムアタックとドリフト）。
        /// ランクの基準は仮の値で、実際に走った感触を見て調整する。
        /// </summary>
        public static List<CourseEvent> For(TrackDefinition track)
        {
            // 識別名が無い（古い設計図の）ときは、いまあるコースの名前を使う（記録が別々にならないように）
            // （識別名の無い峠は、延ばす前の古い峠）
            string id = !string.IsNullOrEmpty(track.id) ? track.id : track.kind == TrackKind.Touge ? TrackLibrary.OldTougeId : "circuit_wangan";
            if (track.kind == TrackKind.Touge && id == TrackLibrary.OldTougeId)
            {
                // 延ばす前の峠（約1.8km）。シーンを作り直すまでは、こちらの基準のまま
                return new List<CourseEvent>
                {
                    new CourseEvent
                    {
                        id = id + "_ta", displayName = "タイムアタック", mode = EventMode.TimeAttack, laps = 1,
                        // （道幅とヘアピンを広げてコースが約60m長くなったので、基準も約2秒ゆるめた）
                        thresholdS = 74f, thresholdA = 79f, thresholdB = 87f,
                        prizeS = 50000, prizeA = 30000, prizeB = 18000, prizeC = 8000
                    },
                    new CourseEvent
                    {
                        id = id + "_drift", displayName = "ドリフト", mode = EventMode.Drift, laps = 1,
                        thresholdS = 150000f, thresholdA = 90000f, thresholdB = 40000f,
                        prizeS = 50000, prizeA = 30000, prizeB = 18000, prizeC = 8000
                    }
                };
            }
            if (track.kind == TrackKind.Touge)
            {
                // 約3.5km に延ばした峠。1回の走りが約2倍の長さになったので、賞金は約1.6倍、ドリフトの点の基準は2倍にした
                return new List<CourseEvent>
                {
                    new CourseEvent
                    {
                        id = id + "_ta", displayName = "タイムアタック", mode = EventMode.TimeAttack, laps = 1,
                        thresholdS = TougeThresholdS, thresholdA = TougeThresholdA, thresholdB = TougeThresholdB,
                        prizeS = 80000, prizeA = 48000, prizeB = 28000, prizeC = 12000
                    },
                    new CourseEvent
                    {
                        id = id + "_drift", displayName = "ドリフト", mode = EventMode.Drift, laps = 1,
                        thresholdS = 300000f, thresholdA = 180000f, thresholdB = 80000f,
                        prizeS = 80000, prizeA = 48000, prizeB = 28000, prizeC = 12000
                    }
                };
            }
            return new List<CourseEvent>
            {
                new CourseEvent
                {
                    id = id + "_ta", displayName = "タイムアタック（3周・ベストラップ）", mode = EventMode.TimeAttack, laps = 3,
                    // AI のベストラップ（2026-12-05、駆動ロスを入れたあと）: 走り屋 1:27.1 / 中級 1:32.1 / ルーキー 1:38.7。
                    // 入れる前（走り屋 1:25.8 / 中級 1:30.8 / ルーキー 1:37.4）の 84 / 89 / 96 から、AI と同じだけ（約 1.3 秒）ゆるめた
                    thresholdS = 85f, thresholdA = 90f, thresholdB = 97f,
                    prizeS = 60000, prizeA = 36000, prizeB = 22000, prizeC = 10000
                },
                new CourseEvent
                {
                    id = id + "_drift", displayName = "ドリフト（2周）", mode = EventMode.Drift, laps = 2,
                    thresholdS = 300000f, thresholdA = 180000f, thresholdB = 80000f,
                    prizeS = 60000, prizeA = 36000, prizeB = 22000, prizeC = 10000
                }
            };
        }

        public static string RankName(Rank rank) => rank == Rank.None ? "-" : rank.ToString();

        public static Rank ParseRank(string text)
        {
            return Enum.TryParse(text, out Rank r) ? r : Rank.None;
        }
    }
}
