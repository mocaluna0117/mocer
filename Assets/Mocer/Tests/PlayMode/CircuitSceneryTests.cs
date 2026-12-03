using System.Collections;
using NUnit.Framework;
using Mocer.Tracks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mocer.Tests
{
    /// <summary>サーキット「湾岸」の景色を確かめる。見た目は画像（Logs/circuit_*.png）に撮って確認する。</summary>
    public class CircuitSceneryTests
    {
        [SetUp]
        public void SetUp() => TestProfileIsolation.ClearSave();

        [TearDown]
        public void TearDown() => TestProfileIsolation.ClearSave();

        /// <summary>
        /// 景色が車の走る所に入り込んでいないか: 景色に当たり判定がなく、コースのすぐ近く（Trackside）の物は、
        /// 壁（タイヤバリア）の内側の、路面から 5m より低い所に入っていない（スタートの門の梁だけが、5m より上でコースをまたぐ）。
        /// </summary>
        [UnityTest]
        public IEnumerator サーキットの景色は_車の走る所に入り込まず_当たり判定もない()
        {
            yield return SceneManager.LoadSceneAsync("Circuit", LoadSceneMode.Single);
            yield return null;
            var runtime = Object.FindAnyObjectByType<TrackRuntime>();
            TrackPath path = runtime.Path;
            TrackDefinition def = runtime.definition;

            GameObject root = GameObject.Find("CircuitScenery");
            Assert.IsNotNull(root, "サーキットの景色がある（シーンを作り直していないと無い）");
            Assert.IsNotNull(GameObject.Find("Sea"), "海がある");
            Assert.IsEmpty(root.GetComponentsInChildren<Collider>(true), "景色には当たり判定がない");

            Transform trackside = root.transform.Find("Trackside");
            Assert.IsNotNull(trackside, "コースの近くの設備がある");
            foreach (string name in new[] { "Grandstand", "PitBuilding", "StartGantry", "BrakeBoards", "AdBoards" })
                Assert.IsNotNull(trackside.Find(name), name + " がある");
            foreach (string name in new[] { "Quay", "FerrisWheel", "Lighthouse", "PortCranes", "CityBuildingsA", "BayBridge", "Ships" })
                Assert.IsNotNull(root.transform.Find("Bay/" + name), name + " がある");

            // 灯台の明かり・ビルの窓・広告の看板・観覧車の電球・ブレーキの目安の看板（逆光でも読めるように）は自分で光る（材料をファイルにすると光る設定が消える不具合があった。SkidPadBuilder.KeepEmission）
            foreach (string name in new[] { "Bay/LighthouseLamp", "Bay/CityBuildingsA", "Trackside/AdBoards/AdBoardsRight", "Bay/FerrisWheelLights", "Trackside/BrakeBoards/BrakeBoard100" })
            {
                Transform t = root.transform.Find(name);
                Assert.IsNotNull(t, name + " がある");
                Material material = t.GetComponent<Renderer>().sharedMaterial;
                Assert.IsTrue(material.IsKeywordEnabled("_EMISSION"), name + " は自分で光る");
                // URP は「GI での光り方」が Realtime か Baked でないと、光る設定を消す（エディタの中では、読み込んだ直後だけ残っていることがある）
                Assert.AreNotEqual(MaterialGlobalIlluminationFlags.None, material.globalIlluminationFlags & MaterialGlobalIlluminationFlags.AnyEmissive, name + " の光る設定が URP に消されない");
            }

            // 設備ごとの外側の箱（向きのそろった直方体）が、壁の内側の低い所にかかっていないか
            float wall = def.WallDistance - 0.3f;
            foreach (Renderer r in trackside.GetComponentsInChildren<Renderer>(true))
            {
                Bounds b = r.bounds;
                foreach (TrackFrame f in path.frames)
                {
                    if (b.min.y > f.position.y + 5f) continue; // 路面から 5m より上（門の梁など）
                    Vector3 p = f.position;
                    float dx = Mathf.Max(b.min.x - p.x, 0f, p.x - b.max.x), dz = Mathf.Max(b.min.z - p.z, 0f, p.z - b.max.z);
                    if (r.name == "StartGantry") continue; // 門の柱は壁の外、梁は 5m より上（下の別の確認で見る）
                    Assert.Greater(Mathf.Sqrt(dx * dx + dz * dz), wall, $"{r.name} が {f.distance:0}m の地点で壁の内側に入っている");
                }
            }
            // ブレーキの目安の看板: 数字の距離だけ先にあるコーナーの、外側に立っている
            int boardCount = 0;
            foreach (Transform board in trackside.Find("BrakeBoards"))
            {
                if (!board.name.StartsWith("BrakeBoard") || board.name.StartsWith("BrakeBoardBack")) continue;
                boardCount++;
                float meters = float.Parse(board.name.Substring("BrakeBoard".Length));
                Vector3 c = board.GetComponent<Renderer>().bounds.center;
                TrackFrame at = path.frames[0];
                foreach (TrackFrame f in path.frames)
                    if ((f.position - c).sqrMagnitude < (at.position - c).sqrMagnitude) at = f;
                // コーナーの向き: 入口からその 60m 先までに、向きが右（+）と左（-）のどちらへ変わるか
                TrackFrame entry = path.Evaluate(Mathf.Repeat(at.distance + meters, path.Length));
                TrackFrame after = path.Evaluate(Mathf.Repeat(at.distance + meters + 60f, path.Length));
                float turn = Vector3.SignedAngle(entry.forward, after.forward, Vector3.up);
                float side = Vector3.Dot(c - at.position, at.right); // 看板が道の右（+）か左（-）か
                Assert.Greater(Mathf.Abs(turn), 10f, $"{board.name}（{at.distance:0}m）の先にコーナーがある");
                Assert.Less(Mathf.Sign(turn) * Mathf.Sign(side), 0f, $"{board.name}（{at.distance:0}m）はコーナーの外側に立つ（曲がる向き {turn:0}°）");
            }
            Assert.GreaterOrEqual(boardCount, 9, "ブレーキの目安の看板が、メインストレートの先の 1 コーナーを含めて何か所かにある");

            // スタートの門: 梁と信号の板の下は、路面から 5m より上
            Renderer gantry = trackside.Find("StartGantry").GetComponent<Renderer>();
            Mesh mesh = gantry.GetComponent<MeshFilter>().sharedMesh;
            if (mesh.isReadable)
            {
                TrackFrame start = path.Evaluate(def.startDistance);
                foreach (Vector3 local in mesh.vertices)
                {
                    Vector3 v = gantry.transform.TransformPoint(local);
                    float lateral = Mathf.Abs(Vector3.Dot(v - start.position, start.right));
                    if (lateral < def.WallDistance - 0.3f)
                        Assert.Greater(v.y - start.position.y, 5f, "スタートの門は、コースの上では 5m より高い");
                }
            }
        }

        [UnityTest]
        public IEnumerator サーキットの景色を撮る()
        {
            yield return SceneManager.LoadSceneAsync("Circuit", LoadSceneMode.Single);
            yield return null;
            yield return null; // 看板の文字（WorldLabel）が作られるのを待つ
            var runtime = Object.FindAnyObjectByType<TrackRuntime>();
            TrackPath path = runtime.Path;
            TrackDefinition def = runtime.definition;
            Camera cam = Camera.main;
            cam.GetComponent<Mocer.Cameras.ChaseCamera>().enabled = false; // 車を追いかけるのを止める

            TrackFrame At(float d) => path.Evaluate(Mathf.Repeat(d, path.Length));
            // ゲームの画面と同じ: 車の 6.2m 後ろ・2.1m 上から、車の 1m 上を見る
            void Chase(string name, float at)
            {
                TrackFrame f = At(at);
                cam.transform.position = f.position - f.forward * 6.2f + Vector3.up * 2.1f;
                cam.transform.LookAt(f.position + Vector3.up * 1f);
                SkidPadSceneTestsCapture.Save(cam, $"Logs/circuit_{name}.png", 1280, 720);
            }
            void From(string name, Vector3 position, Vector3 target)
            {
                cam.transform.position = position;
                cam.transform.LookAt(target);
                SkidPadSceneTestsCapture.Save(cam, $"Logs/circuit_{name}.png", 1280, 720);
            }

            float s = def.startDistance;
            Chase("grid", s - 30f);
            Chase("straight", s + 150f);
            Chase("straight_end", s + 300f);
            for (int k = 1; k <= 8; k++) Chase($"lap_{k}", s + path.Length * k / 9f);
            // ブレーキの目安の看板（どの場所にもある 100m の看板の 40m 手前から）
            int boards = 0;
            foreach (Transform board in GameObject.Find("CircuitScenery/Trackside/BrakeBoards").transform)
            {
                if (board.name != "BrakeBoard100") continue;
                Vector3 c = board.GetComponent<Renderer>().bounds.center;
                TrackFrame nearest = path.frames[0];
                foreach (TrackFrame f in path.frames)
                    if ((f.position - c).sqrMagnitude < (nearest.position - c).sqrMagnitude) nearest = f;
                Chase($"brake_{++boards}", nearest.distance - 40f);
            }
            // 横を見る（観客席・観覧車・ピット）
            TrackFrame st = At(s + 60f);
            From("look_stand", st.position + Vector3.up * 1.5f, st.position + st.right * 30f + Vector3.up * 6f + st.forward * 20f);
            From("look_pit", st.position + Vector3.up * 1.5f, st.position - st.right * 30f + Vector3.up * 5f + st.forward * 20f);
            TrackFrame fw = At(s + 250f);
            From("look_wheel", fw.position + Vector3.up * 1.5f, fw.position + fw.right * 45f + fw.forward * 80f + Vector3.up * 35f);

            // 上から全体
            Bounds b = new Bounds(path.frames[0].position, Vector3.zero);
            foreach (TrackFrame f in path.frames) b.Encapsulate(f.position);
            From("overview", b.center + new Vector3(-b.extents.x * 1.2f, 260f, b.extents.z * 2.6f), b.center + new Vector3(b.extents.x * 0.6f, 0f, -b.extents.z * 1.2f));
            From("overview_bay", b.center + new Vector3(-b.extents.x * 0.6f, 160f, b.extents.z * 0.3f), b.center + new Vector3(b.extents.x * 1.6f, 0f, -b.extents.z * 2.4f));

            // 夜（ビルの窓・灯台の明かり・広告の看板が見えるか）
            var weather = Object.FindAnyObjectByType<Mocer.Environment.WeatherSystem>();
            if (weather != null)
            {
                weather.SetWeather(Mocer.Environment.WeatherPresets.Night, true);
                yield return null;
                Chase("night_grid", s - 30f);
                From("night_wheel", fw.position + Vector3.up * 1.5f, fw.position + fw.right * 45f + fw.forward * 80f + Vector3.up * 35f);
                From("night_bay", b.center + new Vector3(-b.extents.x * 0.6f, 160f, b.extents.z * 0.3f), b.center + new Vector3(b.extents.x * 1.6f, 0f, -b.extents.z * 2.4f));
            }
        }
    }
}
