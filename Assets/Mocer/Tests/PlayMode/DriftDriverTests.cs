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

        /// <summary>DriftDriver の設定を変えて、湾岸を 1 周ずつ走り比べる（1 回の起動で、いくつもの組み合わせを試すため）。</summary>
        [UnityTest]
        [Timeout(1800000)]
        public IEnumerator 試作_ドリフトのAIの設定を1周ずつ比べる()
        {
            SkipUnlessTrial();
            Mocer.Save.GameProfile.Current.money = 999999;
            Mocer.Save.GameProfile.Current.story.cleared = true;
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
            car.Powertrain.AutoShift = true;
            float lap = session.track.Path.Length;

            var configs = new List<(string name, System.Action<DriftDriver> set)>
            {
                ("基本", a => { }),
                ("ゆるめ0.3", a => a.inwardGain = 0.3f),
                ("ゆるめ0.45", a => a.inwardGain = 0.45f),
                ("見込み1.6", a => a.inwardPredictSeconds = 1.6f),
                ("押し0.9", a => a.holdSteer = 0.9f),
                ("押し0.7", a => a.holdSteer = 0.7f),
                ("横の力0.75", a => a.driftMu = 0.75f),
                ("横の力0.95", a => a.driftMu = 0.95f),
                ("角度30", a => a.targetAngle = 30f),
                ("半径80まで", a => a.minDriftCurvature = 1f / 80f),
            };
            var log = new StringBuilder($"ドリフトの AI の設定の比べ（{car.spec.displayName}・湾岸 1 周）:");
            foreach ((string name, System.Action<DriftDriver> set) in configs)
            {
                session.Restart();
                car.FitNewTires();
                Physics.SyncTransforms();
                var ai = new DriftDriver(car, session.track, session.Progress.Distance);
                set(ai);
                DriftScorer drift = session.Drift;
                bool chainWas = false;
                long totalWas = 0;
                int banked = 0, failed = 0, walls0 = car.WallHitCount;
                float driftTime = 0f, t;
                float startProgress = session.Progress.Progress;
                for (t = 0f; t < 160f; t += Dt)
                {
                    car.command = ai.Drive(Dt);
                    car.Step(Dt);
                    Physics.Simulate(Dt);
                    session.Tick(Dt);
                    if (drift.Drifting) driftTime += Dt;
                    if (chainWas && !drift.ChainActive)
                    {
                        if (drift.Total > totalWas) banked++;
                        else if (!(drift.LastBanked == 0 && drift.LastFailReason == "")) failed++;
                    }
                    chainWas = drift.ChainActive;
                    totalWas = drift.Total;
                    if (session.Progress.Progress - startProgress > lap + 30f) break; // スタートの手前から 1 周
                }
                drift.Finish();
                log.Append($"\n  {name,-12} {drift.Total,7:N0} 点  {t,4:0} 秒  ドリフト {driftTime,3:0} 秒  確定 {banked,2}  失敗 {failed,2}  壁 {car.WallHitCount - walls0,2}  連続最大 {drift.BestChain:N0}  入る {ai.Entries}  振り返し {ai.Transitions}  立て直し {ai.Recoveries}");
                yield return null;
            }
            Debug.Log("[SCENARIO] " + log);
            yield return Unload();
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
                // 0.5 秒ごとの様子（最初の 1 周ぶん）
                if (t >= sampleAt && trace.Length < 9000)
                {
                    sampleAt = t + 0.5f;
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
