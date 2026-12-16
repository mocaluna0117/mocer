using System.Collections.Generic;
using Mocer.Tracks;
using UnityEditor;
using UnityEngine;
using Batch = Mocer.EditorTools.CircuitSceneryBuilder.Batch;
using Faces = Mocer.EditorTools.CircuitSceneryBuilder.Faces;
using Layout = Mocer.EditorTools.CircuitSceneryBuilder.Layout;
using Uv = Mocer.EditorTools.CircuitSceneryBuilder.Uv;

namespace Mocer.EditorTools
{
    /// <summary>
    /// ゼロヨンのコース「埠頭ゼロヨン」の景色（夜の古い埠頭）を作る（2026-12-16。シーン作成 TrackSceneBuilder から呼ばれる）。
    /// ストーリーの 2 章「埠頭」の舞台。どれも飾りで、当たり判定はない。コースの壁（コンクリートのブロック）の内側には何も置かない
    /// （街灯の腕と灯りだけは、路面の上 8m より高い所で、壁の少し内側までのびる）。
    ///
    /// 道の右（東）が海、左（西）が古い倉庫の並び。プレイヤーは左の車線、相手は右の車線（DragRace が決める）。
    ///  ・岸壁: 道の右 40m が海との境。黄色と黒の車止め・係船柱（船の綱をかける柱）・防舷材（船が当たるゴム）。
    ///    古いジブクレーン 2 基（腕の先に赤い灯り）と、とまっている古い貨物船。
    ///  ・街灯: ナトリウム灯の橙色（古い場所なので。design.md「場所の照明の色の決め方」）。スタートとゴールのまわりは多め、
    ///    ゴールの先の止まる区間は少なめ。灯りの下だけが明るい、夜の埠頭らしい光だまりになる。
    ///  ・倉庫: さびた波板の壁・シャッター・番号・高い所の窓（ところどころ灯る）・壁の灯り。その奥にもう 1 列。
    ///  ・まわり: 見物に来た人たちの車（ヘッドライトが灯っている車もある）・ドラム缶・パレット・コーン・両端のコンテナの壁。
    ///  ・遠く: 左の奥に高速道路の高架（橙の灯り）と古い街、海の向こうに新しい湾岸の街（白い明かり・観覧車の電球）。
    ///    古い埠頭の橙と、対岸の新しい白い明かりの対比は、話の軸「裏から表へ」に合わせた（Claude の案）。
    ///
    /// 部品は「材料ごとに 1 つのメッシュ」にまとめる（サーキットの景色と同じ道具 CircuitSceneryBuilder.Batch を使う）。
    /// 模様（テクスチャ）は全部コードで描くので、素材の使用許諾の心配がない。倉庫の番号や看板はすべて架空。
    /// </summary>
    static class PierSceneryBuilder
    {
        // =====================================================================================
        // 配置。道の中心線から横へ何 m（+ が右 = 東 = 海の側）。道の前後は、道の始まりから何 m
        // =====================================================================================

        /// <summary>岸壁の海側の面（ここより右は海）[m]。</summary>
        public const float QuayLateral = 40f;

        /// <summary>街灯の柱の位置（壁は 8.5m。腕が 2m 内側へのびて、灯りは 8m の所）[m]。</summary>
        public const float LampLateral = 10f;

        /// <summary>街灯の腕の高さ [m]（峠の街灯は 6.9m。埠頭の古い街灯は背が高い）。</summary>
        public const float LampArmHeight = 8.5f;

        /// <summary>倉庫の正面（道に向いた壁）の位置と、倉庫の奥行き [m]。</summary>
        public const float WarehouseFront = -26f;
        const float WarehouseDepth = 34f;

        /// <summary>高速道路の高架の真ん中 [m]。</summary>
        const float HighwayLateral = -190f;

        /// <summary>海の向こうの新しい湾岸の街の、こちら側の岸 [m]。</summary>
        const float BayCityLateral = 760f;

        /// <summary>街灯の光の色（ナトリウム灯の橙。峠の街灯より少し橙が強い。古い埠頭なので）。</summary>
        public static readonly Color SodiumLight = new Color(1f, 0.62f, 0.3f);

        // =====================================================================================
        // 地面と海（シーン作成の地形づくりから呼ばれる）
        // =====================================================================================

        /// <summary>海岸線: 道の右 40m より先が海。南（道の後ろ）には海を作らない（とても遠くに置く）。</summary>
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
            // 道は北（+z）へまっすぐのびているので、道の右は東（+x）。海は東の岸壁の外
            Frame k = new Frame(path, landY);
            if (k.right.x < 0.99f) Debug.LogWarning("[MOCER] 埠頭の景色は、道が北へまっすぐのびている前提で作っています（海の位置がずれます）");
            return new Layout
            {
                quaySouthZ = min.y - 2500f, // 南には海を作らない（遠くに置くだけ）
                quayEastX = k.P(0f, QuayLateral, 0f).x,
                landY = landY,
                seaY = landY - 1.8f,   // 岸壁の上から海面まで 1.8m
                seabedY = landY - 8f,
                trackMin = min,
                trackMax = max
            };
        }

        /// <summary>
        /// 地形を、埠頭らしく平らにしてから、岸壁の外を海の底まで下げる。
        /// （ふつうの地形は、道から離れるほど起伏があるが、埠頭は埋め立てた平らな土地）
        /// </summary>
        public static void ShapeGround(Layout bay, float[,] heights, Vector2 origin, Vector2 size)
        {
            int res = heights.GetLength(0);
            for (int iz = 0; iz < res; iz++)
                for (int ix = 0; ix < res; ix++)
                    heights[iz, ix] = bay.landY;
            CircuitSceneryBuilder.CarveSea(bay, heights, origin, size);
        }

        /// <summary>コースの壁（古いコンクリートのブロック）の材料。</summary>
        public static Material BarrierMaterial() =>
            CircuitSceneryBuilder.Mat("PierBarrier", Color.white, 0.1f, BarrierTexture());

        /// <summary>地面の模様（コンクリートの板）。地形の模様と遠くの地面に使う。</summary>
        internal static Texture2D GroundTexture() => TrackSceneBuilder.GeneratedTexture("PierGround", 256, 256, (x, y, r) =>
        {
            // この 1 枚 = 10m 四方。5m ごとの板の継ぎ目・しみ・油のあと
            float n = 0.4f + (float)r.NextDouble() * 0.05f + Mathf.PerlinNoise(x * 0.05f, y * 0.05f) * 0.07f;
            float stain = Mathf.PerlinNoise(x * 0.02f + 5.3f, y * 0.02f + 1.7f);
            if (stain > 0.6f) n -= (stain - 0.6f) * 0.55f;
            if (x % 128 < 2 || y % 128 < 2) n -= 0.1f;
            return new Color(n, n * 0.99f, n * 0.95f);
        });

