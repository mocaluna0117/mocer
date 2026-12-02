using System.Collections.Generic;
using Mocer.Tracks;
using UnityEngine;

namespace Mocer.EditorTools
{
    /// <summary>
    /// 峠の道ばたの景色を作る（シーン作成から呼ばれる）。どれも飾りで、当たり判定はない（ガードレールの外にある）。
    ///
    ///  ・矢羽根（やばね）: きついカーブの外側に並ぶ、黄色と黒の矢印の板。曲がる向きを知らせる。
    ///  ・警戒標識: ヘアピンや直角の手前の、黄色いひし形の標識（左側に立てる）。
    ///  ・街灯: ヘアピンの外側、トンネルの出入口、橋のたもと。
    ///  ・擁壁（ようへき）: 山側の斜面が道のすぐ横で高くなっている所の、コンクリートブロックの壁。
    ///  ・岩: 道の外の斜面に転がる岩。
    /// </summary>
    static class TrackSceneryBuilder
    {
        /// <summary>景色に使う材料。</summary>
        public sealed class Palette
        {
            public Material chevron, warning, signBack, retaining, rock;
        }

        public static Palette CreatePalette(Texture2D rockTexture)
        {
            return new Palette
            {
                chevron = Textured("CornerChevron", ChevronTexture(), 0.3f),
                warning = Textured("WarningSign", WarningTexture(), 0.3f),
                signBack = SkidPadBuilder.GetOrCreateMaterial("SignBack", new Color(0.42f, 0.44f, 0.46f), 0.4f, "Universal Render Pipeline/Lit"),
                retaining = Textured("RetainingWall", RetainingTexture(), 0.08f),
                rock = Textured("Boulder", rockTexture, 0.1f)
            };
        }

        /// <summary>きついカーブ（向きのそろった区間）。</summary>
        struct Corner
        {
            public float from, to;  // 区間 [m]
            public float sign;      // +1 右カーブ / -1 左カーブ
            public float minRadius; // 一番きつい所の半径 [m]
            public float turnDeg;   // 曲がる角度の合計 [度]
        }

        /// <summary>半径 radius [m] よりきついカーブの区間を探す。</summary>
        static List<Corner> FindCorners(TrackPath path, float radius)
        {
            var corners = new List<Corner>();
            float limit = 1f / radius;
            int i = 0;
            while (i < path.Count)
            {
                float k = path.frames[i].curvature;
                if (Mathf.Abs(k) < limit) { i++; continue; }
                float sign = Mathf.Sign(k);
                int start = i;
                float turn = 0f, maxK = 0f;
                while (i < path.Count && Mathf.Abs(path.frames[i].curvature) >= limit && Mathf.Sign(path.frames[i].curvature) == sign)
                {
                    turn += path.frames[i].curvature * path.spacing;
                    maxK = Mathf.Max(maxK, Mathf.Abs(path.frames[i].curvature));
                    i++;
                }
                corners.Add(new Corner
                {
                    from = path.frames[start].distance, to = path.frames[i - 1].distance, sign = sign,
                    minRadius = 1f / maxK, turnDeg = Mathf.Abs(turn) * Mathf.Rad2Deg
                });
            }
            return corners;
        }

