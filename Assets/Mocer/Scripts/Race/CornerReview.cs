using System.Collections.Generic;
using System.Text;
using Mocer.Tracks;
using UnityEngine;

namespace Mocer.Race
{
    /// <summary>コーナーの形（振り返りの文で、どのコーナーかを伝えるのに使う）。</summary>
    public enum CornerShape { Right, Left, RightHairpin, LeftHairpin, SBend }

    /// <summary>
    /// コース上の 1 つのコーナーの区切り。
    /// 区切りは「このコーナーのブレーキを始める所」から「次のコーナーのブレーキを始める所」まで。
    /// 立ち上がりのあとの直線も入れるのは、出口で遅いと、そのあとの直線ずっと遅いため。
    /// </summary>
    public class CornerInfo
    {
        /// <summary>何番目のコーナーか（スタートラインから順に 1, 2, 3…）。</summary>
        public int number;
        /// <summary>区切りの始まりと終わり（スタートラインからコースに沿った距離 [m]）。</summary>
        public float from, to;
        /// <summary>いちばん遅くなる所（走行ラインで出してよい速さが一番低い所）[m]。</summary>
        public float apex;
        /// <summary>走行ラインで出してよい速さ（目安）[km/h]。</summary>
        public float apexSpeedKmh;
        /// <summary>走行ラインのいちばんきつい所の半径 [m]。</summary>
        public float apexRadius;
        public CornerShape shape;
        /// <summary>区間（画面の区間タイムと同じ。1 から）。</summary>
        public int sector;

        public string ShapeName => shape switch
        {
            CornerShape.Right => "右",
            CornerShape.Left => "左",
            CornerShape.RightHairpin => "右のヘアピン",
            CornerShape.LeftHairpin => "左のヘアピン",
            _ => "S字",
        };

        /// <summary>文に出す名前（例: 「第5コーナー（右・区間2）」）。</summary>
        public string Name => $"第{number}コーナー（{ShapeName}・区間{sector}）";
    }

    /// <summary>
    /// 振り返りに使う、1 ステップぶんの車の状態（CourseSession が毎ステップ作って渡す）。
    /// Unity の部品に頼らない形にして、自動テストで作り物の状態を流し込めるようにしている。
    /// </summary>
    public struct CornerSample
    {
        /// <summary>この周のスタートラインからの距離 [m]（0〜1 周の長さ）。</summary>
        public float position;
        /// <summary>中心線からの横のずれ [m]（右+）。</summary>
        public float lateral;
        public float speedKmh;
        public int gear;
        /// <summary>変速の途中か。</summary>
        public bool shifting;
        /// <summary>AT か。</summary>
        public bool autoShift;
        /// <summary>アクセル（0〜1。車に渡した値）。</summary>
        public float throttle;
        /// <summary>車の向きと進む向きのずれ（ドリフトの角度）の大きさ [度]。</summary>
        public float slipAngleDeg;
        /// <summary>車速から求めた、いまのギアでの回転 [rpm]。</summary>
        public float rpm;
        /// <summary>いまの回転で出る力（馬力）が、いちばん出る回転の何割か（0〜1）。</summary>
        public float powerRatio;
        /// <summary>1 段下のギアでの回転 [rpm]（1 速なら 0）。</summary>
        public float lowerRpm;
        /// <summary>1 段下のギアで出る力が、いちばん出る回転の何割か。</summary>
        public float lowerPowerRatio;
        /// <summary>1 段下げてよい回転の上限 [rpm]（これを超えるなら、下げると回りすぎる）。</summary>
        public float lowerRpmLimit;
    }

    /// <summary>1 つのコーナーでの、1 周ぶんの記録。</summary>
    public class CornerStats
    {
        /// <summary>この区切りにいた時間 [秒]。</summary>
        public float time;
        public float minSpeedKmh = float.MaxValue;

