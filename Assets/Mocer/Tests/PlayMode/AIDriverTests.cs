using System.Collections;
using System.Text;
using NUnit.Framework;
using Mocer.AI;
using Mocer.Controls;
using Mocer.Race;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mocer.Tests
{
    /// <summary>AIドライバーが峠を走れるか、強さごとの速さを確かめる。</summary>
    public class AIDriverTests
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

        static IEnumerator Load(string scene)
        {
            yield return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            yield return null;
        }

        static IEnumerator Unload()
        {
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.Destroy(root);
            yield return null;
        }

        public class SoloResult
        {
            public bool finished, spun;
            public float time, minWallGap = 99f, maxSpeed;
            public int recoveries, wallHits, flicks;
            public string laps = "";
            public string slides = "";
            public float wallClock;
            public float driftTime;
            public long driftScore, bestChain;
            public int chainsBanked, chainsFailed;
            public string chains = "";
        }

        /// <summary>峠のシーンの車をAIに運転させて、ゴールまで走らせる（物理はテストから進める）。</summary>
        static SoloResult SoloRun(AISkill skill, float maxSeconds = 400f, bool driftEvent = false)
        {
            var session = Object.FindAnyObjectByType<CourseSession>();
            var car = Object.FindAnyObjectByType<VehicleController>();
            Physics.simulationMode = SimulationMode.Script;
            car.GetComponent<PlayerDriverInput>().enabled = false;
            car.externalStepping = true;
            session.externalStepping = true;
            session.Initialize();
            // ドリフトの採点の走り（driftEvent）: モードをドリフトに切り替える
            for (int i = 0; driftEvent && session.Mode != EventMode.Drift && i < 5; i++) session.SwitchMode();
            session.Restart();
            Physics.SyncTransforms();
            car.Powertrain.AutoShift = true;
            var ai = car.gameObject.AddComponent<AIDriver>();
            ai.track = session.track;
            ai.skill = skill;
            ai.externalStepping = true;
            ai.Initialize();
            ai.ResetProgress(session.Progress.Distance);

            TrackDefinition def = session.track.definition;
            var r = new SoloResult();
            float clockForWall = 0f;
            int wallsBefore = car.WallHitCount; // シーンを読み込んで車が落ち着くまでの間のぶんは数えない
            if (wallsBefore > 0) r.slides += $"\n    走り出す前の壁: {wallsBefore}回";
            car.WallHit += impulse => r.slides += $"\n    壁: {clockForWall:0.0}s 距離{session.Progress.Distance:0}m 横{session.Progress.Lateral:+0.0;-0.0} {car.SpeedKmh:0}km/h 角度{car.BodySlipAngleDeg:0}° 舵{car.SteerAngleDeg:0}° 力{impulse:0}";
            float clock0 = Time.realtimeSinceStartup;
            float lastSlideLog = -9f;
            bool chainWas = false;
            long totalWas = 0;
            for (float t = 0f; t < maxSeconds; t += Dt)
            {
                clockForWall = t;
                car.command = ai.Drive(Dt);
                car.Step(Dt);
                Physics.Simulate(Dt);
                session.Tick(Dt);
                // ドリフトの連続（チェーン）が終わったら、点が入ったか（確定）・0 点になったか（失敗）を数える
                DriftScorer drift = session.Drift;
                if (driftEvent && drift != null)
                {
                    if (chainWas && !drift.ChainActive)
                    {
                        if (drift.Total > totalWas) { r.chainsBanked++; if (r.chains.Length < 1200) r.chains += $"\n    確定: {t:0.0}s 距離{session.Progress.Distance:0}m +{drift.Total - totalWas}点"; }
                        else if (drift.LastBanked == 0 && drift.LastFailReason == "") { if (r.chains.Length < 1200) r.chains += $"\n    0 点で確定（短すぎた）: {t:0.0}s 距離{session.Progress.Distance:0}m"; }
                        else { r.chainsFailed++; if (r.chains.Length < 1200) r.chains += $"\n    失敗: {t:0.0}s 距離{session.Progress.Distance:0}m {drift.LastFailReason}"; }
                    }
                    chainWas = drift.ChainActive;
                    totalWas = drift.Total;
                }
                Vector3 local = car.transform.InverseTransformDirection(car.Body.linearVelocity);
                float angle = Mathf.Atan2(-local.x, local.z) * Mathf.Rad2Deg;
                if (Mathf.Abs(angle) > 110f && car.SpeedKmh > 10f) r.spun = true;
                if (Mathf.Abs(angle) > 15f && car.SpeedKmh > 20f) r.driftTime += Dt;
                if (Mathf.Abs(angle) > 12f && car.SpeedKmh > 30f && t - lastSlideLog > 3f && r.slides.Length < 1500)
                {
                    lastSlideLog = t;
                    float k = Mathf.Abs(session.track.Path.Evaluate(session.Progress.Distance).curvature);
                    r.slides += $"\n    滑った: {t:0.0}s 距離{session.Progress.Distance:0}m 横{session.Progress.Lateral:+0.0;-0.0} 半径{1f / Mathf.Max(k, 1e-4f):0}m {car.SpeedKmh:0}km/h(目標{ai.TargetSpeedKmh:0}) 角度{angle:0}° {car.Powertrain.Gear}速 アクセル{car.command.throttle:0.0} ブレーキ{car.command.brake:0.0} 壁{car.WallHitCount}";
                }
                if (session.Timer.Phase == TimingPhase.Running)
                {
                    r.minWallGap = Mathf.Min(r.minWallGap, def.WallDistance - Mathf.Abs(session.Progress.Lateral));
                    r.maxSpeed = Mathf.Max(r.maxSpeed, car.SpeedKmh);
                }
                if (session.Timer.Phase == TimingPhase.Finished || session.Result != null)
                {
                    r.finished = true;
                    r.time = session.Result != null ? session.Result.time : session.Timer.Time; // 周回コースはベストラップ
                    if (session.Result != null) r.laps = string.Join(" / ", session.Result.laps);
                    break;
                }
            }
            r.wallClock = Time.realtimeSinceStartup - clock0;
            if (driftEvent && session.Drift != null)
            {
                r.driftScore = session.Result != null ? session.Result.score : session.Drift.Total;
                r.bestChain = session.Drift.BestChain;
            }
            r.recoveries = ai.Recoveries;
            r.flicks = ai.Flicks;
            foreach (float f in ai.FlickPlaces) r.slides += $"\n    サイドブレーキ: {f:0}m";
            r.wallHits = car.WallHitCount - wallsBefore;
            return r;
        }

        static string Describe(SoloResult r) =>
            $"{(r.finished ? LapTimer.Format(r.time) : "完走できず")}{(r.laps != "" ? $"（{r.laps}）" : "")} 最高{r.maxSpeed:0}km/h 壁との最小距離{r.minWallGap:0.00}m 壁{r.wallHits}回 {(r.spun ? "スピン" : "")} 戻した{r.recoveries}回 ドリフト{r.driftTime:0.0}秒 サイドブレーキ{r.flicks}回";

        [UnityTest]
        public IEnumerator AIは3段階の強さでサーキットを3周し_強いほど速い()
        {
            var log = new StringBuilder("AI サーキット3周（タイムアタック、ベストラップ）:");
            var results = new SoloResult[AISkill.Levels.Length];
            for (int i = 0; i < AISkill.Levels.Length; i++)
            {
                yield return Load("Circuit");
                results[i] = SoloRun(AISkill.Level(i), 400f);
                log.Append($"\n  {AISkill.Levels[i].name}: {Describe(results[i])} 計算時間{results[i].wallClock:0.0}秒{(results[i].spun ? results[i].slides : "")}");
                yield return Unload();
            }
            Debug.Log("[SCENARIO] " + log);
            for (int i = 0; i < results.Length; i++)
            {
                Assert.IsTrue(results[i].finished, $"{AISkill.Levels[i].name}: 3周走りきる");
                Assert.IsFalse(results[i].spun, $"{AISkill.Levels[i].name}: スピンしない");
                Assert.IsFalse(results[i].laps.Contains("無効"), $"{AISkill.Levels[i].name}: コースアウトしない");
            }
            Assert.Greater(results[0].time, results[1].time + 3f, "ルーキーは中級より遅い");
            Assert.Greater(results[1].time, results[2].time + 3f, "中級は走り屋より遅い");
        }

        [UnityTest]
        [Timeout(1800000)] // 峠（約3.5km）を車種の数だけ走るので、ふつうの上限（3分）では足りない
        public IEnumerator どの車種でも_AIが峠を走りきれる()
        {
            var log = new StringBuilder("車種ごとの峠（AI 中級）:");
            var failed = new System.Collections.Generic.List<string>();
            foreach (CarModel model in CarCatalog.Models)
            {
                if (model.id == CarCatalog.StarterId) continue;
                TestProfileIsolation.ClearSave();
                Mocer.Save.GameProfile.Current.money = 999999;
                Mocer.Save.GameProfile.Current.story.cleared = true; // ストーリーをクリアしたら買える車（御堂の車）も買えるように
                Mocer.Garage.GarageLogic.BuyCar(Mocer.Save.GameProfile.Current, model.id);
                Mocer.Save.GameProfile.Save();
                yield return Load("Touge");
                yield return null;
                SoloResult r = SoloRun(AISkill.Level(1));
                string carName = Object.FindAnyObjectByType<VehicleController>().spec.displayName;
                log.Append($"\n  {carName}: {Describe(r)}");
                if (!r.finished || r.spun || carName != model.name) failed.Add(model.name);
                yield return Unload();
            }
            Debug.Log("[SCENARIO] " + log);
            Assert.IsEmpty(failed, "走りきれなかった車種: " + string.Join(", ", failed));
        }

        [UnityTest]
        [Timeout(1800000)] // 峠を5回走るので、ふつうの上限（3分）では足りない
        public IEnumerator AIは3段階の強さで峠を走りきり_強いほど速い()
        {
            var results = new SoloResult[AISkill.Levels.Length];
            var log = new StringBuilder("AI 峠の単独走行（強さごと）:");
            for (int i = 0; i < results.Length; i++)
            {
                yield return Load("Touge");
                results[i] = SoloRun(AISkill.Level(i));
                log.Append($"\n  {AISkill.Levels[i].name}: {Describe(results[i])}{results[i].slides}");
                yield return Unload();
            }
            // 参考: 走り屋がヘアピンでドリフトしたら（いまは使っていない。記録だけ）
            yield return Load("Touge");
            AISkill withDrift = AISkill.Level(2);
            withDrift.driftHairpins = true;
            SoloResult drifting = SoloRun(withDrift);
            log.Append($"\n  走り屋（ヘアピンでドリフトしたら・参考）: {Describe(drifting)}{drifting.slides}");
            yield return Unload();

            // 大雨でも走れる（グリップが落ちたぶん、自分で速さを落とす）
            yield return Load("Touge");
            var weather = Object.FindAnyObjectByType<Mocer.Environment.WeatherSystem>();
            weather.SetWeather(Mocer.Environment.WeatherPresets.HeavyRain, true);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            SoloResult rain = SoloRun(AISkill.Level(2));
            log.Append($"\n  走り屋（大雨）: {Describe(rain)}{rain.slides}");
            yield return Unload();
            Debug.Log("[SCENARIO] " + log);

            for (int i = 0; i < results.Length; i++)
            {
                Assert.IsTrue(results[i].finished, $"{AISkill.Levels[i].name}: ゴールできる");
                Assert.IsFalse(results[i].spun, $"{AISkill.Levels[i].name}: スピンしない");
                Assert.AreEqual(0, results[i].recoveries, $"{AISkill.Levels[i].name}: 止まらない");
                Assert.AreEqual(0, results[i].wallHits, $"{AISkill.Levels[i].name}: 壁に当たらない");
            }
            Assert.Greater(results[0].time, results[1].time + 2f, "ルーキーは中級より遅い");
            Assert.Greater(results[1].time, results[2].time + 2f, "中級は走り屋より遅い");
            // 2026-12-09 に峠を 12m に広げ、AI が走行ラインを走るようになってから、走り屋は約 138 秒（S ランクの基準 2 分 21 秒より少し速い）。
            // ユーザーの峠の記録は 135.5 秒（9m の道）で、人のほうが速いので、AI はまだ強くしたい（ユーザー: 「正直全然AI強くないです」）
            Assert.That(results[2].time, Is.InRange(128f, 150f), "走り屋は、タイムアタックの S ランクの基準（2 分 21 秒）くらい");
            Assert.Greater(drifting.flicks, 0, "（参考）ドリフトを使う設定にすれば、ヘアピンでサイドブレーキを使う");
            Assert.IsTrue(rain.finished && !rain.spun, "大雨でもスピンせずに走りきる");
            Assert.Greater(rain.time, results[2].time + 3f, "大雨では自分で速さを落とす");
        }

        /// <summary>
        /// 調査（3 章の公式のドリフト大会の準備。2026-12-16）: いまの AI で、湾岸サーキットのドリフト（2 周・採点）を走ると何点か。
        /// 御堂の車（Yogiri 280R）・SS の腕で、①ヘアピンのドリフト（driftHairpins。いまはどの強さでも使っていない）あり ②なし（グリップ）。
        /// 湾岸のドリフトのランクの基準は S = 30 万点・A = 18 万点・B = 8 万点（CourseEvent）。数字はログ（[SCENARIO]）に出す。
        /// 走りきることだけを確かめる（点の多い少ないは、ドリフトして点を出す AI を作るときの出発点として見る）。
        /// </summary>
        [UnityTest]
        [Timeout(900000)]
        public IEnumerator 調査_湾岸のドリフトの採点で_いまのAIは何点出るか()
        {
            var log = new StringBuilder("湾岸のドリフト（2 周・採点）を、いまの AI で（Yogiri 280R・SS）:");
            var runs = new (string label, bool hairpins)[] { ("ヘアピンのドリフトあり", true), ("グリップだけ", false) };
            var finished = new System.Collections.Generic.List<bool>();
            foreach ((string label, bool hairpins) in runs)
            {
                TestProfileIsolation.ClearSave();
                Mocer.Save.GameProfile.Current.money = 999999;
                Mocer.Save.GameProfile.Current.story.cleared = true; // 御堂の車を買えるように
                Mocer.Garage.GarageLogic.BuyCar(Mocer.Save.GameProfile.Current, "yogiri");
                Mocer.Save.GameProfile.Save();
                yield return Load("Circuit");
                yield return null;
                AISkill skill = AISkill.Tier("SS");
                skill.driftHairpins = hairpins;
                SoloResult r = SoloRun(skill, 500f, true);
                string carName = Object.FindAnyObjectByType<VehicleController>().spec.displayName;
                log.Append($"\n  {label}（{carName}）: {r.driftScore:N0} 点（いちばん長い連続 {r.bestChain:N0} 点・確定 {r.chainsBanked} 回・失敗 {r.chainsFailed} 回） {Describe(r)}{r.chains}{r.slides}");
                finished.Add(r.finished);
                yield return Unload();
            }
            Debug.Log("[SCENARIO] " + log);
            CollectionAssert.DoesNotContain(finished, false, "走りきる");
        }
    }
}
