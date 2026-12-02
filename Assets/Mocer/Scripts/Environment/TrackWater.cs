using System;
using UnityEngine;

namespace Mocer.Environment
{
    /// <summary>路面の水の増え方・乾き方の設定。</summary>
    [Serializable]
    public class TrackWaterParams
    {
        [Tooltip("大雨のとき、乾いた路面がほぼ濡れるまでの時間の目安 [秒]。小雨だと2倍ほどかかる")]
        public float wetTime = 25f;

        [Tooltip("大雨のとき、路面に水がたまっていく速さ [mm/秒]")]
        public float maxRainInflow = 0.1f;

        [Tooltip("これより弱い雨では水たまりはできない（路面が濡れるだけ）")]
        [Range(0f, 1f)] public float puddleRainThreshold = 0.3f;

        [Tooltip("たまった水が排水されて減っていく時間の目安 [秒]")]
        public float drainTime = 30f;

        [Tooltip("晴れた昼・25℃くらいで、濡れた路面が乾くまでの時間 [秒]。\n実際は何十分もかかるが、ゲームでは変化が分かるよう短くしている")]
        public float dryTime = 90f;

        [Tooltip("この深さ [mm] 以上の水があれば、路面は完全に濡れている扱いにする")]
        public float fullyWetDepth = 0.5f;
    }

    /// <summary>いまの路面の水の状態。</summary>
    [Serializable]
    public struct TrackWaterState
    {
        [Tooltip("路面の濡れ具合 0=乾燥 〜 1=完全に濡れている")]
        [Range(0f, 1f)] public float wetness;

        [Tooltip("路面にたまった水の深さ [mm]。深いと高速でハイドロプレーニングが起きる")]
        public float waterDepthMm;
    }

    /// <summary>
    /// 路面の濡れ具合と水の深さの変化を計算する。
    ///
    ///  ・雨が降ると、路面は少し遅れて濡れていく（強い雨ほど速い）。
    ///  ・強い雨では水がたまり始め、排水とつり合う深さで落ち着く（大雨で約3mm）。
    ///  ・雨が止むと、まず水が引き、そのあと日差しと気温に応じて乾いていく。
    ///
    /// MonoBehaviour ではない純粋な計算なので、テストから直接呼んで検証できる。
    /// </summary>
    public static class TrackWaterModel
    {
        public static void Step(ref TrackWaterState s, TrackWaterParams p, float rain, float dampness, float dryingFactor, float dt)
        {
            rain = Mathf.Clamp01(rain);

            // ---- 水の深さ: 雨で増え、排水で減る ----
            float inflow = p.maxRainInflow * Mathf.Clamp01((rain - p.puddleRainThreshold) / Mathf.Max(1f - p.puddleRainThreshold, 0.01f));
            s.waterDepthMm += (inflow - s.waterDepthMm / Mathf.Max(p.drainTime, 0.1f)) * dt;
            if (s.waterDepthMm < 0.005f && inflow <= 0f) s.waterDepthMm = 0f;
            s.waterDepthMm = Mathf.Max(0f, s.waterDepthMm);

            // ---- 濡れ具合: 雨が降っていれば濡れていき、止めば乾いていく ----
            if (rain > 0.01f)
            {
                float rate = (0.3f + 0.7f * rain) / Mathf.Max(p.wetTime, 0.1f);
                s.wetness += (1f - s.wetness) * (1f - Mathf.Exp(-rate * dt));
            }
            else
            {
                s.wetness -= dt * Mathf.Max(dryingFactor, 0f) / Mathf.Max(p.dryTime, 0.1f);
            }

            // 水がたまっている間は乾かない。湿り気（霧など）より乾くこともない
            s.wetness = Mathf.Clamp01(Mathf.Max(s.wetness, dampness, s.waterDepthMm / Mathf.Max(p.fullyWetDepth, 0.01f)));
        }

        /// <summary>
        /// 路面の乾きやすさ（1=晴れた昼・25℃くらい）。日差しが強く気温が高いほど速く乾く。
        /// </summary>
        /// <param name="sunlight">日差しの強さ 0〜1</param>
        /// <param name="temperature">気温（℃）</param>
        public static float DryingFactor(float sunlight, float temperature)
        {
            return (0.4f + 0.6f * Mathf.Clamp01(sunlight)) * Mathf.Lerp(0.6f, 1.4f, Mathf.InverseLerp(5f, 35f, temperature));
        }

        /// <summary>その雨が降り続けたときに落ち着く水の深さ [mm]。</summary>
        public static float EquilibriumDepth(TrackWaterParams p, float rain)
        {
            float inflow = p.maxRainInflow * Mathf.Clamp01((Mathf.Clamp01(rain) - p.puddleRainThreshold) / Mathf.Max(1f - p.puddleRainThreshold, 0.01f));
            return inflow * p.drainTime;
        }

        /// <summary>その天気がずっと続いたときの路面の状態（レースを最初からその天気で始めるときに使う）。</summary>
        public static TrackWaterState Equilibrium(TrackWaterParams p, float rain, float dampness)
        {
            float depth = EquilibriumDepth(p, rain);
            float wetness = rain > 0.01f ? 1f : Mathf.Clamp01(dampness);
            return new TrackWaterState { wetness = Mathf.Max(wetness, Mathf.Clamp01(depth / Mathf.Max(p.fullyWetDepth, 0.01f))), waterDepthMm = depth };
        }
    }
}