        // ---- ギアが高かった（踏んでいるのに、力の出ない低い回転だった） ----
        /// <summary>ギアが高かった時間 [秒]（すべてのギアの合計）。</summary>
        public float highGearTime;
        /// <summary>ギアごとの、高かった時間と回転の幅（いちばん長かったギアを文に出す）。</summary>
        public readonly float[] highTimeByGear = new float[10];
        public readonly float[] highRpmMin = new float[10], highRpmMax = new float[10];
        public readonly float[] lowerRpmMin = new float[10], lowerRpmMax = new float[10];
        /// <summary>力が 1 段下ならどれだけ増えるか × 時間（平均を出すため）。</summary>
        public readonly float[] gainSum = new float[10];
        /// <summary>ギアが高かったときに AT だったか（いちばん新しい値）。</summary>
        public bool highWithAt;

        // ---- 深い角度のまま立ち上がった ----
        /// <summary>いちばん遅かった所のあとで、深い角度のまま踏んでいた時間 [秒]。</summary>
        public float deepTime;
        public float deepMaxAngle;
        float deepSinceMin, deepMaxSinceMin; // いちばん遅い所が更新されたら数え直す

        // ---- 道の外へはみ出した ----
        public float offTime;
        /// <summary>道の端からはみ出したいちばん大きい距離 [m]。</summary>
        public float offMax;

        /// <summary>ギアが高かった時間がいちばん長いギア（無ければ 0）。</summary>
        public int HighGear
        {
            get
            {
                int best = 0;
                for (int g = 1; g < highTimeByGear.Length; g++)
                    if (highTimeByGear[g] > 0f && (best == 0 || highTimeByGear[g] > highTimeByGear[best])) best = g;
                return best;
            }
        }

        public bool HighGearFlag => highGearTime > CornerReview.HighGearSeconds;
        public bool DeepFlag => deepTime > CornerReview.DeepSeconds;
        public bool OffFlag => offTime > CornerReview.OffRoadSeconds;
        public bool AnyFlag => HighGearFlag || DeepFlag || OffFlag;

        /// <summary>このコーナーで直すところの時間の合計 [秒]（大事な順に並べるのに使う）。</summary>
        public float FlaggedSeconds => (HighGearFlag ? highGearTime : 0f) + (DeepFlag ? deepTime * 0.5f : 0f) + (OffFlag ? offTime * 2f : 0f);

        internal void Add(in CornerSample s, float dt, float halfWidth)
        {
            time += dt;
            bool moving = s.speedKmh > CornerReview.MinSpeedKmh;

            if (s.speedKmh < minSpeedKmh)
            {
                minSpeedKmh = s.speedKmh;
                deepSinceMin = 0f; // いちばん遅い所が更新されたら、そこから数え直す（「立ち上がり」はそのあと）
                deepMaxSinceMin = 0f;
            }

            if (moving && CornerReview.IsHighGear(s))
            {
                int g = Mathf.Clamp(s.gear, 1, highTimeByGear.Length - 1);
                if (highTimeByGear[g] <= 0f)
                {
                    highRpmMin[g] = lowerRpmMin[g] = float.MaxValue;
                    highRpmMax[g] = lowerRpmMax[g] = 0f;
                }
                highGearTime += dt;
                highTimeByGear[g] += dt;
                highRpmMin[g] = Mathf.Min(highRpmMin[g], s.rpm);
                highRpmMax[g] = Mathf.Max(highRpmMax[g], s.rpm);
                lowerRpmMin[g] = Mathf.Min(lowerRpmMin[g], s.lowerRpm);
                lowerRpmMax[g] = Mathf.Max(lowerRpmMax[g], s.lowerRpm);
                gainSum[g] += dt * (s.powerRatio > 1e-3f ? s.lowerPowerRatio / s.powerRatio : 1f);
                highWithAt = s.autoShift;
            }

            if (moving && s.slipAngleDeg >= CornerReview.DeepAngleDeg && s.throttle >= CornerReview.DeepThrottle)
            {
                deepSinceMin += dt;
                deepMaxSinceMin = Mathf.Max(deepMaxSinceMin, s.slipAngleDeg);
            }
            deepTime = deepSinceMin;
            deepMaxAngle = deepMaxSinceMin;

            float excess = Mathf.Abs(s.lateral) - halfWidth;
            if (excess > CornerReview.OffRoadMargin)
            {
                offTime += dt;
                offMax = Mathf.Max(offMax, excess);
            }
        }

