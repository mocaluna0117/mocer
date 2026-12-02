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
            for (int zi = 0; zi < resolution; zi++)
            {
                float z = origin.y + size.y * zi / (resolution - 1);
                for (int xi = 0; xi < resolution; xi++)
                {
                    float x = origin.x + size.x * xi / (resolution - 1);
                    heights[zi, xi] = HeightAt(path, def, index, far, x, z);
                }
            }
            return heights;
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
        public static float HeightAt(TrackPath path, TrackDefinition def, TrackSpatialIndex index, FarPlane far, float x, float z)
        {
            const float radius = 100f;
            float sharpSum = 0f, sharpWeight = 0f, smoothSum = 0f, smoothWeight = 0f, nearest2 = float.MaxValue;
            index.ForEachNear(x, z, radius, (i, d2) =>
            {
                float y = path.frames[i].position.y;
                // 近い点ほど強く効く重み。sharp は「すぐ近くの道の高さ」、smooth は「周りの道全体の高さ」を表す
                float inv = 1f / (d2 + 1f);
                float sharp = inv * inv * inv;
                float s = 1f / ((d2 + 25f) * (d2 + 25f));
                sharpSum += sharp * y; sharpWeight += sharp;
                smoothSum += s * y; smoothWeight += s;
                if (d2 < nearest2) nearest2 = d2;
            });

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
