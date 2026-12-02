using UnityEngine;

namespace Mocer.Core
{
    /// <summary>
    /// 画面の更新回数を、モニターのリフレッシュレート（ふつうは1秒に60回）に合わせる（垂直同期）。
    /// 合わせないと、パソコンが1秒に何千回も描こうとして、熱くなったりファンが回ったりする。
    /// 車の物理は画面とは別に、いつも1秒に100回で計算しているので、挙動は変わらない。
    /// </summary>
    public static class FrameRate
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Apply()
        {
            if (Application.isBatchMode) return; // 画面を出さない起動（テスト・自動確認）では関係ない
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = -1;
        }
    }
}