        /// <summary>ギア g のとき、1 段下なら力が平均何倍だったか。</summary>
        public float AverageGain(int g) => highTimeByGear[g] > 0f ? gainSum[g] / highTimeByGear[g] : 1f;
    }

    /// <summary>1 周ぶん（峠はゴールまで）の、コーナーごとの記録。</summary>
    public class CornerLap
    {
        public int lapNumber;
        public float lapTime;
        public bool valid;
        public bool finished;
        public CornerStats[] stats;
    }

    /// <summary>
    /// タイムアタックの「走り終わったあとの、コーナーごとの振り返り」。
    /// 走りを記録して、コーナーごとに「ギアが高かった」「深い角度のまま立ち上がった」「道の外へはみ出した」を教える。
    ///
    /// 方針（2026-12-07）:
    ///  ・ユーザーが Kazakiri 16M でドリフトとグリップを走り比べたら、ドリフトの周の損（1.74 秒）は
    ///    「AT が 1 段高いギアのままだった」（約 0.9 秒）と「S 字で深い角度のまま立ち上がり、はみ出した」（約 0.8 秒）に集まっていた。
    ///    物理は変えず、走り方で縮められるところを、走ったあとに教える（ゼロヨンの振り返り DragReview と同じ考え方）。
    ///  ・測って確かめたことだけを出す。「何秒損した」は、比べる走りが無いと分からないので言わない。
    ///    同じ車の前の走りがあれば、コーナーごとのタイムの差を出す（ドリフトとグリップを走り比べられる）。
    ///  ・振り返るのは、いちばん速い有効な周（無ければ最後の周）。
    ///  ・のちのチュートリアルの材料にする。
    /// </summary>
    public class CornerReview
    {
        /// <summary>これより遅いときは数えない [km/h]（止まりかけ・スピンのあと）。</summary>
        public const float MinSpeedKmh = 20f;
        /// <summary>ギアが高い: アクセルをこれ以上踏んでいて…</summary>
        public const float HighGearThrottle = 0.8f;
        /// <summary>…いまの回転で出る力が、いちばん出る回転のこの割合より小さく…</summary>
        public const float HighGearPower = 0.65f;
        /// <summary>…1 段下なら、力がこの倍率以上になる（しかも回りすぎない）。</summary>
        public const float LowerGearGain = 1.2f;
        /// <summary>ギアが高かった時間がこれより長いコーナーを、直すところに出す [秒]（グリップの周でも 0.8 秒くらいはある）。</summary>
        public const float HighGearSeconds = 1.0f;
        /// <summary>深い角度: いちばん遅い所のあとで、この角度以上のまま…</summary>
        public const float DeepAngleDeg = 25f;
        /// <summary>…アクセルをこれ以上踏んでいた時間が…</summary>
        public const float DeepThrottle = 0.5f;
        /// <summary>…これより長いと、直すところに出す [秒]。</summary>
        public const float DeepSeconds = 0.5f;
        /// <summary>道の端から、車の中心がこれより外へ出たら「はみ出した」[m]（サーキットの縁石の幅が 1m）。</summary>
        public const float OffRoadMargin = 1.0f;
        /// <summary>はみ出していた時間がこれより長いと、直すところに出す [秒]。</summary>
        public const float OffRoadSeconds = 0.2f;
        /// <summary>直すところは、大事な順にこの数まで（多すぎると読まない）。</summary>
        public const int MaxAdvice = 3;

        public readonly List<CornerInfo> corners;
        public readonly float runLength;
        public readonly float halfWidth;
        /// <summary>道の端から、ここまで出るとコースアウト（その周は無効）[m]。</summary>
        public readonly float offTrackMargin;
        public readonly bool loop;
        public string carId, eventId;

        readonly List<CornerLap> laps = new List<CornerLap>();
        CornerLap current;

