using System.IO;
using Mocer.Cameras;
using Mocer.Controls;
using Mocer.Environment;
using Mocer.Hud;
using Mocer.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Mocer.EditorTools
{
    /// <summary>
    /// テスト広場（スキッドパッド）のシーンを自動で組み立てるエディタ用スクリプト。
    /// メニューの「MOCER > セットアップ > テスト広場シーンを作成」から実行する。
    ///
    /// 手作業でオブジェクトを並べる代わりにコードで作るので、何度でも同じ状態に作り直せる。
    /// 車の性能データ（Kaze200T.asset）は、すでにあれば上書きしない（調整した値を守るため）。
    /// </summary>
    public static class SkidPadBuilder
    {
        const string Root = "Assets/Mocer";
        const string ScenePath = Root + "/Scenes/SkidPad.unity";
        const string SpecPath = Root + "/Data/Cars/Kaze200T.asset";
        internal const string GeneratedDir = Root + "/Generated";
        internal const string MaterialDir = Root + "/Materials";
        internal const string SpecAssetPath = SpecPath;

        [MenuItem("MOCER/セットアップ/テスト広場シーンを作成（作り直し）")]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
            EditorUtility.DisplayDialog("MOCER", "テスト広場シーンを作成しました。\n再生ボタン（▶）で走れます。", "OK");
        }

        [MenuItem("MOCER/セットアップ/車の性能データを初期値に戻す（Kaze 200T）")]
        public static void ResetSpecFromMenu()
        {
            if (!EditorUtility.DisplayDialog("MOCER", "Kaze200T.asset の数値をすべて初期値に戻します。よろしいですか？", "戻す", "キャンセル"))
                return;
            ResetSpec();
        }

        /// <summary>コマンドラインから性能データを初期値に戻す用（-executeMethod で呼ぶ）。</summary>
        public static void ResetSpecFromCommandLine()
        {
            ResetSpec();
        }

        static void ResetSpec()
        {
            CarSpec fresh = CarSpecFactory.CreateFRTurboCoupe();
            CarSpec existing = AssetDatabase.LoadAssetAtPath<CarSpec>(SpecPath);
            if (existing == null)
            {
                EnsureFolder(Path.GetDirectoryName(SpecPath));
                AssetDatabase.CreateAsset(fresh, SpecPath);
            }
            else
            {
                EditorUtility.CopySerialized(fresh, existing);
                existing.name = Path.GetFileNameWithoutExtension(SpecPath);
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(fresh);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[MOCER] 車の性能データを初期値に戻しました: " + SpecPath);
        }

        /// <summary>
        /// Kaze 200T の性能データ（Data/Cars/Kaze200T.asset）を読む。無ければ初期値で作る。
        /// 性能データはインスペクターでの調整を残すため、シーンを作り直しても初期値に戻さない。
        /// ただし、見た目の 3D モデルの名前（body.visualModel）は走りの調整ではないので、空なら初期値から入れる
        /// （3D モデルを入れる前に作ったデータでも、シーンを作り直せば 3D モデルになるように。2026-12-06）。
        /// </summary>
        internal static CarSpec LoadOrCreateSpec()
        {
            CarSpec spec = AssetDatabase.LoadAssetAtPath<CarSpec>(SpecPath);
            if (spec == null)
            {
                EnsureFolder(Path.GetDirectoryName(SpecPath));
                spec = CarSpecFactory.CreateFRTurboCoupe();
                AssetDatabase.CreateAsset(spec, SpecPath);
                return spec;
            }
            if (string.IsNullOrEmpty(spec.body.visualModel))
            {
                CarSpec fresh = CarSpecFactory.CreateFRTurboCoupe();
                spec.body.visualModel = fresh.body.visualModel;
                Object.DestroyImmediate(fresh);
                EditorUtility.SetDirty(spec);
                AssetDatabase.SaveAssetIfDirty(spec);
            }
            return spec;
        }

        /// <summary>コマンドラインから実行する用（-executeMethod で呼ぶ）。</summary>
        public static void BuildFromCommandLine()
        {
            Build();
        }

        static void Build()
        {
            EnsureFolder(Root + "/Scenes");
            EnsureFolder(Root + "/Data/Cars");
            EnsureFolder(GeneratedDir);
            EnsureFolder(MaterialDir);

            // 新しいシーン（カメラとライト付き）
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            // 車の性能データは、新しいシーンを開いたあとに読む（先に読むと、シーンを開いたときに Unity がデータをしまい、
            // Unity の判定では null になる。3D モデルが読めず、箱の車になっていた。2026-12-06）
            CarSpec spec = LoadOrCreateSpec();

            // ---- 地面 600m × 600m ----
            Texture2D grid = GetOrCreateGridTexture();
            Material asphalt = GetOrCreateMaterial("Asphalt", new Color(1f, 1f, 1f), 0.25f, "Universal Render Pipeline/Lit");
            asphalt.mainTexture = grid;
            asphalt.mainTextureScale = new Vector2(60f, 60f); // 10mごとに模様を繰り返す
            EditorUtility.SetDirty(asphalt);

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(600f, 1f, 600f);
            ground.GetComponent<Renderer>().sharedMaterial = asphalt;
            ground.AddComponent<TrackSurface>().grip = 1f;
            ground.isStatic = true;

            // ---- 路面のライン ----
            Material white = GetOrCreateMaterial("LineWhite", new Color(0.92f, 0.92f, 0.92f), 0f, "Universal Render Pipeline/Unlit");
            var markings = new GameObject("Markings").transform;
            var wetRenderers = new System.Collections.Generic.List<Renderer> { ground.GetComponent<Renderer>() };
            // 定常円（同じ半径で回り続ける練習用）: 半径20mと35m
            wetRenderers.Add(CreateRing(markings, "Circle_R20", new Vector3(90f, 0f, 0f), 20f, white));
            wetRenderers.Add(CreateRing(markings, "Circle_R35", new Vector3(90f, 0f, 0f), 35f, white));
            // 8の字: 2つの円を並べる
            wetRenderers.Add(CreateRing(markings, "Eight_A", new Vector3(-90f, 0f, -22f), 14f, white));
            wetRenderers.Add(CreateRing(markings, "Eight_B", new Vector3(-90f, 0f, 22f), 14f, white));

            // ---- コーン ----
            Material orange = GetOrCreateMaterial("ConeOrange", new Color(1f, 0.42f, 0.05f), 0.3f, "Universal Render Pipeline/Lit");
            var cones = new GameObject("Cones").transform;
            // スラローム（まっすぐ並んだコーンを左右によける）
            for (int i = 0; i < 8; i++)
                CreateCone(cones, new Vector3(0f, 0f, -40f + i * 20f), orange);
            // 8の字の中心
            CreateCone(cones, new Vector3(-90f, 0f, -22f), orange);
            CreateCone(cones, new Vector3(-90f, 0f, 22f), orange);
            // 定常円の中心
            CreateCone(cones, new Vector3(90f, 0f, 0f), orange);

            // ---- 車 ----
            var materials = new CarVisualMaterials
            {
                body = CarPaintMaterial("CarBody", new Color(0.80f, 0.08f, 0.10f)),
                glass = GetOrCreateMaterial("CarGlass", new Color(0.05f, 0.07f, 0.09f), 0.92f, "Universal Render Pipeline/Lit"),
                tire = GetOrCreateMaterial("Tire", new Color(0.03f, 0.03f, 0.03f), 0.2f, "Universal Render Pipeline/Lit"),
                rim = GetOrCreateMaterial("Rim", new Color(0.75f, 0.75f, 0.78f), 0.8f, "Universal Render Pipeline/Lit"),
                headlight = GetOrCreateMaterial("Headlight", new Color(1f, 0.97f, 0.85f), 0.9f, "Universal Render Pipeline/Lit"),
                taillight = GetOrCreateMaterial("Taillight", new Color(0.9f, 0.05f, 0.05f), 0.6f, "Universal Render Pipeline/Lit")
            };
            VehicleController car = CarFactory.Create(spec, true, materials);
            car.transform.SetPositionAndRotation(new Vector3(0f, 0f, -120f), Quaternion.identity);
            car.gameObject.AddComponent<PlayerDriverInput>();

            // ---- カメラ ----
            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.farClipPlane = 1500f;
                cam.transform.position = car.transform.position + new Vector3(0f, 2.1f, -6.2f);
                cam.transform.LookAt(car.transform.position + Vector3.up * 1.0f);
                var chase = cam.gameObject.AddComponent<ChaseCamera>();
                chase.target = car;
            }

            // ---- 街灯（夜の駐車場が真っ暗だったので足した。2026-12-08）----
            // 練習する場所（スタート・スラローム・定常円・8 の字）のまわりに立てる。腕は練習する場所の方へ伸ばす
            Material poleMetal = GetOrCreateMaterial("RailMetal", new Color(0.55f, 0.57f, 0.6f), 0.6f, "Universal Render Pipeline/Lit");
            Material lampMat = TrackLandmarkBuilder.EmissiveMaterial("TunnelLamp", new Color(1f, 0.55f, 0.12f), 1.25f);
            var lamps = new GameObject("StreetLights").transform;
            foreach ((Vector3 foot, Vector3 toward) in new[]
            {
                (new Vector3(-12f, 0f, -125f), Vector3.right), (new Vector3(12f, 0f, -125f), Vector3.left),   // スタート
                (new Vector3(-12f, 0f, -70f), Vector3.right), (new Vector3(12f, 0f, -20f), Vector3.left),     // スラローム
                (new Vector3(-12f, 0f, 30f), Vector3.right), (new Vector3(12f, 0f, 80f), Vector3.left),
                (new Vector3(90f, 0f, -42f), Vector3.forward), (new Vector3(90f, 0f, 42f), Vector3.back),     // 定常円
                (new Vector3(132f, 0f, 0f), Vector3.left), (new Vector3(48f, 0f, 0f), Vector3.right),
                (new Vector3(-90f, 0f, -42f), Vector3.forward), (new Vector3(-90f, 0f, 42f), Vector3.back),   // 8 の字
                (new Vector3(-112f, 0f, 0f), Vector3.right), (new Vector3(-68f, 0f, 0f), Vector3.left),
            })
                TrackLandmarkBuilder.LampPost(lamps, foot, toward, poleMetal, lampMat);

            // ---- 駐車場らしく（2026-12-09、ユーザー: 「エリアはじで落下するから、ちゃんと駐車場っぽくして欲しい」）----
            // まわりをコンクリートの壁（高さ 1m・当たり判定あり）で囲み、端に駐車のますの白線を引き、まわりにも街灯を立てる
            const float edge = 296f; // 壁の内側の面（地面は ±300m）
            Material concrete = GetOrCreateMaterial("BarrierConcrete", new Color(0.62f, 0.62f, 0.6f), 0.15f, "Universal Render Pipeline/Lit");
            var walls = new GameObject("PerimeterWalls").transform;
            foreach ((Vector3 center, Vector3 size) in new[]
            {
                (new Vector3(0f, 0.5f, edge + 0.4f), new Vector3(2f * edge + 1.6f, 1f, 0.8f)),
                (new Vector3(0f, 0.5f, -edge - 0.4f), new Vector3(2f * edge + 1.6f, 1f, 0.8f)),
                (new Vector3(edge + 0.4f, 0.5f, 0f), new Vector3(0.8f, 1f, 2f * edge + 1.6f)),
                (new Vector3(-edge - 0.4f, 0.5f, 0f), new Vector3(0.8f, 1f, 2f * edge + 1.6f)),
            })
            {
                GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube); // 当たり判定（BoxCollider）付き
                wall.name = "Wall";
                wall.transform.SetParent(walls, false);
                wall.transform.position = center;
                wall.transform.localScale = size;
                wall.GetComponent<Renderer>().sharedMaterial = concrete;
                wall.isStatic = true;
            }
            // 駐車のます（北と南の壁ぞいに 1 列ずつ。幅 2.5m・奥行き 5m）
            var stalls = new GameObject("ParkingStalls").transform;
            foreach (float side in new[] { 1f, -1f })
            {
                float z = side * (edge - 2.5f);
                for (float x = -250f; x <= 250f + 0.01f; x += 2.5f)
                {
                    GameObject l = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.DestroyImmediate(l.GetComponent<Collider>()); // 白線は飾り（当たらない）
                    l.name = "StallLine";
                    l.transform.SetParent(stalls, false);
                    l.transform.position = new Vector3(x, 0.006f, z);
                    l.transform.localScale = new Vector3(0.12f, 0.01f, 5f);
                    l.GetComponent<Renderer>().sharedMaterial = white;
                    l.isStatic = true;
                }
                GameObject front = GameObject.CreatePrimitive(PrimitiveType.Cube); // ますの手前の横線
                Object.DestroyImmediate(front.GetComponent<Collider>());
                front.name = "StallFrontLine";
                front.transform.SetParent(stalls, false);
                front.transform.position = new Vector3(0f, 0.006f, side * (edge - 5f));
                front.transform.localScale = new Vector3(500f, 0.01f, 0.12f);
                front.GetComponent<Renderer>().sharedMaterial = white;
                front.isStatic = true;
            }
            // まわりの街灯（壁の内側に 75m ごと。腕は内側へ）
            for (float a = -225f; a <= 225f + 0.01f; a += 75f)
            {
                TrackLandmarkBuilder.LampPost(lamps, new Vector3(a, 0f, edge - 1.5f), Vector3.back, poleMetal, lampMat);
                TrackLandmarkBuilder.LampPost(lamps, new Vector3(a, 0f, -edge + 1.5f), Vector3.forward, poleMetal, lampMat);
                TrackLandmarkBuilder.LampPost(lamps, new Vector3(edge - 1.5f, 0f, a), Vector3.left, poleMetal, lampMat);
                TrackLandmarkBuilder.LampPost(lamps, new Vector3(-edge + 1.5f, 0f, a), Vector3.right, poleMetal, lampMat);
            }

            // ---- ライト ----
            // 太陽は「平行光源（Directional）」のライト。車のヘッドライトと取り違えないよう、種類で探す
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
            Texture2D softDot = GetOrCreateSoftDotTexture();
            weather.rainMaterial = GetOrCreateParticleMaterial("RainDrop", new Color(0.78f, 0.82f, 0.9f, 0.5f), softDot);
            weather.sprayMaterial = GetOrCreateParticleMaterial("Spray", new Color(0.9f, 0.92f, 0.95f, 0.35f), softDot);
            AddCarEffects(softDot);

            // ---- テレメトリ表示 ----
            var hud = new GameObject("TelemetryHUD").AddComponent<TelemetryHUD>();
            hud.vehicle = car;

            EditorSceneManager.SaveScene(scene, ScenePath);
            RegisterScenes();
            AssetDatabase.SaveAssets();
            Debug.Log("[MOCER] テスト広場シーンを作成しました: " + ScenePath);
        }

        // ---- 部品づくり ------------------------------------------------------

        /// <summary>
        /// 作ってあるシーンを、ビルド（とシーン名での読み込み）の対象に登録する。
        /// </summary>
        internal static void RegisterScenes()
        {
            BuildScript.ApplyProductName(); // シーンを作るときに、製品名もゲームの名前にそろえる
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>();
            foreach (string name in new[] { "Title", "Garage", "SkidPad", "Circuit", "Touge", "TougeBattle", "CircuitRace", "DragRace" }) // 先頭のシーンが、ゲームを起動したときに最初に開く
            {
                string path = $"{Root}/Scenes/{name}.unity";
                if (File.Exists(path)) scenes.Add(new EditorBuildSettingsScene(path, true));
            }
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        /// <summary>地面に描く輪（幅20cmの白線）を作る。</summary>
        static Renderer CreateRing(Transform parent, string name, Vector3 center, float radius, Material material)
        {
            string meshPath = $"{GeneratedDir}/Ring_{radius:0}.asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null)
            {
                mesh = BuildRingMesh(radius, 0.2f, 128);
                AssetDatabase.CreateAsset(mesh, meshPath);
            }

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center + Vector3.up * 0.02f; // 地面と重なってチラつかないよう少し浮かせる
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return renderer;
        }

        /// <summary>雨粒・水しぶき用の、ぼんやりした丸のテクスチャ。</summary>
        internal static Texture2D GetOrCreateSoftDotTexture()
        {
            string path = GeneratedDir + "/SoftDot.png";
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;

            Texture2D texture = EffectMaterials.CreateSoftDotTexture();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>走行ラインの矢印のテクスチャ（縦にくり返して貼る）。</summary>
        internal static Texture2D GetOrCreateChevronTexture()
        {
            EnsureFolder(GeneratedDir);
            string path = GeneratedDir + "/Chevron.png";
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;

            Texture2D texture = EffectMaterials.CreateChevronTexture();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.alphaIsTransparency = true;
            importer.wrapModeU = TextureWrapMode.Clamp;
            importer.wrapModeV = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true; // 遠くの矢印がちらつかないように
            importer.anisoLevel = 4;       // 路面に寝た向きでもくっきり見えるように
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>タイヤの煙とスキッド痕を出す仕組みをシーンに置く（マテリアルはアセットとして保存する）。</summary>
        internal static void AddCarEffects(Texture2D softDot)
        {
            var effects = new GameObject("CarEffects").AddComponent<Mocer.Effects.CarEffects>();
            effects.smokeMaterial = GetOrCreateParticleMaterial("TireSmoke", new Color(0.9f, 0.9f, 0.92f, 0.5f), softDot);
            effects.skidMaterial = GetOrCreateParticleMaterial("SkidMark", Color.white, null);
        }

        internal static Material GetOrCreateParticleMaterial(string name, Color color, Texture2D texture)
        {
            string path = $"{MaterialDir}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = EffectMaterials.CreateParticleMaterial(name, color, texture);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static Mesh BuildRingMesh(float radius, float width, int segments)
        {
            var vertices = new Vector3[segments * 2];
            var normals = new Vector3[segments * 2];
            var triangles = new int[segments * 12];
            float inner = radius - width * 0.5f, outer = radius + width * 0.5f;

            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                vertices[i * 2] = dir * inner;
                vertices[i * 2 + 1] = dir * outer;
                normals[i * 2] = normals[i * 2 + 1] = Vector3.up;

                int j = (i + 1) % segments;
                int t = i * 12;
                int i0 = i * 2, o0 = i * 2 + 1, i1 = j * 2, o1 = j * 2 + 1;
                // 上から見える面
                triangles[t] = i0; triangles[t + 1] = o1; triangles[t + 2] = o0;
                triangles[t + 3] = i0; triangles[t + 4] = i1; triangles[t + 5] = o1;
                // 裏面（向きの取り違えで消えないよう両面にしておく）
                triangles[t + 6] = i0; triangles[t + 7] = o0; triangles[t + 8] = o1;
                triangles[t + 9] = i0; triangles[t + 10] = o1; triangles[t + 11] = i1;
            }

            var mesh = new Mesh { name = $"Ring_{radius:0}" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>ぶつけると倒れるコーン。</summary>
        static void CreateCone(Transform parent, Vector3 position, Material material)
        {
            GameObject cone = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cone.name = "Cone";
            cone.transform.SetParent(parent, false);
            cone.transform.position = position + Vector3.up * 0.35f;
            cone.transform.localScale = new Vector3(0.32f, 0.35f, 0.32f);
            cone.GetComponent<Renderer>().sharedMaterial = material;
            cone.layer = 2; // Ignore Raycast: サスペンションのレイがコーンに乗り上げないようにする
            var body = cone.AddComponent<Rigidbody>();
            body.mass = 3f;
        }

        /// <summary>スピード感が分かるよう、10m間隔のマス目が入ったアスファルト模様を作る。</summary>
        static Texture2D GetOrCreateGridTexture()
        {
            string path = GeneratedDir + "/AsphaltGrid.png";
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;

            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false);
            var random = new System.Random(12345); // 毎回同じ模様になるよう種を固定
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float v = 0.20f + (float)random.NextDouble() * 0.05f;          // ざらざらした濃いグレー
                    bool major = x < 3 || y < 3;                                   // 10mごとの線
                    bool minor = x % 64 < 1 || y % 64 < 1;                         // 2.5mごとの細い線
                    if (major) v = 0.42f;
                    else if (minor) v += 0.05f;
                    texture.SetPixel(x, y, new Color(v, v, v * 1.02f));
                }
            }
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.anisoLevel = 8;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// 車の塗装の材料（無ければ作る）。つやと金属感は CarFactory.ApplyPaintFinish にそろえる
        /// （前に作った材料も、シーンを作り直すと直る。2026-12-07）。
        /// </summary>
        internal static Material CarPaintMaterial(string name, Color color)
        {
            Material material = GetOrCreateMaterial(name, color, CarFactory.PaintSmoothness, "Universal Render Pipeline/Lit");
            CarFactory.ApplyPaintFinish(material);
            EditorUtility.SetDirty(material);
            return material;
        }

        internal static Material GetOrCreateMaterial(string name, Color color, float smoothness, string shaderName)
        {
            string path = $"{MaterialDir}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;

            Shader shader = Shader.Find(shaderName);
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            material = new Material(shader) { color = color };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>
        /// 材料の「自分で光る」設定（URP のキーワード _EMISSION）を入れ、消えないようにする。
        /// URP は、材料をファイルにしたときやエディタで読み込んだときに、_EMISSION を
        /// 「GI（間接光）での光り方」（globalIlluminationFlags）が Realtime か Baked かで決め直す（BaseShaderGUI.SetMaterialKeywords）。
        /// 以前はここを None（間接光に使わない）にしていたため、_EMISSION が消えて、トンネルの照明などが光っていなかった（2026-12-03 に気づいた）。
        /// Baked にしておけば消えない（光の焼き込みはしていないので、ほかに影響はない）。すでにある材料で消えていた分も、ここで直して保存する。
        /// </summary>
        internal static void KeepEmission(Material material)
        {
            if (material == null) return;
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            material.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material); // 呼ぶ前に変えた色なども、ここでいっしょに保存される
        }

        /// <summary>"Assets/A/B/C" のようなフォルダを、無ければ親から順に作る。</summary>
        internal static void EnsureFolder(string path)
        {
            path = path.Replace('\\', '/');
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
