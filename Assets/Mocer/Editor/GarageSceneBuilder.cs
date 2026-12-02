using Mocer.Garage;
using Mocer.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace Mocer.EditorTools
{
    /// <summary>
    /// ガレージのシーンを自動で組み立てる。床・照明・回転台の上の車・カメラ・画面（GarageUI）を作る。
    /// </summary>
    public static class GarageSceneBuilder
    {
        const string ScenePath = "Assets/Mocer/Scenes/Garage.unity";

        [MenuItem("MOCER/セットアップ/ガレージのシーンを作成（作り直し）")]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
            EditorUtility.DisplayDialog("MOCER", "ガレージのシーン（Garage）を作成しました。\n再生ボタン（▶）で開けます。", "OK");
        }

        public static void Build()
        {
            SkidPadBuilder.EnsureFolder("Assets/Mocer/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            const string lit = "Universal Render Pipeline/Lit";

            // 床と回転台
            Material floor = SkidPadBuilder.GetOrCreateMaterial("GarageFloor", new Color(0.16f, 0.17f, 0.19f), 0.6f, lit);
            Material table = SkidPadBuilder.GetOrCreateMaterial("Turntable", new Color(0.32f, 0.33f, 0.36f), 0.75f, lit);
            Material wall = SkidPadBuilder.GetOrCreateMaterial("GarageWall", new Color(0.42f, 0.44f, 0.48f), 0.2f, lit);
            Block("Floor", new Vector3(0f, -0.06f, 0f), new Vector3(40f, 0.1f, 40f), floor);
            Block("BackWall", new Vector3(0f, 4f, 9f), new Vector3(40f, 8f, 0.3f), wall);
            Block("SideWall", new Vector3(9f, 4f, 0f), new Vector3(0.3f, 8f, 40f), wall);
            GameObject turntable = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            turntable.name = "Turntable";
            Object.DestroyImmediate(turntable.GetComponent<Collider>());
            turntable.transform.position = new Vector3(0f, -0.02f, 0f);
            turntable.transform.localScale = new Vector3(6f, 0.02f, 6f);
            turntable.GetComponent<Renderer>().sharedMaterial = table;

            // 車（展示用。物理では動かさない）
            CarSpec spec = AssetDatabase.LoadAssetAtPath<CarSpec>(SkidPadBuilder.SpecAssetPath);
            if (spec == null)
            {
                SkidPadBuilder.EnsureFolder(System.IO.Path.GetDirectoryName(SkidPadBuilder.SpecAssetPath));
                spec = CarSpecFactory.CreateFRTurboCoupe();
                AssetDatabase.CreateAsset(spec, SkidPadBuilder.SpecAssetPath);
            }
            VehicleController car = CarFactory.Create(spec, true, new CarVisualMaterials
            {
                body = SkidPadBuilder.GetOrCreateMaterial("CarBody", new Color(0.80f, 0.08f, 0.10f), 0.78f, lit),
                glass = SkidPadBuilder.GetOrCreateMaterial("CarGlass", new Color(0.05f, 0.07f, 0.09f), 0.92f, lit),
                tire = SkidPadBuilder.GetOrCreateMaterial("Tire", new Color(0.03f, 0.03f, 0.03f), 0.2f, lit),
                rim = SkidPadBuilder.GetOrCreateMaterial("Rim", new Color(0.75f, 0.75f, 0.78f), 0.8f, lit),
                headlight = SkidPadBuilder.GetOrCreateMaterial("Headlight", new Color(1f, 0.97f, 0.85f), 0.9f, lit),
                taillight = SkidPadBuilder.GetOrCreateMaterial("Taillight", new Color(0.9f, 0.05f, 0.05f), 0.6f, lit)
            });
            car.GetComponent<Rigidbody>().isKinematic = true;
            car.externalStepping = true;
            var pivot = new GameObject("CarPivot").transform;
            car.transform.SetParent(pivot, false);
            pivot.rotation = Quaternion.Euler(0f, -30f, 0f);

            // カメラ: 車が画面の右側に見えるように、車の左手前から少し左を向く
            Camera cam = Camera.main;
            cam.transform.position = new Vector3(-5.2f, 1.9f, -6.6f);
            cam.transform.LookAt(new Vector3(-2.2f, 0.5f, 0f));
            cam.fieldOfView = 45f;

            Light sun = null;
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { sun = l; break; }
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(50f, -40f, 0f);
                sun.intensity = 1.1f;
                sun.shadows = LightShadows.Soft;
            }
            var fill = new GameObject("FillLight").AddComponent<Light>();
            fill.type = LightType.Point;
            fill.range = 25f;
            fill.intensity = 6f;
            fill.transform.position = new Vector3(-3f, 4f, -3f);

            // ガレージの仕組みと画面
            var garageObject = new GameObject("Garage");
            var garage = garageObject.AddComponent<GarageController>();
            garage.car = car;
            garage.turntable = pivot;
            garage.baseSpec = spec;
            var ui = garageObject.AddComponent<GarageUI>();
            ui.garage = garage;
            // 画面の形に合わせて、車がメニューに隠れない位置に映るようにする
            var framing = cam.gameObject.AddComponent<GarageCamera>();
            framing.target = pivot;

            // マウス・キーボード・ゲームパッドで画面を操作するための仕組み
            var events = new GameObject("EventSystem");
            events.AddComponent<EventSystem>();
            events.AddComponent<InputSystemUIInputModule>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            SkidPadBuilder.RegisterScenes();
            AssetDatabase.SaveAssets();
            Debug.Log("[MOCER] ガレージのシーンを作成しました: " + ScenePath);
        }

        static void Block(string name, Vector3 center, Vector3 size, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = center;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            go.isStatic = true;
        }
    }
}
