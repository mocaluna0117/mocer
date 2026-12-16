using System.Collections;
using NUnit.Framework;
using Mocer.Race;
using Mocer.Tracks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mocer.Tests
{
    /// <summary>
    /// ゼロヨンのコース「埠頭ゼロヨン」の景色（夜の古い埠頭、2026-12-16）を確かめる。
    /// 見た目は画像（Logs/pier_*.png）に撮って確認する。ストーリーの賭けのゼロヨンはいつも夜なので、夜の画像を中心に撮る。
    /// </summary>
    public class DragSceneryTests
    {
        [SetUp]
        public void SetUp() => TestProfileIsolation.ClearSave();

        [TearDown]
        public void TearDown() => TestProfileIsolation.ClearSave();

        /// <summary>
        /// 景色が車の走る所に入り込んでいないか: 景色に当たり判定がなく、道のすぐ近く（Trackside）の物は、
        /// 壁（コンクリートのブロック）の内側の、路面から 5m より低い所に入っていない（街灯の腕と灯りは 8m より上）。
        /// 街灯は橙（ナトリウム灯）で、スタートとゴールの両側にある。
        /// </summary>
        [UnityTest]
        public IEnumerator 埠頭の景色は_車の走る所に入り込まず_当たり判定もない()
        {
            yield return SceneManager.LoadSceneAsync("DragRace", LoadSceneMode.Single);
            yield return null;
            var runtime = Object.FindAnyObjectByType<TrackRuntime>();
            TrackPath path = runtime.Path;
            TrackDefinition def = runtime.definition;

            GameObject root = GameObject.Find("PierScenery");
            Assert.IsNotNull(root, "埠頭の景色がある（シーンを作り直していないと無い）");
            Assert.IsNotNull(GameObject.Find("Sea"), "海がある");
            Assert.IsEmpty(root.GetComponentsInChildren<Collider>(true), "景色には当たり判定がない");
            Assert.AreEqual(WallStyle.ConcreteBlock, def.wallStyle, "壁は古いコンクリートのブロック");

            foreach (string name in new[] { "Quay/QuayWall", "Quay/QuayEdge", "Quay/Cranes", "Quay/Ship", "Warehouses/WallsCream", "Warehouses/Shutters",
                                            "Trackside/StreetLights", "Trackside/YardLeft", "Trackside/YardRight", "Trackside/ContainersBehind", "Trackside/ContainersAhead", "Far/Highway", "Far/BackTown", "Far/BayCity", "Far/BayCityLights" })
                Assert.IsNotNull(root.transform.Find(name), name + " がある");

            // 光る物（クレーンの赤い灯り・倉庫の窓・対岸の街の窓と灯り・街灯の灯り）は、URP に光る設定を消されていない
            foreach (string name in new[] { "Quay/CraneLights", "Warehouses/Windows", "Far/BayCity", "Far/BayCityLights" })
            {
                Material material = root.transform.Find(name).GetComponent<Renderer>().sharedMaterial;
                Assert.IsTrue(material.IsKeywordEnabled("_EMISSION"), name + " は自分で光る");
                Assert.AreNotEqual(MaterialGlobalIlluminationFlags.None, material.globalIlluminationFlags & MaterialGlobalIlluminationFlags.AnyEmissive, name + " の光る設定が URP に消されない");
            }

            // 街灯: 橙の光で、スタート・ゴールの左右にある
            Light[] lamps = root.transform.Find("Trackside/StreetLights").GetComponentsInChildren<Light>();
            Assert.GreaterOrEqual(lamps.Length, 20, "道に沿って街灯が並ぶ");
            foreach (Light l in lamps)
            {
                Assert.Greater(l.color.r, l.color.b * 2f, "街灯はナトリウム灯の橙（古い埠頭なので）");
                Assert.AreEqual(LightShadows.None, l.shadows, "街灯の光は影を作らない（重いので）");
            }
            foreach (float at in new[] { def.startDistance, def.finishDistance })
                foreach (float side in new[] { -1f, 1f })
                {
                    TrackFrame f = path.Evaluate(at);
                    bool found = false;
                    foreach (Light l in lamps)
                    {
                        Vector3 d = l.transform.position - f.position;
                        if (Mathf.Abs(Vector3.Dot(d, f.forward)) < 3f && Vector3.Dot(d, f.right) * side > 0f) found = true;
                    }
                    Assert.IsTrue(found, $"{at:0}m の {(side < 0 ? "左" : "右")}に街灯がある（スタートの振り下ろす人と、ゴールを照らす）");
                }

            // 道のすぐ近くの物の外側の箱が、壁の内側の低い所にかかっていないか
            float wall = def.WallDistance - 0.3f;
            Transform near = root.transform.Find("Trackside");
            foreach (Renderer r in near.GetComponentsInChildren<Renderer>(true))
            {
                Bounds b = r.bounds;
                foreach (TrackFrame f in path.frames)
                {
                    if (b.min.y > f.position.y + 5f) continue; // 路面から 5m より上（街灯の腕と灯り）
                    Vector3 p = f.position;
                    float dx = Mathf.Max(b.min.x - p.x, 0f, p.x - b.max.x), dz = Mathf.Max(b.min.z - p.z, 0f, p.z - b.max.z);
                    Assert.Greater(Mathf.Sqrt(dx * dx + dz * dz), wall, $"{r.name} が {f.distance:0}m の地点で壁の内側に入っている");
                }
            }
        }

        [UnityTest]
        public IEnumerator 埠頭の景色を撮る()
        {
            // 合図は振り下ろす人（ストーリーの賭けのゼロヨンと同じ）。夜に人と光る棒がはっきり見えるかを撮る
            Mocer.Save.GameProfile.Current.dragSignal = 1;
            Mocer.Save.GameProfile.Save();
            yield return SceneManager.LoadSceneAsync("DragRace", LoadSceneMode.Single);
            yield return null;
            yield return null; // 倉庫の番号（WorldLabel）が作られるのを待つ
            var runtime = Object.FindAnyObjectByType<TrackRuntime>();
            TrackPath path = runtime.Path;
            TrackDefinition def = runtime.definition;
            var race = Object.FindAnyObjectByType<DragRace>();
            Camera cam = Camera.main;
            cam.GetComponent<Mocer.Cameras.ChaseCamera>().enabled = false; // 車を追いかけるのを止める
            float lane = TrackLibrary.DragLaneOffset;

            TrackFrame At(float d) => path.Evaluate(Mathf.Clamp(d, 0f, path.Length));
            // ゲームの画面と同じ: 車の 6.2m 後ろ・2.1m 上から、車の 1m 上を見る（lateral は車線。左 -3 / 右 +3）
            void Chase(string name, float at, float lateral)
            {
                TrackFrame f = At(at);
                Vector3 p = f.position + f.right * lateral;
                cam.transform.position = p - f.forward * 6.2f + Vector3.up * 2.1f;
                cam.transform.LookAt(p + Vector3.up * 1f);
                SkidPadSceneTestsCapture.Save(cam, $"Logs/pier_{name}.png", 1280, 720);
            }
            void From(string name, Vector3 position, Vector3 target)
            {
                cam.transform.position = position;
                cam.transform.LookAt(target);
                SkidPadSceneTestsCapture.Save(cam, $"Logs/pier_{name}.png", 1280, 720);
            }

            var weather = Object.FindAnyObjectByType<Mocer.Environment.WeatherSystem>();
            Assert.IsNotNull(weather, "天候のしくみがある");
            weather.SetWeather(Mocer.Environment.WeatherPresets.Night, true);
            yield return null;
            yield return null; // 街灯（NightLights）が天候を見て点くのは、天候が変わった次の更新
            var nightLights = GameObject.Find("PierScenery").GetComponent<Mocer.Environment.NightLights>();
            Assert.IsNotNull(nightLights, "街灯は夜だけ点くしくみが付いている");
            Assert.IsTrue(nightLights.lights[0].enabled, "夜は街灯が点いている");

            float s = def.startDistance, finish = def.finishDistance;
            // 並ぶ所（振り下ろす人と信号の柱が、いちばんはっきり見えるか）
            Chase("night_staging_left", s, -lane);
            Chase("night_staging_right", s, lane);
            Chase("night_run_100", s + 100f, -lane);
            Chase("night_run_250", s + 250f, -lane);
            Chase("night_finish", finish - 20f, -lane);
            Chase("night_braking", finish + 250f, -lane);
            // 横を見る（倉庫・岸壁と船・クレーン）
            TrackFrame mid = At(s + 120f);
            From("night_look_warehouses", mid.position + Vector3.up * 1.5f, mid.position - mid.right * 30f + mid.forward * 25f + Vector3.up * 6f);
            TrackFrame ship = At(560f);
            From("night_look_quay", ship.position + Vector3.up * 1.5f - ship.forward * 40f, ship.position + ship.right * 45f + ship.forward * 10f + Vector3.up * 8f);
            From("night_look_bay", mid.position + Vector3.up * 1.5f, mid.position + mid.right * 300f + mid.forward * 200f + Vector3.up * 30f);
            // スタートの後ろから、並んだ 2 台と見物の車
            TrackFrame back = At(s - 25f);
            From("night_start_wide", back.position + Vector3.up * 4f, At(s + 10f).position + Vector3.up * 1.5f);
            // 上から全体
            From("night_overview", At(-120f).position + new Vector3(-160f, 140f, 0f), At(400f).position);

            // 昼（フリー走行は、天候を変えなければ昼に始まる）
            weather.SetWeather(Mocer.Environment.WeatherPresets.Sunny, true);
            yield return null;
            yield return null;
            Assert.IsFalse(nightLights.lights[0].enabled, "昼は街灯の光を消す（路面が橙に染まらないように）");
            Chase("day_staging_left", s, -lane);
            From("day_overview", At(-120f).position + new Vector3(-160f, 140f, 0f), At(400f).position);
            Assert.IsNotNull(race, "ゼロヨンの進行がある");
        }
    }
}
