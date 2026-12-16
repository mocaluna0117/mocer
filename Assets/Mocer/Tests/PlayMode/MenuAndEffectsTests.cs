using System.Collections;
using NUnit.Framework;
using Mocer.Audio;
using Mocer.Controls;
using Mocer.Core;
using Mocer.Effects;
using Mocer.Environment;
using Mocer.Hud;
using Mocer.Save;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Mocer.Tests
{
    /// <summary>タイトル画面・設定・一時停止メニュー・タイヤの煙とスキッド痕・車の音を確かめる。</summary>
    public class MenuAndEffectsTests
    {
        Keyboard keyboard;
        InputSettings previousSettings, testSettings;

        [SetUp]
        public void SetUp()
        {
            TestProfileIsolation.ClearSave();
            // テスト実行中はゲーム画面にフォーカスが無いので、フォーカスが無くても入力を受け取る設定にする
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
            GamePause.Set(false);
            Time.timeScale = 1f;
            AudioListener.volume = 0f; // テスト中は音を出さない
            TestProfileIsolation.ClearSave();
        }

        IEnumerator Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            yield return null;
        }

        static Button FindButton(string label)
        {
            foreach (Button b in Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
            {
                Text t = b.GetComponentInChildren<Text>();
                if (t != null && t.text.StartsWith(label)) return b;
            }
            return null;
        }

        static void Capture(Canvas canvas, string path)
        {
            RenderMode mode = canvas.renderMode;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = Camera.main;
            canvas.planeDistance = 0.5f;
            Canvas.ForceUpdateCanvases();
            SkidPadSceneTestsCapture.Save(Camera.main, path, 1280, 720);
            canvas.renderMode = mode;
        }

        [UnityTest]
        public IEnumerator タイトルで設定を変えてセーブされ_フリー走行でガレージへ進む()
        {
            yield return SceneManager.LoadSceneAsync("Title", LoadSceneMode.Single);
            yield return null;
            var title = Object.FindAnyObjectByType<TitleMenu>();
            Assert.IsNotNull(title, "タイトルの画面がある");
            Assert.IsNotNull(title.car, "車を飾っている");
            Assert.IsTrue(CarFactory.HasVisuals(title.car));
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            Assert.IsNotNull(selected, "キーボード・ゲームパッドで選べるよう、最初からボタンが選ばれている");
            Assert.AreEqual("ストーリー（はじめから）", selected.GetComponentInChildren<Text>().text, "最初はストーリーのボタンを選んでいる");
            Assert.IsTrue(FindButton("フリー走行").interactable, "車を持っているセーブなら、フリー走行もできる");
            Capture(title.Canvas, "Logs/title.png");

            FindButton("設定").onClick.Invoke();
            Assert.IsTrue(title.Settings.Visible, "設定の画面が開く");
            Slider volume = title.Settings.Root.GetComponentInChildren<Slider>();
            Assert.AreEqual(0.6f, volume.value, 1e-4f, "音量の初期値は 60%");
            volume.value = 0.3f;
            Assert.AreEqual(0.3f, GameProfile.Current.masterVolume, 1e-4f, "音量がセーブの値に入る");
            Assert.AreEqual(0f, AudioListener.volume, 1e-4f, "テスト中は音量の設定を変えても音は出さない");

            string before = KeyboardLayouts.Find(GameProfile.Current.keyboardLayout).id;
            FindButton(KeyboardLayouts.Find(before).displayName).onClick.Invoke();
            Assert.AreNotEqual(before, KeyboardLayouts.Find(GameProfile.Current.keyboardLayout).id, "キー配置が次のものに変わる");
            Assert.IsTrue(GameProfile.Current.driftAssist);
            FindButton("入（おすすめ）").onClick.Invoke();
            Assert.IsFalse(GameProfile.Current.driftAssist, "ドリフト補助を切れる");
            yield return null;
            Capture(title.Canvas, "Logs/title_settings.png");

            FindButton("戻る").onClick.Invoke();
            Assert.IsFalse(title.Settings.Visible, "戻るで閉じる");
            Assert.AreEqual("設定", EventSystem.current.currentSelectedGameObject.GetComponentInChildren<Text>().text, "閉じたら「設定」のボタンに戻る");
            GameProfile.Reload();
            Assert.AreEqual(0.3f, GameProfile.Current.masterVolume, 1e-4f, "閉じたときにセーブされている");
            Assert.IsFalse(GameProfile.Current.driftAssist);

            FindButton("フリー走行").onClick.Invoke();
            yield return null;
            yield return null;
            Assert.AreEqual("Garage", SceneManager.GetActiveScene().name, "フリー走行でガレージへ");
        }

        [UnityTest]
        public IEnumerator タイトルからクレジットを開いて_キーで読み進め_Escで閉じる()
        {
            keyboard = InputSystem.AddDevice<Keyboard>();
            keyboard.MakeCurrent();
            yield return SceneManager.LoadSceneAsync("Title", LoadSceneMode.Single);
            yield return null;
            var title = Object.FindAnyObjectByType<TitleMenu>();
            Assert.IsNotNull(title.Credits, "クレジットの画面を作ってある");
            Assert.IsFalse(title.Credits.Visible, "最初は閉じている");

            // メニューのボタンは、メニューの枠からはみ出さない（5 つに増やして詰めたため）
            RectTransform menuRect = (RectTransform)FindButton("終了").transform.parent;
            foreach (Button b in menuRect.GetComponentsInChildren<Button>())
            {
                var r = (RectTransform)b.transform;
                Assert.LessOrEqual(-r.anchoredPosition.y + r.sizeDelta.y, menuRect.sizeDelta.y, $"「{b.GetComponentInChildren<Text>().text}」がメニューの枠に収まる");
            }

            FindButton("クレジット").onClick.Invoke();
            yield return null;
            CreditsPanel credits = title.Credits;
            Assert.IsTrue(credits.Visible, "クレジットの画面が開く");
            Assert.AreEqual("戻る", EventSystem.current.currentSelectedGameObject.GetComponentInChildren<Text>().text, "「戻る」が選ばれている");

            // 載せる素材の名前・著作権の行・ライセンスの全文が出ている
            string all = credits.AllText;
            foreach (CreditsPanel.Entry e in CreditsPanel.Entries)
            {
                StringAssert.Contains(e.title, all);
                foreach (string line in e.copyright.Split('\n')) StringAssert.Contains(line, all);
            }
            StringAssert.Contains("SIL OPEN FONT LICENSE Version 1.1", all, "SIL OFL の全文");
            StringAssert.Contains("THE SOFTWARE IS PROVIDED \"AS IS\"", all, "MIT ライセンスの全文");
            StringAssert.DoesNotContain("見つかりません", all, "全文のファイルが全部読めている");

            // 字はゲームに入れたフォント。1 つの Text が長すぎて描けなくならない
            var bundled = new[] { GameFonts.BodyName, GameFonts.BodyBoldName, GameFonts.HeadingName };
            foreach (Text t in credits.Root.GetComponentsInChildren<Text>(true))
            {
                Assert.Contains(t.font != null ? t.font.name : "(なし)", bundled, $"「{t.text}」の字");
                Assert.Less(t.text.Length, CreditsPanel.MaxCharsPerText);
            }
            Assert.Greater(credits.MaxScroll, 1000f, "全文は長いので、読み進める必要がある");
            Capture(title.Canvas, "Logs/title_credits.png");

            // ↓を押し続けると読み進める（「戻る」の選択は動かない）
            yield return Press(Key.DownArrow);
            for (int i = 0; i < 20; i++) yield return null;
            yield return Press();
            Assert.Greater(credits.ScrollY, 0f, "↓で下へ読み進める");
            Assert.AreEqual("戻る", EventSystem.current.currentSelectedGameObject.GetComponentInChildren<Text>().text, "↓で選択が動かない");
            float afterDown = credits.ScrollY;
            yield return Press(Key.UpArrow);
            for (int i = 0; i < 3; i++) yield return null;
            yield return Press();
            Assert.Less(credits.ScrollY, afterDown, "↑で上へ戻る");

            // End でいちばん下（ライセンスの全文の最後）。Home でいちばん上
            yield return Press(Key.End);
            yield return Press();
            Assert.AreEqual(credits.MaxScroll, credits.ScrollY, 0.5f, "End でいちばん下");
            Capture(title.Canvas, "Logs/title_credits_end.png");
            yield return Press(Key.Home);
            yield return Press();
            Assert.AreEqual(0f, credits.ScrollY, 0.5f, "Home でいちばん上");

            // Esc で閉じて、メニューの「クレジット」に戻る
            yield return Press(Key.Escape);
            yield return Press();
            Assert.IsFalse(credits.Visible, "Esc で閉じる");
            Assert.AreEqual("クレジット", EventSystem.current.currentSelectedGameObject.GetComponentInChildren<Text>().text, "閉じたら「クレジット」のボタンに戻る");
        }

        [UnityTest]
        public IEnumerator Escで一時停止すると車もキーも止まり_Enterで続けてもやり直しにならない()
        {
            keyboard = InputSystem.AddDevice<Keyboard>();
            keyboard.MakeCurrent();
            yield return SceneManager.LoadSceneAsync("Touge", LoadSceneMode.Single);
            yield return null;
            yield return null;
            var input = Object.FindAnyObjectByType<PlayerDriverInput>();
            var car = input.GetComponent<VehicleController>();
            var menu = Object.FindAnyObjectByType<PauseMenu>();
            Assert.IsNotNull(menu, "コースには一時停止メニューがある");
            Assert.IsFalse(menu.IsOpen);

            // 少し走る
            Vector3 start = car.Body.position;
            yield return Press(Key.W);
            yield return new WaitForSeconds(2f);
            Assert.Greater(Vector3.Distance(start, car.Body.position), 5f, "走り出している");

            // Esc で一時停止
            yield return Press(Key.W, Key.Escape);
            yield return Press(Key.W);
            Assert.IsTrue(menu.IsOpen, "Esc でメニューが開く");
            Assert.AreEqual(0f, Time.timeScale, "時間が止まる");
            Assert.AreEqual("続ける", EventSystem.current.currentSelectedGameObject.GetComponentInChildren<Text>().text, "「続ける」が選ばれている");
            Capture(menu.Canvas, "Logs/pause_menu.png");

            Vector3 paused = car.Body.position;
            int gear = car.Powertrain.Gear;
            bool auto = car.Powertrain.AutoShift;
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Press(Key.W, Key.M); // AT・MT切替のキー
            yield return Press(Key.W);
            Assert.Less(Vector3.Distance(paused, car.Body.position), 0.01f, "止めている間は車が動かない");
            Assert.AreEqual(auto, car.Powertrain.AutoShift, "止めている間は運転のキーが効かない");
            Assert.AreEqual(gear, car.Powertrain.Gear);

            // W を押したまま開いても、選択は「続ける」から動かない（W はメニューの上移動にも使われるため）
            yield return new WaitForSecondsRealtime(0.8f);
            Assert.AreEqual("続ける", EventSystem.current.currentSelectedGameObject.GetComponentInChildren<Text>().text, "押しっぱなしの W で選択が動かない");

            // キーを離してから Enter で「続ける」。同じ Enter でコースのやり直し（スタートへ戻る）にならないこと
            yield return Press();
            yield return Press(Key.Enter);
            yield return Press();
            yield return null;
            Assert.IsFalse(menu.IsOpen, "Enter で続ける");
            Assert.AreEqual(1f, Time.timeScale, "時間が動き出す");
            Assert.Less(Vector3.Distance(paused, car.Body.position), 3f, "スタートに戻されていない（やり直しになっていない）");

            // もう一度開いて、やり直す → スタートへ
            menu.Open();
            FindButton("やり直す").onClick.Invoke();
            yield return null;
            yield return new WaitForFixedUpdate();
            Assert.IsFalse(menu.IsOpen);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.Less(Vector3.Distance(start, car.Body.position), 3f, "やり直すとスタートへ戻る");

            // 設定を開いて Esc で閉じる → メニューに戻る。タイトルへ
            menu.Open();
            FindButton("設定").onClick.Invoke();
            Assert.IsTrue(menu.Settings.Visible);
            yield return Press(Key.Escape);
            yield return Press();
            Assert.IsFalse(menu.Settings.Visible, "Esc で設定を閉じる");
            Assert.IsTrue(menu.IsOpen, "メニューは開いたまま");
            FindButton("タイトルへ").onClick.Invoke();
            yield return null;
            yield return null;
            Assert.AreEqual("Title", SceneManager.GetActiveScene().name);
            Assert.IsFalse(GamePause.IsPaused, "タイトルに戻ったら一時停止は解けている");
            Assert.AreEqual(1f, Time.timeScale);
        }

        [UnityTest]
        public IEnumerator タイヤを滑らせると煙とスキッド痕が出て_濡れた路面では煙が少ない_音も回転数に合わせて鳴る()
        {
            yield return SceneManager.LoadSceneAsync("SkidPad", LoadSceneMode.Single);
            yield return null;
            yield return null;
            var input = Object.FindAnyObjectByType<PlayerDriverInput>();
            var car = input.GetComponent<VehicleController>();
            input.enabled = false;
            car.aids.tcs = false;
            var weather = Object.FindAnyObjectByType<WeatherSystem>();
            var effects = Object.FindAnyObjectByType<CarEffects>();
            Assert.IsNotNull(effects, "煙とスキッド痕の仕組みがある");
            var fx = car.GetComponentInChildren<TireEffects>();
            Assert.IsNotNull(fx, "プレイヤーの車に煙の仕組みが付いている");
            var sound = car.GetComponentInChildren<CarAudio>();
            Assert.IsNotNull(sound, "プレイヤーの車に音の仕組みが付いている");
            Assert.IsTrue(sound.isPlayer);

            // 60km/h くらいまで加速 → サイドブレーキを一瞬引いてハンドルを切り、アクセル全開で横に滑らせる
            IEnumerator Slide(System.Action<int, int, float, float> done)
            {
                car.ResetInPlace();
                car.command = DriverCommand.Stop(car.ForwardSpeed);
                yield return new WaitForSeconds(0.5f);
                for (float t = 0f; t < 4f && car.SpeedKmh < 60f; t += Time.deltaTime)
                {
                    car.command = new DriverCommand { throttle = 1f };
                    yield return null;
                }
                int emitted = fx.Emitted, marks = effects.Marks.Count;
                float peak = 0f, rpm = 0f;
                for (float t = 0f; t < 2f; t += Time.deltaTime)
                {
                    car.command = t < 0.4f ? new DriverCommand { steer = 1f, handbrake = 1f }
                                           : new DriverCommand { steer = 1f, throttle = 1f };
                    peak = Mathf.Max(peak, fx.SmokeLevel);
                    rpm = Mathf.Max(rpm, sound.Synth.rpm);
                    yield return null;
                }
                done(fx.Emitted - emitted, effects.Marks.Count - marks, peak, rpm);
            }

            weather.SetWeather(0, instant: true);
            int dryEmitted = 0, dryMarks = 0; float dryPeak = 0f, dryRpm = 0f;
            yield return Slide((e, m, p, r) => { dryEmitted = e; dryMarks = m; dryPeak = p; dryRpm = r; });
            SkidPadSceneTestsCapture.Save(Camera.main, "Logs/tire_smoke.png", 1280, 720);

            weather.SetWeather(3, instant: true); // 大雨
            yield return null;
            int wetEmitted = 0, wetMarks = 0; float wetPeak = 0f, wetRpm = 0f;
            yield return Slide((e, m, p, r) => { wetEmitted = e; wetMarks = m; wetPeak = p; wetRpm = r; });
            Debug.Log($"[EFFECTS] 乾いた路面: 煙{dryEmitted}粒 濃さ{dryPeak:0.00} 跡{dryMarks}本 回転{dryRpm:0}rpm / 大雨: 煙{wetEmitted}粒 濃さ{wetPeak:0.00} 跡{wetMarks}本 回転{wetRpm:0}rpm / 音を作ったサンプル数 {sound.Synth.SamplesRendered}");

            Assert.Greater(dryEmitted, 20, "乾いた路面で横滑りさせると煙が出る");
            Assert.Less(dryEmitted, 4 * 60 * 2 + 50, "煙の粒の数は画面の更新回数によらない（4輪×1秒60粒×2秒まで）");
            Assert.Greater(dryMarks, 3, "スキッド痕が付く");
            Assert.Greater(dryPeak, 0.2f);
            Assert.Less(wetPeak, dryPeak * 0.5f, "濡れた路面では煙がずっと薄い");
            Assert.Greater(dryRpm, 3000f, "エンジン音の回転数が、実際の回転数に合わせて上がる");
            Assert.AreEqual(0f, sound.Synth.volume, "テスト中は車の音を鳴らさない（スピーカーから音が出ない）");

            // 滑っている最中に、やり直し・リセットのように瞬間移動しても、前の場所から線を引かない
            weather.SetWeather(0, instant: true);
            car.ResetInPlace();
            for (float t = 0f; t < 4f && car.SpeedKmh < 60f; t += Time.deltaTime)
            {
                car.command = new DriverCommand { throttle = 1f };
                yield return null;
            }
            for (float t = 0f; t < 1f; t += Time.deltaTime)
            {
                car.command = t < 0.4f ? new DriverCommand { steer = 1f, handbrake = 1f } : new DriverCommand { steer = 1f, throttle = 1f };
                yield return null;
            }
            Vector3 jumpTo = car.Body.position + Vector3.right * 30f;
            Vector3 velocity = car.Body.linearVelocity;
            car.Teleport(jumpTo, car.Body.rotation);
            car.Body.linearVelocity = velocity; // 滑ったまま移ったことにする（いちばん線を引きやすい条件）
            for (float t = 0f; t < 0.5f; t += Time.deltaTime)
            {
                car.command = new DriverCommand { steer = 1f, throttle = 1f };
                yield return null;
            }
            Debug.Log($"[EFFECTS] 瞬間移動のあと: いちばん長い跡 {effects.Marks.LongestMark:0.0}m");
            Assert.Less(effects.Marks.LongestMark, 5f, "瞬間移動の前後をつなぐ長い跡を引かない");
            weather.SetWeather(0, instant: true);
        }
    }
}
