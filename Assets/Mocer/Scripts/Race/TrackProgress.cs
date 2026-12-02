using Mocer.Tracks;
using UnityEngine;

namespace Mocer.Race
{
    /// <summary>
    /// 車がコースのどこにいるかを追いかける。
    ///
    ///  ・Progress … スタートラインから、コースに沿って進んだ距離（周回すると全長ぶん増える。戻れば減る）
    ///  ・Distance … コース上の位置（曲線の始まりからの距離）
    ///  ・Lateral  … 中心線から右へのずれ（左は-）
    ///
    /// 前回の位置の近くだけを探すので、ヘアピンの反対側の道と取り違えない。
    /// </summary>
    public class TrackProgress
    {
        readonly TrackPath path;
        readonly float startDistance;

        public float Progress { get; private set; }
        public float Distance { get; private set; }
        public float Lateral { get; private set; }
        public float Vertical { get; private set; }

        /// <summary>直前の更新で、位置が大きく飛んだか（リセットやコースから大きく外れたとき）。</summary>
        public bool Jumped { get; private set; }

        public TrackProgress(TrackPath path, float startDistance)
        {
            this.path = path;
            this.startDistance = startDistance;
        }

        /// <summary>コース上の位置 trackDistance にいる状態から始める。</summary>
        public void Reset(float trackDistance)
        {
            Distance = path.WrapDistance(trackDistance);
            Progress = path.closed ? path.DeltaDistance(startDistance, Distance) : Distance - startDistance;
            Lateral = Vertical = 0f;
            Jumped = false;
        }

        /// <summary>車の位置から、コース上の場所を更新する。</summary>
        public void Update(Vector3 position)
        {
            TrackProjection p = path.Project(position, Distance, 40f);
            // 近くに見つからなければ（リセット直後など）コース全体から探す
            if (p.sqrDistance > 30f * 30f) p = path.ProjectGlobal(position);
            float delta = path.DeltaDistance(Distance, p.distance);
            Jumped = Mathf.Abs(delta) > 60f;
            Progress += delta;
            Distance = p.distance;
            Lateral = p.lateral;
            Vertical = p.vertical;
        }
    }
}
