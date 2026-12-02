using UnityEngine;

namespace Mocer.Race
{
    public enum DriftEvent { None, ChainStarted, Transition, ChainBanked, ChainFailed }

    /// <summary>
    /// ドリフトの採点。
    ///
    ///  ・ドリフト中（車の向きと進む向きのズレが12度以上、時速25km以上）は、点数がどんどん入る。
    ///    35〜50度くらいの角度と、速い速度ほど1秒あたりの点数が高い。
    ///  ・途切れずに続けたドリフトは「連続（チェーン）」になり、倍率が上がっていく。
    ///    続けた時間で少しずつ、左右に振り返す（切り返す）たびに大きく上がる（最大5倍）。
    ///  ・ドリフトをやめて少し（1.2秒）たつと、連続分 × 倍率 が合計点に入る（確定）。
    ///  ・確定する前に壁に当たる・スピンする・コースアウトすると、その連続分は0点になる。
    /// MonoBehaviour ではないので、テストから直接使える。
    /// </summary>
    public class DriftScorer
    {
        public float minAngleDeg = 12f;
        public float minSpeedKmh = 25f;
        public float spinAngleDeg = 100f;
        public float chainGraceSeconds = 1.2f;
        public float pointsPerSecond = 1000f;
        public float maxMultiplier = 5f;

        /// <summary>確定した合計点。</summary>
        public long Total { get; private set; }

        /// <summary>いまの連続で貯まっている点（倍率をかける前）。</summary>
        public float ChainPoints { get; private set; }

        /// <summary>いまの連続の倍率。</summary>
        public float Multiplier { get; private set; } = 1f;

        /// <summary>いま連続が続いているか（ドリフトしている、または途切れてから少しの間）。</summary>
        public bool ChainActive { get; private set; }

        /// <summary>いまドリフトしているか。</summary>
        public bool Drifting { get; private set; }

        /// <summary>直前に確定した点（倍率込み）。</summary>
        public long LastBanked { get; private set; }

        /// <summary>直前に失敗した理由。</summary>
        public string LastFailReason { get; private set; } = "";

        /// <summary>一番長く続いた連続の点（倍率込み）。</summary>
        public long BestChain { get; private set; }

        float graceTimer;
        int lastSign;

        public void Reset()
        {
            Total = 0;
            ChainPoints = 0f;
            Multiplier = 1f;
            ChainActive = Drifting = false;
            LastBanked = 0;
            LastFailReason = "";
            BestChain = 0;
            graceTimer = 0f;
            lastSign = 0;
        }

        /// <summary>
        /// 1ステップぶん進める。
        /// </summary>
        /// <param name="angleDeg">ドリフト角 [度]（左右の向きで符号が変わる）</param>
        /// <param name="speedKmh">速度 [km/h]</param>
        /// <param name="offTrack">コースの外にいるか</param>
        /// <param name="wallHit">このステップで壁に当たったか</param>
        /// <param name="advancing">コースに沿って前へ進んでいるか（その場でぐるぐる回るだけでは点数が入らないように）</param>
        public DriftEvent Update(float dt, float angleDeg, float speedKmh, bool offTrack, bool wallHit, bool advancing = true)
        {
            float angle = Mathf.Abs(angleDeg);

            // ---- 失敗 ----
            if (ChainActive)
            {
                string reason = wallHit ? "壁に接触" : offTrack ? "コースアウト" : angle >= spinAngleDeg && speedKmh > 10f ? "スピン" : null;
                if (reason != null)
                {
                    ChainPoints = 0f;
                    Multiplier = 1f;
                    ChainActive = Drifting = false;
                    LastFailReason = reason;
                    return DriftEvent.ChainFailed;
                }
            }

            Drifting = angle >= minAngleDeg && angle < spinAngleDeg && speedKmh >= minSpeedKmh && !offTrack && advancing;
            DriftEvent result = DriftEvent.None;

            if (Drifting)
            {
                int sign = angleDeg >= 0f ? 1 : -1;
                if (!ChainActive)
                {
                    ChainActive = true;
                    ChainPoints = 0f;
                    Multiplier = 1f;
                    result = DriftEvent.ChainStarted;
                }
                else if (sign != lastSign)
                {
                    // 振り返し: 反対向きのドリフトへつないだ
                    Multiplier = Mathf.Min(maxMultiplier, Multiplier + 0.5f);
                    result = DriftEvent.Transition;
                }
                lastSign = sign;
                graceTimer = 0f;
                Multiplier = Mathf.Min(maxMultiplier, Multiplier + 0.1f * dt);
                ChainPoints += pointsPerSecond * AngleFactor(angle) * SpeedFactor(speedKmh) * dt;
            }
            else if (ChainActive)
            {
                graceTimer += dt;
                if (graceTimer > chainGraceSeconds) return Bank();
            }
            return result;
        }

        /// <summary>走り終わったとき、続いている連続分を確定させる。</summary>
        public void Finish()
        {
            if (ChainActive) Bank();
        }

        DriftEvent Bank()
        {
            long points = Mathf.RoundToInt(ChainPoints * Multiplier);
            Total += points;
            LastBanked = points;
            if (points > BestChain) BestChain = points;
            ChainPoints = 0f;
            Multiplier = 1f;
            ChainActive = Drifting = false;
            return DriftEvent.ChainBanked;
        }

        /// <summary>角度による点数の倍率。12度から上がり始め、35〜50度で最大、80度に向かって半分まで下がる。</summary>
        public float AngleFactor(float angle)
        {
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(minAngleDeg, 35f, angle));
            float fall = 1f - 0.5f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(50f, 80f, angle));
            return rise * fall;
        }

        /// <summary>速度による点数の倍率。80km/hで1、速いほど高い（最大2）。</summary>
        public static float SpeedFactor(float speedKmh)
        {
            return Mathf.Min(2f, Mathf.Pow(Mathf.Max(speedKmh, 0f) / 80f, 1.2f));
        }

        /// <summary>いまの連続を確定させたら何点になるか（表示用）。</summary>
        public long PendingPoints => ChainActive ? Mathf.RoundToInt(ChainPoints * Multiplier) : 0;
    }
}
