using System.Collections;
using NUnit.Framework;
using Mocer.Garage;
using Mocer.Save;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Mocer.Tests
{
    /// <summary>ガレージのシーンで、画面のボタンから買い物・装着・セッティングができるか、コースに反映されるかを確かめる。</summary>
    public class GarageSceneTests
    {
        static void ResetSave(long money)
        {
            TestProfileIsolation.ClearSave();
            GameProfile.Current.money = money;
            GameProfile.Save();
        }

        /// <summary>付けたパーツが、あとのテスト（コースを走るテスト）に残らないよう消しておく。</summary>
        [TearDown]
        public void TearDown() { TestProfileIsolation.ClearSave(); }

        /// <summary>画面の中から、文字が label のボタンを探す（同じ行にある説明の文字で絞り込める）。</summary>
        static Button FindButton(string label, string rowContains = null)
        {
            foreach (Button b in Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
            {
                Text t = b.GetComponentInChildren<Text>();
                if (t == null || t.text != label) continue;
                if (rowContains == null) return b;
                foreach (Text other in b.transform.parent.GetComponentsInChildren<Text>())
                    if (other.text.Contains(rowContains)) return b;
            }
            return null;
        }

        static void Capture(GarageUI ui, string path, int width = 1280, int height = 720)
        {
            ui.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
            ui.Canvas.worldCamera = Camera.main;
            ui.Canvas.planeDistance = 0.5f;
            var framing = Camera.main.GetComponent<GarageCamera>();
            Assert.IsNotNull(framing, "ガレージのカメラに、車を映す位置を合わせる仕組みが付いている");
            framing.Frame(width, height);
            Canvas.ForceUpdateCanvases();
            SkidPadSceneTestsCapture.Save(Camera.main, path, width, height);
            ui.Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        }

        [UnityTest]
        public IEnumerator ガレージの画面でパーツを買って付け_セッティングを変えられる()
        {
            ResetSave(100000);
            yield return SceneManager.LoadSceneAsync("Garage", LoadSceneMode.Single);
            yield return null;
            var garage = Object.FindAnyObjectByType<GarageController>();
            var ui = Object.FindAnyObjectByType<GarageUI>();
            Assert.IsNotNull(garage);
            Assert.IsNotNull(ui);
            float powerBefore = CarStats.PeakPower(garage.CurrentSpec, out _);
            Capture(ui, "Logs/garage_parts.png");

            // エンジンの画面で、Lv1 の「買う」を押す
            Button buy = FindButton("買う", "吸排気チューン");
            Assert.IsNotNull(buy, "吸排気チューンの「買う」ボタンがある");
            buy.onClick.Invoke();
            yield return null;
            float powerAfter = CarStats.PeakPower(garage.CurrentSpec, out _);
            Assert.AreEqual(100000 - 25000, GameProfile.Current.money, "代金を払った");
            Assert.IsTrue(GarageLogic.IsInstalled(GameProfile.Current, "engine1"), "買ったパーツが付いている");
            Assert.Greater(powerAfter, powerBefore, "馬力が上がった");
            Capture(ui, "Logs/garage_bought.png");

            // 足回りの画面へ → 車高調Lv1を買う
            FindButton("足回り").onClick.Invoke();
            yield return null;
            FindButton("買う", "車高調（ストリート）").onClick.Invoke();
            yield return null;

            // セッティングの画面で、後ろのバネを硬くする
            FindButton("セッティング").onClick.Invoke();
            yield return null;
            Capture(ui, "Logs/garage_tuning.png");
            Capture(ui, "Logs/garage_tuning_tall.png", 2000, 1584);
            float springBefore = garage.CurrentSpec.rear.springRate;
            garage.SetTuning("springRear", 1.4f);
            yield return null;
            Assert.Greater(garage.CurrentSpec.rear.springRate, springBefore * 1.3f, "バネが硬くなった");

            // クルマの画面: Kogarashi を買って乗り換え、見た目の画面で青に塗る
            FindButton("クルマ").onClick.Invoke();
            yield return null;
            Capture(ui, "Logs/garage_cars.png");
            // 一覧は区分ごと（2026-12-07）。最初は、いま乗っている Kaze 200T の区分「中」なので、「はじめ」の車は出ていない
            Assert.IsNull(FindButton("買う", "Kogarashi S"), "最初は「中」の区分を見せる");
            FindButton(CarCatalog.GradeStarter).onClick.Invoke();
            yield return null;
            Capture(ui, "Logs/garage_cars_starter.png");
            // 「はじめ」の 6 台が、どれも画面の中身の欄に収まる（下にはみ出さない）
            int starterRows = 0;
            foreach (CarModel m in CarCatalog.Models)
            {
                if (m.grade != CarCatalog.GradeStarter) continue;
                Button buyButton = FindButton("買う", m.name);
                Assert.IsNotNull(buyButton, $"{m.name} の「買う」ボタンが「はじめ」の区分にある");
                Assert.LessOrEqual(-((RectTransform)buyButton.transform.parent).anchoredPosition.y + 86f, 640f, $"{m.name} の行が中身の欄に収まる");
                starterRows++;
            }
            Assert.AreEqual(6, starterRows, "「はじめ」は 6 台（Tsumuji 16V・Kogarashi S と、四面図 H1〜H4 の 4 台）");
            long beforeCar = GameProfile.Current.money;
            Button buyCar = FindButton("買う", "Kogarashi S");
            Assert.IsNotNull(buyCar, "Kogarashi S の「買う」ボタンがある");
            GameProfile.Current.money += 100000; // 買えるだけのお金を足す
            buyCar.onClick.Invoke();
            yield return null;
            Assert.AreEqual("kogarashi", GameProfile.Current.currentCar, "買った車に乗り換わる");
            Assert.AreEqual("Kogarashi S", garage.CurrentSpec.displayName);
            FindButton("見た目").onClick.Invoke();
            yield return null;
            FindButton("ブルー").onClick.Invoke();
            yield return null;
            Assert.AreEqual(4, GameProfile.Current.paint, "青に塗った");
            Color shown = CarFactory.PaintColor(garage.car); // 仮ボディでも 3D モデルでも、ボディの色
            Assert.AreEqual(CarLooks.Paint(4).b, shown.b, 0.01f, "回転台の車も青になる");
            Capture(ui, "Logs/garage_looks.png");
            // 元の車へ戻す（このあとの確認のため）
            FindButton("クルマ").onClick.Invoke();
            yield return null;
            FindButton(CarCatalog.GradeMiddle).onClick.Invoke(); // Kaze 200T は「中」の区分（さっきは「はじめ」を見ていた）
            yield return null;
            FindButton("乗る", "Kaze 200T").onClick.Invoke();
            yield return null;

            // Kaze 200T（3D モデル）: フルエアロを付けると、見た目の画面で GT ウイングの形を選べる
            FindButton("見た目").onClick.Invoke();
            yield return null;
            Assert.IsNull(FindButton("ハイマウント"), "フルエアロを付けるまでは、ウイングの形のボタンは出ない");
            GameProfile.Current.money += 200000;
            garage.BuyPart("aero2");
            yield return null;
            FindButton("見た目").onClick.Invoke();
            yield return null;
            long beforeWing = GameProfile.Current.money;
            Button highMount = FindButton("ハイマウント");
            Assert.IsNotNull(highMount, "フルエアロを付けると、ウイングの形のボタンが出る");
            highMount.onClick.Invoke();
            yield return null;
            Transform model = garage.car.transform.Find("Visual/Model");
            Assert.AreEqual(3, GameProfile.Current.wingStyle, "ハイマウントを選んだ");
            Assert.AreEqual(beforeWing - CarLooks.WingPrice, GameProfile.Current.money, "形を替える値段");
            Assert.IsNotNull(model, "回転台の Kaze 200T は 3D モデル");
            Assert.IsTrue(model.Find("Wing_GT_D").gameObject.activeSelf, "回転台の車のウイングも替わる");
            Assert.IsFalse(model.Find("Wing_GT").gameObject.activeSelf);
            Assert.IsTrue(model.Find("Splitter").gameObject.activeSelf, "フルエアロの前の下の板");
            Assert.IsNotNull(FindButton("● ハイマウント"), "選んだ形に印が付く");
            Capture(ui, "Logs/garage_looks_wing.png");
            // このあとの確認のため、エアロを外してお金を戻す
            garage.Uninstall(PartCategory.Aero);
            yield return null;
            GameProfile.Current.money = beforeCar;
            GameProfile.Save();

            // タイヤとコースの画面
            FindButton("タイヤ").onClick.Invoke();
            yield return null;
            Capture(ui, "Logs/garage_tires.png");
            FindButton("コースへ").onClick.Invoke();
            yield return null;
            Assert.IsNotNull(FindButton("峠「霧坂」（下り）"), "峠へ行くボタンがある");
            // ゼロヨン: 勝負の形と合図をボタンで切り替えられる（セーブに残る）
            FindButton("勝負: 1本勝負").onClick.Invoke();
            yield return null;
            FindButton("合図: 信号の柱").onClick.Invoke();
            yield return null;
            Assert.AreEqual(0, GameProfile.Current.dragShift, "ゼロヨンの変速は、はじめは MT");
            FindButton("変速: MT").onClick.Invoke();
            yield return null;
            Assert.AreEqual(1, GameProfile.Current.dragFormat, "3本勝負に切り替わる");
            Assert.AreEqual(1, GameProfile.Current.dragSignal, "振り下ろしに切り替わる");
            Assert.AreEqual(1, GameProfile.Current.dragShift, "AT に切り替わる");
            Assert.IsNotNull(FindButton("勝負: 3本勝負"), "ボタンの字も変わる");
            Assert.IsNotNull(FindButton("合図: 振り下ろし"));
            Assert.IsNotNull(FindButton("変速: AT"));
            Capture(ui, "Logs/garage_courses.png");

            // セーブを読み直して確かめる
            GameProfile.Reload();
            PlayerProfile saved = GameProfile.Current;
            Debug.Log($"[SCENARIO] ガレージ: 馬力 {powerBefore:0}→{powerAfter:0}PS 所持金 ¥{saved.money:N0} 付けたパーツ[{string.Join(",", saved.installedParts)}] 後ろのバネ×{saved.tuning.springRear:0.00}");
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
            yield return null;

            Assert.AreEqual(100000 - 25000 - 45000, saved.money);
            CollectionAssert.AreEquivalent(new[] { "engine1", "susp1" }, saved.installedParts);
            Assert.AreEqual(1.4f, saved.tuning.springRear, 1e-4f);
        }

        [UnityTest]
        public IEnumerator ガレージで乗り換えた車種と色が_コースの車に反映される()
        {
            ResetSave(999999);
            PlayerProfile profile = GameProfile.Current;
            GarageLogic.BuyCar(profile, "hibari");
            GarageLogic.Paint(profile, 4);
            GarageLogic.Buy(profile, "aero2");
            GameProfile.Save();

            yield return SceneManager.LoadSceneAsync("Touge", LoadSceneMode.Single);
            yield return null;
            yield return null;
            var car = Object.FindAnyObjectByType<VehicleController>();
            string name = car.spec.displayName;
            string layout = car.spec.drivetrain.LayoutName;
            float mass = car.Body.mass;
            Vector3 colliderSize = car.GetComponentInChildren<BoxCollider>().size;
            Transform visual = car.transform.Find("Visual");
            Color bodyColor = CarFactory.PaintColor(car); // 仮ボディでも 3D モデルでも、ボディの色
            // GT ウイング: 3D モデルの車は、選んだ形の部品が出ている。仮ボディは支柱の箱がある
            bool hasModel = CarFactory.ModelBodyBounds(car.spec, out Bounds modelBody);
            Transform modelWing = visual.Find("Model/" + CarLooks.WingStyles[CarLooks.ClampWingStyle(profile.wingStyle)].part);
            bool gtWing = hasModel ? modelWing != null && modelWing.gameObject.activeSelf : visual.Find("WingStayL") != null;
            float expectedLength = hasModel ? modelBody.size.z : 3.90f; // 3D モデルの車の当たり判定は、ボディの大きさ（2026-12-06 の決定）
            int wheels = car.wheelVisuals != null ? car.wheelVisuals.Length : 0;
            bool lights = car.headlights != null && car.headlights.Length == 2 && car.headlights[0] != null;
            Debug.Log($"[SCENARIO] 乗り換えた車: {name}（{layout}） 車重{mass:0}kg 当たり判定{colliderSize} 色{bodyColor} GTウイング{gtWing} ホイール{wheels} ライト{lights}");
            Capture2("Logs/course_hibari.png");
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
            yield return null;

            Assert.AreEqual("Hibari MR", name);
            Assert.AreEqual("MR", layout);
            Assert.AreEqual(1000f, mass, 1f);
            Assert.AreEqual(expectedLength, colliderSize.z, 0.01f, "当たり判定もその車の大きさ");
            Assert.AreEqual(CarLooks.Paint(4).r, bodyColor.r, 0.01f, "ボディの色");
            Assert.IsTrue(gtWing, "エアロLv2でGTウイング");
            Assert.AreEqual(4, wheels);
            Assert.IsTrue(lights, "ヘッドライトも付いている");
        }

        static void Capture2(string path)
        {
            var hud = Object.FindAnyObjectByType<Mocer.Hud.TelemetryHUD>();
            if (hud != null && hud.Canvas != null) hud.Canvas.enabled = false; // 車が見えるよう、表示を消して撮る
            SkidPadSceneTestsCapture.Save(Camera.main, path, 1280, 720);
            if (hud != null && hud.Canvas != null) hud.Canvas.enabled = true;
        }

        [UnityTest]
        public IEnumerator ガレージで付けたパーツが_コースの車に反映される()
        {
            ResetSave(0);
            PlayerProfile profile = GameProfile.Current;
            profile.ownedParts.AddRange(new[] { "weight3", "steer2" });
            profile.installedParts.AddRange(new[] { "weight3", "steer2" });
            GameProfile.Save();

            yield return SceneManager.LoadSceneAsync("Touge", LoadSceneMode.Single);
            yield return null;
            yield return null;
            var car = Object.FindAnyObjectByType<VehicleController>();
            var build = car.GetComponent<PlayerCarBuild>();
            Debug.Log($"[SCENARIO] コースに反映: 車重 {build.BaseSpec.body.mass:0}→{car.spec.body.mass:0}kg 切れ角 {build.BaseSpec.steering.maxAngleDeg:0}→{car.spec.steering.maxAngleDeg:0}°");
            float mass = car.spec.body.mass, baseMass = build.BaseSpec.body.mass, steer = car.spec.steering.maxAngleDeg, bodyMass = car.Body.mass;
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
            yield return null;

            Assert.AreEqual(baseMass - 140f, mass, 0.01f, "軽量化が反映されている");
            Assert.AreEqual(mass, bodyMass, 0.01f, "物理の重さにも反映されている");
            Assert.AreEqual(58f, steer, "切れ角が反映されている");
        }
    }
}
