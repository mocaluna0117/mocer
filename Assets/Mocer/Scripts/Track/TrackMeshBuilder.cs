using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Tracks
{
    /// <summary>
    /// コースの中心線から、路面・白線・縁石・壁の形（メッシュ）を作る。
    ///
    /// コースは約100mずつの「区画（チャンク）」に分けて作る。
    /// 分けておくと、画面に映らない区画を描かずに済み、雨で水がたまる区画だけ性質を変えることもできる。
    /// </summary>
    public static class TrackMeshBuilder
    {
        /// <summary>1区画あたりの中心線の点の数（2m間隔なら約100m）。</summary>
        public const int ChunkFrames = 50;

        /// <summary>区画ごとの、中心線の点の番号の並び（隣の区画と端の点を共有する）。</summary>
        public static List<int[]> ChunkRanges(TrackPath path)
        {
            var result = new List<int[]>();
            int count = path.Count;
            int last = path.closed ? count : count - 1; // 周回コースは最後に始点へ戻る
            for (int start = 0; start < last; start += ChunkFrames)
            {
                int end = Mathf.Min(start + ChunkFrames, last);
                var indices = new int[end - start + 1];
                for (int k = 0; k < indices.Length; k++) indices[k] = (start + k) % count;
                result.Add(indices);
            }
            return result;
        }

        /// <summary>区画の中の k 番目の点の、テクスチャ用の距離（周回コースで始点に戻った点は全長として扱う）。</summary>
        static float DistanceOf(TrackPath path, int[] indices, int k)
        {
            float d = path.frames[indices[k]].distance;
            if (k > 0 && d < path.frames[indices[k - 1]].distance) d += path.Length;
            return d;
        }

        /// <summary>
        /// カーブの内側では、中心から離れた線が折り返してしまわないよう、中心からの距離を半径以内に抑える。
        /// </summary>
        public static float ClampOffset(TrackFrame f, float offset)
        {
            float k = f.curvature;
            if (Mathf.Abs(k) < 1e-5f || Mathf.Sign(offset) != Mathf.Sign(k)) return offset; // 外側はそのまま
            float limit = 0.85f / Mathf.Abs(k);
            return Mathf.Sign(offset) * Mathf.Min(Mathf.Abs(offset), limit);
        }

        /// <summary>
        /// 中心線に沿った帯（路面・路肩・白線・縁石）を作る。
        /// </summary>
        /// <param name="from">帯の左端の位置（中心から右へ何m。左は-）</param>
        /// <param name="to">帯の右端の位置</param>
        /// <param name="height">路面からの高さ [m]</param>
        /// <param name="uvLength">テクスチャ1枚ぶんの長さ [m]</param>
        /// <param name="include">点ごとに、そこから次の点までの帯を作るか（破線用）。null なら全部</param>
        public static Mesh Strip(TrackPath path, int[] indices, float from, float to, float height, float uvLength,
                                 System.Func<float, bool> include = null, string name = "Strip")
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            for (int k = 0; k < indices.Length; k++)
            {
                TrackFrame f = path.frames[indices[k]];
                float d = DistanceOf(path, indices, k);
                Vector3 up = f.up * height;
                vertices.Add(f.position + f.right * ClampOffset(f, from) + up);
                vertices.Add(f.position + f.right * ClampOffset(f, to) + up);
                uvs.Add(new Vector2(0f, d / uvLength));
                uvs.Add(new Vector2(1f, d / uvLength));
                if (k == 0) continue;
                if (include != null && !include(DistanceOf(path, indices, k - 1))) continue;
                int l0 = (k - 1) * 2, r0 = l0 + 1, l1 = k * 2, r1 = l1 + 1;
                // 上から見て時計回りの順に並べると、表（上向き）の面になる
                triangles.Add(l0); triangles.Add(l1); triangles.Add(r0);
                triangles.Add(r0); triangles.Add(l1); triangles.Add(r1);
            }
            return MakeMesh(name, vertices, uvs, triangles);
        }

        /// <summary>
        /// 中心線から offset [m] 離れた所に立つ壁（ガードレール・タイヤバリア）を作る。両面から見える。
        /// </summary>
        public static Mesh Wall(TrackPath path, int[] indices, float offset, float bottom, float top, float uvLength, string name = "Wall")
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            // 表と裏は、頂点を別々に用意する（同じ頂点を使うと、光の当たり方の計算で向きが打ち消し合って真っ黒になる）
            for (int side = 0; side < 2; side++)
            {
                int start = vertices.Count;
                for (int k = 0; k < indices.Length; k++)
                {
                    TrackFrame f = path.frames[indices[k]];
                    float d = DistanceOf(path, indices, k);
                    Vector3 basePoint = f.position + f.right * ClampOffset(f, offset);
                    vertices.Add(basePoint + Vector3.up * bottom);
                    vertices.Add(basePoint + Vector3.up * top);
                    uvs.Add(new Vector2(d / uvLength, 0f));
                    uvs.Add(new Vector2(d / uvLength, 1f));
                    if (k == 0) continue;
                    int b0 = start + (k - 1) * 2, t0 = b0 + 1, b1 = start + k * 2, t1 = b1 + 1;
                    if (side == 0)
                    {
                        triangles.Add(b0); triangles.Add(t0); triangles.Add(b1);
                        triangles.Add(b1); triangles.Add(t0); triangles.Add(t1);
                    }
                    else
                    {
                        triangles.Add(b0); triangles.Add(b1); triangles.Add(t0);
                        triangles.Add(b1); triangles.Add(t1); triangles.Add(t0);
                    }
                }
            }
            return MakeMesh(name, vertices, uvs, triangles);
        }

        /// <summary>
        /// 縁石を付ける場所（カーブの区間）を、点ごとに判定する。
        /// 半径 radius [m] よりきついカーブとその前後 margin [m] に付ける。
        /// </summary>
        public static bool[] CurbMask(TrackPath path, float radius = 160f, float margin = 16f)
        {
            int count = path.Count;
            var raw = new bool[count];
            for (int i = 0; i < count; i++) raw[i] = Mathf.Abs(path.frames[i].curvature) > 1f / radius;
            var mask = new bool[count];
            int spread = Mathf.CeilToInt(margin / path.spacing);
            for (int i = 0; i < count; i++)
            {
                if (!raw[i]) continue;
                for (int o = -spread; o <= spread; o++) mask[path.Neighbor(i, o)] = true;
            }
            return mask;
        }

        static Mesh MakeMesh(string name, List<Vector3> vertices, List<Vector2> uvs, List<int> triangles)
        {
            var mesh = new Mesh { name = name };
            if (vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---- 木 ----------------------------------------------------------------------

        /// <summary>
        /// たくさんの木（円すいの葉と、円柱の幹）を1つのメッシュにまとめて作る。
        /// 1本ずつ別のオブジェクトにすると描くのが重いので、まとめて1回で描けるようにする。
        /// サブメッシュ0=幹、1=葉。
        /// </summary>
        public static Mesh Trees(IList<Vector3> positions, IList<float> scales, string name = "Trees")
        {
            var vertices = new List<Vector3>();
            var trunk = new List<int>();
            var leaves = new List<int>();
            const int sides = 8;
            for (int t = 0; t < positions.Count; t++)
            {
                Vector3 p = positions[t];
                float s = scales[t];
                float trunkHeight = 2.2f * s, trunkRadius = 0.25f * s;
                float coneBottom = 1.6f * s, coneTop = 9f * s, coneRadius = 2.4f * s;

                // 幹（円柱の側面）
                int start = vertices.Count;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    vertices.Add(p + dir * trunkRadius);
                    vertices.Add(p + dir * trunkRadius + Vector3.up * trunkHeight);
                }
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    int b0 = start + i * 2, t0 = b0 + 1, b1 = start + j * 2, t1 = b1 + 1;
                    trunk.Add(b0); trunk.Add(t0); trunk.Add(b1);
                    trunk.Add(b1); trunk.Add(t0); trunk.Add(t1);
                }

                // 葉（円すい）
                int coneStart = vertices.Count;
                Vector3 apex = p + Vector3.up * coneTop;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    vertices.Add(p + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * coneRadius + Vector3.up * coneBottom);
                }
                int apexIndex = vertices.Count;
                vertices.Add(apex);
                int bottomCenter = vertices.Count;
                vertices.Add(p + Vector3.up * coneBottom);
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    leaves.Add(coneStart + i); leaves.Add(apexIndex); leaves.Add(coneStart + j);
                    leaves.Add(coneStart + j); leaves.Add(bottomCenter); leaves.Add(coneStart + i);
                }
            }

            var mesh = new Mesh { name = name };
            if (vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(trunk, 0);
            mesh.SetTriangles(leaves, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
