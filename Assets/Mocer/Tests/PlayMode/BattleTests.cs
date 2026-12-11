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
    /// <summary>峠バトル（先行・後追い）を、プレイヤーの車もAIに運転させて最後まで通す。</summary>
    public class BattleTests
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
            public TougeBattle battle;
            public VehicleController player, rival;
            public AIDriver playerAi, rivalAi;
        }

        /// <summary>バトルのシーンを読み込み、プレイヤーの車にもAIを乗せる（物理と進行はテストから進める）。</summary>
        static IEnumerator Prepare(int playerLevel, int rivalLevel, Setup s)
        {
            GameProfile.Current.battleLevel = rivalLevel;
            GameProfile.Save();
            yield return SceneManager.LoadSceneAsync("TougeBattle", LoadSceneMode.Single);
            yield return null;
            s.battle = Object.FindAnyObjectByType<TougeBattle>();
            Assert.IsNotNull(s.battle, "シーンに峠バトルがある");
            s.player = s.battle.player;
            s.rival = s.battle.opponent;
            Physics.simulationMode = SimulationMode.Script;
            s.player.GetComponent<PlayerDriverInput>().enabled = false;
            s.playerAi = s.player.gameObject.AddComponent<AIDriver>();
            s.playerAi.track = s.battle.track;
            s.playerAi.skill = AISkill.Level(playerLevel);
            s.playerAi.externalStepping = true;
            s.rivalAi = s.rival.GetComponent<AIDriver>();
            s.rivalAi.externalStepping = true;
            s.player.externalStepping = s.rival.externalStepping = true;
            s.battle.externalStepping = true;
            // プレイヤー側のAIも止めたり動かしたりできるよう、作り直してから始める
            typeof(TougeBattle).GetField("initialized", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(s.battle, false);
            s.battle.Initialize();
            s.battle.BeginBattle();
            s.player.Powertrain.AutoShift = s.rival.Powertrain.AutoShift = true;
            Physics.SyncTransforms();
            contactLog.Clear();
            lastContacts = 0;
            nextTrace = 0f;
        }

        static readonly StringBuilder contactLog = new StringBuilder();
        static int lastContacts;
        static float nextTrace;

        /// <summary>1ステップ進める。ぶつかったときと10秒ごとに、2台の様子を記録する。</summary>
        static void Step(Setup s)
        {
            s.player.command = s.playerAi.Drive(Dt);
            s.rival.command = s.rivalAi.Drive(Dt);
            s.player.Step(Dt);
            s.rival.Step(Dt);
            Physics.Simulate(Dt);
            s.battle.Tick(Dt);
            int contacts = s.player.CarContactCount + s.rival.CarContactCount;
            TougeBattle b = s.battle;
            string State() => $"{b.Heat + 1}本目 {b.State} {b.HeatTime:0.0}s 差{b.GapMeters:+0.0;-0.0}m プレイヤー{b.PlayerProgress.Progress:0}m {s.player.SpeedKmh:0}km/h(目標{s.playerAi.TargetSpeedKmh:0}{(s.playerAi.Following ? " 追従" : "")}) AI{b.OpponentProgress.Progress:0}m {s.rival.SpeedKmh:0}km/h(目標{s.rivalAi.TargetSpeedKmh:0}{(s.rivalAi.Following ? " 追従" : "")})";
            if (contacts != lastContacts) { contactLog.Append($"\n   接触: {State()}"); lastContacts = contacts; }
            if (b.State == TougeBattle.Phase.Running && b.HeatTime >= nextTrace) { contactLog.Append($"\n   様子: {State()}"); nextTrace = b.HeatTime + 10f; }
            if (b.State == TougeBattle.Phase.Countdown && Mathf.Repeat(b.CountdownLeft, 0.5f) < Dt * 0.99f)
                contactLog.Append($"\n   待機: 残り{b.CountdownLeft:0.0}s {State()} 位置 プレイヤー{s.player.Body.position} AI{s.rival.Body.position} ブレーキ{s.player.command.brake:0.0}/{s.rival.command.brake:0.0}");
            if (b.State != TougeBattle.Phase.Running) nextTrace = 0f;
        }

        static string Describe(TougeBattle b)
        {
            var text = new StringBuilder();
            for (int i = 0; i < b.Heats.Count; i++)
            {
                HeatResult h = b.Heats[i];
                text.Append($" [{i + 1}本目 {(h.playerLeads ? "プレイヤー先行" : "AI先行")} 差{h.gap:+0.00;-0.00}秒 {(h.playerWon ? "プレイヤー" : "AI")}の勝ち{(h.playerFinished ? "" : " プレイヤーDNF")}{(h.opponentFinished ? "" : " AI DNF")}]");
            }
            return text + $" 合計{b.Total:+0.00;-0.00}秒 → {b.Outcome} 賞金¥{b.Prize:N0}+¥{b.Bonus:N0}";
        }

        static void Capture(string path, int width = 1280, int height = 720)
        {
            foreach (Canvas c in new[] { Object.FindAnyObjectByType<TelemetryHUD>()?.Canvas, Object.FindAnyObjectByType<BattleHUD>()?.Canvas })
            {
                if (c == null) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = Camera.main;
                c.planeDistance = 0.5f;
            }
            Object.FindAnyObjectByType<BattleHUD>()?.Refresh();
            Canvas.ForceUpdateCanvases();
            SkidPadSceneTestsCapture.Save(Camera.main, path, width, height);
        }

        [UnityTest]
        [Timeout(900000)] // 峠（約3.5km）を2台で走るので、ふつうの上限（3分）では足りないことがある
        public IEnumerator 同じ強さのAI同士なら_2本走って接戦になり_賞金が出る()
        {
            var s = new Setup();
            yield return Prepare(1, 1, s);
            long moneyBefore = GameProfile.Current.money;
            bool shotCountdown = false, shotRunning = false, shotBanner = false;
            for (float t = 0f; t < 560f && !s.battle.Outcome.HasValue; t += Dt)
            {
                Step(s);
                if (!shotCountdown && s.battle.State == TougeBattle.Phase.Countdown && s.battle.CountdownLeft < 2.5f) { shotCountdown = true; yield return null; Capture("Logs/battle_countdown.png"); }
                if (!shotRunning && s.battle.State == TougeBattle.Phase.Running && s.battle.HeatTime > 20f) { shotRunning = true; yield return null; Capture("Logs/battle_running.png"); Capture("Logs/battle_running_tall.png", 2000, 1584); }
                if (!shotBanner && s.battle.State == TougeBattle.Phase.HeatResult) { shotBanner = true; yield return null; Capture("Logs/battle_heat.png"); }
            }
            yield return null;
            Capture("Logs/battle_result.png");
            TougeBattle b = s.battle;
            Debug.Log($"[SCENARIO] バトル 中級どうし:{Describe(b)} 接触 プレイヤー{s.player.CarContactCount}回 AI{s.rival.CarContactCount}回 所持金 ¥{moneyBefore:N0}→¥{GameProfile.Current.money:N0}{contactLog}");
            yield return Unload();

            Assert.IsTrue(b.Outcome.HasValue, "バトルが最後まで終わる");
            Assert.AreEqual(2, b.Heats.Count, "2本走る");
            foreach (HeatResult h in b.Heats) Assert.IsTrue(h.playerFinished && h.opponentFinished, "どちらもゴールできる");
            // 2026-12-08 に峠を 12m に広げ、AI が走行ラインを走るようにしてからは、後追いは前の車の急ブレーキに備えて少し間を空けるので、
            // 差は 3 秒ほどになった（前は 2.5 秒まで）
            // 2026-12-11 に霧坂のスタート直後をドリフトのコーナーにしたので、後追いが安全な間隔を取る所が増え、差が少し大きい（1 本目 +3.8 秒・2 本目 +3.8 秒で、合計はほぼ 0）
            Assert.That(b.Heats[0].gap, Is.InRange(-1f, 4.5f), "同じ強さなら、先行と後追いの差はスタートの間隔くらい");
            Assert.Less(Mathf.Abs(b.Total), 1.5f, "同じ強さなら接戦になる");
            Assert.AreEqual(0, s.player.CarContactCount + s.rival.CarContactCount, "ぶつからない");
            Assert.AreEqual(0, s.player.WallHitCount + s.rival.WallHitCount, "ゴール後も含めて、壁にぶつからない");
            Assert.AreEqual(moneyBefore + b.Prize + b.Bonus, GameProfile.Current.money, "賞金が所持金に入る");
            GameProfile.Reload();
            Assert.AreEqual(1, GameProfile.Current.FindRecord(BattleRules.RecordId(TrackLibrary.TougeId, 1)).runs, "記録がセーブされる");
        }

        [UnityTest]
        [Timeout(900000)] // 峠（約3.5km）を2台で走るので、ふつうの上限（3分）では足りないことがある
        public IEnumerator 勝つと賞金と初勝利ボーナスが出て_2回目はボーナスなし()
        {
            var s = new Setup();
            yield return Prepare(2, 0, s); // プレイヤー側=走り屋、相手=ルーキー
            long money0 = GameProfile.Current.money;
            for (float t = 0f; t < 560f && !s.battle.Outcome.HasValue; t += Dt) Step(s);
            TougeBattle b = s.battle;
            BattleOutcome first = b.Outcome.Value;
            long prize1 = b.Prize, bonus1 = b.Bonus;
            long money1 = GameProfile.Current.money;
            Debug.Log($"[SCENARIO] バトル 走り屋 vs ルーキー（1回目）:{Describe(b)}");
            // もう一度（Enter と同じ）
            b.BeginBattle();
            for (float t = 0f; t < 560f && !b.Outcome.HasValue; t += Dt) Step(s);
            BattleOutcome second = b.Outcome.Value;
            long bonus2 = b.Bonus;
            Debug.Log($"[SCENARIO] バトル 走り屋 vs ルーキー（2回目）:{Describe(b)} 接触 {s.player.CarContactCount + s.rival.CarContactCount}回");
            int contacts = s.player.CarContactCount + s.rival.CarContactCount;
            yield return Unload();
            GameProfile.Reload();
            EventRecord record = GameProfile.Current.FindRecord(BattleRules.RecordId(TrackLibrary.TougeId, 0));

            Assert.AreEqual(BattleOutcome.Win, first, "走り屋はルーキーに勝つ");
            Assert.AreEqual(30000, prize1, "ルーキーに勝った賞金");
            Assert.AreEqual(15000, bonus1, "初めて勝ったボーナス（5割）");
            Assert.AreEqual(money0 + prize1 + bonus1, money1, "賞金とボーナスが所持金に入る");
            Assert.AreEqual(BattleOutcome.Win, second);
            Assert.AreEqual(0, bonus2, "2回目はボーナスなし");
            Assert.AreEqual(2, record.bestScore, "勝った回数");
            Assert.AreEqual(2, record.runs);
            Assert.AreEqual(0, contacts, "ぶつからない");
        }

        [UnityTest]
        public IEnumerator 前でスピンして横を向いた車にふさがれても_AIはバックして抜いていく()
        {
            // 2026-12-10、ユーザー: 「相手の前でスピンしてしまった時に、私の車が邪魔で進めなくなっていることがありました。
            // そういう場合にはきちんとバックをして、追い抜いていくようにすることはできない？」
            var s = new Setup();
            yield return Prepare(1, 2, s);
            var path = s.battle.track.Path;
            float d0 = 700f;
            TrackFrame f = path.Evaluate(d0);
            // プレイヤーの車: 道の真ん中で、横を向いて止まっている（スピンしたあと）
            s.player.Teleport(f.position + f.up * 0.05f, Quaternion.LookRotation(f.right, f.up));
            // AI: その 6m 後ろ（車の中心どうし。すき間は約 2m）で、同じ横の位置に止まっている
            TrackFrame b = path.Evaluate(d0 - 6f);
            s.rival.Teleport(b.position + b.up * 0.05f, b.Rotation);
            s.rivalAi.ResetProgress(d0 - 6f);
            s.rivalAi.hold = false;
            s.playerAi.hold = true;
            Physics.SyncTransforms();
            bool passed = false;
            float passedAt = -1f;
            for (float t = 0f; t < 25f && !passed; t += Dt)
            {
                s.player.command = DriverCommand.Stop(s.player.ForwardSpeed);
                s.rival.command = s.rivalAi.Drive(Dt);
                s.player.Step(Dt);
                s.rival.Step(Dt);
                Physics.Simulate(Dt);
                var rp = path.Project(s.rival.Body.position, d0, 40f);
                float ahead = path.DeltaDistance(d0, rp.distance);
                if (ahead > 8f) { passed = true; passedAt = t; }
                if (Mathf.Repeat(t, 0.5f) < Dt)
                    contactLog.Append($"\n   {t:0.0}s 前後{ahead:+0.0;-0.0}m 横{rp.lateral:+0.0;-0.0} 向き{Vector3.SignedAngle(path.Evaluate(rp.distance).forward, s.rival.transform.forward, Vector3.up):0}° {s.rival.ForwardSpeed * 3.6f:0}km/h ギア{s.rival.Powertrain.Gear} 目標{s.rivalAi.TargetSpeedKmh:0} 舵{s.rival.command.steer:+0.0;-0.0} ア{s.rival.command.throttle:0.0} ブ{s.rival.command.brake:0.0}{(s.rivalAi.Reversing ? " バック中" : "")}{(s.rivalAi.Following ? " 追従" : "")}");
            }
            Debug.Log($"[SCENARIO] バトル ふさがれた AI: 抜けた{(passed ? $"{passedAt:0.0}秒" : "抜けない")} バックした{s.rivalAi.Reversals}回 置き直し{s.rivalAi.Recoveries}回 接触{s.player.CarContactCount + s.rival.CarContactCount}回{contactLog}");
            yield return Unload();
            Assert.IsTrue(passed, "AI は、ふさいでいる車を抜けて先へ進む");
            Assert.GreaterOrEqual(s.rivalAi.Reversals, 1, "バックして向きを変える");
            Assert.AreEqual(0, s.rivalAi.Recoveries, "コースに置き直さずに、自分で抜ける");
        }

        [UnityTest]
        [Timeout(900000)] // 峠（約3.5km）を2台で走るので、ふつうの上限（3分）では足りないことがある
        public IEnumerator 先行が急ブレーキやサイドブレーキを使っても_後追いのAIは追突しない()
        {
            var s = new Setup();
            yield return Prepare(1, 2, s); // 先行（プレイヤー側）=中級、後追い=走り屋（速い）
            bool handbrakeDone = false, stopDone = false;
            float handbrakeLeft = 0f;
            bool stopping = false;
            float minGapAtStop = 99f;
            for (float t = 0f; t < 400f && s.battle.Heats.Count == 0; t += Dt)
            {
                s.rival.command = s.rivalAi.Drive(Dt);
                DriverCommand cmd = s.playerAi.Drive(Dt);
                float progress = s.battle.PlayerProgress.Progress;
                if (stopDone && s.battle.HeatTime < 40f && Mathf.Repeat(s.battle.HeatTime, 0.2f) < Dt)
                    contactLog.Append($"\n   様子: {s.battle.HeatTime:0.0}s 差{s.battle.GapMeters:+0.0;-0.0}m 先行{s.player.SpeedKmh:0}km/h 後追い{s.rival.SpeedKmh:0}km/h 目標{s.rivalAi.TargetSpeedKmh:0} ブレーキ{s.rival.command.brake:0.00} アクセル{s.rival.command.throttle:0.00} 舵{s.rival.command.steer:+0.00;-0.00} 滑り{s.rival.BodySlipAngleDeg:0}° {(s.rivalAi.Following ? "追従" : "")}");
                // 人のように: 60km/h くらいでサイドブレーキを0.2秒（ドリフトのきっかけ補助と同じ）
                if (!handbrakeDone && progress > 250f && s.player.SpeedKmh > 55f && s.player.SpeedKmh < 75f) { handbrakeLeft = 0.2f; handbrakeDone = true; }
                if (handbrakeLeft > 0f) { handbrakeLeft -= Dt; cmd.handbrake = 1f; cmd.throttle = 0.4f; cmd.brake = 0f; }
                // 速い区間で、いきなりフルブレーキで止まる（スピンした・びっくりした、など）
                if (!stopDone && progress > 520f && s.player.SpeedKmh > 80f) { stopping = true; stopDone = true; }
                if (stopping)
                {
                    cmd = new DriverCommand { brake = 1f, steer = cmd.steer };
                    minGapAtStop = Mathf.Min(minGapAtStop, s.battle.GapMeters);
                    if (s.player.SpeedKmh < 3f) stopping = false;
                }
                s.player.command = cmd;
                s.player.Step(Dt);
                s.rival.Step(Dt);
                Physics.Simulate(Dt);
                s.battle.Tick(Dt);
                int now = s.player.CarContactCount + s.rival.CarContactCount;
                if (now != lastContacts)
                {
                    lastContacts = now;
                    var pp = s.battle.track.Path.Project(s.player.Body.position, s.battle.PlayerProgress.Distance, 30f);
                    var rp = s.battle.track.Path.Project(s.rival.Body.position, s.battle.OpponentProgress.Distance, 30f);
                    contactLog.Append($"\n   接触: {s.battle.HeatTime:0.0}s 差{s.battle.GapMeters:+0.0;-0.0}m 先行 横{pp.lateral:+0.0;-0.0} {s.player.SpeedKmh:0}km/h / 後追い 横{rp.lateral:+0.0;-0.0} {s.rival.SpeedKmh:0}km/h{(s.rivalAi.Passing ? " 抜き中" : "")}{(s.rivalAi.Following ? " 追従" : "")}");
                }
            }
            int contacts = s.player.CarContactCount + s.rival.CarContactCount;
            Debug.Log($"[SCENARIO] バトル 先行の急ブレーキ: サイドブレーキ{(handbrakeDone ? "済" : "未")} 急ブレーキ{(stopDone ? "済" : "未")}（止まるまでの最小の差{minGapAtStop:0.0}m） {Describe(s.battle)} 接触 {contacts}回{contactLog}");
            yield return Unload();

            Assert.IsTrue(handbrakeDone && stopDone, "急ブレーキとサイドブレーキを試せた");
            Assert.AreEqual(0, contacts, "後追いのAIは追突しない");
        }

        [UnityTest]
        public IEnumerator 実際の時間で動かしても_カウントダウン中は止まり_GOで相手が走り出す()
        {
            // テスト用の手動の物理ではなく、ゲームと同じく自動で時間を進める。プレイヤーは何も操作しない
            GameProfile.Current.battleLevel = 1;
            GameProfile.Save();
            yield return SceneManager.LoadSceneAsync("TougeBattle", LoadSceneMode.Single);
            yield return null;
            var b = Object.FindAnyObjectByType<TougeBattle>();
            Vector3 start = b.player.transform.position;
            float maxMove = 0f;
            bool sawCountdown = false;
            float t0 = Time.time;
            while (b.State == TougeBattle.Phase.Countdown && Time.time - t0 < 6f)
            {
                sawCountdown = true;
                maxMove = Mathf.Max(maxMove, Vector3.Distance(start, b.player.transform.position));
                yield return new WaitForFixedUpdate();
            }
            TougeBattle.Phase afterCountdown = b.State;
            float rivalStart = b.OpponentProgress.Progress;
            // プレイヤーが何もしないので、先行のプレイヤーの車はスタートに止まったまま。後追いのAIは、それをかわして先へ進む
            var trace = new StringBuilder();
            AIDriver rivalAi = b.opponent.GetComponent<AIDriver>();
            for (float w = 0f; w < 12f; w += 0.5f)
            {
                yield return new WaitForSeconds(0.5f);
                var rp = b.track.Path.Project(b.opponent.Body.position, b.OpponentProgress.Distance, 30f);
                trace.Append($"\n   {w + 0.5f:0.0}s 差{b.GapMeters:+0.0;-0.0}m 横{rp.lateral:+0.0;-0.0} {b.opponent.ForwardSpeed * 3.6f:0}km/h ギア{b.opponent.Powertrain.Gear} 目標{rivalAi.TargetSpeedKmh:0} ア{b.opponent.command.throttle:0.0} ブ{b.opponent.command.brake:0.0} 舵{b.opponent.command.steer:+0.0;-0.0}{(rivalAi.Reversing ? " バック中" : "")}{(rivalAi.Following ? " 追従" : "")} バック{rivalAi.Reversals}回");
            }
            float rivalMoved = b.OpponentProgress.Progress - rivalStart;
            int contacts = b.player.CarContactCount + b.opponent.CarContactCount;
            Debug.Log($"[SCENARIO] バトル 実時間: カウントダウン中の動き{maxMove:0.00}m 終了後の状態{afterCountdown} 相手がGOから12秒で進んだ距離{rivalMoved:0}m 接触{contacts}回 相手が自分で戻った{b.opponent.GetComponent<AIDriver>().Recoveries}回{trace}");
            yield return Unload();

            Assert.IsTrue(sawCountdown, "カウントダウンがある");
            Assert.Less(maxMove, 0.5f, "カウントダウン中は止まっている（バックで動き出さない）");
            Assert.AreEqual(TougeBattle.Phase.Running, afterCountdown, "GOで走り出す");
            Assert.Greater(rivalMoved, 50f, "相手のAIが走り出す（止まっているプレイヤーの車をかわして）");
            Assert.AreEqual(0, contacts, "止まっているプレイヤーの車にぶつからない");
        }

        [UnityTest]
        [Timeout(900000)] // 峠（約3.5km）を2台で走るので、ふつうの上限（3分）では足りないことがある
        public IEnumerator 速いAIが遅い車を追っても_追突しない()
        {
            var s = new Setup();
            yield return Prepare(0, 2, s); // プレイヤー側=ルーキー、相手=走り屋
            for (float t = 0f; t < 560f && !s.battle.Outcome.HasValue; t += Dt) Step(s);
            TougeBattle b = s.battle;
            Debug.Log($"[SCENARIO] バトル ルーキー vs 走り屋:{Describe(b)} 接触 {s.player.CarContactCount + s.rival.CarContactCount}回{contactLog}");
            yield return Unload();

            Assert.IsTrue(b.Outcome.HasValue);
            Assert.AreEqual(0, s.player.CarContactCount + s.rival.CarContactCount, "後追いの走り屋が、遅い先行に追突しない");
            Assert.AreEqual(BattleOutcome.Lose, b.Outcome.Value, "ルーキーは走り屋に負ける");
        }

        [UnityTest]
        [Timeout(900000)] // 峠（約3.5km）を2台で走るので、ふつうの上限（3分）では足りないことがある
        public IEnumerator 先行が途中で止まっても_後追いは先へ進んでゴールし_バトルは終わる()
        {
            var s = new Setup();
            yield return Prepare(1, 1, s);
            bool stopped = false;
            float passedAt = -1f;
            for (float t = 0f; t < 420f && s.battle.Heats.Count == 0; t += Dt)
            {
                // 1本目: 先行（プレイヤー側）が 400m 地点で止まってしまう
                if (!stopped && s.battle.PlayerProgress.Progress > 400f) { s.playerAi.hold = true; stopped = true; }
                Step(s);
                if (stopped && passedAt < 0f && s.battle.GapMeters < -5f) passedAt = s.battle.HeatTime;
                if (stopped && passedAt < 0f && Mathf.Repeat(s.battle.HeatTime, 1f) < Dt * 0.99f)
                    contactLog.Append($"\n   よけ: {s.battle.HeatTime:0.0}s 差{s.battle.GapMeters:+0.0}m AI {s.rival.SpeedKmh:0}km/h 目標{s.rivalAi.TargetSpeedKmh:0}{(s.rivalAi.Following ? " 追従" : "")} ずらし{s.rivalAi.LaneOffset:+0.0;-0.0}m 横位置 AI{s.battle.OpponentProgress.Lateral:+0.0;-0.0} 止まった車{s.battle.PlayerProgress.Lateral:+0.0;-0.0} ギア{s.rival.Powertrain.Gear}");
            }
            TougeBattle b = s.battle;
            HeatResult h = b.Heats.Count > 0 ? b.Heats[0] : null;
            Debug.Log($"[SCENARIO] バトル 先行が止まった: 抜いた{passedAt:0.0}秒 {Describe(b)} 接触 {s.player.CarContactCount + s.rival.CarContactCount}回 AIが自分で戻った{s.rivalAi.Recoveries}回{contactLog}");
            yield return Unload();

            Assert.IsNotNull(h, "1本目が終わる");
            Assert.Greater(passedAt, 0f, "後追いが横を抜ける");
            Assert.IsTrue(h.opponentFinished, "後追いはゴールできる");
            Assert.IsFalse(h.playerFinished, "止まった先行はゴールできなかった扱い");
            Assert.IsFalse(h.playerWon);
            Assert.AreEqual(0, s.player.CarContactCount + s.rival.CarContactCount, "止まった車にぶつからない");
            Assert.LessOrEqual(s.rivalAi.Recoveries, 1, "抜けられないときに1回だけ先へ置き直す（ゴール後に何度も置き直さない）");
        }
    }
}
