using System.Collections;
using NUnit.Framework;
using Mocer.Controls;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mocer.Tests
{
    /// <summary>
    /// 実際のテスト広場シーンを読み込んで数秒動かし、エラーが出ないことと車が走ることを確かめる。
    /// （テスト中にエラーログや例外が出ると、テストフレームワークが自動で失敗にする）
    /// </summary>
    public class SkidPadSceneTests
    {
        [UnityTest]
        public IEnumerator テスト広場シーンでエラーなく走り出せる()
        {
            yield return SceneManager.LoadSceneAsync("SkidPad", LoadSceneMode.Single);
            yield return null;

            var car = Object.FindAnyObjectByType<VehicleController>();
            Assert.IsNotNull(car, "シーンに車がある");
            Assert.IsTrue(car.IsReady, "車の準備ができている");
            Assert.IsNotNull(Camera.main, "カメラがある");

            // まず入力なしで1秒: 勝手に動かないこと（PlayerDriverInput は動かしたまま）
            Vector3 start = car.transform.position;
            yield return new WaitForSeconds(1f);
            Assert.Less(Vector3.Distance(start, car.transform.position), 0.1f, "入力なしでは動かない");

            // 入力スクリプトを止めて、代わりにアクセル全開の指示を直接与える
            car.GetComponent<PlayerDriverInput>().enabled = false;
            car.command = new DriverCommand { throttle = 1f };
            yield return new WaitForSeconds(3f);

            float moved = car.transform.position.z - start.z;
            Debug.Log($"[SCENARIO] シーン: 3秒で{moved:0.0}m前進 速度={car.SpeedKmh:0}km/h カメラ位置={Camera.main.transform.position}");
            Assert.Greater(moved, 10f, "前に進む");
            Assert.Greater(car.SpeedKmh, 30f);
            Assert.Less(Vector3.Distance(Camera.main.transform.position, car.transform.position), 12f, "カメラが車を追っている");

            // 実行中の画面を1枚保存する（見た目の確認用: Logs/preview_play.png）
            // HUDは通常カメラを通さずに重ねて描かれるので、撮影のときだけカメラ経由の描画に切り替える
            var hud = Object.FindAnyObjectByType<Mocer.Hud.TelemetryHUD>();
            Assert.IsNotNull(hud, "シーンにHUDがある");
            Assert.IsNotNull(hud.Canvas, "HUDの画面部品が作られている");
            car.command = new DriverCommand { throttle = 0.6f, steer = 0.3f };
            yield return new WaitForSeconds(0.3f);

            // 左右の前輪の角度（アッカーマン）: 右に切ると、右前輪（内側）がハンドルの角度、
            // 左前輪（外側）はアッカーマン率に合った角度になる（率 0 なら左右同じ）
            Debug.Log($"[SCENARIO] シーンの車の前輪: アッカーマン率 {car.spec.steering.ackermann:0.00} " +
                      $"左前 {car.WheelSteerAngleDeg(0):0.00}° 右前 {car.WheelSteerAngleDeg(1):0.00}°");
            Assert.AreEqual(car.SteerAngleDeg, car.WheelSteerAngleDeg(1), 0.001f, "右に切ると、内側の右前輪がハンドルの角度");
            float expectedOuter = VehicleController.OuterSteerAngleDeg(car.SteerAngleDeg, car.spec.front.track,
                car.spec.body.wheelbase, car.spec.steering.ackermann);
            Assert.AreEqual(expectedOuter, car.WheelSteerAngleDeg(0), 0.001f, "外側の左前輪は、アッカーマン率に合った角度");

            hud.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
            hud.Canvas.worldCamera = Camera.main;
            hud.Canvas.planeDistance = 0.5f;
            hud.Refresh();
            Canvas.ForceUpdateCanvases();
            yield return null;
            SaveCameraImage(Camera.main, "Logs/preview_play.png");

            // 後に続くテストの邪魔にならないよう、シーンの中身を片付ける
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                Object.Destroy(root);
            yield return null;
        }

        [UnityTest]
        public IEnumerator テスト広場で天候を切り替えると_車と見た目に反映される()
        {
            yield return SceneManager.LoadSceneAsync("SkidPad", LoadSceneMode.Single);
            yield return null;

            var weather = Object.FindAnyObjectByType<Mocer.Environment.WeatherSystem>();
            var car = Object.FindAnyObjectByType<VehicleController>();
            var hud = Object.FindAnyObjectByType<Mocer.Hud.TelemetryHUD>();
            Assert.IsNotNull(weather, "シーンに天候システムがある");
            car.GetComponent<PlayerDriverInput>().enabled = false;

            // 天気ごとに、走りながら画面を撮る（Logs/weather_*.png）
            string[] names = { "sunny", "cloudy", "lightrain", "heavyrain", "fog", "night" };
            for (int i = 0; i < names.Length; i++)
            {
                weather.SetWeather(i, instant: true);
                car.command = new DriverCommand { throttle = 0.7f, steer = 0.15f };
                yield return new WaitForSeconds(1.5f); // 雨粒が降りてくるまで待つ

                var settings = weather.Current;
                Assert.AreEqual(weather.Surface.wetness, car.trackWetness, 1e-4f, "路面の濡れが車に渡っている");
                Assert.AreEqual(weather.Surface.waterDepthMm, car.waterDepthMm, 1e-4f, "水の深さが車に渡っている");
                Assert.AreEqual(settings.ambientTemperature, car.ambientTemperature, 1e-4f, "気温が車に渡っている");
                bool lightsOn = car.headlights.Length > 0 && car.headlights[0].enabled;
                Debug.Log($"[SCENARIO] 天候 {settings.name}: 濡れ{weather.Surface.wetness * 100f:0}% 水深{weather.Surface.waterDepthMm:0.0}mm 雨粒{weather.GetComponentInChildren<ParticleSystem>().particleCount}個 ヘッドライト{(lightsOn ? "点灯" : "消灯")} 霧{RenderSettings.fogDensity:0.000} 速度{car.SpeedKmh:0}km/h");

                if (names[i] == "heavyrain")
                {
                    Assert.Greater(car.waterDepthMm, 2f, "大雨では水がたまっている");
                    Assert.Greater(weather.GetComponentInChildren<ParticleSystem>().particleCount, 1000, "雨粒が降っている");
                    Assert.IsTrue(lightsOn, "大雨ではヘッドライトが点く");
                }
                if (names[i] == "sunny")
                {
                    Assert.AreEqual(0f, car.trackWetness, 1e-4f);
                    Assert.IsFalse(lightsOn, "晴れの昼はヘッドライトを点けない");
                }
                if (names[i] == "night") Assert.IsTrue(lightsOn, "夜はヘッドライトが点く");

                hud.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
                hud.Canvas.worldCamera = Camera.main;
                hud.Canvas.planeDistance = 0.5f;
                hud.Refresh();
                Canvas.ForceUpdateCanvases();
                yield return null;
                SaveCameraImage(Camera.main, $"Logs/weather_{names[i]}.png");
                // 横幅の狭い画面（以前いただいたスクリーンショットと同じ 2000×1584）でも撮って、重なりを確かめる
                if (names[i] == "heavyrain") SaveCameraImage(Camera.main, "Logs/weather_heavyrain_tall.png", 2000, 1584);
                hud.Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            }

            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                Object.Destroy(root);
            yield return null;
        }

        static void SaveCameraImage(Camera cam, string path, int width = 1280, int height = 720)
        {
            var target = new RenderTexture(width, height, 24);
            RenderTexture previous = cam.targetTexture;
            cam.targetTexture = target;
            Canvas.ForceUpdateCanvases(); // 画面サイズに合わせてHUDの配置を計算し直す
            // 1枚目は照明の準備が終わっておらず白飛びすることがあるので、数回描いてから保存する
            for (int i = 0; i < 3; i++) cam.Render();
            RenderTexture.active = target;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            cam.targetTexture = previous;
            System.IO.Directory.CreateDirectory("Logs");
            System.IO.File.WriteAllBytes(path, image.EncodeToPNG());
            Object.Destroy(image);
            target.Release();
        }
    }
}
