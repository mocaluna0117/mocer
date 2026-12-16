using System.Collections;
using System.Collections.Generic;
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
    /// <summary>
    /// ドリフトして点を出す AI（DriftDriver。公式のドリフト大会の相手。2026-12-16〜 試作）を、
    /// 湾岸サーキットのドリフトの採点（2 周）で走らせて、点・連続の確定と失敗・コーナーごとの様子をログに出す。
    /// </summary>
    public class DriftDriverTests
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

        /// <summary>
        /// 試作の調べは重い（1 回 5〜15 分）ので、ふだんのテストでは流さない。
        /// 流すときは、環境変数 MOCER_DRIFT_TRIAL=1 を付ける（例: MOCER_DRIFT_TRIAL=1 RACE_FILTER="試作_ドリフト" Tools/run_playmode.sh）。
        /// </summary>
        static void SkipUnlessTrial()
        {
            if (System.Environment.GetEnvironmentVariable("MOCER_DRIFT_TRIAL") != "1")
                Assert.Ignore("ドリフトの AI の試作の調べ。MOCER_DRIFT_TRIAL=1 のときだけ流す");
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

        /// <summary>コーナー（半径 maxRadius より急な所）の一覧: 始まり・終わり・いちばん急な半径・向き。</summary>
        static List<(float from, float to, float radius, float sign)> Corners(TrackPath path, float maxRadius)
        {
            var list = new List<(float, float, float, float)>();
            float length = path.Length;
            bool inside = false;
            float from = 0f, minR = 9999f, sign = 0f;
            for (float d = 0f; d < length; d += 2f)
            {
                float k = path.Evaluate(d).curvature;
                bool corner = Mathf.Abs(k) > 1f / maxRadius;
                if (corner && (!inside || Mathf.Sign(k) != sign))
                {
                    if (inside) list.Add((from, d, minR, sign));
                    inside = true; from = d; minR = 9999f; sign = Mathf.Sign(k);
                }
                if (corner) minR = Mathf.Min(minR, 1f / Mathf.Abs(k));
                if (!corner && inside) { list.Add((from, d, minR, sign)); inside = false; }
            }
            if (inside) list.Add((from, length, minR, sign));
            return list;
        }

        /// <summary>コーナーごとの数（いくつもの走りを足し合わせる）。</summary>
        class CornerStats
        {
            public long banked;          // そのコーナーでのドリフトで確定した点
            public int spins, offInside, offOutside, walls, recoveries;
            public float driftSeconds;
        }

        /// <summary>1 回の走りの結果。</summary>
        class RunResult
        {
            public long score;
            public float seconds;
            public int fails, recoveries, walls, reversals, resets;
            public bool finished;
            public string stuckAt = ""; // 回りきれなかったときの、最後の様子
        }

        /// <summary>コースの上の距離が、どのコーナー（の少し手前〜少しあと）にあるか。無ければ -1。</summary>
        static int CornerAt(List<(float from, float to, float radius, float sign)> corners, float d)
        {
            for (int i = 0; i < corners.Count; i++)
                if (d >= corners[i].from - 10f && d <= corners[i].to + 25f) return i;
            return -1;
        }

        /// <summary>
        /// シーンを読み込み直して（前の走りの名残を消すため）、DriftDriver で湾岸を 1 周走り、コーナーごとの数を stats に足す。
        /// </summary>
        IEnumerator RunOneLap(System.Action<DriftDriver> set, List<CornerStats> stats, RunResult result)
        {
            yield return Load("Circuit");
            yield return null;
            var session = Object.FindAnyObjectByType<CourseSession>();
            var car = Object.FindAnyObjectByType<VehicleController>();
            Physics.simulationMode = SimulationMode.Script;
            car.GetComponent<PlayerDriverInput>().enabled = false;
            car.externalStepping = true;
            session.externalStepping = true;
            session.Initialize();
            for (int i = 0; session.Mode != EventMode.Drift && i < 5; i++) session.SwitchMode();
            session.Restart();
            // タイヤの減りはセーブに残り、シーンを読み込み直しても戻る（ProfileTireLink）。毎回、新品にする
            // （入れ忘れると、後から走る設定ほど減ったタイヤで走り、回って止まってばかりになった）
            car.FitNewTires();
            Physics.SyncTransforms();
            car.Powertrain.AutoShift = true;
            TrackPath path = session.track.Path;
            var corners = Corners(path, 160f);
            while (stats.Count < corners.Count) stats.Add(new CornerStats());
            float lap = path.Length;

            var ai = new DriftDriver(car, session.track, session.Progress.Distance);
            set(ai);
            DriftScorer drift = session.Drift;
            bool chainWas = false;
            long totalWas = 0;
            int lastDriftCorner = -1, recoveriesWas = 0;
            float startProgress = session.Progress.Progress, t;
            for (t = 0f; t < 170f; t += Dt)
            {
                car.command = ai.Drive(Dt);
                car.Step(Dt);
                Physics.Simulate(Dt);
                session.Tick(Dt);
                float here = path.WrapDistance(session.Progress.Distance);
                int c = CornerAt(corners, here);
                if (drift.Drifting)
                {
                    if (c >= 0) { stats[c].driftSeconds += Dt; lastDriftCorner = c; }
                }
                if (ai.Recoveries > recoveriesWas)
                {
                    result.recoveries += ai.Recoveries - recoveriesWas;
                    int rc = c >= 0 ? c : lastDriftCorner;
                    if (rc >= 0) stats[rc].recoveries += ai.Recoveries - recoveriesWas;
                    recoveriesWas = ai.Recoveries;
                }
                if (chainWas && !drift.ChainActive)
                {
                    int fc = c >= 0 ? c : lastDriftCorner;
                    if (drift.Total > totalWas)
                    {
                        if (lastDriftCorner >= 0) stats[lastDriftCorner].banked += drift.Total - totalWas;
                    }
                    else if (!(drift.LastBanked == 0 && drift.LastFailReason == ""))
                    {
                        result.fails++;
                        if (fc >= 0)
                        {
                            string reason = drift.LastFailReason;
                            if (reason == "スピン") stats[fc].spins++;
                            else if (reason == "壁に接触") stats[fc].walls++;
                            else if (Mathf.Sign(session.Progress.Lateral) == corners[fc].sign) stats[fc].offInside++;
                            else stats[fc].offOutside++;
                        }
                    }
                }
                chainWas = drift.ChainActive;
                totalWas = drift.Total;
                if (session.Progress.Progress - startProgress > lap + 30f) { result.finished = true; break; } // スタートの手前から 1 周
            }
            drift.Finish();
            result.score = drift.Total;
            result.seconds = t;
            result.walls = car.WallHitCount;
            result.reversals = ai.Reversals;
            result.resets = ai.Resets;
            if (!result.finished)
                result.stuckAt = $"{path.WrapDistance(session.Progress.Distance):0}m 横{session.Progress.Lateral:+0.0;-0.0} {car.SpeedKmh:0}km/h {ai.State} 滑り{car.BodySlipAngleDeg:0}°";
            yield return Unload();
        }

        /// <summary>
        /// DriftDriver の設定を変えて、湾岸を 1 周ずつ走り比べる。
        /// 少しの違いで結果が大きく変わる（連続は、確定すれば全部入り、失敗すれば全部消える）ので、1 つの設定を、
        /// 目標の角度を少しずらした 8 通りで走らせて、中央の値で比べる。コーナーごとに、確定した点と失敗の理由も数える。
        /// </summary>
        [UnityTest]
        [Timeout(7200000)]
        public IEnumerator 試作_ドリフトのAIの設定を1周ずつ比べる()
        {
            SkipUnlessTrial();
            Mocer.Save.GameProfile.Current.money = 999999;
            Mocer.Save.GameProfile.Current.story.cleared = true;
            Mocer.Garage.GarageLogic.BuyCar(Mocer.Save.GameProfile.Current, "yogiri");
            Mocer.Save.GameProfile.Save();

            var configs = new List<(string name, System.Action<DriftDriver> set)>
            {
                ("基本", a => { }),
                ("中は外のまま", a => a.gripCornerAware = false),
            };
            string only = System.Environment.GetEnvironmentVariable("MOCER_DRIFT_CONFIGS"); // 例: "基本,押し上限なし"
            float[] jitter = { 0f, 0.3f, -0.3f, 0.6f, -0.6f, 0.9f, -0.9f, 1.2f };

            var log = new StringBuilder("ドリフトの AI の設定の比べ（Yogiri 280R・湾岸 1 周・8 通りずつ）:");
            List<(float from, float to, float radius, float sign)> cornerList = null;
            foreach ((string name, System.Action<DriftDriver> set) in configs)
            {
                if (!string.IsNullOrEmpty(only) && System.Array.IndexOf(only.Split(','), name) < 0) continue;
                var stats = new List<CornerStats>();
                var scores = new List<long>();
                var line = new StringBuilder();
                int fails = 0, recoveries = 0, unfinished = 0, reversals = 0, resets = 0;
                var stuck = new StringBuilder();
                float seconds = 0f;
                foreach (float j in jitter)
                {
                    var r = new RunResult();
                    yield return RunOneLap(a => { set(a); a.targetAngle += j; }, stats, r);
                    scores.Add(r.score);
                    fails += r.fails;
                    recoveries += r.recoveries;
                    seconds += r.seconds;
                    reversals += r.reversals;
                    resets += r.resets;
                    if (!r.finished) { unfinished++; stuck.Append($"\n    回りきれず: {r.stuckAt}"); }
                    line.Append($" {r.score:N0}");
                }
                if (cornerList == null)
                {
                    yield return Load("Circuit");
                    cornerList = Corners(Object.FindAnyObjectByType<CourseSession>().track.Path, 160f);
                    yield return Unload();
                }
                scores.Sort();
                long median = (scores[(scores.Count - 1) / 2] + scores[scores.Count / 2]) / 2;
                long sum = 0;
                foreach (long sc in scores) sum += sc;
                log.Append($"\n  {name}: 中央 {median:N0} 点・平均 {sum / scores.Count:N0} 点（{line.ToString().Trim()}）・1 周 平均 {seconds / jitter.Length:0} 秒・失敗 {fails}・立て直し {recoveries}・バック {reversals}・戻す {resets}・回りきれず {unfinished}");
                log.Append(stuck);
                for (int i = 0; i < stats.Count && i < cornerList.Count; i++)
                {
                    var c = cornerList[i];
                    var st = stats[i];
                    log.Append($"\n    {c.from,5:0}m {(c.sign > 0 ? "右" : "左")}R{c.radius:0}: 確定 {st.banked,6:N0}  ドリフト {st.driftSeconds,4:0.0} 秒  回る {st.spins} 内へ {st.offInside} 外へ {st.offOutside} 壁 {st.walls}  立て直し {st.recoveries}");
                }
            }
            Debug.Log("[SCENARIO] " + log);
        }

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator 試作_ドリフトのAIが湾岸のドリフトの採点を走る()
        {
            SkipUnlessTrial();
            Mocer.Save.GameProfile.Current.money = 999999;
            Mocer.Save.GameProfile.Current.story.cleared = true; // 御堂の車を買えるように
            Mocer.Garage.GarageLogic.BuyCar(Mocer.Save.GameProfile.Current, "yogiri");
            Mocer.Save.GameProfile.Save();
            yield return Load("Circuit");
            yield return null;

            var session = Object.FindAnyObjectByType<CourseSession>();
            var car = Object.FindAnyObjectByType<VehicleController>();
            Physics.simulationMode = SimulationMode.Script;
            car.GetComponent<PlayerDriverInput>().enabled = false;
            car.externalStepping = true;
            session.externalStepping = true;
            session.Initialize();
            for (int i = 0; session.Mode != EventMode.Drift && i < 5; i++) session.SwitchMode();
            session.Restart();
            Physics.SyncTransforms();
            car.Powertrain.AutoShift = true;

            TrackPath path = session.track.Path;
            var log = new StringBuilder($"ドリフトの AI の試作（{car.spec.displayName}・湾岸のドリフト 2 周）:");
            log.Append("\n  コーナー（半径 160m より急）:");
            foreach (var c in Corners(path, 160f)) log.Append($"\n    {c.from:0}〜{c.to:0}m 半径{c.radius:0}m {(c.sign > 0 ? "右" : "左")}");

            var ai = new DriftDriver(car, session.track, session.Progress.Distance);
            DriftScorer drift = session.Drift;
            bool chainWas = false;
            long totalWas = 0;
            int banked = 0, failed = 0;
            float sampleAt = 0f, driftTime = 0f;
            var trace = new StringBuilder();
            var chains = new StringBuilder();
            float t;
            for (t = 0f; t < 400f; t += Dt)
            {
                car.command = ai.Drive(Dt);
                car.Step(Dt);
                Physics.Simulate(Dt);
                session.Tick(Dt);
                if (drift.Drifting) driftTime += Dt;
                if (chainWas && !drift.ChainActive)
                {
                    if (drift.Total > totalWas) { banked++; chains.Append($"\n    確定: {t:0.0}s {session.Progress.Distance:0}m +{drift.Total - totalWas}点"); }
                    else if (drift.LastBanked == 0 && drift.LastFailReason == "") chains.Append($"\n    0 点で確定: {t:0.0}s {session.Progress.Distance:0}m");
                    else { failed++; chains.Append($"\n    失敗: {t:0.0}s {session.Progress.Distance:0}m {drift.LastFailReason}"); }
                }
                chainWas = drift.ChainActive;
                totalWas = drift.Total;
                float here = session.Progress.Distance;
                // 外へふくらむ失敗の多い後半（1650〜2300m）の、0.2 秒ごとの様子（最初の 1 周ぶん）
                bool watch = t < 150f && here > 1650f && here < 2300f;
                if (watch && t >= sampleAt && trace.Length < 40000)
                {
                    sampleAt = t + 0.2f;
                    trace.Append($"\n    {t:0.0}s {session.Progress.Distance:0}m 横{session.Progress.Lateral:+0.0;-0.0} {car.SpeedKmh:0}km/h(目標{ai.TargetSpeed * 3.6f:0}) {ai.State} 角度{ai.DriftAngle:0}° {car.Powertrain.Gear}速 キー{ai.LastInput.steer:+0.0;-0.0} 舵{car.SteerAngleDeg:0}° アクセル{car.command.throttle:0.0} 後輪グリップ{DriveAssist.RearGripRatio(car, true):0.00} 点{drift.Total + drift.PendingPoints}");
                }
                if (session.Result != null || session.Timer.Phase == TimingPhase.Finished) break;
            }
            long score = session.Result != null ? session.Result.score : drift.Total;
            log.Append($"\n  結果: {score:N0} 点（{t:0} 秒・1 秒あたり {score / Mathf.Max(t, 1f):0} 点）・ドリフト {driftTime:0} 秒・いちばん長い連続 {drift.BestChain:N0}・確定 {banked}・失敗 {failed}・サイドブレーキ {ai.Entries} 回・振り返し {ai.Transitions} 回・立て直し {ai.Recoveries} 回・壁 {car.WallHitCount} 回");
            log.Append("\n  連続:").Append(chains);
            log.Append("\n  様子:").Append(trace);
            Debug.Log("[SCENARIO] " + log);
            yield return Unload();
            Assert.Greater(score, 0, "点が入る");
        }
    }
}
