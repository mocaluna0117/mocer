using System.Collections.Generic;
using Mocer.Environment;
using Mocer.Tracks;
using UnityEditor;
using UnityEngine;

namespace Mocer.EditorTools
{
    /// <summary>
    /// 峠の名所（トンネル・橋・展望台）の見た目を作る。シーン作成（TrackSceneBuilder）から呼ばれる。
    ///
    ///  ・トンネル: 中の壁とアーチの天井、照明、入口の壁（坑門）と名前の板、上にかぶさる山（地形とは別の形）。
    ///    山は当たり判定なし（車が入れない所にしかないので）。中の壁はガードレールと同じ位置にあり、当たり判定あり（シーン作成側で作る）。
    ///  ・橋: 路面の下の床版、橋脚、橋台、両端の親柱と名前、谷底の川。谷は地形の計算（TrackTerrain）で掘ってある。
    ///  ・展望台: ガードレールの外の広場（舗装・手すり・ベンチ・双眼鏡・自動販売機・看板・街灯）。車は入れない飾り。
    /// </summary>
    static class TrackLandmarkBuilder
    {
        // ---- 寸法 [m] ----
        public const float TunnelWallTop = 4.6f;  // トンネルの壁の高さ（ここから上がアーチの天井）
        const float TunnelCrown = 7.2f;           // 天井の一番高い所（路面から）
        const float PortalHalfWidth = 16f;        // 入口の壁（坑門）の幅の半分
        const float PortalTop = 11f;              // 入口の壁の高さ
        const float HillReach = 150f;             // トンネルの上の山が、道から横へ広がる最大の距離

        /// <summary>名所に使う材料（マテリアル）。</summary>
        public sealed class Palette
        {
            public Material concrete, tunnelWall, lamp, water, paving, metal, wood, grass, signGreen, vending, vendingPanel, stone;
        }

        public static Palette CreatePalette(Texture2D grass)
        {
            return new Palette
            {
                concrete = Textured("Concrete", ConcreteTexture(), 0.1f),
                tunnelWall = Textured("TunnelWall", TunnelTileTexture(), 0.35f),
                // 昔ながらのトンネルの橙色の照明（ナトリウム灯）。ユーザーが白（LED 風）より橙を選んだ（2026-12-03）。
                // 光の強さは、赤が少し 1 を超えるくらいにする（強すぎると 1 を超えた分が切られて、色が白く飛ぶ）
                lamp = Emissive("TunnelLamp", new Color(1f, 0.55f, 0.12f), 1.25f),
                water = SkidPadBuilder.GetOrCreateMaterial("RiverWater", new Color(0.10f, 0.20f, 0.22f), 0.93f, "Universal Render Pipeline/Lit"),
                paving = Textured("Paving", PavingTexture(), 0.2f),
                metal = SkidPadBuilder.GetOrCreateMaterial("RailMetal", new Color(0.55f, 0.57f, 0.6f), 0.6f, "Universal Render Pipeline/Lit"),
                wood = SkidPadBuilder.GetOrCreateMaterial("BenchWood", new Color(0.45f, 0.3f, 0.18f), 0.2f, "Universal Render Pipeline/Lit"),
                grass = Textured("HillGrass", grass, 0.05f),
                signGreen = SkidPadBuilder.GetOrCreateMaterial("SignGreen", new Color(0.05f, 0.32f, 0.2f), 0.3f, "Universal Render Pipeline/Lit"),
                vending = SkidPadBuilder.GetOrCreateMaterial("VendingBody", new Color(0.85f, 0.12f, 0.12f), 0.45f, "Universal Render Pipeline/Lit"),
                vendingPanel = Emissive("VendingPanel", new Color(0.95f, 0.97f, 1f), 1.6f),
                stone = SkidPadBuilder.GetOrCreateMaterial("BridgeStone", new Color(0.62f, 0.6f, 0.56f), 0.15f, "Universal Render Pipeline/Lit")
            };
        }

        // =====================================================================================
        // トンネル
        // =====================================================================================

