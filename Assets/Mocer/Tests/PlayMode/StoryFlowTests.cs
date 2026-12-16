using System.Collections;
using System.IO;
using NUnit.Framework;
using Mocer.Controls;
using Mocer.Core;
using Mocer.Hud;
using Mocer.Race;
using Mocer.Save;
using Mocer.Story;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mocer.Tests
{
    /// <summary>ストーリーの序章: タイトルから最後まで進む・夜の駐車場の目標・霧坂で後ろの車に抜かれる、を確かめる。</summary>
    public class StoryFlowTests
    {
        [SetUp]
        public void SetUp()
        {
            TestProfileIsolation.ClearSave();
            DeleteBackups();
            StoryDirector.AutoSkipTalk = false;
            StoryDirector.AutoFinishDrive = false;
            StoryDirector.AutoChooseCar = null;
        }

        [TearDown]
        public void TearDown()
        {
            if (StoryDirector.Current != null) Object.Destroy(StoryDirector.Current.gameObject);
            StoryDirector.AutoSkipTalk = false;
            StoryDirector.AutoFinishDrive = false;
            StoryDirector.AutoChooseCar = null;
            GamePause.Set(false);
            Time.timeScale = 1f;
            AudioListener.volume = 0f; // テスト中は音を出さない
            TestProfileIsolation.ClearSave();
            DeleteBackups();
        }

        /// <summary>ストーリーを始めたときに残した、前のセーブのファイル（テスト用の一時フォルダ）を消す。</summary>
        static void DeleteBackups()
        {
            string dir = Path.GetDirectoryName(TestProfileIsolation.TestSavePath);
            if (!Directory.Exists(dir)) return;
            foreach (string f in Directory.GetFiles(dir, "save_before_story*.json")) File.Delete(f);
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

        static IEnumerator WaitUntil(System.Func<bool> done, float seconds, string what)
        {
            float t = 0f;
            while (!done() && t < seconds)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.IsTrue(done(), what);
        }

        [UnityTest]
        public IEnumerator 会話の絵_話す人の絵を出し_話していない人は暗く_絵の無い人は影絵()
        {
            var camGo = new GameObject("TestCamera");
            Camera cam = camGo.AddComponent<Camera>();
            camGo.tag = "MainCamera";
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            StoryScript s = StoryScript.Parse(
                "== 試し\n@場所 夜の埠頭\n" +
                "透: はじめまして。\n" +
                "灯(笑): 君、理屈で走るんだって？\n" +
                "戸川: 行くぞ。\n");
            ConversationView view = ConversationView.Show(s.Get("試し"));
            try
            {
                yield return null;
                bool hasPortraits = StoryStyle.Portrait("灯", "") != null;
                SilhouetteTint left = view.Person(true);
                Assert.IsNotNull(left, "透は左に出る");
                Assert.AreEqual(StoryStyle.Portrait("透", "") != null, left.HasPortrait, "透の会話の絵があれば絵、無ければ影絵");

                view.Advance(); // 灯(笑)
                yield return null;
                SilhouetteTint right = view.Person(false);
                Assert.IsNotNull(right, "灯は右に出る");
                Assert.AreEqual(hasPortraits, right.HasPortrait);
                if (hasPortraits)
                {
                    Assert.AreSame(StoryStyle.Portrait("灯", "笑"), right.portrait.sprite, "表情の絵");
                    Assert.Less(left.portrait.color.r, 0.8f, "話していない人（透）は暗い");
                    Assert.AreEqual(1f, right.portrait.color.r, 1e-3f, "話している人は明るい");
                }
                for (int i = 0; i < 30; i++) yield return null; // 文字を出し切る
                Capture(view.GetComponentInChildren<Canvas>(), "Logs/story_portraits.png");

                view.Advance(); // 戸川（会話の絵の無い人）
                yield return null;
                Assert.IsFalse(view.Person(false).HasPortrait, "会話の絵の無い人は影絵");
            }
            finally
            {
                Object.Destroy(view.gameObject);
                Object.Destroy(camGo);
            }
        }

        [UnityTest]
        public IEnumerator 開発用の途中からで_一章の大門の勝負から始められる()
        {
            yield return SceneManager.LoadSceneAsync("Title", LoadSceneMode.Single);
            yield return null;
            var title = Object.FindAnyObjectByType<TitleMenu>();
            Assert.IsNotNull(title.Jump, "エディタでは「開発: 途中から」がある");
            title.OpenJump();
            yield return null;
            Assert.IsTrue(title.Jump.Visible);
            Assert.AreEqual(1, title.Jump.Chapter, "はじめは 1 章の一覧");
            title.Jump.NextCar();
            Assert.AreEqual(StoryLogic.StarterCars()[1].id, title.Jump.Car.id, "押すと車が替わる");
            Capture(title.Canvas, "Logs/story_jump.png");
            int daimon1 = System.Array.FindIndex(StoryChapters.Chapter1, x => x.battle == StoryChapters.Daimon1);
            title.Jump.StartFrom(daimon1);
            yield return WaitUntil(() => StoryDirector.Current != null && StoryDirector.Current.Battle != null, 20f, "大門の峠バトルが始まる");
            Assert.AreEqual("大門", StoryDirector.Current.Battle.Spec.opponent);
            Assert.AreEqual(StoryLogic.StarterCars()[1].id, GameProfile.Current.currentCar, "選んだ車に乗っている");
        }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator タイトルから序章を始めて最後まで進むと_車を選んでタイトルへ戻る()
        {
            // 前のセーブ（お金と車がある）
            GameProfile.Current.money = 77777;
            GameProfile.Current.currentCar = "hibari";
            GameProfile.Save();

            yield return SceneManager.LoadSceneAsync("Title", LoadSceneMode.Single);
            yield return null;
            var title = Object.FindAnyObjectByType<TitleMenu>();
            title.OnStory();
            Assert.IsTrue(title.ConfirmVisible, "はじめから始めるときは、確かめの枠が出る");
            title.BeginNewStory();
            StoryDirector director = StoryDirector.Current;
            Assert.IsNotNull(director, "ストーリーが始まる");
            string backup = Path.Combine(Path.GetDirectoryName(TestProfileIsolation.TestSavePath), StoryLogic.BackupFileName);
            Assert.IsTrue(File.Exists(backup), "前のセーブを残している");
            Assert.AreEqual(77777, SaveSystem.Load(backup).money);

            // 1 つめの会話（章の名前のあと）を撮る
            yield return WaitUntil(() => director.Conversation != null, 10f, "会話の画面が出る");
            yield return new WaitForSecondsRealtime(3.5f);
            Assert.IsNotNull(director.Conversation.CurrentLine, "台詞を出している");
            Capture(director.Conversation.GetComponentInChildren<Canvas>(), "Logs/story_talk.png");

            // 会話と走る出来事を飛ばして、車選びまで進める
            StoryDirector.AutoSkipTalk = true;
            StoryDirector.AutoFinishDrive = true;
            yield return WaitUntil(() => director.Choice != null, 30f, "車選びの画面が出る");
            yield return null;
            yield return null;
            Assert.AreEqual(6, StoryLogic.StarterCars().Count);
            Assert.AreEqual("kazahana", director.Choice.Selected.id, "最初は安い車を選んでいる");
            Capture(director.Choice.GetComponentInChildren<Canvas>(), "Logs/story_choose.png");
            Assert.IsFalse(GameProfile.Current.HasCar, "まだ車を持っていない");

            StoryDirector.AutoChooseCar = "murakumo";
            // 序章のあとは、そのまま 1 章・2 章・3 章へ続く（走る出来事・峠バトル・ゼロヨン・サーキットの公式戦は、すぐに終えたことにする。借りを返す画面は返さずに進む）
            yield return WaitUntil(() => StoryDirector.Current == null, 150f, "序章と 1 章と 2 章と 3 章が終わる");
            yield return null;
            yield return null;
            Assert.AreEqual("Title", SceneManager.GetActiveScene().name, "終わったらタイトルへ戻る");

            PlayerProfile p = GameProfile.Current;
            Assert.AreEqual("murakumo", p.currentCar, "選んだ車に乗っている");
            Assert.AreEqual(CarCatalog.Find("murakumo").price, p.story.debt, "値段を鷲尾に借りている");
            Assert.AreEqual(0, p.money, "峠バトル・ゼロヨン・公式戦はすぐに終えたことにしたので、賞金も賭けのお金も動かない");
            Assert.AreEqual(3, p.story.chapter, "3 章まで進んだ");
            Assert.IsTrue(StoryChapters.Finished(p.story), "作ってある章（序章・1 章・2 章・3 章）を終えた");
            GameProfile.Reload();
            Assert.AreEqual("murakumo", GameProfile.Current.currentCar, "セーブされている");
        }

        [UnityTest]
        public IEnumerator 途中でタイトルへ戻ると_次はその出来事の最初から()
        {
            StoryLogic.StartNewStory();
            GameProfile.Current.story.step = 2; // 夜の駐車場
            GameProfile.Save();
            yield return SceneManager.LoadSceneAsync("Title", LoadSceneMode.Single);
            yield return null;
            StoryDirector director = StoryDirector.Begin();
            yield return WaitUntil(() => director.Drive != null, 15f, "駐車場で走る出来事が始まる");
            Assert.AreEqual("SkidPad", SceneManager.GetActiveScene().name);
            yield return null;

            var pause = Object.FindAnyObjectByType<PauseMenu>();
            Assert.IsNotNull(pause);
            pause.Open();
            Assert.IsFalse(FindButtonActive("ガレージへ"), "ストーリーの途中は、ガレージへのボタンが無い");
            pause.Resume();

            SceneManager.LoadScene("Title");
            yield return null;
            yield return null;
            Assert.IsNull(StoryDirector.Current, "タイトルへ戻ると、ストーリーは止まる");
            GameProfile.Reload();
            Assert.AreEqual(2, GameProfile.Current.story.step, "進みは、その出来事の最初のまま");
        }

        [UnityTest]
        public IEnumerator 会話の途中で_Escを2回押すとタイトルへ戻り_次はその会話の最初から()
        {
            StoryLogic.StartNewStory();
            GameProfile.Current.story.step = 0; // 序章の最初の会話
            GameProfile.Save();
            yield return SceneManager.LoadSceneAsync("Title", LoadSceneMode.Single);
            yield return null;
            StoryDirector director = StoryDirector.Begin();
            yield return WaitUntil(() => director.Conversation != null, 10f, "会話の画面が出る");

            // 1 回目: 「もう一度 Esc で…」を出すだけ。会話は続く
            director.PressQuit();
            Assert.IsTrue(director.QuitPromptVisible, "1 回目は確かめの文字を出す");
            yield return null;
            Assert.IsNotNull(StoryDirector.Current, "1 回目では戻らない");
            Assert.IsNotNull(director.Conversation, "会話は続いている");

            // しばらく押さなければ、文字は消える（うっかり押しても戻らない）
            yield return new WaitForSecondsRealtime(StoryDirector.QuitConfirmSeconds + 0.3f);
            Assert.IsFalse(director.QuitPromptVisible, "時間がたつと確かめの文字は消える");

            // 続けて 2 回押すとタイトルへ
            director.PressQuit();
            director.PressQuit();
            yield return WaitUntil(() => StoryDirector.Current == null, 5f, "ストーリーが止まる");
            yield return null;
            Assert.AreEqual("Title", SceneManager.GetActiveScene().name, "タイトルへ戻る");
            GameProfile.Reload();
            Assert.AreEqual(0, GameProfile.Current.story.step, "進みは、その会話の最初のまま");
        }

        static bool FindButtonActive(string label)
        {
            foreach (UnityEngine.UI.Button b in Object.FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None))
            {
                var t = b.GetComponentInChildren<UnityEngine.UI.Text>();
                if (t != null && t.text == label && b.gameObject.activeInHierarchy) return true;
            }
            return false;
        }

        [UnityTest]
        public IEnumerator 夜の駐車場_加速して止まるとドリフトの目標に進む()
        {
            StoryLogic.StartNewStory();
            GameProfile.Current.story.step = 2;
            GameProfile.Save();
            StoryDirector director = StoryDirector.Begin();
            yield return WaitUntil(() => director.Drive != null, 15f, "駐車場で走る出来事が始まる");
            yield return null;
            yield return null;
            StoryDrive drive = director.Drive;
            var input = Object.FindAnyObjectByType<PlayerDriverInput>();
            VehicleController car = input.GetComponent<VehicleController>();
            Assert.AreEqual(CarCatalog.StarterId, CarCatalog.Find(GameProfile.Current.currentCar).id, "借りた Kaze 200T で走る");
            Assert.AreEqual(0, drive.Phase);
            Capture(drive.GetComponentInChildren<Canvas>(), "Logs/story_parking.png");

            // 60km/h まで（助走を省いて、速さを直接入れる）
            input.inputLocked = true;
            for (int i = 0; i < 5 && drive.Phase == 0; i++)
            {
                car.Body.linearVelocity = car.transform.forward * (65f / 3.6f);
                yield return new WaitForFixedUpdate();
                yield return null;
            }
            Assert.AreEqual(1, drive.Phase, "60km/h を超えたら、止まる目標へ");

            // 止まる（操作を止めている間はブレーキがかかる）
            yield return WaitUntil(() => drive.Phase == 2, 15f, "止まったら、ドリフトの目標へ");
            input.inputLocked = false;
        }

        [UnityTest]
        public IEnumerator 夜の霧坂_終わり近くで後ろから来た車に抜かれ_ゴールで次へ進む()
        {
            StoryLogic.StartNewStory();
            GameProfile.Current.story.step = 3; // 霧坂
            GameProfile.Save();
            StoryDirector director = StoryDirector.Begin();
            yield return WaitUntil(() => director.Drive != null, 20f, "霧坂で走る出来事が始まる");
            Assert.AreEqual("Touge", SceneManager.GetActiveScene().name);
            yield return null;
            yield return null;
            StoryDrive drive = director.Drive;
            var session = Object.FindAnyObjectByType<CourseSession>();
            Assert.IsTrue(session.storyMode, "ストーリーの走りは賞金と記録を付けない");

            // 走行ラインの色の説明は、鷲尾の台詞ではなく、画面の「ガイド」の欄に出す（2026-12-07、ユーザーの指示）
            StringAssert.Contains("緑", drive.GuideText, "霧坂のはじめに、走行ラインの色の説明がガイドの欄に出る");
            Capture(drive.GetComponentInChildren<Canvas>(), "Logs/story_guide.png");
            RectTransform guide = null;
            foreach (RectTransform rt in drive.GetComponentsInChildren<RectTransform>())
                if (rt.name == "Guide") guide = rt;
            Assert.IsNotNull(guide);
            Debug.Log($"[SCENARIO] 霧坂のガイドの欄: 下端 {guide.anchoredPosition.y:0}・高さ {guide.sizeDelta.y:0}（画面の下から）「{drive.GuideText}」");
            Assert.Less(guide.anchoredPosition.y + guide.sizeDelta.y, 360f, "ガイドの欄は画面の下半分に収まり、道の先を隠さない");

            // 終わり近く（ゴールまでの 72%）に車を置いて止めておく
            var input = Object.FindAnyObjectByType<PlayerDriverInput>();
            VehicleController car = input.GetComponent<VehicleController>();
            TrackRuntime track = Object.FindAnyObjectByType<TrackRuntime>();
            float d = track.definition.startDistance + session.RunLength * 0.72f;
            TrackFrame f = track.Path.Evaluate(d);
            car.Teleport(f.position + f.up * 0.05f - f.right * 1.6f, f.Rotation); // 左に寄せて止まる
            input.inputLocked = true;
            yield return WaitUntil(() => drive.Rival != null, 5f, "後ろから車が来る");
            // 後ろから来る車は、御堂の車 Yogiri 280R（ユーザーの四面図 M1）。図のとおり、描いたスポイラーとカナードなどが出ている
            Assert.AreEqual("Yogiri 280R", drive.Rival.spec.displayName);
            Transform model = drive.Rival.transform.Find("Visual/Model");
            Assert.IsNotNull(model, "3D モデルで作る");
            Assert.IsTrue(model.Find("Wing_Duck").gameObject.activeSelf, "描いたスポイラー（段階 1）");
            Assert.IsFalse(model.Find("Wing_GT").gameObject.activeSelf, "GT ウイングは出さない");
            foreach (string part in CarFactory.FullAeroParts)
                Assert.IsTrue(model.Find(part).gameObject.activeSelf, $"描いた {part} も出す");
            yield return WaitUntil(() => drive.Overtaken, 40f, "後ろの車に抜かれる");
            Assert.Less(Vector3.Angle(drive.Rival.transform.up, Vector3.up), 60f, "抜いた車はひっくり返っていない");

            // ゴールの手前に置いて走らせ、ゴールしたら次の出来事へ
            long money = GameProfile.Current.money;
            input.inputLocked = false;
            float g = track.definition.startDistance + session.RunLength - 30f;
            TrackFrame gf = track.Path.Evaluate(g);
            car.Teleport(gf.position + gf.up * 0.05f, gf.Rotation);
            yield return new WaitForFixedUpdate();
            StoryDrive.LaunchAt(car, gf.forward, 50f);
            yield return WaitUntil(() => session.Result != null, 10f, "ゴールする");
            yield return WaitUntil(() => drive.Phase == 1, 2f, "ゴールで止める");
            Assert.AreEqual(money, GameProfile.Current.money, "賞金は入らない");
            Assert.IsNull(GameProfile.Current.FindRecord(session.CurrentEvent.id), "記録は付かない");
            StoryDirector.AutoSkipTalk = true;
            yield return WaitUntil(() => GameProfile.Current.story.step >= 4, 30f, "台詞を言い終えたら、次の出来事へ");
        }
    }
}
