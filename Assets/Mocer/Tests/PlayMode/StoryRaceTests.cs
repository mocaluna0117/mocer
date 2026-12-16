using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using Mocer.AI;
using Mocer.Controls;
using Mocer.Core;
using Mocer.Environment;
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
    /// <summary>
    /// 3 章「表の扉」のサーキットの公式戦（StoryRace）:
    ///  ・途中から始めると、サーキットレースのシーンに相手 5 台の名前・車・腕が入り、昼・Tab で強さを変えられない・記録に入れない
    ///  ・公式戦なので、4 輪とも白線の外へ出て速さを保って戻ると、ゴールのタイムに 3 秒足される（TrackLimits）
    ///  ・3 位までにゴールしないと先へ進めない。入れば、少しあとに次の会話へ
    ///  ・相手の強さの釣り合い: 最初の 6 台のどれでも、上手く走れば（A の腕の AI）3 位までに入れる
    /// </summary>
    public class StoryRaceTests
    {
        const float Dt = 0.02f;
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
            StoryDirector.AutoFinishDrive = false;
            Physics.simulationMode = previousMode;
            GamePause.Set(false);
            Time.timeScale = 1f;
            AudioListener.volume = 0f; // テスト中は音を出さない
            TestProfileIsolation.ClearSave();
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

        static int RaceStep => System.Array.FindIndex(StoryChapters.Chapter3, x => x.kind == StepKind.Race);

        /// <summary>途中から 3 章の公式戦を始め、StoryRace が付くまで待つ。</summary>
        static IEnumerator BeginRace(string carId, System.Action<StoryDirector> got)
        {
            StoryLogic.StartAt(3, RaceStep, carId);
            StoryDirector director = StoryDirector.Begin();
            yield return WaitUntil(() => director.Race != null && director.Race.Race != null && director.Race.Race.PlayerEntrant != null,
                30f, "サーキットの公式戦が始まる");
            yield return null;
            yield return null;
            got(director);
        }

        /// <summary>
        /// 物理とレースの進みを、テストから 1 歩ずつ進められるようにする（プレイヤーの車には、決めた腕の AI を乗せる）。
        /// レースは最初から始め直す（相手の名前・腕・罰則などのストーリーの決まりはそのまま）。
        /// </summary>
        static List<AIDriver> TakeOver(CircuitRace race, string playerTier)
        {
            Physics.simulationMode = SimulationMode.Script;
            VehicleController player = race.player;
            player.GetComponent<PlayerDriverInput>().enabled = false;
            AIDriver playerAi = player.GetComponent<AIDriver>();
            if (playerAi == null) playerAi = player.gameObject.AddComponent<AIDriver>();
            playerAi.track = race.track;
            playerAi.skill = AISkill.Tier(playerTier);
            typeof(CircuitRace).GetField("initialized", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(race, false);
            race.externalStepping = true;
            race.Initialize();
            race.BeginRace();
            var ais = new List<AIDriver>();
            foreach (RaceEntrant e in race.Entrants)
            {
                e.car.externalStepping = true;
                e.car.Powertrain.AutoShift = true;
                e.ai.externalStepping = true;
                ais.Add(e.ai);
            }
            Physics.SyncTransforms();
            return ais;
        }

        /// <summary>1 歩進める。frozen に入っている車は動かさない（ブレーキ）。</summary>
        static void Step(CircuitRace race, List<AIDriver> ais, HashSet<VehicleController> frozen = null)
        {
            for (int i = 0; i < race.Entrants.Count; i++)
            {
                RaceEntrant e = race.Entrants[i];
                // 止めている車は AI を動かさない（動けないのを「止まってしまった」と思って、コースへ戻そうとするため）
                e.car.command = frozen != null && frozen.Contains(e.car) ? new DriverCommand { brake = 1f } : ais[i].Drive(Dt);
            }
            foreach (RaceEntrant e in race.Entrants) if (!e.car.Body.isKinematic) e.car.Step(Dt); // コースの外に置いた車は動かさない
            Physics.Simulate(Dt);
            race.Tick(Dt);
        }

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator 開発用の途中からで_三章の公式戦が始まり_相手と罰則が入り_3位までなら次の会話へ()
        {
            StoryDirector director = null;
            yield return BeginRace("murakumo", d => director = d);
            Assert.AreEqual("CircuitRace", SceneManager.GetActiveScene().name);
            StoryRace story = director.Race;
            CircuitRace race = story.Race;
            StoryRaceSpec spec = StoryChapters.WanganCup;

            // ストーリーの決まりが入っている
            Assert.IsTrue(race.storyMode, "ストーリーの勝負");
            Assert.IsTrue(race.trackLimits, "公式戦なので、コースアウトの罰則を使う");
            Assert.AreEqual(spec.laps, race.laps);
            Assert.AreEqual(spec.rivals.Length + 1, race.Entrants.Count, "相手 5 台とプレイヤー");
            for (int i = 0; i < spec.rivals.Length; i++)
            {
                StoryRival r = spec.rivals[i];
                Assert.AreEqual(r.name, race.Entrants[i].name, "相手の名前が順位表に出る");
                StringAssert.Contains(CarCatalog.Find(r.carId).name, race.Entrants[i].car.gameObject.name, $"{r.name} の車");
                Assert.AreEqual(r.tier, race.Entrants[i].ai.skill.tier, $"{r.name} の腕");
                StringAssert.Contains(r.name, race.Entrants[i].ai.skill.name);
            }
            Assert.IsTrue(race.PlayerEntrant == race.Entrants[race.Entrants.Count - 1], "透はいちばん後ろから");
            WeatherSystem weather = Object.FindAnyObjectByType<WeatherSystem>();
            if (weather != null) Assert.IsFalse(weather.allowKeyControl, "天気は変えられない（公式戦は昼）");
            Assert.IsNotNull(story.Showing, "無線のはじめの台詞を出している");
            Assert.AreEqual("早乙女", story.Showing.speaker);
            int level = race.Level;
            race.SetLevel(level + 1);
            Assert.AreEqual(level, race.Level, "ストーリーでは相手の強さを変えられない");
            RaceHUD hud = Object.FindAnyObjectByType<RaceHUD>();
            hud.Refresh();

            // 1 回目: 速く走れない（相手が先に行ってから走り出す）→ 3 位までに入れず、先へ進めない
            race.laps = 1; // テストを短くするため 1 周にする
            List<AIDriver> ais = TakeOver(race, "A");
            var frozen = new HashSet<VehicleController> { race.player };
            for (float t = 0f; t < 400f && race.State != CircuitRace.Phase.Finished; t += Dt)
            {
                if (race.State == CircuitRace.Phase.Running && race.RaceTime > 25f) frozen.Clear(); // 25 秒遅れて走り出す
                Step(race, ais, frozen);
            }
            yield return null;
            Assert.AreEqual(CircuitRace.Phase.Finished, race.State, "レースが終わる");
            Assert.Greater(race.PlayerEntrant.position, spec.needPosition, "遅れて走り出すと、3 位までに入れない");
            Assert.IsTrue(story.ResultShown);
            Assert.IsFalse(story.Leaving, "3 位までに入らないと、先へ進めない");
            StringAssert.Contains("Enter", hud.StoryResultHint, "もう一度走る案内");
            Assert.AreEqual(0, GameProfile.Current.RecordFor(RaceRules.RecordId(race.Definition.id, race.Level)).runs,
                "ストーリーの勝負は、フリー走行の記録に入れない");

            // 2 回目（Enter のやり直しと同じ）: 相手はコースの外に置いて動かさない → 透が 1 位。
            // 途中で、4 輪とも白線の外へ出て速さを保ったまま戻る → 罰則 +3 秒（無線でひとこと）
            race.BeginRace();
            yield return null;
            Assert.IsFalse(story.ResultShown, "やり直したら、結果の表示は消える");
            frozen.Clear();
            for (int i = 0; i < race.Entrants.Count; i++)
            {
                RaceEntrant e = race.Entrants[i];
                if (e.isPlayer) continue;
                frozen.Add(e.car);
                e.car.Teleport(e.car.Body.position + Vector3.up * 0.2f + e.car.transform.right * -40f - e.car.transform.forward * 30f, e.car.Body.rotation);
                e.car.Body.isKinematic = true;
            }
            Physics.SyncTransforms();
            bool injected = false;
            TrackPath path = race.track.Path;
            float half = race.Definition.HalfWidth;
            for (float t = 0f; t < 400f && race.State != CircuitRace.Phase.Finished; t += Dt)
            {
                Step(race, ais, frozen);
                RaceEntrant me = race.PlayerEntrant;
                if (!injected && race.State == CircuitRace.Phase.Running && race.RaceTime > 8f && me.car.ForwardSpeed > 15f)
                {
                    // 横へずらして（速さはそのまま）1 歩進め、元へ戻して 1 歩進める
                    injected = true;
                    Rigidbody body = me.car.Body;
                    Vector3 back = body.position;
                    TrackFrame f = path.Evaluate(me.progress.Distance);
                    Vector3 outside = back + f.right * (half + TrackLimits.CarHalfWidth + 0.6f - me.progress.Lateral);
                    body.position = outside;
                    me.car.transform.position = outside;
                    Physics.SyncTransforms();
                    Step(race, ais, frozen);
                    Assert.IsTrue(me.limits.Off, $"4 輪とも白線の外（横 {me.progress.Lateral:0.0}m・道幅の半分 {half}m）");
                    body.position = back;
                    me.car.transform.position = back;
                    Physics.SyncTransforms();
                    Step(race, ais, frozen);
                    Assert.IsFalse(me.limits.Off, "コースに戻った");
                    Assert.AreEqual(1, me.limits.Penalties, "速さを保って戻ったので罰則");
                    Assert.AreEqual(TrackLimits.PenaltySeconds, me.Penalty, 1e-4f);
                    Assert.IsTrue(story.SaidPenaltyLine, "罰則の無線（_罰則）を、画面の下の台詞の順番待ちに入れた");
                }
            }
            yield return null;
            Assert.IsTrue(injected, "罰則を確かめられた");
            Assert.AreEqual(CircuitRace.Phase.Finished, race.State);
            RaceEntrant mine = race.PlayerEntrant;
            Assert.AreEqual(1, mine.position, "相手が動かなければ 1 位");
            Assert.AreEqual(mine.finishTime + TrackLimits.PenaltySeconds, mine.TotalTime, 1e-4f, "ゴールのタイムに罰則が足されている");
            Assert.IsTrue(story.Leaving, "3 位までに入ったので先へ");
            Assert.IsTrue(GameProfile.Current.story.lastWon);
            Assert.Greater(race.Prize, 0, "賞金が出る");
            hud.Refresh();
            yield return WaitUntil(() => director.Conversation != null, StoryRace.AfterResultSeconds + 20f, "次の会話へ進む");
            Assert.AreEqual("3_湾岸_表彰台", director.CurrentStep.section);
            Assert.AreEqual(RaceStep + 1, GameProfile.Current.story.step);
        }

        /// <summary>
        /// 3 章の公式戦の釣り合い（相手を遅くして勝たせない。7 節の決まり）:
        /// 最初の 6 台のどれでも、上手く走れば（A の腕の AI）、いちばん後ろから 3 周で 3 位までに入れる。
        /// 結果の表はログ（[SCENARIO]）に出る。
        /// </summary>
        [UnityTest]
        [Timeout(2400000)]
        public IEnumerator 三章の公式戦は_最初の6台のどれでも上手く走れば3位までに入れる()
        {
            var log = new StringBuilder();
            var failures = new StringBuilder();
            // A = 上手く走った人（3 位までに入れること）、C = ふつうに走った人（ログに残すだけ）
            var runs = new List<(CarModel car, string tier)>();
            foreach (CarModel car in StoryLogic.StarterCars()) runs.Add((car, "A"));
            foreach (CarModel car in StoryLogic.StarterCars()) runs.Add((car, "C"));
            foreach ((CarModel car, string tier) in runs)
            {
                StoryDirector director = null;
                yield return BeginRace(car.id, d => director = d);
                CircuitRace race = director.Race.Race;
                List<AIDriver> ais = TakeOver(race, tier);
                float clock = Time.realtimeSinceStartup;
                for (float t = 0f; t < 600f && race.State != CircuitRace.Phase.Finished; t += Dt) Step(race, ais);
                RaceEntrant me = race.PlayerEntrant;
                var standings = new StringBuilder();
                foreach (RaceEntrant e in race.Standings)
                    standings.Append($" {e.position}.{e.name}{(e.Finished ? LapTimer.Format(e.TotalTime) : "完走できず")}{(e.Penalty > 0f ? $"(罰則+{e.Penalty:0})" : "")}");
                log.Append($"\n   {tier} {car.name,-13} {me.position} 位（ベストラップ {(me.bestLap > 0f ? LapTimer.Format(me.bestLap) : "-")}・コースアウト {me.limits.Excursions} 回・罰則 {me.limits.Penalties} 回） |{standings}  計算 {Time.realtimeSinceStartup - clock:0} 秒");
                if (tier == "A" && (race.State != CircuitRace.Phase.Finished || !me.Finished || me.position > StoryChapters.WanganCup.needPosition))
                    failures.Append($"\n{car.name}: A の腕の AI が {me.position} 位（3 位までに入れない）");
                Object.Destroy(director.gameObject);
                yield return null;
            }
            Debug.Log("[SCENARIO] 3 章の公式戦（A = 上手く・C = ふつう の腕の AI が、いちばん後ろから 3 周）:" + log);
            Assert.IsEmpty(failures.ToString(), failures.ToString());
        }
    }
}