        /// <summary>景色を全部作る。</summary>
        public static void Build(Transform parent, TrackPath path, TrackDefinition def, TrackSpatialIndex index, float[,] heights,
                                 Vector2 origin, Vector2 size, TrackLandmarkBuilder.Palette landmarkPalette, Palette palette,
                                 TrackTerrain.Landmarks landmarks, TrackLandmarkBuilder.TunnelHill hill, string sceneName, List<Mesh> store)
        {
            var root = new GameObject("Scenery").transform;
            root.SetParent(parent, false);
            float run0 = def.startDistance, run1 = def.startDistance + def.RunLength(path);
            System.Func<float, bool> plain = d => !def.InFeature(TrackFeatureKind.Tunnel, d, 15f) && !def.InFeature(TrackFeatureKind.Bridge, d, 8f);

            // ---- 矢羽根と警戒標識 ----
            var chevronVerts = new List<Vector3>();
            var chevronUvs = new List<Vector2>();
            var chevronFront = new List<int>();
            var chevronBack = new List<int>();
            var warnVerts = new List<Vector3>();
            var warnUvs = new List<Vector2>();
            var warnFront = new List<int>();
            var warnBack = new List<int>();
            float w = def.WallDistance;
            foreach (Corner c in FindCorners(path, 70f))
            {
                if (c.turnDeg < 40f || c.to < run0 || c.from > run1) continue;
                float outside = -c.sign; // 右カーブなら外側は左
                // 矢羽根: カーブの外側に、約7mごと（カーブの外のガードレールのすぐ後ろ）
                int count = Mathf.Max(3, Mathf.RoundToInt((c.to - c.from) / 7f));
                for (int k = 0; k < count; k++)
                {
                    float d = Mathf.Lerp(c.from, c.to, (k + 0.5f) / count);
                    if (!plain(d) || def.InFeature(TrackFeatureKind.Viewpoint, d, 6f)) continue;
                    TrackFrame f = path.Evaluate(d);
                    Vector3 right = Flat(f.right), forward = Flat(f.forward);
                    Vector3 foot = f.position + right * outside * (w + 0.6f);
                    // 板は、走ってくる車のほうを向く（少し道の内側へ向ける）
                    Vector3 normal = (-forward - right * outside * 0.35f).normalized;
                    Board(chevronVerts, chevronUvs, chevronFront, chevronBack, foot + Vector3.up * 1.25f, normal, 0.55f, 0.7f, c.sign < 0f);
                    Post(chevronVerts, chevronUvs, chevronBack, foot, 0.9f);
                }

                // 警戒標識: ヘアピン（120度以上）と直角（80度以上で半径40m以下）の 70m 手前、左側
                bool hairpin = c.turnDeg > 120f, rightAngle = c.turnDeg > 80f && c.minRadius < 40f;
                if (!hairpin && !rightAngle) continue;
                float at = c.from - 70f;
                if (at < run0 + 10f || !plain(at)) continue;
                {
                    TrackFrame f = path.Evaluate(at);
                    Vector3 right = Flat(f.right), forward = Flat(f.forward);
                    Vector3 foot = f.position - right * (w + 0.8f);
                    Vector3 normal = (-forward + right * 0.25f).normalized;
                    Diamond(warnVerts, warnUvs, warnFront, warnBack, foot + Vector3.up * 2.3f, normal, 0.62f, c.sign < 0f);
                    Post(warnVerts, warnUvs, warnBack, foot, 2.0f);
                }
            }
            MeshTwo(root, "Chevrons", chevronVerts, chevronUvs, chevronFront, chevronBack, palette.chevron, palette.signBack, $"{sceneName}_Chevrons", store);
            MeshTwo(root, "WarningSigns", warnVerts, warnUvs, warnFront, warnBack, palette.warning, palette.signBack, $"{sceneName}_WarningSigns", store);

            // ---- 街灯: ヘアピンの外側、トンネルの出入口、橋のたもと ----
            var lights = new GameObject("StreetLights").transform;
            lights.SetParent(root, false);
            foreach (Corner c in FindCorners(path, 40f))
            {
                if (c.turnDeg < 120f) continue;
                float d = (c.from + c.to) * 0.5f;
                if (def.InFeature(TrackFeatureKind.Viewpoint, d, 20f)) continue; // 展望台には別にある
                float outside = -c.sign;
                TrackLandmarkBuilder.StreetLight(lights, path.Evaluate(d), outside * (w + 1.0f), outside, landmarkPalette);
            }
            if (def.features != null)
            {
                foreach (TrackFeature f in def.features)
                {
                    if (f.kind == TrackFeatureKind.Viewpoint) continue;
                    float before = f.kind == TrackFeatureKind.Tunnel ? 18f : 6f;
                    TrackLandmarkBuilder.StreetLight(lights, path.Evaluate(f.from - before), -(w + 1.0f), -1f, landmarkPalette);
                    TrackLandmarkBuilder.StreetLight(lights, path.Evaluate(f.to + before), w + 1.0f, 1f, landmarkPalette);
                }
            }

            // ---- 擁壁: 山側の地面が道のすぐ横で高い所 ----
            var wallVerts = new List<Vector3>();
            var wallUvs = new List<Vector2>();
            var wallTris = new List<int>();
            foreach (float side in new[] { -1f, 1f })
            {
                int i = 0;
                while (i < path.Count)
                {
                    float rise = Rise(path, i, side, w, heights, origin, size);
                    bool ok = rise > 2.2f && plain(path.frames[i].distance) && !def.InFeature(TrackFeatureKind.Viewpoint, path.frames[i].distance, 20f);
                    if (!ok) { i++; continue; }
                    int start = i;
                    while (i < path.Count && Rise(path, i, side, w, heights, origin, size) > 1.6f && plain(path.frames[i].distance)
                           && !def.InFeature(TrackFeatureKind.Viewpoint, path.frames[i].distance, 20f)) i++;
                    if (i - start >= 6) RetainingWall(wallVerts, wallUvs, wallTris, path, start, i - 1, side, w, heights, origin, size);
                }
            }
            // トンネルの入口の前後: 山を切り開いた道なので、両側に擁壁を立てる（入口に近いほど高い）。
            // （いまの地形は道のすぐ横を路面の高さにそろえるので、上の「山側が高い所」はほとんど見つからない）
            if (def.features != null)
            {
                foreach (TrackFeature f in def.features)
                {
                    if (f.kind != TrackFeatureKind.Tunnel) continue;
                    int entryFrom = FrameAt(path, f.from - PortalCutLength), entryTo = FrameAt(path, f.from);
                    int exitFrom = FrameAt(path, f.to), exitTo = FrameAt(path, f.to + PortalCutLength);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        // 入口の手前: 奥（入口）へ向かって高くなる
                        WallStrip(wallVerts, wallUvs, wallTris, path, entryFrom, entryTo, side, w,
                                  (k, count) => PortalCutHeight((float)k / Mathf.Max(count - 1, 1)));
                        // 出口の先: 出口から離れるほど低くなる
                        WallStrip(wallVerts, wallUvs, wallTris, path, exitFrom, exitTo, side, w,
                                  (k, count) => PortalCutHeight(1f - (float)k / Mathf.Max(count - 1, 1)));
                    }
                }
            }
            if (wallTris.Count > 0)
            {
                var mesh = new Mesh { name = $"{sceneName}_RetainingWalls" };
                if (wallVerts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(wallVerts);
                mesh.SetUVs(0, wallUvs);
                mesh.SetTriangles(wallTris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                TrackSceneBuilder.MeshObject(root, "RetainingWalls", mesh, palette.retaining, false, store);
            }

            // ---- 岩: 道の外の斜面 ----
            var random = new System.Random(def.kind == TrackKind.Touge ? 23 : 29);
            var rockTiles = new Dictionary<Vector2Int, (List<Vector3> p, List<float> s)>();
            int target = def.kind == TrackKind.Touge ? 320 : 0, placed = 0;
            for (int attempt = 0; attempt < target * 40 && placed < target; attempt++)
            {
                float x = origin.x + (float)random.NextDouble() * size.x;
                float z = origin.y + (float)random.NextDouble() * size.y;
                float dist = index.NearestDistance(x, z, 60f, out int nearest);
                if (dist < w + 3f || dist > 60f || nearest < 0) continue;
                float dAlong = path.frames[nearest].distance;
                if (!plain(dAlong) || def.InFeature(TrackFeatureKind.Viewpoint, dAlong, 30f)) continue;
                if (hill != null && hill.TryHeight(x, z, out _)) continue;
                float y = TrackTerrain.Sample(heights, origin, size, x, z);
                bool inRiver = false;
                foreach (TrackTerrain.Valley v in landmarks.valleys) if (v.InRiver(x, z, y, 1.5f)) inRiver = true;
                if (inRiver) continue;
                float s = 0.4f + Mathf.Pow((float)random.NextDouble(), 2.2f) * 2.4f; // 小さい岩が多く、大きい岩は少し
                var key = new Vector2Int(Mathf.FloorToInt(x / 150f), Mathf.FloorToInt(z / 150f));
                if (!rockTiles.TryGetValue(key, out var tile)) rockTiles[key] = tile = (new List<Vector3>(), new List<float>());
                tile.p.Add(new Vector3(x, y - s * 0.25f, z)); // 少し地面に埋める
                tile.s.Add(s);
                placed++;
            }
            int n = 0;
            foreach (var pair in rockTiles)
                TrackSceneBuilder.MeshObject(root, "Rocks", TrackMeshBuilder.Rocks(pair.Value.p, pair.Value.s, $"{sceneName}_Rocks_{n++:00}"), palette.rock, false, store);
        }

        /// <summary>道の端の外（壁の 4m 外）の地面が、路面よりどれだけ高いか [m]。</summary>
        static float Rise(TrackPath path, int i, float side, float w, float[,] heights, Vector2 origin, Vector2 size)
        {
            TrackFrame f = path.frames[i];
            Vector3 p = f.position + Flat(f.right) * side * (w + 4f);
            return TrackTerrain.Sample(heights, origin, size, p.x, p.z) - f.position.y;
        }

        /// <summary>トンネルの入口の前後で、擁壁を立てる長さ [m]。</summary>
        const float PortalCutLength = 45f;

        /// <summary>トンネルの入口の前後の擁壁の高さ [m]。t = 0 が入口から一番遠い所、1 が入口。</summary>
        static float PortalCutHeight(float t) => Mathf.Lerp(0.6f, 5.5f, Mathf.Pow(Mathf.Clamp01(t), 1.6f));

        /// <summary>その距離に一番近い中心線の点の番号。</summary>
        static int FrameAt(TrackPath path, float distance)
        {
            int best = 0;
            float bestGap = float.MaxValue;
            for (int i = 0; i < path.Count; i++)
            {
                float gap = Mathf.Abs(path.frames[i].distance - distance);
                if (gap < bestGap) { bestGap = gap; best = i; }
            }
            return best;
        }

        /// <summary>擁壁（道のほうを向いた、高さの変わる壁）。山側の地面の高さに合わせ、両端は低くする。</summary>
        static void RetainingWall(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles, TrackPath path, int from, int to, float side,
                                  float w, float[,] heights, Vector2 origin, Vector2 size)
        {
            WallStrip(vertices, uvs, triangles, path, from, to, side, w, (k, count) =>
            {
                float rise = Rise(path, from + k, side, w, heights, origin, size);
                float ends = Mathf.Clamp01(Mathf.Min(k, count - 1 - k) / 4f); // 両端の 8m で低くする
                return Mathf.Lerp(0.6f, Mathf.Clamp(rise * 0.85f, 1.2f, 5f), ends);
            });
        }

        /// <summary>
        /// 道に沿った擁壁を1本作る（ガードレールの 1.1m 外、道のほうを向いた面）。
        /// topAt(k, count) は、from から k 番目の点での壁の高さ（路面から）[m]。
        /// </summary>
        static void WallStrip(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles, TrackPath path, int from, int to, float side,
                              float w, System.Func<int, int, float> topAt)
        {
            int start = vertices.Count;
            int count = to - from + 1;
            if (count < 2) return;
            for (int k = 0; k < count; k++)
            {
                TrackFrame f = path.frames[from + k];
                float top = topAt(k, count);
                Vector3 basePoint = f.position + Flat(f.right) * side * (w + 1.1f);
                vertices.Add(basePoint + Vector3.down * 0.8f);
                vertices.Add(basePoint + Vector3.up * top);
                uvs.Add(new Vector2(f.distance / 4f, -0.8f / 4f));
                uvs.Add(new Vector2(f.distance / 4f, top / 4f));
                if (k == 0) continue;
                int b0 = start + (k - 1) * 2, t0 = b0 + 1, b1 = start + k * 2, t1 = b1 + 1;
                // 道のほうを向く面（右側の壁は左向き、左側の壁は右向き）
                if (side > 0f) triangles.AddRange(new[] { b0, b1, t0, t0, b1, t1 });
                else triangles.AddRange(new[] { b0, t0, b1, b1, t0, t1 });
            }
        }

        // ---- 板と柱 ----

        /// <summary>
        /// 四角い板（表=矢羽根の絵、裏=灰色）。normal は表の向き（見る人のほう）。
        /// mirror なら絵を左右反転（左カーブの矢印は左向き）。
        /// </summary>
        static void Board(List<Vector3> v, List<Vector2> uv, List<int> front, List<int> back, Vector3 center, Vector3 normal,
                          float width, float height, bool mirror)
        {
            Vector3 viewerRight = Vector3.Cross(Vector3.up, -normal).normalized; // 見る人から見た右
            Vector3 r = viewerRight * width * 0.5f, u = Vector3.up * height * 0.5f;
            float u0 = mirror ? 1f : 0f, u1 = mirror ? 0f : 1f;
            int s = v.Count;
            v.Add(center - r - u); uv.Add(new Vector2(u0, 0));
            v.Add(center + r - u); uv.Add(new Vector2(u1, 0));
            v.Add(center - r + u); uv.Add(new Vector2(u0, 1));
            v.Add(center + r + u); uv.Add(new Vector2(u1, 1));
            front.AddRange(new[] { s, s + 2, s + 1, s + 1, s + 2, s + 3 });
            // 裏は少し後ろに、逆向きの面を作る
            Vector3 behind = -normal * 0.02f;
            int b = v.Count;
            for (int i = 0; i < 4; i++) { v.Add(v[s + i] + behind); uv.Add(Vector2.zero); }
            back.AddRange(new[] { b, b + 1, b + 2, b + 1, b + 3, b + 2 });
        }

        /// <summary>ひし形の標識（警戒標識）。mirror なら矢印を左右反転。</summary>
        static void Diamond(List<Vector3> v, List<Vector2> uv, List<int> front, List<int> back, Vector3 center, Vector3 normal,
                            float half, bool mirror)
        {
            Vector3 viewerRight = Vector3.Cross(Vector3.up, -normal).normalized;
            Vector3 r = viewerRight * half, u = Vector3.up * half;
            int s = v.Count;
            // 下・右・上・左 の頂点。絵（テクスチャ）は、ひし形の中に描いてある
            v.Add(center - u); uv.Add(new Vector2(0.5f, 0f));
            v.Add(center + r); uv.Add(new Vector2(mirror ? 0f : 1f, 0.5f));
            v.Add(center + u); uv.Add(new Vector2(0.5f, 1f));
            v.Add(center - r); uv.Add(new Vector2(mirror ? 1f : 0f, 0.5f));
            front.AddRange(new[] { s, s + 3, s + 1, s + 1, s + 3, s + 2 });
            Vector3 behind = -normal * 0.02f;
            int b = v.Count;
            for (int i = 0; i < 4; i++) { v.Add(v[s + i] + behind); uv.Add(Vector2.zero); }
            back.AddRange(new[] { b, b + 1, b + 3, b + 1, b + 2, b + 3 });
        }

        /// <summary>細い四角柱（標識の柱）。下は地面に埋める。</summary>
        static void Post(List<Vector3> v, List<Vector2> uv, List<int> tris, Vector3 foot, float height)
        {
            const float r = 0.045f;
            Vector3[] corners = { new Vector3(-r, 0, -r), new Vector3(r, 0, -r), new Vector3(r, 0, r), new Vector3(-r, 0, r) };
            int s = v.Count;
            foreach (Vector3 c in corners)
            {
                v.Add(foot + c + Vector3.down * 0.6f); uv.Add(Vector2.zero);
                v.Add(foot + c + Vector3.up * height); uv.Add(Vector2.zero);
            }
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                int b0 = s + i * 2, t0 = b0 + 1, b1 = s + j * 2, t1 = b1 + 1;
                tris.AddRange(new[] { b0, t0, b1, b1, t0, t1 });
            }
        }

