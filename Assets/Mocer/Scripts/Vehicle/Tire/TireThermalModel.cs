using System;
using UnityEngine;

namespace Mocer.Vehicle
{
    /// <summary>
    /// タイヤ1本の「いまの状態」。走るにつれて変わっていく値。
    /// レースをまたいで引き継げるよう、保存できる形（Serializable）にしてある。
    /// </summary>
    [Serializable]
    public struct TireState
    {
        [Tooltip("摩耗 0=新品 〜 1=使い切り")]
        [Range(0f, 1f)] public float wear;

        [Tooltip("タイヤ表面の温度（℃）")]
        public float temperature;
    }

    /// <summary>
    /// タイヤの温度と摩耗の進み方を計算する。
    ///
    /// 温度:
    ///   タイヤは路面をこすると（滑ると）摩擦で熱くなる。転がるだけでもゴムの変形で少し温まる。
    ///   一方、周りの空気との温度差に比例して冷える。速く走るほど風でよく冷える。
    ///   この「入ってくる熱」と「逃げる熱」の差で温度が上下する。
    ///
    /// 摩耗:
    ///   ゴムは滑った分だけ削れる。「滑りで使ったエネルギー」に比例して減っていく。
    ///   ドリフトのように大きく滑らせると一気に減り、熱くなりすぎるとさらに減りが早くなる。
    ///
    /// MonoBehaviour ではない純粋な計算なので、テストから直接呼んで検証できる。
    /// </summary>
    public static class TireThermalModel
    {
        /// <summary>
        /// 状態を dt 秒ぶん進める。
        /// </summary>
        /// <param name="p">タイヤの性質</param>
        /// <param name="state">温度と摩耗（この値が書き換わる）</param>
        /// <param name="slidePower">滑りで発生している熱 [W]（= 力 × 滑っている速さ）</param>
        /// <param name="load">タイヤにかかる荷重 [N]</param>
        /// <param name="speed">タイヤが転がっている速さ [m/s]</param>
        /// <param name="ambient">気温（℃）</param>
        /// <param name="wetness">路面の濡れ具合 0〜1（濡れているとよく冷える）</param>
        /// <param name="dt">経過時間 [s]</param>
        /// <param name="wearScale">摩耗の速さの倍率（1=標準、0=減らない）</param>
        public static void Step(TireParams p, ref TireState state, float slidePower, float load, float speed,
                                float ambient, float wetness, float dt, float wearScale = 1f)
        {
            slidePower = Mathf.Max(0f, slidePower);
            speed = Mathf.Abs(speed);

            // ---- 温度 ----
            // 入る熱: 滑りの摩擦熱の一部 + 転がり抵抗の熱（ゴムが変形を繰り返すことで出る熱）
            float heatIn = p.slipHeatFraction * slidePower + p.rollingResistance * Mathf.Max(0f, load) * speed;
            // 逃げる熱: 気温との差に比例。走行風と、濡れた路面の水でよく冷える
            float cooling = (p.coolingBase + p.coolingPerSpeed * speed) * (1f + 1.5f * Mathf.Clamp01(wetness));
            float heatOut = cooling * (state.temperature - ambient);
            state.temperature += (heatIn - heatOut) / Mathf.Max(p.heatCapacity, 1f) * dt;

            // ---- 摩耗 ----
            if (wearScale > 0f && p.wearEnergy > 0f)
            {
                float wearRate = slidePower / p.wearEnergy * OverheatWearFactor(p, state.temperature);
                state.wear = Mathf.Clamp01(state.wear + wearRate * wearScale * dt);
            }
        }

        /// <summary>
        /// 熱くなりすぎたタイヤは、ゴムが柔らかくなって削れやすくなる。その倍率（適温までは1）。
        /// </summary>
        public static float OverheatWearFactor(TireParams p, float temperature)
        {
            float over = (temperature - (p.optimalTemperature + p.temperatureWindow * 0.5f)) / Mathf.Max(p.temperatureWindow, 1f);
            return 1f + 2f * Mathf.Max(0f, over);
        }

        /// <summary>
        /// その走り方を続けたときに落ち着く温度（℃）。調整やテストの目安に使う。
        /// </summary>
        public static float EquilibriumTemperature(TireParams p, float slidePower, float load, float speed, float ambient, float wetness = 0f)
        {
            speed = Mathf.Abs(speed);
            float heatIn = p.slipHeatFraction * Mathf.Max(0f, slidePower) + p.rollingResistance * Mathf.Max(0f, load) * speed;
            float cooling = (p.coolingBase + p.coolingPerSpeed * speed) * (1f + 1.5f * Mathf.Clamp01(wetness));
            return ambient + heatIn / Mathf.Max(cooling, 0.01f);
        }
    }
}
