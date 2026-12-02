using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Tracks
{
    /// <summary>
    /// コースの周りの地形（山や野原）の高さを計算する。
    ///
    ///  ・道の真下とすぐ外側は、路面より少し低くする（地面が路面を突き抜けないように）。
    ///  ・道から離れると、周りの道の高さをなめらかにつないだ斜面になる
    ///    （峠なら、上の道と下の道の間が山の斜面になる）。
    ///  ・さらに遠くは、全体の傾き（山の斜面）に起伏を加えた地形にする。
    /// </summary>
    public static class TrackTerrain
    {
        /// <summary>地形は、コースの範囲より周りにこれだけ広く作る [m]。</summary>
        public const float Margin = 220f;

        /// <summary>地形の範囲（南西の角と大きさ）。コースの範囲 + 周り Margin。</summary>
        public static void Extent(TrackPath path, out Vector2 origin, out Vector2 size)
        {
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            foreach (TrackFrame f in path.frames)
            {
                min = Vector2.Min(min, new Vector2(f.position.x, f.position.z));
                max = Vector2.Max(max, new Vector2(f.position.x, f.position.z));
            }
            origin = min - Vector2.one * Margin;
            size = max - min + Vector2.one * Margin * 2f;
        }

        /// <summary>
        /// 地形の1辺の点の数（Unity の地形は 2のべき乗+1 の数しか使えない）。
        /// 峠は約3.5kmに延ばして範囲が約1.7km四方に広がったので、点の間隔が約1.7mになるよう 1025 にした
        /// （513 のままだと約3m間隔になり、道ぞいの地面が粗くなる）。
        /// </summary>
        public static int ResolutionFor(TrackDefinition def) => def.kind == TrackKind.Touge ? 1025 : 513;

        /// <summary>
        /// 地形の高さ [m] を、方眼状に計算する。結果は [z方向の番号, x方向の番号] の2次元配列。
        /// </summary>
        /// <param name="origin">地形の南西の角（x, z）</param>
        /// <param name="size">地形の大きさ（x, z）[m]</param>
        /// <param name="resolution">1辺の点の数</param>
        public static float[,] ComputeHeights(TrackPath path, TrackDefinition def, TrackSpatialIndex index,
                                              Vector2 origin, Vector2 size, int resolution)
        {
            var heights = new float[resolution, resolution];
            FarPlane far = FarPlane.Fit(path, def);
            var landmarks = new Landmarks(path, def);
            for (int zi = 0; zi < resolution; zi++)
            {
                float z = origin.y + size.y * zi / (resolution - 1);
                for (int xi = 0; xi < resolution; xi++)
                {
                    float x = origin.x + size.x * xi / (resolution - 1);
                    heights[zi, xi] = HeightAt(path, def, index, far, x, z, landmarks);
                }
            }
            return heights;
        }

        // ---- 名所に合わせた地形（橋の下の谷・展望台の広場） ----------------------------

        /// <summary>橋の下の谷の深さ（路面から谷底まで）[m]。</summary>
        public const float BridgeValleyDepth = 20f;

        /// <summary>谷が、橋から横（川の流れる向き）へ続く長さ。これより先はふつうの地形に戻る [m]。</summary>
        const float ValleyReach = 260f;

        /// <summary>展望台の広場の奥行き（ガードレールの外から）[m]。</summary>
        public const float ViewpointDepth = 18f;

        /// <summary>橋の下の谷の形（まっすぐな橋の両端を結ぶ線が基準）。</summary>
        public struct Valley
        {
            public Vector2 start;   // 橋の始まりの位置 (x, z)
            public Vector2 along;   // 橋の向き（長さ1）
            public Vector2 across;  // 橋と直角の向き（川の流れる向き、長さ1）
            public float length;    // 橋の長さ [m]
            public float topY;      // 橋の両端の地面の高さ [m]
            public float FloorY => topY - BridgeValleyDepth;

            /// <summary>
            /// その地点で、どれだけ谷底へ近づけるか（0 = 掘らない、1 = 谷底まで掘る）。
            /// 橋の真ん中のあたり（橋の長さの 6 割）は谷底で、橋の両端へ向かって斜面になる。
            /// 川の流れる向きへ離れると、だんだん掘らなくなる。
            /// </summary>
            public float DepthAt(float x, float z)
            {
                var p = new Vector2(x - start.x, z - start.y);
                float a = Vector2.Dot(p, along), b = Mathf.Abs(Vector2.Dot(p, across));
                if (a <= 0f || a >= length || b >= ValleyReach) return 0f;
                float u = Mathf.Abs(a - length * 0.5f) / (length * 0.5f); // 橋の真ん中 0 → 両端 1
                float depth = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 1f, u));
                depth *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ValleyReach * 0.6f, ValleyReach, b));
                return depth;
            }

            /// <summary>
            /// もとの地面の高さ h を、谷に合わせて掘った高さ。
            /// もとの地面と谷底の間を DepthAt の割合で結ぶので、谷のふちで段差（崖）ができない
            /// （前は谷の高さを「橋の両端の高さ」から測っていたので、周りの山が高い所では、谷のふちが垂直な壁になった）。
            /// もとの地面が谷底より低い所は、そのまま（盛り上げない）。
            /// </summary>
            public float Carve(float h, float x, float z)
            {
                if (h <= FloorY) return h;
                float depth = DepthAt(x, z);
                return depth <= 0f ? h : h - (h - FloorY) * depth;
            }

            /// <summary>その地点（地面の高さ y）が、谷底の川の中か（谷の中で、谷底から margin [m] より低い）。木や岩を置かないのに使う。</summary>
            public bool InRiver(float x, float z, float y, float margin) => y < FloorY + margin && DepthAt(x, z) > 0.05f;
        }

        /// <summary>
        /// 地形を名所に合わせるための下ごしらえ（中心線の点ごとに「橋の上か」など）。
        /// 点ごとに毎回調べると遅いので、先にまとめて計算しておく。
        /// </summary>
        public sealed class Landmarks
        {
            public readonly bool[] onBridge;
            public readonly List<Valley> valleys = new List<Valley>();
            public readonly List<TrackFeature> viewpoints = new List<TrackFeature>();

            public Landmarks(TrackPath path, TrackDefinition def)
            {
                onBridge = new bool[path.Count];
                if (def.features == null) return;
                foreach (TrackFeature f in def.features)
                {
                    if (f.kind == TrackFeatureKind.Viewpoint) viewpoints.Add(f);
                    if (f.kind != TrackFeatureKind.Bridge) continue;
                    for (int i = 0; i < path.Count; i++)
                        if (path.frames[i].distance >= f.from && path.frames[i].distance <= f.to) onBridge[i] = true;
                    TrackFrame a = path.Evaluate(f.from), b = path.Evaluate(f.to);
                    var start = new Vector2(a.position.x, a.position.z);
                    Vector2 span = new Vector2(b.position.x, b.position.z) - start;
                    Vector2 along = span.normalized;
                    valleys.Add(new Valley
                    {
                        start = start, along = along, across = new Vector2(along.y, -along.x), length = span.magnitude,
                        topY = Mathf.Min(a.position.y, b.position.y) - def.terrainDrop
                    });
                }
            }

            public bool HasAny => valleys.Count > 0 || viewpoints.Count > 0;
        }

        /// <summary>遠くの地形の基準になる、傾いた平面（峠なら山の斜面）。</summary>
        public struct FarPlane
        {
            public float a, bx, bz;
            public float Height(float x, float z) => a + bx * x + bz * z;

            /// <summary>峠は中心線の高さに平面を当てはめる（最小二乗法）。サーキットは平らな平面。</summary>
            public static FarPlane Fit(TrackPath path, TrackDefinition def)
            {
                if (def.kind != TrackKind.Touge)
                    return new FarPlane { a = AverageHeight(path) - def.terrainDrop };

                // y = a + bx*x + bz*z を、中心線の点にいちばん合うように決める
                double n = 0, sx = 0, sz = 0, sy = 0, sxx = 0, szz = 0, sxz = 0, sxy = 0, szy = 0;
                foreach (TrackFrame f in path.frames)
                {
                    double x = f.position.x, z = f.position.z, y = f.position.y;
                    n++; sx += x; sz += z; sy += y; sxx += x * x; szz += z * z; sxz += x * z; sxy += x * y; szy += z * y;
                }
                // 正規方程式を解く（3元連立方程式）
                double[,] m = { { n, sx, sz, sy }, { sx, sxx, sxz, sxy }, { sz, sxz, szz, szy } };
                for (int c = 0; c < 3; c++)
                {
                    for (int r = c + 1; r < 3; r++)
                    {
                        double k = m[r, c] / m[c, c];
                        for (int j = c; j < 4; j++) m[r, j] -= k * m[c, j];
                    }
                }
                double bz = m[2, 3] / m[2, 2];
                double bx = (m[1, 3] - m[1, 2] * bz) / m[1, 1];
                double a = (m[0, 3] - m[0, 1] * bx - m[0, 2] * bz) / m[0, 0];
                return new FarPlane { a = (float)a, bx = (float)bx, bz = (float)bz };
            }

            static float AverageHeight(TrackPath path)
            {
                float sum = 0f;
                foreach (TrackFrame f in path.frames) sum += f.position.y;
                return sum / path.Count;
            }
        }

        /// <summary>1地点の地形の高さ [m]。</summary>
        /// <param name="landmarks">名所（橋の下の谷・展望台）。null なら名所に合わせない</param>
        public static float HeightAt(TrackPath path, TrackDefinition def, TrackSpatialIndex index, FarPlane far, float x, float z,
                                     Landmarks landmarks = null)
        {
            float h = BaseHeightAt(path, def, index, far, x, z, landmarks, out int nearestIndex, out float nearestOpen);
            if (landmarks == null || !landmarks.HasAny) return h;

            // 橋の下: 谷を掘る。ただし、橋ではないふつうの道の近くは掘らない（道のそばが崖にならないように）
            float edge = Mathf.Max(def.WallDistance, def.PavedEdge);
            foreach (Valley v in landmarks.valleys)
            {
                float valley = v.Carve(h, x, z);
                if (valley >= h) continue;
                float keep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(edge + 2f, edge + 32f, nearestOpen));
                h = Mathf.Lerp(h, valley, keep);
            }

            // 展望台: ガードレールの外を、路面より少し低い平らな広場にする
            if (nearestIndex >= 0)
            {
                TrackFrame f = path.frames[nearestIndex];
                foreach (TrackFeature vp in landmarks.viewpoints)
                {
                    float alongBlend = Mathf.InverseLerp(vp.from - 12f, vp.from, f.distance) * Mathf.InverseLerp(vp.to + 12f, vp.to, f.distance);
                    if (alongBlend <= 0f) continue;
                    float lateral = (x - f.position.x) * f.right.x + (z - f.position.z) * f.right.z;
                    float outward = lateral * vp.side; // ガードレールの外へ向かって +
                    if (outward < 0f) continue;
                    float plazaEnd = def.WallDistance + ViewpointDepth;
                    float sideBlend = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(plazaEnd, plazaEnd + 12f, outward));
                    float w = Mathf.SmoothStep(0f, 1f, alongBlend) * sideBlend;
                    h = Mathf.Lerp(h, f.position.y - 0.35f, w);
                }
            }
            return h;
        }

        /// <summary>名所に合わせる前の、地形の高さ [m]。いちばん近い中心線の点と、橋ではない道までの距離も返す。</summary>
        static float BaseHeightAt(TrackPath path, TrackDefinition def, TrackSpatialIndex index, FarPlane far, float x, float z,
                                  Landmarks landmarks, out int nearestIndex, out float nearestOpen)
        {
            const float radius = 100f;
            float sharpSum = 0f, sharpWeight = 0f, smoothSum = 0f, smoothWeight = 0f, nearest2 = float.MaxValue, open2 = float.MaxValue;
            int nearest = -1;
            bool[] onBridge = landmarks?.onBridge;
            index.ForEachNear(x, z, radius, (i, d2) =>
            {
                float y = path.frames[i].position.y;
                // 近い点ほど強く効く重み。sharp は「すぐ近くの道の高さ」、smooth は「周りの道全体の高さ」を表す
                float inv = 1f / (d2 + 1f);
                float sharp = inv * inv * inv;
                float s = 1f / ((d2 + 25f) * (d2 + 25f));
                sharpSum += sharp * y; sharpWeight += sharp;
                smoothSum += s * y; smoothWeight += s;
                if (d2 < nearest2) { nearest2 = d2; nearest = i; }
                if ((onBridge == null || !onBridge[i]) && d2 < open2) open2 = d2;
            });
            nearestIndex = nearest;
            nearestOpen = open2 < float.MaxValue ? Mathf.Sqrt(open2) : float.PositiveInfinity;

            float noise = Mathf.PerlinNoise(x * 0.012f + 37.1f, z * 0.012f + 11.3f) * 2f - 1f;
            float farHeight = far.Height(x, z) + noise * 6f;
            if (sharpWeight <= 0f) return farHeight;

            float dmin = Mathf.Sqrt(nearest2);
            float roadNear = sharpSum / sharpWeight - def.terrainDrop;
            float edge = Mathf.Max(def.WallDistance, def.PavedEdge) + (def.kind == TrackKind.Circuit ? 1f : 0.3f);
            if (dmin <= edge) return roadNear;

            float blendFar = Mathf.SmoothStep(0f, 1f, (dmin - 30f) / 70f);
            float target = Mathf.Lerp(smoothSum / smoothWeight - def.terrainDrop, far.Height(x, z), blendFar)
                           + noise * Mathf.Lerp(0.5f, 6f, blendFar);
            float leave = Mathf.SmoothStep(0f, 1f, (dmin - edge) / 20f);
            return Mathf.Lerp(roadNear, target, leave);
        }

        /// <summary>方眼の高さから、任意の地点の高さを求める（4点の間をなめらかに補間する）。</summary>
        public static float Sample(float[,] heights, Vector2 origin, Vector2 size, float x, float z)
        {
            int res = heights.GetLength(0);
            float fx = Mathf.Clamp((x - origin.x) / size.x * (res - 1), 0f, res - 1.001f);
            float fz = Mathf.Clamp((z - origin.y) / size.y * (res - 1), 0f, res - 1.001f);
            int ix = Mathf.FloorToInt(fx), iz = Mathf.FloorToInt(fz);
            float tx = fx - ix, tz = fz - iz;
            float h00 = heights[iz, ix], h10 = heights[iz, ix + 1], h01 = heights[iz + 1, ix], h11 = heights[iz + 1, ix + 1];
            return Mathf.Lerp(Mathf.Lerp(h00, h10, tx), Mathf.Lerp(h01, h11, tx), tz);
        }
    }
}
