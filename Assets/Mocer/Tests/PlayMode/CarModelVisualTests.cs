using System.Collections;
using System.Text;
using NUnit.Framework;
using Mocer.Controls;
using Mocer.Core;
using Mocer.Environment;
using Mocer.Garage;
using Mocer.Save;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mocer.Tests
{
    /// <summary>
    /// 3D モデルの車（Kaze 200T）の見た目: 部品の出し分け（ウイング・フルエアロ）、材料、車輪とブレーキ、レイヤー。
    /// 峠のコースで、ゲームのカメラ・斜め・夜から画像を撮る（Logs/carmodel_*.png）。
    /// ほかの 3D モデルの車も、ガレージで乗り換えて峠で撮る（Logs/carmodel_<車の id>_*.png）。
    /// </summary>
    public class CarModelVisualTests
    {
        [SetUp]
        public void SetUp()
        {
            // 見た目を撮るテストは、車にまわりの景色を映す（画面を出さない起動では、ふだんは軽くするために切っている）
            GameLook.Reflections = true;
        }

        [TearDown]
        public void TearDown()
        {
            TestProfileIsolation.ClearSave();
            GameLook.Reflections = !Application.isBatchMode;
        }

        /// <summary>反射プローブが車のまわりを撮り終えるまで待つ（1 フレームに 1 方向ずつ撮るので、6 方向と仕上げで十数フレーム）。</summary>
        static IEnumerator WaitForReflection()
        {
            for (int i = 0; i < 30; i++) yield return null;
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator 画面の仕上げ_どのカメラにも後処理が入り_プレイヤーの車にまわりの景色を映す()
        {
            // ユーザー: 「全体的に車ののっぺり感がある」「もっとくっきりとスタイリッシュな感じに」（2026-12-07）→ GameLook
            TestProfileIsolation.ClearSave();
            yield return SceneManager.LoadSceneAsync("Touge", LoadSceneMode.Single);
            yield return WaitForReflection();
            Scene touge = SceneManager.GetActiveScene();
            try
            {
                VehicleController car = Object.FindAnyObjectByType<PlayerDriverInput>().GetComponent<VehicleController>();
                Assert.IsTrue(Camera.main.GetUniversalAdditionalCameraData().renderPostProcessing, "ゲームのカメラに後処理が入る");
                var rp = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
                Assert.AreEqual(4, rp.msaaSampleCount, "ふちのギザギザ取り（MSAA 4x）");

                ReflectionProbe probe = GameLook.Probe;
                Assert.IsNotNull(probe);
                Assert.IsTrue(probe.enabled);
                Assert.AreEqual(car.transform, GameLook.ReflectionTarget, "映すのはプレイヤーの車のまわり");
                Assert.Less(Vector3.Distance(probe.transform.position, car.transform.position), 2f, "車についていく");
                int vehicleLayer = LayerMask.NameToLayer(CarFactory.VehicleLayerName);
                Assert.AreEqual(0, probe.cullingMask & (1 << vehicleLayer), "車そのものは映さない");
                Assert.IsNotNull(probe.texture, "まわりを撮った画像がある");

                // 切ると、後処理も映り込みも止まる（前の見た目と比べるため）
                GameLook.PostProcessing = false;
                GameLook.Reflections = false;
                GameLook.Refresh();
                Assert.IsFalse(Camera.main.GetUniversalAdditionalCameraData().renderPostProcessing, "切ると後処理も切れる");
            }
            finally
            {
                // 途中で落ちても、峠のシーンを残さない（残ると、次のテストの車に、天気のしくみが水しぶきを付ける）
                foreach (GameObject root in touge.GetRootGameObjects()) Object.Destroy(root);
            }
            yield return null;
            yield return null;
            Assert.IsFalse(GameLook.Probe.enabled, "切ると映り込みも止まる");
            GameLook.PostProcessing = true;
            GameLook.Refresh();
        }

        static Transform Model(VehicleController car) => car.transform.Find("Visual/Model");

        static bool Shown(VehicleController car, string part)
        {
            Transform t = Model(car).Find(part);
            Assert.IsNotNull(t, part + " が無い");
            return t.gameObject.activeSelf;
        }

        /// <summary>当たり判定の箱が 3D モデルのボディの大きさ（長さ 4.08m・幅 1.746m・上は屋根）か。下の面は地面とのすき間のまま。</summary>
        static BoxCollider AssertModelCollider(VehicleController car, CarSpec spec)
        {
            BoxCollider box = car.transform.Find("BodyCollider").GetComponent<BoxCollider>();
            Debug.Log($"[CARMODEL] 当たり判定の箱 大きさ{box.size} 中心{box.center}");
            Assert.AreEqual(4.08f, box.size.z, 0.03f, "当たり判定の長さ");
            Assert.AreEqual(1.746f, box.size.x, 0.01f, "当たり判定の幅");
            Assert.AreEqual(spec.body.groundClearance, box.center.y - box.size.y * 0.5f, 0.005f, "箱の下の面");
            Assert.AreEqual(1.14f, box.center.y + box.size.y * 0.5f, 0.03f, "箱の上の面は屋根の高さ");
            return box;
        }

        [UnityTest]
        public IEnumerator 車の3Dモデル_ウイングとフルエアロの部品を出し分け_材料と車輪がそろう()
        {
            CarSpec spec = CarSpecFactory.CreateFRTurboCoupe();
            VehicleController car = CarFactory.Create(spec, true, null, new CarLook { wing = 2, wingStyle = 3 });
            yield return null;
            Assert.IsNotNull(Model(car), "Kaze 200T は 3D モデルで作る");
            BoxCollider box = AssertModelCollider(car, spec);
            Assert.IsNull(car.transform.Find("Visual/BodyCenter"), "仮ボディの箱は作らない");

            // ウイング: 段階 2 で、選んだ形（4 番目 = ハイマウント）だけ。フルエアロの部品も出る
            foreach ((string _, string part) in CarLooks.WingStyles)
                Assert.AreEqual(part == "Wing_GT_D", Shown(car, part), part);
            Assert.IsFalse(Shown(car, "Wing_Lip"));
            Assert.IsFalse(Shown(car, "Wing_Duck"));
            foreach (string part in CarFactory.FullAeroParts) Assert.IsTrue(Shown(car, part), part + " はフルエアロで出る");

            // 材料: どれも URP の材料が付いている（ピンク＝材料が無い、にならない）。ボディの色は look の色
            int vehicleLayer = car.gameObject.layer;
            var names = new StringBuilder();
            foreach (Renderer r in car.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    Assert.IsNotNull(m, r.name + " の材料が無い");
                    StringAssert.Contains("Universal Render Pipeline", m.shader.name, r.name);
                }
                Assert.AreEqual(vehicleLayer, r.gameObject.layer, r.name + " のレイヤー（自分のレイに当たらないように Vehicle）");
                names.Append(r.name).Append(' ');
            }
            Debug.Log("[CARMODEL] 見た目の部品: " + names);
            Assert.AreEqual(new CarLook().paint.r, CarFactory.PaintColor(car).r, 0.01f);

            // 車輪とブレーキ: 4 つずつ。車輪のピボットの下にタイヤ、ブレーキは別（回らない）
            Assert.AreEqual(4, car.wheelVisuals.Length);
            Assert.AreEqual(4, car.brakeVisuals.Length);
            for (int i = 0; i < 4; i++)
            {
                Assert.IsNotNull(car.wheelVisuals[i].Find("Tire"), "車輪 " + i);
                Assert.IsNotNull(car.brakeVisuals[i].Find("Brake"), "ブレーキ " + i);
                Assert.AreEqual(car.wheelVisuals[i].localPosition.x, car.brakeVisuals[i].localPosition.x, 1e-3f);
            }
            Assert.IsNull(Model(car).Find("Wheel"), "写しの元の車輪は消す");
            Assert.AreEqual(2, car.headlights.Length);
            Assert.Greater(car.headlights[0].transform.localPosition.z, 1.9f, "ヘッドライトの光は前の端");
            Assert.Less(car.headlights[0].transform.localPosition.x, 0f, "1 つ目は左");

            // 段階 0 に作り直す: リップだけ・フルエアロの部品は消える・ブレーキの入れ物は重ならない
            CarFactory.RebuildBody(car, new CarLook { wing = 0, paint = CarLooks.Paint(4) });
            yield return null;
            Assert.IsTrue(Shown(car, "Wing_Lip"));
            Assert.IsFalse(Shown(car, "Wing_GT"));
            foreach (string part in CarFactory.FullAeroParts) Assert.IsFalse(Shown(car, part), part + " はフルエアロのときだけ");
            int brakes = 0;
            foreach (Transform child in car.transform) if (child.name == "Brake_FL") brakes++;
            Assert.AreEqual(1, brakes, "作り直しても、ブレーキの入れ物は 1 つ");
            Assert.AreEqual(CarLooks.Paint(4).b, CarFactory.PaintColor(car).b, 0.01f, "塗り替えた色");

            // 段階 1 はダックテール
            CarFactory.RebuildBody(car, new CarLook { wing = 1 });
            yield return null;
            Assert.IsTrue(Shown(car, "Wing_Duck"));
            Assert.IsFalse(Shown(car, "Wing_Lip"));

            // 乗り換え: 3D モデルの無い車にすると、箱は性能データの大きさ。Kaze 200T に戻すと、またボディの大きさ
            CarSpec boxCar = CarSpecFactory.CreateFFHatch();
            boxCar.body.visualModel = ""; // 3D モデルの無い車として（ほかの車にもモデルができてきたので、名前を消して確かめる）
            car.spec = boxCar;
            CarFactory.RebuildBody(car, new CarLook());
            yield return null;
            Assert.IsNull(Model(car), "3D モデルの無い車は仮ボディ");
            Assert.AreEqual(boxCar.body.size.z, box.size.z, 1e-3f, "モデルの無い車の箱の長さは性能データのまま");
            Assert.AreEqual(boxCar.body.size.x, box.size.x, 1e-3f, "モデルの無い車の箱の幅は性能データのまま");
            Assert.AreEqual(0f, box.center.z, 1e-3f);
            car.spec = spec;
            CarFactory.RebuildBody(car, new CarLook());
            yield return null;
            AssertModelCollider(car, spec);

            Object.Destroy(car.gameObject);
            Object.Destroy(spec);
            Object.Destroy(boxCar);
            yield return null;
        }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator 車の3Dモデルを峠で撮る()
        {
            TestProfileIsolation.ClearSave();
            PlayerProfile profile = GameProfile.Current;
            profile.money = 999999;
            GameProfile.Save();

            yield return SceneManager.LoadSceneAsync("Touge", LoadSceneMode.Single);
            yield return WaitForReflection();
            VehicleController car = Object.FindAnyObjectByType<PlayerDriverInput>().GetComponent<VehicleController>();
            var build = car.GetComponent<PlayerCarBuild>();
            var hud = Object.FindAnyObjectByType<Mocer.Hud.TelemetryHUD>();
            if (hud != null && hud.Canvas != null) hud.Canvas.enabled = false; // 車が見えるよう、表示を消して撮る
            Assert.IsNotNull(Model(car), "コースのプレイヤーの車も 3D モデル（シーンを作り直していないと古いまま）");
            AssertModelCollider(car, car.spec); // シーンに保存された車の箱も、ボディの大きさ

            // カメラ: ゲームのカメラ（後ろ 6.2m・高さ 2.1m）と、斜め前・斜め後ろ・横
            var camObject = new GameObject("ShotCamera");
            Camera shot = camObject.AddComponent<Camera>();
            shot.CopyFrom(Camera.main);
            shot.enabled = false;
            void Shoot(string name, Vector3 localEye, Vector3 localTarget, float fov)
            {
                Transform t = car.transform;
                shot.fieldOfView = fov;
                shot.transform.position = t.TransformPoint(localEye);
                shot.transform.LookAt(t.TransformPoint(localTarget));
                SkidPadSceneTestsCapture.Save(shot, $"Logs/carmodel_{name}.png", 1280, 720);
            }
            void ShootAll(string prefix)
            {
                Shoot(prefix + "chase", new Vector3(0f, 2.1f, -6.2f), new Vector3(0f, 1.0f, 0f), 60f);
                Shoot(prefix + "front34", new Vector3(3.6f, 1.3f, 4.6f), new Vector3(0f, 0.55f, 0.1f), 40f);
                Shoot(prefix + "rear34", new Vector3(-3.4f, 1.6f, -4.8f), new Vector3(0f, 0.6f, -0.3f), 40f);
                Shoot(prefix + "side", new Vector3(5.5f, 1.9f, 0f), new Vector3(0f, 0.6f, 0f), 45f); // 低いと道の横の壁に隠れる
            }

            ShootAll("");
            // フルエアロと、GT ウイングの形 5 つ（斜め後ろから）
            profile.ownedParts.Add("aero2");
            GarageLogic.Install(profile, "aero2");
            for (int i = 0; i < CarLooks.WingStyles.Length; i++)
            {
                profile.wingStyle = i;
                build.Apply();
                yield return null;
                Assert.IsTrue(Shown(car, CarLooks.WingStyles[i].part));
                Shoot($"wing{i + 1}", new Vector3(-3.4f, 1.9f, -5.0f), new Vector3(0f, 0.75f, -0.6f), 40f);
                Shoot($"wing{i + 1}_chase", new Vector3(0f, 2.1f, -6.2f), new Vector3(0f, 1.0f, 0f), 60f);
                // 後ろの上から（翼の上の面が見えるか。Blender の画像 render_wingset_*_above と同じ位置）
                Shoot($"wing{i + 1}_above", new Vector3(-1.3f, 3.0f, -4.3f), new Vector3(0f, 1.05f, -1.85f), 24f);
            }
            profile.wingStyle = 0;
            build.Apply();
            yield return null;
            // ガレージの内容で作り直したコースの車も、当たり判定の箱はボディの大きさ
            AssertModelCollider(car, car.spec);
            ShootAll("aero_");

            // 夜（ヘッドライトが点く）
            var weather = Object.FindAnyObjectByType<WeatherSystem>();
            if (weather != null)
            {
                weather.SetWeather(WeatherPresets.Night, true);
                yield return WaitForReflection();
                Shoot("night_chase", new Vector3(0f, 2.1f, -6.2f), new Vector3(0f, 1.0f, 0f), 60f);
                Shoot("night_front34", new Vector3(3.6f, 1.3f, 4.6f), new Vector3(0f, 0.55f, 0.1f), 40f);
                Assert.IsTrue(car.headlights[0].enabled, "夜はヘッドライトが点く");
            }

            Object.Destroy(camObject);
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
            yield return null;
        }

        /// <summary>
        /// Kaze 200T のほかの、3D モデルのある車（五車種のシートから作った車。2026-12-06。四面図 H1〜H4 の 4 台。2026-12-07）を、ガレージで買ってフルエアロにし、
        /// 峠で撮る（Logs/carmodel_<車の id>_*.png）。Blender の画像ではなく、Unity で材料を付け直した見た目を確かめるため。
        /// どの車も、3D モデルで作られ、材料が URP、当たり判定の箱はボディの大きさ、GT ウイングとヘッドライトの光がある。
        /// </summary>
        [UnityTest]
        [Timeout(600000)]
        public IEnumerator ほかの車の3Dモデルを峠で撮る()
        {
            int shotCars = 0;
            foreach (CarModel model in CarCatalog.Models)
            {
                if (model.id == CarCatalog.StarterId) continue; // 最初の車（Kaze 200T）は上のテストで撮る
                CarSpec fresh = model.create();
                bool hasModel = CarFactory.ModelBodyBounds(fresh, out Bounds body);
                string displayName = fresh.displayName;
                Object.DestroyImmediate(fresh);
                if (!hasModel) continue; // まだ 3D モデルの無い車（仮ボディ）

                // セーブ: その車を買って乗り、フルエアロ（GT ウイングとスプリッターなど）を付ける
                TestProfileIsolation.ClearSave();
                PlayerProfile profile = GameProfile.Current;
                profile.money = 999999;
                profile.story.cleared = true; // ストーリーをクリアしたら買える車（御堂の車 Yogiri 280R）も買えるように
                Assert.AreEqual(PurchaseResult.Ok, GarageLogic.BuyCar(profile, model.id), displayName + " を買う");
                profile.ownedParts.Add("aero2");
                GarageLogic.Install(profile, "aero2");
                GameProfile.Save();

                yield return SceneManager.LoadSceneAsync("Touge", LoadSceneMode.Single);
                yield return WaitForReflection();
                VehicleController car = Object.FindAnyObjectByType<PlayerDriverInput>().GetComponent<VehicleController>();
                Assert.AreEqual(displayName, car.spec.displayName, "ガレージで乗り換えた車がコースに出る");
                Assert.IsNotNull(Model(car), displayName + " は 3D モデルで作る");
                var hud = Object.FindAnyObjectByType<Mocer.Hud.TelemetryHUD>();
                if (hud != null && hud.Canvas != null) hud.Canvas.enabled = false; // 車が見えるよう、表示を消して撮る

                // 材料: どれも URP の材料（ピンク＝材料が無い、にならない）
                foreach (Renderer r in car.GetComponentsInChildren<Renderer>(true))
                    foreach (Material m in r.sharedMaterials)
                    {
                        Assert.IsNotNull(m, $"{displayName} の {r.name} の材料が無い");
                        StringAssert.Contains("Universal Render Pipeline", m.shader.name, $"{displayName} の {r.name}");
                    }
                // 当たり判定の箱はボディの大きさ（下の面は地面とのすき間のまま）
                BoxCollider box = car.transform.Find("BodyCollider").GetComponent<BoxCollider>();
                Debug.Log($"[CARMODEL] {displayName} 当たり判定の箱 大きさ{box.size} 中心{box.center} ボディ{body.size}");
                Assert.AreEqual(body.size.z, box.size.z, 0.01f, displayName + " の当たり判定の長さ");
                Assert.AreEqual(body.size.x, box.size.x, 0.01f, displayName + " の当たり判定の幅");
                Assert.AreEqual(car.spec.body.groundClearance, box.center.y - box.size.y * 0.5f, 0.005f, displayName + " の箱の下の面");
                // フルエアロ: GT ウイング（初めの形）とフルエアロの部品が出る
                Assert.IsTrue(Shown(car, CarLooks.WingStyles[0].part), displayName + " の GT ウイング");
                foreach (string part in CarFactory.FullAeroParts) Assert.IsTrue(Shown(car, part), $"{displayName} の {part}");
                // ヘッドライトの光は 2 つ、ボディの前の方（ライトの所）にある
                Assert.AreEqual(2, car.headlights.Length);
                Assert.Greater(car.headlights[0].transform.localPosition.z, body.max.z - 0.6f, displayName + " のヘッドライトの光は前の方");
                Assert.AreEqual(4, car.wheelVisuals.Length);

                // 撮る: ゲームのカメラ（後ろ 6.2m・高さ 2.1m）・斜め前・斜め後ろ
                var camObject = new GameObject("ShotCamera");
                Camera shot = camObject.AddComponent<Camera>();
                shot.CopyFrom(Camera.main);
                shot.enabled = false;
                void Shoot(string name, Vector3 localEye, Vector3 localTarget, float fov)
                {
                    Transform t = car.transform;
                    shot.fieldOfView = fov;
                    shot.transform.position = t.TransformPoint(localEye);
                    shot.transform.LookAt(t.TransformPoint(localTarget));
                    SkidPadSceneTestsCapture.Save(shot, $"Logs/carmodel_{model.id}_{name}.png", 1280, 720);
                }
                Shoot("chase", new Vector3(0f, 2.1f, -6.2f), new Vector3(0f, 1.0f, 0f), 60f);
                Shoot("front34", new Vector3(3.6f, 1.3f, 4.6f), new Vector3(0f, 0.55f, 0.1f), 40f);
                Shoot("rear34", new Vector3(-3.4f, 1.6f, -4.8f), new Vector3(0f, 0.6f, -0.3f), 40f);
                Object.Destroy(camObject);
                foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
                yield return null;
                shotCars++;
            }
            Debug.Log($"[CARMODEL] ほかの車を {shotCars} 台撮った");
            Assert.GreaterOrEqual(shotCars, 9, "五車種のシートから作った車（Tsumuji・Kogarashi・Hibari・Ikazuchi・Oboro）と、四面図 H1〜H4 の 4 台（Kazahana・Murakumo・Nowaki・Kazakiri）は 3D モデル");
        }
    }
}
