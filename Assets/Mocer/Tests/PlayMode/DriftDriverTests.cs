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
using ContestRun = Mocer.Story.ContestRun;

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
            Time.timeScale = 1f; // RunOneLap が読み込みの間だけ止めた時間を戻す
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
            public int[] failPhase = new int[6]; // 失敗したときの走り方（立て直しに入る前の DriftDriver.Phase）ごとの回数
        }

        /// <summary>1 回の走りの結果。</summary>
        class RunResult
        {
            public long score;
            public float seconds;
            public int fails, recoveries, walls, reversals, resets, shiftTries, shiftRefused;
            public int[] entriesByGear = new int[8];
            public bool finished;
            public string stuckAt = ""; // 回りきれなかったときの、最後の様子
            public string car = "";     // 走った車（名前・馬力・重さ・タイヤのグリップ）
            public int offTracks;       // コースアウトの回数（道の縁から 2.5m より外に 0.4 秒より長くいた回数。採点が連続を失うのと同じ決まり）
            public readonly List<string> offTrackAt = new List<string>(); // コースアウトした場所と、そのときの AI の走り方（例: "1340m 外 Recover"）
        }

        /// <summary>
        /// 部品やタイヤを付けた車（ストーリーの相手と同じ作り方 StoryRival.BuildCar）。比べの設定の「車」にこの名前を書くと、この車で走る。
        /// 名前が無いものは、CarCatalog の id（部品なし・はじめのタイヤ）として扱う。
        /// </summary>
        static readonly Dictionary<string, Mocer.Story.StoryRival> BuiltCars = new Dictionary<string, Mocer.Story.StoryRival>
        {
            // 3 章の御堂の案（Claude の案）: 1 章の仕上げ前（力 ×0.6・軽量化 2・車高調 2・セミスリック）から、力を元の約 320 馬力に戻し、2way LSD を足す
            ["御堂3"] = new Mocer.Story.StoryRival { carId = "yogiri", parts = new[] { "weight2", "susp2", "lsd2" }, tire = "semislick" },
            // 同じ部品で、タイヤだけはじめのもの（タイヤの違いを見る）
            ["御堂3・スポーツ"] = new Mocer.Story.StoryRival { carId = "yogiri", parts = new[] { "weight2", "susp2", "lsd2" }, tire = "sport" },
            // プレイヤーが 3 章で付けられる、鷲尾の中古の部品を全部付けた最初の車（StoryChapters.TuneParts）
            ["kazahana+中古"] = new Mocer.Story.StoryRival { carId = "kazahana", parts = new[] { "engine1", "weight1", "brake1", "lsd1", "susp1" }, tire = "highgrip" },
            ["murakumo+中古"] = new Mocer.Story.StoryRival { carId = "murakumo", parts = new[] { "engine1", "weight1", "brake1", "lsd1", "susp1" }, tire = "highgrip" },
            // 大会の前の棚（StoryChapters.ContestTuneParts）まで付けた最初の車: 中古の部品に、切れ角アップ・2way LSD を足し、タイヤはドリフト用（またはハイグリップのまま）
            ["kazahana+大会"] = new Mocer.Story.StoryRival { carId = "kazahana", parts = new[] { "engine1", "weight1", "brake1", "lsd2", "susp1", "steer1" }, tire = "drift" },
            ["kazahana+大会・ハイグリップ"] = new Mocer.Story.StoryRival { carId = "kazahana", parts = new[] { "engine1", "weight1", "brake1", "lsd2", "susp1", "steer1" }, tire = "highgrip" },
        };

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
        IEnumerator RunOneLap(System.Action<DriftDriver> set, List<CornerStats> stats, RunResult result, int laps = 1, Mocer.Story.StoryRival build = null)
        {
            // シーンを読み込む間は、時間を止めて物理も手で進める形にする。止めないと、読み込みの間に、実際にかかった時間に合わせて
            // 物理と車（FixedUpdate）が何歩か勝手に進み、その歩数が毎回少し違うので、同じ設定でもスタート前の車の状態がずれ、
            // テストを流し直すと点が変わった（2026-12-17。最初の数回を捨てても、途中の走りの点が変わった）
            Time.timeScale = 0f;
            Physics.simulationMode = SimulationMode.Script;
            yield return Load("Circuit");
            yield return null;
            var session = Object.FindAnyObjectByType<CourseSession>();
            var car = Object.FindAnyObjectByType<VehicleController>();
            if (build != null)
            {
                // 部品やタイヤを付けた車に作り直す（公式戦の相手の車と同じやり方。StoryRace）
                car.spec = build.BuildCar();
                car.Setup();
            }
            result.car = $"{car.spec.displayName} {Mocer.Garage.CarStats.PeakPower(car.spec, out _):0}PS {car.spec.body.mass:0}kg グリップ {Mocer.Garage.CarStats.Grip(car.spec):0.00}";
            Physics.simulationMode = SimulationMode.Script;
            car.GetComponent<PlayerDriverInput>().enabled = false;
            car.externalStepping = true;
            session.externalStepping = true;
            session.Initialize();
            for (int i = 0; session.Mode != EventMode.Drift && i < 5; i++) session.SwitchMode();
            session.lapsOverride = laps; // 大会と同じく、決めた周の数で、ゲームと同じ所（スタートラインを越えた所）で終わる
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
            Time.timeScale = 1f; // 走る間は、ふだんどおり（走りはこのフレームの中で、手で 0.01 秒ずつ進める）
            DriftScorer drift = session.Drift;
            bool chainWas = false;
            long totalWas = 0;
            int lastDriftCorner = -1, recoveriesWas = 0;
            DriftDriver.Phase lastPhase = DriftDriver.Phase.Grip;
            float offTime = 0f; // コースアウトしている時間（大会の罰則の形を決めるために数える）
            float startProgress = session.Progress.Progress, t;
            for (t = 0f; t < 170f * laps; t += Dt)
            {
                car.command = ai.Drive(Dt);
                car.Step(Dt);
                Physics.Simulate(Dt);
                session.Tick(Dt);
                float here = path.WrapDistance(session.Progress.Distance);
                int c = CornerAt(corners, here);
                float offBefore = offTime;
                offTime = session.OffTrack ? offTime + Dt : 0f;
                if (offBefore <= session.offTrackSeconds && offTime > session.offTrackSeconds)
                {
                    // 内か外か: 近いコーナーの曲がる向きと、はみ出した側で決める（コーナーの外でなければ「直線」）
                    string side = c < 0 ? "直線" : Mathf.Sign(session.Progress.Lateral) == corners[c].sign ? "内" : "外";
                    // 走り方は、立て直しに入る前のもの（7m で立て直しに切り替わるので、8.5m の線を越えるときはいつも立て直し）
                    result.offTrackAt.Add($"{Mathf.Round(here / 20f) * 20f:0}m {side} {lastPhase}{(drift.ChainActive ? "・連続中" : "")}");
                }
                if (ai.State != DriftDriver.Phase.Recover) lastPhase = ai.State;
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
                    // 失敗は、連続がドリフトしていたコーナーに数える（出口で流れて、次のコーナーの範囲で道の外へ出ることがある）
                    int fc = lastDriftCorner >= 0 ? lastDriftCorner : c;
                    if (drift.Total > totalWas)
                    {
                        if (lastDriftCorner >= 0) stats[lastDriftCorner].banked += drift.Total - totalWas;
                    }
                    else if (!(drift.LastBanked == 0 && drift.LastFailReason == ""))
                    {
                        result.fails++;
                        if (fc >= 0)
                        {
                            stats[fc].failPhase[(int)lastPhase]++;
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
                if (session.Result != null) { result.finished = true; break; } // ゲームと同じく、laps 周してスタートラインを越えたら終わり
            }
            if (result.finished)
            {
                // 点とコースアウト・R の回数は、ゲームと同じ所（CourseSession の走り終わり）で決まったものを使う
                result.score = session.Result.score;
                result.offTracks = session.Result.offTracks;
                result.resets = session.Result.resets;
            }
            else
            {
                drift.Finish(); // 回りきれなかった: そこまでの点
                result.score = drift.Total;
                result.offTracks = session.OffTrackCount;
                result.resets = session.ResetCount;
            }
            result.seconds = t;
            result.walls = car.WallHitCount;
            result.reversals = ai.Reversals;
            result.shiftTries = ai.ShiftDownTries;
            result.shiftRefused = ai.ShiftDownRefused;
            System.Array.Copy(ai.EntriesByGear, result.entriesByGear, 8);
            if (!result.finished)
                result.stuckAt = $"{path.WrapDistance(session.Progress.Distance):0}m 横{session.Progress.Lateral:+0.0;-0.0} {car.SpeedKmh:0}km/h {ai.State} 滑り{car.BodySlipAngleDeg:0}°";
            Time.timeScale = 0f; // 片付けの間も、車を勝手に進めない
            yield return Unload();
        }

        /// <summary>
        /// 大会のコースアウトの罰則の案ごとに、点の中央の値を出す（走りはそのまま、点だけ計算し直す）。
        /// いまの採点は、コースアウトで連続を失う（それまでの確定していない点が消える）。そのうえで、
        /// 案 A: 罰則なし（いまのまま）・案 B: 1 回ごとに 1 割引き・案 C: 1 回ごとに半分・案 D: 1 回でもあればその走りは 0 点。
        /// </summary>
        static string OffTrackRules(List<(long score, int off)> runs)
        {
            long Median(System.Func<(long score, int off), double> f)
            {
                var v = new List<double>();
                foreach (var r in runs) v.Add(f(r));
                v.Sort();
                return (long)((v[(v.Count - 1) / 2] + v[v.Count / 2]) / 2);
            }
            int total = 0, clean = 0;
            var counts = new StringBuilder();
            foreach (var r in runs) { total += r.off; if (r.off == 0) clean++; counts.Append($" {r.off}"); }
            // 大会の相手の点の決め方（1 割引きの点の低い順に 5 番目と 12 番目）で、この設定なら何点になるか
            var finals = new List<double>();
            foreach (var r in runs) finals.Add(r.score * System.Math.Pow(0.9, r.off));
            finals.Sort();
            string contest = finals.Count >= 12 ? $"・大会の決め方（1 割引きの 5 番目 / 12 番目）: {finals[4]:N0} / {finals[11]:N0}" : "";
            return $"コースアウト 1 回 平均 {(float)total / Mathf.Max(1, runs.Count):0.0} 回（{counts.ToString().Trim()}）・0 回の走り {clean}/{runs.Count}{contest}"
                 + $"・罰則の案ごとの中央: A なし {Median(r => r.score):N0}・B 1 割引き {Median(r => r.score * System.Math.Pow(0.9, r.off)):N0}"
                 + $"・C 半分 {Median(r => r.score * System.Math.Pow(0.5, r.off)):N0}・D 0 点 {Median(r => r.off > 0 ? 0 : r.score):N0}";
        }

        /// <summary>試作のテスト用: その車を（持っていなければ買って）いまの車にする。シーンを読み込む前に呼ぶ。</summary>
        static void UseCar(string carKey)
        {
            string carId = BuiltCars.TryGetValue(carKey, out var built) ? built.carId : carKey;
            var profile = Mocer.Save.GameProfile.Current;
            profile.money = 999999;
            profile.story.cleared = true; // 御堂の車（ストーリーを終えると買える）も買えるように
            if (!Mocer.Garage.GarageLogic.OwnsCar(profile, carId))
                Assert.AreEqual(Mocer.Garage.PurchaseResult.Ok, Mocer.Garage.GarageLogic.BuyCar(profile, carId), carId + " を買えない");
            Assert.AreEqual(Mocer.Garage.PurchaseResult.Ok, Mocer.Garage.GarageLogic.SwitchCar(profile, carId), carId + " に乗り換えられない");
            Mocer.Save.GameProfile.Save();
        }

        /// <summary>
        /// DriftDriver の設定を変えて、湾岸を 1 周ずつ走り比べる。
        /// 少しの違いで結果が大きく変わる（連続は、確定すれば全部入り、失敗すれば全部消える）ので、1 つの設定を、
        /// 目標の角度を少しずらした 16 通りで走らせて、中央の値で比べる。コーナーごとに、確定した点と失敗の理由も数える。
        /// </summary>
        [UnityTest]
        [Timeout(7200000)]
        public IEnumerator 試作_ドリフトのAIの設定を1周ずつ比べる()
        {
            SkipUnlessTrial();

            // 車の指定が無い（null）ものは Yogiri 280R（御堂の車）で走る
            var configs = new List<(string name, System.Action<DriftDriver> set, string car)>
            {
                ("基本", a => { }, null),
                // 今日（2026-12-17）足した直しを切った、前（5b54bcc）の走りに近いもの（立て直しの狙い方・終え方とシフトダウンの決め方は、切れないので新しいまま）
                ("前の走りに近い", a => { a.recoverTowardTrack = false; a.outwardLimit = 99f; a.anglePredictSeconds = 0f; a.gripCornerAware = false;
                                         a.exitLateralGuard = false; a.linkSeconds = 0f; a.minEntrySpeed = 30f / 3.6f; a.entryGearsAbove = 9; }, null),
                ("つながない", a => a.linkSeconds = 0f, null),
                ("見張りなし", a => a.exitLateralGuard = false, null),
                ("速いシフト", a => a.shiftRetrySeconds = 0.1f, null),
                // 腕前の段階（ApplyTier）
                ("段階E", a => a.ApplyTier("E"), null),
                ("段階D", a => a.ApplyTier("D"), null),
                ("段階C", a => a.ApplyTier("C"), null),
                ("段階B", a => a.ApplyTier("B"), null),
                ("段階A", a => a.ApplyTier("A"), null),
                ("段階S", a => a.ApplyTier("S"), null),
                ("段階SS", a => a.ApplyTier("SS"), null),
                // 車ごとの比べ（「上の差は車で付ける」を確かめる。最初の 6 台は FR・約 120 馬力にそろえてあるので、軽い Kazahana と重い Murakumo の 2 台で代表する）
                ("車SS・Kaze 200T", a => a.ApplyTier("SS"), "kaze200t"),
                ("車C・Kaze 200T", a => a.ApplyTier("C"), "kaze200t"),
                ("車SS・Kazahana 160", a => a.ApplyTier("SS"), "kazahana"),
                ("車C・Kazahana 160", a => a.ApplyTier("C"), "kazahana"),
                ("車SS・Murakumo 250", a => a.ApplyTier("SS"), "murakumo"),
                ("車C・Murakumo 250", a => a.ApplyTier("C"), "murakumo"),
                ("車SS・Hibari MR", a => a.ApplyTier("SS"), "hibari"),
                ("車C・Hibari MR", a => a.ApplyTier("C"), "hibari"),
                ("車SS・Oboro GT", a => a.ApplyTier("SS"), "oboro"),
                ("車C・Oboro GT", a => a.ApplyTier("C"), "oboro"),
                ("車SS・Ikazuchi 4WD", a => a.ApplyTier("SS"), "ikazuchi"),
                // 大会の相手とプレイヤーの車の見込み（BuiltCars）
                ("御堂3", a => a.ApplyTier("SS"), "御堂3"),
                ("御堂3・スポーツ", a => a.ApplyTier("SS"), "御堂3・スポーツ"),
                ("中古SS・Kazahana 160", a => a.ApplyTier("SS"), "kazahana+中古"),
                ("中古SS・Murakumo 250", a => a.ApplyTier("SS"), "murakumo+中古"),
                // 出口の見張りの強さ（コースアウトの多くは、コーナーの出口で角度と勢いが残ったまま外へ流れたもの。2026-12-17）
                ("御堂3・見張り中", a => { a.ApplyTier("SS"); a.exitGuardLook = 1f; a.exitGuardMargin = 2f; a.exitGuardGain = 0.5f; }, "御堂3"),
                ("御堂3・見張り強", a => { a.ApplyTier("SS"); a.exitGuardLook = 1.2f; a.exitGuardMargin = 2.5f; a.exitGuardGain = 0.8f; }, "御堂3"),
                ("御堂3・見張り強＋戻す", a => { a.ApplyTier("SS"); a.exitGuardLook = 1.2f; a.exitGuardMargin = 2.5f; a.exitGuardGain = 0.8f; a.exitGuardLift = true; }, "御堂3"),
                ("御堂3・戻す", a => { a.ApplyTier("SS"); a.exitGuardLift = true; }, "御堂3"),
                ("御堂3・もう一度", a => a.ApplyTier("SS"), "御堂3"), // 「御堂3」と同じ。同じ点になるか（走りが毎回同じか）を確かめる
                ("中古SS・Kazahana 160・見張り中", a => { a.ApplyTier("SS"); a.exitGuardLook = 1f; a.exitGuardMargin = 2f; a.exitGuardGain = 0.5f; }, "kazahana+中古"),
                // 大会の出場者の車と腕の候補（2026-12-17。罰則のあとの点で、白石が御堂の次になる組み合わせを探す）
                ("候補・Kaze 200T S", a => a.ApplyTier("S"), "kaze200t"),
                ("候補・Kazakiri 16M A", a => a.ApplyTier("A"), "kazakiri"),
                ("候補・Kazakiri 16M S", a => a.ApplyTier("S"), "kazakiri"),
                ("候補・Kazakiri 16M C", a => a.ApplyTier("C"), "kazakiri"),
                ("候補・Kazahana 160 S", a => a.ApplyTier("S"), "kazahana"),
                ("候補・Kazahana 160 B", a => a.ApplyTier("B"), "kazahana"),
                ("候補・Kazahana 160 C", a => a.ApplyTier("C"), "kazahana"),
                ("候補・Murakumo 250 C", a => a.ApplyTier("C"), "murakumo"),
                ("候補・Tsumuji 16V C", a => a.ApplyTier("C"), "tsumuji16v"),
                ("候補・Nowaki AWD B", a => a.ApplyTier("B"), "nowaki"),
                // 大会のプレイヤーの見込み（AI を乗せた目安。人の点ではない）
                ("見込み・Kazahana 160＋大会の部品 SS", a => a.ApplyTier("SS"), "kazahana+大会"),
                ("見込み・Kazahana 160＋大会の部品・ハイグリップ SS", a => a.ApplyTier("SS"), "kazahana+大会・ハイグリップ"),
                ("見込み・Kazahana 160＋中古 SS", a => a.ApplyTier("SS"), "kazahana+中古"),
            };
            string only = System.Environment.GetEnvironmentVariable("MOCER_DRIFT_CONFIGS"); // 例: "基本,押し上限なし"
            float[] jitter = Jitter16;
            int laps = int.TryParse(System.Environment.GetEnvironmentVariable("MOCER_DRIFT_LAPS"), out int l) ? Mathf.Max(1, l) : 1; // 例: 2 = 大会と同じ 2 周

            var log = new StringBuilder($"ドリフトの AI の設定の比べ（車の指定が無いものは Yogiri 280R・湾岸 {laps} 周・{jitter.Length} 通りずつ）:");
            List<(float from, float to, float radius, float sign)> cornerList = null;
            string carNow = null; // いま乗っている車（変わったら、最初の 1 回を捨てて走り直す）
            foreach ((string name, System.Action<DriftDriver> set, string car) in configs)
            {
                if (!string.IsNullOrEmpty(only) && System.Array.IndexOf(only.Split(','), name) < 0) continue;
                string carId = car ?? "yogiri";
                if (carId != carNow)
                {
                    UseCar(carId);
                    carNow = carId;
                    // 車を変えたら最初に 1 回走って捨てる（走りが前と同じかの印。前は、テストの最初の 2〜3 回で点が変わったので 3 回捨てていた）
                    var warmLine = new StringBuilder();
                    for (int warm = 0; warm < 1; warm++)
                    {
                        var wr = new RunResult();
                        yield return RunOneLap(a => set(a), new List<CornerStats>(), wr, 1, BuiltCars.TryGetValue(carId, out var w) ? w : null);
                        warmLine.Append($" {wr.score:N0}");
                    }
                    // 捨てた 1 本（この設定・ずらし 0・1 周）。あとの「ずらし 0」の 1 周と同じなら、テストを始めたばかりでも走りは同じ
                    // （読み込みの間に時間を止めるようにしてから、捨てなくても同じ点になった。2026-12-17。前は 3 本捨てていた）
                    log.Append($"\n  （{carId} に乗り換えて捨てた 1 本・{name} の設定・ずらし 0・1 周:{warmLine}）");
                }
                BuiltCars.TryGetValue(carId, out Mocer.Story.StoryRival build);
                string carText = "";
                var stats = new List<CornerStats>();
                var scores = new List<long>();
                var line = new StringBuilder();
                int fails = 0, recoveries = 0, unfinished = 0, reversals = 0, resets = 0, shiftTries = 0, shiftRefused = 0, transitions = 0;
                var gears = new int[8];
                var stuck = new StringBuilder();
                var runs = new List<(long score, int off)>(); // 罰則の案ごとの点を出すため
                var offPlaces = new Dictionary<string, int>(); // コースアウトした場所ごとの回数
                float seconds = 0f;
                foreach (float j in jitter)
                {
                    var r = new RunResult();
                    DriftDriver made = null;
                    yield return RunOneLap(a => { set(a); a.targetAngle += j; made = a; }, stats, r, laps, build);
                    carText = r.car;
                    transitions += made != null ? made.Transitions : 0;
                    shiftTries += r.shiftTries;
                    shiftRefused += r.shiftRefused;
                    for (int g = 0; g < 8; g++) gears[g] += r.entriesByGear[g];
                    scores.Add(r.score);
                    runs.Add((r.score, r.offTracks + r.resets)); // R で戻したのも、コースアウト 1 回と数える（大会の決まりの案）
                    foreach (string at in r.offTrackAt) offPlaces[at] = offPlaces.TryGetValue(at, out int n) ? n + 1 : 1;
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
                log.Append($"\n  {name}（{carText}）: 中央 {median:N0} 点・平均 {sum / scores.Count:N0} 点（{line.ToString().Trim()}）・1 回 平均 {seconds / jitter.Length:0} 秒・失敗 {fails}・立て直し {recoveries}・バック {reversals}・戻す {resets}・回りきれず {unfinished}・振り返し {transitions}・シフトダウン {shiftTries} 回（断られた {shiftRefused}）・入ったギア 2速 {gears[2]} 3速 {gears[3]}");
                log.Append(stuck);
                log.Append("\n    " + OffTrackRules(runs));
                var places = new List<KeyValuePair<string, int>>(offPlaces);
                places.Sort((x, y) => y.Value.CompareTo(x.Value));
                log.Append("\n    コースアウトした場所（多い順）:");
                for (int k = 0; k < places.Count && k < 12; k++) log.Append($" {places[k].Key}×{places[k].Value}");
                for (int i = 0; i < stats.Count && i < cornerList.Count; i++)
                {
                    var c = cornerList[i];
                    var st = stats[i];
                    var phases = new StringBuilder();
                    for (int k = 0; k < st.failPhase.Length; k++)
                        if (st.failPhase[k] > 0) phases.Append($" {(DriftDriver.Phase)k}{st.failPhase[k]}");
                    log.Append($"\n    {c.from,5:0}m {(c.sign > 0 ? "右" : "左")}R{c.radius:0}: 確定 {st.banked,6:N0}  ドリフト {st.driftSeconds,4:0.0} 秒  回る {st.spins} 内へ {st.offInside} 外へ {st.offOutside} 壁 {st.walls}  立て直し {st.recoveries}  失敗のとき:{phases}");
                }
            }
            Debug.Log("[SCENARIO] " + log);
        }

        /// <summary>目標の角度のずらし [度]（16 通り。設定の比べと、大会の相手の点の測り方で使う）。</summary>
        static readonly float[] Jitter16 = { 0f, 0.3f, -0.3f, 0.6f, -0.6f, 0.9f, -0.9f, 1.2f, -1.2f, 1.5f, -1.5f, 1.8f, -1.8f, 2.1f, -2.1f, 2.4f };

        /// <summary>大会の出場者の車（StoryContestEntrant と同じ作り方）。</summary>
        static Mocer.Story.StoryRival CarOf(Mocer.Story.StoryContestEntrant e) =>
            new Mocer.Story.StoryRival { carId = e.carId, parts = e.parts, tire = e.tire, powerScale = e.powerScale };

        /// <summary>
        /// 3 章のドリフト大会の相手の点を測り、StoryChapters.WanganDrift に書いてある点と同じかを確かめる（重いので MOCER_DRIFT_TRIAL=1 のときだけ）。
        /// 決まり（数字を見る前に決めた。2026-12-17）: 出場者ごとに、目標の角度を 16 通りにずらして湾岸 1 周を走らせ、罰則のあとの点の低い順に並べて、
        /// 5 番目を 1 本目、12 番目を 2 本目にする（2 本走ったときの、ふつうの悪いほうと良いほう）。同じ点なら、ずらしの一覧の前のものを先にする。
        /// 違っていたら、ログに出る ContestRun の行に書き直す（AI や物理を変えたら、測り直す）。
        /// </summary>
        [UnityTest]
        [Timeout(7200000)]
        public IEnumerator 試作_大会の相手の点を測る()
        {
            SkipUnlessTrial();
            var spec = Mocer.Story.StoryChapters.WanganDrift;
            var log = new StringBuilder($"ドリフト大会「{spec.title}」の相手の点（湾岸 {spec.laps} 周・16 本・罰則のあとの点の低い順に 5 番目と 12 番目）:");
            bool allMatch = true;
            foreach (var e in spec.entrants)
            {
                UseCar(e.carId);
                var runs = new List<(long final, long raw, int off, float j, int index)>();
                for (int k = 0; k < Jitter16.Length; k++)
                {
                    float j = Jitter16[k];
                    var r = new RunResult();
                    yield return RunOneLap(a => { a.ApplyTier(e.tier); a.targetAngle += j; }, new List<CornerStats>(), r, spec.laps, CarOf(e));
                    int off = r.offTracks + r.resets;
                    runs.Add((spec.Final(r.score, off), r.score, off, j, k));
                }
                runs.Sort((x, y) => x.final != y.final ? x.final.CompareTo(y.final) : x.index.CompareTo(y.index));
                var first = runs[4];
                var second = runs[11];
                var all = new StringBuilder();
                foreach (var r in runs) all.Append($" {r.final:N0}");
                bool match = e.runs != null && e.runs.Length >= 2
                             && e.runs[0].raw == first.raw && e.runs[0].offTracks == first.off && Mathf.Approximately(e.runs[0].jitter, first.j)
                             && e.runs[1].raw == second.raw && e.runs[1].offTracks == second.off && Mathf.Approximately(e.runs[1].jitter, second.j);
                allMatch &= match;
                log.Append($"\n  {e.name}（{e.carId}・{e.tier}）{(match ? "同じ" : "違う")}: 1 本目 {first.final:N0}（{first.raw:N0} 点・コースアウト {first.off}）"
                         + $"・2 本目 {second.final:N0}（{second.raw:N0} 点・コースアウト {second.off}）・16 本（低い順）:{all}");
                log.Append($"\n    runs = new[] {{ new ContestRun({first.raw}, {first.off}, {first.j:0.0}f), new ContestRun({second.raw}, {second.off}, {second.j:0.0}f) }} }},");
            }
            Debug.Log("[SCENARIO] " + log);
            Assert.IsTrue(allMatch, "書いてある相手の点が、AI が本当に走った点と違う（ログの runs の行に書き直す）");
        }

        /// <summary>
        /// 3 章のドリフト大会の御堂の点は、御堂の AI が本当に走った点（書いてある 2 本を走り直して、点とコースアウトの回数が同じ）。
        /// ふだんのテストでも流す（2 本だけなので軽い）。AI や物理を変えて点が変わったら、ここで気づく → 「試作_大会の相手の点を測る」で測り直す。
        /// </summary>
        [UnityTest]
        public IEnumerator 大会の御堂の点は_AIが本当に走った点()
        {
            var spec = Mocer.Story.StoryChapters.WanganDrift;
            var mido = System.Array.Find(spec.entrants, e => e.name == "御堂");
            Assert.IsNotNull(mido, "大会に御堂がいる");
            UseCar(mido.carId);
            for (int k = 0; k < mido.runs.Length; k++)
            {
                ContestRun stored = mido.runs[k];
                var r = new RunResult();
                yield return RunOneLap(a => { a.ApplyTier(mido.tier); a.targetAngle += stored.jitter; }, new List<CornerStats>(), r, spec.laps, CarOf(mido));
                Assert.IsTrue(r.finished, $"{k + 1} 本目を走りきる");
                Assert.AreEqual(stored.raw, r.score, $"{k + 1} 本目の点（ずらし {stored.jitter}°）が、書いてある点と同じ");
                Assert.AreEqual(stored.offTracks, r.offTracks + r.resets, $"{k + 1} 本目のコースアウトと R の回数が、書いてある回数と同じ");
            }
        }

        /// <summary>
        /// 腕前の段階（ApplyTier）は、上の段階ほど点が高い（湾岸 1 周を 8 通りずつ。中央の値で E < C < A、C < SS）。
        /// A・S・SS の差は誤差の内（上の差は車で付ける）ので、そこは比べない。
        /// </summary>
        [UnityTest]
        [Timeout(3600000)]
        public IEnumerator 試作_ドリフトのAIの段階は_上ほど点が高い()
        {
            SkipUnlessTrial();
            UseCar("yogiri");
            for (int warm = 0; warm < 3; warm++) yield return RunOneLap(a => { }, new List<CornerStats>(), new RunResult(), 1); // 最初の 3 回は捨てる
            float[] jitter = { 0f, 0.3f, -0.3f, 0.6f, -0.6f, 0.9f, -0.9f, 1.2f };
            var medians = new Dictionary<string, long>();
            var log = new StringBuilder("ドリフトの AI の段階（Yogiri 280R・湾岸 1 周・8 通りずつの中央）:");
            foreach (string tier in new[] { "E", "C", "A", "SS" })
            {
                var scores = new List<long>();
                foreach (float j in jitter)
                {
                    var r = new RunResult();
                    yield return RunOneLap(a => { a.ApplyTier(tier); a.targetAngle += j; }, new List<CornerStats>(), r, 1);
                    scores.Add(r.score);
                }
                scores.Sort();
                medians[tier] = (scores[3] + scores[4]) / 2;
                log.Append($" {tier} {medians[tier]:N0}");
            }
            Debug.Log("[SCENARIO] " + log);
            Assert.Less(medians["E"], medians["C"], "E より C が高い");
            Assert.Less(medians["C"], medians["A"], "C より A が高い");
            Assert.Less(medians["C"], medians["SS"], "C より SS が高い");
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