        /// <summary>トンネルの中（アーチの天井・照明）と、入口の壁、上の山を作る。</summary>
        public static void BuildTunnel(Transform parent, TrackPath path, TrackDefinition def, TrackFeature tunnel, TunnelHill hill,
                                       Palette palette, string sceneName, List<Mesh> store)
        {
            var root = new GameObject(tunnel.name).transform;
            root.SetParent(parent, false);
            float w = def.WallDistance;

            // アーチの天井（内側が表。右の壁の上 → 天井 → 左の壁の上 の順）
            var arch = new List<Vector2>();
            const int archSteps = 10;
            for (int k = 0; k <= archSteps; k++)
            {
                float a = Mathf.PI * k / archSteps;
                arch.Add(new Vector2(w * Mathf.Cos(a), TunnelWallTop + (TunnelCrown - TunnelWallTop) * Mathf.Sin(a)));
            }
            Mesh archMesh = TrackMeshBuilder.Sweep(path, tunnel.from - 0.2f, tunnel.to + 0.2f, arch, 4f, $"{sceneName}_TunnelArch");
            GameObject archObject = TrackSceneBuilder.MeshObject(root, "Arch", archMesh, palette.concrete, false, store);
            // 天井は内側だけが表の板なので、ふつうの影の作り方だと、外から来る日光・月光をさえぎらない
            // （夜、月の光がトンネルの中の壁に差し込んで、紫っぽく見えた）。両面で影を作る
            archObject.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;

            // 照明: 天井の左右に、オレンジ色の灯りを 8m ごとに並べる（下から見える板）
            var lampVerts = new List<Vector3>();
            var lampTris = new List<int>();
            for (float d = tunnel.from + 4f; d < tunnel.to - 2f; d += 8f)
            {
                TrackFrame f = path.Evaluate(d);
                foreach (float side in new[] { -1f, 1f })
                {
                    float x = side * w * 0.62f;
                    float y = TunnelWallTop + (TunnelCrown - TunnelWallTop) * Mathf.Sqrt(1f - 0.62f * 0.62f) - 0.08f;
                    Vector3 c = f.position + f.right * x + Vector3.up * y;
                    AddQuadDown(lampVerts, lampTris, c, f.forward * 0.7f, f.right * 0.18f);
                }
            }
            var lamps = new Mesh { name = $"{sceneName}_TunnelLamps" };
            lamps.SetVertices(lampVerts);
            lamps.SetTriangles(lampTris, 0);
            lamps.RecalculateNormals();
            GameObject lampObject = TrackSceneBuilder.MeshObject(root, "Lamps", lamps, palette.lamp, false, store);
            lampObject.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // 本物の明かりも置く（約 20m ごと）。トンネルの中の全体の橙色は、周りからの光で出す（WeatherSystem の TunnelBlend）。
            // ここの明かりは、照明の下が少し明るくなる「光だまり」を作る。描き方が Forward+ なので、明かりの数の上限は気にしなくてよい
            int lightCount = Mathf.Max(2, Mathf.RoundToInt((tunnel.to - tunnel.from) / 20f));
            for (int i = 0; i < lightCount; i++)
            {
                float d = Mathf.Lerp(tunnel.from + 12f, tunnel.to - 12f, (i + 0.5f) / lightCount);
                TrackFrame f = path.Evaluate(d);
                var light = new GameObject("TunnelLight").AddComponent<Light>();
                light.transform.SetParent(root, false);
                light.transform.position = f.position + Vector3.up * (TunnelCrown - 1f);
                light.type = LightType.Point;
                light.color = new Color(1f, 0.55f, 0.2f); // 照明と同じ橙色（ナトリウム灯）
                light.range = 22f;
                light.intensity = 6f;
                light.shadows = LightShadows.None;
            }

            // 入口の壁（坑門）: 入口側は手前を、出口側は向こうを向く
            Portal(root, path, def, tunnel.from - 0.3f, -1f, tunnel.name, palette, $"{sceneName}_PortalIn", store);
            Portal(root, path, def, tunnel.to + 0.3f, 1f, tunnel.name, palette, $"{sceneName}_PortalOut", store);

            // 上にかぶさる山
            Mesh hillMesh = hill.BuildMesh($"{sceneName}_TunnelHill");
            GameObject hillObject = TrackSceneBuilder.MeshObject(root, "Hill", hillMesh, palette.grass, false, store);
            hillObject.isStatic = true;
        }

