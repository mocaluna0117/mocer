using System.Collections.Generic;
using Mocer.Tracks;
using UnityEditor;
using UnityEngine;

namespace Mocer.EditorTools
{
    /// <summary>
    /// サーキット「湾岸」の景色を作る（シーン作成 TrackSceneBuilder から呼ばれる）。どれも飾りで、当たり判定はない。
    /// コースのタイヤバリア（壁）の内側には何も置かない（スタートの門の横の梁だけは、路面の上 5m 以上の高さを通る）。
    ///
    ///  ・海と岸壁: コースの南と東は海。岸壁の外の地形を海の底まで下げ、海面（波の模様つき）を張る。岸壁には手すり。
    ///  ・コースの設備: 屋根つきの観客席、ピットの建物（シャッターの並んだガレージ）と管制塔、スタートの門（スタートの信号）、
    ///    ブレーキの目安の看板（コーナーの手前 150 / 100 / 50m）、架空の広告の看板。
    ///  ・海辺: 観覧車、防波堤と灯台。
    ///  ・海の向こう: 東の埋立地（コンテナのふ頭・ガントリークレーン・倉庫・停泊中のコンテナ船）、南の埋立地（ビルの街並み）、
    ///    2つの埋立地を結ぶ斜張橋（しゃちょうきょう。塔からななめに張ったケーブルで橋桁をつる橋）、湾に浮かぶ船。
    ///
    /// 部品は「材料ごとに1つのメッシュ」にまとめる（画面に描く物の数を減らして、軽くするため）。
    /// 模様（テクスチャ）は全部コードで描くので、素材の使用許諾の心配がない。広告の名前はすべて架空。
    /// </summary>
    static class CircuitSceneryBuilder
    {
        // =====================================================================================
        // 配置（海岸線など）。地形と遠景の地面・木もこれを見る
        // =====================================================================================

        /// <summary>海岸線と、木を植えない所。</summary>
        public sealed class Layout
        {
            /// <summary>南の岸壁の海側の面の z [m]。これより南は海。</summary>
            public float quaySouthZ;
            /// <summary>東の岸壁の海側の面の x [m]。これより東は海。</summary>
            public float quayEastX;
            /// <summary>岸壁の上（陸）の高さ・海面の高さ・海の底の高さ [m]。</summary>
            public float landY, seaY, seabedY;
            /// <summary>コースの範囲（中心線の xz の最小・最大）。</summary>
            public Vector2 trackMin, trackMax;
            /// <summary>木を植えない範囲（観客席・ピット・観覧車など。xz の長方形）。</summary>
            public readonly List<Rect> noTrees = new List<Rect>();

            /// <summary>岸壁の上のコンクリートの幅 [m]（海側の面から陸のほうへ）。</summary>
            public const float ApronWidth = 8f;

            /// <summary>(x, z) が海か（margin [m] だけ陸側まで海とみなす）。</summary>
            public bool IsSea(float x, float z, float margin = 0f) => z < quaySouthZ + margin || x > quayEastX - margin;

            /// <summary>(x, z) に木を植えてはいけないか（海・岸壁の近く・建物）。</summary>
            public bool BlocksTree(float x, float z)
            {
                if (IsSea(x, z, ApronWidth + 6f)) return true;
                foreach (Rect r in noTrees) if (r.Contains(new Vector2(x, z))) return true;
                return false;
            }
        }

        /// <summary>コースの形から海岸線を決める。南の岸壁はメインストレートの 70m 南、東の岸壁は 1 コーナーの 75m 東。</summary>
        public static Layout CreateLayout(TrackDefinition def, TrackPath path)
        {
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            float sumY = 0f;
            foreach (TrackFrame f in path.frames)
            {
                min = Vector2.Min(min, new Vector2(f.position.x, f.position.z));
                max = Vector2.Max(max, new Vector2(f.position.x, f.position.z));
                sumY += f.position.y;
            }
            float landY = sumY / path.Count - def.terrainDrop;
            return new Layout
            {
                quaySouthZ = min.y - 70f,
                quayEastX = max.x + 75f,
                landY = landY,
                seaY = landY - 1.8f,  // 岸壁の上から海面まで 1.8m
                seabedY = landY - 8f,
                trackMin = min,
                trackMax = max
            };
        }

