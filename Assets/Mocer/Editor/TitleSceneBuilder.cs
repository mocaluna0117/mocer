using Mocer.Hud;
using Mocer.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace Mocer.EditorTools
{
    /// <summary>
    /// タイトル画面のシーンを自動で組み立てる。ゲームを起動すると最初にこのシーンが開く。
    /// 夕方の照明の中で、いま乗っている車が回転台の上で回る。
    /// </summary>
    public static class TitleSceneBuilder
    {
        const string ScenePath = "Assets/Mocer/Scenes/Title.unity";

        [MenuItem("MOCER/セットアップ/タイトルのシーンを作成（作り直し）")]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
            EditorUtility.DisplayDialog("MOCER", "タイトルのシーン（Title）を作成しました。\n再生ボタン（▶）で開けます。", "OK");
        }

        public static void Build()
        {
            SkidPadBuilder.EnsureFolder("Assets/Mocer/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            const string lit = "Universal Render Pipeline/Lit";

            Material floor = SkidPadBuilder.GetOrCreateMaterial("TitleFloor", new Color(0.12f, 0.12f, 0.14f), 0.4f, lit);
            Material table = SkidPadBuilder.GetOrCreateMaterial("Turntable", new Color(0.32f, 0.33f, 0.36f), 0.75f, lit);
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Floor";
            ground.transform.position = new Vector3(0f, -0.06f, 0f);
            ground.transform.localScale = new Vector3(80f, 0.1f, 80f);
            ground.GetComponent<Renderer>().sharedMaterial = floor;
            ground.isStatic = true;
            GameObject turntable = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            turntable.name = "Turntable";
            Object.DestroyImmediate(turntable.GetComponent<Collider>());
            turntable.transform.position = new Vector3(0f, -0.02f, 0f);
            turntable.transform.localScale = new Vector3(6.5f, 0.02f, 6.5f);
            turntable.GetComponent<Renderer>().sharedMaterial = table;

            // 車（展示用）。色や車種は、再生したときにセーブの内容に合わせて作り直す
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
            pivot.rotation = Quaternion.Euler(0f, 215f, 0f); // 最初は車の左前が見える向き

            // カメラ: 少し高い位置から見下ろし、車が画面の右寄りに映るようにする
            Camera cam = Camera.main;
            cam.transform.position = new Vector3(-3.8f, 1.7f, -7.0f);
            cam.transform.LookAt(new Vector3(-1.6f, 0.55f, 0f));
            cam.fieldOfView = 42f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.09f, 0.12f);

            // 照明: 夕方のような低い光と、車を照らす補助の光
            Light sun = null;
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { sun = l; break; }
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(22f, -60f, 0f);
                sun.color = new Color(1f, 0.78f, 0.6f);
                sun.intensity = 1.3f;
                sun.shadows = LightShadows.Soft;
            }
            var rimLight = new GameObject("RimLight").AddComponent<Light>();
            rimLight.type = LightType.Point;
            rimLight.color = new Color(0.55f, 0.7f, 1f);
            rimLight.range = 20f;
            rimLight.intensity = 5f;
            rimLight.transform.position = new Vector3(2.5f, 3.5f, 3.5f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = cam.backgroundColor;
            RenderSettings.fogStartDistance = 12f;
            RenderSettings.fogEndDistance = 40f;

            var titleObject = new GameObject("Title");
            var title = titleObject.AddComponent<TitleMenu>();
            title.car = car;
            title.turntable = pivot;

            var events = new GameObject("EventSystem");
            events.AddComponent<EventSystem>();
            events.AddComponent<InputSystemUIInputModule>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            SkidPadBuilder.RegisterScenes();
            AssetDatabase.SaveAssets();
            Debug.Log("[MOCER] タイトルのシーンを作成しました: " + ScenePath);
        }
    }
}
