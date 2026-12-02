using UnityEngine;

namespace Mocer.Race
{
    public enum TimingPhase
    {
        /// <summary>スタートラインを越えるのを待っている。</summary>
        WaitingForStart,
        /// <summary>計測中。</summary>
        Running,
        /// <summary>ゴールした（峠）。</summary>
        Finished
    }

    public enum TimingEvent { None, Started, Sector, Lap, Finished }

    /// <summary>
    /// タイム計測。車がコースに沿ってどれだけ進んだか（進んだ距離）から、スタート・区間・周回・ゴールを判定する。
    ///
    /// 「進んだ距離」はスタートラインを0とした、コースに沿った距離。スタート前はマイナス。
    /// 周回コースでは1周ごとに全長ぶん増えていく（戻れば減る）。
    /// ラインを越えた瞬間の時刻は、前後の位置から割り出す（1/100秒刻みより細かく測れる）。
    /// MonoBehaviour ではないので、テストから直接使える。
    /// </summary>
    public class LapTimer
    {
        readonly bool loop;
        readonly float runLength;
        readonly int sectors;

        public TimingPhase Phase { get; private set; }

        /// <summary>いまの周（峠ならスタートから）の経過時間 [秒]。</summary>
        public float Time { get; private set; }

        /// <summary>いま何周目か（1から）。</summary>
        public int Lap { get; private set; }

        /// <summary>この周のタイムが有効か（コースアウトなどで無効になる）。</summary>
        public bool LapValid { get; private set; } = true;

        /// <summary>無効になった理由。</summary>
        public string InvalidReason { get; private set; } = "";

        public float? BestLap { get; private set; }
        public float? LastLap { get; private set; }
        public bool LastLapValid { get; private set; }

        /// <summary>直前に通過した区間の、ベストとの差 [秒]（ベストが無ければ null）。</summary>
        public float? LastSplitDelta { get; private set; }

        /// <summary>直前に通過した区間の番号（1から）。</summary>
        public int LastSplitIndex { get; private set; }

        readonly float[] currentSplits;
        float[] bestSplits;
        int nextSector;
        float lapStartProgress;

        public LapTimer(bool loop, float runLength, int sectors = 3)
        {
            this.loop = loop;
            this.runLength = Mathf.Max(runLength, 1f);
            this.sectors = Mathf.Max(1, sectors);
            currentSplits = new float[this.sectors];
            Reset();
        }

        /// <summary>計測を最初からやり直す（ベストタイムは残す）。</summary>
        public void Reset()
        {
            Phase = TimingPhase.WaitingForStart;
            Time = 0f;
            Lap = 0;
            LapValid = true;
            InvalidReason = "";
            LastSplitDelta = null;
            LastSplitIndex = 0;
            nextSector = 1;
            lapStartProgress = 0f;
        }

        /// <summary>この周のタイムを無効にする。</summary>
        public void Invalidate(string reason)
        {
            if (Phase != TimingPhase.Running || !LapValid) return;
            LapValid = false;
            InvalidReason = reason;
        }

        /// <summary>
        /// 1ステップぶん進める。
        /// </summary>
        /// <param name="previousProgress">前のステップの進んだ距離 [m]</param>
        /// <param name="progress">いまの進んだ距離 [m]</param>
        /// <param name="dt">ステップの長さ [秒]</param>
        public TimingEvent Update(float previousProgress, float progress, float dt)
        {
            switch (Phase)
            {
                case TimingPhase.WaitingForStart:
                    if (previousProgress < 0f && progress >= 0f)
                    {
                        Phase = TimingPhase.Running;
                        Lap = 1;
                        LapValid = true;
                        InvalidReason = "";
                        lapStartProgress = 0f;
                        nextSector = 1;
                        // ラインを越えてから、このステップの終わりまでの時間
                        Time = dt * Fraction(previousProgress, progress, 0f);
                        return TimingEvent.Started;
                    }
                    return TimingEvent.None;

                case TimingPhase.Running:
                {
                    Time += dt;
                    TimingEvent result = TimingEvent.None;
                    float lapPosition = progress - lapStartProgress;

                    // 区間の通過
                    while (nextSector < sectors && lapPosition >= runLength * nextSector / sectors)
                    {
                        float line = lapStartProgress + runLength * nextSector / sectors;
                        float split = Time - dt * Fraction(previousProgress, progress, line);
                        RecordSplit(nextSector - 1, split);
                        nextSector++;
                        result = TimingEvent.Sector;
                    }

                    // 1周（またはゴール）
                    if (lapPosition >= runLength)
                    {
                        float line = lapStartProgress + runLength;
                        float after = dt * Fraction(previousProgress, progress, line); // ラインを越えてからの時間
                        float lapTime = Time - after;
                        RecordSplit(sectors - 1, lapTime);
                        CompleteLap(lapTime);
                        if (loop)
                        {
                            Lap++;
                            lapStartProgress = line;
                            Time = after;
                            nextSector = 1;
                            LapValid = true;
                            InvalidReason = "";
                            return TimingEvent.Lap;
                        }
                        Phase = TimingPhase.Finished;
                        Time = lapTime;
                        return TimingEvent.Finished;
                    }
                    return result;
                }

                default:
                    return TimingEvent.None;
            }
        }

        /// <summary>ステップのうち、line を越えてから終わりまでの割合 0〜1。</summary>
        static float Fraction(float previous, float current, float line)
        {
            float travelled = current - previous;
            if (travelled <= 1e-6f) return 0f;
            return Mathf.Clamp01((current - line) / travelled);
        }

        void RecordSplit(int index, float split)
        {
            currentSplits[index] = split;
            LastSplitIndex = index + 1;
            LastSplitDelta = bestSplits != null && LapValid ? split - bestSplits[index] : (float?)null;
        }

        void CompleteLap(float lapTime)
        {
            LastLap = lapTime;
            LastLapValid = LapValid;
            if (!LapValid) return;
            if (BestLap == null || lapTime < BestLap.Value)
            {
                BestLap = lapTime;
                bestSplits = (float[])currentSplits.Clone();
            }
        }

        /// <summary>時間を「1:23.456」の形の文字にする。</summary>
        public static string Format(float seconds)
        {
            if (seconds < 0f) seconds = 0f;
            int minutes = Mathf.FloorToInt(seconds / 60f);
            float rest = seconds - minutes * 60f;
            return $"{minutes}:{rest:00.000}";
        }
    }
}
