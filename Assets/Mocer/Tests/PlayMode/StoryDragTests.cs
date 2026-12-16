using System.Collections;
using System.Text;
using NUnit.Framework;
using Mocer.AI;
using Mocer.Controls;
using Mocer.Core;
using Mocer.Hud;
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
    /// 2 章「埠頭」の賭けのゼロヨン（StoryDrag）:
    ///  ・途中から始めると、ゼロヨンのシーンに相手の車・腕・賭け金・合図の人（灯の代わり）が入り、1 本勝負・人の振り下ろしになる
    ///  ・負けたら賭け金を払い（足りない分は鷲尾への借り）、勝つまで先へ進めない。勝てば賭け金をもらって次の会話へ
    ///  ・相手の強さの釣り合い: 最初の 6 台のどれでも、上手く走れば（走り屋の AI）3 人に勝てる
    /// </summary>
    public class StoryDragTests
    {
        const float Dt = 0.01f;
        SimulationMode previousMode;

        [SetUp]
        public void SetUp()
        {
            previousMode = Physics.simulationMode;
            TestProfileIsolation.ClearSave();
            DragReview.ForgetAll();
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
            Physics.simulationMode = previousMode;
            GamePause.Set(false);
            Time.timeScale = 1f;
            AudioListener.volume = 0f; // テスト中は音を出さない
            TestProfileIsolation.ClearSave();
            DragReview.ForgetAll();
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

        /// <summary>物理と勝負の進みを、テストから 1 歩ずつ進められるようにする（プレイヤーの車には AI を乗せる）。</summary>
        static DragDriver TakeOver(DragRace race)
        {
            Physics.simulationMode = SimulationMode.Script;
            race.player.GetComponent<PlayerDriverInput>().enabled = false;
            DragDriver ai = race.player.GetComponent<DragDriver>();
            if (ai == null) ai = race.player.gameObject.AddComponent<DragDriver>();
            ai.externalStepping = true;
            race.opponent.GetComponent<DragDriver>().externalStepping = true;
            race.player.externalStepping = race.opponent.externalStepping = true;
            race.externalStepping = true;
            race.seed = 12345;
            return ai;
        }

        /// <summary>1 歩進める。playerAi が null なら、プレイヤーの車は止まったまま（負けるため）。</summary>
        static void Step(DragRace race, DragDriver playerAi, bool playerDrives)
        {
            DragDriver rivalAi = race.opponent.GetComponent<DragDriver>();
            race.player.command = playerDrives ? playerAi.Drive(Dt) : new DriverCommand { brake = 1f, handbrake = 1f };
            race.opponent.command = rivalAi.Drive(Dt);
            race.player.Step(Dt);
            race.opponent.Step(Dt);
            Physics.Simulate(Dt);
            race.Tick(Dt);
        }

        static void RunUntil(DragRace race, DragDriver playerAi, bool playerDrives, System.Func<bool> until, float maxSeconds = 80f)
        {
            for (float t = 0f; t < maxSeconds; t += Dt)
            {
                Step(race, playerAi, playerDrives);
                if (until()) return;
            }
            Assert.Fail($"{maxSeconds} 秒たっても終わらない（{race.State}）");
        }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator 開発用の途中からで_二章の賭けのゼロヨンが始まり_負ければ払い_勝てば賭け金をもらって次へ()
        {
            int sawai = System.Array.FindIndex(StoryChapters.Chapter2, x => x.drag == StoryChapters.Sawai);
            StoryLogic.StartAt(2, sawai, "murakumo");
            PlayerProfile p = GameProfile.Current;
            p.money = 5000; // 賭け金 2 万円に足りない（足りない分が借りになるのを確かめる）
            long debt0 = p.story.debt;
            GameProfile.Save();

            StoryDirector director = StoryDirector.Begin();
            yield return WaitUntil(() => director.Drag != null && director.Drag.Race != null, 20f, "ゼロヨンの勝負が始まる");
            yield return null;
            yield return null;
            Assert.AreEqual("DragRace", SceneManager.GetActiveScene().name);
            StoryDrag drag = director.Drag;
            DragRace race = drag.Race;
            Assert.IsTrue(race.storyMode);
            Assert.AreEqual(DragFormat.Single, race.Format, "賭けのゼロヨンは 1 本勝負");
            Assert.AreEqual(DragSignalKind.Flagger, race.SignalKind, "合図は人の振り下ろし");
            StringAssert.Contains("沢井", race.Skill.name, "相手の名前が画面に出る");
            StringAssert.Contains("Tsumuji 16V", race.opponent.gameObject.name, "相手の車は Tsumuji 16V");
            Assert.AreEqual(StoryChapters.Sawai.stake, race.storyStake);
            var props = Object.FindAnyObjectByType<DragStartProps>();
            if (props != null && props.StarterIndex >= 0)
                Assert.AreEqual(StoryDrag.AkariStandIn, props.StarterIndex, "合図を出すのは、灯の代わりの人に決まっている");
            Assert.IsNotNull(drag.Showing, "相手のはじめの台詞を出している");
            Assert.AreEqual("沢井", drag.Showing.speaker);

            // 1 本目: プレイヤーは止まったまま → 負け。賭け金を払い、足りない分は借りに。勝つまで先へ進めない
            DragDriver ai = TakeOver(race);
            ai.skill = DragSkill.Level(2);
            race.Reinitialize();
            RunUntil(race, ai, false, () => race.Won.HasValue);
            yield return null;
            Assert.IsFalse(race.Won.Value);
            Assert.AreEqual(0, race.Prize);
            Assert.AreEqual(0, GameProfile.Current.money, "持っていた 5000 円を払った");
            Assert.AreEqual(debt0 + 15000, GameProfile.Current.story.debt, "足りない 15000 円は鷲尾への借りに");
            Assert.IsFalse(drag.Leaving, "勝たないと先へ進めない");
            StringAssert.Contains("借り", Object.FindAnyObjectByType<DragHUD>().StoryResultHint, "借りになったことを画面に出す");
            Assert.AreEqual("沢井", drag.Showing?.speaker, "負けたときの台詞");

            // 2 本目（Enter のやり直しと同じ）: 走り屋の AI で走る → 勝ち。賭け金をもらい、少しあとに次の会話へ
            race.BeginMatch();
            yield return null;
            Assert.IsFalse(drag.Leaving, "やり直したら、結果の表示は消える");
            RunUntil(race, ai, true, () => race.Won.HasValue);
            yield return null;
            Assert.IsTrue(race.Won.Value, $"走り屋の AI はルーキーの沢井に勝つ（ET {race.PlayerRun.Elapsed:0.000} 対 {race.OpponentRun.Elapsed:0.000}）");
            Assert.AreEqual(StoryChapters.Sawai.stake, race.Prize);
            Assert.AreEqual(StoryChapters.Sawai.stake, GameProfile.Current.money, "賭け金 2 万円をもらった");
            Assert.AreEqual(debt0 + 15000, GameProfile.Current.story.debt, "借りは自動では返さない（工場で返す）");
            Assert.IsTrue(drag.Leaving);
            Assert.IsTrue(GameProfile.Current.story.lastWon);
            Assert.AreEqual(0, GameProfile.Current.RecordFor(DragRules.TimeRecordId(race.Definition.id, "murakumo")).runs,
                "ストーリーの勝負は、フリー走行の記録に入れない");

            yield return WaitUntil(() => director.Conversation != null, StoryDrag.AfterResultSeconds + 15f, "次の会話へ進む");
            Assert.AreEqual("4_埠頭_数字を読む", director.CurrentStep.section);
            Assert.AreEqual(sawai + 1, GameProfile.Current.story.step);
        }

        /// <summary>画面を撮る（ゼロヨンの画面・共通の計器・台詞の箱の Canvas を、カメラに写るようにしてから）。</summary>
        static void Capture(string path)
        {
            foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!c.isRootCanvas) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = Camera.main;
                c.planeDistance = 0.5f;
            }
            Object.FindAnyObjectByType<DragHUD>()?.Refresh();
            Object.FindAnyObjectByType<TelemetryHUD>()?.Refresh();
            Canvas.ForceUpdateCanvases();
            SkidPadSceneTestsCapture.Save(Camera.main, path, 1280, 720);
        }

        /// <summary>画面の上での四すみ（Overlay の Canvas なら、画面の点の位置）。</summary>
        static Rect ScreenRect(RectTransform rt)
        {
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator 二章の賭けのゼロヨンの画面_賭けのカードと回転計が出て_説明の欄が台詞の箱に重ならない()
        {
            int sawai = System.Array.FindIndex(StoryChapters.Chapter2, x => x.drag == StoryChapters.Sawai);
            StoryLogic.StartAt(2, sawai, "murakumo");
            GameProfile.Current.money = 5000;
            GameProfile.Save();

            StoryDirector director = StoryDirector.Begin();
            yield return WaitUntil(() => director.Drag != null && director.Drag.Race != null, 20f, "ゼロヨンの勝負が始まる");
            for (int i = 0; i < 5; i++) yield return null;
            StoryDrag drag = director.Drag;
            DragRace race = drag.Race;
            DragHUD hud = Object.FindAnyObjectByType<DragHUD>();
            Assert.IsNotNull(hud);
            hud.Refresh();

            // 走り出す前: 左上に賭けのカード（相手・賭け金・借り）、右下に針の回転計
            Assert.IsTrue(hud.StoryCardShowing, "走り出す前は、賭けのカードを出す");
            StringAssert.Contains("沢井", hud.StoryCardText);
            StringAssert.Contains($"¥{StoryChapters.Sawai.stake:N0}", hud.StoryCardText, "賭け金を出す");
            StringAssert.Contains("鷲尾への借り", hud.StoryCardText, "序章の車の借りを出す");
            Assert.IsTrue(hud.Tacho.Root.gameObject.activeInHierarchy, "回転計を出す");
            TelemetryHUD telemetry = Object.FindAnyObjectByType<TelemetryHUD>();
            Assert.IsTrue(telemetry == null || telemetry.compactLayout, "共通の計器は、ゼロヨンの並べ方（細かい計器を隠す）");

            // 字は、ゲームに入れたフォント（Noto Sans JP・見出しは Dela Gothic One）。OS の字（読めなかったときの代わり）ではない
            Assert.IsTrue(GameFonts.Bundled, "フォントのファイルを Resources から読める");
            var bundled = new[] { GameFonts.BodyName, GameFonts.BodyBoldName, GameFonts.HeadingName };
            int checkedTexts = 0;
            foreach (var root in new Component[] { hud, telemetry, drag })
            {
                if (root == null) continue;
                foreach (UnityEngine.UI.Text text in root.GetComponentsInChildren<UnityEngine.UI.Text>(true))
                {
                    checkedTexts++;
                    Assert.Contains(text.font != null ? text.font.name : "(なし)", bundled, $"「{text.text}」の字が、ゲームに入れたフォントではない");
                    if (text.font != null && text.font.name == GameFonts.BodyBoldName)
                        Assert.AreEqual(FontStyle.Normal, text.fontStyle, "太字のファイルを、さらに太く描いていない");
                }
            }
            Assert.Greater(checkedTexts, 30, "画面の文字を調べた");

            // 台詞の箱（画面の下の中央）と、説明の欄・反応時間の欄が重ならない
            Assert.IsNotNull(drag.Showing, "相手のはじめの台詞を出している");
            var line = drag.transform.Find("StoryDragCanvas/Line") as RectTransform;
            Assert.IsNotNull(line, "台詞の箱がある");
            Rect lineRect = ScreenRect(line);
            foreach (RectTransform panel in new[] { hud.GuidePanelRect, hud.RunPanelRect })
            {
                Rect r = ScreenRect(panel);
                Assert.IsFalse(r.Overlaps(lineRect), $"{panel.name} が台詞の箱に重なっている（欄 {r} / 箱 {lineRect}）");
            }
            Capture("Logs/story_drag_staging.png");

            // 走っている間: 賭けのカードは隠す。回転計の針は回転に合わせて動く
            DragDriver ai = TakeOver(race);
            ai.skill = DragSkill.Level(2);
            race.Reinitialize();
            yield return null;
            RunUntil(race, ai, true, () => race.State == DragRace.Phase.Running && race.SinceGo > 3f);
            yield return null;
            hud.Refresh();
            Assert.IsFalse(hud.StoryCardShowing, "走っている間は、賭けのカードを隠す");
            float max = Tachometer.ScaleMax(race.player.spec.engine.redlineRpm);
            Assert.AreEqual(Tachometer.Angle(race.player.Powertrain.EngineRpm, max), hud.Tacho.NeedleAngle, 0.5f, "針はエンジンの回転を指す");
            Capture("Logs/story_drag_running.png");

            RunUntil(race, ai, true, () => race.Won.HasValue);
            for (int i = 0; i < 3; i++) yield return null;
            Capture("Logs/story_drag_result.png");
        }

        [UnityTest]
        public IEnumerator 二章の借りを返す画面_半分を返すと借りが減り_次へ進む()
        {
            int repay = System.Array.FindIndex(StoryChapters.Chapter2, x => x.kind == StepKind.Repay);
            StoryLogic.StartAt(2, repay, "kazahana");
            PlayerProfile p = GameProfile.Current;
            p.money = 86000;
            long debt0 = p.story.debt;
            Assert.Greater(debt0, 43000, "車の値段の借りがある");
            GameProfile.Save();
            StoryDirector director = StoryDirector.Begin();
            yield return WaitUntil(() => director.Repay != null, 10f, "借りを返す画面が出る");
            yield return null;
            Assert.IsFalse(director.Repay.Done);
            director.Repay.Choose(StoryLogic.HalfRepayment(GameProfile.Current), "返す_半分");
            Assert.AreEqual(43000, director.Repay.Repaid);
            Assert.AreEqual(43000, GameProfile.Current.money);
            Assert.AreEqual(debt0 - 43000, GameProfile.Current.story.debt);
            yield return WaitUntil(() => director.Conversation != null, 10f, "次の会話へ進む");
            Assert.AreEqual("6_埠頭_戸川の車", director.CurrentStep.section);
            GameProfile.Reload();
            Assert.AreEqual(debt0 - 43000, GameProfile.Current.story.debt, "セーブされている");
        }

        /// <summary>1 台・1 つの腕で走った結果（合図から 0.3m 動くまで = 反応、そこからゴールまで = ET。勝ち負けは、その合計で決まる）。</summary>
        struct Run
        {
            public float reaction, et;
            public float Total => reaction + et;
        }

        /// <summary>
        /// 相手の強さの釣り合い（2026-12-16）。最初の 6 台のそれぞれを、4 つの腕（ルーキー・中級・走り屋・黒田）で走らせてタイムを測り、
        /// 相手（その車とその腕）と、合図からゴールまでの時間（反応 + ET）で比べる。決まり:
        ///  ・走り屋の AI（上手く走った人）なら、どの車でも 3 人に勝てる（車の選び方で、先へ進めなくならない）
        ///  ・中級の AI（ふつうに走った人）でも、どの車でも 1 人目の沢井には勝てる
        ///  ・黒田は「腕の差を見せてやる」相手: 同じ車の中級の AI には勝つ
        /// </summary>
        [UnityTest]
        [Timeout(1500000)]
        public IEnumerator 二章のゼロヨンの相手は_最初の6台のどれでも上手く走れば勝てる()
        {
            GameProfile.Current.currentCar = "kazahana";
            GameProfile.Save();
            yield return SceneManager.LoadSceneAsync("DragRace", LoadSceneMode.Single);
            yield return null;
            DragRace race = Object.FindAnyObjectByType<DragRace>();
            Assert.IsNotNull(race, "シーンにゼロヨンがある");
            DragDriver ai = TakeOver(race);
            race.storyMode = true;
            race.storySkill = DragSkill.Level(0);

            // 1 台・1 つの腕で走って測る（相手の車は止まったままでもよいが、ここではいつもの相手の AI が走る）
            var cache = new System.Collections.Generic.Dictionary<string, Run>();
            Run Measure(string carId, DragSkill skill, float powerScale, string key)
            {
                string k = carId + "|" + key + "|" + powerScale;
                if (cache.TryGetValue(k, out Run cached)) return cached;
                CarSpec spec = StoryBattleSpec.BuildStoryCar(carId, null, null, powerScale);
                race.player.spec = spec;
                race.player.Setup();
                ai.skill = skill.Clone();
                ai.automatic = false;
                race.Reinitialize();
                RunUntil(race, ai, true, () => race.State == DragRace.Phase.HeatResult);
                DragRun r = race.PlayerRun;
                Assert.IsTrue(r.finished && r.foul == DragFoul.None, $"{carId}（{key}）が反則なしでゴールする");
                var run = new Run { reaction = r.startTime, et = r.Elapsed };
                cache[k] = run;
                return run;
            }

            string[] skillNames = { "ルーキー", "中級", "走り屋", "黒田" };
            DragSkill[] skills = { DragSkill.Level(0), DragSkill.Level(1), DragSkill.Level(2), StoryChapters.KurodaSkill };
            var table = new StringBuilder();
            foreach (CarModel car in StoryLogic.StarterCars())
            {
                table.Append($"\n   {car.name,-13}");
                for (int i = 0; i < skills.Length; i++)
                {
                    Run r = Measure(car.id, skills[i], 1f, skillNames[i]);
                    table.Append($" | {skillNames[i]} 反応{r.reaction:0.00} ET{r.et:0.00} 計{r.Total:0.00}");
                }
                yield return null;
            }
            Debug.Log("[SCENARIO] 2 章のゼロヨン: 最初の 6 台の腕ごとのタイム（反応 + ET = 計）:" + table);

            var log = new StringBuilder();
            var failures = new StringBuilder();
            StoryDragSpec[] rivals = { StoryChapters.Sawai, StoryChapters.Sakamaki, StoryChapters.Kuroda };
            foreach (CarModel car in StoryLogic.StarterCars())
            {
                Run pro = Measure(car.id, skills[2], 1f, "走り屋");
                Run mid = Measure(car.id, skills[1], 1f, "中級");
                log.Append($"\n   {car.name,-13}");
                foreach (StoryDragSpec rival in rivals)
                {
                    string rivalCar = rival.ResolveCarId(car.id);
                    Run them = Measure(rivalCar, rival.skill, rival.powerScale, rival.opponent);
                    log.Append($" | vs {rival.opponent} {them.Total:0.00}: 走り屋 {pro.Total - them.Total:+0.00;-0.00} 中級 {mid.Total - them.Total:+0.00;-0.00}");
                    if (pro.Total >= them.Total)
                        failures.Append($"\n{car.name}: 走り屋の AI（{pro.Total:0.000}）が {rival.opponent}（{them.Total:0.000}）に負ける");
                    if (rival == StoryChapters.Sawai && mid.Total >= them.Total)
                        failures.Append($"\n{car.name}: 中級の AI（{mid.Total:0.000}）が、1 人目の沢井（{them.Total:0.000}）に負ける");
                    if (rival == StoryChapters.Kuroda && mid.Total <= them.Total)
                        failures.Append($"\n{car.name}: 黒田（{them.Total:0.000}）が、同じ車の中級の AI（{mid.Total:0.000}）に負ける（腕の差を見せる相手）");
                }
                yield return null;
            }
            Debug.Log("[SCENARIO] 2 章のゼロヨンの釣り合い（相手の合図からゴールまでの時間と、自分との差。− なら自分が速い）:" + log);
            Assert.IsEmpty(failures.ToString(), failures.ToString());
        }
    }
}
