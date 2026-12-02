using UnityEngine;
using System;

namespace Mocer.Vehicle
{
    /// <summary>
    /// ドライバー（プレイヤーまたはAI）が車に出す指示。
    /// 入力の出どころ（ゲームパッド・キーボード・AI）と車の物理を切り離すための入れ物。
    /// </summary>
    [Serializable]
    public struct DriverCommand
    {
        /// <summary>ステアリング -1(左いっぱい) 〜 +1(右いっぱい)。最大舵角に対する割合。</summary>
        public float steer;

        /// <summary>アクセル 0〜1。</summary>
        public float throttle;

        /// <summary>ブレーキ 0〜1。</summary>
        public float brake;

        /// <summary>サイドブレーキ 0〜1（後輪だけに効く）。</summary>
        public float handbrake;

        /// <summary>クラッチペダル 0(つながっている) 〜 1(切っている)。</summary>
        public float clutch;

        /// <summary>
        /// 止まる（止まっている）ための操作。走っている間はブレーキ、ほぼ止まったらサイドブレーキで止めておく。
        /// 止まったままブレーキを踏み続けると、ATがバックに入って後ろへ走り出してしまうため。
        /// </summary>
        /// <param name="forwardSpeed">前向きの速さ [m/s]</param>
        /// <param name="brakeAmount">走っている間のブレーキの強さ</param>
        public static DriverCommand Stop(float forwardSpeed, float brakeAmount = 1f)
        {
            return Mathf.Abs(forwardSpeed) > 1.5f
                ? new DriverCommand { brake = brakeAmount }
                : new DriverCommand { handbrake = 1f };
        }
    }
}
