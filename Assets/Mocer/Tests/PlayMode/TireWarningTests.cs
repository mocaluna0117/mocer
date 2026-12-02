using System.Collections;
using NUnit.Framework;
using Mocer.Controls;
using Mocer.Hud;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Mocer.Tests
{
    /// <summary>
    /// タイヤが交換どきのときに、画面で気づけることを確かめる。
    /// （2026-12-02: 後輪を使い切ったまま走っていて、「スピンしやすい」「ドリフト補助が入でも切でも同じ」と感じていた。
    ///  左下のタイヤ欄の「残り 0%」だけでは気づけなかった）
    /// </summary>
    public class TireWarningTests
    {
        [SetUp]
        public void SetUp() => TestProfileIsolation.ClearSave();

        [TearDown]
        public void TearDown() => TestProfileIsolation.ClearSave();

        /// <summary>HUD の文字を全部つなげたもの（どの欄に出ているかは問わない）。</summary>
        static string AllHudText(TelemetryHUD hud)
        {
            var sb = new System.Text.StringBuilder();
            foreach (Text t in hud.Canvas.GetComponentsInChildren<Text>(true)) sb.AppendLine(t.text);
            return sb.ToString();
        }

        [UnityTest]
        public IEnumerator 後輪がすり減ったら_交換をすすめて_ドリフト補助はお休みと出す()
        {
            yield return SceneManager.LoadSceneAsync("SkidPad", LoadSceneMode.Single);
            yield return null;
            var car = Object.FindAnyObjectByType<VehicleController>();
            var input = car.GetComponent<PlayerDriverInput>();
            var hud = Object.FindAnyObjectByType<TelemetryHUD>();
            Assert.IsTrue(input.DriftAssist, "テスト用のセーブでは、ドリフト補助は入");

            // 新品のタイヤ: いつもの表示
            yield return new WaitForSeconds(0.3f);
            hud.Refresh();
            string fresh = AllHudText(hud);

            // 後輪を使い切った状態にする（ユーザーのセーブと同じ。前は 7 割減り）
            GameMessages.Post("", 0f);
            car.tires[0].wear = 0.7f;
            car.tires[1].wear = 0.7f;
            car.tires[2].wear = 1f;
            car.tires[3].wear = 1f;
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate(); // 補助がグリップの落ち具合を読み直す
            hud.Refresh();
            string worn = AllHudText(hud);
            string message = GameMessages.Visible ? GameMessages.Text : "";
            float lowGrip = input.Assist.LowGrip;

            // 見た目の確認用に1枚撮る（Logs/tire_warning.png）。HUD はふだんカメラを通さずに重ねて描くので、撮るときだけ切り替える
            hud.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
            hud.Canvas.worldCamera = Camera.main;
            hud.Canvas.planeDistance = 0.5f;
            hud.Refresh();
            Canvas.ForceUpdateCanvases();
            yield return null;
            SkidPadSceneTestsCapture.Save(Camera.main, "Logs/tire_warning.png", 1600, 900);
            hud.Canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            // 新品に替えると、元の表示に戻る
            car.FitNewTires();
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            hud.Refresh();
            string replaced = AllHudText(hud);
            Debug.Log($"[SCENARIO] タイヤの交換どきの表示: グリップの落ち具合 {lowGrip:0.00} / お知らせ「{message}」\n" +
                      $"--- 新品\n{fresh}\n--- 使い切り\n{worn}\n--- 交換後\n{replaced}");
            yield return null;
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
            yield return null;

            StringAssert.Contains("ドリフト補助 入", fresh, "新品なら、ドリフト補助は「入」と出る");
            StringAssert.DoesNotContain("タイヤ残り", fresh, "新品なら、交換はすすめない");

            Assert.GreaterOrEqual(lowGrip, 0.99f, "使い切った後輪は、補助から見てもグリップが大きく落ちている");
            StringAssert.Contains("ドリフト補助 お休み", worn, "使い切った後輪では、ドリフト補助がお休みしていると出す");
            StringAssert.Contains("タイヤ残り 0%", worn, "所持金の欄で、タイヤの残りと交換をすすめる");
            StringAssert.Contains("後ろのタイヤが残り 0%", message, "画面の上のお知らせでも知らせる");
            StringAssert.Contains("グリップ -35%", message, "どれだけ滑りやすいか（使い切るとグリップ 65%）も出す");

            StringAssert.Contains("ドリフト補助 入", replaced, "新品に替えると、ドリフト補助は「入」に戻る");
            StringAssert.DoesNotContain("タイヤ残り", replaced, "新品に替えると、交換のすすめは消える");
        }
    }
}