        /// <summary>振り返る周（Finish のあとに決まる）。</summary>
        public CornerLap Chosen { get; private set; }
        /// <summary>同じ車・同じイベントの、前の走りの振り返った周（このゲームを起動してから。無ければ null）。</summary>
        public CornerLap Previous { get; private set; }
        public bool Finished { get; private set; }
        public IReadOnlyList<CornerLap> Laps => laps;

        public CornerReview(List<CornerInfo> corners, float runLength, float halfWidth, float offTrackMargin, bool loop)
        {
            this.corners = corners;
            this.runLength = runLength;
            this.halfWidth = halfWidth;
            this.offTrackMargin = offTrackMargin;
            this.loop = loop;
        }

        /// <summary>ギアが高い状態か（アクセルを踏んでいるのに、1 段下のほうがずっと力が出る）。</summary>
        public static bool IsHighGear(in CornerSample s)
            => s.gear >= 2 && !s.shifting && s.throttle >= HighGearThrottle && s.powerRatio < HighGearPower
               && s.lowerRpm > 0f && s.lowerRpm < s.lowerRpmLimit && s.lowerPowerRatio >= s.powerRatio * LowerGearGain;

        /// <summary>その距離が入るコーナーの番号（0 から）。</summary>
        public int CornerIndexAt(float position)
        {
            if (corners.Count == 0) return -1;
            // 区切りは距離の順に並んでいて、すき間なくつながっている
            int lo = 0, hi = corners.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (corners[mid].from <= position) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        /// <summary>新しい周（峠はスタート）を始める。</summary>
        public void BeginLap(int lapNumber)
        {
            if (Finished) return;
            current = new CornerLap { lapNumber = lapNumber, stats = new CornerStats[corners.Count] };
            for (int i = 0; i < corners.Count; i++) current.stats[i] = new CornerStats();
        }

        /// <summary>1 ステップぶん記録する。</summary>
        public void Sample(in CornerSample s, float dt)
        {
            if (Finished || current == null || corners.Count == 0) return;
            int i = CornerIndexAt(Mathf.Clamp(s.position, 0f, runLength));
            current.stats[i].Add(s, dt, halfWidth);
        }

        /// <summary>周（峠はゴール）を終える。</summary>
        public void EndLap(float lapTime, bool valid)
        {
            if (Finished || current == null) return;
            current.lapTime = lapTime;
            current.valid = valid;
            current.finished = true;
            laps.Add(current);
            current = null;
        }

        /// <summary>走り終わったら呼ぶ: 振り返る周を決め、同じ車の前の走りと比べられるようにして、次のために覚える。</summary>
        public void Finish()
        {
            if (Finished) return;
            Finished = true;
            CornerLap best = null;
            foreach (CornerLap l in laps)
                if (l.valid && (best == null || l.lapTime < best.lapTime)) best = l;
            Chosen = best ?? (laps.Count > 0 ? laps[laps.Count - 1] : null);
            Previous = PreviousFor(carId, eventId);
            Remember(this);
        }

        // ---- 同じ車の、前の走り（このゲームを起動してから。セーブには残さない） ----

        static readonly Dictionary<string, CornerLap> lastRuns = new Dictionary<string, CornerLap>();

        static string Key(string carId, string eventId) => $"{carId}|{eventId}";

        /// <summary>この車・このイベントの、前の走りの振り返った周（有効な周だけ）。無ければ null。</summary>
        public static CornerLap PreviousFor(string carId, string eventId)
            => carId != null && eventId != null && lastRuns.TryGetValue(Key(carId, eventId), out CornerLap l) ? l : null;

        static void Remember(CornerReview review)
        {
            if (review.carId == null || review.eventId == null || review.Chosen == null || !review.Chosen.valid) return;
            lastRuns[Key(review.carId, review.eventId)] = review.Chosen;
        }

        /// <summary>覚えている「前の走り」を全部忘れる（テスト用）。</summary>
        public static void ForgetAll() => lastRuns.Clear();

        // ---- 画面に出す文 ----

        /// <summary>画面に出すものがあるか。</summary>
        public bool HasContent => Finished && Chosen != null && corners.Count > 0;

        /// <summary>前の走りと比べられるか（どちらも有効な周で、コーナーの数が同じ）。</summary>
        public bool CanCompare => HasContent && Chosen.valid && Previous != null && Previous != Chosen
                                  && Previous.stats.Length == Chosen.stats.Length;

        /// <summary>このコーナーで、前の走りより何秒遅かったか（速ければ負）。比べられなければ null。</summary>
        public float? DiffFromPrevious(int index)
            => CanCompare ? Chosen.stats[index].time - Previous.stats[index].time : (float?)null;

        /// <summary>数字の行（どの周を振り返ったか・前の走りとの差が大きいコーナー）。</summary>
        public List<string> FactLines()
        {
            var lines = new List<string>();
            if (!HasContent) return lines;
            string which = loop ? $"{Chosen.lapNumber}周目" : "ゴールまで";
            string state = Chosen.valid ? LapTimer.Format(Chosen.lapTime) : "無効の周";
            lines.Add($"{which}（{state}）を、{corners.Count}か所のコーナーに分けて見ました");
            if (CanCompare)
            {
                // 差の大きい順に 3 つ
                var order = new List<int>();
                for (int i = 0; i < corners.Count; i++) order.Add(i);
                order.Sort((a, b) => Mathf.Abs(DiffFromPrevious(b).Value).CompareTo(Mathf.Abs(DiffFromPrevious(a).Value)));
                var parts = new List<string>();
                for (int k = 0; k < order.Count && k < 3; k++)
                    parts.Add($"第{corners[order[k]].number}コーナー {Signed(DiffFromPrevious(order[k]).Value)}秒");
                lines.Add($"前の走り（{LapTimer.Format(Previous.lapTime)}）との差が大きい所: {string.Join(" / ", parts)}");
            }
            return lines;
        }

        /// <summary>直すところがあるコーナー（大事な順、MaxAdvice まで）の番号（0 から）。</summary>
        List<int> AdviceCorners()
        {
            var flagged = new List<int>();
            if (!HasContent) return flagged;
            for (int i = 0; i < corners.Count; i++)
                if (Chosen.stats[i].AnyFlag) flagged.Add(i);
            flagged.Sort((a, b) => Priority(b).CompareTo(Priority(a)));
            if (flagged.Count > MaxAdvice) flagged.RemoveRange(MaxAdvice, flagged.Count - MaxAdvice);
            return flagged;
        }

        /// <summary>
        /// 直すと速くなるところ（大事な順。コーナーごとに 1 行、MaxAdvice まで）。測った事実だけを短く書く。
        /// どうすればよいかは Tips にまとめる（コーナーごとに書くと長くなり、画面に収まらないため）。
        /// 前の走りと比べられるときは、前より遅くなったコーナーを先に出す。何も無ければ空。
        /// </summary>
        public List<string> Advice()
        {
            var advice = new List<string>();
            foreach (int i in AdviceCorners())
            {
                CornerStats s = Chosen.stats[i];
                var parts = new List<string>();
                if (s.HighGearFlag)
                {
                    int g = s.HighGear;
                    parts.Add($"{g}速 {s.highRpmMin[g]:N0}〜{s.highRpmMax[g]:N0}rpm で {s.highGearTime:0.0}秒 踏んでいた（{g - 1}速なら力が約 {s.AverageGain(g):0.0}倍）");
                }
                if (s.DeepFlag)
                    parts.Add($"{s.deepMaxAngle:0}° の深い角度のまま立ち上がった（{s.deepTime:0.0}秒）");
                if (s.OffFlag)
                {
                    float left = Mathf.Max(0f, offTrackMargin - s.offMax);
                    parts.Add($"道の端から {s.offMax:0.0}m 外へはみ出した（あと {left:0.0}m でコースアウト）");
                }
                string diff = DiffFromPrevious(i) is float d ? $" 前の走りより {Signed(d)}秒" : "";
                advice.Add($"{corners[i].Name}{diff}: {string.Join(" ／ ", parts)}");
            }
            return advice;
        }

        /// <summary>
        /// こつ: Advice に出したコーナーの「直すところ」の種類ごとに、どうすればよいかを 1 行ずつ。
        /// </summary>
        /// <param name="shiftDownKey">シフトダウンのキーの名前（キーボードは Q）</param>
        public List<string> Tips(string shiftDownKey)
        {
            var tips = new List<string>();
            bool gear = false, gearAt = false, deep = false, off = false;
            foreach (int i in AdviceCorners())
            {
                CornerStats s = Chosen.stats[i];
                if (s.HighGearFlag) { gear = true; gearAt |= s.highWithAt; }
                deep |= s.DeepFlag;
                off |= s.OffFlag;
            }
            if (gear)
                // AT では、回りすぎる速さの Q は受け付けない（2026-12-07）。早すぎると押しても落ちないので「減速してから」と書く
                // （何 km/h まで落とせばよいかは、受け付けなかったときの知らせに出る。欄が画面からはみ出さないよう、前と同じ長さにしている）
                tips.Add($"ギアが高い → 減速してから入口で {shiftDownKey} を押し、1 段落としておく" +
                         (gearAt ? "（AT は、車が滑っている間はギアを変えない）" : ""));
            if (deep)
                tips.Add("深い角度 → 出口に向けてハンドルを戻し、角度を浅くしてから踏み切る（車が横を向いた分、力が前へ進まない）");
            if (off)
                tips.Add("はみ出し → 入口の速さを少し落とすと、出口で道に残れる");
            return tips;
        }

        /// <summary>大事な順の目安: 前の走りより遅くなった秒数（比べられなければ、直すところの時間）。</summary>
        float Priority(int i)
        {
            float flaggedSeconds = Chosen.stats[i].FlaggedSeconds;
            if (DiffFromPrevious(i) is float d) return d * 10f + flaggedSeconds * 0.01f; // 差が同じなら、直すところの長いほう
            return flaggedSeconds;
        }

        /// <summary>差を「＋0.12」「−0.34」の形にする（速くなったら −）。</summary>
        static string Signed(float value) => value > 0.005f ? $"+{value:0.00}" : value < -0.005f ? $"−{-value:0.00}" : "±0.00";

        // ---- コーナーを見つける ----

        /// <summary>出してよい速さが、前後の速い所よりこれ以上低い所をコーナーとする [m/s]（約 14km/h）。</summary>
        public const float MinCornerDrop = 4f;
        /// <summary>出してよい速さがこれより速い所はコーナーとしない [m/s]（約 180km/h。ゆるい曲がりは数えない）。</summary>
        public const float MaxApexSpeed = 50f;
        /// <summary>ヘアピンとみなす、走行ラインの半径 [m]。</summary>
        public const float HairpinRadius = 30f;
        /// <summary>S 字を見分けるときの「曲がっている」半径 [m]と、左右それぞれに要る長さ [m]。</summary>
        const float BendRadius = 150f, BendLength = 10f;

        /// <summary>
        /// コースのコーナーを、スタートラインから順に見つける。
        ///
        /// 見つけ方: 走行ライン（RacingLine）の「出してよい速さ」は、コーナーの手前で下がり、いちばんきつい所で一番低くなる。
        /// その「谷」のうち、前後の速い所より MinCornerDrop 以上低いものをコーナーとする（山の高さ＝「突き出し方」で数える）。
        /// 谷と谷が近くて、間の速さがあまり上がらない（S 字・続けて曲がる所）は、1 つのコーナーにまとまる。
        /// 区切りは、谷と谷の間の「いちばん速い所の終わり」（次のコーナーのブレーキを始める所）。
        /// </summary>
        /// <param name="startDistance">スタートラインのコース上の位置 [m]</param>
        /// <param name="runLength">1 周（峠はゴールまで）の距離 [m]</param>
        public static List<CornerInfo> FindCorners(RacingLine line, float startDistance, float runLength, int sectors)
        {
            var result = new List<CornerInfo>();
            TrackPath path = line.path;
            float step = Mathf.Max(0.5f, path.spacing);
            int n = Mathf.Max(2, Mathf.CeilToInt(runLength / step) + 1);
            var v = new float[n];
            var r = new float[n];
            var curvature = new float[n];
            for (int j = 0; j < n; j++)
            {
                float d = path.WrapDistance(startDistance + Mathf.Min(j * step, runLength));
                v[j] = line.TargetSpeedAt(d);
                int idx = path.IndexAt(d);
                r[j] = line.radius[idx];
                curvature[j] = path.frames[idx].curvature;
            }

            // 1. 谷（局所的にいちばん遅い所）のうち、突き出し方が大きいもの
            var apexes = new List<int>();
            for (int j = 0; j < n; j++)
            {
                if (v[j] > MaxApexSpeed) continue;
                // 平らな谷は、その左端だけを見る
                if (j > 0 && v[j - 1] <= v[j]) continue;
                int k = j;
                while (k + 1 < n && Mathf.Approximately(v[k + 1], v[j])) k++;
                if (k + 1 < n && v[k + 1] < v[j]) continue;
                // 左右それぞれ、もっと低い所に出会うまでの、いちばん高い速さ
                float leftMax = v[j], rightMax = v[j];
                bool leftLower = false, rightLower = false;
                for (int a = j - 1; a >= 0; a--) { if (v[a] < v[j]) { leftLower = true; break; } leftMax = Mathf.Max(leftMax, v[a]); }
                for (int b = k + 1; b < n; b++) { if (v[b] < v[j]) { rightLower = true; break; } rightMax = Mathf.Max(rightMax, v[b]); }
                // 端まで低い所が無い側は、その側の高さで決める（コースの端の谷を落とさない）
                float prominence = leftLower && rightLower ? Mathf.Min(leftMax, rightMax)
                                 : leftLower ? leftMax : rightLower ? rightMax : Mathf.Max(leftMax, rightMax);
                if (prominence - v[j] >= MinCornerDrop) apexes.Add((j + k) / 2);
            }
            if (apexes.Count == 0) return result;

            // 2. 区切り: 隣り合う谷の間の、いちばん速い所の「終わり」（次のコーナーのブレーキを始める所）
            var bounds = new List<int> { 0 };
            for (int c = 0; c + 1 < apexes.Count; c++)
            {
                int a = apexes[c], b = apexes[c + 1];
                float top = 0f;
                for (int j = a; j <= b; j++) top = Mathf.Max(top, v[j]);
                int end = a;
                for (int j = a; j <= b; j++) if (v[j] >= top - 0.5f) end = j;
                bounds.Add(end);
            }
            bounds.Add(n - 1);

            float sectorLength = runLength / Mathf.Max(1, sectors);
            for (int c = 0; c < apexes.Count; c++)
            {
                int apex = apexes[c];
                var info = new CornerInfo
                {
                    number = c + 1,
                    from = c == 0 ? 0f : bounds[c] * step,
                    to = c == apexes.Count - 1 ? runLength : bounds[c + 1] * step,
                    apex = Mathf.Min(apex * step, runLength),
                    apexSpeedKmh = v[apex] * 3.6f,
                };
                // いちばんきつい所の半径と、左右に曲がっている長さ（S 字を見分ける）
                float minR = float.MaxValue, rightLen = 0f, leftLen = 0f;
                int from = bounds[c], to = bounds[c + 1];
                for (int j = from; j <= to; j++)
                {
                    minR = Mathf.Min(minR, r[j]);
                    if (r[j] < BendRadius) { if (curvature[j] > 0f) rightLen += step; else leftLen += step; }
                }
                info.apexRadius = minR;
                bool right = curvature[apex] > 0f;
                if (rightLen >= BendLength && leftLen >= BendLength) info.shape = CornerShape.SBend;
                else if (minR < HairpinRadius) info.shape = right ? CornerShape.RightHairpin : CornerShape.LeftHairpin;
                else info.shape = right ? CornerShape.Right : CornerShape.Left;
                info.sector = Mathf.Clamp(Mathf.FloorToInt(info.apex / sectorLength) + 1, 1, Mathf.Max(1, sectors));
                result.Add(info);
            }
            return result;
        }
    }
}