        /// <summary>地面の模様（つぎはぎのアスファルト）。コンクリートの所々に混ぜる。</summary>
        internal static Texture2D AsphaltTexture() => TrackSceneBuilder.GeneratedTexture("PierAsphalt", 256, 256, (x, y, r) =>
        {
            float n = 0.2f + (float)r.NextDouble() * 0.07f + Mathf.PerlinNoise(x * 0.07f, y * 0.07f) * 0.05f;
            // ひび割れ（細い暗い線）
            float crack = Mathf.Abs(Mathf.PerlinNoise(x * 0.03f + 9.1f, y * 0.03f + 2.2f) - 0.5f);
            if (crack < 0.012f) n *= 0.6f;
            return new Color(n, n, n * 1.03f);
        });

        // =====================================================================================
        // 全体
        // =====================================================================================

        /// <summary>景色を全部作る（メッシュを保存する前に呼ぶ。作ったメッシュは store に入れる）。</summary>
        public static void Build(TrackDefinition def, TrackPath path, Layout bay, string sceneName, List<Mesh> store)
        {
            var root = new GameObject("PierScenery").transform;
            Transform near = Child(root, "Trackside");   // 道のすぐ近く（テストで壁の内側に入っていないか調べる）
            Transform quay = Child(root, "Quay");        // 岸壁・クレーン・船
            Transform sheds = Child(root, "Warehouses"); // 倉庫
            Transform far = Child(root, "Far");          // 遠くの景色
            var k = new Frame(path, bay.landY) { bay = bay, def = def, length = path.Length, m = new Mats() };

            Quay(quay, k, sceneName, store);
            Cranes(quay, k, sceneName, store);
            Ship(quay, k, sceneName, store);
            StreetLights(Child(near, "StreetLights"), k);
            Warehouses(sheds, k, sceneName, store);
            Yard(near, k, sceneName, store);
            Highway(far, k, sceneName, store);
            BackTown(far, k, sceneName, store);
            BayCity(far, k, sceneName, store);

            // 街灯と倉庫の壁の灯りの光は、暗いときだけ点ける（昼に点けると、路面が橙に染まって茶色く見えた）
            root.gameObject.AddComponent<Mocer.Environment.NightLights>().lights = root.GetComponentsInChildren<Light>(true);
        }

        static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        // =====================================================================================
        // 岸壁
        // =====================================================================================

        static void Quay(Transform parent, Frame k, string sceneName, List<Mesh> store)
        {
            var concrete = new Batch();
            var paint = new Batch();
            float top = k.bay.landY + 0.06f, bottom = k.bay.seabedY - 1f;
            float a0 = -1500f, a1 = k.length + 1500f;
            float w = Layout.ApronWidth;
            // 岸壁の本体（陸の端から海の底まで）
            concrete.Box(k.P((a0 + a1) * 0.5f, QuayLateral - w * 0.5f, (top + bottom) * 0.5f), k.rot,
                         new Vector3(w, top - bottom, a1 - a0), Uv.Meters(4f, 4f));

            // 海のふちの車止め（高さ 25cm）。黄色と黒に 1.5m ごとに塗り分け、ところどころはげている
            var random = new System.Random(3);
            for (float a = -300f; a < k.length + 300f; a += 1.5f)
            {
                bool yellow = Mathf.RoundToInt(a / 1.5f) % 2 == 0;
                PierColor c = yellow ? (random.NextDouble() < 0.2 ? PierColor.Concrete : PierColor.WornYellow) : PierColor.Black;
                paint.Box(k.P(a + 0.75f, QuayLateral - 0.3f, top + 0.125f), k.rot, new Vector3(0.5f, 0.25f, 1.5f), C(c));
            }
            // 係船柱（25m ごと）と、防舷材（係船柱の間。岸壁の海側の面に下げた黒いゴム）
            for (float a = -200f; a < k.length + 250f; a += 25f)
            {
                Vector3 foot = k.P(a, QuayLateral - 1.4f, top);
                paint.Prism(foot, 0.2f, 0.55f, 8, C(PierColor.Iron));
                paint.Prism(foot + Vector3.up * 0.55f, 0.3f, 0.12f, 8, C(PierColor.Iron));
                paint.Box(k.P(a + 12.5f, QuayLateral + 0.25f, top - 0.95f), k.rot, new Vector3(0.5f, 1.5f, 1.4f), C(PierColor.Black));
            }
            concrete.Emit(parent, "QuayWall", k.m.concrete, true, $"{sceneName}_PierQuayWall", store);
            paint.Emit(parent, "QuayEdge", k.m.palette, false, $"{sceneName}_PierQuayEdge", store);
        }

        /// <summary>古いジブクレーン 2 基。岸壁の上の門形の脚・回る台・ななめの腕（海の上へのびる）。腕の先に赤い灯り。</summary>
        static void Cranes(Transform parent, Frame k, string sceneName, List<Mesh> store)
        {
            var steel = new Batch();
            var glow = new Batch();
            float g = k.bay.landY;
            foreach (float a in new[] { 300f, 790f })
            {
                float c = QuayLateral - 7f; // 脚の真ん中
                Uv body = C(PierColor.FadedRed), cab = C(PierColor.Cream), dark = C(PierColor.Iron);
                // 門形の脚（4 本）と、上の枠
                foreach (float dl in new[] { -4f, 4f })
                    foreach (float da in new[] { -4f, 4f })
                        steel.Box(k.P(a + da, c + dl, g + 5f), k.rot, new Vector3(0.9f, 10f, 0.9f), body);
                foreach (float dl in new[] { -4f, 4f })
                    steel.Box(k.P(a, c + dl, g + 10f), k.rot, new Vector3(0.9f, 0.9f, 8.9f), body);
                foreach (float da in new[] { -4f, 4f })
                    steel.Box(k.P(a + da, c, g + 10f), k.rot, new Vector3(8.9f, 0.9f, 0.9f), body);
                // 回る台の上の運転室と機械室、後ろのおもり
                steel.Box(k.P(a, c - 0.5f, g + 12.8f), k.rot, new Vector3(7f, 4.6f, 6f), cab);
                steel.Box(k.P(a, c - 0.5f, g + 15.3f), k.rot, new Vector3(7.4f, 0.4f, 6.4f), dark);
                steel.Box(k.P(a, c - 5.2f, g + 12.2f), k.rot, new Vector3(2.6f, 3.4f, 5f), dark);
                steel.Box(k.P(a - 3.05f, c + 2.2f, g + 13.4f), k.rot, new Vector3(1.6f, 1.2f, 0.1f), C(PierColor.GlassDark)); // 運転室の窓
                // 腕をつる A の字の柱
                Vector3 apex = k.P(a, c - 1.5f, g + 23f);
                foreach (float da in new[] { -2.2f, 2.2f })
                {
                    steel.Beam(k.P(a + da, c - 3.5f, g + 15.5f), apex, 0.6f, body);
                    steel.Beam(k.P(a + da, c + 1.5f, g + 15.5f), apex, 0.6f, body);
                }
                // 腕（2 本の弦）: 運転室の前から、海の上の先まで
                Vector3 tip = k.P(a, QuayLateral + 22f, g + 36f);
                foreach (float da in new[] { -0.9f, 0.9f })
                    steel.Beam(k.P(a + da, c + 3f, g + 13f), tip + k.fwd * da * 0.3f, 0.75f, body);
                // 腕をつる綱・腕の先から下がる綱とフック
                steel.Beam(apex, tip, 0.12f, dark);
                steel.Beam(tip, tip - Vector3.up * 24f, 0.08f, dark);
                steel.Box(tip - Vector3.up * 24.6f, k.rot, new Vector3(0.7f, 1.1f, 0.5f), dark);
                // 航空障害灯（赤い灯り）: 腕の先と、A の字の頂上
                glow.Box(tip + Vector3.up * 0.6f, k.rot, Vector3.one * 0.45f, C(PierColor.GlowRed));
                glow.Box(apex + Vector3.up * 0.5f, k.rot, Vector3.one * 0.4f, C(PierColor.GlowRed));
            }
            steel.Emit(parent, "Cranes", k.m.palette, true, $"{sceneName}_PierCranes", store);
            glow.Emit(parent, "CraneLights", k.m.glow, false, $"{sceneName}_PierCraneLights", store);
        }

