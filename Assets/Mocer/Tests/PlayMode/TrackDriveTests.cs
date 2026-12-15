using System.Collections;
using System.Text;
using NUnit.Framework;
using Mocer.Controls;
using Mocer.Hud;
using Mocer.Race;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mocer.Tests
{
    /// <summary>
    /// 作ったコースのシーンを読み込み、自動運転で走らせて、走れること・タイムが測れることを確かめる。
    /// 物理はテストから手動で進めるので、2分ぶんの走行も数秒で終わる。
    /// </summary>
    public class TrackDriveTests
    {
        const float Dt = 0.01f;
        SimulationMode previousMode;

        [SetUp]
        public void SetUp()
        {
            previousMode = Physics.simulationMode;
            TestProfileIsolation.ClearSave(); // 前のテストで付けたパーツなどが残らないように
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
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                Object.Destroy(root);
            yield return null;
        }

        class DriveResult
        {
            public bool finished, stuck, lapValid;
            public float time, maxLateral, maxVertical, minWallGap = float.MaxValue, maxSpeed;
            public readonly System.Collections.Generic.List<string> laps = new System.Collections.Generic.List<string>();
            public float stopDistance = -1f, stopSpeedAtFinish; // 峠: ゴール後に止まった場所（コース上の距離）
            public bool spun;
            public float driftTime, longestDrift; // ドリフト角15度以上で走った合計時間と最長
            public int wallHits;
            public int snaps; // 振り返し: ドリフトの向きが1秒以内に逆になった回数（お尻が反対へ振られた）
            public int resets; // 止まってしまい、R（その場に戻す）を押した回数
            public int spins;  // スピンした回数
            public string spinLog = ""; // スピンした直前の様子
            public string wallLog = ""; // 壁に当たった場所と様子
            public int wallsAfterFlick;  // きっかけ補助のサイドブレーキから3秒以内に壁に当たった回数
            public string log = "";
        }

        /// <summary>
        /// 中心線をなぞる自動運転（テスト用）。
        ///  ・ハンドル: Stanley法。「車の向きとコースの向きのずれ」と「前輪の位置の中心線からのずれ」の両方を打ち消すように切る。
        ///    さらにカーブの曲がり具合に合わせた舵角を先に足しておく。車が回りすぎると自然にカウンターを当てる。
        ///  ・速さ: 先のカーブを見て、曲がれる速さまでブレーキで落とす。mu は「このくらい曲がれるはず」という見込み。
        /// </summary>
        static DriverCommand Autopilot(VehicleController car, TrackPath path, float distance, float mu)
        {
            Plan(car, path, distance, mu, out float steerDeg, out float targetSpeed);
            float v = car.Body.linearVelocity.magnitude;
            var cmd = new DriverCommand { steer = Mathf.Clamp(steerDeg / car.spec.steering.maxAngleDeg, -1f, 1f) };
            if (v < targetSpeed) cmd.throttle = Mathf.Clamp01((targetSpeed - v) * 0.35f + 0.15f);
            else cmd.brake = Mathf.Clamp01((v - targetSpeed) * 0.25f);
            return cmd;
        }

        /// <summary>
        /// キーボードで運転する人の代わり（押す/離すの2段階だけ）。
        /// 切りたい舵角が右なら→、左なら←を押し、遅ければ↑、速すぎれば↓を押す。本番と同じ入力補正（DriveAssist）を通す。
        /// </summary>
        static RawInput KeyboardDriver(VehicleController car, TrackPath path, float distance, float mu)
        {
            Plan(car, path, distance, mu, out float steerDeg, out float targetSpeed);
            float v = car.Body.linearVelocity.magnitude;
            float demand = steerDeg - car.SteerAngleDeg; // いまの舵角より右へ切りたいなら+
            return new RawInput
            {
                steer = demand > 1.5f ? 1f : demand < -1.5f ? -1f : 0f,
                throttle = v < targetSpeed - 0.5f ? 1f : 0f,
                brake = v > targetSpeed + 2f ? 1f : 0f
            };
        }

        /// <summary>切りたい舵角 [度] と、出してよい速さ [m/s] を決める。</summary>
        static void Plan(VehicleController car, TrackPath path, float distance, float mu, out float steerDeg, out float targetSpeed)
        {
            Vector3 velocity = car.Body.linearVelocity;
            float v = velocity.magnitude;
            float wheelbase = car.spec.body.wheelbase;
            Vector3 front = car.transform.position + car.transform.forward * (wheelbase * 0.5f);
            TrackProjection p = path.Project(front, distance, 40f);

            // 少し先のコースの向き（速いほど先を見る）
            TrackFrame ahead = path.Evaluate(p.distance + Mathf.Clamp(v * 0.25f, 0f, 8f));
            float headingError = Vector3.SignedAngle(Flat(car.transform.forward), Flat(ahead.forward), Vector3.up);
            float crossTrack = Mathf.Atan2(-1.2f * p.lateral, v + 2f) * Mathf.Rad2Deg;
            float feedForward = Mathf.Atan(wheelbase * ahead.curvature) * Mathf.Rad2Deg;
            steerDeg = headingError + crossTrack + feedForward;

            targetSpeed = 70f;
            for (float s = 0f; s <= 180f; s += 3f)
            {
                float k = 0f;
                for (float w = -4f; w <= 4f; w += 2f) k = Mathf.Max(k, Mathf.Abs(path.Evaluate(p.distance + s + w).curvature));
                float corner = Mathf.Sqrt(mu * 9.81f / Mathf.Max(k, 1e-4f));
                float allowed = Mathf.Sqrt(corner * corner + 2f * 0.55f * 9.81f * Mathf.Max(0f, s - v * 0.3f));
                targetSpeed = Mathf.Min(targetSpeed, allowed);
            }
        }

        /// <summary>
        /// ドリフトしようとするキーボード操作（初心者がドリフトを狙うときの操作を再現する）:
        ///  ・ブレーキと直線は KeyboardDriver と同じ（コーナーの手前で、曲がれる速さまで落とす）
        ///  ・コーナー（半径60m未満）に入ったら、曲がる向きのキーと↑を押しっぱなしにする
        ///  ・お尻が出すぎたら（35度以上）曲がる向きのキーを離して、補助に任せる
        ///  ・道の外側の壁に近づいたら、曲がる向きのキーを押し続ける（内側へ向ける）／内側に寄りすぎたらキーを離す
        /// </summary>
        static RawInput DriftAttemptDriver(VehicleController car, TrackPath path, float distance, float mu, TrackDefinition def, float lateral)
        {
            RawInput raw = KeyboardDriver(car, path, distance, mu);
            Plan(car, path, distance, mu, out _, out float targetSpeed);
            float v = car.Body.linearVelocity.magnitude;
            // 少し先のカーブの向きと強さ（右カーブなら+）
            float k = 0f;
            for (float s = 0f; s <= Mathf.Max(8f, v * 0.6f); s += 2f) { float c = path.Evaluate(distance + s).curvature; if (Mathf.Abs(c) > Mathf.Abs(k)) k = c; }
            bool corner = Mathf.Abs(k) > 1f / 60f;
            // コーナーの中では、よほど速すぎない限りブレーキは踏まず↑を押し続ける
            if (!corner || v < 35f / 3.6f || v > targetSpeed + 6f) return raw;

            float dir = Mathf.Sign(k);
            float drift = car.BodySlipAngleDeg;          // 右ドリフト（お尻が左へ）なら -
            bool overRotated = -drift * dir > 35f;        // 曲がる向きへ回りすぎている
            bool tooInside = lateral * dir > def.HalfWidth - 1.5f;  // 曲がる向きの内側（右カーブなら右=+）へ寄りすぎ
            bool nearOutside = -lateral * dir > def.HalfWidth - 1.8f; // 外側の壁に近づいている
            // 外側の壁に流されそうなら↑を離して（グリップを戻して）曲がる向きへ向け直す。それ以外は↑を押し続ける
            raw.throttle = nearOutside ? 0f : 1f;
            raw.brake = 0f;
            raw.steer = overRotated || tooInside ? 0f : dir;
            return raw;
        }

        /// <summary>ドリフトを狙う走行で、この時刻までの16秒間を細かく記録する（調査用。0なら記録しない）。</summary>
        static float detailLogUntil = 0f;

        static DriveResult DriveRun(float maxSeconds, float mu, bool keyboard = false, int laps = 1, bool driftAttempt = false, bool driftAssist = true)
        {
            var session = Object.FindAnyObjectByType<CourseSession>();
            var car = Object.FindAnyObjectByType<VehicleController>();
            Assert.IsNotNull(session, "シーンにタイムアタックがある");
            Assert.IsNotNull(car, "シーンに車がある");

            Physics.simulationMode = SimulationMode.Script;
            car.GetComponent<PlayerDriverInput>().enabled = false;
            car.externalStepping = true;
            session.externalStepping = true;
            session.Initialize();
            session.Restart();
            Physics.SyncTransforms();
            car.Powertrain.AutoShift = true;

            TrackDefinition def = session.track.definition;
            TrackPath path = session.track.Path;
            var result = new DriveResult();
            var log = new StringBuilder();
            var assist = new DriveAssist();
            ControlProfile keys = ControlProfile.Keyboard(); // 補正には内部の状態があるので、1回だけ作って使い回す
            keys.driftStart = driftAssist;
            float clock = 0f;
            int wallsBefore = car.WallHitCount;
            System.Action<float> onWall = impulse =>
            {
                if (session.Timer.Phase != TimingPhase.Running) return;
                bool afterFlick = assist.SinceDriftStart < 3f;
                if (afterFlick) result.wallsAfterFlick++;
                float radius = 1f / Mathf.Max(Mathf.Abs(path.Evaluate(session.Progress.Distance).curvature), 1e-4f);
                result.wallLog += $"\n   壁: {clock:0.0}s 距離{session.Progress.Distance:0}m 半径{radius:0}m 横{session.Progress.Lateral:+0.0;-0.0} {car.SpeedKmh:0}km/h 角度{car.BodySlipAngleDeg:0}° 力{impulse:0}" +
                                  (afterFlick ? $" ← きっかけ補助のサイドブレーキから{assist.SinceDriftStart:0.0}秒" : "");
            };
            car.WallHit += onWall;
            float stuckTimer = 0f, nextLog = 0f, lastOffRoadLog = -999f, driftRun = 0f, lastSideTime = -9f;
            int lastSide = 0;
            bool inSpin = false;
            var recent = new System.Collections.Generic.Queue<string>();
            bool braking = false; // 峠: ゴール後、止まるまでブレーキ
            for (float t = 0f; t < maxSeconds; t += Dt)
            {
                clock = t;
                if (braking)
                    car.command = keyboard ? assist.Process(keys, new RawInput { brake = 1f }, car, Dt) : new DriverCommand { brake = 1f };
                else if (keyboard)
                    car.command = assist.Process(keys, driftAttempt ? DriftAttemptDriver(car, path, session.Progress.Distance, mu, def, session.Progress.Lateral)
                                                                    : KeyboardDriver(car, path, session.Progress.Distance, mu), car, Dt);
                else
                    car.command = Autopilot(car, path, session.Progress.Distance, mu);
                car.Step(Dt);
                Physics.Simulate(Dt);
                session.Tick(Dt);
                // スピンの判定: 車の向きと進む向きのずれを全周（±180°）で測る（BodySlipAngleDeg は ±90° までしか出ないため）
                Vector3 localVel = car.transform.InverseTransformDirection(car.Body.linearVelocity);
                float fullAngle = Mathf.Atan2(-localVel.x, localVel.z) * Mathf.Rad2Deg;
                if (Mathf.Abs(fullAngle) > 110f && car.SpeedKmh > 10f)
                {
                    if (!inSpin)
                    {
                        result.spins++;
                        result.spinLog += $"\n   スピン{result.spins}: {t:0.0}秒 距離{session.Progress.Distance:0}m 壁{car.WallHitCount}回目まで" + string.Concat(recent);
                    }
                    inSpin = true;
                    result.spun = true;
                }
                else if (Mathf.Abs(fullAngle) < 30f) inSpin = false;
                if (Mathf.Repeat(t, 0.25f) < Dt * 0.99f)
                {
                    recent.Enqueue($"\n     {t:0.00}s {car.SpeedKmh:0}km/h 角度{fullAngle:0}° 横ずれ{session.Progress.Lateral:+0.0;-0.0} 舵{car.SteerAngleDeg:0}° アクセル{car.command.throttle:0.0} ブレーキ{car.command.brake:0.0} サイド{car.command.handbrake:0.0} 壁{car.WallHitCount}");
                    while (recent.Count > 10) recent.Dequeue();
                }
                if (!braking && Mathf.Abs(car.BodySlipAngleDeg) > 15f && Mathf.Abs(car.BodySlipAngleDeg) < 90f && car.SpeedKmh > 20f)
                {
                    driftRun += Dt;
                    result.driftTime += Dt;
                    result.longestDrift = Mathf.Max(result.longestDrift, driftRun);
                }
                else driftRun = 0f;
                float slip = car.BodySlipAngleDeg;
                if (!braking && car.SpeedKmh > 20f && Mathf.Abs(slip) > 15f)
                {
                    int side = slip > 0f ? 1 : -1;
                    if (side != lastSide && lastSide != 0 && t - lastSideTime < 1f) result.snaps++;
                    lastSide = side;
                    lastSideTime = t;
                }
                if (!braking && session.SinceLastEvent == 0f && (session.LastEvent == TimingEvent.Lap || session.LastEvent == TimingEvent.Finished))
                    result.laps.Add(LapTimer.Format(session.Timer.LastLap.Value) + (session.Timer.LastLapValid ? "" : "（無効）"));
                if (braking)
                {
                    if (car.SpeedKmh < 0.5f) { result.stopDistance = session.Progress.Distance; break; }
                    continue;
                }

                float lateral = Mathf.Abs(session.Progress.Lateral);
                if (session.Timer.Phase == TimingPhase.Running)
                {
                    result.maxLateral = Mathf.Max(result.maxLateral, lateral);
                    result.maxVertical = Mathf.Max(result.maxVertical, Mathf.Abs(session.Progress.Vertical));
                    result.minWallGap = Mathf.Min(result.minWallGap, def.WallDistance - lateral);
                    result.maxSpeed = Mathf.Max(result.maxSpeed, car.SpeedKmh);
                }
                if (driftAttempt && detailLogUntil > 0f && t > detailLogUntil - 16f && t < detailLogUntil && Mathf.Repeat(t, 0.2f) < Dt * 0.99f)
                    log.Append($"\n   {t:0.0}s 距離{session.Progress.Distance:0}m {car.SpeedKmh:0}km/h {car.Powertrain.Gear}速 {car.Powertrain.EngineRpm:0}rpm 横ずれ{session.Progress.Lateral:+0.0;-0.0} 曲率半径{1f / Mathf.Max(Mathf.Abs(path.Evaluate(session.Progress.Distance).curvature), 1e-4f):0}m ドリフト{car.BodySlipAngleDeg:0}° 後輪滑り角{car.RearAxleSlipAngleDeg:0}° 後輪スリップ率{car.Wheels[3].slipRatio:0.00} 舵{car.SteerAngleDeg:0}° 実アクセル{car.command.throttle:0.00} 抑制{assist.SpinGuardCut:0.00}/{assist.TractionCut:0.00} ブレーキ{car.command.brake:0.0} 横G{car.LocalAccelG.x:0.00}");
                bool offRoad = lateral > def.HalfWidth;
                bool logOffRoad = offRoad && t >= lastOffRoadLog + 1f; // コースを外れている間は1秒ごとに記録
                if (t >= nextLog || logOffRoad)
                {
                    if (logOffRoad) lastOffRoadLog = t;
                    log.Append($"\n  {t:0.0}s: 進んだ距離{session.Progress.Progress:0}m(コース上{session.Progress.Distance:0}m) 速度{car.SpeedKmh:0}km/h {car.Powertrain.Gear}速 横ずれ{session.Progress.Lateral:+0.0;-0.0}m ドリフト角{car.BodySlipAngleDeg:0}° 舵角{car.SteerAngleDeg:0}° アクセル{car.command.throttle:0.0} ブレーキ{car.command.brake:0.0}");
                    if (t >= nextLog) nextLog += 10f;
                }

                bool done = def.closed ? session.Timer.Lap > laps : session.Timer.Phase == TimingPhase.Finished;
                if (done)
                {
                    result.finished = true;
                    result.time = def.closed ? session.Timer.BestLap ?? session.Timer.LastLap.Value : session.Timer.Time;
                    result.lapValid = def.closed ? session.Timer.BestLap.HasValue : session.Timer.LapValid;
                    if (def.closed) break;
                    // 峠: ゴールしたら、そのまま止まるまでブレーキをかける
                    braking = true;
                    result.stopSpeedAtFinish = car.SpeedKmh;
                    continue;
                }
                stuckTimer = car.SpeedKmh < 3f && t > 5f ? stuckTimer + Dt : 0f;
                // ドリフトを狙う走行では、止まってしまったらプレイヤーと同じく R を押してコースに戻す
                if (driftAttempt && stuckTimer > 2f && result.resets < 5)
                {
                    car.ResetInPlace();
                    assist.Reset();
                    result.resets++;
                    stuckTimer = 0f;
                    continue;
                }
                if (stuckTimer > 5f) { result.stuck = true; break; }
            }
            car.WallHit -= onWall;
            result.wallHits = car.WallHitCount - wallsBefore;
            result.log = log.ToString();
            return result;
        }

        static void ReportRun(string name, DriveResult r)
        {
            Debug.Log($"[SCENARIO] コース {name}: {(r.finished ? $"完走 ベスト{LapTimer.Format(r.time)}{(r.lapValid ? "" : "（有効な周なし）")}" : r.stuck ? "止まってしまった" : "時間切れ")} " +
                      $"各周[{string.Join(" / ", r.laps)}] 最高{r.maxSpeed:0}km/h 中心からの最大のずれ{r.maxLateral:0.0}m 壁との最小距離{r.minWallGap:0.0}m 路面からの最大の高さのずれ{r.maxVertical:0.0}m" +
                      (r.stopDistance >= 0f ? $" ゴール時{r.stopSpeedAtFinish:0}km/h→{r.stopDistance:0}m地点で停止" : "") + (r.spun ? " スピンあり" : "") + r.log);
        }

        [UnityTest]
        public IEnumerator サーキットを自動運転で3周して_タイムアタックの結果が出る()
        {
            yield return Load("Circuit");
            DriveResult r = DriveRun(480f, 0.8f, laps: 3);
            ReportRun("サーキット", r);
            TrackDefinition def = Object.FindAnyObjectByType<TrackRuntime>().definition;
            CourseSession session = Object.FindAnyObjectByType<CourseSession>();
            RunResult result = session.Result;
            Debug.Log($"[SCENARIO] サーキット タイムアタックの結果: {(result == null ? "なし" : $"ベストラップ{LapTimer.Format(result.time)} ランク{result.rank} 賞金¥{result.prize:N0} 各周[{string.Join(" / ", result.laps)}]")}");

            // コーナーごとの振り返り: ベストの周を振り返り、結果の欄に出る
            CornerReview review = session.Review;
            Assert.IsNotNull(review, "タイムアタックでは振り返りを記録する");
            Assert.IsTrue(review.HasContent);
            Assert.AreEqual(3, review.Laps.Count, "3 周ぶん記録した");
            Assert.IsTrue(review.Chosen.valid);
            Assert.AreEqual(result.time, review.Chosen.lapTime, 0.001f, "振り返るのはベストラップ");
            float sum = 0f;
            foreach (CornerStats s in review.Chosen.stats) sum += s.time;
            Assert.AreEqual(review.Chosen.lapTime, sum, 0.3f, "コーナーごとの時間を足すと、ほぼその周のタイム");
            Debug.Log("[SCENARIO] サーキット コーナーごとの振り返り（自動運転）\n" + string.Join("\n", review.FactLines()) + "\n" +
                      string.Join("\n", review.Advice()) + "\n" + string.Join("\n", review.Tips("Q")));
            var hud = Object.FindAnyObjectByType<Mocer.Hud.TelemetryHUD>();
            if (hud != null && hud.Canvas != null)
            {
                hud.Refresh();
                Canvas canvas = hud.Canvas;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = Camera.main;
                canvas.planeDistance = 0.5f;
                Canvas.ForceUpdateCanvases();
                SkidPadSceneTestsCapture.Save(Camera.main, "Logs/corner_review.png", 1280, 720);

                // 直すところが 3 つ（いちばん長い文）のとき: 欄が右下のお金の欄（上端 600）に届かない
                session.ShowResultForTest(result, WorstCaseReview(review));
                GameMessages.Post("タイヤが残り 18%（グリップ -20%）。とても滑りやすいので、N で新品に交換しよう（¥15,000）", Color.white, 8f);
                hud.Refresh();
                Canvas.ForceUpdateCanvases();
                SkidPadSceneTestsCapture.Save(Camera.main, "Logs/corner_review_advice.png", 1280, 720);
                RectTransform panel = null;
                foreach (RectTransform rt in canvas.GetComponentsInChildren<RectTransform>())
                    if (rt.name == "Review") panel = rt;
                Assert.IsNotNull(panel, "振り返りの欄が出ている");
                float top = -panel.anchoredPosition.y, bottom = top + panel.sizeDelta.y;
                Debug.Log($"[SCENARIO] 振り返りの欄（直すところ 3 つ・お知らせあり）: 上端 {top:0}・下端 {bottom:0}（画面の下端 720）");
                Assert.Greater(top, 324f, "振り返りの欄は、左上の速度の欄（下端 324）より下");
                Assert.Less(bottom, 712f, "振り返りの欄が、画面の下からはみ出さない");

                // 記録なし（コースアウトだけ）とドリフトの結果: タイム・得点の字が、横に並べたランクの字に重ならない
                var invalid = new RunResult { courseEvent = session.CurrentEvent, valid = false, time = 95f, rank = Rank.None, moneyAfter = result.moneyAfter };
                invalid.laps.Add("1:35.000（無効）");
                CourseEvent driftEvent = session.Events.Find(e => e.mode == EventMode.Drift);
                var drift = new RunResult { courseEvent = driftEvent, valid = true, score = 123456, time = 160f, rank = Rank.A, prize = 30000, moneyAfter = result.moneyAfter };
                foreach ((RunResult shown, string file, string expected) in new[]
                         { (invalid, "Logs/result_invalid.png", "記録なし（コースアウト）"), (drift, "Logs/result_drift.png", "得点 123,456") })
                {
                    session.ShowResultForTest(shown, null);
                    hud.Refresh();
                    Canvas.ForceUpdateCanvases();
                    SkidPadSceneTestsCapture.Save(Camera.main, file, 1280, 720);
                    UnityEngine.UI.Text value = null;
                    foreach (UnityEngine.UI.Text t in canvas.GetComponentsInChildren<UnityEngine.UI.Text>())
                        if (t.text == expected) value = t;
                    Assert.IsNotNull(value, $"結果に「{expected}」が出ている");
                    Debug.Log($"[SCENARIO] 結果の字「{expected}」の幅 {value.preferredWidth:0}（欄 {value.rectTransform.sizeDelta.x:0}）");
                    Assert.LessOrEqual(value.preferredWidth, value.rectTransform.sizeDelta.x, $"「{expected}」がランクの字に重ならない");
                    foreach (RectTransform rt in canvas.GetComponentsInChildren<RectTransform>())
                        Assert.AreNotEqual("Review", rt.name, "振り返りが無いときは、振り返りの欄を出さない");
                }
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            }
            yield return Unload();

            Assert.IsNotNull(result, "3周走ると結果が出る");
            Assert.AreEqual(3, result.laps.Count);
            Assert.IsTrue(result.valid);
            Assert.AreEqual(r.time, result.time, 0.001f, "結果は3周のうちのベストラップ");

            Assert.IsTrue(r.finished, "1周できる");
            Assert.IsTrue(r.lapValid, "コースアウトしていない");
            Assert.That(r.time, Is.InRange(70f, 160f), "ラップタイム");
            Assert.Less(r.maxLateral, def.HalfWidth, "路面の上を走っている");
            Assert.Less(r.maxVertical, 1.5f, "路面を突き抜けたり飛んだりしていない");
        }

        [UnityTest]
        public IEnumerator サーキットを1周してEnterでやり直すと_スタート前にその周の振り返りが出て_走り出すと消える()
        {
            // ユーザーは 1 周ごとにやり直すことが多い（2026-12-07）。3 周走りきらなくても、
            // やり直したときに、それまでに走りきった周の振り返りがスタート前に出ることを確かめる
            yield return Load("Circuit");
            CornerReview.ForgetAll();
            DriveResult r = DriveRun(200f, 0.8f, laps: 1);
            ReportRun("サーキット（1 周でやり直す）", r);
            CourseSession session = Object.FindAnyObjectByType<CourseSession>();
            VehicleController car = Object.FindAnyObjectByType<VehicleController>();
            Assert.IsTrue(r.finished, "1 周走りきった");
            Assert.IsTrue(r.lapValid, "コースアウトしていない");
            Assert.IsNull(session.Result, "3 周のタイムアタックなので、1 周では結果は出ない");
            Assert.IsNull(session.RestartReview, "やり直す前は出さない");

            session.Restart(); // Enter（一時停止メニューの「やり直す」）と同じ
            CornerReview before = session.RestartReview;
            Assert.IsNotNull(before, "1 周走りきってからやり直すと、その周の振り返りが出る");
            Assert.IsTrue(before.HasContent);
            Assert.AreEqual(1, before.Laps.Count, "走りきった周だけ（やり直した途中の 2 周目は入れない）");
            Assert.AreEqual(1, before.Chosen.lapNumber);
            Assert.AreEqual(r.time, before.Chosen.lapTime, 0.001f, "振り返るのは走りきった周");
            Assert.IsNull(session.Review, "次の走りの振り返りは、スタートラインを越えてから作る");
            Assert.AreSame(before.Chosen, CornerReview.PreviousFor(before.carId, before.eventId), "次の走りと比べられるように覚えている");
            Debug.Log("[SCENARIO] やり直す前の走りの振り返り\n" + string.Join("\n", before.FactLines()) + "\n" + string.Join("\n", before.Advice()));
            session.Restart(); // スタート前に、もう一度 Enter を押した
            Assert.AreSame(before, session.RestartReview, "スタート前にもう一度やり直しても、出している振り返りは消えない");

            RectTransform PanelNamed(Canvas c, string name)
            {
                foreach (RectTransform rt in c.GetComponentsInChildren<RectTransform>()) // 隠れている欄は含まない
                    if (rt.name == name) return rt;
                return null;
            }
            var hud = Object.FindAnyObjectByType<TelemetryHUD>();
            if (hud != null && hud.Canvas != null)
            {
                hud.Refresh();
                Canvas canvas = hud.Canvas;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = Camera.main;
                canvas.planeDistance = 0.5f;
                Canvas.ForceUpdateCanvases();
                SkidPadSceneTestsCapture.Save(Camera.main, "Logs/review_after_restart.png", 1280, 720);
                RectTransform panel = PanelNamed(canvas, "Review");
                Assert.IsNotNull(panel, "スタート前に、振り返りの欄が出ている");
                Assert.IsNull(PanelNamed(canvas, "Result"), "結果の欄は出さない（走りきっていないので、記録と賞金は無い）");
                float top = -panel.anchoredPosition.y, bottom = top + panel.sizeDelta.y;
                Debug.Log($"[SCENARIO] やり直す前の走りの振り返りの欄: 上端 {top:0}・下端 {bottom:0}（画面の下端 720）");
                Assert.Greater(top, 324f, "振り返りの欄は、左上の速度の欄（下端 324）より下");
                Assert.Less(bottom, 712f, "振り返りの欄が、画面の下からはみ出さない");
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            }

            // 走り出してスタートラインを越えると消える
            for (float t = 0f; t < 10f && session.Timer.Phase == TimingPhase.WaitingForStart; t += Dt)
            {
                car.command = new DriverCommand { throttle = 1f };
                car.Step(Dt);
                Physics.Simulate(Dt);
                session.Tick(Dt);
            }
            Assert.AreEqual(TimingPhase.Running, session.Timer.Phase, "スタートラインを越えた");
            Assert.IsNull(session.RestartReview, "次の走りが始まると、やり直す前の走りの振り返りは消える");
            if (hud != null && hud.Canvas != null)
            {
                hud.Refresh();
                Assert.IsNull(PanelNamed(hud.Canvas, "Review"), "走っている間は、振り返りの欄を出さない");
            }

            // 1 周も走りきらずにやり直したときは、何も出さない
            session.Restart();
            Assert.IsNull(session.RestartReview, "走りきった周が無ければ、振り返りは出さない");
            yield return Unload();
        }

        /// <summary>
        /// 直すところが 3 つ出る振り返り（画面の大きさを確かめる用）。本当のコーナーの区切りを使い、
        /// 前の走り（問題なし）と比べて、3 つのコーナーで「ギアが高い・深い角度・はみ出し」をすべて出す。
        /// </summary>
        static CornerReview WorstCaseReview(CornerReview real)
        {
            CornerReview Make() => new CornerReview(real.corners, real.runLength, real.halfWidth, real.offTrackMargin, real.loop)
            { carId = "test_worst_case", eventId = "test_worst_case" };
            CornerSample Clean(float x) => new CornerSample
            {
                position = x, lateral = 1f, speedKmh = 100f, gear = 3, autoShift = true, throttle = 1f, slipAngleDeg = 3f,
                rpm = 6000f, powerRatio = 0.92f, lowerRpm = 8100f, lowerPowerRatio = 0.6f, lowerRpmLimit = 6900f,
            };
            CornerReview previous = Make();
            previous.BeginLap(1);
            for (float x = 0f; x < real.runLength; x += 1f) previous.Sample(Clean(x), 0.03f);
            previous.EndLap(real.runLength * 0.03f, true);
            previous.Finish();

            CornerReview worst = Make();
            worst.BeginLap(2);
            var flagged = new System.Collections.Generic.HashSet<int> { 1, 2, 5 };
            for (float x = 0f; x < real.runLength; x += 1f)
            {
                CornerSample s = Clean(x);
                float dt = 0.03f;
                int i = worst.CornerIndexAt(x);
                CornerInfo c = real.corners[i];
                if (flagged.Contains(i))
                {
                    dt = 0.034f;
                    s.speedKmh = 70f + Mathf.Abs(x - c.apex) * 0.2f;
                    if (x < c.apex) { s.gear = 4; s.rpm = 2900f; s.powerRatio = 0.38f; s.lowerRpm = 3900f; s.lowerPowerRatio = 0.56f; }
                    else if (x < c.apex + 60f) { s.slipAngleDeg = 38f; s.lateral = x > c.apex + 40f ? -7.9f : -4f; }
                }
                worst.Sample(s, dt);
            }
            worst.EndLap(real.runLength * 0.031f, true);
            worst.Finish();
            return worst;
        }

        [UnityTest]
        public IEnumerator 峠のシーンは_いまのコースの設計図で作られている()
        {
            // コースの設計図（TrackLibrary）を変えたら、シーンを作り直さないと古いコースのまま。
            // 失敗したら、メニューの MOCER > セットアップ > すべてのシーンを作成（作り直し） でシーンを作り直す
            TrackDefinition expected = TrackLibrary.CreateTouge();
            float expectedLength = new TrackPath(expected.controlPoints, expected.closed, expected.sampleSpacing).Length;
            foreach (string scene in new[] { "Touge", "TougeBattle" })
            {
                yield return Load(scene);
                TrackRuntime runtime = Object.FindAnyObjectByType<TrackRuntime>();
                string id = runtime.definition.id;
                float length = runtime.Path.Length;
                int features = runtime.definition.features != null ? runtime.definition.features.Count : 0;
                yield return Unload();

                string hint = $"{scene} のシーンが古い（MOCER > セットアップ > すべてのシーンを作成（作り直し） で作り直す）";
                Assert.AreEqual(expected.id, id, hint);
                Assert.AreEqual(expectedLength, length, 1f, hint);
                Assert.AreEqual(expected.features.Count, features, hint);
            }
        }

        [UnityTest]
        [Timeout(900000)] // 峠（約3.5km）を走りきるので、ふつうの上限（3分）では足りないことがある
        public IEnumerator 峠を自動運転で下ってゴールでき_タイムが記録される()
        {
            yield return Load("Touge");
            DriveResult r = DriveRun(480f, 0.75f);
            ReportRun("峠", r);
            TrackDefinition def = Object.FindAnyObjectByType<TrackRuntime>().definition;
            yield return Unload();

            Assert.IsTrue(r.finished, "ゴールできる");
            Assert.IsTrue(r.lapValid, "コースアウトしていない");
            Assert.That(r.time, Is.InRange(120f, 360f), "タイム");
            Assert.Greater(r.minWallGap, 0.3f, "ガードレールにぶつかっていない");
            Assert.Less(r.maxVertical, 1.5f, "路面を突き抜けたり飛んだりしていない");
        }

        [UnityTest]
        public IEnumerator キーボード操作でサーキットを2周でき_ドリフトのイベントが最後まで終わる()
        {
            yield return Load("Circuit");
            var session = Object.FindAnyObjectByType<CourseSession>();
            session.Initialize();
            session.SwitchMode(); // ドリフト（2周）
            DriveResult r = DriveRun(400f, 0.75f, keyboard: true, laps: 2);
            ReportRun("サーキット（キーボード）", r);
            TrackDefinition def = Object.FindAnyObjectByType<TrackRuntime>().definition;
            RunResult result = session.Result;
            Debug.Log($"[SCENARIO] サーキット ドリフトの結果: {(result == null ? "なし" : $"得点{result.score:N0} ランク{result.rank} 賞金¥{result.prize:N0} 各周[{string.Join(" / ", result.laps)}]")}");
            yield return Unload();

            Assert.IsNotNull(result, "2周走るとドリフトのイベントの結果が出る");
            Assert.AreEqual(EventMode.Drift, result.courseEvent.mode);
            Assert.AreEqual(2, result.laps.Count);
            Assert.IsTrue(r.finished, "2周できる");
            Assert.AreEqual(2, r.laps.Count, "2周ぶんのタイムが記録される");
            Assert.IsTrue(r.lapValid, "有効な周がある");
            Assert.IsFalse(r.spun, "スピンしない");
            Assert.Less(r.maxLateral, def.HalfWidth + def.offTrackMargin, "大きくコースを外れない");
        }

        [UnityTest]
        public IEnumerator 走行ラインは普段は緑で_ヘアピンに速すぎると黄色から赤になり_そこからブレーキで間に合う()
        {
            yield return Load("Touge");
            var session = Object.FindAnyObjectByType<CourseSession>();
            var car = Object.FindAnyObjectByType<VehicleController>();
            var line = Object.FindAnyObjectByType<Mocer.Hud.DrivingLine>();
            Assert.IsNotNull(line, "コースには走行ラインがある");
            Assert.IsNotNull(line.Line, "ラインが計算されている");
            Assert.IsTrue(line.Visible, "最初は表示している");
            var hud = Object.FindAnyObjectByType<Mocer.Hud.TelemetryHUD>();
            hud.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
            hud.Canvas.worldCamera = Camera.main;
            hud.Canvas.planeDistance = 0.5f;

            // スタート地点で止まっているときは、全部緑
            line.Refresh();
            Assert.Less(line.MaxUrgency, 0.4f, "止まっているときは全部緑");
            yield return null;
            SkidPadSceneTestsCapture.Save(Camera.main, "Logs/driving_line_green.png", 1280, 720);

            Physics.simulationMode = SimulationMode.Script;
            car.GetComponent<PlayerDriverInput>().enabled = false;
            car.externalStepping = true;
            session.externalStepping = true;
            session.Initialize();
            TrackPath path = session.track.Path;
            // ヘアピン1の手前（250m地点）を、100km/hで走っている状態にする
            TrackFrame f = path.Evaluate(250f);
            car.Teleport(f.position + f.up * 0.05f, f.Rotation);
            car.Body.linearVelocity = f.forward * (100f / 3.6f);
            foreach (WheelState w in car.Wheels) w.omega = 100f / 3.6f / w.radius;
            car.Powertrain.SetGearImmediate(3);
            Physics.SyncTransforms();
            float yellowAt = -1f, redAt = -1f, redSpeed = 0f, redTarget = 0f;
            bool yellowCaptured = false;
            for (float t = 0f; t < 6f && redAt < 0f; t += Dt)
            {
                car.command = Autopilot(car, path, path.Project(car.Body.position, 250f, 400f).distance, 0.8f);
                car.command = new DriverCommand { steer = car.command.steer, throttle = car.SpeedKmh < 100f ? 1f : 0.3f }; // 速さを落とさずに近づく
                car.Step(Dt);
                Physics.Simulate(Dt);
                line.Refresh();
                if (yellowAt < 0f && line.MaxUrgency >= 0.5f) yellowAt = path.Project(car.Body.position, 250f, 400f).distance;
                if (!yellowCaptured && line.MaxUrgency >= 0.55f && line.MaxUrgency < 0.75f)
                {
                    yellowCaptured = true;
                    yield return null;
                    SkidPadSceneTestsCapture.Save(Camera.main, "Logs/driving_line_yellow.png", 1280, 720);
                }
                if (line.FirstRedDistance >= 0f)
                {
                    redAt = line.FirstRedDistance;
                    redSpeed = car.SpeedKmh / 3.6f;
                    redTarget = line.FirstRedTargetSpeed;
                }
            }
            yield return null;
            SkidPadSceneTestsCapture.Save(Camera.main, "Logs/driving_line_red.png", 1280, 720);
            // 真上から見たラインの形と色（アウト・イン・アウトになっているか）
            Vector3 camPos = Camera.main.transform.position;
            Quaternion camRot = Camera.main.transform.rotation;
            Vector3 ahead = path.Evaluate(path.Project(car.Body.position, 300f, 400f).distance + 45f).position;
            Camera.main.transform.SetPositionAndRotation(ahead + Vector3.up * 70f, Quaternion.Euler(90f, car.transform.eulerAngles.y, 0f));
            hud.Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            SkidPadSceneTestsCapture.Save(Camera.main, "Logs/driving_line_top.png", 1280, 720);
            Camera.main.transform.SetPositionAndRotation(camPos, camRot);
            // ABSのフルブレーキ（約1G）で、赤い所の速さまで落とすのに要る距離
            float needed = (redSpeed * redSpeed - redTarget * redTarget) / (2f * 1.0f * 9.81f);
            Debug.Log($"[SCENARIO] 走行ライン: 黄色になった地点 {yellowAt:0}m / 赤は {redAt:0}m 先（{redSpeed * 3.6f:0}km/h → {redTarget * 3.6f:0}km/h、フルブレーキで要る距離 {needed:0}m）" +
                      $" / ラインの一番きつい半径 {line.Line.MinRadius():0.0}m（中心線 {path.MinRadius():0.0}m）");

            line.SetVisible(false, save: false);
            Assert.IsFalse(line.GetComponentInChildren<MeshRenderer>().enabled, "非表示にできる");
            yield return Unload();

            Assert.Greater(yellowAt, 0f, "赤になる前に黄色で知らせる");
            Assert.Greater(redAt, 0f, "速すぎると赤くなる");
            Assert.Less(redTarget, redSpeed, "赤い所は、いまより遅く走るべき所");
            Assert.Greater(redAt, needed, "赤くなった時点なら、フルブレーキで間に合う");
        }

        [UnityTest]
        public IEnumerator 走行ラインの色は新品タイヤが基準で_タイヤが減っても熱くても変わらず_雨のときだけ早めになる()
        {
            yield return Load("Touge");
            var car = Object.FindAnyObjectByType<VehicleController>();
            var line = Object.FindAnyObjectByType<Mocer.Hud.DrivingLine>();
            car.trackWetness = 0f;
            line.UpdateGrip();
            float best = line.Line.Grip;
            float bestHairpin = MinTargetSpeed(line.Line);

            // タイヤを使い切って、熱ダレさせる（車の物理が読む値も、タイヤの記録も両方）
            for (int i = 0; i < 4; i++)
            {
                car.tires[i].wear = 1f;
                car.tires[i].temperature = 150f;
                car.Wheels[i].conditions.wear = 1f;
                car.Wheels[i].conditions.temperature = 150f;
            }
            Assert.Less(TireModel.GripMultiplier(car.Wheels[2].tire, car.Wheels[2].tire.referenceLoad, car.Wheels[2].conditions), 0.7f,
                        "このタイヤは本当にグリップが落ちている");
            line.UpdateGrip();
            Assert.AreEqual(best, line.Line.Grip, 1e-5f, "タイヤが悪くなってもラインの基準は変わらない");
            Assert.AreEqual(bestHairpin, MinTargetSpeed(line.Line), 1e-3f, "ヘアピンで赤くなる速さも同じ");

            car.trackWetness = 1f;
            line.UpdateGrip();
            float wet = line.Line.Grip;
            Debug.Log($"[SCENARIO] 走行ラインの基準: 乾燥 μ{best:0.00}（ヘアピン {bestHairpin * 3.6f:0}km/h）/ 雨 μ{wet:0.00}（ヘアピン {MinTargetSpeed(line.Line) * 3.6f:0}km/h）");
            yield return Unload();
            Assert.Less(wet, best * 0.95f, "雨で路面が濡れたときは、ラインの速さが下がる");
        }

        static float MinTargetSpeed(Mocer.Tracks.RacingLine racingLine)
        {
            float min = float.MaxValue;
            foreach (float v in racingLine.TargetSpeed) min = Mathf.Min(min, v);
            return min;
        }

        [UnityTest]
        [Timeout(900000)] // 峠（約3.5km）を走りきるので、ふつうの上限（3分）では足りないことがある
        public IEnumerator キーボードで峠をドリフトしながら下る()
        {
            yield return Load("Touge");
            DriveResult off = DriveRun(600f, 0.7f, keyboard: true, driftAttempt: true, driftAssist: false);
            Debug.Log($"[SCENARIO] 峠のドリフト（ドリフト補助 切）: ドリフトしていた時間 合計{off.driftTime:0.0}秒 最長{off.longestDrift:0.0}秒 振り返し{off.snaps}回 止まってRを押した{off.resets}回 壁に当たった回数{off.wallHits} スピン{off.spins}回 {(off.finished ? $"タイム{LapTimer.Format(off.time)}" : "完走できず")}{off.spinLog}");
            yield return Unload();
            TestProfileIsolation.ClearSave(); // 1回目で減ったタイヤを持ち越さない
            yield return Load("Touge");
            DriveResult r = DriveRun(600f, 0.7f, keyboard: true, driftAttempt: true);
            ReportRun("峠（キーボードでドリフトを狙う）", r);
            Debug.Log($"[SCENARIO] 峠のドリフト（ドリフト補助 入）: ドリフトしていた時間 合計{r.driftTime:0.0}秒 最長{r.longestDrift:0.0}秒 振り返し{r.snaps}回 止まってRを押した{r.resets}回 壁に当たった回数{r.wallHits}（うちきっかけ補助のあと{r.wallsAfterFlick}回） スピン{r.spins}回 {(r.finished ? $"タイム{LapTimer.Format(r.time)}" : "完走できず")}{r.wallLog}");
            yield return Unload();

            // ドリフト補助があると、初心者の操作（コーナーで曲がるキーと↑を押し続ける）でもドリフトできる。
            // （この操作は何度も壁に当たる。壁との当たり方は実行のたびにわずかに変わり、スピンや立ち往生の回数は
            //  0〜4回くらいでばらつくので、回数は記録だけして判定しない）
            // 道幅を9mに広げてからは、補助なしでもドリフトしやすくなり、補助のありなしの差は小さい（記録だけする）
            Assert.IsTrue(r.finished, "ゴールできる");
            Assert.Greater(r.driftTime, 10f, "峠で合計10秒以上ドリフトできる");
            Assert.Greater(r.longestDrift, 3f, "3秒以上続けてドリフトできる");
        }

        [UnityTest]
        [Timeout(900000)] // 峠（約3.5km）を走りきるので、ふつうの上限（3分）では足りないことがある
        public IEnumerator キーボード操作で峠を下り_ゴール後は道が終わる前に止まれる()
        {
            yield return Load("Touge");
            DriveResult r = DriveRun(600f, 0.7f, keyboard: true);
            ReportRun("峠（キーボード）", r);
            TrackPath path = Object.FindAnyObjectByType<TrackRuntime>().Path;
            yield return Unload();

            Assert.IsTrue(r.finished, "ゴールできる");
            Assert.IsFalse(r.spun, "スピンしない");
            Assert.Greater(r.stopDistance, 0f, "ゴール後に止まれる");
            Assert.Less(r.stopDistance, path.Length - 5f, "道の終わり（壁）の手前で止まる");
        }

        [UnityTest]
        public IEnumerator 峠のガードレールにこすっても_引っかからずに走り続けられる()
        {
            yield return GuardrailScrape("ノーマル");
        }

        [UnityTest]
        public IEnumerator 峠のガードレールにこすっても_引っかからずに走り続けられる_チューンした車()
        {
            yield return GuardrailScrape("チューン（パワー・軽量化・切れ角）", "engine3", "turbo3", "weight3", "steer2", "lsd2");
        }

        /// <summary>セーブを、指定のパーツを付けた状態にする（コースのシーンを読み込む前に呼ぶ）。</summary>
        static void SetInstalledParts(params string[] parts)
        {
            Mocer.Save.GameProfile.Current.ownedParts.AddRange(parts);
            Mocer.Save.GameProfile.Current.installedParts.AddRange(parts);
            Mocer.Save.GameProfile.Save();
        }

        IEnumerator GuardrailScrape(string label, params string[] parts)
        {
            SetInstalledParts(parts);
            yield return Load("Touge");
            var session = Object.FindAnyObjectByType<CourseSession>();
            var car = Object.FindAnyObjectByType<VehicleController>();
            Physics.simulationMode = SimulationMode.Script;
            car.GetComponent<PlayerDriverInput>().enabled = false;
            car.externalStepping = true;
            session.externalStepping = true;
            session.Initialize();
            TrackPath path = session.track.Path;
            TrackDefinition def = session.track.definition;

            // 2本目のはじめの直線（550m地点。そのあとはゆるい「く」の字）で、右のガードレールへ浅い角度(8°)で向かって60km/hで走っている状態にする
            // （2026-12-11 に 1本目をドリフトのコーナーに変えたので 150m → 600m、2026-12-16 に 2本目にもコーナーを入れたので 600m → 550m）
            const float at = 550f;
            TrackFrame f = path.Evaluate(at);
            Quaternion heading = Quaternion.AngleAxis(8f, Vector3.up) * f.Rotation;
            car.Teleport(f.position + Vector3.up * 0.05f, heading);
            car.Body.linearVelocity = heading * Vector3.forward * (60f / 3.6f);
            foreach (WheelState w in car.Wheels) w.omega = 60f / 3.6f / w.radius;
            car.Powertrain.SetGearImmediate(3);
            Physics.SyncTransforms();
            session.Progress.Reset(at);

            var assist = new DriveAssist();
            ControlProfile keys = ControlProfile.Keyboard();
            float maxLateral = 0f, minAirborne = 4f, maxAirborneTime = 0f, airborne = 0f;
            float contactAt = -1f, clearedAt = -1f;
            int wallHitsAtClear = 0;
            var trace = new System.Text.StringBuilder();
            int traceStep = 0;
            for (float t = 0f; t < 8f; t += Dt)
            {
                // 壁に触れるまでは補助なしで少し右へ切り続け、触れてから1秒は壁にこすりつける。
                // そのあとキーボードの←で壁から離れ、離れたら普通に（キーボードで）コースに沿って走る
                bool touching = session.Progress.Lateral > def.WallDistance - 1.15f;
                if (contactAt < 0f && touching) contactAt = t;
                if (contactAt < 0f && t > 4f) break; // 壁に届かなかった
                if (contactAt >= 0f && t > contactAt + 1f && clearedAt < 0f && session.Progress.Lateral < def.WallDistance - 2f)
                {
                    clearedAt = t;
                    wallHitsAtClear = car.WallHitCount;
                }
                if (contactAt < 0f) car.command = new DriverCommand { throttle = 0.5f, steer = 0.1f };
                else if (t < contactAt + 1f) car.command = new DriverCommand { throttle = 0.5f, steer = 0.05f };
                else if (clearedAt < 0f) car.command = assist.Process(keys, new RawInput { throttle = 1f, steer = -1f }, car, Dt);
                else car.command = assist.Process(keys, KeyboardDriver(car, path, session.Progress.Distance, 0.9f), car, Dt);
                car.Step(Dt);
                Physics.Simulate(Dt);
                session.Tick(Dt);
                if (contactAt >= 0f && (++traceStep % 25) == 0)
                    trace.Append($"\n  t={t - contactAt:0.00} {car.SpeedKmh:0}km/h 横ずれ{session.Progress.Lateral:+0.0;-0.0} 滑り角{car.BodySlipAngleDeg:0} ヨー{car.Body.angularVelocity.y * Mathf.Rad2Deg:0}°/s 舵{car.command.steer:0.00} アクセル{car.command.throttle:0.00} {car.Powertrain.Gear}速 {car.Powertrain.EngineRpm:0}rpm 向き{Vector3.SignedAngle(path.Evaluate(session.Progress.Distance).Rotation * Vector3.forward, car.transform.forward, Vector3.up):0}° 壁{car.WallHitCount}");
                maxLateral = Mathf.Max(maxLateral, session.Progress.Lateral);
                int grounded = 0;
                foreach (WheelState w in car.Wheels) if (w.grounded) grounded++;
                airborne = grounded < 4 ? airborne + Dt : 0f;
                maxAirborneTime = Mathf.Max(maxAirborneTime, airborne);
                minAirborne = Mathf.Min(minAirborne, grounded);
            }
            float speed = car.SpeedKmh, lateral = session.Progress.Lateral;
            int wallHits = car.WallHitCount;
            Debug.Log($"[SCENARIO] ガードレール {label}: {(contactAt >= 0f ? $"{contactAt:0.0}秒で接触" : "届かず")} 最大の横ずれ{maxLateral:0.00}m（壁は{def.WallDistance:0.0}m）壁に当たった回数{wallHits} 接地しているタイヤの最少{minAirborne}本 浮いていた最長{maxAirborneTime:0.00}s 離れた{(clearedAt >= 0f ? $"{clearedAt - contactAt:0.0}" : "-")}秒後 離れたあとの壁{wallHits - wallHitsAtClear}回 終了時 速度{speed:0}km/h 横ずれ{lateral:+0.0;-0.0}m{trace}");
            Assert.GreaterOrEqual(contactAt, 0f, "壁まで寄った");
            yield return Unload();

            Assert.Greater(maxLateral, def.WallDistance - 1.2f, "壁まで寄った");
            Assert.Greater(wallHits, 0, "壁に当たったことが分かる（ドリフトの失敗判定に使う）");
            Assert.Less(maxAirborneTime, 0.3f, "タイヤが浮いたままにならない（段差に落ちない）");
            Assert.GreaterOrEqual(clearedAt, 0f, "壁から離れられる");
            Assert.Greater(speed, 25f, "壁で止まらず走り続けている");
            Assert.Less(Mathf.Abs(lateral), def.WallDistance - 1.5f, "最後はコースの中ほどを走っている");
        }

        [UnityTest]
        public IEnumerator コースアウトするとその周は無効になり_逆走すると警告が出る()
        {
            yield return Load("Circuit");
            var session = Object.FindAnyObjectByType<CourseSession>();
            var car = Object.FindAnyObjectByType<VehicleController>();
            Physics.simulationMode = SimulationMode.Script;
            car.GetComponent<PlayerDriverInput>().enabled = false;
            car.externalStepping = true;
            session.externalStepping = true;
            session.Initialize();
            session.Restart();
            TrackPath path = session.track.Path;
            TrackDefinition def = session.track.definition;
            void Run(float seconds, DriverCommand cmd)
            {
                for (float t = 0f; t < seconds; t += Dt) { car.command = cmd; car.Step(Dt); Physics.Simulate(Dt); session.Tick(Dt); }
            }

            // スタートラインを越えて計測を始める
            Run(4f, new DriverCommand { throttle = 0.6f });
            Assert.AreEqual(TimingPhase.Running, session.Timer.Phase, "計測が始まる");
            Assert.IsTrue(session.Timer.LapValid);

            // コースの外（芝）へ10m出る
            float d = session.Progress.Distance + 10f;
            TrackFrame f = path.Evaluate(d);
            car.Teleport(f.position + f.right * (def.HalfWidth + 6f) + Vector3.up * 0.1f, f.Rotation);
            car.Body.linearVelocity = f.forward * 15f;
            Physics.SyncTransforms();
            Run(1f, new DriverCommand { throttle = 0.3f });
            bool invalid = !session.Timer.LapValid;
            string reason = session.Timer.InvalidReason;

            // コースに戻して、逆向きに走る
            f = path.Evaluate(session.Progress.Distance);
            car.Teleport(f.position + Vector3.up * 0.1f, Quaternion.LookRotation(-f.forward, Vector3.up));
            Physics.SyncTransforms();
            Run(3f, new DriverCommand { throttle = 0.5f });
            bool wrongWay = session.WrongWay;
            Debug.Log($"[SCENARIO] コースアウトと逆走: 無効={invalid}（{reason}） 逆走の警告={wrongWay}");
            yield return Unload();

            Assert.IsTrue(invalid, "コースアウトでその周は無効");
            Assert.IsTrue(wrongWay, "逆走の警告が出る");
        }

        [UnityTest]
        [Timeout(900000)] // 峠（約3.5km）を走りきるので、ふつうの上限（3分）では足りないことがある
        public IEnumerator 峠のタイムアタックを走り終えると_ランクと賞金が出てセーブされる()
        {
            // セーブを空にしてから始める
            if (System.IO.File.Exists(TestProfileIsolation.TestSavePath)) System.IO.File.Delete(TestProfileIsolation.TestSavePath);
            Mocer.Save.GameProfile.Reload();
            long startMoney = Mocer.Save.GameProfile.Current.money;

            yield return Load("Touge");
            var session = Object.FindAnyObjectByType<CourseSession>();
            RunResult first = null, second = null;
            DriveResult run1 = DriveRun(600f, 0.7f, keyboard: true);
            first = session.Result;
            long afterFirst = Mocer.Save.GameProfile.Current.money;

            // 結果の画面を撮る
            var hud = Object.FindAnyObjectByType<Mocer.Hud.TelemetryHUD>();
            hud.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
            hud.Canvas.worldCamera = Camera.main;
            hud.Canvas.planeDistance = 0.5f;
            hud.Refresh();
            SkidPadSceneTestsCapture.Save(Camera.main, "Logs/result_touge_ta.png", 1280, 720);
            SkidPadSceneTestsCapture.Save(Camera.main, "Logs/result_touge_ta_tall.png", 2000, 1584);
            hud.Canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            // もう一度、わざとゆっくり走る
            DriveResult run2 = DriveRun(600f, 0.45f, keyboard: true);
            second = session.Result;
            long afterSecond = Mocer.Save.GameProfile.Current.money;

            // セーブを読み直して確かめる
            Mocer.Save.GameProfile.Reload();
            Mocer.Save.PlayerProfile saved = Mocer.Save.GameProfile.Current;
            Mocer.Save.EventRecord record = saved.FindRecord(first.courseEvent.id);
            Debug.Log($"[SCENARIO] 峠タイムアタックの賞金: 1回目 {LapTimer.Format(first.time)} ランク{first.rank} 賞金¥{first.prize:N0}+ボーナス¥{first.bonus:N0} / " +
                      $"2回目 {LapTimer.Format(second.time)} ランク{second.rank} 賞金¥{second.prize:N0}+ボーナス¥{second.bonus:N0} 自己ベスト更新{second.newBest} / " +
                      $"所持金 ¥{startMoney:N0}→¥{afterFirst:N0}→¥{afterSecond:N0} セーブの記録 {LapTimer.Format(record.bestTime)} ランク{record.bestRank} {record.runs}回");
            yield return Unload();

            Assert.IsTrue(run1.finished && run2.finished);
            Assert.IsTrue(first.valid, "1回目は有効な記録");
            Assert.AreNotEqual(Rank.None, first.rank);
            Assert.AreEqual(first.courseEvent.Prize(first.rank), first.prize);
            Assert.IsTrue(first.rankUp, "初めてなのでランク初達成ボーナスが付く");
            Assert.AreEqual(startMoney + first.prize + first.bonus, afterFirst, "賞金が所持金に入る");
            Assert.Greater(second.time, first.time, "2回目はゆっくり");
            Assert.IsFalse(second.newBest, "遅いので自己ベストは更新しない");
            Assert.AreEqual(0, second.bonus, "同じかそれ以下のランクではボーナスなし");
            Assert.AreEqual(afterFirst + second.prize, afterSecond);
            Assert.AreEqual(afterSecond, saved.money, "所持金がセーブされている");
            Assert.AreEqual(first.time, record.bestTime, 0.001f, "自己ベストがセーブされている");
            Assert.AreEqual(2, record.runs);
        }

        [UnityTest]
        [Timeout(900000)] // 峠（約3.5km）を走りきるので、ふつうの上限（3分）では足りないことがある
        public IEnumerator モードを切り替えると_ドリフトの採点で走れる()
        {
            yield return Load("Touge");
            var session = Object.FindAnyObjectByType<CourseSession>();
            session.Initialize();
            session.SwitchMode();
            Assert.AreEqual(EventMode.Drift, session.Mode);
            DriveResult r = DriveRun(600f, 0.7f, keyboard: true);
            Mocer.Race.RunResult result = session.Result;
            Debug.Log($"[SCENARIO] 峠ドリフト（グリップ走行の自動運転）: 得点{result.score:N0} ランク{result.rank} 賞金¥{result.prize:N0}");
            yield return Unload();

            Assert.IsTrue(r.finished);
            Assert.AreEqual(EventMode.Drift, result.courseEvent.mode);
            Assert.AreNotEqual(Rank.None, result.rank, "ドリフトは完走すれば必ずランクが付く");
            Assert.AreEqual(result.courseEvent.Prize(result.rank), result.prize);
        }

        [UnityTest]
        public IEnumerator コースのドリフト採点で_スピンは失敗になり_その場で回っても点は入らない()
        {
            yield return Load("Circuit");
            var session = Object.FindAnyObjectByType<CourseSession>();
            var car = Object.FindAnyObjectByType<VehicleController>();
            Physics.simulationMode = SimulationMode.Script;
            car.GetComponent<PlayerDriverInput>().enabled = false;
            car.externalStepping = true;
            session.externalStepping = true;
            session.Initialize();
            if (session.Mode != EventMode.Drift) session.SwitchMode();
            TrackPath path = session.track.Path;
            TrackDefinition def = session.track.definition;

            // 車の向きと速度を直接決めて、採点だけを動かす（物理は進めない）
            void Pose(float distance, float yawOffset, Vector3 velocity, float seconds)
            {
                TrackFrame f = path.Evaluate(distance);
                Quaternion rotation = Quaternion.AngleAxis(yawOffset, Vector3.up) * f.Rotation;
                for (float t = 0f; t < seconds; t += Dt)
                {
                    car.transform.SetPositionAndRotation(f.position, rotation);
                    car.Body.position = f.position;
                    car.Body.rotation = rotation;
                    car.Body.linearVelocity = velocity;
                    session.Tick(Dt);
                }
            }
            TrackFrame line = path.Evaluate(def.startDistance + 20f);
            Pose(def.startDistance + 20f, 0f, line.forward * 20f, 0.1f); // スタートラインを越えて計測開始
            Assert.AreEqual(TimingPhase.Running, session.Timer.Phase);

            Pose(def.startDistance + 20f, 40f, line.forward * 20f, 1f);  // 40度ドリフト
            bool chainBefore = session.Drift.ChainActive;
            Pose(def.startDistance + 20f, 150f, line.forward * 20f, 0.05f); // 後ろ向きに滑る＝スピン
            string reason = session.Drift.LastFailReason;
            bool chainAfter = session.Drift.ChainActive;

            // その場で回る（コースに沿って進んでいない）: 速度は横向き
            Pose(def.startDistance + 20f, 40f, line.right * 15f, 2f);
            Pose(def.startDistance + 20f, 0f, Vector3.zero, 2f);
            long donutPoints = session.Drift.Total + session.Drift.PendingPoints;
            Debug.Log($"[SCENARIO] コースのドリフト採点: スピン前の連続{chainBefore} → 失敗理由「{reason}」 連続{chainAfter} / その場で回ったときの点{donutPoints}");
            yield return Unload();

            Assert.IsTrue(chainBefore, "40度のドリフトで連続が始まる");
            Assert.AreEqual("スピン", reason, "後ろ向きに滑ったらスピンで失敗");
            Assert.IsFalse(chainAfter);
            Assert.AreEqual(0, donutPoints, "コースに沿って進んでいなければ点は入らない");
        }

        [UnityTest]
        public IEnumerator リセットするとコースの中心に_進む向きで戻る()
        {
            yield return Load("Touge");
            var session = Object.FindAnyObjectByType<CourseSession>();
            var car = Object.FindAnyObjectByType<VehicleController>();
            Physics.simulationMode = SimulationMode.Script;
            car.GetComponent<PlayerDriverInput>().enabled = false;
            car.externalStepping = true;
            session.externalStepping = true;
            session.Initialize();
            TrackPath path = session.track.Path;

            // コースの途中（500m地点）で、横を向いて路肩に止まっている状態にする
            TrackFrame f = path.Evaluate(500f);
            car.Teleport(f.position + f.right * 3.8f + Vector3.up * 0.1f, Quaternion.LookRotation(f.right, Vector3.up));
            Physics.SyncTransforms();
            for (int i = 0; i < 50; i++) { car.Step(Dt); Physics.Simulate(Dt); session.Tick(Dt); }

            car.ResetInPlace();
            Physics.SyncTransforms();
            for (int i = 0; i < 100; i++) { car.Step(Dt); Physics.Simulate(Dt); session.Tick(Dt); }

            float lateral = session.Progress.Lateral;
            float angle = Vector3.Angle(Flat(car.transform.forward), Flat(path.Evaluate(session.Progress.Distance).forward));
            Debug.Log($"[SCENARIO] リセット: 中心からのずれ{lateral:0.00}m 向きのずれ{angle:0.0}° 場所{session.Progress.Distance:0}m");
            yield return Unload();

            Assert.Less(Mathf.Abs(lateral), 0.5f, "中心に戻る");
            Assert.Less(angle, 5f, "進む向きを向く");
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.normalized;
        }

        [UnityTest]
        public IEnumerator コースの見た目を撮影する()
        {
            foreach (string scene in new[] { "Touge", "Circuit" })
            {
                yield return Load(scene);
                var track = Object.FindAnyObjectByType<TrackRuntime>();
                var car = Object.FindAnyObjectByType<VehicleController>();
                var hud = Object.FindAnyObjectByType<Mocer.Hud.TelemetryHUD>();
                Camera cam = Camera.main;
                yield return new WaitForSeconds(0.5f);

                // スタート位置の後ろから（HUD込み）
                hud.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
                hud.Canvas.worldCamera = cam;
                hud.Canvas.planeDistance = 0.5f;
                hud.Refresh();
                SkidPadSceneTestsCapture.Save(cam, $"Logs/track_{scene.ToLower()}_start.png", 1280, 720);
                // 横幅の狭い画面で、操作説明（H）も出した状態
                hud.showHelp = true;
                yield return null;
                hud.Refresh();
                SkidPadSceneTestsCapture.Save(cam, $"Logs/track_{scene.ToLower()}_start_tall_help.png", 2000, 1584);
                hud.showHelp = false;
                if (scene == "Touge")
                {
                    // 大雨の峠（濡れた路面・水たまりの区間が見た目に反映されるか）
                    var weather = Object.FindAnyObjectByType<Mocer.Environment.WeatherSystem>();
                    weather.SetWeather(Mocer.Environment.WeatherPresets.HeavyRain, true);
                    yield return new WaitForSeconds(1.5f);
                    hud.Refresh();
                    SkidPadSceneTestsCapture.Save(cam, "Logs/track_touge_rain.png", 1280, 720);
                    Debug.Log($"[SCENARIO] 雨の峠: 車の水深{car.waterDepthMm:0.0}mm 濡れ{car.trackWetness * 100f:0}%");
                    weather.SetWeather(Mocer.Environment.WeatherPresets.Sunny, true);
                    yield return null;
                }
                hud.Canvas.renderMode = RenderMode.ScreenSpaceOverlay;

                // 上空から全体を見下ろす
                TrackPath path = track.Path;
                Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                foreach (TrackFrame f in path.frames) { min = Vector3.Min(min, f.position); max = Vector3.Max(max, f.position); }
                Vector3 center = (min + max) * 0.5f;
                float extent = Mathf.Max(max.x - min.x, max.z - min.z);
                cam.GetComponent<Mocer.Cameras.ChaseCamera>().enabled = false;
                cam.transform.position = center + new Vector3(0f, extent * 0.75f, -extent * 0.65f);
                cam.transform.LookAt(center);
                hud.visible = false;
                hud.Canvas.enabled = false;
                SkidPadSceneTestsCapture.Save(cam, $"Logs/track_{scene.ToLower()}_overview.png", 1280, 720);

                // コースの途中（1/3地点）を、道の脇の少し高い所から
                TrackFrame mid = path.Evaluate(path.Length * 0.33f);
                cam.transform.position = mid.position - mid.forward * 25f + mid.right * 6f + Vector3.up * 7f;
                cam.transform.LookAt(mid.position + mid.forward * 20f);
                SkidPadSceneTestsCapture.Save(cam, $"Logs/track_{scene.ToLower()}_section.png", 1280, 720);
                Debug.Log($"[SCENARIO] 撮影 {scene}: 車の位置{car.transform.position}");
                yield return Unload();
            }
        }
    }

    /// <summary>カメラの映像を PNG に保存する（テスト用）。</summary>
    public static class SkidPadSceneTestsCapture
    {
        public static void Save(Camera cam, string path, int width, int height)
        {
            var target = new RenderTexture(width, height, 24);
            RenderTexture previous = cam.targetTexture;
            cam.targetTexture = target;
            Canvas.ForceUpdateCanvases();
            for (int i = 0; i < 3; i++) cam.Render();
            RenderTexture.active = target;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            cam.targetTexture = previous;
            System.IO.Directory.CreateDirectory("Logs");
            System.IO.File.WriteAllBytes(path, image.EncodeToPNG());
            Object.Destroy(image);
            target.Release();
        }
    }
}
