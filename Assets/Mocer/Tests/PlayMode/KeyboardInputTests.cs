using System.Collections;
using NUnit.Framework;
using Mocer.Controls;
using Mocer.Save;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mocer.Tests
{
    /// <summary>
    /// 仮想のキーボードを使って、実際のキー入力がハンドル・ブレーキなどに届くかを確かめる。
    /// </summary>
    public class KeyboardInputTests
    {
        Keyboard keyboard;
        InputSettings previousSettings, testSettings;

        [SetUp]
        public void SetUp()
        {
            // テスト実行中はゲーム画面にフォーカスが無いので、そのままだとキー入力が届かない。
            // テストの間だけ「フォーカスが無くても入力を受け取る」設定にする（プロジェクトの設定ファイルは変えない）
            previousSettings = InputSystem.settings;
            testSettings = ScriptableObject.CreateInstance<InputSettings>();
            testSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            testSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = testSettings;
        }

        [TearDown]
        public void TearDown()
        {
            if (keyboard != null) InputSystem.RemoveDevice(keyboard);
            keyboard = null;
            InputSystem.settings = previousSettings;
            Object.Destroy(testSettings);
        }

        IEnumerator Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            yield return null; // 次のフレームの最初に、入力が処理される
        }

        [UnityTest]
        public IEnumerator Spaceでブレーキ_左Shiftでサイドブレーキ_Kで配置が切り替わってセーブされる()
        {
            if (System.IO.File.Exists(TestProfileIsolation.TestSavePath)) System.IO.File.Delete(TestProfileIsolation.TestSavePath);
            GameProfile.Reload();

            yield return SceneManager.LoadSceneAsync("SkidPad", LoadSceneMode.Single);
            yield return null;
            var car = Object.FindAnyObjectByType<VehicleController>();
            var input = car.GetComponent<PlayerDriverInput>();
            keyboard = InputSystem.AddDevice<Keyboard>();
            keyboard.MakeCurrent();
            yield return null;
            Assert.AreEqual(keyboard, Keyboard.current, "仮想キーボードが使われる");
            Assert.AreEqual("space_brake", input.Layout.id, "最初は Space=ブレーキ");

            // Space を押し続ける → ブレーキ（キーボードはじわっと踏み込むので少し待つ）
            yield return Press(Key.Space);
            yield return new WaitForSeconds(0.5f);
            float brakeSpace = car.command.brake, handbrakeSpace = car.command.handbrake;

            // ↓ はブレーキではない
            yield return Press(Key.DownArrow);
            yield return new WaitForSeconds(0.5f);
            float brakeDown = car.command.brake;

            // 左Shift → サイドブレーキ
            yield return Press(Key.LeftShift);
            yield return new WaitForSeconds(0.1f);
            float handbrakeShift = car.command.handbrake;

            // K → 次の配置（両手で分担）。S がブレーキになる
            yield return Press();
            yield return Press(Key.K);
            yield return Press();
            string layoutAfterK = input.Layout.id;
            yield return Press(Key.S);
            yield return new WaitForSeconds(0.5f);
            float brakeS = car.command.brake;
            yield return Press();

            GameProfile.Reload();
            string saved = GameProfile.Current.keyboardLayout;
            Debug.Log($"[SCENARIO] キー入力: Space→ブレーキ{brakeSpace:0.00} サイド{handbrakeSpace:0.00} / ↓→ブレーキ{brakeDown:0.00} / 左Shift→サイド{handbrakeShift:0.00} / K→{layoutAfterK}（セーブ: {saved}）/ S→ブレーキ{brakeS:0.00}");
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
            yield return null;

            Assert.Greater(brakeSpace, 0.9f, "Space でブレーキ");
            Assert.AreEqual(0f, handbrakeSpace, "Space はサイドブレーキではない");
            Assert.Less(brakeDown, 0.05f, "↓ はブレーキではない（Space=ブレーキの配置）");
            Assert.AreEqual(1f, handbrakeShift, "左Shift でサイドブレーキ");
            Assert.AreEqual("two_hands", layoutAfterK, "K で次の配置へ");
            Assert.AreEqual("two_hands", saved, "選んだ配置がセーブされる");
            Assert.Greater(brakeS, 0.9f, "両手で分担の配置では S でブレーキ");
        }
    }
}
