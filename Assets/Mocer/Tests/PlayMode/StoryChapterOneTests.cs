using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using Mocer.AI;
using Mocer.Controls;
using Mocer.Core;
using Mocer.Environment;
using Mocer.Race;
using Mocer.Save;
using Mocer.Story;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mocer.Tests
{
    /// <summary>
    /// ストーリーの 1 章: 峠バトルの相手（車・腕・天気・タイヤ）が決まりどおりに入るか、
    /// 相手の速さが「勝つべき勝負は勝てる・話の上で負ける勝負は勝てない」になっているかを確かめる。
    /// </summary>
    public class StoryChapterOneTests
    {
        const float Dt = 0.01f;
        SimulationMode previousMode;

        [SetUp]
        public void SetUp()
        {
            previousMode = Physics.simulationMode;
            TestProfileIsolation.ClearSave();
            StoryDirector.AutoSkipTalk = false;
            StoryDirector.AutoFinishDrive = false;
            StoryDirector.AutoChooseCar = null;
        }

        [TearDown]
        public void TearDown()
        {
            if (StoryDirector.Current != null) Object.Destroy(StoryDirector.Current.gameObject);
            StoryDirector.AutoSkipTalk = false;
            Physics.simulationMode = previousMode;
            GamePause.Set(false);
            Time.timeScale = 1f;
            AudioListener.volume = 0f; // テスト中は音を出さない
            TestProfileIsolation.ClearSave();
        }

        /// <summary>1 章の、その出来事から始める（自分の車は Kazahana 160）。</summary>
        static IEnumerator BeginAt(StoryBattleSpec spec)
        {
            PlayerProfile p = GameProfile.Current;
            p.story = new StoryState { started = true, chapter = 1, step = System.Array.FindIndex(StoryChapters.Chapter1, s => s.battle == spec) };
            Assert.GreaterOrEqual(p.story.step, 0, "1 章にその勝負がある");
            p.currentCar = ""; // テストのセーブには車があるので、いったん空にしてから選ぶ
            Assert.IsTrue(StoryLogic.ChooseCar(p, "kazahana"));
            GameProfile.Save();
            StoryDirector director = StoryDirector.Begin();
            float t = 0f;
            while ((director.Battle == null || director.Battle.Battle == null || director.Battle.Battle.State != TougeBattle.Phase.Countdown) && t < 20f)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.IsNotNull(director.Battle, "峠バトルのシーンに StoryBattle が付く");
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator 一章の峠バトル_相手の車と腕_天気_タイヤが決まりどおりに入る()
        {
            // 1 回目の御堂: Yogiri 280R・走り屋より上の腕・夜・新品のタイヤ
            yield return BeginAt(StoryChapters.Mido1);
            StoryBattle sb = StoryDirector.Current.Battle;
            TougeBattle b = sb.Battle;
            Assert.IsTrue(b.storyMode, "ストーリーの勝負（Tab で強さを変えられない・記録を付けない）");
            Assert.AreEqual("御堂（SS）", b.Skill.name, "画面に腕前の段階も出す");
            Assert.AreEqual(AISkill.Tier("SS").grip, b.Skill.grip, 1e-4f, "御堂はトップクラス（SS）");
            Assert.AreEqual(CarCatalog.Find(MidoCar.CarId).name, b.opponent.spec.displayName, "相手の車は Yogiri 280R");
            Assert.AreEqual(b.Skill.grip, b.opponent.GetComponent<AIDriver>().skill.grip, 1e-4f, "相手の AI に腕が入っている");
            WeatherSystem weather = Object.FindAnyObjectByType<WeatherSystem>();
            Assert.Greater(weather.Current.timeOfDay, 19f, "夜");
            Assert.AreEqual(0f, weather.Current.rain, 1e-3f, "雨ではない");
            foreach (TireState tire in b.player.tires) Assert.AreEqual(0f, tire.wear, 1e-4f, "鷲尾が新品のタイヤに替えた");
            Assert.AreEqual("kazahana", GameProfile.Current.currentCar);
            Object.Destroy(StoryDirector.Current.gameObject);
            yield return null;

            // 仁科: 夜の雨・Nowaki AWD
            yield return BeginAt(StoryChapters.Nishina);
            b = StoryDirector.Current.Battle.Battle;
            weather = Object.FindAnyObjectByType<WeatherSystem>();
            Assert.Greater(weather.Current.rain, 0.5f, "雨の峠");
            Assert.Greater(weather.Current.timeOfDay, 19f, "夜の雨");
            Assert.AreEqual(CarCatalog.Find(StoryChapters.Nishina.carId).name, b.opponent.spec.displayName, "仁科の車（Ikazuchi 4WD）");
            Object.Destroy(StoryDirector.Current.gameObject);
            yield return null;

            // 2 回目の御堂: 減ったタイヤのまま
            yield return BeginAt(StoryChapters.Mido2);
            b = StoryDirector.Current.Battle.Battle;
            foreach (TireState tire in b.player.tires) Assert.AreEqual(StoryChapters.Mido2.playerWear, tire.wear, 1e-4f, "減ったタイヤ");
            Assert.AreEqual(StoryChapters.Mido1.tier, StoryChapters.Mido2.tier, "2 回目の御堂は 1 回目と同じか、それより上の腕");
        }

        [UnityTest]
        public IEnumerator 工場で中古の部品を選ぶ画面_ガイドの出る会話_を撮る()
        {
            var camGo = new GameObject("TestCamera");
            Camera cam = camGo.AddComponent<Camera>();
            camGo.tag = "MainCamera";
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            PlayerProfile p = GameProfile.Current;
            p.currentCar = "";
            StoryLogic.ChooseCar(p, "kazahana");
            p.money = 36000;
            StoryScript script = StoryScript.Load(StoryChapters.Chapter1Script);
            StoryTuneView tune = StoryTuneView.Show(script);
            yield return null;
            Capture(tune.GetComponentInChildren<Canvas>(), "Logs/story_tune.png");
            Object.Destroy(tune.gameObject);

            ConversationView talk = ConversationView.Show(script.Get("7_工場_タイヤ"));
            yield return null;
            StringAssert.Contains("走行ライン", talk.GuideText, "会話の画面にもガイドが出る");
            for (int i = 0; i < 40; i++) yield return null;
            Capture(talk.GetComponentInChildren<Canvas>(), "Logs/story_guide_talk.png");
            Object.Destroy(talk.gameObject);
            Object.Destroy(camGo);
        }

        static void Capture(Canvas canvas, string path)
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = Camera.main;
            canvas.planeDistance = 0.5f;
            Canvas.ForceUpdateCanvases();
            SkidPadSceneTestsCapture.Save(Camera.main, path, 1280, 720);
        }

        // ---- 速さの釣り合い -------------------------------------------------------------

        /// <summary>
        /// 峠バトルのシーンで、プレイヤーの車だけを AI に 1 本走らせて、ゴールまでの秒数を測る（相手の車は止めておく）。
        /// </summary>
        static IEnumerator SoloRun(string carId, AISkill skill, bool rain, float wear, float[] result, StoryBattleSpec opponent = null)
        {
            yield return SceneManager.LoadSceneAsync("TougeBattle", LoadSceneMode.Single);
            yield return null;
            TougeBattle battle = Object.FindAnyObjectByType<TougeBattle>();
            VehicleController car = battle.player;
            car.spec = opponent != null ? opponent.BuildCar() : CarCatalog.Create(carId);
            car.Setup();
            WeatherSystem weather = Object.FindAnyObjectByType<WeatherSystem>();
            if (rain)
            {
                weather.presets.Add(StoryBattle.NightRain());
                weather.SetWeather(weather.presets.Count - 1, true);
            }
            else weather.SetWeather(WeatherPresets.Night, true);

            Physics.simulationMode = SimulationMode.Script;
            car.GetComponent<PlayerDriverInput>().enabled = false;
            var ai = car.gameObject.AddComponent<AIDriver>();
            ai.track = battle.track;
            ai.skill = skill;
            ai.externalStepping = true;
            car.externalStepping = battle.opponent.externalStepping = true;
            battle.opponent.GetComponent<AIDriver>().externalStepping = true;
            battle.externalStepping = true;
            typeof(TougeBattle).GetField("initialized", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(battle, false);
            battle.Initialize();
            battle.BeginBattle(); // 1 本目はプレイヤーが先行。相手は 10m 後ろで止めたまま
            car.Powertrain.AutoShift = true;
            for (int i = 0; i < 4; i++) car.tires[i] = new TireState { wear = wear, temperature = car.startTireTemperature };
            Physics.SyncTransforms();
            for (float t = 0f; t < 400f && battle.PlayerFinish < 0f; t += Dt)
            {
                // 路面の濡れは、ふだんは天気のしくみが物理の 1 ステップごとに車へ渡す（WeatherSystem.FixedUpdate）。
                // このテストは 1 フレームの中で走りきるので、ここで渡す（渡さないと、雨でも乾いた路面で走っていた）
                car.trackWetness = weather.Surface.wetness;
                car.waterDepthMm = weather.Surface.waterDepthMm;
                car.ambientTemperature = weather.Current.ambientTemperature;
                car.command = ai.Drive(Dt);
                car.Step(Dt);
                battle.opponent.command = new DriverCommand { brake = 1f };
                battle.opponent.Step(Dt);
                Physics.Simulate(Dt);
                battle.Tick(Dt);
            }
            result[0] = battle.PlayerFinish;
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
            yield return null;
        }

        /// <summary>
        /// 1 章の相手の速さを、序章で選べる 6 台と比べる（霧坂を 1 台ずつ AI に走らせた秒数）。
        /// プレイヤーの代わりの腕は、走り屋（0.9 / 0.8）と、少し慣れた人（0.82 / 0.7）。
        /// - 話の上で負ける勝負（御堂）: 走り屋の腕のいちばん速い車より、はっきり速い
        /// - 勝つべき勝負（戸川・大門・仁科）: 少し慣れた人の腕なら、どの車でも相手より速い
        /// </summary>
        [UnityTest]
        [Timeout(3600000)]
        public IEnumerator 一章の相手の速さ_御堂には勝てず_戸川大門仁科には少し慣れれば勝てる()
        {
            var good = new AISkill { name = "走り屋", grip = 0.9f, brakeG = 0.8f };
            var learned = new AISkill { name = "少し慣れた人", grip = 0.82f, brakeG = 0.7f };
            var times = new Dictionary<string, float>();
            var log = new StringBuilder();
            float[] r = new float[1];

            IEnumerator Run(string key, string carId, AISkill skill, bool rain, float wear, StoryBattleSpec opponent = null)
            {
                yield return SoloRun(carId, skill, rain, wear, r, opponent);
                times[key] = r[0];
                log.Append($"\n   {key}: {(r[0] < 0f ? "ゴールできず" : $"{r[0]:0.00}秒")}");
            }

            foreach (CarModel m in StoryLogic.StarterCars())
            {
                yield return Run($"{m.name}（走り屋）", m.id, good.Clone(), false, 0f);
                yield return Run($"{m.name}（少し慣れた人）", m.id, learned.Clone(), false, 0f);
                yield return Run($"{m.name}（少し慣れた人・雨）", m.id, learned.Clone(), true, 0f);
            }
            foreach (StoryBattleSpec s in new[] { StoryChapters.Mido1, StoryChapters.Togawa, StoryChapters.Daimon1, StoryChapters.Nishina, StoryChapters.Mido2 })
                yield return Run($"相手 {s.lines}（{CarCatalog.Find(s.carId).name}{(s.rain ? "・雨" : "")}）", s.carId, s.Skill(), s.rain, 0f, s);
            Debug.Log("[SCENARIO] 1 章の相手の速さ（霧坂を 1 台で走った秒数）:" + log);
            Assert.Greater(times[$"{StoryLogic.StarterCars()[0].name}（少し慣れた人・雨）"], times[$"{StoryLogic.StarterCars()[0].name}（少し慣れた人）"] + 3f,
                "雨のほうが遅い（路面の濡れが車に渡っている）");

            float bestGood = float.MaxValue, worstLearned = 0f, worstLearnedRain = 0f;
            foreach (CarModel m in StoryLogic.StarterCars())
            {
                Assert.Greater(times[$"{m.name}（走り屋）"], 0f, $"{m.name} がゴールできる");
                bestGood = Mathf.Min(bestGood, times[$"{m.name}（走り屋）"]);
                worstLearned = Mathf.Max(worstLearned, times[$"{m.name}（少し慣れた人）"]);
                worstLearnedRain = Mathf.Max(worstLearnedRain, times[$"{m.name}（少し慣れた人・雨）"]);
            }
            float T(StoryBattleSpec s) => times[$"相手 {s.lines}（{CarCatalog.Find(s.carId).name}{(s.rain ? "・雨" : "")}）"];
            float bestLearnedRain = float.MaxValue;
            foreach (CarModel m in StoryLogic.StarterCars()) bestLearnedRain = Mathf.Min(bestLearnedRain, times[$"{m.name}（少し慣れた人・雨）"]);
            // 話の上で負ける勝負: 御堂は、走り屋の腕のいちばん速い最初の車より 12 秒以上速い（人は AI の走り屋より速いので、大きく離す）
            Assert.Less(T(StoryChapters.Mido1), bestGood - 12f, "御堂は、最初の車の走り屋よりずっと速い（話の上で負ける勝負）");
            Assert.Less(T(StoryChapters.Mido2), T(StoryChapters.Mido1) + 1f, "2 回目の御堂は 1 回目と同じくらいか、それより速い");
            // 勝つべき勝負: 少し慣れた人なら、どの最初の車でも勝てる（戸川）。雨の仁科には、最初の車のどれかで勝てる
            Assert.Greater(T(StoryChapters.Togawa), worstLearned + 2f, "戸川には、少し慣れた人ならどの車でも勝てる");
            Assert.Greater(T(StoryChapters.Nishina), bestLearnedRain, "仁科（雨）には、少し慣れた人で勝てる車がある");
            // 大門: 1 回目は力の差で負ける勝負だが、AI では部品の差がほとんど出ないので、記録だけ（手応えはユーザーの試走で決める）
            Debug.Log($"[SCENARIO] 大門 {T(StoryChapters.Daimon1):0.0}秒 / 少し慣れた人のいちばん遅い最初の車 {worstLearned:0.0}秒");
        }
    }
}