        /// <summary>
        /// トンネルの入口の壁（坑門）。アーチ形の穴があいた、コンクリートの大きな壁。
        /// facing: -1 なら道の手前側（入ってくる車）を向く、+1 なら先を向く。
        /// </summary>
        static void Portal(Transform parent, TrackPath path, TrackDefinition def, float distance, float facing, string name,
                           Palette palette, string meshName, List<Mesh> store)
        {
            TrackFrame f = path.Evaluate(distance);
            Vector3 right = new Vector3(f.right.x, 0f, f.right.z).normalized;
            float w = def.WallDistance;

            // 穴の縁（右下 → 右の壁 → アーチ → 左の壁 → 左下）と、外の縁（右下 → 右上 → 左上 → 左下）を同じ数の点に分けて、間を埋める
            var inner = new List<Vector2> { new Vector2(w, -1.5f), new Vector2(w, TunnelWallTop) };
            for (int k = 1; k < 10; k++)
            {
                float a = Mathf.PI * k / 10f;
                inner.Add(new Vector2(w * Mathf.Cos(a), TunnelWallTop + (TunnelCrown - TunnelWallTop) * Mathf.Sin(a)));
            }
            inner.Add(new Vector2(-w, TunnelWallTop));
            inner.Add(new Vector2(-w, -1.5f));
            var outer = new List<Vector2>
            {
                new Vector2(PortalHalfWidth, -1.5f), new Vector2(PortalHalfWidth, PortalTop),
                new Vector2(-PortalHalfWidth, PortalTop), new Vector2(-PortalHalfWidth, -1.5f)
            };
            const int samples = 40;
            List<Vector2> a1 = Resample(inner, samples), b1 = Resample(outer, samples);

            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int layer = 0; layer < 2; layer++)
            {
                // 表と裏（厚さ 1.2m の壁の、手前の面と奥の面）
                float offset = layer == 0 ? 0f : -facing * 1.2f;
                int start = vertices.Count;
                for (int i = 0; i < samples; i++)
                {
                    vertices.Add(f.position + right * a1[i].x + Vector3.up * a1[i].y + f.forward * offset);
                    vertices.Add(f.position + right * b1[i].x + Vector3.up * b1[i].y + f.forward * offset);
                }
                bool front = (layer == 0) == (facing > 0f);
                for (int i = 0; i < samples - 1; i++)
                {
                    int i0 = start + i * 2, o0 = i0 + 1, i1 = i0 + 2, o1 = i0 + 3;
                    if (front) { triangles.AddRange(new[] { i0, o0, i1, i1, o0, o1 }); }
                    else { triangles.AddRange(new[] { i0, i1, o0, i1, o1, o0 }); }
                }
            }
            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            TrackSceneBuilder.MeshObject(parent, "Portal", mesh, palette.concrete, false, store);

            // 上のふち（壁の厚みの上面）
            Vector3 topCenter = f.position + Vector3.up * (PortalTop + 0.15f) - f.forward * facing * 0.6f;
            Deco(parent, "PortalCap", topCenter, Quaternion.LookRotation(Flat(f.forward), Vector3.up),
                 new Vector3(PortalHalfWidth * 2f + 0.4f, 0.3f, 1.6f), palette.concrete);

            // 名前の板（入ってくる車から見える向き）
            Vector3 plateCenter = f.position + Vector3.up * (TunnelCrown + 1.6f) + f.forward * facing * 0.12f;
            Quaternion plateRotation = Quaternion.LookRotation(f.forward * -facing, Vector3.up); // 板の表が外を向く
            Deco(parent, "NamePlate", plateCenter, plateRotation, new Vector3(6.4f, 1.2f, 0.12f), palette.signGreen);
            Label(parent, name, plateCenter + f.forward * facing * 0.08f, f.forward * facing, 0.75f, Color.white);
        }

        /// <summary>折れ線を、長さで等分した count 個の点に分ける。</summary>
        static List<Vector2> Resample(List<Vector2> line, int count)
        {
            var lengths = new List<float> { 0f };
            for (int i = 1; i < line.Count; i++) lengths.Add(lengths[i - 1] + Vector2.Distance(line[i - 1], line[i]));
            float total = lengths[lengths.Count - 1];
            var result = new List<Vector2>();
            int seg = 0;
            for (int k = 0; k < count; k++)
            {
                float d = total * k / (count - 1);
                while (seg < line.Count - 2 && lengths[seg + 1] < d) seg++;
                float t = Mathf.InverseLerp(lengths[seg], lengths[seg + 1], d);
                result.Add(Vector2.Lerp(line[seg], line[seg + 1], t));
            }
            return result;
        }

        static void AddQuadDown(List<Vector3> vertices, List<int> triangles, Vector3 center, Vector3 halfAlong, Vector3 halfAcross)
        {
            int s = vertices.Count;
            vertices.Add(center - halfAlong - halfAcross);
            vertices.Add(center - halfAlong + halfAcross);
            vertices.Add(center + halfAlong - halfAcross);
            vertices.Add(center + halfAlong + halfAcross);
            // 下から見て表になる向き
            triangles.AddRange(new[] { s, s + 1, s + 2, s + 1, s + 3, s + 2 });
        }

        /// <summary>
        /// トンネルの上にかぶさる山の形。地形（高さの方眼）とは別のメッシュで作る（地形は道の下を通れる形にできないので）。
        /// 入口では低く（入口の壁に隠れる高さ）、奥へ行くほど高く広くなる。ほかの道の近くでは地面の下にもぐる。
        /// </summary>
        public sealed class TunnelHill
        {
            readonly TrackPath path;
            readonly TrackDefinition def;
            readonly float from, to;
            readonly float[,] heights;
            readonly Vector2 origin, size;
            readonly TrackSpatialIndex index;
            readonly List<int> frames = new List<int>(); // トンネルの区間の中心線の点

