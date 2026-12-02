using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Tracks
{
    /// <summary>コースの中心線上の1点と、その場所での向き。</summary>
    [Serializable]
    public struct TrackFrame
    {
        public Vector3 position;   // 路面の中心（路面の高さ）
        public Vector3 forward;    // 進む向き
        public Vector3 right;      // 右向き（水平）
        public Vector3 up;         // 上向き
        public float distance;     // スタート地点（曲線の始まり）からの距離 [m]
        public float curvature;    // 曲がり具合 [1/m]。+で右カーブ。カーブの半径 = 1 / |curvature|

        public Quaternion Rotation => Quaternion.LookRotation(forward, up);
    }

    /// <summary>ある位置を、コースの中心線に当てはめた結果。</summary>
    public struct TrackProjection
    {
        public float distance;      // 中心線に沿った距離 [m]
        public float lateral;       // 中心線から右へのずれ [m]（左なら-）
        public float vertical;      // 中心線から上へのずれ [m]
        public float sqrDistance;   // 中心線からの距離の2乗
    }

    /// <summary>
    /// コースの中心線。いくつかの「通る点（コントロールポイント）」を、なめらかな曲線でつないで作る。
    ///
    /// 曲線には Catmull-Rom スプライン（セントリペタル型）を使う。
    /// 必ずすべての点を通り、点の間隔がばらばらでも曲線が暴れにくいのが特長。
    /// 作った曲線を一定間隔（約2m）で区切り、各点の位置・向き・曲がり具合を前もって計算しておく。
    /// MonoBehaviour ではないので、テストから直接使える。
    /// </summary>
    public class TrackPath
    {
        public readonly bool closed;          // true なら周回コース（終点が始点につながる）
        public readonly TrackFrame[] frames;  // 一定間隔に並んだ中心線の点
        public readonly float spacing;        // 点の間隔 [m]

        /// <summary>コースの全長 [m]。</summary>
        public float Length { get; }

        public int Count => frames.Length;

        public TrackPath(IList<Vector3> controlPoints, bool closed, float targetSpacing = 2f)
        {
            if (controlPoints == null || controlPoints.Count < (closed ? 3 : 2))
                throw new ArgumentException("コースの点が足りません");
            this.closed = closed;

            // ---- 1. 曲線を細かく（0.5m程度）区切って、折れ線にする ----
            List<Vector3> dense = SampleDense(controlPoints, closed);
            var cumulative = new float[dense.Count];
            for (int i = 1; i < dense.Count; i++)
                cumulative[i] = cumulative[i - 1] + Vector3.Distance(dense[i - 1], dense[i]);
            float total = cumulative[cumulative.Length - 1];
            Length = total;

            // ---- 2. 折れ線を、等間隔の点に並べ直す ----
            int count = closed
                ? Mathf.Max(3, Mathf.RoundToInt(total / targetSpacing))
                : Mathf.Max(2, Mathf.RoundToInt(total / targetSpacing) + 1);
            spacing = closed ? total / count : total / (count - 1);
            frames = new TrackFrame[count];
            int seg = 0;
            for (int k = 0; k < count; k++)
            {
                float d = k * spacing;
                while (seg < dense.Count - 2 && cumulative[seg + 1] < d) seg++;
                float segLength = Mathf.Max(cumulative[seg + 1] - cumulative[seg], 1e-6f);
                float t = Mathf.Clamp01((d - cumulative[seg]) / segLength);
                frames[k].position = Vector3.Lerp(dense[seg], dense[seg + 1], t);
                frames[k].distance = d;
            }

            // ---- 3. 各点の向き（前・右・上）と曲がり具合 ----
            for (int k = 0; k < count; k++)
            {
                Vector3 prev = frames[Neighbor(k, -1)].position;
                Vector3 next = frames[Neighbor(k, +1)].position;
                Vector3 forward = (next - prev).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                frames[k].forward = forward;
                frames[k].right = right;
                frames[k].up = Vector3.Cross(forward, right).normalized;
            }
            for (int k = 0; k < count; k++)
            {
                int a = Neighbor(k, -1), b = Neighbor(k, +1);
                Vector3 fa = Flat(frames[a].forward), fb = Flat(frames[b].forward);
                float span = (a == k || b == k) ? spacing : 2f * spacing;
                frames[k].curvature = Vector3.SignedAngle(fa, fb, Vector3.up) * Mathf.Deg2Rad / span;
            }
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-8f ? v.normalized : Vector3.forward;
        }

        /// <summary>k番目の点から offset 個となりの点の番号（周回コースは一周してつながる。そうでなければ端で止まる）。</summary>
        public int Neighbor(int k, int offset)
        {
            int i = k + offset;
            if (closed) return ((i % Count) + Count) % Count;
            return Mathf.Clamp(i, 0, Count - 1);
        }

        // ---- 曲線の計算 -----------------------------------------------------------

        static List<Vector3> SampleDense(IList<Vector3> p, bool closed)
        {
            int n = p.Count;
            int segments = closed ? n : n - 1;
            var result = new List<Vector3>(segments * 16);
            for (int i = 0; i < segments; i++)
            {
                Vector3 p1 = p[i];
                Vector3 p2 = p[(i + 1) % n];
                Vector3 p0 = closed ? p[(i - 1 + n) % n] : (i > 0 ? p[i - 1] : 2f * p1 - p2);
                Vector3 p3 = closed ? p[(i + 2) % n] : (i + 2 < n ? p[i + 2] : 2f * p2 - p1);
                int steps = Mathf.Max(4, Mathf.CeilToInt(Vector3.Distance(p1, p2) / 0.5f));
                for (int s = 0; s < steps; s++)
                    result.Add(CatmullRom(p0, p1, p2, p3, (float)s / steps));
            }
            result.Add(closed ? p[0] : p[n - 1]);
            return result;
        }

        /// <summary>セントリペタル型 Catmull-Rom スプライン。t=0 で p1、t=1 で p2 を通る。</summary>
        public static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t0 = 0f;
            float t1 = t0 + Mathf.Max(Mathf.Sqrt(Vector3.Distance(p0, p1)), 1e-3f);
            float t2 = t1 + Mathf.Max(Mathf.Sqrt(Vector3.Distance(p1, p2)), 1e-3f);
            float t3 = t2 + Mathf.Max(Mathf.Sqrt(Vector3.Distance(p2, p3)), 1e-3f);
            float tt = Mathf.Lerp(t1, t2, t);

            Vector3 a1 = (t1 - tt) / (t1 - t0) * p0 + (tt - t0) / (t1 - t0) * p1;
            Vector3 a2 = (t2 - tt) / (t2 - t1) * p1 + (tt - t1) / (t2 - t1) * p2;
            Vector3 a3 = (t3 - tt) / (t3 - t2) * p2 + (tt - t2) / (t3 - t2) * p3;
            Vector3 b1 = (t2 - tt) / (t2 - t0) * a1 + (tt - t0) / (t2 - t0) * a2;
            Vector3 b2 = (t3 - tt) / (t3 - t1) * a2 + (tt - t1) / (t3 - t1) * a3;
            return (t2 - tt) / (t2 - t1) * b1 + (tt - t1) / (t2 - t1) * b2;
        }

        // ---- 距離での取り出し --------------------------------------------------------

        /// <summary>距離を、コースの範囲に収める（周回コースは一周して戻る。そうでなければ端で止める）。</summary>
        public float WrapDistance(float distance)
        {
            return closed ? Mathf.Repeat(distance, Length) : Mathf.Clamp(distance, 0f, Length);
        }

        /// <summary>from から to まで、コースに沿って何m進んだか（周回コースでは近いほうの向きで測る。戻ると-）。</summary>
        public float DeltaDistance(float from, float to)
        {
            if (!closed) return to - from;
            return Mathf.Repeat(to - from + Length * 0.5f, Length) - Length * 0.5f;
        }

        /// <summary>指定した距離の位置と向き（点と点の間はなめらかにつなぐ）。</summary>
        public TrackFrame Evaluate(float distance)
        {
            float d = WrapDistance(distance);
            float f = d / spacing;
            int i = Mathf.FloorToInt(f);
            float t = f - i;
            int j;
            if (closed)
            {
                i = ((i % Count) + Count) % Count;
                j = (i + 1) % Count;
            }
            else
            {
                if (i >= Count - 1) { i = Count - 2; t = 1f; }
                j = i + 1;
            }
            TrackFrame a = frames[i], b = frames[j];
            return new TrackFrame
            {
                position = Vector3.Lerp(a.position, b.position, t),
                forward = Vector3.Slerp(a.forward, b.forward, t).normalized,
                right = Vector3.Slerp(a.right, b.right, t).normalized,
                up = Vector3.Slerp(a.up, b.up, t).normalized,
                distance = d,
                curvature = Mathf.Lerp(a.curvature, b.curvature, t)
            };
        }

        /// <summary>指定した距離の、点の番号（切り捨て）。</summary>
        public int IndexAt(float distance)
        {
            int i = Mathf.FloorToInt(WrapDistance(distance) / spacing);
            return closed ? ((i % Count) + Count) % Count : Mathf.Clamp(i, 0, Count - 1);
        }

        // ---- 位置からコース上の場所を探す ------------------------------------------------

        /// <summary>
        /// ある位置が、コースのどこにいるかを求める。
        /// hintDistance の前後 window [m] の範囲だけ探す（ヘアピンの反対側の道と取り違えないため）。
        /// </summary>
        public TrackProjection Project(Vector3 position, float hintDistance, float window)
        {
            int center = IndexAt(hintDistance);
            int w = Mathf.CeilToInt(window / spacing);
            return ProjectRange(position, center - w, center + w);
        }

        /// <summary>コース全体から一番近い場所を探す（場所が分からなくなったとき用）。</summary>
        public TrackProjection ProjectGlobal(Vector3 position)
        {
            return ProjectRange(position, 0, Count - 1);
        }

        TrackProjection ProjectRange(Vector3 p, int from, int to)
        {
            var best = new TrackProjection { sqrDistance = float.MaxValue };
            for (int k = from; k <= to; k++)
            {
                int i, j;
                if (closed)
                {
                    i = ((k % Count) + Count) % Count;
                    j = (i + 1) % Count;
                }
                else
                {
                    if (k < 0 || k >= Count - 1) continue;
                    i = k;
                    j = k + 1;
                }
                Vector3 a = frames[i].position, b = frames[j].position;
                Vector3 ab = b - a;
                float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                Vector3 q = a + ab * t;
                float d2 = (p - q).sqrMagnitude;
                if (d2 >= best.sqrDistance) continue;
                Vector3 right = Vector3.Lerp(frames[i].right, frames[j].right, t).normalized;
                Vector3 up = Vector3.Lerp(frames[i].up, frames[j].up, t).normalized;
                best.sqrDistance = d2;
                best.distance = WrapDistance(frames[i].distance + t * spacing);
                best.lateral = Vector3.Dot(p - q, right);
                best.vertical = Vector3.Dot(p - q, up);
            }
            return best;
        }

        /// <summary>一番きついカーブの半径 [m]（設計の確認用）。</summary>
        public float MinRadius()
        {
            float max = 0f;
            foreach (TrackFrame f in frames) max = Mathf.Max(max, Mathf.Abs(f.curvature));
            return max > 1e-6f ? 1f / max : float.PositiveInfinity;
        }
    }
}