        /// <summary>
        /// 地形の高さを海に合わせて直す（シーン作成の地形づくりから呼ばれる）。
        /// 岸壁の外は海の底まで下げ、岸壁の近く（陸側 35m）は岸壁の上の高さへなだらかにそろえる。
        /// コースの壁の内側（中心線から WallDistance 以内）は変えない（岸壁は壁から 50m 以上離れている）。
        /// </summary>
        public static void CarveSea(Layout bay, float[,] heights, Vector2 origin, Vector2 size)
        {
            int res = heights.GetLength(0);
            for (int iz = 0; iz < res; iz++)
            {
                float z = origin.y + size.y * iz / (res - 1);
                for (int ix = 0; ix < res; ix++)
                {
                    float x = origin.x + size.x * ix / (res - 1);
                    // 岸壁の海側の面からの、陸側への距離 [m]（負なら海の上）
                    float inland = Mathf.Min(z - bay.quaySouthZ, bay.quayEastX - x);
                    if (inland < Layout.ApronWidth * 0.5f) { heights[iz, ix] = bay.seabedY; continue; } // 岸壁のコンクリートの下に隠れる
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Layout.ApronWidth, Layout.ApronWidth + 35f, inland));
                    heights[iz, ix] = Mathf.Lerp(bay.landY - 0.05f, heights[iz, ix], t);
                }
            }
        }

        /// <summary>
        /// 遠景の地面（地形の外）: 陸の部分（北と西）は草の地面、南と東は海面。どちらも当たり判定なし。
        /// </summary>
        public static void FarGroundAndSea(Layout bay, Vector2 origin, Vector2 size, Material grassMaterial, string sceneName, List<Mesh> store)
        {
            const float extent = 4000f;
            Vector2 center = origin + size * 0.5f;
            // 陸: x < 東の岸壁、z > 南の岸壁（岸壁のコンクリートの下にもぐる所まで）
            float x0 = center.x - extent, x1 = bay.quayEastX - Layout.ApronWidth * 0.5f;
            float z0 = bay.quaySouthZ + Layout.ApronWidth * 0.5f, z1 = center.y + extent;
            GameObject land = TrackSceneBuilder.MeshObject(null, "FarGround",
                FlatQuad(x0, z0, x1, z1, bay.landY - 0.3f, 20f, $"{sceneName}_FarGround"), grassMaterial, false, store);
            land.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // 海: 全体に1枚（陸の地面と地形の下にもぐる所は見えない）
            GameObject sea = TrackSceneBuilder.MeshObject(null, "Sea",
                FlatQuad(center.x - extent, center.y - extent, center.x + extent, center.y + extent, bay.seaY, 24f, $"{sceneName}_Sea"),
                SeaMaterial(), false, store);
            var seaRenderer = sea.GetComponent<MeshRenderer>();
            seaRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        internal static Mesh FlatQuad(float x0, float z0, float x1, float z1, float y, float tile, string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(new List<Vector3> { new Vector3(x0, y, z0), new Vector3(x1, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1) });
            mesh.SetUVs(0, new List<Vector2> { new Vector2(x0 / tile, z0 / tile), new Vector2(x1 / tile, z0 / tile), new Vector2(x0 / tile, z1 / tile), new Vector2(x1 / tile, z1 / tile) });
            mesh.SetTriangles(new[] { 0, 2, 1, 1, 2, 3 }, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents(); // 波の模様（ノーマルマップ）に要る
            mesh.RecalculateBounds();
            return mesh;
        }

        // =====================================================================================
        // 全体
        // =====================================================================================

        /// <summary>景色を全部作る。木を植えない範囲を bay.noTrees に足すので、木より先に呼ぶ。</summary>
        public static void Build(TrackDefinition def, TrackPath path, Layout bay, Vector2 origin, Vector2 size, float[,] heights,
                                 string sceneName, List<Mesh> store)
        {
            var root = new GameObject("CircuitScenery").transform;
            var near = new GameObject("Trackside").transform; // コースのすぐ近く（テストで壁の内側に入っていないか調べる）
            near.SetParent(root, false);
            var far = new GameObject("Bay").transform;        // 海辺と海の向こう
            far.SetParent(root, false);
            var m = new Materials();

            Quay(far, bay, origin, size, m, sceneName, store);
            Grandstand(near, def, path, bay, m, sceneName, store);
            PitAndTower(near, def, path, bay, m, sceneName, store);
            StartGantry(near, def, path, m, sceneName, store);
            BrakeBoards(near, def, path, m, sceneName, store);
            AdBoards(near, def, path, m, sceneName, store);
            FerrisWheel(far, def, path, bay, m, sceneName, store);
            Breakwater(far, bay, m, sceneName, store);
            PortIsland(far, bay, m, sceneName, store);
            CityIsland(far, bay, m, sceneName, store);
            BayBridge(far, bay, m, sceneName, store);
            Ships(far, bay, m, sceneName, store);
        }

        // =====================================================================================
        // 海と岸壁
        // =====================================================================================

        static void Quay(Transform parent, Layout bay, Vector2 origin, Vector2 size, Materials m, string sceneName, List<Mesh> store)
        {
            var concrete = new Batch();
            var metal = new Batch();
            float top = bay.landY + 0.1f, bottom = bay.seabedY - 1f;
            float far = 1500f; // 地形の外まで岸壁を延ばす長さ [m]
            float w = Layout.ApronWidth;
            // 南の岸壁（西の端から、東の岸壁まで）
            float sx0 = origin.x - far, sx1 = bay.quayEastX;
            concrete.Box(new Vector3((sx0 + sx1) * 0.5f, (top + bottom) * 0.5f, bay.quaySouthZ + w * 0.5f), Quaternion.identity,
                         new Vector3(sx1 - sx0, top - bottom, w), Uv.Meters(4f, 4f));
            // 東の岸壁（南の岸壁から、北の端まで）
            float ez0 = bay.quaySouthZ, ez1 = origin.y + size.y + far;
            concrete.Box(new Vector3(bay.quayEastX - w * 0.5f, (top + bottom) * 0.5f, (ez0 + ez1) * 0.5f), Quaternion.identity,
                         new Vector3(w, top - bottom, ez1 - ez0), Uv.Meters(4f, 4f));

            // 手すり（地形のある範囲だけ）: 2.5m ごとの柱と、2本の横棒
            Vector2 a = new Vector2(origin.x, bay.quaySouthZ + 0.4f), b = new Vector2(bay.quayEastX - 0.4f, bay.quaySouthZ + 0.4f);
            Vector2 c = new Vector2(bay.quayEastX - 0.4f, origin.y + size.y);
            Railing(metal, a, b, top);
            Railing(metal, b, c, top);
            concrete.Emit(parent, "Quay", m.concrete, true, $"{sceneName}_Quay", store);
            metal.Emit(parent, "QuayRailing", m.palette, false, $"{sceneName}_QuayRailing", store);
        }

        static void Railing(Batch batch, Vector2 from, Vector2 to, float baseY)
        {
            Vector3 p0 = new Vector3(from.x, baseY, from.y), p1 = new Vector3(to.x, baseY, to.y);
            float length = Vector3.Distance(p0, p1);
            int posts = Mathf.Max(1, Mathf.RoundToInt(length / 2.5f));
            Uv white = Uv.Point(Palette.LightGrey);
            for (int i = 0; i <= posts; i++)
            {
                Vector3 p = Vector3.Lerp(p0, p1, (float)i / posts);
                batch.Box(p + Vector3.up * 0.55f, Quaternion.identity, new Vector3(0.07f, 1.1f, 0.07f), white);
            }
            batch.Beam(p0 + Vector3.up * 1.1f, p1 + Vector3.up * 1.1f, 0.06f, white);
            batch.Beam(p0 + Vector3.up * 0.6f, p1 + Vector3.up * 0.6f, 0.05f, white);
        }

        // =====================================================================================
        // コースの設備
        // =====================================================================================

        /// <summary>メインストレートの外側（南）の、屋根つきの観客席。22 段で、席の色は帯になっている。</summary>
        static void Grandstand(Transform parent, TrackDefinition def, TrackPath path, Layout bay, Materials m, string sceneName, List<Mesh> store)
        {
            TrackFrame f = path.Evaluate(def.startDistance + 60f);
            Vector3 fwd = Flat(f.forward), right = Flat(f.right);
            Quaternion q = Quaternion.LookRotation(fwd, Vector3.up);
            float w = def.WallDistance, length = 140f;
            var concrete = new Batch();
            var seats = new Batch();
            var metal = new Batch();
            const int rows = 22;
            for (int i = 0; i < rows; i++)
            {
                float lateral = w + 5f + i * 0.85f, h = 0.6f + i * 0.5f;
                // 段（コンクリート）。下は地面にもぐらせる
                concrete.Box(f.position + right * (lateral + 0.425f) + Vector3.up * ((h - 1f) * 0.5f), q, new Vector3(0.85f, h + 1f, length), Uv.Meters(4f, 4f));
                // 席: 10m ごとの区画（間は通路）。色は 下から 青・白・赤・紺 の帯
                Palette color = i < 6 ? Palette.Blue : i < 9 ? Palette.White : i < 12 ? Palette.Red : Palette.Navy;
                for (float s = -length * 0.5f + 0.75f; s + 9.25f <= length * 0.5f; s += 10f)
                    seats.Box(f.position + right * (lateral + 0.5f) + fwd * (s + 4.6f) + Vector3.up * (h + 0.22f), q,
                              new Vector3(0.45f, 0.45f, 9.2f), Uv.Point(color));
            }
            float back = w + 5f + rows * 0.85f + 0.5f, wallTop = 0.6f + rows * 0.5f + 2.5f;
            // 後ろの壁と、両端の壁
            concrete.Box(f.position + right * back + Vector3.up * ((wallTop - 1f) * 0.5f), q, new Vector3(1f, wallTop + 1f, length + 1f), Uv.Meters(4f, 4f));
            foreach (float end in new[] { -1f, 1f })
                concrete.Box(f.position + right * (w + 4.5f + (back - w - 4.5f) * 0.5f) + fwd * end * (length * 0.5f + 0.5f) + Vector3.up * ((wallTop - 1f) * 0.5f), q,
                             new Vector3(back - w - 4f, wallTop + 1f, 1f), Uv.Meters(4f, 4f));
            // 屋根: 後ろの壁から前へ張り出す（前に柱のない、片持ちの屋根）。壁の上の柱から、ななめの棒でつる
            float roofY = wallTop + 1f;
            metal.Box(f.position + right * (w + 3.5f + (back - w - 3.5f) * 0.5f) + Vector3.up * roofY, q, new Vector3(back - w - 2.5f, 0.5f, length + 4f), Uv.Point(Palette.White));
            for (float s = -length * 0.5f; s <= length * 0.5f + 0.1f; s += 20f)
            {
                Vector3 mast = f.position + right * back + fwd * s + Vector3.up * (roofY + 6f);
                metal.Box(mast - Vector3.up * 3.5f, q, new Vector3(0.6f, 7f, 0.6f), Uv.Point(Palette.LightGrey));
                metal.Beam(mast, f.position + right * (w + 4f) + fwd * s + Vector3.up * (roofY + 0.25f), 0.25f, Uv.Point(Palette.LightGrey));
            }
            concrete.Emit(parent, "Grandstand", m.concrete, true, $"{sceneName}_Grandstand", store);
            seats.Emit(parent, "GrandstandSeats", m.palette, false, $"{sceneName}_GrandstandSeats", store);
            metal.Emit(parent, "GrandstandRoof", m.palette, true, $"{sceneName}_GrandstandRoof", store);
            bay.noTrees.Add(FootprintRect(f.position, fwd, right, -length * 0.5f - 8f, length * 0.5f + 8f, w + 2f, back + 8f));
        }

        /// <summary>メインストレートの内側（北）のピットの建物（1階はシャッターの並んだガレージ、2階はガラス張り）と、管制塔。</summary>
        static void PitAndTower(Transform parent, TrackDefinition def, TrackPath path, Layout bay, Materials m, string sceneName, List<Mesh> store)
        {
            TrackFrame f = path.Evaluate(def.startDistance + 60f);
            Vector3 fwd = Flat(f.forward), right = Flat(f.right);
            Quaternion q = Quaternion.LookRotation(fwd, Vector3.up);
            float w = def.WallDistance, length = 160f;
            float front = -(w + 4f), depth = 12f; // 建物の前（コース側）の面の横の位置（左が負）
            Vector3 center = f.position + right * (front - depth * 0.5f);
            var concrete = new Batch();
            var shutters = new Batch();
            var glass = new Batch();
            // 建物の箱（1階 5m・2階 4.5m）と、コース側へ張り出す屋根
            concrete.Box(center + Vector3.up * 4.25f, q, new Vector3(depth, 10.5f, length), Uv.Meters(4f, 4f));
            concrete.Box(f.position + right * (front - depth * 0.5f + 1.5f) + Vector3.up * 9.9f, q, new Vector3(depth + 3f, 0.5f, length + 2f), Uv.Meters(4f, 4f));
            // コース側の面: 1階はガレージのシャッター（6m で1区画）、2階はガラス
            Vector3 faceNormal = right; // 建物は左にあり、コースのほう（右）を向く
            shutters.Quad(f.position + right * (front + 0.02f) + Vector3.up * 2.5f, faceNormal, Vector3.up, length, 5f, new Rect(0f, 0f, length / 6f, 1f));
            glass.Quad(f.position + right * (front + 0.02f) + Vector3.up * 7.25f, faceNormal, Vector3.up, length, 4.5f, new Rect(0f, 0f, length / 25.6f, 0.125f)); // 窓1段ぶん

            // 管制塔: ピットの建物のスタート側の端
            Vector3 towerBase = f.position + fwd * (-length * 0.5f - 9f) + right * (front - 7f);
            concrete.Box(towerBase + Vector3.up * 10.5f, q, new Vector3(9f, 23f, 9f), Uv.Meters(4f, 4f));
            glass.Box(towerBase + Vector3.up * 24.5f, q, new Vector3(11f, 5f, 11f), Uv.Meters(25.6f, 28.8f), Faces.Sides);
            concrete.Box(towerBase + Vector3.up * 27.3f, q, new Vector3(12.5f, 0.6f, 12.5f), Uv.Meters(4f, 4f));

            concrete.Emit(parent, "PitBuilding", m.concrete, true, $"{sceneName}_PitBuilding", store);
            shutters.Emit(parent, "PitGarages", m.shutters, false, $"{sceneName}_PitGarages", store);
            glass.Emit(parent, "PitGlass", m.windowsBlue, false, $"{sceneName}_PitGlass", store);

            // 屋根の上の看板（紺の板に白い文字。コースに向ける）
            var sign = new Batch();
            // 屋根の前の端（コース側へ 3m 張り出した所）に立てる。奥に立てると、下から見たとき屋根に隠れる
            sign.Box(f.position + right * (front + 2.85f) + fwd * 30f + Vector3.up * 11.9f, q, new Vector3(0.3f, 3f, 22f), Uv.Point(Palette.Navy));
            sign.Emit(parent, "PitSign", m.palette, true, $"{sceneName}_PitSign", store);
            TrackLandmarkBuilder.Label(parent, "湾岸サーキット", f.position + right * (front + 3.05f) + fwd * 30f + Vector3.up * 11.8f, right, 2.2f, Color.white);
            bay.noTrees.Add(FootprintRect(f.position, fwd, right, -length * 0.5f - 22f, length * 0.5f + 8f, front - depth - 10f, front + 2f));
        }

        /// <summary>スタートラインの上の門（両側の柱と、コースをまたぐ梁、スタートの信号の板）。</summary>
        static void StartGantry(Transform parent, TrackDefinition def, TrackPath path, Materials m, string sceneName, List<Mesh> store)
        {
            TrackFrame f = path.Evaluate(def.startDistance);
            Vector3 fwd = Flat(f.forward), right = Flat(f.right);
            Quaternion q = Quaternion.LookRotation(fwd, Vector3.up);
            float w = def.WallDistance, beamY = 8.2f;
            var b = new Batch();
            Uv grey = Uv.Point(Palette.DarkGrey);
            foreach (float side in new[] { -1f, 1f })
                b.Box(f.position + right * side * (w + 1.8f) + Vector3.up * 4.3f, q, new Vector3(0.9f, 9.6f, 0.9f), grey); // 下の 0.6m は地面の中
            b.Box(f.position + Vector3.up * beamY, q, new Vector3(2f * (w + 2.3f), 1.2f, 1f), grey);
            // 信号の板（梁の下、コースの真ん中）と、5つの赤い灯り（スタートの列のほうを向く）
            b.Box(f.position + Vector3.up * (beamY - 1.35f), q, new Vector3(5.5f, 1.4f, 0.5f), Uv.Point(Palette.Black));
            for (int i = 0; i < 5; i++)
                b.Box(f.position + right * ((i - 2) * 1f) + Vector3.up * (beamY - 1.35f) - fwd * 0.27f, q, new Vector3(0.6f, 0.6f, 0.1f), Uv.Point(Palette.Red));
            b.Emit(parent, "StartGantry", m.palette, true, $"{sceneName}_StartGantry", store);
            TrackLandmarkBuilder.Label(parent, "MOCER", f.position + Vector3.up * (beamY + 0.05f) - fwd * 0.52f, -fwd, 1.0f, Color.white);
        }

        /// <summary>
        /// ブレーキの目安の看板: 走行ラインで 40km/h 以上の減速が要るコーナーの手前 150 / 100 / 50m に、
        /// 外側（コーナーの手前で走っている側）に立てる。白い板に黒い数字（コーナーの入口までの距離）。
        /// </summary>
        static void BrakeBoards(Transform parent, TrackDefinition def, TrackPath path, Materials m, string sceneName, List<Mesh> store)
        {
            var group = new GameObject("BrakeBoards").transform;
            group.SetParent(parent, false);
            float w = def.WallDistance;
            int count = 0;
            var entries = new List<string>();
            List<BrakeZone> zones = FindBrakeZones(path, def.HalfWidth);
            foreach (BrakeZone z in zones)
            {
                // 前のコーナーの一番遅い所から 60m 以上離れた看板だけを置く（前のコーナーの出口に立つと、どのコーナーの看板かわからない）。
                // 100m の看板も置けない短い区間（看板が 1 枚だけになる所）には置かない
                if (z.room - 100f < 60f) continue;
                entries.Add($"{z.entry:0}m");
                float outside = -z.sign; // 右カーブなら外側は左
                int n = 0;
                foreach (int meters in new[] { 150, 100, 50 })
                {
                    if (z.room - meters < 60f) { n++; continue; }
                    // 看板ごとに別の物にする（まとめると外側の箱がコース全体を囲み、テストで「壁の内側に入っていない」を確かめられない）
                    var faces = new Batch();
                    var posts = new Batch();
                    TrackFrame g = path.Evaluate(Mathf.Repeat(z.entry - meters, path.Length));
                    Vector3 fwd = Flat(g.forward), right = Flat(g.right);
                    Vector3 foot = g.position + right * outside * (w + 0.9f);
                    Vector3 normal = (-fwd - right * outside * 0.25f).normalized; // 走ってくる車のほう（少しコースの内側）を向く
                    // 数字の板（atlas の 3 段のうち、上から 150・100・50）
                    float v0 = 2f - n; // 150 → 上の段、50 → 下の段
                    // 板は幅 2.2m・高さ 1.5m（遠くからでも数字が読めるように、はじめの 1.6 × 1.1m から大きくした）
                    faces.Quad(foot + Vector3.up * 2.25f, normal, Vector3.up, 2.2f, 1.5f, new Rect(0f, v0 / 3f, 1f, 1f / 3f));
                    posts.Box(foot + Vector3.up * 2.25f - normal * 0.06f, Quaternion.LookRotation(normal, Vector3.up), new Vector3(2.3f, 1.6f, 0.1f), Uv.Point(Palette.DarkGrey));
                    posts.Box(foot + Vector3.up * 0.75f - normal * 0.08f, Quaternion.LookRotation(normal, Vector3.up), new Vector3(0.14f, 2.3f, 0.14f), Uv.Point(Palette.DarkGrey));
                    faces.Emit(group, $"BrakeBoard{meters}", m.brakeBoards, false, $"{sceneName}_BrakeBoard_{count}", store);
                    posts.Emit(group, $"BrakeBoardBack{meters}", m.palette, false, $"{sceneName}_BrakeBoardBack_{count}", store);
                    count++;
                    n++;
                }
            }
            Debug.Log($"[MOCER] ブレーキの目安の看板: {count} 枚（コーナーの入口 {string.Join(", ", entries)}）");
        }

        /// <summary>メインストレートの広告の看板（名前はすべて架空。MOCA は作者の愛犬の名前から）。</summary>
        static void AdBoards(Transform parent, TrackDefinition def, TrackPath path, Materials m, string sceneName, List<Mesh> store)
        {
            var group = new GameObject("AdBoards").transform;
            group.SetParent(parent, false);
            var boards = new Dictionary<float, Batch> { { 1f, new Batch() }, { -1f, new Batch() } }; // 右側・左側で別の物に
            float w = def.WallDistance;
            var ads = new (float at, float side, string text, Palette back, Color ink)[]
            {
                (170f, 1f, "MOCER", Palette.Red, Color.white),
                (192f, 1f, "MOCA OIL", Palette.Yellow, new Color(0.08f, 0.08f, 0.08f)),
                (214f, 1f, "KAZE 200T", Palette.Blue, Color.white),
                (250f, -1f, "WANGAN BAY", Palette.Navy, Color.white),
                (272f, -1f, "TSUMUJI", Palette.Green, Color.white),
                (294f, -1f, "BAY RADIO 82.5", Palette.Orange, Color.white),
            };
            foreach (var ad in ads)
            {
                TrackFrame f = path.Evaluate(def.startDistance + ad.at);
                Vector3 fwd = Flat(f.forward), right = Flat(f.right);
                Vector3 normal = -right * ad.side; // コースのほうを向く
                Vector3 center = f.position + right * ad.side * (w + 0.9f) + Vector3.up * 2.05f;
                Quaternion q = Quaternion.LookRotation(normal, Vector3.up);
                boards[ad.side].Box(center, q, new Vector3(12f, 1.7f, 0.2f), Uv.Point(ad.back));
                foreach (float s in new[] { -5f, 5f })
                    boards[ad.side].Box(f.position + right * ad.side * (w + 1.0f) + fwd * s + Vector3.up * 0.6f, q, new Vector3(0.15f, 2.4f, 0.15f), Uv.Point(Palette.DarkGrey));
                TrackLandmarkBuilder.Label(group, ad.text, center + normal * 0.12f - Vector3.up * 0.05f, normal, 1.0f, ad.ink);
            }
            boards[1f].Emit(group, "AdBoardsRight", m.paletteLit, false, $"{sceneName}_AdBoardsRight", store);
            boards[-1f].Emit(group, "AdBoardsLeft", m.paletteLit, false, $"{sceneName}_AdBoardsLeft", store);
        }

        // =====================================================================================
        // 海辺: 観覧車・防波堤と灯台
        // =====================================================================================

        /// <summary>メインストレートの南、岸壁の手前に立つ観覧車（直径 84m、ゴンドラ 32 個）。輪はコースのほうを向く。</summary>
        static void FerrisWheel(Transform parent, TrackDefinition def, TrackPath path, Layout bay, Materials m, string sceneName, List<Mesh> store)
        {
            TrackFrame f = path.Evaluate(def.startDistance + 330f);
            Vector3 along = Flat(f.forward), axis = Flat(f.right); // 輪の面は道に沿い、軸はコースと直角
            float baseZ = bay.quaySouthZ + Layout.ApronWidth + 17f;
            // 道の向きに沿って、南の岸壁の 17m 手前（陸側）に置く
            float lateral = Vector3.Dot(new Vector3(0f, 0f, baseZ) - new Vector3(0f, 0f, f.position.z), axis);
            Vector3 ground = f.position + axis * lateral;
            ground.y = bay.landY;
            const float radius = 42f, hubHeight = 50f;
            Vector3 hub = ground + Vector3.up * hubHeight;
            var frame = new Batch();
            var cabins = new Batch();
            Uv white = Uv.Point(Palette.White);
            const int segments = 48, spokes = 24, gondolas = 32;
            foreach (float side in new[] { -1.8f, 1.8f })
            {
                Vector3 c = hub + axis * side;
                for (int i = 0; i < segments; i++)
                {
                    float a0 = Mathf.PI * 2f * i / segments, a1 = Mathf.PI * 2f * (i + 1) / segments;
                    frame.Beam(c + Circle(along, a0) * radius, c + Circle(along, a1) * radius, 0.7f, white);
                }
                for (int i = 0; i < spokes; i++)
                    frame.Beam(c, c + Circle(along, Mathf.PI * 2f * i / spokes) * radius, 0.3f, white);
            }
            frame.Beam(hub - axis * 3f, hub + axis * 3f, 2.6f, Uv.Point(Palette.LightGrey)); // 軸
            // 支柱: 両側に A の字の形
            foreach (float side in new[] { -6f, 6f })
                foreach (float s in new[] { -22f, 22f })
                    frame.Beam(ground + axis * side + along * s - Vector3.up, hub + axis * Mathf.Sign(side) * 2.5f, 0.8f, white);
            // ゴンドラ: 輪の外側にぶら下がる。色は順番に変える
            Palette[] colors = { Palette.Red, Palette.Yellow, Palette.Blue, Palette.Green, Palette.Orange, Palette.Pink, Palette.SkyBlue, Palette.White };
            for (int i = 0; i < gondolas; i++)
            {
                Vector3 p = hub + Circle(along, Mathf.PI * 2f * i / gondolas) * radius - Vector3.up * 1.8f;
                cabins.Box(p, Quaternion.LookRotation(along, Vector3.up), new Vector3(2.6f, 2.6f, 2.2f), Uv.Point(colors[i % colors.Length]));
            }
            // 電球（夜に光る。ユーザーの希望、2026-12-03）: 2 枚の輪の外側の面に、ふちは暖かい白、スポークは虹の色で並べる。
            // 電球は輪の骨組みより少し外に出して、骨組みに埋もれないようにする
            var bulbs = new Batch();
            Palette[] rainbow = { Palette.Red, Palette.Orange, Palette.Yellow, Palette.Green, Palette.SkyBlue, Palette.Pink };
            Quaternion bulbRotation = Quaternion.LookRotation(along, Vector3.up);
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 c = hub + axis * side * 1.8f;
                const int rimBulbs = 96;
                for (int i = 0; i < rimBulbs; i++)
                    bulbs.Box(c + axis * side * 0.45f + Circle(along, Mathf.PI * 2f * i / rimBulbs) * radius, bulbRotation, new Vector3(0.45f, 0.45f, 0.45f), Uv.Point(Palette.Cream));
                for (int i = 0; i < spokes; i++)
                {
                    Vector3 dir = Circle(along, Mathf.PI * 2f * i / spokes);
                    for (float r = 5f; r < radius - 1.5f; r += 3f)
                        bulbs.Box(c + axis * side * 0.25f + dir * r, bulbRotation, new Vector3(0.35f, 0.35f, 0.35f), Uv.Point(rainbow[i % rainbow.Length]));
                }
            }
            bulbs.Emit(parent, "FerrisWheelLights", m.wheelLights, false, $"{sceneName}_FerrisWheelLights", store);
            // 乗り場の建物
            frame.Box(ground + Vector3.up * 2f, Quaternion.LookRotation(along, Vector3.up), new Vector3(16f, 6f, 30f), Uv.Point(Palette.Cream));
            // 影は落とさない（メインストレートの路面に太い影の縞ができて、走るときに見づらかったため）
            frame.Emit(parent, "FerrisWheel", m.palette, false, $"{sceneName}_FerrisWheel", store);
            cabins.Emit(parent, "FerrisWheelGondolas", m.palette, false, $"{sceneName}_FerrisWheelGondolas", store);
            Vector2 g2 = new Vector2(ground.x, ground.z);
            bay.noTrees.Add(new Rect(g2.x - 50f, g2.y - 14f, 100f, 28f));
        }

        static Vector3 Circle(Vector3 along, float angle) => along * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle);

        /// <summary>南の岸壁から海へ延びる防波堤と、先の赤い灯台（メインストレートから見える）。</summary>
        static void Breakwater(Transform parent, Layout bay, Materials m, string sceneName, List<Mesh> store)
        {
            var concrete = new Batch();
            var tower = new Batch();
            float x0 = Mathf.Lerp(bay.trackMin.x, bay.trackMax.x, 0.45f);
            float top = bay.seaY + 2.2f, bottom = bay.seabedY - 1f;
            float z0 = bay.quaySouthZ, z1 = bay.quaySouthZ - 230f, x1 = x0 + 230f;
            concrete.Box(new Vector3(x0, (top + bottom) * 0.5f, (z0 + z1) * 0.5f), Quaternion.identity, new Vector3(9f, top - bottom, z0 - z1 + 4.5f), Uv.Meters(4f, 4f));
            concrete.Box(new Vector3((x0 + x1) * 0.5f, (top + bottom) * 0.5f, z1), Quaternion.identity, new Vector3(x1 - x0 + 4.5f, top - bottom, 9f), Uv.Meters(4f, 4f));
            // 灯台: 赤い八角形の塔、白い見張り台、光る灯室
            Vector3 foot = new Vector3(x1, top, z1);
            tower.Prism(foot, 2.2f, 13f, 8, Uv.Point(Palette.Red));
            tower.Prism(foot + Vector3.up * 13f, 3f, 0.5f, 8, Uv.Point(Palette.White));
            tower.Prism(foot + Vector3.up * 16f, 1.8f, 0.8f, 8, Uv.Point(Palette.Red));
            var lamp = new Batch();
            lamp.Prism(foot + Vector3.up * 13.5f, 1.4f, 2.5f, 8, Uv.Point(Palette.White));
            concrete.Emit(parent, "Breakwater", m.concrete, true, $"{sceneName}_Breakwater", store);
            tower.Emit(parent, "Lighthouse", m.palette, true, $"{sceneName}_Lighthouse", store);
            lamp.Emit(parent, "LighthouseLamp", m.lamp, false, $"{sceneName}_LighthouseLamp", store);
        }

        // =====================================================================================
        // 海の向こう
        // =====================================================================================

        /// <summary>東の埋立地の西の端（岸壁）の x と、南北の範囲。</summary>
        static void PortExtent(Layout bay, out float west, out float east, out float south, out float north)
        {
            west = bay.quayEastX + 380f;
            east = west + 700f;
            south = bay.quaySouthZ - 250f;
            north = bay.trackMax.y + 500f;
        }

        /// <summary>東の埋立地: コンテナのふ頭（ガントリークレーン・積んだコンテナ）と倉庫。</summary>
        static void PortIsland(Transform parent, Layout bay, Materials m, string sceneName, List<Mesh> store)
        {
            PortExtent(bay, out float west, out float east, out float south, out float north);
            var ground = new Batch();
            var steel = new Batch();
            var boxes = new Batch();
            float top = bay.landY + 0.3f;
            ground.Box(new Vector3((west + east) * 0.5f, (top + bay.seabedY - 1f) * 0.5f, (south + north) * 0.5f), Quaternion.identity,
                       new Vector3(east - west, top - bay.seabedY + 1f, north - south), Uv.Meters(8f, 8f));

            // ガントリークレーン: 岸壁にそって 5 基。脚を岸壁にまたがせ、腕（ブーム）を海の上へ張り出す。赤白に塗り分け
            var random = new System.Random(5);
            for (int i = 0; i < 5; i++)
            {
                float z = Mathf.Lerp(south + 120f, north - 260f, i / 4f);
                Uv leg = Uv.Point(i % 2 == 0 ? Palette.Red : Palette.White), arm = Uv.Point(Palette.White);
                float lx0 = west + 6f, lx1 = west + 30f;
                foreach (float lx in new[] { lx0, lx1 })
                    foreach (float dz in new[] { -9f, 9f })
                        steel.Box(new Vector3(lx, top + 24f, z + dz), Quaternion.identity, new Vector3(1.6f, 48f, 1.6f), leg);
                foreach (float dz in new[] { -9f, 9f })
                    steel.Box(new Vector3((lx0 + lx1) * 0.5f, top + 46f, z + dz), Quaternion.identity, new Vector3(lx1 - lx0 + 1.6f, 2f, 1.6f), leg);
                // 腕: 海の上 60m から陸の 30m まで
                foreach (float dz in new[] { -4f, 4f })
                    steel.Box(new Vector3(west - 15f, top + 49f, z + dz), Quaternion.identity, new Vector3(90f, 2.2f, 1.4f), arm);
                steel.Box(new Vector3(west + 18f, top + 52.5f, z), Quaternion.identity, new Vector3(14f, 5f, 10f), Uv.Point(Palette.White)); // 機械室
                // 腕をつる A の字の柱と、ななめの綱
                Vector3 apex = new Vector3(west + 20f, top + 72f, z);
                foreach (float dz in new[] { -4f, 4f })
                {
                    steel.Beam(new Vector3(west + 12f, top + 50f, z + dz), apex, 1.2f, leg);
                    steel.Beam(new Vector3(west + 28f, top + 50f, z + dz), apex, 1.2f, leg);
                    steel.Beam(apex, new Vector3(west - 58f, top + 50f, z + dz), 0.35f, arm);
                    steel.Beam(apex, new Vector3(west + 40f, top + 50f, z + dz), 0.35f, arm);
                }
            }

            // コンテナ: 岸壁の後ろに、12m のコンテナを 1〜4 段に積んだ列
            Palette[] colors = { Palette.Red, Palette.Blue, Palette.Green, Palette.Orange, Palette.Rust, Palette.White, Palette.Teal, Palette.LightGrey, Palette.Navy };
            for (float x = west + 60f; x < west + 240f; x += 14f)
            {
                if (Mathf.Repeat(x - west, 70f) < 14f) continue; // 通路
                for (float z = south + 60f; z < south + 620f; z += 2.9f)
                {
                    if (Mathf.Repeat(z - south, 60f) < 8f) continue; // 通路
                    int levels = random.Next(0, 5);
                    for (int l = 0; l < levels; l++)
                        boxes.Box(new Vector3(x, top + 1.3f + l * 2.6f, z), Quaternion.identity, new Vector3(12.2f, 2.6f, 2.5f),
                                  Uv.Point(colors[random.Next(colors.Length)]), Faces.Sides | Faces.Top);
                }
            }
            // 倉庫: 奥のほうに大きな箱の建物
            for (int i = 0; i < 6; i++)
            {
                float z = Mathf.Lerp(south + 80f, north - 120f, i / 5f);
                Vector3 size = new Vector3(90f, 14f + (float)random.NextDouble() * 10f, 50f);
                steel.Box(new Vector3(west + 430f + (i % 2) * 120f, top + size.y * 0.5f, z), Quaternion.identity, size, Uv.Point(i % 2 == 0 ? Palette.Cream : Palette.LightGrey));
            }
            ground.Emit(parent, "PortIsland", m.concrete, false, $"{sceneName}_PortIsland", store);
            steel.Emit(parent, "PortCranes", m.palette, true, $"{sceneName}_PortCranes", store);
            boxes.Emit(parent, "PortContainers", m.palette, false, $"{sceneName}_PortContainers", store);
        }

        /// <summary>南の埋立地: ビルの街並み（真ん中ほど高い）。窓は夜になると灯って見える。</summary>
        static void CityIsland(Transform parent, Layout bay, Materials m, string sceneName, List<Mesh> store)
        {
            float north = bay.quaySouthZ - 850f, south = north - 320f;
            float west = bay.trackMin.x - 500f, east = bay.quayEastX + 700f;
            float top = bay.landY + 0.3f;
            var ground = new Batch();
            var roofs = new Batch();
            var windows = new[] { new Batch(), new Batch(), new Batch() };
            ground.Box(new Vector3((west + east) * 0.5f, (top + bay.seabedY - 1f) * 0.5f, (north + south) * 0.5f), Quaternion.identity,
                       new Vector3(east - west, top - bay.seabedY + 1f, north - south), Uv.Meters(8f, 8f));
            var random = new System.Random(17);
            float middle = (west + east) * 0.5f + 150f;
            for (float x = west + 30f; x < east - 30f; x += 55f)
            {
                for (float z = north - 30f; z > south + 30f; z -= 60f)
                {
                    if (random.NextDouble() < 0.18) continue;
                    float centerness = 1f - Mathf.Clamp01(Mathf.Abs(x - middle) / ((east - west) * 0.5f));
                    float h = 18f + (float)random.NextDouble() * 40f + Mathf.Pow((float)random.NextDouble(), 3f) * 150f * centerness;
                    Vector3 size = new Vector3(22f + (float)random.NextDouble() * 22f, h, 22f + (float)random.NextDouble() * 22f);
                    Vector3 c = new Vector3(x + (float)random.NextDouble() * 10f, top + h * 0.5f, z - (float)random.NextDouble() * 10f);
                    windows[random.Next(3)].Box(c, Quaternion.identity, size, Uv.Meters(25.6f, 28.8f), Faces.Sides);
                    roofs.Box(c, Quaternion.identity, size, Uv.Point(Palette.DarkGrey), Faces.Top);
                    // 高いビルには、屋上の機械室
                    if (h > 70f) roofs.Box(c + Vector3.up * (h * 0.5f + 2f), Quaternion.identity, new Vector3(size.x * 0.5f, 4f, size.z * 0.5f), Uv.Point(Palette.LightGrey));
                }
            }
            ground.Emit(parent, "CityIsland", m.concrete, false, $"{sceneName}_CityIsland", store);
            roofs.Emit(parent, "CityRoofs", m.palette, false, $"{sceneName}_CityRoofs", store);
            windows[0].Emit(parent, "CityBuildingsA", m.windowsWhite, false, $"{sceneName}_CityBuildingsA", store);
            windows[1].Emit(parent, "CityBuildingsB", m.windowsBlue, false, $"{sceneName}_CityBuildingsB", store);
            windows[2].Emit(parent, "CityBuildingsC", m.windowsBeige, false, $"{sceneName}_CityBuildingsC", store);
        }

        /// <summary>
        /// 南の埋立地と東の埋立地を結ぶ斜張橋（南北に約 600m 海をまたぐ）。高さ 120m の塔が 2 本、塔から橋桁へななめの綱を張る。
        /// メインストレートを東へ走ると、右前に見える。
        /// </summary>
        static void BayBridge(Transform parent, Layout bay, Materials m, string sceneName, List<Mesh> store)
        {
            PortExtent(bay, out float west, out _, out float portSouth, out _);
            float x = west + 330f; // コンテナ置き場（west+60〜240）と倉庫（west+385〜）の間
            float cityNorth = bay.quaySouthZ - 850f;
            float deckY = bay.seaY + 32f, ground = bay.landY + 0.3f;
            var concrete = new Batch();
            var cables = new Batch();
            Uv white = Uv.Point(Palette.White);
            // 橋桁の折れ線: 南の埋立地の上で地面から上がり、海の上は水平、東の埋立地の上で下りる
            var deck = new List<Vector3>
            {
                new Vector3(x, ground, cityNorth - 260f), new Vector3(x, deckY, cityNorth - 20f),
                new Vector3(x, deckY, portSouth + 20f), new Vector3(x, ground, portSouth + 260f)
            };
            for (int i = 0; i < deck.Count - 1; i++)
            {
                concrete.Beam(deck[i], deck[i + 1], 1f, white, new Vector2(24f, 2.6f));
                // 橋脚: 60m ごと
                float len = Vector3.Distance(deck[i], deck[i + 1]);
                for (float s = 60f; s < len - 10f; s += 60f)
                {
                    Vector3 p = Vector3.Lerp(deck[i], deck[i + 1], s / len);
                    float bottom = i == 1 ? bay.seabedY : ground - 1f;
                    if (p.y - bottom < 3f) continue;
                    concrete.Box(new Vector3(p.x, (p.y - 1.5f + bottom) * 0.5f, p.z), Quaternion.identity, new Vector3(4f, p.y - 1.5f - bottom, 6f), white);
                }
            }
            // 塔（H の形）と、綱（塔の上から橋桁の両側へ、片側 6 本ずつ）
            float spanSouth = cityNorth - 20f, spanNorth = portSouth + 20f;
            foreach (float tz in new[] { Mathf.Lerp(spanSouth, spanNorth, 0.27f), Mathf.Lerp(spanSouth, spanNorth, 0.73f) })
            {
                foreach (float side in new[] { -14f, 14f })
                    concrete.Box(new Vector3(x + side, (bay.seabedY + deckY + 90f) * 0.5f, tz), Quaternion.identity, new Vector3(3.5f, deckY + 90f - bay.seabedY, 5f), white);
                concrete.Box(new Vector3(x, deckY - 3f, tz), Quaternion.identity, new Vector3(31f, 3f, 5f), white);
                concrete.Box(new Vector3(x, deckY + 84f, tz), Quaternion.identity, new Vector3(31f, 3f, 5f), white);
                foreach (float side in new[] { -12f, 12f })
                    foreach (float dir in new[] { -1f, 1f })
                        for (int k = 1; k <= 6; k++)
                            cables.Beam(new Vector3(x + side, deckY + 86f - k * 2.5f, tz), new Vector3(x + side, deckY + 1f, tz + dir * k * 22f), 0.9f, white);
            }
            concrete.Emit(parent, "BayBridge", m.palette, true, $"{sceneName}_BayBridge", store);
            cables.Emit(parent, "BayBridgeCables", m.palette, false, $"{sceneName}_BayBridgeCables", store);
        }

        /// <summary>東の埋立地に停泊しているコンテナ船と、湾の中の自動車運搬船。</summary>
        static void Ships(Transform parent, Layout bay, Materials m, string sceneName, List<Mesh> store)
        {
            PortExtent(bay, out float west, out _, out float south, out float north);
            var b = new Batch();
            var random = new System.Random(3);
            // コンテナ船（全長 230m）: 岸壁に横付け。船体は紺、甲板にコンテナ、後ろに白い船橋
            float shipX = west - 22f, shipZ = Mathf.Lerp(south, north, 0.42f);
            b.Box(new Vector3(shipX, bay.seaY + 3f, shipZ), Quaternion.identity, new Vector3(32f, 14f, 230f), Uv.Point(Palette.Navy));
            b.Box(new Vector3(shipX, bay.seaY - 3f, shipZ), Quaternion.identity, new Vector3(32.2f, 3f, 230.2f), Uv.Point(Palette.Rust)); // 喫水線の下の赤
            b.Box(new Vector3(shipX, bay.seaY + 20f, shipZ - 95f), Quaternion.identity, new Vector3(30f, 20f, 14f), Uv.Point(Palette.White));
            Palette[] colors = { Palette.Red, Palette.Blue, Palette.Green, Palette.Orange, Palette.Rust, Palette.White, Palette.Teal };
            for (float z = shipZ - 80f; z < shipZ + 105f; z += 13f)
                for (float x = shipX - 13f; x <= shipX + 13.1f; x += 2.6f)
                {
                    int levels = random.Next(1, 5);
                    for (int l = 0; l < levels; l++)
                        b.Box(new Vector3(x, bay.seaY + 11.3f + l * 2.6f, z), Quaternion.identity, new Vector3(2.5f, 2.6f, 12.2f), Uv.Point(colors[random.Next(colors.Length)]));
                }
            // フェリー: 湾の中、南東の沖。紺の船体に、段々の白い客室と煙突
            Vector3 c = new Vector3(bay.quayEastX + 170f, bay.seaY, bay.quaySouthZ - 330f);
            Quaternion q = Quaternion.Euler(0f, 105f, 0f);
            b.Box(c + Vector3.up * 3f, q, new Vector3(20f, 8f, 110f), Uv.Point(Palette.Navy));
            b.Box(c + q * new Vector3(0f, 9f, -5f), q, new Vector3(18f, 4f, 80f), Uv.Point(Palette.White));
            b.Box(c + q * new Vector3(0f, 13f, -8f), q, new Vector3(16f, 4f, 58f), Uv.Point(Palette.White));
            b.Box(c + q * new Vector3(0f, 16.5f, 14f), q, new Vector3(14f, 3f, 10f), Uv.Point(Palette.SkyBlue)); // 船橋
            b.Box(c + q * new Vector3(0f, 19f, -22f), q, new Vector3(4f, 7f, 6f), Uv.Point(Palette.Red));       // 煙突
            b.Emit(parent, "Ships", m.palette, true, $"{sceneName}_Ships", store);
        }

        // =====================================================================================
        // 道具
        // =====================================================================================

        /// <summary>ブレーキで速さを落とす区間（走行ラインの「出してよい速さ」が大きく下がる所）。</summary>
        struct BrakeZone
        {
            public float brakeFrom;   // 減速を始める所 [m]（出してよい速さが下がり始める所）
            public float entry;       // コーナーの入口 [m]（看板の数字はここまでの距離）
            public float apex;        // 一番遅い所 [m]
            public float vMax, vMin;  // 減速の前と後の速さ [m/s]
            public float apexRadius;  // 一番遅い所でのラインの半径 [m]
            public float sign;        // 曲がる向き（中心線の曲がり具合の符号）
            public float room;        // 入口の手前で、前のコーナーにかからずに使える長さ [m]
        }

        /// <summary>
        /// 走行ライン（RacingLine）の「出してよい速さ」から、ブレーキの要る所を探す。
        /// 以前は「半径 90m よりきついカーブ」で探していて、メインストレートの先のゆるめの 1 コーナーを見落としていた。
        /// 速さが 40km/h 以上下がる所を減速区間とし、入口は「ラインの半径が、一番遅い所の半径の 2 倍より小さくなり始める所」とする。
        /// </summary>
        static List<BrakeZone> FindBrakeZones(TrackPath path, float halfWidth)
        {
            var line = new RacingLine(path, halfWidth, 1.7f);
            line.ComputeSpeeds(1.0f, 0.9f); // 良い状態のスポーツタイヤくらい（看板の位置を決めるだけなので目安）
            float[] v = line.TargetSpeed;
            int n = v.Length;
            int Wrap(int i) => ((i % n) + n) % n;
            var zones = new List<BrakeZone>();
            var apexes = new List<int>();
            // 一番遅い所（前後より遅い所）を探す
            for (int i = 0; i < n; i++)
            {
                if (v[i] > v[Wrap(i - 1)] || v[i] > v[Wrap(i + 1)]) continue;
                if (v[i] == v[Wrap(i - 1)]) continue; // 同じ速さが続くときは最初の 1 点だけ
                // 手前に向かって、速さが上がり続ける所までさかのぼる
                int j = i, steps = 0;
                while (steps < n && v[Wrap(j - 1)] >= v[j]) { j = Wrap(j - 1); steps++; }
                float drop = v[j] - v[i];
                if (drop * 3.6f < 40f) continue;
                apexes.Add(i);
                // 入口: 一番遅い所から手前へ、ラインの半径が一番遅い所の 2 倍より小さい間さかのぼる
                float r = line.radius[i];
                int e = i;
                for (int k = 0; k < steps && line.radius[Wrap(e - 1)] < r * 2f; k++) e = Wrap(e - 1);
                zones.Add(new BrakeZone
                {
                    brakeFrom = path.frames[j].distance,
                    entry = path.frames[e].distance,
                    apex = path.frames[i].distance,
                    vMax = v[j],
                    vMin = v[i],
                    apexRadius = r,
                    sign = Mathf.Sign(path.frames[i].curvature),
                });
            }
            // 入口の手前の余裕: ひとつ前の「一番遅い所」までの長さ（そこまでは前のコーナー）
            for (int k = 0; k < zones.Count; k++)
            {
                BrakeZone z = zones[k];
                float prevApex = zones[(k + zones.Count - 1) % zones.Count].apex;
                z.room = zones.Count == 1 ? path.Length : Mathf.Repeat(z.entry - prevApex, path.Length);
                zones[k] = z;
            }
            return zones;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z).normalized;

        /// <summary>道の向きに沿った長方形（along: 前後、across: 右が正）を、xz の外接長方形にする。</summary>
        static Rect FootprintRect(Vector3 origin, Vector3 fwd, Vector3 right, float along0, float along1, float across0, float across1)
        {
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            foreach (float a in new[] { along0, along1 })
                foreach (float c in new[] { across0, across1 })
                {
                    Vector3 p = origin + fwd * a + right * c;
                    min = Vector2.Min(min, new Vector2(p.x, p.z));
                    max = Vector2.Max(max, new Vector2(p.x, p.z));
                }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        // ---- 箱をまとめて1つのメッシュにする道具 ----

        [System.Flags]
        internal enum Faces { Top = 1, Bottom = 2, Sides = 4, All = 7 }

        /// <summary>面の模様（UV）の貼り方。</summary>
        internal struct Uv
        {
            public int mode;       // 0: 面ごとに 0〜1、1: メートル単位でくり返す、2: 全部の点を同じ色の所に
            public Vector2 value;  // mode 1: くり返しの大きさ [m]（横, 縦）、mode 2: 色の位置
            public static Uv Meters(float x, float y) => new Uv { mode = 1, value = new Vector2(x, y) };
            public static Uv Point(Palette color) => new Uv { mode = 2, value = Palettes.Coord(color) };
            public static Uv Unit => new Uv { mode = 0 };
        }

        internal sealed class Batch
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<Vector3> n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<int> t = new List<int>();

            /// <summary>
            /// 四角い面を1枚足す。center は面の中心、normal は表の向き、up は面の上の向き。
            /// uvRect は模様の範囲（x, y が始まり、width, height が大きさ）。
            /// </summary>
            public void Quad(Vector3 center, Vector3 normal, Vector3 up, float width, float height, Rect uvRect)
            {
                Vector3 right = Vector3.Cross(up, -normal).normalized; // 見る人から見た右
                Vector3 r = right * width * 0.5f, u = up.normalized * height * 0.5f;
                Face(center, normal, r, u, new Vector2(uvRect.xMin, uvRect.yMin), new Vector2(uvRect.xMax, uvRect.yMax));
            }

            void Face(Vector3 c, Vector3 normal, Vector3 r, Vector3 u, Vector2 uv0, Vector2 uv1)
            {
                int s = v.Count;
                v.Add(c - r - u); v.Add(c + r - u); v.Add(c + r + u); v.Add(c - r + u);
                for (int i = 0; i < 4; i++) n.Add(normal);
                uv.Add(new Vector2(uv0.x, uv0.y)); uv.Add(new Vector2(uv1.x, uv0.y)); uv.Add(new Vector2(uv1.x, uv1.y)); uv.Add(new Vector2(uv0.x, uv1.y));
                // 表から見て時計回り（Unity の表の向き）
                t.Add(s); t.Add(s + 3); t.Add(s + 2);
                t.Add(s); t.Add(s + 2); t.Add(s + 1);
            }

            /// <summary>箱を足す（rotation で向け、size は箱の大きさ）。faces で作る面を選べる。</summary>
            public void Box(Vector3 center, Quaternion rotation, Vector3 size, Uv mapping, Faces faces = Faces.All)
            {
                Vector3 ax = rotation * Vector3.right, ay = rotation * Vector3.up, az = rotation * Vector3.forward;
                Vector3 h = size * 0.5f;
                // 面ごとに、表の向き・面の上の向き・面の横の半分・縦の半分・表までの距離
                void Side(Vector3 normal, Vector3 up, float halfWidth, float halfHeight, float depth)
                {
                    Vector3 right = Vector3.Cross(up, -normal);
                    Vector2 uv0, uv1;
                    if (mapping.mode == 1) { uv0 = Vector2.zero; uv1 = new Vector2(halfWidth * 2f / mapping.value.x, halfHeight * 2f / mapping.value.y); }
                    else if (mapping.mode == 2) { uv0 = uv1 = mapping.value; }
                    else { uv0 = Vector2.zero; uv1 = Vector2.one; }
                    Face(center + normal * depth, normal, right * halfWidth, up * halfHeight, uv0, uv1);
                }
                if ((faces & Faces.Sides) != 0)
                {
                    Side(az, ay, h.x, h.y, h.z);
                    Side(-az, ay, h.x, h.y, h.z);
                    Side(ax, ay, h.z, h.y, h.x);
                    Side(-ax, ay, h.z, h.y, h.x);
                }
                if ((faces & Faces.Top) != 0) Side(ay, az, h.x, h.z, h.y);
                if ((faces & Faces.Bottom) != 0) Side(-ay, az, h.x, h.z, h.y);
            }

            /// <summary>2点を結ぶ細い角材（太さ thickness）。cross を渡すと、断面を（横, 縦）の大きさにする。</summary>
            public void Beam(Vector3 a, Vector3 b, float thickness, Uv mapping, Vector2 cross = default)
            {
                Vector3 d = b - a;
                if (d.sqrMagnitude < 1e-6f) return;
                Vector3 up = Mathf.Abs(Vector3.Dot(d.normalized, Vector3.up)) > 0.98f ? Vector3.forward : Vector3.up;
                Vector2 c = cross == default ? new Vector2(thickness, thickness) : cross;
                Box((a + b) * 0.5f, Quaternion.LookRotation(d, up), new Vector3(c.x, c.y, d.magnitude), mapping);
            }

            /// <summary>多角柱（灯台・係船柱など）。foot は底の中心。</summary>
            public void Prism(Vector3 foot, float radius, float height, int sides, Uv mapping)
            {
                float half = Mathf.PI / sides;
                float faceWidth = 2f * radius * Mathf.Sin(half), apothem = radius * Mathf.Cos(half);
                for (int i = 0; i < sides; i++)
                {
                    float a = Mathf.PI * 2f * i / sides + half;
                    Vector3 normal = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Box(foot + normal * (apothem - 0.01f) + Vector3.up * height * 0.5f, Quaternion.LookRotation(normal, Vector3.up),
                        new Vector3(faceWidth, height, 0.02f), mapping, Faces.Sides);
                }
                // ふた（上の面）: 真ん中の点から、角の点へ扇形に
                Vector2 cuv = mapping.mode == 2 ? mapping.value : new Vector2(0.5f, 0.5f);
                int s = v.Count;
                v.Add(foot + Vector3.up * height); n.Add(Vector3.up); uv.Add(cuv);
                for (int i = 0; i < sides; i++)
                {
                    float a = Mathf.PI * 2f * i / sides;
                    v.Add(foot + new Vector3(Mathf.Cos(a) * radius, height, Mathf.Sin(a) * radius)); n.Add(Vector3.up); uv.Add(cuv);
                }
                for (int i = 0; i < sides; i++) { t.Add(s); t.Add(s + 1 + (i + 1) % sides); t.Add(s + 1 + i); } // 上から見て時計回り
            }

            /// <summary>まとめた形を1つのメッシュにして置く（当たり判定なし）。</summary>
            public void Emit(Transform parent, string name, Material material, bool shadows, string meshName, List<Mesh> store)
            {
                if (t.Count == 0) return;
                var mesh = new Mesh { name = meshName };
                if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(t, 0);
                mesh.RecalculateBounds();
                GameObject go = TrackSceneBuilder.MeshObject(parent, name, mesh, material, false, store);
                if (!shadows) go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        // ---- 色の見本（1枚の小さな模様に、色を横に並べる。箱の全部の点をその色の所に合わせて塗る） ----

        internal enum Palette { White, LightGrey, DarkGrey, Black, Red, Blue, Navy, Yellow, Green, Orange, Pink, SkyBlue, Teal, Rust, Cream, Count }

        internal static class Palettes
        {
            public static readonly Color[] Colors =
            {
                new Color(0.92f, 0.92f, 0.9f), new Color(0.66f, 0.67f, 0.68f), new Color(0.22f, 0.23f, 0.25f), new Color(0.05f, 0.05f, 0.06f),
                new Color(0.78f, 0.1f, 0.1f), new Color(0.1f, 0.32f, 0.72f), new Color(0.07f, 0.12f, 0.3f), new Color(0.97f, 0.78f, 0.1f),
                new Color(0.12f, 0.5f, 0.24f), new Color(0.93f, 0.45f, 0.08f), new Color(0.93f, 0.5f, 0.62f), new Color(0.45f, 0.72f, 0.92f),
                new Color(0.08f, 0.5f, 0.52f), new Color(0.55f, 0.2f, 0.12f), new Color(0.88f, 0.84f, 0.72f)
            };

            public static Vector2 Coord(Palette color) => new Vector2(((int)color + 0.5f) / (int)Palette.Count, 0.5f);
        }

        // ---- 材料 ----

        internal sealed class Materials
        {
            public readonly Material palette, paletteLit, concrete, shutters, windowsWhite, windowsBlue, windowsBeige, brakeBoards, lamp, wheelLights;

            public Materials()
            {
                palette = Mat("BayPalette", Color.white, 0.35f, PaletteTexture());
                // 広告の看板用: 少し自分で光る（後ろから照らした看板。日かげでも色がくすまない）
                paletteLit = Mat("BayPaletteLit", Color.white, 0.35f, PaletteTexture(), PaletteTexture(), 0.45f);
                concrete = Mat("BayConcrete", Color.white, 0.12f, ConcreteTexture());
                shutters = Mat("BayShutters", Color.white, 0.4f, ShutterTexture());
                Texture2D lit = WindowLightTexture();
                windowsWhite = Mat("BayWindowsWhite", new Color(0.95f, 0.95f, 0.95f), 0.55f, WindowTexture(), lit, 0.7f);
                windowsBlue = Mat("BayWindowsBlue", new Color(0.72f, 0.8f, 0.92f), 0.7f, WindowTexture(), lit, 0.7f);
                windowsBeige = Mat("BayWindowsBeige", new Color(0.95f, 0.88f, 0.76f), 0.45f, WindowTexture(), lit, 0.7f);
                // ブレーキの目安の看板: 自分で光らせる（本物は光を跳ね返す反射材の板）。
                // 光らないと、太陽を背にした看板の表が影になって、数字が読めなかった（2026-12-03 のユーザーの声「逆光で全然なんだかわからない」）。
                // 光る模様に看板の模様そのものを使うので、白い所だけ光り、黒い数字は黒いまま
                Texture2D boards = BrakeBoardTexture();
                brakeBoards = Mat("BayBrakeBoards", Color.white, 0.3f, boards, boards, 0.85f);
                // 観覧車の電球: 色見本の色で光る（1 つの材料で何色も出せる）
                wheelLights = Mat("BayWheelLights", Color.white, 0.4f, PaletteTexture(), PaletteTexture(), 1.4f);
                lamp = Mat("BayLighthouseLamp", new Color(1f, 0.95f, 0.8f), 0.5f, null, null, 0f, new Color(1f, 0.92f, 0.7f) * 3f);
            }
        }

        internal static Material Mat(string name, Color color, float smoothness, Texture2D texture, Texture2D emissionMap = null, float emission = 0f, Color emissionColor = default)
        {
            string path = $"{SkidPadBuilder.MaterialDir}/{name}.mat";
            bool glows = emissionMap != null || emissionColor != default;
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            // 色・模様・光り方は、すでにある材料にも毎回入れ直す（ここの値を変えたら、シーンを作り直すだけで届くように）
            material.SetColor("_BaseColor", color);
            material.SetTexture("_BaseMap", texture);
            material.SetFloat("_Smoothness", smoothness);
            if (glows)
            {
                material.SetTexture("_EmissionMap", emissionMap);
                material.SetColor("_EmissionColor", emissionColor != default ? emissionColor : Color.white * emission);
                SkidPadBuilder.KeepEmission(material); // 光る設定（URP に消されないように入れる）。色の変更もいっしょに保存される
            }
            else
            {
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
            }
            return material;
        }

        /// <summary>海の材料: 深い青緑で、つるつる（空を映す）。波の凹凸の模様（ノーマルマップ）を貼る。</summary>
        internal static Material SeaMaterial()
        {
            string path = $"{SkidPadBuilder.MaterialDir}/BaySea.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "BaySea" };
            material.SetColor("_BaseColor", new Color(0.05f, 0.16f, 0.22f));
            material.SetFloat("_Smoothness", 0.86f);
            material.SetTexture("_BumpMap", WaveNormalTexture());
            material.SetFloat("_BumpScale", 0.45f);
            material.EnableKeyword("_NORMALMAP");
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        // ---- 模様 ----

        internal static Texture2D PaletteTexture() =>
            NoMipmaps(TrackSceneBuilder.GeneratedTexture("BayPalette", (int)Palette.Count, 4, (x, y, r) => Palettes.Colors[x], true));

        /// <summary>
        /// 縮小版の模様（ミップマップ）を作らないようにする。色の見本は、縮小すると隣の色と混ざって、遠くの物が濁った色になるため。
        /// </summary>
        internal static Texture2D NoMipmaps(Texture2D texture)
        {
            string path = AssetDatabase.GetAssetPath(texture);
            if (AssetImporter.GetAtPath(path) is TextureImporter importer && importer.mipmapEnabled)
            {
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            return texture;
        }

        internal static Texture2D ConcreteTexture() => TrackSceneBuilder.GeneratedTexture("BayConcrete", 128, 128, (x, y, r) =>
        {
            float n = 0.56f + (float)r.NextDouble() * 0.05f + Mathf.PerlinNoise(x * 0.06f, y * 0.06f) * 0.06f;
            if (x % 64 < 1 || y % 64 < 1) n -= 0.12f; // 板の継ぎ目
            return new Color(n, n * 1.0f, n * 0.97f);
        });

        /// <summary>ガレージのシャッター（1区画）: 両側の柱、横の筋の入ったシャッター、上の暗い帯。</summary>
        static Texture2D ShutterTexture() => TrackSceneBuilder.GeneratedTexture("BayGarageShutter", 128, 128, (x, y, r) =>
        {
            if (x < 10 || x >= 118) return new Color(0.6f, 0.6f, 0.6f);         // 柱
            if (y >= 108) return new Color(0.12f, 0.13f, 0.15f);                 // 上の帯
            float rib = y % 6 < 1 ? 0.58f : 0.74f;                              // シャッターの横の筋
            return new Color(rib, rib + 0.01f, rib + 0.03f);
        });

        /// <summary>1つの窓が灯っているか（窓の位置から決める。窓の絵と、光の絵で同じにするため）。</summary>
        internal static bool WindowLit(int cx, int cy) => Mathf.Repeat(Mathf.Sin(cx * 12.9898f + cy * 78.233f) * 43758.547f, 1f) < 0.28f;

        /// <summary>ビルの壁: 8×8 の窓。窓の外は明るい壁、窓は暗いガラス（いくつかは灯っている）。</summary>
        internal static Texture2D WindowTexture() => TrackSceneBuilder.GeneratedTexture("BayWindows", 128, 128, (x, y, r) =>
        {
            int cx = x / 16, cy = y / 16, px = x % 16, py = y % 16;
            bool glass = px >= 2 && px < 14 && py >= 4 && py < 13;
            if (!glass) return new Color(0.8f, 0.8f, 0.78f);
            if (WindowLit(cx, cy)) return new Color(0.85f, 0.78f, 0.58f);
            float g = 0.2f + (float)r.NextDouble() * 0.04f + py * 0.006f;
            return new Color(g, g + 0.04f, g + 0.09f);
        });

        internal static Texture2D WindowLightTexture() => TrackSceneBuilder.GeneratedTexture("BayWindowsLight", 128, 128, (x, y, r) =>
        {
            int px = x % 16, py = y % 16;
            bool glass = px >= 2 && px < 14 && py >= 4 && py < 13;
            return glass && WindowLit(x / 16, y / 16) ? new Color(1f, 0.82f, 0.5f) : Color.black;
        });

        /// <summary>ブレーキの目安の看板（上から 150・100・50 の3段）。白い地に黒い数字。</summary>
        static Texture2D BrakeBoardTexture() => TrackSceneBuilder.GeneratedTexture("BayBrakeBoards", 128, 240, (x, y, r) =>
        {
            int row = y / 80, ly = y % 80;
            string text = row == 2 ? "150" : row == 1 ? "100" : "50";
            if (x < 3 || x >= 125 || ly < 3 || ly >= 77) return new Color(0.1f, 0.1f, 0.1f); // ふち
            const int scale = 7, glyphW = 5 * scale, gap = 6;
            int total = text.Length * glyphW + (text.Length - 1) * gap;
            int left = (128 - total) / 2, bottom = (80 - 7 * scale) / 2;
            int gx = x - left, gy = ly - bottom;
            if (gx >= 0 && gy >= 0 && gy < 7 * scale)
            {
                int index = gx / (glyphW + gap), inGlyph = gx % (glyphW + gap);
                if (index < text.Length && inGlyph < glyphW && Digit(text[index], inGlyph / scale, 6 - gy / scale))
                    return new Color(0.06f, 0.06f, 0.06f);
            }
            return new Color(0.95f, 0.95f, 0.93f);
        }, true);

        /// <summary>5×7 の点で描いた数字（0・1・5 だけ）。col 0〜4、row 0〜6（上から）。</summary>
        static bool Digit(char c, int col, int row)
        {
            string[] glyph = c switch
            {
                '0' => new[] { "01110", "10001", "10011", "10101", "11001", "10001", "01110" },
                '1' => new[] { "00100", "01100", "00100", "00100", "00100", "00100", "01110" },
                _ => new[] { "11111", "10000", "11110", "00001", "00001", "10001", "01110" }, // 5
            };
            return glyph[row][col] == '1';
        }

        /// <summary>
        /// 海の波の凹凸（ノーマルマップ）。向きと細かさの違う正弦波を重ねて、端がつながる（くり返しても継ぎ目が出ない）模様にする。
        /// </summary>
        static Texture2D WaveNormalTexture()
        {
            string path = $"{SkidPadBuilder.GeneratedDir}/BaySeaWaves.png";
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;
            const int size = 256;
            // (横の波の数, 縦の波の数, 高さ)。波の数が整数なので、模様の端がつながる
            var waves = new (int kx, int ky, float a, float phase)[]
            {
                (2, 1, 1f, 0.3f), (-1, 3, 0.8f, 1.7f), (3, -2, 0.6f, 2.9f), (5, 4, 0.35f, 0.8f),
                (-6, 5, 0.3f, 4.1f), (8, -3, 0.22f, 5.3f), (-9, -7, 0.16f, 2.2f), (13, 6, 0.12f, 3.6f), (-4, 14, 0.1f, 0.4f)
            };
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size, v = (float)y / size, dhdu = 0f, dhdv = 0f;
                    foreach (var w in waves)
                    {
                        float arg = 2f * Mathf.PI * (w.kx * u + w.ky * v) + w.phase;
                        float c = Mathf.Cos(arg) * w.a * 2f * Mathf.PI;
                        dhdu += c * w.kx;
                        dhdv += c * w.ky;
                    }
                    Vector3 normal = new Vector3(-dhdu * 0.012f, -dhdv * 0.012f, 1f).normalized;
                    texture.SetPixel(x, y, new Color(normal.x * 0.5f + 0.5f, normal.y * 0.5f + 0.5f, normal.z * 0.5f + 0.5f));
                }
            }
            texture.Apply();
            System.IO.File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.NormalMap;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.anisoLevel = 8;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
