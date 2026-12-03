using System.Collections;
using NUnit.Framework;
using Mocer.Environment;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mocer.Tests
{
    /// <summary>峠の名所（トンネル・橋・展望台）を確かめる。見た目は画像（Logs/landmark_*.png）に撮って確認する。</summary>
    public class TougeLandmarkTests
    {
        [SetUp]
        public void SetUp() => TestProfileIsolation.ClearSave();

        [TearDown]
        public void TearDown() => TestProfileIsolation.ClearSave();

        static IEnumerator Load(string scene)
        {
            yield return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            yield return null;
        }

        static IEnumerator Unload()
        {
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
            yield return null;
        }

        /// <summary>車をコースの distance [m] の所へ置く（止まった状態で）。</summary>
        static void PlaceCar(VehicleController car, TrackPath path, float distance)
        {
            TrackFrame f = path.Evaluate(distance);
            car.Body.linearVelocity = Vector3.zero;
            car.Body.angularVelocity = Vector3.zero;
            car.Body.position = f.position + f.up * 0.4f;
            car.Body.rotation = f.Rotation;
            car.transform.SetPositionAndRotation(f.position + f.up * 0.4f, f.Rotation);
            Physics.SyncTransforms();
        }

        [UnityTest]
        public IEnumerator トンネルの中は雨が降らず_路面もぬれず_周りの光が橙色になる()
        {
            yield return Load("Touge");
            var runtime = Object.FindAnyObjectByType<TrackRuntime>();
            var car = Object.FindAnyObjectByType<VehicleController>();
            var weather = Object.FindAnyObjectByType<WeatherSystem>();
            weather.SetWeather(WeatherPresets.HeavyRain, true);
            TrackFeature tunnel = runtime.definition.features.Find(f => f.kind == TrackFeatureKind.Tunnel);

            // トンネルの真ん中へ（カメラは車を追いかけてくる）
            PlaceCar(car, runtime.Path, (tunnel.from + tunnel.to) * 0.5f);
            for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
            yield return null;
            bool shelteredInside = weather.Sheltered;
            float waterInside = car.RearSurfaceWater;
            float blendInside = weather.TunnelBlend;
            Color ambientInside = RenderSettings.ambientEquatorColor;

            // トンネルの手前（外）へ
            PlaceCar(car, runtime.Path, tunnel.from - 40f);
            for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
            yield return null;
            bool shelteredOutside = weather.Sheltered;
            float waterOutside = car.RearSurfaceWater;
            float blendOutside = weather.TunnelBlend;
            Color ambientOutside = RenderSettings.ambientEquatorColor;
            Debug.Log($"[SCENARIO] トンネルと雨: 中 雨なし={shelteredInside} 路面の水{waterInside:0.0} 橙色の光{blendInside:0.00} 周りの光{ambientInside} / 外 雨なし={shelteredOutside} 路面の水{waterOutside:0.0} 橙色の光{blendOutside:0.00} 周りの光{ambientOutside}");
            yield return Unload();

            Assert.IsTrue(shelteredInside, "トンネルの中では雨を降らせない");
            Assert.AreEqual(0f, waterInside, 1e-4f, "トンネルの中の路面はぬれない");
            Assert.IsFalse(shelteredOutside, "トンネルの外では雨が降る");
            Assert.Greater(waterOutside, 0.5f, "トンネルの外の路面はぬれる");
            // トンネルの中の周りからの光は、橙色の照明の照り返し（空の青い光は届かない）
            Assert.AreEqual(1f, blendInside, 1e-3f, "トンネルの真ん中では、周りからの光がすべて照明の光");
            Assert.Greater(ambientInside.r, ambientInside.b * 3f, "トンネルの中の周りからの光は橙色");
            Assert.AreEqual(0f, blendOutside, 1e-3f, "トンネルの外では、ふつうの空の光");
        }

        [UnityTest]
        public IEnumerator 峠の名所の見た目を撮る()
        {
            yield return Load("Touge");
            var runtime = Object.FindAnyObjectByType<TrackRuntime>();
            TrackPath path = runtime.Path;
            TrackDefinition def = runtime.definition;
            Camera cam = Camera.main;
            cam.GetComponent<Mocer.Cameras.ChaseCamera>().enabled = false; // 車を追いかけるのを止める
            yield return null; // 看板の文字（WorldLabel）が作られるのを待つ

            TrackFeature tunnel = def.features.Find(f => f.kind == TrackFeatureKind.Tunnel);
            TrackFeature bridge = def.features.Find(f => f.kind == TrackFeatureKind.Bridge);
            TrackFeature view = def.features.Find(f => f.kind == TrackFeatureKind.Viewpoint);
            Assert.IsNotNull(GameObject.Find(tunnel.name), "トンネルがある");
            Assert.IsNotNull(GameObject.Find(bridge.name), "橋がある");
            Assert.IsNotNull(GameObject.Find(view.name), "展望台がある");
            Assert.IsNotNull(GameObject.Find("RetainingWalls"), "擁壁（少なくともトンネルの入口の前後）がある");

            // トンネルの照明は自分で光る（材料をファイルにすると光る設定が消える不具合があった。SkidPadBuilder.KeepEmission）
            Transform lamps = GameObject.Find(tunnel.name).transform.Find("Lamps");
            Assert.IsNotNull(lamps, "トンネルの照明がある");
            Material lampMaterial = lamps.GetComponent<Renderer>().sharedMaterial;
            Assert.IsTrue(lampMaterial.IsKeywordEnabled("_EMISSION"), "トンネルの照明は自分で光る（シーンを作り直していないと古いまま）");
            Assert.AreNotEqual(MaterialGlobalIlluminationFlags.None, lampMaterial.globalIlluminationFlags & MaterialGlobalIlluminationFlags.AnyEmissive, "トンネルの照明の光る設定が URP に消されない");

            // 看板の文字は、手前の壁や山に隠れるシェーダーで描く（フォントの材料のままだと透けて見える）
            WorldLabel[] labels = Object.FindObjectsByType<WorldLabel>(FindObjectsSortMode.None);
            Assert.Greater(labels.Length, 3, "トンネル・橋・展望台に看板の文字がある");
            foreach (WorldLabel label in labels)
            {
                var renderer = label.GetComponent<MeshRenderer>();
                Assert.IsNotNull(renderer, label.name + ": 文字が作られている");
                Assert.AreEqual("Mocer/WorldText", renderer.sharedMaterial.shader.name, label.name + ": 手前の物に隠れるシェーダー");
                Assert.IsNotNull(renderer.sharedMaterial.mainTexture, label.name + ": フォントの文字の画像が入っている");
            }

            // 運転席くらいの高さから、少し先を見る
            // （撮る前に、天気の見た目をいまのカメラの場所で更新する。トンネルの中の光は、カメラの場所で決まるため）
            var weather = Object.FindAnyObjectByType<WeatherSystem>();
            void Driver(string name, float at, float lookAt, float lookUp = 1.5f)
            {
                TrackFrame f = path.Evaluate(at), g = path.Evaluate(lookAt);
                cam.transform.position = f.position + Vector3.up * 1.3f;
                cam.transform.LookAt(g.position + Vector3.up * lookUp);
                if (weather != null) weather.UpdateVisuals(0f);
                SkidPadSceneTestsCapture.Save(cam, $"Logs/landmark_{name}.png", 1280, 720);
            }
            void From(string name, Vector3 position, Vector3 target)
            {
                cam.transform.position = position;
                cam.transform.LookAt(target);
                if (weather != null) weather.UpdateVisuals(0f);
                SkidPadSceneTestsCapture.Save(cam, $"Logs/landmark_{name}.png", 1280, 720);
            }

            float tunnelMid = (tunnel.from + tunnel.to) * 0.5f;
            Driver("tunnel_approach", tunnel.from - 60f, tunnel.from + 10f, 3f);
            Driver("tunnel_inside", tunnelMid - 20f, tunnelMid + 25f);
            Driver("tunnel_exit", tunnel.to - 50f, tunnel.to + 20f);
            // 夜のトンネル（照明は昼も夜も点いている）
            if (weather != null)
            {
                weather.SetWeather(WeatherPresets.Night, true);
                Driver("tunnel_inside_night", tunnelMid - 20f, tunnelMid + 25f);
                Driver("tunnel_approach_night", tunnel.from - 60f, tunnel.from + 10f, 3f);
                weather.SetWeather(WeatherPresets.Sunny, true);
            }
            TrackFrame tm = path.Evaluate(tunnelMid);
            From("tunnel_above", tm.position - tm.right * 160f + Vector3.up * 70f, tm.position + Vector3.up * 10f);
            From("tunnel_portal_side", path.Evaluate(tunnel.from - 30f).position + path.Evaluate(tunnel.from - 30f).right * 25f + Vector3.up * 6f,
                 path.Evaluate(tunnel.from).position + Vector3.up * 5f);

            Driver("bridge_approach", bridge.from - 50f, bridge.from + 40f);
            TrackFrame ba = path.Evaluate(bridge.from), bb = path.Evaluate(bridge.to);
            Vector3 mid = (ba.position + bb.position) * 0.5f;
            Vector3 along = (bb.position - ba.position); along.y = 0f; along.Normalize();
            Vector3 across = new Vector3(along.z, 0f, -along.x);
            From("bridge_valley", mid + across * 140f + Vector3.down * 10f, mid + Vector3.down * 6f);
            From("bridge_valley_other", mid - across * 140f + Vector3.down * 8f, mid + Vector3.down * 6f);

            float vpMid = (view.from + view.to) * 0.5f;
            Driver("viewpoint_approach", view.from - 45f, vpMid, 1f);
            TrackFrame vf = path.Evaluate(vpMid);
            Vector3 outward = new Vector3(vf.right.x, 0f, vf.right.z).normalized * view.side;
            Vector3 plaza = vf.position + outward * (def.WallDistance + 9f);
            From("viewpoint_view", plaza + Vector3.up * 1.6f - outward * 6f, plaza + outward * 120f + Vector3.down * 25f);
            From("viewpoint_plaza", plaza + outward * 14f + Vector3.up * 4f + new Vector3(vf.forward.x, 0f, vf.forward.z) * 12f, plaza);

            // 後半全体を高い所から
            Vector3 min = Vector3.one * float.MaxValue, max = Vector3.one * float.MinValue;
            foreach (TrackFrame f in path.frames)
            {
                if (f.distance < 1500f) continue;
                min = Vector3.Min(min, f.position);
                max = Vector3.Max(max, f.position);
            }
            Vector3 center = (min + max) * 0.5f;
            From("overview", center + new Vector3(-250f, 420f, -520f), center);

            yield return Unload();
        }
    }
}