            public TunnelHill(TrackPath path, TrackDefinition def, TrackFeature tunnel, TrackSpatialIndex index,
                              float[,] heights, Vector2 origin, Vector2 size)
            {
                this.path = path; this.def = def; this.index = index;
                from = tunnel.from; to = tunnel.to;
                this.heights = heights; this.origin = origin; this.size = size;
                for (int i = 0; i < path.Count; i++)
                    if (path.frames[i].distance >= from && path.frames[i].distance <= to) frames.Add(i);
            }

            /// <summary>トンネルに沿った距離 s、道の中心から右へ l [m] の地点の、山の高さ。地面より下なら地面より少し下。</summary>
            float HeightAt(float s, float l, Vector3 p)
            {
                float ground = TrackTerrain.Sample(heights, origin, size, p.x, p.z);
                float roadY = path.Evaluate(s).position.y;
                float e = Mathf.Min(s - from, to - s);                    // 近いほうの入口からの距離
                float peak = roadY + Mathf.Min(TunnelCrown + 3.2f + 0.45f * e, 34f); // 入口では入口の壁より低い
                float slope = 7f + 1.5f * e;                              // 頂上から地面まで下りる横の長さ
                float profile = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(9f, 9f + slope, Mathf.Abs(l)));
                float hidden = ground - 0.6f;
                float h = Mathf.Lerp(hidden, Mathf.Max(peak, hidden), profile);