        /// <summary>表と裏で材料の違うメッシュを1つ作る。</summary>
        static void MeshTwo(Transform parent, string name, List<Vector3> v, List<Vector2> uv, List<int> front, List<int> back,
                            Material frontMaterial, Material backMaterial, string meshName, List<Mesh> store)
        {
            if (front.Count == 0) return;
            var mesh = new Mesh { name = meshName };
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(front, 0);
            mesh.SetTriangles(back, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            GameObject go = TrackSceneBuilder.MeshObject(parent, name, mesh, frontMaterial, false, store);
            go.GetComponent<MeshRenderer>().sharedMaterials = new[] { frontMaterial, backMaterial };
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z).normalized;

        static Material Textured(string name, Texture2D texture, float smoothness)
        {
            string path = $"{SkidPadBuilder.MaterialDir}/{name}.mat";
            Material material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", smoothness);
            UnityEditor.AssetDatabase.CreateAsset(material, path);
            return material;
        }

        // ---- 模様（自分で描くので、素材の使用許諾の心配がない） ----

        static readonly Color SignYellow = new Color(0.98f, 0.78f, 0.05f);
        static readonly Color SignBlack = new Color(0.06f, 0.06f, 0.06f);

        /// <summary>矢羽根: 黄色の地に、右向きの黒い「く」の字の矢印。</summary>
        static Texture2D ChevronTexture() => TrackSceneBuilder.GeneratedTexture("CornerChevronSign", 64, 80, (x, y, r) =>
        {
            float u = (x + 0.5f) / 64f, v = (y + 0.5f) / 80f;
            // 「>」の形: 中心線 u = 0.3 + 0.35 * (1 - |v - 0.5| * 2) からの距離が太さ以内なら黒
            float centerU = 0.28f + 0.38f * (1f - Mathf.Abs(v - 0.5f) * 2f);
            bool arrow = Mathf.Abs(u - centerU) < 0.13f && v > 0.08f && v < 0.92f;
            bool border = u < 0.04f || u > 0.96f || v < 0.03f || v > 0.97f;
            return arrow || border ? SignBlack : SignYellow;
        });

        /// <summary>警戒標識: 黄色のひし形に黒いふち、右へ曲がる黒い矢印。ひし形の外は使わない。</summary>
        static Texture2D WarningTexture() => TrackSceneBuilder.GeneratedTexture("WarningCurveSign", 128, 128, (x, y, r) =>
        {
            float u = (x + 0.5f) / 128f, v = (y + 0.5f) / 128f;
            float diamond = Mathf.Abs(u - 0.5f) + Mathf.Abs(v - 0.5f);
            if (diamond > 0.47f) return SignBlack; // ふち
            if (diamond > 0.44f) return SignYellow;
            // 矢印: 下から上へ伸びて、右へ曲がる
            bool stem = Mathf.Abs(u - 0.42f) < 0.045f && v > 0.24f && v < 0.6f;
            bool arm = Mathf.Abs(v - 0.58f) < 0.045f && u > 0.40f && u < 0.6f;
            bool head = u >= 0.58f && u < 0.74f && Mathf.Abs(v - 0.58f) < 0.12f * (0.74f - u) / 0.16f;
            return stem || arm || head ? SignBlack : SignYellow;
        });

        /// <summary>擁壁: 灰色のコンクリートブロックを、半分ずつずらして積んだ模様。</summary>
        static Texture2D RetainingTexture() => TrackSceneBuilder.GeneratedTexture("RetainingBlocks", 128, 128, (x, y, r) =>
        {
            int row = y / 21;
            int xx = (x + (row % 2) * 16) % 32;
            bool joint = xx < 2 || y % 21 < 2;
            float n = joint ? 0.38f : 0.55f + (float)r.NextDouble() * 0.07f + Mathf.PerlinNoise(x * 0.1f, y * 0.1f) * 0.05f;
            return new Color(n * 0.97f, n, n * 0.94f);
        });
    }
}
