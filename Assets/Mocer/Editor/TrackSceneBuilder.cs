using System.Collections.Generic;
using System.IO;
using Mocer.Cameras;
using Mocer.Controls;
using Mocer.Environment;
using Mocer.Hud;
using Mocer.Race;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Mocer.EditorTools
{
    /// <summary>
    /// コース（峠・サーキット）のシーンを自動で組み立てる。
    /// コースの設計図（TrackLibrary）から、路面・白線・縁石・壁・地形・木・車・カメラ・天候・タイム計測を作る。
    /// </summary>
    public static class TrackSceneBuilder
    {
        const string SceneDir = "Assets/Mocer/Scenes";
        const string TrackAssetDir = SkidPadBuilder.GeneratedDir + "/Tracks";

        [MenuItem("MOCER/セットアップ/峠コースのシーンを作成（作り直し）")]
        public static void BuildTougeFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(TrackLibrary.CreateTouge(), "Touge");
            EditorUtility.DisplayDialog("MOCER", "峠コースのシーン（Touge）を作成しました。\n再生ボタン（▶）で走れます。", "OK");
        }

        [MenuItem("MOCER/セットアップ/サーキットのシーンを作成（作り直し）")]
        public static void BuildCircuitFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(TrackLibrary.CreateCircuit(), "Circuit");
            EditorUtility.DisplayDialog("MOCER", "サーキットのシーン（Circuit）を作成しました。\n再生ボタン（▶）で走れます。", "OK");
        }

        [MenuItem("MOCER/セットアップ/すべてのシーンを作成（作り直し）")]
        public static void BuildAllFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAll();
            EditorUtility.DisplayDialog("MOCER", "タイトル・ガレージ・テスト広場・峠・峠バトル・サーキット・サーキットレースのシーンを作成しました。\nいまはタイトルのシーンが開いています。▶で始められます。", "OK");
        }

        /// <summary>コマンドラインから実行する用（-executeMethod で呼ぶ）。</summary>
        public static void BuildAllFromCommandLine()
        {
            BuildAll();
        }

        static void BuildAll()
        {
            SkidPadBuilder.BuildFromCommandLine();
            Build(TrackLibrary.CreateTouge(), "Touge");
            Build(TrackLibrary.CreateTouge(), "TougeBattle", battle: true);
            Build(TrackLibrary.CreateCircuit(), "Circuit");
            Build(TrackLibrary.CreateCircuit(), "CircuitRace", race: true);
            GarageSceneBuilder.Build();
            TitleSceneBuilder.Build(); // 最後に作ったシーンが開いたままになる
            SkidPadBuilder.RegisterScenes();
        }

        /// <param name="battle">true なら、AIの車を置いて峠バトル（先行・後追い）のシーンにする</param>
        /// <param name="race">true なら、AIの車5台を並べてサーキットレース（3周）のシーンにする</param>
        static void Build(TrackDefinition def, string sceneName, bool battle = false, bool race = false)
        {
            SkidPadBuilder.EnsureFolder(SceneDir);
            SkidPadBuilder.EnsureFolder(TrackAssetDir);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var path = new TrackPath(def.controlPoints, def.closed, def.sampleSpacing);
            var meshes = new List<Mesh>();

            // ---- 見た目の材料 ----
            Material road = TexturedMaterial("Road", RoadTexture(), 0.25f);
            Material line = SkidPadBuilder.GetOrCreateMaterial("LineWhite", new Color(0.92f, 0.92f, 0.92f), 0f, "Universal Render Pipeline/Unlit");
            Material curb = TexturedMaterial("Curb", CurbTexture(), 0.3f);
            Material wall = def.wallStyle == WallStyle.Guardrail
                ? SkidPadBuilder.GetOrCreateMaterial("Guardrail", new Color(0.72f, 0.74f, 0.78f), 0.65f, "Universal Render Pipeline/Lit")
                : SkidPadBuilder.GetOrCreateMaterial("TireBarrier", new Color(0.07f, 0.07f, 0.08f), 0.15f, "Universal Render Pipeline/Lit");
            Material checker = TexturedMaterial("Checker", CheckerTexture(), 0.2f);
            Material trunk = SkidPadBuilder.GetOrCreateMaterial("TreeTrunk", new Color(0.3f, 0.2f, 0.12f), 0.05f, "Universal Render Pipeline/Lit");
            Material leaves = SkidPadBuilder.GetOrCreateMaterial("TreeLeaves", new Color(0.1f, 0.24f, 0.1f), 0.05f, "Universal Render Pipeline/Lit");

            // ---- コース ----
            var root = new GameObject("Track");
            var runtime = root.AddComponent<TrackRuntime>();
            runtime.definition = def;
            var wetRenderers = new List<Renderer>();

            float roadEdge = def.PavedEdge;
            bool[] curbMask = def.curbs ? TrackMeshBuilder.CurbMask(path) : null;
            List<int[]> chunks = TrackMeshBuilder.ChunkRanges(path);
            for (int c = 0; c < chunks.Count; c++)
            {
                int[] idx = chunks[c];
                float centerDistance = path.frames[idx[idx.Length / 2]].distance;
                var section = new GameObject($"Section_{c:00}");
                section.transform.SetParent(root.transform, false);

                // 路面（路肩も含む）。当たり判定あり
                Mesh roadMesh = TrackMeshBuilder.Strip(path, idx, -roadEdge, roadEdge, 0f, 10f, null, $"{sceneName}_Road_{c:00}");
                GameObject roadObject = MeshObject(section.transform, "Road", roadMesh, road, true, meshes);
                TrackSurface surface = roadObject.AddComponent<TrackSurface>();
                surface.grip = 1f;
                surface.waterFactor = def.WaterFactorAt(centerDistance);
                wetRenderers.Add(roadObject.GetComponent<Renderer>());

                // 白線（両端の実線と、峠はセンターラインの破線）。当たり判定なし
                var lineParts = new List<Mesh>
                {
                    TrackMeshBuilder.Strip(path, idx, -(def.HalfWidth - 0.1f), -(def.HalfWidth - 0.25f), 0.012f, 10f),
                    TrackMeshBuilder.Strip(path, idx, def.HalfWidth - 0.25f, def.HalfWidth - 0.1f, 0.012f, 10f)
                };
                if (def.centerLine)
                    lineParts.Add(TrackMeshBuilder.Strip(path, idx, -0.075f, 0.075f, 0.012f, 10f, d => Mathf.Repeat(d, 8f) < 4f));
                Mesh lines = Combine(lineParts, $"{sceneName}_Lines_{c:00}");
                wetRenderers.Add(MeshObject(section.transform, "Lines", lines, line, false, meshes).GetComponent<Renderer>());

                // 縁石（カーブの両側）。少し盛り上がっていて、当たり判定あり
                if (curbMask != null)
                {
                    System.Func<float, bool> inCurb = d => curbMask[path.IndexAt(d)];
                    Mesh curbs = Combine(new List<Mesh>
                    {
                        TrackMeshBuilder.Strip(path, idx, -(roadEdge + 1f), -roadEdge, 0.02f, 4f, inCurb),
                        TrackMeshBuilder.Strip(path, idx, roadEdge, roadEdge + 1f, 0.02f, 4f, inCurb)
                    }, $"{sceneName}_Curbs_{c:00}");
                    if (curbs.vertexCount > 0 && curbs.triangles.Length > 0)
                    {
                        GameObject curbObject = MeshObject(section.transform, "Curbs", curbs, curb, true, meshes);
                        curbObject.AddComponent<TrackSurface>().grip = 0.9f;
                        wetRenderers.Add(curbObject.GetComponent<Renderer>());
                    }
                }

                // 壁（左右）。当たり判定あり
                Mesh walls = Combine(new List<Mesh>
                {
                    TrackMeshBuilder.Wall(path, idx, -def.WallDistance, -0.8f, def.wallHeight, 4f),
                    TrackMeshBuilder.Wall(path, idx, def.WallDistance, -0.8f, def.wallHeight, 4f)
                }, $"{sceneName}_Walls_{c:00}");
                MeshObject(section.transform, "Walls", walls, wall, true, meshes);
            }

            // 峠は道の両端（スタートの後ろ・ゴールの先）を壁でふさぐ
            if (!def.closed)
            {
                Material capMaterial = wall;
                MeshObject(root.transform, "EndWallStart", CrossWall(path, 0.5f, def.WallDistance, def.wallHeight, $"{sceneName}_EndWallStart"), capMaterial, true, meshes);
                MeshObject(root.transform, "EndWallFinish", CrossWall(path, path.Length - 0.5f, def.WallDistance, def.wallHeight, $"{sceneName}_EndWallFinish"), capMaterial, true, meshes);
            }

            // スタートライン（とゴールライン）
            CreateLine(root.transform, path, def.startDistance, def.HalfWidth, checker, $"{sceneName}_StartLine", meshes);
            if (!def.closed) CreateLine(root.transform, path, def.startDistance + def.RunLength(path), def.HalfWidth, checker, $"{sceneName}_FinishLine", meshes);

            // ---- 地形と木 ----
            var index = new TrackSpatialIndex(path);
            Terrain terrain = CreateTerrain(def, path, index, sceneName, out float[,] heights, out Vector2 origin, out Vector2 size);
            CreateFarGround(terrain, origin, size, sceneName, meshes);
            CreateTrees(def, index, terrain, heights, origin, size, sceneName, trunk, leaves, meshes);
            if (def.kind == TrackKind.Circuit) CreateCircuitBuildings(def, path);

            // メッシュをアセットとして保存する（シーンから参照できるように、シーンより先に保存する）
            string meshAssetPath = $"{TrackAssetDir}/{sceneName}Meshes.asset";
            AssetDatabase.DeleteAsset(meshAssetPath);
            AssetDatabase.CreateAsset(meshes[0], meshAssetPath);
            for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], meshAssetPath);

            // ---- 車 ----
            CarSpec spec = AssetDatabase.LoadAssetAtPath<CarSpec>(SkidPadBuilder.SpecAssetPath);
            if (spec == null)
            {
                SkidPadBuilder.EnsureFolder(Path.GetDirectoryName(SkidPadBuilder.SpecAssetPath));
                spec = CarSpecFactory.CreateFRTurboCoupe();
                AssetDatabase.CreateAsset(spec, SkidPadBuilder.SpecAssetPath);
            }
            VehicleController car = CarFactory.Create(spec, true, CarMaterials());
            TrackFrame grid = path.Evaluate(def.startDistance - def.gridBehind);
            car.transform.SetPositionAndRotation(grid.position + grid.up * 0.05f, grid.Rotation);
            car.gameObject.AddComponent<PlayerDriverInput>();

            // ---- カメラ・ライト ----
            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.farClipPlane = 2500f;
                cam.transform.position = car.transform.position - grid.forward * 6.2f + Vector3.up * 2.1f;
                cam.transform.LookAt(car.transform.position + Vector3.up);
                cam.gameObject.AddComponent<ChaseCamera>().target = car;
            }
            Light sun = null;
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { sun = l; break; }
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
                sun.shadows = LightShadows.Soft;
            }

            // ---- 天候 ----
            var weather = new GameObject("Weather").AddComponent<WeatherSystem>();
            weather.sun = sun;
            weather.viewCamera = cam;
            weather.wetRenderers = wetRenderers;
            Texture2D softDot = SkidPadBuilder.GetOrCreateSoftDotTexture();
            weather.rainMaterial = SkidPadBuilder.GetOrCreateParticleMaterial("RainDrop", new Color(0.78f, 0.82f, 0.9f, 0.5f), softDot);
            weather.sprayMaterial = SkidPadBuilder.GetOrCreateParticleMaterial("Spray", new Color(0.9f, 0.92f, 0.95f, 0.35f), softDot);
            SkidPadBuilder.AddCarEffects(softDot);

            if (battle)
            {
                // ---- 峠バトル: 相手のAIの車（青）と、バトルの進行・表示 ----
                VehicleController rival = CarFactory.Create(spec, true, CarMaterials(new Color(0.12f, 0.32f, 0.85f), "CarBodyRival"));
                rival.gameObject.name = "RivalCar";
                TrackFrame behind = path.Evaluate(def.startDistance - def.gridBehind - 10f);
                rival.transform.SetPositionAndRotation(behind.position + behind.up * 0.05f, behind.Rotation);
                var ai = rival.gameObject.AddComponent<Mocer.AI.AIDriver>();
                ai.track = runtime;
                var tougeBattle = new GameObject("TougeBattle").AddComponent<TougeBattle>();
                tougeBattle.track = runtime;
                tougeBattle.player = car;
                tougeBattle.opponent = rival;
                new GameObject("BattleHUD").AddComponent<BattleHUD>().battle = tougeBattle;
            }
            else if (race)
            {
                // ---- サーキットレース: 相手のAIの車5台（色違い）と、レースの進行・表示 ----
                Color[] colors =
                {
                    new Color(0.12f, 0.32f, 0.85f), new Color(0.92f, 0.92f, 0.9f), new Color(0.95f, 0.75f, 0.1f),
                    new Color(0.1f, 0.55f, 0.25f), new Color(0.08f, 0.08f, 0.1f)
                };
                var circuitRace = new GameObject("CircuitRace").AddComponent<CircuitRace>();
                circuitRace.track = runtime;
                circuitRace.player = car;
                for (int i = 0; i < colors.Length; i++)
                {
                    VehicleController rival = CarFactory.Create(spec, true, CarMaterials(colors[i], $"CarBodyRival{i}"));
                    rival.gameObject.name = $"Rival{i + 1}_{CircuitRace.RivalNames[i]}";
                    TrackFrame slot = path.Evaluate(def.startDistance - def.gridBehind - (i / 2) * 10f - (i % 2) * 5f);
                    Vector3 side = Vector3.Cross(slot.up, slot.forward).normalized * (i % 2 == 0 ? -2.6f : 2.6f);
                    rival.transform.SetPositionAndRotation(slot.position + side + slot.up * 0.05f, slot.Rotation);
                    rival.gameObject.AddComponent<Mocer.AI.AIDriver>().track = runtime;
                    circuitRace.rivals.Add(rival);
                }
                new GameObject("RaceHUD").AddComponent<RaceHUD>().race = circuitRace;
            }
            else
            {
                // ---- タイム計測 ----
                var session = new GameObject("CourseEvents").AddComponent<CourseSession>();
                session.track = runtime;
                session.car = car;
            }
            var hud = new GameObject("TelemetryHUD").AddComponent<TelemetryHUD>();
            hud.vehicle = car;
            hud.showHelp = false; // コースではタイム表示を見やすくするため、操作説明は H で出す

            // ---- 走行ライン（路面の矢印。緑=そのまま / 赤=ブレーキ）----
            var drivingLine = new GameObject("DrivingLine").AddComponent<DrivingLine>();
            drivingLine.vehicle = car;
            drivingLine.track = runtime;
            drivingLine.material = SkidPadBuilder.GetOrCreateParticleMaterial("DrivingLine", Color.white, SkidPadBuilder.GetOrCreateChevronTexture());

            EditorSceneManager.SaveScene(scene, $"{SceneDir}/{sceneName}.unity");
            SkidPadBuilder.RegisterScenes();
            AssetDatabase.SaveAssets();
            Debug.Log($"[MOCER] {def.displayName} のシーンを作成しました: 全長{path.Length:0}m 最小半径{path.MinRadius():0.0}m 区画{chunks.Count} 木のメッシュ{meshes.Count}");
        }

        // ---- 部品 --------------------------------------------------------------

        static GameObject MeshObject(Transform parent, string name, Mesh mesh, Material material, bool collider, List<Mesh> store)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.isStatic = true;
            store.Add(mesh);
            return go;
        }

        /// <summary>いくつかのメッシュを1つにまとめる（描く回数を減らすため）。</summary>
        static Mesh Combine(List<Mesh> parts, string name)
        {
            var instances = new List<CombineInstance>();
            foreach (Mesh m in parts)
                if (m.vertexCount > 0) instances.Add(new CombineInstance { mesh = m, transform = Matrix4x4.identity });
            var mesh = new Mesh { name = name };
            mesh.CombineMeshes(instances.ToArray(), true, true);
            foreach (Mesh m in parts) Object.DestroyImmediate(m);
            return mesh;
        }

        /// <summary>道をふさぐ壁（両面）。</summary>
        static Mesh CrossWall(TrackPath path, float distance, float halfWidth, float height, string name)
        {
            TrackFrame f = path.Evaluate(distance);
            Vector3 left = f.position - f.right * halfWidth, right = f.position + f.right * halfWidth;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int side = 0; side < 2; side++)
            {
                int s = vertices.Count;
                vertices.Add(left + Vector3.down * 0.8f);
                vertices.Add(right + Vector3.down * 0.8f);
                vertices.Add(left + Vector3.up * height);
                vertices.Add(right + Vector3.up * height);
                if (side == 0) triangles.AddRange(new[] { s, s + 2, s + 1, s + 1, s + 2, s + 3 });
                else triangles.AddRange(new[] { s, s + 1, s + 2, s + 1, s + 3, s + 2 });
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        /// <summary>道を横切る市松模様の線（スタート・ゴール）。</summary>
        static void CreateLine(Transform parent, TrackPath path, float distance, float halfWidth, Material material, string name, List<Mesh> store)
        {
            TrackFrame f = path.Evaluate(distance);
            Vector3 up = f.up * 0.015f;
            var mesh = new Mesh { name = name };
            mesh.SetVertices(new List<Vector3>
            {
                f.position - f.right * halfWidth - f.forward * 0.75f + up,
                f.position + f.right * halfWidth - f.forward * 0.75f + up,
                f.position - f.right * halfWidth + f.forward * 0.75f + up,
                f.position + f.right * halfWidth + f.forward * 0.75f + up
            });
            mesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) });
            mesh.SetTriangles(new[] { 0, 2, 1, 1, 2, 3 }, 0);
            mesh.RecalculateNormals();
            MeshObject(parent, name.Contains("Finish") ? "FinishLine" : "StartLine", mesh, material, false, store);
        }

        static Terrain CreateTerrain(TrackDefinition def, TrackPath path, TrackSpatialIndex index, string sceneName,
                                     out float[,] heights, out Vector2 origin, out Vector2 size)
        {
            // コースの範囲 + 周り220m
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            foreach (TrackFrame f in path.frames)
            {
                min = Vector2.Min(min, new Vector2(f.position.x, f.position.z));
                max = Vector2.Max(max, new Vector2(f.position.x, f.position.z));
            }
            const float margin = 220f;
            origin = min - Vector2.one * margin;
            size = max - min + Vector2.one * margin * 2f;
            const int resolution = 513;
            heights = TrackTerrain.ComputeHeights(path, def, index, origin, size, resolution);

            float low = float.MaxValue, high = float.MinValue;
            foreach (float h in heights) { low = Mathf.Min(low, h); high = Mathf.Max(high, h); }
            float range = Mathf.Max(high - low, 1f);
            var normalized = new float[resolution, resolution];
            for (int z = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++)
                    normalized[z, x] = (heights[z, x] - low) / range;

            var data = new TerrainData { heightmapResolution = resolution };
            data.size = new Vector3(size.x, range, size.y);
            data.SetHeights(0, 0, normalized);

            // 地面の模様: 草と、急な斜面は岩
            TerrainLayer grass = Layer("Grass", GrassTexture(), 6f);
            TerrainLayer rock = Layer("Rock", RockTexture(), 10f);
            data.terrainLayers = new[] { grass, rock };
            const int alphaRes = 256;
            data.alphamapResolution = alphaRes;
            var alpha = new float[alphaRes, alphaRes, 2];
            for (int z = 0; z < alphaRes; z++)
            {
                for (int x = 0; x < alphaRes; x++)
                {
                    float steep = data.GetSteepness((float)x / (alphaRes - 1), (float)z / (alphaRes - 1));
                    float r = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(26f, 40f, steep));
                    alpha[z, x, 0] = 1f - r;
                    alpha[z, x, 1] = r;
                }
            }
            data.SetAlphamaps(0, 0, alpha);

            string dataPath = $"{TrackAssetDir}/{sceneName}Terrain.asset";
            AssetDatabase.DeleteAsset(dataPath);
            AssetDatabase.CreateAsset(data, dataPath);

            GameObject go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain";
            go.transform.position = new Vector3(origin.x, low, origin.y);
            var terrain = go.GetComponent<Terrain>();
            terrain.materialTemplate = TerrainMaterial();
            terrain.heightmapPixelError = 4f;
            terrain.drawInstanced = true;
            // 地形の上は草地（グリップが低い）。雨では水がたまりやすい
            var surface = go.AddComponent<TrackSurface>();
            surface.grip = 0.6f;
            surface.waterFactor = 1.5f;
            go.isStatic = true;
            return terrain;
        }

        /// <summary>
        /// 地形の外側に広がる、遠景用の大きな地面（当たり判定なし）。地形の端の向こうが空っぽに見えないようにする。
        /// </summary>
        static void CreateFarGround(Terrain terrain, Vector2 origin, Vector2 size, string sceneName, List<Mesh> store)
        {
            const float extent = 4000f;
            Vector2 center = origin + size * 0.5f;
            float y = terrain.transform.position.y - 0.5f; // 地形の一番低い所より少し下
            var mesh = new Mesh { name = $"{sceneName}_FarGround" };
            mesh.SetVertices(new List<Vector3>
            {
                new Vector3(center.x - extent, y, center.y - extent), new Vector3(center.x + extent, y, center.y - extent),
                new Vector3(center.x - extent, y, center.y + extent), new Vector3(center.x + extent, y, center.y + extent)
            });
            const float tiles = 400f; // 20mごとに模様を繰り返す
            mesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(tiles, 0), new Vector2(0, tiles), new Vector2(tiles, tiles) });
            mesh.SetTriangles(new[] { 0, 2, 1, 1, 2, 3 }, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            Material material = TexturedMaterial("FarGround", GrassTexture(), 0.05f);
            GameObject go = MeshObject(null, "FarGround", mesh, material, false, store);
            go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static void CreateTrees(TrackDefinition def, TrackSpatialIndex index, Terrain terrain, float[,] heights, Vector2 origin, Vector2 size,
                                string sceneName, Material trunk, Material leaves, List<Mesh> store)
        {
            int target = def.kind == TrackKind.Touge ? 1100 : 320;
            float maxDistance = def.kind == TrackKind.Touge ? 170f : 120f;
            var random = new System.Random(def.kind == TrackKind.Touge ? 7 : 11);
            const float tileSize = 150f;
            var tiles = new Dictionary<Vector2Int, (List<Vector3> positions, List<float> scales)>();
            int placed = 0;
            for (int attempt = 0; attempt < target * 30 && placed < target; attempt++)
            {
                float x = origin.x + (float)random.NextDouble() * size.x;
                float z = origin.y + (float)random.NextDouble() * size.y;
                float d = index.NearestDistance(x, z, maxDistance, out _);
                if (d < def.WallDistance + 7f || d > maxDistance) continue;
                float steep = terrain.terrainData.GetSteepness((x - origin.x) / size.x, (z - origin.y) / size.y);
                if (steep > 38f) continue;
                float y = TrackTerrain.Sample(heights, origin, size, x, z) - 0.2f;
                var key = new Vector2Int(Mathf.FloorToInt(x / tileSize), Mathf.FloorToInt(z / tileSize));
                if (!tiles.TryGetValue(key, out var tile)) tiles[key] = tile = (new List<Vector3>(), new List<float>());
                tile.positions.Add(new Vector3(x, y, z));
                tile.scales.Add(0.75f + (float)random.NextDouble() * 0.6f);
                placed++;
            }

            var parent = new GameObject("Trees").transform;
            int n = 0;
            foreach (var pair in tiles)
            {
                Mesh mesh = TrackMeshBuilder.Trees(pair.Value.positions, pair.Value.scales, $"{sceneName}_Trees_{n++:00}");
                var go = new GameObject("TreeGroup");
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = new[] { trunk, leaves };
                go.isStatic = true;
                store.Add(mesh);
            }
        }

        /// <summary>サーキットのメインストレート沿いのスタンドとピット（見た目だけ）。</summary>
        static void CreateCircuitBuildings(TrackDefinition def, TrackPath path)
        {
            Material stand = SkidPadBuilder.GetOrCreateMaterial("Grandstand", new Color(0.55f, 0.57f, 0.6f), 0.2f, "Universal Render Pipeline/Lit");
            Material roof = SkidPadBuilder.GetOrCreateMaterial("PitRoof", new Color(0.85f, 0.85f, 0.88f), 0.4f, "Universal Render Pipeline/Lit");
            TrackFrame f = path.Evaluate(def.startDistance + 60f);
            var parent = new GameObject("Buildings").transform;
            Quaternion rotation = Quaternion.LookRotation(f.forward, Vector3.up);
            // スタンド: 外側（右）に段々の観客席
            for (int step = 0; step < 4; step++)
            {
                Vector3 center = f.position + f.right * (def.WallDistance + 6f + step * 3f) + Vector3.up * (1f + step * 1.5f);
                Block(parent, "Grandstand", center, rotation, new Vector3(3f, 2f + step * 3f, 140f), stand);
            }
            // ピット: 内側（左）に長い建物
            Block(parent, "PitBuilding", f.position - f.right * (def.WallDistance + 9f) + Vector3.up * 3f, rotation, new Vector3(10f, 6f, 160f), roof);
        }

        static void Block(Transform parent, string name, Vector3 center, Quaternion rotation, Vector3 size, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(center, rotation);
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            go.isStatic = true;
        }

        static CarVisualMaterials CarMaterials() => CarMaterials(new Color(0.80f, 0.08f, 0.10f), "CarBody");

        static CarVisualMaterials CarMaterials(Color bodyColor, string bodyName)
        {
            const string lit = "Universal Render Pipeline/Lit";
            return new CarVisualMaterials
            {
                body = SkidPadBuilder.GetOrCreateMaterial(bodyName, bodyColor, 0.78f, lit),
                glass = SkidPadBuilder.GetOrCreateMaterial("CarGlass", new Color(0.05f, 0.07f, 0.09f), 0.92f, lit),
                tire = SkidPadBuilder.GetOrCreateMaterial("Tire", new Color(0.03f, 0.03f, 0.03f), 0.2f, lit),
                rim = SkidPadBuilder.GetOrCreateMaterial("Rim", new Color(0.75f, 0.75f, 0.78f), 0.8f, lit),
                headlight = SkidPadBuilder.GetOrCreateMaterial("Headlight", new Color(1f, 0.97f, 0.85f), 0.9f, lit),
                taillight = SkidPadBuilder.GetOrCreateMaterial("Taillight", new Color(0.9f, 0.05f, 0.05f), 0.6f, lit)
            };
        }

        // ---- 材料（テクスチャ・マテリアル） --------------------------------------------

        static Material TexturedMaterial(string name, Texture2D texture, float smoothness)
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

        static Material TerrainMaterial()
        {
            string path = $"{SkidPadBuilder.MaterialDir}/Terrain.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            Shader shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            material = new Material(shader) { name = "Terrain" };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static TerrainLayer Layer(string name, Texture2D texture, float tile)
        {
            string path = $"{TrackAssetDir}/{name}.terrainlayer";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer != null) return layer;
            layer = new TerrainLayer { diffuseTexture = texture, tileSize = new Vector2(tile, tile) };
            AssetDatabase.CreateAsset(layer, path);
            return layer;
        }

        /// <summary>テクスチャを作って PNG で保存する（すでにあればそれを使う）。</summary>
        static Texture2D GeneratedTexture(string name, int width, int height, System.Func<int, int, System.Random, Color> pixel, bool point = false)
        {
            string path = $"{SkidPadBuilder.GeneratedDir}/{name}.png";
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;
            var random = new System.Random(name.GetHashCode());
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    texture.SetPixel(x, y, pixel(x, y, random));
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.anisoLevel = 8;
            if (point) importer.filterMode = FilterMode.Point;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Texture2D RoadTexture() => GeneratedTexture("RoadAsphalt", 256, 256, (x, y, r) =>
        {
            float v = 0.2f + (float)r.NextDouble() * 0.06f + Mathf.PerlinNoise(x * 0.05f, y * 0.05f) * 0.04f;
            return new Color(v, v, v * 1.03f);
        });

        static Texture2D CurbTexture() => GeneratedTexture("CurbStripes", 16, 64, (x, y, r) =>
            y < 32 ? new Color(0.78f, 0.1f, 0.1f) : new Color(0.92f, 0.92f, 0.92f), true);

        static Texture2D CheckerTexture() => GeneratedTexture("Checker", 96, 32, (x, y, r) =>
            ((x / 16) + (y / 16)) % 2 == 0 ? new Color(0.95f, 0.95f, 0.95f) : new Color(0.05f, 0.05f, 0.05f), true);

        static Texture2D GrassTexture() => GeneratedTexture("Grass", 256, 256, (x, y, r) =>
        {
            float n = Mathf.PerlinNoise(x * 0.06f, y * 0.06f) * 0.5f + (float)r.NextDouble() * 0.5f;
            return Color.Lerp(new Color(0.16f, 0.27f, 0.1f), new Color(0.3f, 0.42f, 0.16f), n);
        });

        static Texture2D RockTexture() => GeneratedTexture("Rock", 256, 256, (x, y, r) =>
        {
            float n = Mathf.PerlinNoise(x * 0.04f, y * 0.04f) * 0.6f + (float)r.NextDouble() * 0.4f;
            return Color.Lerp(new Color(0.28f, 0.26f, 0.23f), new Color(0.5f, 0.47f, 0.42f), n);
        });
    }
}
