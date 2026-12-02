using UnityEngine;

namespace Mocer.Tracks
{
    /// <summary>
    /// シーンに置かれたコース。設計図（TrackDefinition）を持ち、そこから中心線（TrackPath）を作る。
    /// タイム計測や、リセット位置の計算が、ここから中心線を受け取って使う。
    /// </summary>
    public class TrackRuntime : MonoBehaviour
    {
        public TrackDefinition definition = new TrackDefinition();

        TrackPath path;

        /// <summary>中心線（初めて使うときに作る）。</summary>
        public TrackPath Path
        {
            get
            {
                if (path == null) path = new TrackPath(definition.controlPoints, definition.closed, definition.sampleSpacing);
                return path;
            }
        }

        void OnDrawGizmos()
        {
            // シーンビューに中心線を黄色の線で描く（コースの形の確認用）
            if (definition == null || definition.controlPoints == null || definition.controlPoints.Count < 2) return;
            Gizmos.color = Color.yellow;
            TrackPath p = Path;
            for (int i = 0; i < p.Count - (p.closed ? 0 : 1); i++)
                Gizmos.DrawLine(p.frames[i].position + Vector3.up * 0.3f, p.frames[p.Neighbor(i, 1)].position + Vector3.up * 0.3f);
        }
    }
}
