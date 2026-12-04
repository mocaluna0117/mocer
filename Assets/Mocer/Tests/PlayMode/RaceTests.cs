using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using Mocer.AI;
using Mocer.Controls;
using Mocer.Hud;
using Mocer.Race;
using Mocer.Save;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mocer.Tests
{
    /// <summary>サーキットレース（6台・3周）を、プレイヤーの車もAIに運転させて通す。</summary>
    public class RaceTests
    {
        const float Dt = 0.01f;
        SimulationMode previousMode;

        [SetUp]
        public void SetUp()
        {
            previousMode = Physics.simulationMode;
            TestProfileIsolation.ClearSave();
        }

        [TearDown]
        public void TearDown()
        {
            Physics.simulationMode = previousMode;
            TestProfileIsolation.ClearSave();
        }

        static IEnumerator Unload()
        {
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
            yield return null;
        }

        class Setup
        {
            public CircuitRace race;
            public AIDriver playerAi;
            public readonly List<VehicleController> cars = new List<VehicleController>();
            public readonly List<AIDriver> ais = new List<AIDriver>();
        }

        static IEnumerator Prepare(int level, int playerLevel, Setup s)
        {
            GameProfile.Current.raceLevel = level;
            GameProfile.Save();
            yield return SceneManager.LoadSceneAsync("CircuitRace", LoadSceneMode.Single);
            yield return null;
            s.race = Object.FindAnyObjectByType<CircuitRace>();
            Assert.IsNotNull(s.race, "シーンにサーキットレースがある");
            Physics.simulationMode = SimulationMode.Script;
            VehicleController player = s.race.player;
            player.GetComponent<PlayerDriverInput>().enabled = false;
            s.playerAi = player.gameObject.AddComponent<AIDriver>();
            s.playerAi.track = s.race.track;
            s.playerAi.skill = AISkill.Level(playerLevel);
            typeof(CircuitRace).GetField("initialized", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(s.race, false);
            s.race.externalStepping = true;
            s.race.Initialize();
            s.race.BeginRace();
            foreach (RaceEntrant e in s.race.Entrants)
            {
                e.car.externalStepping = true;
                e.car.Powertrain.AutoShift = true;
                e.ai.externalStepping = true;
                s.cars.Add(e.car);
                s.ais.Add(e.ai);
            }
            Physics.SyncTransforms();
        }

        static void Step(Setup s, System.Func<VehicleController, DriverCommand?> overrideCommand = null)
        {
            for (int i = 0; i < s.cars.Count; i++)
            {
                DriverCommand cmd = s.ais[i].Drive(Dt);
                DriverCommand? o = overrideCommand?.Invoke(s.cars[i]);
                s.cars[i].command = o ?? cmd;
            }
            foreach (VehicleController c in s.cars) c.Step(Dt);
            Physics.Simulate(Dt);
            s.race.Tick(Dt);
        }

        static float FullAngle(VehicleController car)
        {
            Vector3 local = car.transform.InverseTransformDirection(car.Body.linearVelocity);
            return Mathf.Atan2(-local.x, local.z) * Mathf.Rad2Deg;
        }

        static int Contacts(Setup s) { int n = 0; foreach (VehicleController c in s.cars) n += c.CarContactCount; return n / 2; }

        static void Capture(string path, int width = 1280, int height = 720)
        {
            foreach (Canvas c in new[] { Object.FindAnyObjectByType<TelemetryHUD>()?.Canvas, Object.FindAnyObjectByType<RaceHUD>()?.Canvas })
            {
                if (c == null) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = Camera.main;
                c.planeDistance = 0.5f;
            }
            Object.FindAnyObjectByType<RaceHUD>()?.Refresh();
            Canvas.ForceUpdateCanvases();
            SkidPadSceneTestsCapture.Save(Camera.main, path, width, height);
        }

        class PackResult
        {
            public CircuitRace race;
            public int spins, overtakes, contacts, playerGained;
            public string text = "";
        }

        /// <summary>6台のレースを最後まで走らせる（プレイヤーの席にもAI）。</summary>
        IEnumerator RunPack(int level, int playerLevel, PackResult r, bool screenshots = false, bool unload = true)
        {
            var s = new Setup();
            yield return Prepare(level, playerLevel, s);
            yield return DriveToEnd(s, r, screenshots);
            if (unload) yield return Unload();
        }

        IEnumerator DriveToEnd(Setup s, PackResult r, bool screenshots)
        {
            var spun = new HashSet<string>();
            var lastOrder = new Dictionary<RaceEntrant, int>();
            var log = new StringBuilder();
            float clock0 = Time.realtimeSinceStartup, simTime = 0f;
            int lastContacts = Contacts(s);
            int baseContacts = lastContacts;
            int overtakes = 0;
            bool shotCountdown = false, shotRunning = false;
            for (float t = 0f; t < 420f && s.race.State != CircuitRace.Phase.Finished; t += Dt)
            {
                Step(s);
                simTime += Dt;
                if (screenshots && !shotCountdown && s.race.State == CircuitRace.Phase.Countdown && s.race.CountdownLeft < 2.5f) { shotCountdown = true; yield return null; Capture("Logs/race_countdown.png"); }
                if (screenshots && !shotRunning && s.race.State == CircuitRace.Phase.Running && s.race.RaceTime > 40f)
                {
                    shotRunning = true;
                    yield return null;
                    Capture("Logs/race_running.png");
                    Capture("Logs/race_running_tall.png", 2000, 1584);
                    var hud = Object.FindAnyObjectByType<TelemetryHUD>();
                    hud.showHelp = true;
                    yield return null;
                    hud.Refresh();
                    Capture("Logs/race_running_help.png");
                    hud.showHelp = false;
                }
                foreach (RaceEntrant e in s.race.Entrants)
                    if (Mathf.Abs(FullAngle(e.car)) > 110f && e.car.SpeedKmh > 10f && spun.Add(e.name))
                        log.Append($"\n   スピン: {e.name} {s.race.RaceTime:0.0}s 距離{e.progress.Distance:0}m");
                int contacts = Contacts(s);
                if (contacts != lastContacts)
                {
                    lastContacts = contacts;
                    log.Append($"\n   接触: {s.race.RaceTime:0.0}s");
                    foreach (RaceEntrant e in s.race.Standings) log.Append($" [{e.position}{e.name} {e.progress.Distance:0}m 横{e.progress.Lateral:+0.0;-0.0} {e.car.SpeedKmh:0}km/h{(e.ai.Passing ? " 抜き中" : "")}{(e.ai.Following ? " 追従" : "")}]");
                }
                // 走っている車どうしで順位が入れ替わったら「追い抜き」（スタート直後の5秒とゴール後は数えない）
                if (s.race.State == CircuitRace.Phase.Running && s.race.RaceTime > 5f)
                    foreach (RaceEntrant e in s.race.Entrants)
                    {
                        if (lastOrder.TryGetValue(e, out int before) && e.position < before && !e.Finished) overtakes++;
                        lastOrder[e] = e.position;
                    }
            }
            float wall = Time.realtimeSinceStartup - clock0;
            CircuitRace race = s.race;
            if (screenshots) { yield return null; Capture("Logs/race_result.png"); }
            var standings = new StringBuilder();
            foreach (RaceEntrant e in race.Standings)
                standings.Append($" {e.position}.{e.name}({(e.Finished ? LapTimer.Format(e.finishTime) : "完走できず")} ベスト{(e.bestLap > 0 ? LapTimer.Format(e.bestLap) : "-")} 抜きにいった{e.ai.PassAttempts}回)");
            r.race = race;
            r.spins = spun.Count;
            r.overtakes = overtakes;
            r.contacts = Contacts(s) - baseContacts;
            r.playerGained = race.Entrants.Count - race.PlayerEntrant.position;
            r.text = $"{standings} 追い抜き{overtakes}回 接触{r.contacts}回 スピン{spun.Count}台 計算時間{wall:0}秒（{simTime / Mathf.Max(wall, 0.01f):0.0}倍速） プレイヤー{race.PlayerEntrant.position}位 賞金¥{race.Prize:N0}+¥{race.Bonus:N0}{log}";
        }

        static void AssertClean(PackResult r, string label)
        {
            Assert.AreEqual(CircuitRace.Phase.Finished, r.race.State, $"{label}: レースが終わる");
            foreach (RaceEntrant e in r.race.Entrants) Assert.IsTrue(e.Finished, $"{label}: {e.name}が完走する");
            Assert.AreEqual(0, r.spins, $"{label}: スピンしない");
            Assert.LessOrEqual(r.contacts, 2, $"{label}: 接触はほとんどない");
        }

        [UnityTest]
        public IEnumerator AIだけで6台のレースを3周走りきり_スピンや多くの接触はない()
        {
            var r = new PackResult();
            yield return RunPack(1, 1, r, screenshots: true);
            Debug.Log($"[SCENARIO] レース 中級クラス:{r.text}");
            AssertClean(r, "中級クラス");
        }

        [UnityTest]
        [Timeout(900000)] // 6台のレースを2回走るので、PC が忙しいと、ふつうの上限（3分）を超えることがある（2026-12-05 に 183〜207 秒かかった）
        public IEnumerator 走り屋クラスとルーキークラスでも_6台のレースを走りきる()
        {
            var fast = new PackResult();
            yield return RunPack(2, 2, fast);
            Debug.Log($"[SCENARIO] レース 走り屋クラス:{fast.text}");
            var slow = new PackResult();
            yield return RunPack(0, 0, slow);
            Debug.Log($"[SCENARIO] レース ルーキークラス:{slow.text}");
            AssertClean(fast, "走り屋クラス");
            AssertClean(slow, "ルーキークラス");
        }

        [UnityTest]
        [Timeout(900000)] // 6台のレースを2回走るので、PC が忙しいと、ふつうの上限（3分）を超えることがある（2026-12-05 に 183〜207 秒かかった）
        public IEnumerator 速い車なら最後尾から優勝でき_賞金と初優勝ボーナスが出て_2回目はボーナスなし()
        {
            // プレイヤーの席に走り屋、相手はルーキークラス。
            // プレイヤーの車は、いちばん最高速の高い Oboro GT にする（相手はシーンの車）。
            // 同じ車だと、前が詰まって抜けずに 2 位で終わることがあった（2026-12-05。駆動ロスを入れる前から、全部を流すと 1 回目が 2 位になっていた）
            GameProfile.Current.money = 999999;
            Assert.AreEqual(Mocer.Garage.PurchaseResult.Ok, Mocer.Garage.GarageLogic.BuyCar(GameProfile.Current, "oboro"), "Oboro GT を買って乗る");
            GameProfile.Save();
            var first = new PackResult();
            yield return RunPack(0, 2, first, unload: false);
            Debug.Log($"[SCENARIO] レース 走り屋がルーキークラスに出る（1回目）:{first.text}");
            long prize1 = first.race.Prize, bonus1 = first.race.Bonus;
            int pos1 = first.race.PlayerEntrant.position;
            long money1 = GameProfile.Current.money;
            // もう一度（Enter と同じ）。1回目でタイヤがすり減っているので、新品にしてから（ガレージで交換するのと同じ）
            first.race.player.FitNewTires();
            first.race.BeginRace();
            var second = new PackResult();
            var s = new Setup { race = first.race };
            foreach (RaceEntrant e in first.race.Entrants) { s.cars.Add(e.car); s.ais.Add(e.ai); }
            s.playerAi = first.race.PlayerEntrant.ai;
            yield return DriveToEnd(s, second, false);
            Debug.Log($"[SCENARIO] レース 走り屋がルーキークラスに出る（2回目）:{second.text}");
            int pos2 = second.race.PlayerEntrant.position;
            long bonus2 = second.race.Bonus;
            yield return Unload();
            GameProfile.Reload();
            EventRecord record = GameProfile.Current.FindRecord(RaceRules.RecordId("circuit_wangan", 0));

            Assert.AreEqual(1, pos1, "最後尾から優勝できる");
            Assert.GreaterOrEqual(first.overtakes, 5, "5台を抜いて上がる");
            Assert.AreEqual(30000, prize1, "ルーキークラスの優勝賞金");
            Assert.AreEqual(15000, bonus1, "初優勝ボーナス（5割）");
            Assert.AreEqual(1, pos2);
            Assert.AreEqual(0, bonus2, "2回目はボーナスなし");
            Assert.AreEqual(2, record.bestScore, "優勝の回数");
            Assert.AreEqual(1, record.bestPosition, "最高順位");
            Assert.AreEqual(2, record.runs);
            Assert.Greater(GameProfile.Current.money, money1, "2回目の賞金も入る");
        }

        [UnityTest]
        public IEnumerator ストレートの終わりに止まっている車を_全開で来たAIがよける()
        {
            var s = new Setup();
            yield return Prepare(1, 1, s);
            // プレイヤーの車を、メインストレートの終わり（1コーナーの手前）に止めておく
            TrackPath path = s.race.track.Path;
            float stopAt = 580f;
            TrackFrame f = path.Evaluate(stopAt);
            s.race.player.Teleport(f.position + f.up * 0.05f, f.Rotation);
            s.race.PlayerEntrant.progress.Reset(stopAt);
            s.playerAi.ResetProgress(stopAt);
            Physics.SyncTransforms();
            float maxSpeedNear = 0f;
            int lastContacts = 0;
            var log = new StringBuilder();
            for (float t = 0f; t < 60f; t += Dt)
            {
                Step(s, car => car == s.race.player ? DriverCommand.Stop(car.ForwardSpeed) : (DriverCommand?)null);
                int c = Contacts(s);
                if (c != lastContacts)
                {
                    lastContacts = c;
                    log.Append($"\n   接触: {s.race.RaceTime:0.0}s");
                    foreach (RaceEntrant e in s.race.Entrants) log.Append($" [{e.name} {e.progress.Distance:0}m 横{e.progress.Lateral:+0.0;-0.0} {e.car.SpeedKmh:0}km/h 接触{e.car.CarContactCount}{(e.ai.Passing ? " 抜き中" : "")}{(e.ai.Following ? " 追従" : "")}]");
                }
                foreach (RaceEntrant e in s.race.Entrants)
                    if (!e.isPlayer && Mathf.Abs(path.DeltaDistance(e.progress.Distance, stopAt)) < 150f) maxSpeedNear = Mathf.Max(maxSpeedNear, e.car.SpeedKmh);
            }
            int contacts = Contacts(s);
            int passed = 0;
            foreach (RaceEntrant e in s.race.Entrants) if (!e.isPlayer && e.progress.Progress > s.race.PlayerEntrant.progress.Progress + 20f) passed++;
            Debug.Log($"[SCENARIO] レース 止まっている車: 近づいたときの最高速{maxSpeedNear:0}km/h 抜けた台数{passed}/5 接触{contacts}回{log}");
            yield return Unload();

            Assert.Greater(maxSpeedNear, 120f, "ストレートを全開で走ってきた");
            Assert.AreEqual(5, passed, "5台とも止まっている車をよけて先へ進む");
            // 160km/hで5台がかたまって来て、全員がブレーキをかけ、止まっている車の横へ順に回り込む極端な場面。
            // 回り込む途中の低い速さでの軽い接触は、実行のたびに1〜3回でばらつく（車どうしの当たり方がわずかに変わるため）。
            // 3回までは許す（ふつうのレースの接触は別のテストで確かめている）
            Assert.LessOrEqual(contacts, 3, "ほとんどぶつからない");
        }

        [UnityTest]
        public IEnumerator 実際の時間で動かしても_カウントダウン中は止まり_GOでAIが走り出し_プレイヤーの補助は変わらない()
        {
            GameProfile.Current.raceLevel = 1;
            GameProfile.Save();
            yield return SceneManager.LoadSceneAsync("CircuitRace", LoadSceneMode.Single);
            yield return null;
            var race = Object.FindAnyObjectByType<CircuitRace>();
            bool absBefore = race.player.aids.abs, tcsBefore = race.player.aids.tcs;
            Vector3 start = race.player.transform.position;
            float maxMove = 0f;
            float t0 = Time.time;
            while (race.State == CircuitRace.Phase.Countdown && Time.time - t0 < 6f)
            {
                maxMove = Mathf.Max(maxMove, Vector3.Distance(start, race.player.transform.position));
                yield return new WaitForFixedUpdate();
            }
            CircuitRace.Phase after = race.State;
            // GO の瞬間の位置（それぞれのスタートの位置）から、8 秒で何 m 進んだかを見る。
            // （前は「先頭のスタートの位置から 50m より先にいるか」で見ていたが、後ろの列の車ほど遠くから出るので、
            //   加速が少し変わるだけで落ちた。2026-12-05、駆動ロスを入れて加速が約 1 割遅くなったとき）
            var atGo = new Dictionary<RaceEntrant, float>();
            foreach (RaceEntrant e in race.Entrants) if (!e.isPlayer) atGo[e] = e.progress.Progress;
            yield return new WaitForSeconds(8f);
            float minRival = float.MaxValue;
            foreach (RaceEntrant e in race.Entrants) if (!e.isPlayer) minRival = Mathf.Min(minRival, e.progress.Progress - atGo[e]);
            int contacts = 0;
            foreach (RaceEntrant e in race.Entrants) contacts += e.car.CarContactCount;
            bool absAfter = race.player.aids.abs, tcsAfter = race.player.aids.tcs;
            Debug.Log($"[SCENARIO] レース 実時間: カウントダウン中の動き{maxMove:0.00}m 状態{after} 8秒で進んだ距離（いちばん少ないAI）{minRival:0}m 接触{contacts / 2}回 プレイヤーのABS {absBefore}→{absAfter} TCS {tcsBefore}→{tcsAfter}");
            yield return Unload();

            Assert.Less(maxMove, 0.5f, "カウントダウン中は止まっている");
            Assert.AreEqual(CircuitRace.Phase.Running, after);
            Assert.Greater(minRival, 40f, "AIが全員走り出す（8 秒で 40m より進む）");
            Assert.AreEqual(absBefore, absAfter, "プレイヤーのABSはAIに変えられない");
            Assert.AreEqual(tcsBefore, tcsAfter, "プレイヤーのTCSはAIに変えられない");
        }
    }
}
