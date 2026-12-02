using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Tracks
{
    /// <summary>
    /// 「この地点の近くに道はあるか」を素早く調べるための索引。
    /// 地面を方眼（マス目）に区切り、それぞれのマスに入っている中心線の点を覚えておく。
    /// 地形の高さを決めたり、木を道から離して置いたりするときに使う。
    /// </summary>
    public class TrackSpatialIndex
    {
        readonly TrackPath path;
        readonly float cellSize;
        readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();

        public TrackSpatialIndex(TrackPath path, float cellSize = 20f)
        {
            this.path = path;
            this.cellSize = cellSize;
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 p = path.frames[i].position;
                long key = Key(Mathf.FloorToInt(p.x / cellSize), Mathf.FloorToInt(p.z / cellSize));
                if (!cells.TryGetValue(key, out List<int> list)) cells[key] = list = new List<int>();
                list.Add(i);
            }
        }

        static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        /// <summary>
        /// 半径 radius [m] 以内にある中心線の点について、callback(点の番号, 水平距離の2乗) を呼ぶ。
        /// </summary>
        public void ForEachNear(float x, float z, float radius, System.Action<int, float> callback)
        {
            int r = Mathf.CeilToInt(radius / cellSize);
            int cx = Mathf.FloorToInt(x / cellSize), cz = Mathf.FloorToInt(z / cellSize);
            float r2 = radius * radius;
            for (int dz = -r; dz <= r; dz++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (!cells.TryGetValue(Key(cx + dx, cz + dz), out List<int> list)) continue;
                    foreach (int i in list)
                    {
                        Vector3 p = path.frames[i].position;
                        float d2 = (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z);
                        if (d2 <= r2) callback(i, d2);
                    }
                }
            }
        }

        /// <summary>水平方向で一番近い中心線の点までの距離 [m]（radius 以内に無ければ無限大）。</summary>
        public float NearestDistance(float x, float z, float radius, out int index)
        {
            float best = float.PositiveInfinity;
            int bestIndex = -1;
            ForEachNear(x, z, radius, (i, d2) =>
            {
                if (d2 < best) { best = d2; bestIndex = i; }
            });
            index = bestIndex;
            return bestIndex >= 0 ? Mathf.Sqrt(best) : float.PositiveInfinity;
        }
    }
}