                // ほかの道（トンネルの前後60mより外）の近くでは、山を地面の下へもぐらせる
                float open = OpenRoadDistance(p.x, p.z);
                float keep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(def.WallDistance + 4f, def.WallDistance + 40f, open));
                return Mathf.Lerp(hidden, h, keep);
            }

            float OpenRoadDistance(float x, float z)
            {
                float best = float.PositiveInfinity;
                index.ForEachNear(x, z, 60f, (i, d2) =>
                {
                    float d = path.frames[i].distance;
                    if (d >= from - 60f && d <= to + 60f) return;
                    best = Mathf.Min(best, Mathf.Sqrt(d2));
                });
                return best;
            }

            /// <summary>その地点に山があれば、その高さを返す（木を山の上に植えるため）。</summary>
            public bool TryHeight(float x, float z, out float height)
            {
                height = 0f;
                // トンネルの区間の中心線で、一番近い点を探す（水平の距離で）
                float best = float.MaxValue;
                int bestIndex = -1;
                foreach (int i in frames)
                {
                    Vector3 q = path.frames[i].position;
                    float d2 = (q.x - x) * (q.x - x) + (q.z - z) * (q.z - z);
                    if (d2 < best) { best = d2; bestIndex = i; }
                }
                if (bestIndex < 0) return false;
                TrackFrame f = path.frames[bestIndex];
                float along = (x - f.position.x) * f.forward.x + (z - f.position.z) * f.forward.z;
                float s = f.distance + along;
                if (s <= from || s >= to) return false;
                float l = (x - f.position.x) * f.right.x + (z - f.position.z) * f.right.z;
                if (Mathf.Abs(l) > HillReach) return false;
                height = HeightAt(s, l, new Vector3(x, 0f, z));
                return height > TrackTerrain.Sample(heights, origin, size, x, z);
            }

            /// <summary>山のメッシュ（トンネルに沿って 4m、横に 4m ごとの方眼）。</summary>
            public Mesh BuildMesh(string name)
            {
                int along = Mathf.Max(2, Mathf.CeilToInt((to - from) / 4f) + 1);
                int across = Mathf.CeilToInt(HillReach * 2f / 4f) + 1;
                var vertices = new List<Vector3>();
                var uvs = new List<Vector2>();
                var triangles = new List<int>();
                for (int a = 0; a < along; a++)
                {
                    float s = Mathf.Lerp(from, to, (float)a / (along - 1));
                    TrackFrame f = path.Evaluate(s);
                    Vector3 right = new Vector3(f.right.x, 0f, f.right.z).normalized;
                    for (int c = 0; c < across; c++)
                    {
                        float l = Mathf.Lerp(-HillReach, HillReach, (float)c / (across - 1));
                        Vector3 p = f.position + right * l;
                        p.y = HeightAt(s, l, p);
                        vertices.Add(p);
                        uvs.Add(new Vector2(p.x / 6f, p.z / 6f)); // 地形の草と同じ 6m ごとの模様
                        if (a == 0 || c == 0) continue;
                        int v00 = (a - 1) * across + (c - 1), v01 = v00 + 1, v10 = a * across + (c - 1), v11 = v10 + 1;
                        // 上から見て表になる向き（右へ並べた列、進む向きへ並べた行）
                        triangles.AddRange(new[] { v00, v10, v01, v01, v10, v11 });
                    }
                }
                var mesh = new Mesh { name = name };
                if (vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        // =====================================================================================
        // 橋
        // =====================================================================================

        /// <param name="groundAt">地形の高さ（x, z → 高さ）。川の長さを決めるのに使う</param>
        public static void BuildBridge(Transform parent, TrackPath path, TrackDefinition def, TrackFeature bridge, TrackTerrain.Valley valley,
                                       System.Func<float, float, float> groundAt, Palette palette, string sceneName, List<Mesh> store)
        {
            var root = new GameObject(bridge.name).transform;
            root.SetParent(parent, false);
            float w = def.WallDistance;

            // 床版（路面の下のコンクリートの板）: 上のふち → 右の側面 → 底 → 左の側面 → 上のふち
            var deck = new List<Vector2>
            {
                new Vector2(w, -0.02f), new Vector2(w + 0.4f, -0.02f), new Vector2(w + 0.4f, -1.7f),
                new Vector2(-w - 0.4f, -1.7f), new Vector2(-w - 0.4f, -0.02f), new Vector2(-w, -0.02f)
            };
            Mesh deckMesh = TrackMeshBuilder.Sweep(path, bridge.from - 1f, bridge.to + 1f, deck, 6f, $"{sceneName}_BridgeDeck");
            TrackSceneBuilder.MeshObject(root, "Deck", deckMesh, palette.concrete, false, store);

            TrackFrame a = path.Evaluate(bridge.from), b = path.Evaluate(bridge.to);
            Vector3 along = new Vector3(valley.along.x, 0f, valley.along.y);
            Quaternion facing = Quaternion.LookRotation(along, Vector3.up);
            float floor = valley.FloorY;

            // 橋脚（2本）: 床版の下から谷底の少し下まで
            for (int k = 1; k <= 2; k++)
            {
                TrackFrame f = path.Evaluate(Mathf.Lerp(bridge.from, bridge.to, k / 3f));
                float top = f.position.y - 1.7f, bottom = floor - 3f;
                Deco(root, "Pier", new Vector3(f.position.x, (top + bottom) * 0.5f, f.position.z), facing,
                     new Vector3(w * 1.3f, top - bottom, 2.4f), palette.concrete);
                Deco(root, "PierCap", new Vector3(f.position.x, top - 0.4f, f.position.z), facing,
                     new Vector3(w * 2f + 0.6f, 0.8f, 3f), palette.concrete);
            }
            // 橋台（両端の土台）
            foreach (TrackFrame f in new[] { a, b })
            {
                float top = f.position.y - 1.7f;
                Deco(root, "Abutment", new Vector3(f.position.x, top - 5f, f.position.z), facing,
                     new Vector3(w * 2f + 1.6f, 10f, 4f), palette.concrete);
            }

            // 親柱（橋の両端の、石の柱）と、橋の名前
            foreach ((TrackFrame f, float dir) in new[] { (a, 1f), (b, -1f) })
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    Vector3 p = f.position + f.right * side * (w + 0.35f) + Vector3.up * 0.7f;
                    Deco(root, "Pillar", p, Quaternion.LookRotation(f.forward, Vector3.up), new Vector3(0.7f, 1.6f, 0.7f), palette.stone);
                    if (side > 0f)
                    {
                        // 名前は、橋へ向かってくる車から見える向きに（入口側は手前を、出口側の柱は向こうを向く）
                        Vector3 normal = -f.forward * dir;
                        Label(root, bridge.name, p + normal * 0.37f + Vector3.up * 0.25f, -normal, 0.16f, new Color(0.15f, 0.15f, 0.15f));
                    }
                }
            }

            // 谷底の川（橋と直角に流れる、平らな水面の板）。地形より低い所だけ水面が見える。
            // 谷の外で地面が水面より低くなる所まで延ばすと、水面が宙に浮いて見えるので、その手前で止める
            Vector3 mid = (a.position + b.position) * 0.5f;
            Vector3 across = new Vector3(valley.across.x, 0f, valley.across.y);
            float level = floor + 0.9f, halfWidth = valley.length * 0.32f;
            float Reach(float direction)
            {
                const float step = 4f, maxReach = 300f;
                float reach = 0f;
                while (reach < maxReach)
                {
                    Vector3 p = mid + across * (direction * (reach + step));
                    float ground = groundAt(p.x, p.z);
                    // この先は地面が谷底より低い（水面が地面から浮いてしまう）。谷底は水面の 0.9m 下が正しい
                    if (ground < floor - 0.5f) break;
                    reach += step;
                    if (ground > level + 6f) break;   // 水面は地面の下に十分もぐった（この先は見えない）
                }
                return reach;
            }
            float back = Reach(-1f), ahead = Reach(1f);
            var water = new Mesh { name = $"{sceneName}_River" };
            Vector3 c = new Vector3(mid.x, level, mid.z);
            water.SetVertices(new List<Vector3>
            {
                c - across * back - along * halfWidth, c - across * back + along * halfWidth,
                c + across * ahead - along * halfWidth, c + across * ahead + along * halfWidth
            });
            water.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) });
            water.SetTriangles(UpFacing(water.vertices), 0);
            water.RecalculateNormals();
            water.RecalculateBounds();
            GameObject river = TrackSceneBuilder.MeshObject(root, "River", water, palette.water, false, store);
            river.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>4つの頂点（0-1 が手前の辺、2-3 が奥の辺）の四角形を、上から見て表になる三角形にする。</summary>
        static int[] UpFacing(Vector3[] v)
        {
            Vector3 n = Vector3.Cross(v[2] - v[0], v[1] - v[0]);
            return n.y >= 0f ? new[] { 0, 2, 1, 1, 2, 3 } : new[] { 0, 1, 2, 1, 3, 2 };
        }

        // =====================================================================================
        // 展望台
        // =====================================================================================

        public static void BuildViewpoint(Transform parent, TrackPath path, TrackDefinition def, TrackFeature vp,
                                          Palette palette, string sceneName, List<Mesh> store)
        {
            var root = new GameObject(vp.name).transform;
            root.SetParent(parent, false);
            float w = def.WallDistance, depth = TrackTerrain.ViewpointDepth;
            float side = vp.side >= 0 ? 1f : -1f;

            // 広場の舗装と、外側のふち（左から右へ並べると上向きの面になる）
            List<Vector2> plaza = side > 0f
                ? new List<Vector2> { new Vector2(w + 0.15f, -0.12f), new Vector2(w + depth, -0.12f), new Vector2(w + depth, -0.7f) }
                : new List<Vector2> { new Vector2(-w - depth, -0.7f), new Vector2(-w - depth, -0.12f), new Vector2(-w - 0.15f, -0.12f) };
            Mesh plazaMesh = TrackMeshBuilder.Sweep(path, vp.from, vp.to, plaza, 3f, $"{sceneName}_Plaza", flatUp: true);
            TrackSceneBuilder.MeshObject(root, "Plaza", plazaMesh, palette.paving, false, store);

            // 外側の手すり（上の横棒と、2.5m ごとの柱）
            float railX = side * (w + depth - 0.3f);
            const float r = 0.05f;
            var rail = new List<Vector2>
            {
                new Vector2(railX - r, 1.05f), new Vector2(railX + r, 1.05f), new Vector2(railX + r, 0.95f),
                new Vector2(railX - r, 0.95f), new Vector2(railX - r, 1.05f)
            };
            Mesh railMesh = TrackMeshBuilder.Sweep(path, vp.from + 0.5f, vp.to - 0.5f, rail, 2f, $"{sceneName}_PlazaRail", flatUp: true);
            TrackSceneBuilder.MeshObject(root, "Rail", railMesh, palette.metal, false, store);
            for (float d = vp.from + 0.5f; d <= vp.to - 0.4f; d += 2.5f)
            {
                TrackFrame f = path.Evaluate(d);
                Vector3 p = f.position + Flat(f.right) * railX + Vector3.up * 0.4f;
                Deco(root, "RailPost", p, Quaternion.identity, new Vector3(0.08f, 1.1f, 0.08f), palette.metal);
            }

            float mid = (vp.from + vp.to) * 0.5f;
            Vector3 floor = Vector3.up * -0.12f; // 広場の舗装の高さ（路面から）
            // ベンチ（2つ。谷のほうを向く）
            foreach (float d in new[] { mid - 7f, mid + 7f })
            {
                TrackFrame f = path.Evaluate(d);
                Vector3 outward = Flat(f.right) * side;
                Vector3 p = f.position + outward * (w + depth - 3f) + floor;
                Quaternion look = Quaternion.LookRotation(outward, Vector3.up);
                Deco(root, "BenchSeat", p + Vector3.up * 0.42f, look, new Vector3(1.8f, 0.08f, 0.45f), palette.wood);
                Deco(root, "BenchBack", p + Vector3.up * 0.75f - outward * 0.22f, look, new Vector3(1.8f, 0.4f, 0.06f), palette.wood);
                Deco(root, "BenchLegs", p + Vector3.up * 0.2f, look, new Vector3(1.6f, 0.4f, 0.35f), palette.metal);
            }

            // 双眼鏡（谷のほうを向く）
            {
                TrackFrame f = path.Evaluate(mid);
                Vector3 outward = Flat(f.right) * side;
                Vector3 p = f.position + outward * (w + depth - 1.0f) + floor;
                Quaternion look = Quaternion.LookRotation(outward, Vector3.up);
                Deco(root, "ScopePost", p + Vector3.up * 0.6f, look, new Vector3(0.14f, 1.2f, 0.14f), palette.metal);
                Deco(root, "ScopeHead", p + Vector3.up * 1.3f, look, new Vector3(0.45f, 0.3f, 0.5f), palette.signGreen);
            }

            // 自動販売機（ガードレールのそば。広場のほうを向く）
            {
                TrackFrame f = path.Evaluate(vp.from + 3f);
                Vector3 outward = Flat(f.right) * side;
                Vector3 p = f.position + outward * (w + 1.4f) + floor;
                Quaternion look = Quaternion.LookRotation(outward, Vector3.up);
                Deco(root, "VendingMachine", p + Vector3.up * 0.9f, look, new Vector3(1.0f, 1.8f, 0.75f), palette.vending);
                Deco(root, "VendingPanel", p + Vector3.up * 1.05f + outward * 0.38f, look, new Vector3(0.82f, 1.1f, 0.02f), palette.vendingPanel);
            }

            // 看板「○○展望台」（走ってくる車から見える向き）
            {
                TrackFrame f = path.Evaluate(vp.from + 0.5f);
                Vector3 p = f.position + Flat(f.right) * side * (w + 1.2f) + floor;
                Quaternion look = Quaternion.LookRotation(-Flat(f.forward), Vector3.up);
                Deco(root, "SignPostL", p - Flat(f.right) * 1.3f + Vector3.up * 1.2f, look, new Vector3(0.1f, 2.4f, 0.1f), palette.metal);
                Deco(root, "SignPostR", p + Flat(f.right) * 1.3f + Vector3.up * 1.2f, look, new Vector3(0.1f, 2.4f, 0.1f), palette.metal);
                Vector3 board = p + Vector3.up * 2.4f;
                Deco(root, "SignBoard", board, look, new Vector3(3.2f, 0.85f, 0.08f), palette.signGreen);
                Label(root, vp.name, board - Flat(f.forward) * 0.05f, -Flat(f.forward), 0.5f, Color.white);
            }

            // 街灯
            StreetLight(root, path.Evaluate(mid), side * (w + 1.0f), side, palette);
        }

        /// <summary>道の横に立つ街灯（柱と、道の上へ伸びる腕と、光る灯り）。</summary>
        public static void StreetLight(Transform parent, TrackFrame f, float lateral, float side, Palette palette)
        {
            Vector3 right = Flat(f.right);
            LampPost(parent, f.position + right * lateral, -right * side, palette.metal, palette.lamp);
        }

        /// <summary>
        /// 街灯 1 本（柱・腕・灯り・下を照らす光）。armDirection は腕の伸びる向き（水平）。
        /// 光は 2026-12-08 に足した（前は灯りの箱が光って見えるだけで、まわりを照らしていなかった。「夜が暗すぎる」）。
        /// armHeight・intensity・range・color は、場所ごとに変えたいとき（夜の埠頭の高い街灯など）だけ渡す。
        /// 渡さなければ、峠・テスト広場と同じ街灯になる。
        /// </summary>
        public static void LampPost(Transform parent, Vector3 foot, Vector3 armDirection, Material metal, Material lamp,
                                    float armHeight = 6.9f, float intensity = 130f, float range = 36f, Color? color = null)
        {
            Vector3 dir = Flat(armDirection);
            float poleLength = armHeight + 0.7f; // 下の0.6mは地面に埋まる
            Deco(parent, "LightPole", foot + Vector3.up * (poleLength * 0.5f - 0.6f), Quaternion.identity, new Vector3(0.16f, poleLength, 0.16f), metal);
            Vector3 arm = foot + Vector3.up * armHeight + dir * 1.0f;
            Deco(parent, "LightArm", arm, Quaternion.LookRotation(dir, Vector3.up), new Vector3(0.1f, 0.1f, 2.0f), metal);
            Vector3 head = arm + dir * 1.0f - Vector3.up * 0.1f;
            Deco(parent, "LightHead", head, Quaternion.LookRotation(dir, Vector3.up), new Vector3(0.35f, 0.12f, 0.6f), lamp);
            var go = new GameObject("LampLight");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(head - Vector3.up * 0.2f, Quaternion.LookRotation(Vector3.down, dir));
            Light light = go.AddComponent<Light>();
            light.type = LightType.Spot;
            light.spotAngle = 130f;
            light.innerSpotAngle = 60f;
            light.range = range;
            light.intensity = intensity; // 2026-12-09 に 90 → 130（ユーザー: 夜の駐車場を「もう少しだけ明るくしたい」）
            light.color = color ?? new Color(1f, 0.78f, 0.5f); // ナトリウム灯の暖かい色（差し色の橙と合う）
            light.shadows = LightShadows.None;   // 影を出すと重いので出さない
        }

        // =====================================================================================
        // 部品
        // =====================================================================================

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z).normalized;

        /// <summary>飾りの箱（当たり判定なし）。</summary>
        public static GameObject Deco(Transform parent, string name, Vector3 center, Quaternion rotation, Vector3 size, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(center, rotation);
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            go.isStatic = true;
            return go;
        }

        /// <summary>看板の文字。normal は文字の表が向く向き（読む人のほう）。</summary>
        internal static void Label(Transform parent, string text, Vector3 position, Vector3 normal, float height, Color color)
        {
            var go = new GameObject("Label_" + text);
            go.transform.SetParent(parent, false);
            // TextMesh の文字は、物体の後ろ（-z の側）から +z の向きに見たときに読める。
            // 読む人は normal の側にいるので、物体の前（+z）を normal と逆に向ける
            go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(-normal, Vector3.up));
            var label = go.AddComponent<WorldLabel>();
            label.text = text;
            label.height = height;
            label.color = color;
            label.material = WorldTextMaterial();
        }

        /// <summary>
        /// 看板の文字の材料（シェーダー Mocer/WorldText。手前に物があれば隠れる）。
        /// ファイルにしてシーンから参照するので、アプリを作るときにシェーダーも一緒に入る。
        /// </summary>
        static Material WorldTextMaterial()
        {
            string path = $"{SkidPadBuilder.MaterialDir}/WorldText.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            Shader shader = Shader.Find("Mocer/WorldText");
            if (shader == null)
            {
                Debug.LogWarning("[MOCER] シェーダー Mocer/WorldText が見つからないので、看板の文字はフォントの材料で描きます（壁を透けて見えます）");
                return null;
            }
            material = new Material(shader) { name = "WorldText" };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static Material Textured(string name, Texture2D texture, float smoothness)
        {
            string path = $"{SkidPadBuilder.MaterialDir}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>自分で光る材料（照明・自動販売機の正面）。</summary>
        /// <summary>光る材料（ほかの場所を作るスクリプトからも使う。テスト広場の街灯）。</summary>
        public static Material EmissiveMaterial(string name, Color color, float intensity) => Emissive(name, color, intensity);

        static Material Emissive(string name, Color color, float intensity)
        {
            string path = $"{SkidPadBuilder.MaterialDir}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            // 色は、すでにある材料にも毎回入れ直す（ここの値を変えたら、シーンを作り直すだけで届くように）
            material.SetColor("_BaseColor", color);
            material.SetColor("_EmissionColor", color * intensity);
            // 光る設定（前に作った材料で消えていた分も、ここで直る）。色の変更もいっしょに保存される
            SkidPadBuilder.KeepEmission(material);
            return material;
        }

        // ---- 模様（テクスチャ）。自分で作るので、素材の使用許諾の心配がない ----

        static Texture2D ConcreteTexture() => TrackSceneBuilder.GeneratedTexture("Concrete", 128, 128, (x, y, r) =>
        {
            // 日なたで白く飛ばないよう、少し暗めの灰色
            float n = 0.52f + (float)r.NextDouble() * 0.06f + Mathf.PerlinNoise(x * 0.08f, y * 0.08f) * 0.06f;
            return new Color(n, n * 0.99f, n * 0.96f);
        });

        static Texture2D TunnelTileTexture() => TrackSceneBuilder.GeneratedTexture("TunnelTiles", 256, 256, (x, y, r) =>
        {
            // 4m × 壁の高さぶんに、横8枚・縦11段の白っぽいタイル。下の2段は汚れて暗い
            bool grout = x % 32 < 2 || y % 23 < 2;
            float n = grout ? 0.45f : 0.78f + (float)r.NextDouble() * 0.05f;
            if (y < 46) n *= 0.7f;
            return new Color(n, n, n * 0.97f);
        });

        static Texture2D PavingTexture() => TrackSceneBuilder.GeneratedTexture("Paving", 128, 128, (x, y, r) =>
        {
            // れんが敷き（半分ずつずらす）
            int row = y / 16;
            int xx = (x + (row % 2) * 16) % 32;
            bool joint = xx < 2 || y % 16 < 2;
            float n = joint ? 0.42f : 0.6f + (float)r.NextDouble() * 0.06f;
            return new Color(n * 1.05f, n * 0.95f, n * 0.85f);
        });
    }
}
