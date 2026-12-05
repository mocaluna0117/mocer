using System.Collections;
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
    /// <summary>
    /// ドラッグレース（ゼロヨン）を、プレイヤーの車も AI に運転させて通す。
    /// フライング・センターラインのはみ出し・AT のバック・車線の入れ替え・賞金と記録を確かめる。
    /// </summary>
    public class DragRaceTests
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

        class Setup
        {
            public DragRace race;
            public VehicleController player, rival;
            public DragDriver playerAi, rivalAi;
            /// <summary>null でなければ、プレイヤーの車は AI ではなくこの関数の指示で走る（反則を試す用）。</summary>
            public System.Func<DragRace, VehicleController, DriverCommand> manual;
        }

        /// <summary>ゼロヨンのシーンを読み込み、プレイヤーの車にも AI を乗せる（物理と進行はテストから進める）。</summary>
        static IEnumerator Prepare(Setup s, int playerLevel, int rivalLevel, DragFormat format = DragFormat.Single,
                                   DragSignalKind signal = DragSignalKind.Tree, string playerCar = null, string rivalCar = null)
        {
            GameProfile.Current.dragLevel = rivalLevel;
            GameProfile.Current.dragFormat = format == DragFormat.BestOfThree ? 1 : 0;
            GameProfile.Current.dragSignal = signal == DragSignalKind.Flagger ? 1 : 0;
            if (playerCar != null) GameProfile.Current.currentCar = playerCar;
            GameProfile.Save();
            yield return SceneManager.LoadSceneAsync("DragRace", LoadSceneMode.Single);
            yield return null;
            s.race = Object.FindAnyObjectByType<DragRace>();
            Assert.IsNotNull(s.race, "シーンにゼロヨンがある（無ければ、すべてのシーンを作り直す）");
            s.player = s.race.player;
            s.rival = s.race.opponent;
            if (rivalCar != null)
            {
                s.rival.spec = CarCatalog.Create(rivalCar);
                s.rival.Setup();
            }
            Physics.simulationMode = SimulationMode.Script;
            s.player.GetComponent<PlayerDriverInput>().enabled = false;
            s.playerAi = s.player.gameObject.AddComponent<DragDriver>();
            s.playerAi.skill = DragSkill.Level(playerLevel);
            s.playerAi.externalStepping = true;
            s.rivalAi = s.rival.GetComponent<DragDriver>();
            s.rivalAi.externalStepping = true;
            s.player.externalStepping = s.rival.externalStepping = true;
            s.race.externalStepping = true;
            s.race.seed = 12345;
            s.race.Reinitialize();
            Physics.SyncTransforms();
            // コースの設計図（TrackLibrary）を変えたら、シーンを作り直さないと古いコースのまま
            TrackDefinition expected = TrackLibrary.CreateDragStrip();
            string hint = "DragRace のシーンが古い（MOCER > セットアップ > すべてのシーンを作成（作り直し） で作り直す）";
            Assert.AreEqual(expected.id, s.race.Definition.id, hint);
            Assert.AreEqual(expected.finishDistance, s.race.Definition.finishDistance, 1e-3f, hint);
        }

        static void Step(Setup s)
        {
            s.player.command = s.manual != null ? s.manual(s.race, s.player) : s.playerAi.Drive(Dt);
            s.rival.command = s.rivalAi.Drive(Dt);
            s.player.Step(Dt);
            s.rival.Step(Dt);
            Physics.Simulate(Dt);
            s.race.Tick(Dt);
        }

        /// <summary>勝負が終わるまで（または until が true になるまで）進める。</summary>
        static void RunUntil(Setup s, System.Func<bool> until, float maxSeconds = 200f)
        {
            for (float t = 0f; t < maxSeconds; t += Dt)
            {
                Step(s);
                if (until()) return;
            }
            Assert.Fail($"{maxSeconds} 秒たっても終わらない（{s.race.State} {s.race.Heat + 1}本目）");
        }

        static string Describe(DragRace r)
        {
            string Run(DragRun x) => $"反応{x.startTime:0.000} 60ft{x.sixtyFootTime:0.000} 200m{x.halfTime:0.000} ET{x.Elapsed:0.000}({x.trapSpeedKmh:0}km/h) 反則{x.foul} 距離{x.distance:0.0}m";
            return $"{r.Heat + 1}本目 {r.State} プレイヤー[{Run(r.PlayerRun)}] 相手[{Run(r.OpponentRun)}] 判定:{r.LastHeat?.reason}";
        }

        static void Capture(string path, int width = 1280, int height = 720)
        {
            foreach (Canvas c in new[] { Object.FindAnyObjectByType<TelemetryHUD>()?.Canvas, Object.FindAnyObjectByType<DragHUD>()?.Canvas })
            {
                if (c == null) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = Camera.main;
                c.planeDistance = 0.5f;
            }
            Object.FindAnyObjectByType<DragHUD>()?.Refresh();
            Canvas.ForceUpdateCanvases();
            SkidPadSceneTestsCapture.Save(Camera.main, path, width, height);
        }

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator AIどうしで1本勝負を走りきり_賞金と記録が残る()
        {
            var s = new Setup();
            yield return Prepare(s, playerLevel: 2, rivalLevel: 0);
            long moneyBefore = GameProfile.Current.money;
            var log = new StringBuilder();
            bool shotTree = false, shotRun = false, shotBanner = false;
            float maxLaneError = 0f;
            for (float t = 0f; t < 120f && s.race.State != DragRace.Phase.Finished; t += Dt)
            {
                Step(s);
                DragRace r = s.race;
                if (r.State == DragRace.Phase.Running && !r.PlayerRun.finished)
                    maxLaneError = Mathf.Max(maxLaneError, Mathf.Abs(Mathf.Abs(s.player.Body.position.x) - TrackLibrary.DragLaneOffset));
                if (!shotTree && r.State == DragRace.Phase.Signal && r.SignalClock > 1.1f) { shotTree = true; yield return null; Capture("Logs/drag_tree.png"); }
                if (!shotRun && r.State == DragRace.Phase.Running && r.SinceGo > 2.5f) { shotRun = true; yield return null; Capture("Logs/drag_running.png"); }
                if (!shotBanner && r.State == DragRace.Phase.HeatResult) { shotBanner = true; log.Append(Describe(r)); yield return null; Capture("Logs/drag_heat.png"); }
            }
            DragRace race = s.race;
            yield return null;
            Capture("Logs/drag_result.png");
            Debug.Log($"[SCENARIO] ゼロヨン 走り屋 vs ルーキー: {log} 結果 {(race.Won == true ? "勝ち" : "負け")} 賞金¥{race.Prize:N0}+¥{race.Bonus:N0} 車線のずれ最大 {maxLaneError:0.00}m");

            Assert.AreEqual(DragRace.Phase.Finished, race.State, "勝負が終わる");
            Assert.AreEqual(1, race.Heats.Count, "1 本勝負は 1 本で終わる");
            Assert.AreEqual(DragFoul.None, race.PlayerRun.foul, "プレイヤー（AI）は反則しない");
            Assert.AreEqual(DragFoul.None, race.OpponentRun.foul, "相手は反則しない");
            Assert.IsTrue(race.PlayerRun.finished && race.OpponentRun.finished, "2 台ともゴールする");
            Assert.IsTrue(race.Won == true, "反応・発進・シフトが上手い走り屋が勝つ");
            Assert.That(race.PlayerRun.startTime, Is.InRange(0.15f, 0.8f), "反応時間（合図から 0.3m 動くまで）");
            Assert.That(race.PlayerRun.Elapsed, Is.InRange(12.5f, 15.5f), "ET（ノーマルの車の 400m）");
            Assert.That(race.PlayerRun.sixtyFootTime, Is.InRange(1.8f, 3.4f), "60ft");
            Assert.Less(maxLaneError, 0.6f, "車線の真ん中をまっすぐ走る");
            Assert.AreEqual(moneyBefore + race.Prize + race.Bonus, GameProfile.Current.money, "賞金が所持金に入る");
            Assert.Greater(race.Bonus, 0, "初めて勝ったのでボーナスが出る");

            GameProfile.Reload();
            EventRecord wins = GameProfile.Current.FindRecord(DragRules.RecordId(TrackLibrary.DragId, DragFormat.Single, 0));
            Assert.IsNotNull(wins);
            Assert.AreEqual(1, wins.bestScore, "勝った回数が記録される");
            EventRecord et = GameProfile.Current.FindRecord(DragRules.TimeRecordId(TrackLibrary.DragId, GameProfile.Current.currentCar));
            Assert.IsNotNull(et, "車ごとのいちばん速いタイムが記録される");
            Assert.AreEqual(race.PlayerRun.Elapsed, et.bestTime, 1e-3f);
        }

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator 三本勝負は1本ごとに車線を入れ替え_2勝で終わる()
        {
            var s = new Setup();
            yield return Prepare(s, playerLevel: 0, rivalLevel: 2, format: DragFormat.BestOfThree, signal: DragSignalKind.Flagger);
            var lanes = new StringBuilder();
            int lastHeat = -1;
            bool shotFlagger = false;
            for (float t = 0f; t < 200f && s.race.State != DragRace.Phase.Finished; t += Dt)
            {
                Step(s);
                DragRace r = s.race;
                if (r.State == DragRace.Phase.Signal && r.Heat != lastHeat)
                {
                    lastHeat = r.Heat;
                    // プレイヤーの車がいる側（左 = -）が、本ごとに入れ替わる
                    float x = s.player.Body.position.x;
                    lanes.Append(x < 0f ? "左" : "右");
                    Assert.AreEqual(r.PlayerOnLeft, x < 0f, $"{r.Heat + 1}本目の車線");
                }
                if (!shotFlagger && r.State == DragRace.Phase.Signal && r.SinceGo > -0.3f) { shotFlagger = true; yield return null; Capture("Logs/drag_flagger.png"); }
            }
            DragRace race = s.race;
            var heats = new StringBuilder();
            foreach (DragHeatResult h in race.Heats) heats.Append($" [{(h.playerWon ? "プレイヤー" : "相手")} {h.reason}]");
            Debug.Log($"[SCENARIO] ゼロヨン 3本勝負 ルーキー vs 走り屋（振り下ろし）: 車線 {lanes}{heats} → {race.PlayerWins}-{race.OpponentWins}");
            Assert.AreEqual(DragRace.Phase.Finished, race.State);
            Assert.IsTrue(race.Won == false, "反応も発進も遅いルーキーは、走り屋に勝てない");
            Assert.AreEqual(2, race.OpponentWins, "2 勝した方の勝ち");
            Assert.AreEqual(2, race.Heats.Count, "2-0 なら 3 本目は走らない");
            Assert.AreEqual("左右", lanes.ToString(), "2 本目は車線を入れ替える");
            Assert.AreEqual(DragRules.Prize(2, DragFormat.BestOfThree, false), race.Prize, "負けても参加ぶんの賞金");
        }

        /// <summary>
        /// 6 台を、走り屋の AI（反応 0.18 秒・回転 6000rpm で発進）で 1 本ずつ走らせたときの ET [秒]（2026-12-05、駆動ロスを入れたあとに測った値）。
        /// 物理や車の性能を変えて、ここから大きくずれたら知らせる（変えたのがわざとなら、値を測り直して書きかえる）。
        /// </summary>
        static readonly (string id, float et)[] ExpectedEt =
        {
            ("kaze200t", 14.21f), ("tsumuji16v", 14.95f), ("kogarashi", 14.71f), ("hibari", 13.67f), ("ikazuchi", 12.94f), ("oboro", 13.57f)
        };

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator 六台のゼロヨンのタイムが大きく変わっていない_MTのいちばん速い回転で上げるとATと同じか速い()
        {
            var s = new Setup();
            yield return Prepare(s, playerLevel: 2, rivalLevel: 0);
            var log = new StringBuilder();
            var failures = new StringBuilder();
            foreach ((string id, float expected) in ExpectedEt)
            {
                float mt = 0f, at = 0f;
                foreach (bool automatic in new[] { false, true })
                {
                    s.player.spec = CarCatalog.Create(id);
                    s.player.Setup();
                    s.playerAi.automatic = automatic;
                    s.race.Reinitialize();
                    RunUntil(s, () => s.race.State == DragRace.Phase.HeatResult, 60f);
                    DragRun run = s.race.PlayerRun;
                    Assert.IsTrue(run.finished && run.foul == DragFoul.None, $"{id} が反則なしでゴールする: {Describe(s.race)}");
                    if (automatic) at = run.Elapsed; else mt = run.Elapsed;
                    if (!automatic) log.Append($"\n   {CarCatalog.Find(id).name,-13} 反応{run.startTime:0.000} 60ft{run.sixtyFootTime:0.000} 200m{run.halfTime:0.000} ET{run.Elapsed:0.000}秒 {run.trapSpeedKmh:0}km/h");
                }
                log.Append($"  AT {at:0.000}秒（MT との差 {at - mt:+0.000;-0.000}）");
                if (mt > at + 0.05f) failures.Append($"\n{id}: MT {mt:0.000} が AT {at:0.000} より遅い");
                if (expected > 0f && Mathf.Abs(mt - expected) > 0.3f) failures.Append($"\n{id}: ET {mt:0.000} が、前に測った {expected:0.000} から 0.3 秒より大きくずれた");
            }
            Debug.Log("[SCENARIO] ゼロヨン 6台のタイム（走り屋の AI・MT）:" + log);
            Assert.IsEmpty(failures.ToString(), failures.ToString());
        }

        [UnityTest]
        public IEnumerator 合図の前に動いたらフライングで_その場で負け()
        {
            var s = new Setup();
            yield return Prepare(s, playerLevel: 1, rivalLevel: 1);
            // 合図の手順が始まったら、待たずにアクセルを踏む
            s.manual = (r, car) => r.State == DragRace.Phase.Signal || r.State == DragRace.Phase.Running
                ? new DriverCommand { throttle = 1f }
                : DriverCommand.Stop(car.ForwardSpeed);
            RunUntil(s, () => s.race.State == DragRace.Phase.HeatResult, 30f);
            DragRace race = s.race;
            yield return null;
            Capture("Logs/drag_jumpstart.png");
            Debug.Log($"[SCENARIO] ゼロヨン フライング: {Describe(race)}");
            Assert.AreEqual(DragFoul.JumpStart, race.PlayerRun.foul);
            Assert.Less(race.PlayerRun.foulTime, 0f, "合図より前");
            Assert.Less(race.SinceGo, 0f, "合図を待たずに、その場で勝負が決まる");
            Assert.IsFalse(race.LastHeat.playerWon);
            StringAssert.Contains("フライング", race.LastHeat.reason);
        }

        [UnityTest]
        public IEnumerator センターラインを越えたら_その場で負け()
        {
            var s = new Setup();
            yield return Prepare(s, playerLevel: 1, rivalLevel: 1);
            // 合図のあと、相手の車線の方へハンドルを少し切ったまま走る
            s.manual = (r, car) =>
            {
                if (r.State == DragRace.Phase.Signal) return new DriverCommand { handbrake = 1f, throttle = 0.6f };
                if (r.State == DragRace.Phase.Running && !r.PlayerRun.finished)
                    return new DriverCommand { throttle = 1f, steer = r.PlayerOnLeft ? 0.08f : -0.08f };
                return DriverCommand.Stop(car.ForwardSpeed);
            };
            RunUntil(s, () => s.race.State == DragRace.Phase.HeatResult, 40f);
            DragRace race = s.race;
            Debug.Log($"[SCENARIO] ゼロヨン はみ出し: {Describe(race)}");
            Assert.AreEqual(DragFoul.CrossedCenter, race.PlayerRun.foul);
            Assert.Greater(race.PlayerRun.foulTime, 0f, "合図のあと");
            Assert.IsFalse(race.LastHeat.playerWon);
            Assert.IsFalse(race.OpponentRun.finished, "相手のゴールを待たずに、その場で決まる");
        }

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator スタートの信号の柱と振り下ろす人が_合図の時計どおりに光り動く()
        {
            var s = new Setup();
            yield return Prepare(s, playerLevel: 2, rivalLevel: 0, format: DragFormat.BestOfThree, signal: DragSignalKind.Tree);
            DragStartProps props = Object.FindAnyObjectByType<DragStartProps>();
            Assert.IsNotNull(props, "シーンに合図の物（信号の柱・振り下ろす人）がある（無ければ、すべてのシーンを作り直す）");
            Assert.AreEqual(0, props.GetComponentsInChildren<Collider>(true).Length, "当たり判定はない");
            var log = new StringBuilder("[SCENARIO] ゼロヨンの合図の物:");

            foreach (DragSignalKind kind in new[] { DragSignalKind.Tree, DragSignalKind.Flagger })
            {
                GameProfile.Current.dragSignal = kind == DragSignalKind.Flagger ? 1 : 0;
                s.race.Reinitialize();
                bool tree = kind == DragSignalKind.Tree;
                string name = tree ? "tree" : "flagger";
                // 1 本目はプレイヤーが左の車線、2 本目は右の車線
                for (int heat = 0; heat < 2; heat++)
                {
                    if (s.race.State != DragRace.Phase.Staging)
                        RunUntil(s, () => s.race.State == DragRace.Phase.Staging, 60f);
                    string lane = s.race.PlayerOnLeft ? "left" : "right";
                    props.Refresh();
                    Assert.AreEqual(tree, props.tree.activeSelf, "信号の柱は、柱の合図のときだけ出す");
                    Assert.AreEqual(!tree, props.flagger.activeSelf, "振り下ろす人は、振り下ろしの合図のときだけ出す");
                    if (tree)
                    {
                        Assert.IsTrue(props.IsLit(true, DragStartProps.PreStage) && props.IsLit(false, DragStartProps.PreStage), "並んだら、並ぶ準備のランプが点く");
                        Assert.IsFalse(props.IsLit(true, DragStartProps.Amber1), "並んでいる間は、黄色は消えている");
                    }
                    else Assert.AreEqual(DragStartProps.ArmDown, props.ArmAngle, 1f, "並んでいる間は、腕を下ろしている");

                    // 合図の前（柱: 黄色が 3 つ点いた所。人: 腕を上げて構えた所）
                    float before = tree ? 1.2f : DragStartSignal.FlaggerRaise + 0.3f;
                    RunUntil(s, () => s.race.State == DragRace.Phase.Signal && s.race.SignalClock >= before, 30f);
                    props.Refresh();
                    if (tree)
                    {
                        foreach (bool left in new[] { true, false })
                        {
                            Assert.IsTrue(props.IsLit(left, DragStartProps.Stage), "合図の手順が始まると、並んだランプが点く");
                            for (int i = 0; i < 3; i++) Assert.IsTrue(props.IsLit(left, DragStartProps.Amber1 + i), $"黄色 {i + 1} が点いている");
                            Assert.IsFalse(props.IsLit(left, DragStartProps.Green), "まだ緑ではない");
                        }
                    }
                    else
                    {
                        Assert.AreEqual(DragStartProps.ArmUp, props.ArmAngle, 1f, "腕を上げて構えている");
                        Assert.AreEqual(props.stickReady, props.sticks[0].sharedMaterial, "光る棒は白");
                    }
                    for (int f = 0; f < 30; f++) yield return null; // カメラが車の後ろに落ち着くまで
                    Capture($"Logs/drag_{name}_{lane}.png");

                    // 合図のあと
                    RunUntil(s, () => s.race.SinceGo >= 0.3f, 30f);
                    props.Refresh();
                    if (tree)
                    {
                        Assert.IsTrue(props.IsLit(true, DragStartProps.Green) && props.IsLit(false, DragStartProps.Green), "合図で両方の車線の緑が点く");
                        Assert.IsFalse(props.IsLit(true, DragStartProps.Amber1), "緑のときは黄色が消える");
                    }
                    else
                    {
                        Assert.AreEqual(DragStartProps.ArmDown, props.ArmAngle, 1f, "合図で腕を振り下ろした");
                        Assert.AreEqual(props.greenOn, props.sticks[0].sharedMaterial, "振り下ろした瞬間に、光る棒が緑になる");
                        yield return null;
                        Capture($"Logs/drag_{name}_go_{lane}.png");
                    }
                    log.Append($"\n   {name} {heat + 1}本目（{lane}）: 並ぶ・合図の前・合図のあと すべて OK");
                    RunUntil(s, () => s.race.State == DragRace.Phase.HeatResult, 60f);
                }
            }
            Debug.Log(log.ToString());
        }

        [UnityTest]
        public IEnumerator プレイヤーの車はMTで始まり_ATに切り替えると次もATで始まる()
        {
            // プレイヤーが自分で運転するとき（AI を乗せない）の変速を確かめる
            GameProfile.Current.dragLevel = 0;
            GameProfile.Save();
            yield return SceneManager.LoadSceneAsync("DragRace", LoadSceneMode.Single);
            yield return null;
            DragRace race = Object.FindAnyObjectByType<DragRace>();
            Assert.IsNotNull(race, "シーンにゼロヨンがある（無ければ、すべてのシーンを作り直す）");
            VehicleController car = race.player;
            yield return new WaitForFixedUpdate();
            Assert.IsFalse(car.Powertrain.AutoShift, "ゼロヨンはふだん MT で始まる");
            Assert.AreEqual(1, car.Powertrain.Gear, "1 速から");

            car.ToggleAutoShift(); // M キーを押したのと同じ
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(1, GameProfile.Current.dragShift, "AT にしたことをセーブに覚える");
            race.BeginMatch(); // Enter でやり直し
            Assert.IsTrue(car.Powertrain.AutoShift, "やり直しても AT のまま");

            car.ToggleAutoShift(); // MT に戻す
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(0, GameProfile.Current.dragShift, "MT に戻したことも覚える");
            Debug.Log("[SCENARIO] ゼロヨンの変速: はじめは MT、M で AT にするとセーブに残り、やり直しても AT");
        }

        [UnityTest]
        public IEnumerator ブレーキを踏んで待っても_ATがバックに入らない_サイドブレーキで待って発進できる()
        {
            var s = new Setup();
            yield return Prepare(s, playerLevel: 1, rivalLevel: 1);
            // AT にする（AT の「止まってブレーキを踏み続けるとバック」を試すため。
            // 合図の手順が始まるときに、AI の運転手が automatic の値で AT / MT を決め直すので、そちらで AT にする）
            s.playerAi.automatic = true;
            s.player.Powertrain.AutoShift = true;
            float minGear = 9f, minDistance = 0f;
            bool alwaysAutomatic = true;
            // 合図まではブレーキだけを踏んで待ち、合図の 1 秒前からサイドブレーキ＋アクセルで回転を上げ、合図で離す
            s.manual = (r, car) =>
            {
                if (r.State == DragRace.Phase.Signal)
                    return r.SinceGo < -1f ? new DriverCommand { brake = 1f } : new DriverCommand { handbrake = 1f, throttle = 1f };
                if (r.State == DragRace.Phase.Running) return new DriverCommand { throttle = 1f };
                return DriverCommand.Stop(car.ForwardSpeed);
            };
            float rpmAtGo = 0f;
            for (float t = 0f; t < 20f && !s.race.PlayerRun.started; t += Dt)
            {
                Step(s);
                if (s.race.State == DragRace.Phase.Signal)
                {
                    alwaysAutomatic &= s.player.Powertrain.AutoShift;
                    minGear = Mathf.Min(minGear, s.player.Powertrain.Gear);
                    minDistance = Mathf.Min(minDistance, s.race.PlayerDistance);
                    rpmAtGo = s.player.Powertrain.EngineRpm;
                }
            }
            DragRace race = s.race;
            Debug.Log($"[SCENARIO] ゼロヨン ブレーキで待つ: いちばん低いギア {minGear} いちばん下がった {minDistance:0.00}m 合図の瞬間の回転 {rpmAtGo:0} 反応 {race.PlayerRun.startTime:0.000}秒");
            Assert.IsTrue(alwaysAutomatic, "待っている間ずっと AT（MT だと、バックの仕組みがもともと働かないので試せない）");
            Assert.GreaterOrEqual(minGear, 1f, "バックに入らない");
            Assert.Greater(minDistance, -0.1f, "後ろへ動かない");
            Assert.AreEqual(DragFoul.None, race.PlayerRun.foul, "フライングにならない");
            Assert.Greater(rpmAtGo, 5000f, "サイドブレーキでクラッチが切れて、回転が上がっている");
            Assert.That(race.PlayerRun.startTime, Is.InRange(0f, 0.6f), "合図で離すと、すぐ動き出す");
        }

        [UnityTest]
        public IEnumerator 発進の回転を決めておくと_キーボードのように全開で待っても_その回転で発進する()
        {
            // ガレージのセッティングで「発進の回転」（ローンチコントロール）を 4500rpm にしておく
            GameProfile.Current.tuning.launchRpm = 4500f;
            var s = new Setup();
            yield return Prepare(s, playerLevel: 1, rivalLevel: 1);
            Assert.AreEqual(4500f, s.player.spec.engine.launchControlRpm, 1e-3f, "ガレージのセッティングが、ゼロヨンの車に入る");
            Assert.AreEqual(0f, s.rival.spec.engine.launchControlRpm, "相手の車（AI）は使わない");
            // キーボードと同じ操作: アクセルは 0 か 1 だけ。サイドブレーキ＋アクセル全開で待ち、合図でサイドブレーキを離す
            s.manual = (r, car) =>
            {
                if (r.State == DragRace.Phase.Signal) return new DriverCommand { handbrake = 1f, throttle = 1f };
                if (r.State == DragRace.Phase.Running) return new DriverCommand { throttle = 1f };
                return DriverCommand.Stop(car.ForwardSpeed);
            };
            float maxWaiting = 0f, rpmAtGo = 0f;
            bool activeWhileWaiting = true;
            for (float t = 0f; t < 20f && !s.race.PlayerRun.started; t += Dt)
            {
                Step(s);
                // 合図の 1 秒前から（回転が上がりきってから）を見る
                if (s.race.State == DragRace.Phase.Signal && s.race.SinceGo > -1f)
                {
                    maxWaiting = Mathf.Max(maxWaiting, s.player.Powertrain.EngineRpm);
                    activeWhileWaiting &= s.player.Powertrain.LaunchControlActive;
                    rpmAtGo = s.player.Powertrain.EngineRpm;
                }
            }
            DragRace race = s.race;
            RunUntil(s, () => race.PlayerRun.sixtyFootTime > 0f, 20f);
            bool activeAfter = s.player.Powertrain.LaunchControlActive;
            Debug.Log($"[SCENARIO] ゼロヨン ローンチコントロール 4500rpm（キーボードの操作）: 待っている間のいちばん高い回転 {maxWaiting:0} 合図の瞬間 {rpmAtGo:0} "
                      + $"反応 {race.PlayerRun.startTime:0.000}秒 60ft {race.PlayerRun.sixtyFootTime:0.000}秒");
            Assert.IsTrue(activeWhileWaiting, "待っている間はずっと効いている");
            Assert.Less(maxWaiting, 4500f + 250f, "全開で待っても、発進の回転を大きく超えない");
            Assert.Greater(rpmAtGo, 4500f - 500f, "発進の回転の近くで待てている");
            Assert.AreEqual(DragFoul.None, race.PlayerRun.foul, "フライングにならない");
            Assert.IsFalse(activeAfter, "走り出したら外れる");
            Assert.That(race.PlayerRun.sixtyFootTime, Is.InRange(1.5f, 3.5f), "ふつうに発進できる");
        }
    }
}
