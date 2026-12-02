using UnityEngine;

namespace Mocer.Environment
{
    /// <summary>
    /// 路面の種類。地面のコライダーが付いたオブジェクトに付けると、
    /// その上を走るタイヤのグリップや、水のたまりやすさが変わる。
    /// 付いていない地面はアスファルト(グリップ1.0)として扱う。
    /// </summary>
    public class TrackSurface : MonoBehaviour
    {
        [Tooltip("グリップ倍率。アスファルト=1.0 / 縁石=0.9 / 芝=0.6 / 砂=0.5 が目安")]
        public float grip = 1f;

        [Tooltip("雨のとき水のたまりやすさ。1=普通 / 2=くぼみ（水たまりになりやすい）/ 0=水がたまらない")]
        public float waterFactor = 1f;
    }
}
