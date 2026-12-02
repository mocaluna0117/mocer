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
        /// <param name="include">点ごとに、そこから次の点までの壁を作るか（トンネルや橋だけ別の壁にする用）。null なら全部</param>
        public static Mesh Wall(TrackPath path, int[] indices, float offset, float bottom, float top, float uvLength, string name = "Wall",
                                System.Func<float, bool> include = null)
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
                    if (include != null && !include(DistanceOf(path, indices, k - 1))) continue;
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
        /// 断面の形（折れ線）を、中心線に沿って押し出した形を作る（トンネルの壁と天井、橋の桁など）。
        /// 断面の点は (中心から右へ何m, 路面から上へ何m)。
        /// 表になる向き: 後ろから進む向きに見て、点の並びの向きを左回りに90°回した向き
        /// （床なら左から右へ並べると上向き。トンネルの内側を表にするなら、右の壁の下 → 天井 → 左の壁の下 の順）。
        /// </summary>
        /// <param name="from">この距離 [m] から</param>
        /// <param name="to">この距離 [m] まで（区画に関係なく、続いた1つの形にする）</param>
        /// <param name="section">断面の点の並び</param>
        /// <param name="uvLength">テクスチャ1枚ぶんの長さ（進む向き）[m]</param>
        /// <param name="flatUp">true なら、上下は「真上」を基準にする（橋脚の上の桁など、坂で傾けたくないもの）</param>
        public static Mesh Sweep(TrackPath path, float from, float to, IList<Vector2> section, float uvLength, string name = "Sweep",
                                 bool flatUp = false)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            int n = section.Count;
            // 断面の周りの長さ（テクスチャの横方向に使う）
            var around = new float[n];
            for (int j = 1; j < n; j++) around[j] = around[j - 1] + Vector2.Distance(section[j - 1], section[j]);

            int steps = Mathf.Max(1, Mathf.CeilToInt((to - from) / path.spacing));
            for (int k = 0; k <= steps; k++)
            {
                float d = Mathf.Lerp(from, to, (float)k / steps);
                TrackFrame f = path.Evaluate(d);
                Vector3 up = flatUp ? Vector3.up : f.up;
                for (int j = 0; j < n; j++)
                {
                    vertices.Add(f.position + f.right * ClampOffset(f, section[j].x) + up * section[j].y);
                    uvs.Add(new Vector2(around[j] / uvLength, d / uvLength));
                }
                if (k == 0) continue;
                int a0 = (k - 1) * n, a1 = k * n;
                for (int j = 0; j < n - 1; j++)
                {
                    triangles.Add(a0 + j); triangles.Add(a1 + j); triangles.Add(a0 + j + 1);
                    triangles.Add(a0 + j + 1); triangles.Add(a1 + j); triangles.Add(a1 + j + 1);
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

        /// <summary>木の種類。</summary>
        public enum TreeKind
        {
            /// <summary>針葉樹（杉のような、円すいの形）。</summary>
            Conifer,
            /// <summary>広葉樹（丸い葉のかたまり）。緑。</summary>
            Broadleaf,
            /// <summary>広葉樹の紅葉（赤・橙）。</summary>
            AutumnRed,
            /// <summary>広葉樹の黄葉（黄色）。</summary>
            AutumnYellow
        }

        /// <summary>Trees で作ったメッシュのサブメッシュの数（0=幹、1=針葉樹の葉、2=広葉樹の葉、3=紅葉、4=黄葉）。</summary>
        public const int TreeSubmeshes = 5;

        /// <summary>
        /// たくさんの木（円すいの葉と、円柱の幹）を1つのメッシュにまとめて作る（すべて針葉樹）。
        /// 1本ずつ別のオブジェクトにすると描くのが重いので、まとめて1回で描けるようにする。
        /// サブメッシュ0=幹、1=葉。
        /// </summary>
        public static Mesh Trees(IList<Vector3> positions, IList<float> scales, string name = "Trees")
        {
            Mesh mesh = Trees(positions, scales, null, name);
            // 針葉樹だけなら、サブメッシュは2つ（幹と葉）にする
            var trunk = mesh.GetTriangles(0);
            var leaves = mesh.GetTriangles(1);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(trunk, 0);
            mesh.SetTriangles(leaves, 1);
            return mesh;
        }

        /// <summary>
        /// 種類の違う木をまとめて1つのメッシュにする。kinds が null ならすべて針葉樹。
        /// サブメッシュ0=幹、1=針葉樹の葉、2=広葉樹の葉、3=紅葉、4=黄葉（それぞれ別の色の材料で描く）。
        /// </summary>
        public static Mesh Trees(IList<Vector3> positions, IList<float> scales, IList<TreeKind> kinds, string name)
        {
            var vertices = new List<Vector3>();
            var parts = new List<int>[TreeSubmeshes];
            for (int i = 0; i < TreeSubmeshes; i++) parts[i] = new List<int>();
            const int sides = 8;
            for (int t = 0; t < positions.Count; t++)
            {
                Vector3 p = positions[t];
                float s = scales[t];
                TreeKind kind = kinds != null ? kinds[t] : TreeKind.Conifer;
                bool conifer = kind == TreeKind.Conifer;
                float trunkHeight = (conifer ? 2.2f : 3.4f) * s, trunkRadius = (conifer ? 0.25f : 0.22f) * s;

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
                    parts[0].Add(b0); parts[0].Add(t0); parts[0].Add(b1);
                    parts[0].Add(b1); parts[0].Add(t0); parts[0].Add(t1);
                }

                if (conifer)
                {
                    // 葉（円すい）
                    float coneBottom = 1.6f * s, coneTop = 9f * s, coneRadius = 2.4f * s;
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
                        parts[1].Add(coneStart + i); parts[1].Add(apexIndex); parts[1].Add(coneStart + j);
                        parts[1].Add(coneStart + j); parts[1].Add(bottomCenter); parts[1].Add(coneStart + i);
                    }
                }
                else
                {
                    // 葉（丸いかたまりを2つ。少しずつ形をくずして自然に見せる）
                    var random = new System.Random(t * 7919 + 17);
                    List<int> leaf = parts[(int)kind + 1];
                    Vector3 c1 = p + Vector3.up * (trunkHeight + 1.2f * s);
                    Blob(vertices, leaf, c1, new Vector3(2.7f, 2.2f, 2.7f) * s, random);
                    float a = (float)random.NextDouble() * Mathf.PI * 2f;
                    Vector3 c2 = c1 + new Vector3(Mathf.Cos(a), 0.9f, Mathf.Sin(a)) * 1.3f * s;
                    Blob(vertices, leaf, c2, new Vector3(1.9f, 1.7f, 1.9f) * s, random);
                }
            }

            var mesh = new Mesh { name = name };
            if (vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.subMeshCount = TreeSubmeshes;
            for (int i = 0; i < TreeSubmeshes; i++) mesh.SetTriangles(parts[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // 正二十面体（丸いかたまりの元の形）
        static readonly Vector3[] IcoVertices = MakeIcoVertices();
        static readonly int[] IcoFaces =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
        };

        static Vector3[] MakeIcoVertices()
        {
            float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var v = new[]
            {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
                new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
                new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1)
            };
            for (int i = 0; i < v.Length; i++) v[i] = v[i].normalized;
            return v;
        }

        /// <summary>丸いかたまり（正二十面体を、ふくらみ size で伸ばし、頂点を少しずつずらしたもの）。外向きが表。</summary>
        public static void Blob(List<Vector3> vertices, List<int> triangles, Vector3 center, Vector3 size, System.Random random, float roughness = 0.18f)
        {
            int start = vertices.Count;
            foreach (Vector3 v in IcoVertices)
            {
                float k = 1f + ((float)random.NextDouble() * 2f - 1f) * roughness;
                vertices.Add(center + Vector3.Scale(v, size) * k);
            }
            // 面の並び（IcoFaces）は、外から見て表になる順（Unity の表は Cross(b - a, c - a) の向き）
            foreach (int f in IcoFaces) triangles.Add(start + f);
        }

        /// <summary>岩（形をくずした、平たいかたまり）をまとめて1つのメッシュにする。uv は真上から見た位置（3m ごとの模様）。</summary>
        public static Mesh Rocks(IList<Vector3> positions, IList<float> sizes, string name = "Rocks")
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < positions.Count; i++)
            {
                var random = new System.Random(i * 104729 + 3);
                float s = sizes[i];
                Blob(vertices, triangles, positions[i], new Vector3(s, s * 0.6f, s * (0.7f + (float)random.NextDouble() * 0.5f)), random, 0.3f);
            }
            var uvs = new List<Vector2>();
            foreach (Vector3 v in vertices) uvs.Add(new Vector2(v.x / 3f + v.y / 5f, v.z / 3f));
            return MakeMesh(name, vertices, uvs, triangles);
        }
    }
}