        /// <summary>岸壁にとまっている古い貨物船（長さ約 80m）。後ろに白い船橋（窓が灯る）、前にマスト。</summary>
        static void Ship(Transform parent, Frame k, string sceneName, List<Mesh> store)
        {
            var hull = new Batch();
            var glow = new Batch();
            float sea = k.bay.seaY;
            float beam = 12f, side = QuayLateral + 1.5f + beam * 0.5f; // 防舷材の分だけ離す
            float a0 = 520f, a1 = 592f, deck = sea + 4.6f;
            float mid = (a0 + a1) * 0.5f;
            // 船体（喫水線の下は見えないので、海面の 2.5m 下まで）と、喫水線の赤い帯
            hull.Box(k.P(mid, side, (deck + sea - 2.5f) * 0.5f), k.rot, new Vector3(beam, deck - sea + 2.5f, a1 - a0), C(PierColor.Navy));
            hull.Box(k.P(mid, side, sea + 0.25f), k.rot, new Vector3(beam + 0.06f, 0.5f, a1 - a0 + 0.06f), C(PierColor.FadedRed));
            // へさき（ひし形に向けた箱で、とがって見せる）
            hull.Box(k.P(a1 + 1.5f, side, (deck + sea - 2.5f) * 0.5f), k.rot * Quaternion.Euler(0f, 45f, 0f),
                     new Vector3(beam * 0.7f, deck - sea + 2.5f, beam * 0.7f), C(PierColor.Navy));
            // 甲板の上の、船倉のふた 3 つ
            for (int i = 0; i < 3; i++)
                hull.Box(k.P(a0 + 26f + i * 15f, side, deck + 0.5f), k.rot, new Vector3(beam - 3f, 1f, 11f), C(PierColor.Iron));
            // 船橋（後ろの白い建物）と煙突
            float bridgeA = a0 + 8f;
            hull.Box(k.P(bridgeA, side, deck + 4f), k.rot, new Vector3(beam - 1f, 8f, 10f), C(PierColor.White));
            hull.Box(k.P(bridgeA + 1f, side, deck + 9f), k.rot, new Vector3(beam + 1f, 2f, 5f), C(PierColor.White));
            hull.Box(k.P(bridgeA - 3.5f, side, deck + 10.5f), k.rot, new Vector3(2.4f, 5f, 3f), C(PierColor.FadedRed));
            // 船橋の窓（道の側の面）。灯っている窓と、暗い窓
            float face = side - (beam - 1f) * 0.5f - 0.03f;
            var random = new System.Random(11);
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 4; col++)
                {
                    Vector3 p = k.P(bridgeA - 3.6f + col * 2.4f, face, deck + 1.8f + row * 2.3f);
                    bool lit = random.NextDouble() < 0.4;
                    (lit ? glow : hull).Box(p, k.rot, new Vector3(0.06f, 0.9f, 1.4f), C(lit ? PierColor.GlowWarm : PierColor.GlassDark));
                }
            // マスト（前）と、てっぺんの白い灯り・船橋の上の赤い灯り
            Vector3 mast = k.P(a1 - 8f, side, deck);
            hull.Box(mast + Vector3.up * 6f, k.rot, new Vector3(0.4f, 12f, 0.4f), C(PierColor.White));
            glow.Box(mast + Vector3.up * 12.3f, k.rot, Vector3.one * 0.45f, C(PierColor.GlowWhite));
            glow.Box(k.P(bridgeA + 1f, side, deck + 10.4f), k.rot, Vector3.one * 0.35f, C(PierColor.GlowRed));
            // 岸壁の係船柱へのびる綱（前と後ろ）
            float top = k.bay.landY + 0.06f;
            foreach ((float bollard, float onShip) in new[] { (525f, a0 + 3f), (600f, a1 - 2f) })
                hull.Beam(k.P(bollard, QuayLateral - 1.4f, top + 0.5f), k.P(onShip, side - beam * 0.5f + 0.3f, deck + 0.3f), 0.07f, C(PierColor.Black));
            hull.Emit(parent, "Ship", k.m.palette, true, $"{sceneName}_PierShip", store);
            glow.Emit(parent, "ShipLights", k.m.glow, false, $"{sceneName}_PierShipLights", store);
        }

        // =====================================================================================
        // 街灯
        // =====================================================================================

        /// <summary>
        /// 街灯を立てる場所（道の前後の位置と、右 +1 / 左 -1）。スタートのまわり（並ぶ所・振り下ろす人）とゴールは両側に、
        /// 走る区間は左右交互に 60m ごと、ゴールの先の止まる区間は左右交互に 90m ごと。
        /// </summary>
        public static List<(float along, float side)> LampSpots(TrackDefinition def, float length)
        {
            var spots = new List<(float, float)>();
            float start = def.startDistance, finish = def.finishDistance;
            foreach (float a in new[] { start - 30f, start, start + 30f, finish })
            {
                spots.Add((a, 1f));
                spots.Add((a, -1f));
            }
            for (float a = start + 60f; a < finish - 15f; a += 60f) spots.Add((a, 1f));
            for (float a = start + 90f; a < finish - 15f; a += 60f) spots.Add((a, -1f));
            for (float a = finish + 60f; a < length - 40f; a += 90f) spots.Add((a, 1f));
            for (float a = finish + 105f; a < length - 40f; a += 90f) spots.Add((a, -1f));
            return spots;
        }

        static void StreetLights(Transform parent, Frame k)
        {
            foreach ((float along, float side) in LampSpots(k.def, k.length))
            {
                // 柱は壁の外。腕は道の方へ
                TrackLandmarkBuilder.LampPost(parent, k.P(along, side * LampLateral, k.bay.landY), -k.right * side, k.m.poleMetal, k.m.lampHead,
                                              armHeight: LampArmHeight, intensity: 320f, range: 46f, color: SodiumLight);
            }
        }

        // =====================================================================================
        // 倉庫
        // =====================================================================================

        static void Warehouses(Transform parent, Frame k, string sceneName, List<Mesh> store)
        {
            var walls = new[] { new Batch(), new Batch(), new Batch() }; // 壁の色 3 種類
            var roofs = new Batch();
            var shutters = new Batch();
            var details = new Batch();
            var glow = new Batch();
            var interior = new Batch();
            var lampRoot = Child(parent, "WallLamps");
            var random = new System.Random(23);
            float g = k.bay.landY;
            int number = 1;
            const float len = 64f, gap = 16f;
            for (float a0 = -140f; a0 < k.length + 120f; a0 += len + gap, number++)
            {
                float h = 10f + random.Next(0, 5);
                int tint = random.Next(3);
                float mid = a0 + len * 0.5f, center = WarehouseFront - WarehouseDepth * 0.5f;
                walls[tint].Box(k.P(mid, center, g + h * 0.5f), k.rot, new Vector3(WarehouseDepth, h, len), Uv.Meters(4f, h), Faces.Sides);
                // 平らな屋根と、まわりの低い壁（パラペット）
                roofs.Box(k.P(mid, center, g + h + 0.05f), k.rot, new Vector3(WarehouseDepth, 0.1f, len), C(PierColor.ConcreteDark), Faces.Top);
                foreach (float dl in new[] { -WarehouseDepth * 0.5f, WarehouseDepth * 0.5f })
                    roofs.Box(k.P(mid, center + dl, g + h + 0.4f), k.rot, new Vector3(0.3f, 0.8f, len + 0.3f), C(PierColor.Concrete));
                foreach (float da in new[] { -len * 0.5f, len * 0.5f })
                    roofs.Box(k.P(mid + da, center, g + h + 0.4f), k.rot, new Vector3(WarehouseDepth, 0.8f, 0.3f), C(PierColor.Concrete));

                // 道に向いた正面: シャッター 2 枚（4 つに 1 つの倉庫は、片方が開いていて中が灯っている）・人の出入りの扉
                float face = WarehouseFront + 0.03f;
                for (int s = 0; s < 2; s++)
                {
                    float sa = a0 + len * (s == 0 ? 0.27f : 0.73f);
                    bool open = s == 1 && number % 4 == 2;
                    Vector3 c = k.P(sa, face, g + 2.75f);
                    if (open) interior.Quad(c, k.right, Vector3.up, 6f, 5.5f, new Rect(PierCoord(PierColor.GlowWarmDim), Vector2.zero));
                    else shutters.Quad(c, k.right, Vector3.up, 6f, 5.5f, new Rect(0f, 0f, 1f, 1f));
                    details.Box(k.P(sa, WarehouseFront + 0.15f, g + 5.65f), k.rot, new Vector3(0.3f, 0.3f, 6.6f), C(PierColor.Iron)); // シャッターの上の箱
                }
                details.Box(k.P(a0 + len * 0.5f, WarehouseFront + 0.05f, g + 1.05f), k.rot, new Vector3(0.1f, 2.1f, 1f), C(PierColor.Iron));
                // 高い所の窓の列（5m ごと）。ところどころ灯っている
                for (float wa = a0 + 4f; wa < a0 + len - 3f; wa += 5f)
                {
                    bool lit = random.NextDouble() < 0.1;
                    (lit ? glow : details).Box(k.P(wa, WarehouseFront + 0.04f, g + h - 2.2f), k.rot, new Vector3(0.08f, 1f, 2.2f),
                                               C(lit ? PierColor.GlowWarm : PierColor.GlassDark));
                }
                // 大きな番号（壁に塗った白い文字。少しくすんだ色）
                TrackLandmarkBuilder.Label(parent, number.ToString(), k.P(mid, WarehouseFront + 0.08f, g + h - 4.6f), k.right, 4.2f,
                                           new Color(0.8f, 0.78f, 0.7f));
                // 壁の灯り（1 つおきの倉庫の、1 枚目のシャッターの上）。下と道の方を照らす
                if (number % 2 == 1)
                {
                    Vector3 head = k.P(a0 + len * 0.27f, WarehouseFront + 0.5f, g + 6.6f);
                    TrackLandmarkBuilder.Deco(lampRoot, "WallLampHead", head, k.rot, new Vector3(0.6f, 0.22f, 0.45f), k.m.lampHead);
                    var go = new GameObject("WallLampLight");
                    go.transform.SetParent(lampRoot, false);
                    go.transform.SetPositionAndRotation(head - Vector3.up * 0.15f, Quaternion.LookRotation((Vector3.down + k.right * 0.7f).normalized, k.fwd));
                    Light light = go.AddComponent<Light>();
                    light.type = LightType.Spot;
                    light.spotAngle = 120f;
                    light.innerSpotAngle = 50f;
                    light.range = 22f;
                    light.intensity = 60f;
                    light.color = SodiumLight;
                    light.shadows = LightShadows.None; // 影は重いので出さない
                }
            }

            // 奥の 2 列目（細かい物は付けない。窓が少し灯る）
            var back = new Batch();
            for (float a0 = -200f; a0 < k.length + 200f; a0 += 95f)
            {
                float h = 13f + random.Next(0, 8);
                float mid = a0 + 40f, center = WarehouseFront - WarehouseDepth - 30f;
                back.Box(k.P(mid, center, g + h * 0.5f), k.rot, new Vector3(40f, h, 80f), Uv.Meters(4f, h), Faces.Sides);
                roofs.Box(k.P(mid, center, g + h + 0.05f), k.rot, new Vector3(40f, 0.1f, 80f), C(PierColor.RustDark), Faces.Top);
                for (float wa = a0 + 6f; wa < a0 + 76f; wa += 7f)
                    if (random.NextDouble() < 0.08)
                        glow.Box(k.P(wa, center + 20.04f, g + h - 3f), k.rot, new Vector3(0.08f, 1f, 2.2f), C(PierColor.GlowWarm));
            }

            walls[0].Emit(parent, "WallsCream", k.m.shedCream, true, $"{sceneName}_PierWallsCream", store);
            walls[1].Emit(parent, "WallsBlue", k.m.shedBlue, true, $"{sceneName}_PierWallsBlue", store);
            walls[2].Emit(parent, "WallsGreen", k.m.shedGreen, true, $"{sceneName}_PierWallsGreen", store);
            back.Emit(parent, "BackRow", k.m.shedDark, true, $"{sceneName}_PierBackRow", store);
            roofs.Emit(parent, "Roofs", k.m.palette, false, $"{sceneName}_PierRoofs", store);
            shutters.Emit(parent, "Shutters", k.m.shutter, false, $"{sceneName}_PierShutters", store);
            details.Emit(parent, "Details", k.m.palette, false, $"{sceneName}_PierShedDetails", store);
            glow.Emit(parent, "Windows", k.m.glow, false, $"{sceneName}_PierShedWindows", store);
            interior.Emit(parent, "OpenShutters", k.m.glowDim, false, $"{sceneName}_PierOpenShutters", store);
        }

        // =====================================================================================
        // 道のまわり（見物の車・ドラム缶・パレット・コーン・コンテナ）
        // =====================================================================================

        static void Yard(Transform parent, Frame k, string sceneName, List<Mesh> store)
        {
            // 左（倉庫の側）・右（海の側）・道の両端で、別の物にする（テストが物ごとの外側の箱で「壁の内側に入っていないか」を
            // 確かめるため。左右をまとめると、箱が道をまたいでしまう）
            Batch left = new Batch(), right = new Batch(), behind = new Batch(), ahead = new Batch(), leftLights = new Batch(), rightLights = new Batch();
            Batch Side(float lateral) => lateral < 0f ? left : right;
            var random = new System.Random(31);
            float g = k.bay.landY, start = k.def.startDistance, finish = k.def.finishDistance;

            // 見物に来た人たちの車: スタートのまわりに、道の方を向けてとめてある（左は倉庫の前、右は岸壁の手前）
            PierColor[] carColors = { PierColor.CarWhite, PierColor.CarSilver, PierColor.CarBlack, PierColor.CarRed, PierColor.CarBlue, PierColor.CarGreen, PierColor.CarWhite };
            for (float a = start - 40f; a < start + 90f; a += 6.2f)
            {
                if (random.NextDouble() < 0.2) continue;
                Car(left, leftLights, k, a + (float)random.NextDouble(), -15.5f - (float)random.NextDouble() * 2f, +1f, carColors[random.Next(carColors.Length)], random);
            }
            for (float a = start - 25f; a < start + 70f; a += 7f)
            {
                if (random.NextDouble() < 0.35) continue;
                Car(right, rightLights, k, a + (float)random.NextDouble(), 15.5f + (float)random.NextDouble() * 2f, -1f, carColors[random.Next(carColors.Length)], random);
            }

            // ドラム缶（倉庫の前と岸壁に、いくつかずつ固まって）
            PierColor[] drumColors = { PierColor.Rust, PierColor.FadedBlue, PierColor.FadedRed, PierColor.RustDark, PierColor.FadedGreen };
            foreach ((float a, float l) in new[] { (start + 130f, -23f), (start + 260f, -22.5f), (finish + 40f, -23f), (start + 180f, 34f), (finish + 150f, 33f), (start - 10f, 22f) })
            {
                int n = 3 + random.Next(4);
                for (int i = 0; i < n; i++)
                {
                    Vector3 foot = k.P(a + (float)random.NextDouble() * 3f, l + (float)random.NextDouble() * 2f, g);
                    Side(l).Prism(foot, 0.29f, 0.88f, 10, C(drumColors[random.Next(drumColors.Length)]));
                }
            }
            // パレット（木の台）を積んだ山
            foreach ((float a, float l) in new[] { (start + 200f, -22f), (start + 330f, -22.5f), (finish + 90f, -22f), (start + 120f, 30f) })
            {
                int n = 4 + random.Next(6);
                for (int i = 0; i < n; i++)
                    Side(l).Box(k.P(a, l, g + 0.07f + i * 0.15f), k.rot * Quaternion.Euler(0f, (float)random.NextDouble() * 6f - 3f, 0f),
                              new Vector3(1.1f, 0.14f, 1.1f), C(PierColor.Wood));
            }
            // コーン（スタートとゴールの、壁のすぐ外）
            foreach (float a in new[] { start - 1.5f, start + 1.5f, finish - 1.5f, finish + 1.5f })
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector3 foot = k.P(a, side * (k.def.WallDistance + 0.7f), g);
                    Side(side).Box(foot + Vector3.up * 0.02f, k.rot, new Vector3(0.42f, 0.04f, 0.42f), C(PierColor.Black));
                    Side(side).Prism(foot, 0.14f, 0.72f, 8, C(PierColor.ConeOrange));
                    Side(side).Prism(foot + Vector3.up * 0.34f, 0.145f, 0.12f, 8, C(PierColor.White));
                }

            // コンテナ: 道の両端に壁のように並べ（2 段）、岸壁と倉庫の間にもいくつか積む
            PierColor[] boxColors = { PierColor.Rust, PierColor.FadedBlue, PierColor.FadedGreen, PierColor.FadedRed, PierColor.Cream, PierColor.Navy };
            foreach (float a in new[] { -24f, k.length + 22f })
                for (float l = -36f; l <= 36f; l += 12.4f)
                    for (int level = 0; level < 2; level++)
                        (a < 0f ? behind : ahead).Box(k.P(a + (float)random.NextDouble() * 0.6f, l, g + 1.3f + level * 2.6f), k.rot, new Vector3(12.2f, 2.6f, 2.45f),
                                  C(boxColors[random.Next(boxColors.Length)]), Faces.Sides | Faces.Top);
            foreach ((float a, float l) in new[] { (start + 520f, 24f), (start + 560f, 24f), (start + 600f, 22f), (finish + 300f, -20f) })
            {
                int levels = 1 + random.Next(3);
                for (int level = 0; level < levels; level++)
                    Side(l).Box(k.P(a, l, g + 1.3f + level * 2.6f), k.rot, new Vector3(2.45f, 2.6f, 12.2f), C(boxColors[random.Next(boxColors.Length)]), Faces.Sides | Faces.Top);
            }

            // 立入禁止の看板（スタートの後ろ、左の壁の外）
            Vector3 sign = k.P(start - 12f, -(k.def.WallDistance + 1.5f), g);
            left.Box(sign + Vector3.up * 0.8f, k.rot, new Vector3(0.08f, 1.6f, 0.08f), C(PierColor.Iron));
            left.Box(sign + Vector3.up * 1.75f, k.rot, new Vector3(0.05f, 0.7f, 1.3f), C(PierColor.White));
            TrackLandmarkBuilder.Label(parent, "関係者以外\n立入禁止", sign + Vector3.up * 1.75f + k.right * 0.04f, k.right, 0.22f, new Color(0.75f, 0.1f, 0.08f));

            left.Emit(parent, "YardLeft", k.m.palette, true, $"{sceneName}_PierYardLeft", store);
            right.Emit(parent, "YardRight", k.m.palette, true, $"{sceneName}_PierYardRight", store);
            behind.Emit(parent, "ContainersBehind", k.m.palette, true, $"{sceneName}_PierContainersBehind", store);
            ahead.Emit(parent, "ContainersAhead", k.m.palette, true, $"{sceneName}_PierContainersAhead", store);
            leftLights.Emit(parent, "CarLightsLeft", k.m.glow, false, $"{sceneName}_PierCarLightsLeft", store);
            rightLights.Emit(parent, "CarLightsRight", k.m.glow, false, $"{sceneName}_PierCarLightsRight", store);
        }

        /// <summary>
        /// 見物の車 1 台（箱を組み合わせた簡単な形）。face は車の前が向く向き（+1 = 道の右へ、-1 = 左へ）。
        /// 3 台に 1 台くらいは、ヘッドライトが灯っている（道を照らしている見物の車）。
        /// </summary>
        static void Car(Batch body, Batch lights, Frame k, float along, float lateral, float face, PierColor color, System.Random random)
        {
            Quaternion rot = Quaternion.LookRotation(k.right * face, Vector3.up) * Quaternion.Euler(0f, (float)random.NextDouble() * 10f - 5f, 0f);
            Vector3 f = rot * Vector3.forward, r = rot * Vector3.right;
            Vector3 c = k.P(along, lateral, k.bay.landY);
            bool van = random.NextDouble() < 0.2;
            float length = van ? 4.7f : 4.4f, width = 1.75f;
            body.Box(c + Vector3.up * 0.62f, rot, new Vector3(width, 0.66f, length), C(color));
            float cabinH = van ? 1.05f : 0.55f, cabinL = van ? 3.4f : 2.2f;
            body.Box(c + Vector3.up * (0.95f + cabinH * 0.5f) - f * (van ? 0.45f : 0.25f), rot, new Vector3(width - 0.2f, cabinH, cabinL), C(PierColor.GlassDark));
            body.Box(c + Vector3.up * (0.97f + cabinH) - f * (van ? 0.45f : 0.25f), rot, new Vector3(width - 0.18f, 0.06f, cabinL - 0.1f), C(color));
            foreach (float sx in new[] { -0.78f, 0.78f })
                foreach (float sz in new[] { -1.35f, 1.35f })
                    body.Box(c + r * sx + f * sz + Vector3.up * 0.31f, rot, new Vector3(0.24f, 0.62f, 0.62f), C(PierColor.Black));
            bool on = random.NextDouble() < 0.35;
            foreach (float sx in new[] { -0.6f, 0.6f })
                (on ? lights : body).Box(c + r * sx + f * (length * 0.5f + 0.01f) + Vector3.up * 0.72f, rot, new Vector3(0.36f, 0.12f, 0.04f),
                                         C(on ? PierColor.GlowWhite : PierColor.CarSilver));
        }

        // =====================================================================================
        // 遠くの景色
        // =====================================================================================

        /// <summary>左の奥の高速道路の高架（高さ 15m）。路面の両側に、橙の灯り。</summary>
        static void Highway(Transform parent, Frame k, string sceneName, List<Mesh> store)
        {
            var concrete = new Batch();
            var glow = new Batch();
            float g = k.bay.landY, deck = g + 15f;
            float a0 = -1500f, a1 = k.length + 1500f;
            concrete.Box(k.P((a0 + a1) * 0.5f, HighwayLateral, deck), k.rot, new Vector3(18f, 1.6f, a1 - a0), C(PierColor.ConcreteDark));
            foreach (float dl in new[] { -8.8f, 8.8f })
                concrete.Box(k.P((a0 + a1) * 0.5f, HighwayLateral + dl, deck + 1.3f), k.rot, new Vector3(0.4f, 1f, a1 - a0), C(PierColor.Concrete));
            for (float a = a0; a <= a1; a += 45f)
            {
                concrete.Box(k.P(a, HighwayLateral, (g + deck) * 0.5f), k.rot, new Vector3(2.4f, deck - g, 2.4f), C(PierColor.Concrete));
                concrete.Box(k.P(a, HighwayLateral, deck - 1.4f), k.rot, new Vector3(15f, 1.4f, 2.6f), C(PierColor.Concrete));
                // 灯り（柱と、路面の上へ張り出した灯り）。左右交互
                float side = Mathf.RoundToInt(a / 45f) % 2 == 0 ? 1f : -1f;
                Vector3 foot = k.P(a, HighwayLateral + side * 8.6f, deck + 0.8f);
                concrete.Box(foot + Vector3.up * 3.5f, k.rot, new Vector3(0.18f, 7f, 0.18f), C(PierColor.Iron));
                glow.Box(foot + Vector3.up * 7f - k.right * side * 1.2f, k.rot, new Vector3(1.2f, 0.25f, 0.7f), C(PierColor.GlowSodium));
            }
            concrete.Emit(parent, "Highway", k.m.palette, false, $"{sceneName}_PierHighway", store);
            glow.Emit(parent, "HighwayLights", k.m.glow, false, $"{sceneName}_PierHighwayLights", store);
        }

        /// <summary>高架の向こうの古い街（低いビルと家。窓が少し灯る）。</summary>
        static void BackTown(Transform parent, Frame k, string sceneName, List<Mesh> store)
        {
            var walls = new Batch();
            var roofs = new Batch();
            var random = new System.Random(41);
            float y0 = k.bay.landY - 0.3f; // 地形の外の、遠くの地面の高さ
            for (float l = -240f; l > -760f; l -= 32f)
                for (float a = -700f; a < k.length + 700f; a += 34f)
                {
                    if (random.NextDouble() < 0.35) continue;
                    float h = 6f + (float)random.NextDouble() * 14f + Mathf.Pow((float)random.NextDouble(), 4f) * 30f;
                    Vector3 size = new Vector3(14f + (float)random.NextDouble() * 14f, h, 14f + (float)random.NextDouble() * 16f);
                    Vector3 c = k.P(a + (float)random.NextDouble() * 6f, l - (float)random.NextDouble() * 6f, y0 + h * 0.5f);
                    walls.Box(c, k.rot, size, Uv.Meters(25.6f, 28.8f), Faces.Sides);
                    roofs.Box(c, k.rot, size, C(PierColor.ConcreteDark), Faces.Top);
                }
            walls.Emit(parent, "BackTown", k.m.townWindows, false, $"{sceneName}_PierBackTown", store);
            roofs.Emit(parent, "BackTownRoofs", k.m.palette, false, $"{sceneName}_PierBackTownRoofs", store);
        }

        /// <summary>
        /// 海の向こうの、新しい湾岸の街: 背の高いビル（白い明かり）・水ぎわの白い街灯・観覧車の電球・ビルの上の赤い灯り。
        /// </summary>
        static void BayCity(Transform parent, Frame k, string sceneName, List<Mesh> store)
        {
            var ground = new Batch();
            var walls = new Batch();
            var roofs = new Batch();
            var glow = new Batch();
            var random = new System.Random(53);
            float top = k.bay.landY + 0.3f;
            float l0 = BayCityLateral, l1 = BayCityLateral + 520f, a0 = -900f, a1 = k.length + 900f;
            ground.Box(k.P((a0 + a1) * 0.5f, (l0 + l1) * 0.5f, (top + k.bay.seabedY) * 0.5f), k.rot,
                       new Vector3(l1 - l0, top - k.bay.seabedY, a1 - a0), C(PierColor.ConcreteDark));
            for (float l = l0 + 50f; l < l1 - 20f; l += 48f)
                for (float a = a0 + 30f; a < a1 - 30f; a += 52f)
                {
                    if (random.NextDouble() < 0.3) continue;
                    float nearness = Mathf.InverseLerp(l1, l0, l); // 海に近いほど高いビル
                    float h = 20f + (float)random.NextDouble() * 40f + Mathf.Pow((float)random.NextDouble(), 2f) * 110f * nearness;
                    Vector3 size = new Vector3(20f + (float)random.NextDouble() * 20f, h, 20f + (float)random.NextDouble() * 22f);
                    Vector3 c = k.P(a + (float)random.NextDouble() * 10f, l + (float)random.NextDouble() * 10f, top + h * 0.5f);
                    walls.Box(c, k.rot, size, Uv.Meters(25.6f, 28.8f), Faces.Sides);
                    roofs.Box(c, k.rot, size, C(PierColor.ConcreteDark), Faces.Top);
                    if (h > 90f) glow.Box(c + Vector3.up * (h * 0.5f + 0.6f), k.rot, Vector3.one * 1.6f, C(PierColor.GlowRed)); // 航空障害灯
                }
            // 水ぎわの白い街灯（新しい場所なので白い LED）
            for (float a = a0 + 10f; a < a1; a += 30f)
                glow.Box(k.P(a, l0 + 4f, top + 7f), k.rot, new Vector3(1.4f, 0.4f, 0.8f), C(PierColor.GlowWhite));
            // 観覧車の電球（こちらから見て丸く見えるように、道と平行な面に並べる）
            Vector3 hub = k.P(330f, l0 + 30f, top + 52f);
            const float radius = 44f;
            for (int i = 0; i < 72; i++)
            {
                float t = Mathf.PI * 2f * i / 72f;
                Vector3 p = hub + (k.fwd * Mathf.Cos(t) + Vector3.up * Mathf.Sin(t)) * radius;
                glow.Box(p, k.rot, Vector3.one * 2.2f, C(i % 3 == 0 ? PierColor.GlowWarm : PierColor.GlowWhite));
            }
            for (int s = 0; s < 12; s++)
            {
                float t = Mathf.PI * 2f * s / 12f;
                for (int j = 1; j < 6; j++)
                    glow.Box(hub + (k.fwd * Mathf.Cos(t) + Vector3.up * Mathf.Sin(t)) * radius * j / 6f, k.rot, Vector3.one * 1.4f, C(PierColor.GlowWhite));
            }
            ground.Emit(parent, "BayCityGround", k.m.palette, false, $"{sceneName}_PierBayCityGround", store);
            walls.Emit(parent, "BayCity", k.m.cityWindows, false, $"{sceneName}_PierBayCity", store);
            roofs.Emit(parent, "BayCityRoofs", k.m.palette, false, $"{sceneName}_PierBayCityRoofs", store);
            glow.Emit(parent, "BayCityLights", k.m.glow, false, $"{sceneName}_PierBayCityLights", store);
        }

        // =====================================================================================
        // 位置の道具
        // =====================================================================================

        /// <summary>道の始まりを基準にした位置の道具（道の前後 along・横 lateral・高さ y から、世界の位置を出す）。</summary>
        sealed class Frame
        {
            public readonly Vector3 origin, fwd, right;
            public readonly Quaternion rot;
            public Layout bay;
            public TrackDefinition def;
            public float length;
            public Mats m;

            public Frame(TrackPath path, float groundY)
            {
                TrackFrame f = path.Evaluate(0f);
                origin = new Vector3(f.position.x, 0f, f.position.z);
                fwd = new Vector3(f.forward.x, 0f, f.forward.z).normalized;
                right = Vector3.Cross(Vector3.up, fwd).normalized;
                rot = Quaternion.LookRotation(fwd, Vector3.up);
            }

            /// <summary>道の前後 along [m]・横 lateral [m]（+ が右）・高さ y [m]（世界の高さ）の位置。</summary>
            public Vector3 P(float along, float lateral, float y) => origin + fwd * along + right * lateral + Vector3.up * y;
        }

        // =====================================================================================
        // 色と材料
        // =====================================================================================

        /// <summary>埠頭の色見本（1 枚の小さな模様に色を横に並べ、箱の全部の点をその色の所に合わせて塗る）。Glow で始まる色は光らせて使う。</summary>
        enum PierColor
        {
            Rust, RustDark, WornYellow, Black, Iron, Concrete, ConcreteDark, Wood, FadedBlue, FadedGreen, FadedRed, Cream, White, Navy,
            ConeOrange, CarSilver, CarWhite, CarRed, CarBlue, CarBlack, CarGreen, GlassDark,
            GlowWarm, GlowWarmDim, GlowRed, GlowWhite, GlowSodium, Count
        }

        static readonly Color[] PierColors =
        {
            new Color(0.42f, 0.2f, 0.1f), new Color(0.26f, 0.14f, 0.09f), new Color(0.74f, 0.6f, 0.16f), new Color(0.05f, 0.05f, 0.05f),
            new Color(0.15f, 0.15f, 0.16f), new Color(0.5f, 0.5f, 0.48f), new Color(0.27f, 0.27f, 0.27f), new Color(0.48f, 0.34f, 0.2f),
            new Color(0.26f, 0.36f, 0.45f), new Color(0.28f, 0.38f, 0.3f), new Color(0.55f, 0.16f, 0.12f), new Color(0.78f, 0.74f, 0.62f),
            new Color(0.86f, 0.86f, 0.84f), new Color(0.09f, 0.12f, 0.2f),
            new Color(0.95f, 0.38f, 0.05f), new Color(0.6f, 0.62f, 0.64f), new Color(0.86f, 0.86f, 0.85f), new Color(0.55f, 0.05f, 0.05f),
            new Color(0.1f, 0.2f, 0.48f), new Color(0.04f, 0.04f, 0.05f), new Color(0.12f, 0.3f, 0.2f), new Color(0.06f, 0.07f, 0.08f),
            new Color(1f, 0.76f, 0.42f), new Color(0.6f, 0.4f, 0.2f), new Color(1f, 0.08f, 0.04f), new Color(0.95f, 0.97f, 1f), new Color(1f, 0.58f, 0.2f)
        };

        static Vector2 PierCoord(PierColor c) => new Vector2(((int)c + 0.5f) / (int)PierColor.Count, 0.5f);

        static Uv C(PierColor c) => new Uv { mode = 2, value = PierCoord(c) };

        sealed class Mats
        {
            public readonly Material palette, glow, glowDim, concrete, shedCream, shedBlue, shedGreen, shedDark, shutter,
                                     lampHead, poleMetal, cityWindows, townWindows;

            public Mats()
            {
                Texture2D colors = PaletteTexture();
                palette = CircuitSceneryBuilder.Mat("PierPalette", Color.white, 0.25f, colors);
                // 光る色（灯った窓・赤い灯り・ヘッドライト）: 色見本そのものを光る模様にする
                glow = CircuitSceneryBuilder.Mat("PierPaletteGlow", Color.white, 0.4f, colors, colors, 1.6f);
                glowDim = CircuitSceneryBuilder.Mat("PierPaletteGlowDim", Color.white, 0.2f, colors, colors, 0.7f);
                concrete = CircuitSceneryBuilder.Mat("PierQuayConcrete", new Color(0.78f, 0.77f, 0.74f), 0.1f, CircuitSceneryBuilder.ConcreteTexture());
                Texture2D wall = CorrugatedTexture();
                shedCream = CircuitSceneryBuilder.Mat("PierShedCream", new Color(0.92f, 0.86f, 0.74f), 0.2f, wall);
                shedBlue = CircuitSceneryBuilder.Mat("PierShedBlue", new Color(0.6f, 0.7f, 0.8f), 0.25f, wall);
                shedGreen = CircuitSceneryBuilder.Mat("PierShedGreen", new Color(0.64f, 0.76f, 0.66f), 0.2f, wall);
                shedDark = CircuitSceneryBuilder.Mat("PierShedDark", new Color(0.5f, 0.5f, 0.52f), 0.2f, wall);
                shutter = CircuitSceneryBuilder.Mat("PierShutter", Color.white, 0.3f, ShutterTexture());
                lampHead = TrackLandmarkBuilder.EmissiveMaterial("PierLampHead", new Color(1f, 0.58f, 0.2f), 1.6f);
                poleMetal = SkidPadBuilder.GetOrCreateMaterial("PierPoleMetal", new Color(0.3f, 0.3f, 0.31f), 0.35f, "Universal Render Pipeline/Lit");
                // 新しい湾岸の街は、窓の明かりを白く（LED）。古い街は暖かい色
                cityWindows = CircuitSceneryBuilder.Mat("PierCityWindows", new Color(0.78f, 0.84f, 0.92f), 0.6f, CircuitSceneryBuilder.WindowTexture(), CoolWindowLightTexture(), 0.9f);
                townWindows = CircuitSceneryBuilder.Mat("PierTownWindows", new Color(0.55f, 0.52f, 0.48f), 0.3f, CircuitSceneryBuilder.WindowTexture(), CircuitSceneryBuilder.WindowLightTexture(), 0.55f);
            }
        }

        // =====================================================================================
        // 模様（すべてコードで描く）
        // =====================================================================================

        static Texture2D PaletteTexture() =>
            CircuitSceneryBuilder.NoMipmaps(TrackSceneBuilder.GeneratedTexture("PierPalette", (int)PierColor.Count, 4, (x, y, r) => PierColors[x], true));

        /// <summary>コースの壁のコンクリートのブロック: 横 128 = 4m（ブロック 2 つ）、縦 64 = 地面の下 0.8m から上 1.0m まで。</summary>
        static Texture2D BarrierTexture() => TrackSceneBuilder.GeneratedTexture("PierBarrier", 128, 64, (x, y, r) =>
        {
            // 地面は下から 28 の所（0.8 / 1.8 × 64）
            float n = 0.5f + (float)r.NextDouble() * 0.06f + Mathf.PerlinNoise(x * 0.09f, y * 0.09f) * 0.07f;
            if (y < 36) n *= Mathf.Lerp(0.6f, 1f, Mathf.InverseLerp(28f, 36f, y)); // 地面の近くは泥で汚れる
            if (y >= 60) n += 0.05f;                                                  // 上の角（面取り）
            Color c = new Color(n, n * 0.98f, n * 0.94f);
            // 上のほうに、はげかけた黄色と黒のななめの帯（夜に壁が見えるように）
            if (y >= 46 && y < 56)
            {
                bool black = ((x + y) / 8) % 2 == 0;
                bool peeled = Mathf.PerlinNoise(x * 0.2f + 3f, y * 0.2f) > 0.66f;
                if (!peeled) c = black ? new Color(0.08f, 0.08f, 0.08f) : new Color(0.72f, 0.58f, 0.14f) * (0.85f + (float)r.NextDouble() * 0.15f);
            }
            if (x % 64 < 2) c = new Color(0.16f, 0.16f, 0.16f); // ブロックの継ぎ目
            return c;
        });

        /// <summary>倉庫のさびた波板の壁: 横 128 = 4m、縦 256 = 壁の高さ全体。上から垂れたさびの筋と、下の汚れ。</summary>
        static Texture2D CorrugatedTexture() => TrackSceneBuilder.GeneratedTexture("PierCorrugated", 128, 256, (x, y, r) =>
        {
            float rib = Mathf.Sin(x / 128f * Mathf.PI * 2f * 16f); // 25cm ごとの波
            float n = 0.74f + rib * 0.08f + (float)r.NextDouble() * 0.03f;
            Color c = new Color(n, n, n);
            // さびの筋: 列ごとに強さが違い、上から下へ薄くなる
            float streak = Mathf.PerlinNoise(x * 0.13f, 3.1f);
            float fromTop = 1f - y / 255f;
            float rust = Mathf.Clamp01((streak - 0.5f) * 3f) * Mathf.Clamp01(1f - fromTop * 1.4f);
            rust += Mathf.Clamp01(Mathf.PerlinNoise(x * 0.08f + 7f, y * 0.08f) - 0.68f) * 2f; // さびの斑点
            c = Color.Lerp(c, new Color(0.42f, 0.22f, 0.11f), Mathf.Clamp01(rust) * 0.85f);
            c *= 1f - Mathf.Clamp01(1f - y / 40f) * 0.3f; // 下のほうの汚れ
            if (y >= 250) c = new Color(0.25f, 0.25f, 0.25f); // 上の端（雨どい）
            return c;
        });

        /// <summary>倉庫のシャッター（1 枚 = 幅 6m・高さ 5.5m）: 横の細い板・両側の枠・下の棒・さび。</summary>
        static Texture2D ShutterTexture() => TrackSceneBuilder.GeneratedTexture("PierShutter", 128, 128, (x, y, r) =>
        {
            if (x < 5 || x >= 123) return new Color(0.3f, 0.3f, 0.31f); // 枠
            if (y < 4) return new Color(0.22f, 0.22f, 0.23f);           // 下の棒
            float n = (y % 5 == 0 ? 0.42f : 0.6f) + (float)r.NextDouble() * 0.03f;
            Color c = new Color(n, n * 1.02f, n * 1.06f);
            float rust = Mathf.Clamp01((Mathf.PerlinNoise(x * 0.15f, 1.3f) - 0.55f) * 2.5f) * (y / 127f);
            c = Color.Lerp(c, new Color(0.4f, 0.22f, 0.12f), rust * 0.7f);
            c *= 1f - Mathf.Clamp01(1f - y / 24f) * 0.35f; // 下の汚れ
            return c;
        });

        /// <summary>新しい街のビルの窓の光（窓の位置はサーキットのビルと同じ。色は白い LED）。</summary>
        static Texture2D CoolWindowLightTexture() => TrackSceneBuilder.GeneratedTexture("PierWindowsLightCool", 128, 128, (x, y, r) =>
        {
            int px = x % 16, py = y % 16;
            bool glass = px >= 2 && px < 14 && py >= 4 && py < 13;
            return glass && CircuitSceneryBuilder.WindowLit(x / 16, y / 16) ? new Color(0.85f, 0.92f, 1f) : Color.black;
        });
    }
}
