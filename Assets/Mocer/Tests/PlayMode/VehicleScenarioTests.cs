using System.Text;
using NUnit.Framework;
using Mocer.Controls;
using Mocer.Race;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>
    /// 車を実際に物理エンジン上で走らせて、数値が現実的かを確かめるテスト。
    ///
    /// 画面は出さず、物理を手動で1ステップずつ進める（Physics.Simulate）ので、
    /// 数十秒ぶんの走行が一瞬で終わる。結果の数値は "[SCENARIO]" を付けてログに出す。
    /// Test Runner の PlayMode タブから実行できる。
    /// </summary>
    public class VehicleScenarioTests
    {
        const float Dt = 0.01f;

        SimulationMode previousMode;
        GameObject ground;
        CarSpec spec;
        VehicleController car;
        float time;

        [SetUp]
        public void SetUp()
        {
            previousMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script; // 物理を自動で進めず、テストから手動で進める

            // 他のテストが残した物（車やコーン）があると結果が変わるので、最初に片付ける
            foreach (GameObject root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                Object.DestroyImmediate(root);

            ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "TestGround";
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(4000f, 1f, 4000f);

            spec = CarSpecFactory.CreateFRTurboCoupe();
            car = CarFactory.Create(spec, withVisuals: false);
            car.externalStepping = true;
            // 基本性能のテストは「新品・適温」で固定して比べる。消耗のテストだけ個別にオンにする
            car.simulateTires = false;
            car.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Physics.SyncTransforms();
            time = 0f;
        }

        [TearDown]
        public void TearDown()
        {
            if (car != null) Object.DestroyImmediate(car.gameObject);
            if (ground != null) Object.DestroyImmediate(ground);
            if (spec != null) Object.DestroyImmediate(spec);
            Physics.simulationMode = previousMode;
        }

        // ---- 小道具 ---------------------------------------------------------

        void Step(DriverCommand command)
        {
            car.command = command;
            car.Step(Dt);
            Physics.Simulate(Dt);
            time += Dt;
        }

        void Settle(float seconds = 1f)
        {
            for (int i = 0; i < Mathf.RoundToInt(seconds / Dt); i++) Step(default);
        }

        /// <summary>車をいきなり指定の速度で走っている状態にする（助走を省くため）。</summary>
        void LaunchAt(float speedKmh, int gear, bool autoShift)
        {
            Settle(1f);
            float v = speedKmh / 3.6f;
            car.Body.linearVelocity = car.transform.forward * v;
            foreach (WheelState w in car.Wheels) w.omega = v / w.radius;
            car.Powertrain.AutoShift = autoShift;
            car.Powertrain.SetGearImmediate(gear);
            // エンジンも、その速度・ギアで走っているときの回転数に合わせておく
            float wheelRpm = v / car.Wheels[2].radius * 60f / (2f * Mathf.PI);
            car.Powertrain.SetEngineRpm(Mathf.Abs(wheelRpm * car.Powertrain.TotalRatio(gear)));
        }

        /// <summary>
        /// ドリフト角 [度]。車の向きと進行方向のズレを -180〜180 で返す。
        /// 右コーナーで車の鼻先が内側（右）を向いていると+。90を超えたらスピン。
        /// </summary>
        float DriftAngle()
        {
            Vector3 local = car.transform.InverseTransformDirection(car.Body.linearVelocity);
            if (new Vector2(local.x, local.z).magnitude < 1f) return 0f;
            return Mathf.Atan2(-local.x, local.z) * Mathf.Rad2Deg;
        }

        float YawDeg => car.transform.eulerAngles.y > 180f ? car.transform.eulerAngles.y - 360f : car.transform.eulerAngles.y;

        static void Report(string text) { Debug.Log("[SCENARIO] " + text); }

        // ---- テスト ---------------------------------------------------------

        [Test]
        public void 静止状態で安定し_荷重配分が設定どおりになる()
        {
            Settle(3f);

            float front = car.Wheels[0].load + car.Wheels[1].load;
            float rear = car.Wheels[2].load + car.Wheels[3].load;
            float total = front + rear;
            float weight = spec.body.mass * 9.81f;
            Vector3 p = car.transform.position;
            Report($"静止: 速度={car.Body.linearVelocity.magnitude:0.0000}m/s 位置=({p.x:0.000},{p.y:0.000},{p.z:0.000}) " +
                   $"荷重合計={total:0}N(車重{weight:0}N) 前輪配分={front / total:0.000}");

            Assert.Less(car.Body.linearVelocity.magnitude, 0.02f, "勝手に動かない");
            Assert.Less(new Vector2(p.x, p.z).magnitude, 0.05f, "位置がずれない");
            Assert.AreEqual(0f, p.y, 0.005f, "設計した車高で止まる");
            Assert.AreEqual(weight, total, weight * 0.01f, "4輪の荷重の合計は車重と等しい");
            Assert.AreEqual(spec.body.frontWeightRatio, front / total, 0.01f, "前後の荷重配分");
        }

        [Test]
        public void ゼロ発進の加速が現実的な範囲に収まる()
        {
            Settle(1f);
            car.Powertrain.AutoShift = true;
            float t0 = time, t100 = -1f, t400m = -1f, maxSlip = 0f;
            var log = new StringBuilder();

            while (time - t0 < 25f && (t100 < 0f || t400m < 0f))
            {
                Step(new DriverCommand { throttle = 1f });
                maxSlip = Mathf.Max(maxSlip, car.Wheels[2].slipRatio);
                if (t100 < 0f && car.SpeedKmh >= 100f) t100 = time - t0;
                if (t400m < 0f && car.transform.position.z >= 400f) t400m = time - t0;
                if (Mathf.RoundToInt((time - t0) * 100f) % 100 == 0)
                    log.Append($" {time - t0:0}s:{car.SpeedKmh:0}km/h/{car.Powertrain.Gear}速/{car.Powertrain.EngineRpm:0}rpm");
            }
            Report($"加速: 0-100km/h={t100:0.00}s 0-400m={t400m:0.00}s(到達速度{car.SpeedKmh:0}km/h) 最大スリップ率={maxSlip:0.00} 横ずれ={car.transform.position.x:0.00}m");
            Report("加速の経過:" + log);

            // 250馬力・1310kgのFR車なら、実車で6秒前後・ゼロヨン14秒台が目安
            Assert.That(t100, Is.InRange(5.0f, 7.5f), "0-100km/h");
            Assert.That(t400m, Is.InRange(13.3f, 15.8f), "0-400m");
            Assert.Less(Mathf.Abs(car.transform.position.x), 1.0f, "まっすぐ進む");
        }

        /// <summary>
        /// 低速でハンドルを切りきり、アクセル半分で進むと、3 秒でどれだけ速くなるか（前輪の左右の角度の差 = アッカーマン機構）。
        /// 前は左右の前輪が同じ角度に切れたので、2 本の前輪が横に引っぱり合って、ほとんど進まなかった
        /// （切れ角 40° で 5.9km/h、58° で 1.3km/h。2026-12-07 に直した）。
        /// 形が理想どおりでも、切りきると車体を回す分だけ加速は落ちる。アッカーマン率 1 なら、その目安（まっすぐの何倍か）に近いことを確かめる。
        /// アッカーマン率 0・0.5・1 と初期値の数値も残す（くらべるため。率を上げるとドリフト中の速さが落ちるので、初期値はユーザーと決める）。
        /// まっすぐ、アクセル半分で発進したときの速さも残す（アクセルの効き方の弱点。まだ直していない）。
        /// </summary>
        [Test]
        public void アッカーマン率1なら_低速で切りきっても前輪が引っぱり合わずに進む_アクセル半分()
        {
            var sb = new StringBuilder();
            float originalAckermann = spec.steering.ackermann;
            var values = new System.Collections.Generic.List<float> { 0f, 0.5f, 1f };
            if (!values.Contains(originalAckermann)) values.Add(originalAckermann);
            // アッカーマン率 1 で測った速さ（切れ角 40°・58°）と、その目安
            float full40 = -1f, full58 = -1f, ideal40 = 0f, ideal58 = 0f;
            // 切れ角 40°（ノーマル）と 58°（切れ角キット）で、切りきってアクセル半分
            foreach (float ackermann in values)
            foreach (float lockDeg in new[] { 40f, 58f })
            {
                ResetCar();
                spec.steering.maxAngleDeg = lockDeg;
                spec.steering.ackermann = ackermann;
                Settle(1f);
                car.Powertrain.AutoShift = true;
                float t0 = time;
                while (time - t0 < 3f) Step(new DriverCommand { throttle = 0.5f, steer = 1f });
                // 目安: 形が理想でも、切りきると車体を回す分だけ加速が落ちる（後輪駆動）。
                // まっすぐのときの何倍の加速になるか = m / (m + (Iz + m b²) tan²δ / L²)、b = 後ろの車軸から重心まで
                float m = spec.body.mass, L = spec.body.wheelbase, bRear = spec.body.frontWeightRatio * L;
                float tan = Mathf.Tan(lockDeg * Mathf.Deg2Rad);
                float ideal = m / (m + (spec.body.inertia.y + m * bRear * bRear) * tan * tan / (L * L));
                if (Mathf.Approximately(ackermann, 1f))
                {
                    if (lockDeg < 50f) { full40 = car.SpeedKmh; ideal40 = ideal; }
                    else { full58 = car.SpeedKmh; ideal58 = ideal; }
                }
                sb.Append($"\n  アッカーマン{ackermann:0.0}・切れ角{lockDeg:0}°(外側{car.WheelSteerAngleDeg(0):0.0}°)・切りきってアクセル半分: " +
                          $"3秒で{car.SpeedKmh:0.0}km/h {car.Powertrain.EngineRpm:0}rpm クラッチ{car.Powertrain.ClutchEngagement:0.00} " +
                          $"回る速さ{car.Body.angularVelocity.y * Mathf.Rad2Deg:0}°/s 滑り角 前左{car.Wheels[0].slipAngleRad * Mathf.Rad2Deg:0.0}° 前右{car.Wheels[1].slipAngleRad * Mathf.Rad2Deg:0.0}° " +
                          $"後左{car.Wheels[2].slipAngleRad * Mathf.Rad2Deg:0.0}° 後右{car.Wheels[3].slipAngleRad * Mathf.Rad2Deg:0.0}° " +
                          $"前後力 {car.Wheels[0].fx:0}/{car.Wheels[1].fx:0}/{car.Wheels[2].fx:0}/{car.Wheels[3].fx:0}N " +
                          $"横力 {car.Wheels[0].fy:0}/{car.Wheels[1].fy:0}/{car.Wheels[2].fy:0}/{car.Wheels[3].fy:0}N 目安(まっすぐの{ideal:0.00}倍)");
            }
            spec.steering.ackermann = originalAckermann;
            // まっすぐ、アクセル半分で発進
            spec.steering.maxAngleDeg = 40f;
            ResetCar();
            Settle(1f);
            car.Powertrain.AutoShift = true;
            float s0 = time;
            var trace = new StringBuilder();
            while (time - s0 < 3f)
            {
                Step(new DriverCommand { throttle = 0.5f });
                if (Mathf.RoundToInt((time - s0) * 100f) % 50 == 0)
                    trace.Append($" {time - s0:0.0}s:{car.SpeedKmh:0.0}km/h/{car.Powertrain.EngineRpm:0}rpm/クラッチ{car.Powertrain.ClutchEngagement:0.00}");
            }
            float straight = car.SpeedKmh;
            sb.Append($"\n  まっすぐアクセル半分: 3秒で{straight:0.0}km/h 経過:{trace}");
            Report("低速で切りきったとき（初期値のアッカーマン率 " + originalAckermann.ToString("0.0") + "）:" + sb);

            // アッカーマン率 1 では、目安の 85% 以上の速さで進む（率 0 では 40° で目安の 52%、58° で 20%。2026-12-07 に測った値は 98%・100%）
            Assert.GreaterOrEqual(full40, straight * ideal40 * 0.85f, "アッカーマン率 1 なら、切れ角 40° で切りきっても前輪が引っぱり合わずに進む");
            Assert.GreaterOrEqual(full58, straight * ideal58 * 0.85f, "アッカーマン率 1 なら、切れ角 58°（切れ角キット）で切りきっても前輪が引っぱり合わずに進む");
        }

        /// <summary>車を新しく置き直す（同じテストの中で何回か測るため）。</summary>
        void ResetCar()
        {
            if (car != null) Object.DestroyImmediate(car.gameObject);
            car = CarFactory.Create(spec, withVisuals: false);
            car.externalStepping = true;
            car.simulateTires = false;
            car.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Physics.SyncTransforms();
        }

        [Test]
        public void ABS無しのフルブレーキは現実的な距離で止まる()
        {
            car.aids.abs = false; // ABS無し（タイヤをロックさせたまま止まる）場合の距離を見る
            LaunchAt(100f, 3, autoShift: false);
            Settle(0.3f);
            float z0 = car.transform.position.z, t0 = time, v0 = car.SpeedKmh;
            float peakDecel = 0f;
            while (car.SpeedKmh > 1f && time - t0 < 10f)
            {
                Step(new DriverCommand { brake = 1f });
                peakDecel = Mathf.Max(peakDecel, -car.LocalAccelG.z);
            }
            float distance = car.transform.position.z - z0;
            Report($"制動: {v0:0}km/h→停止 距離={distance:0.0}m 時間={time - t0:0.00}s 最大減速={peakDecel:0.00}G 向きのずれ={YawDeg:0.0}°");

            // 理想は v²/(2μg)≒36m。ABS無しでロックさせると滑り摩擦になり40m台になる
            Assert.That(distance, Is.InRange(34f, 52f));
            Assert.Less(Mathf.Abs(YawDeg), 8f, "まっすぐ止まる");
        }

        /// <summary>100km/hからフルブレーキ。止まるまでの距離と、その間に横へ動いた量を返す。</summary>
        void BrakeFrom100(bool abs, float steer, out float distance, out float sideways, out float lockedTime)
        {
            BrakeFrom100(abs, steer, out distance, out sideways, out lockedTime, out _);
        }

        void BrakeFrom100(bool abs, float steer, out float distance, out float sideways, out float lockedTime, out float maxDrift)
        {
            maxDrift = 0f;
            car.aids.abs = abs;
            LaunchAt(100f, 3, autoShift: false);
            Settle(0.3f);
            Vector3 start = car.transform.position;
            float t0 = time;
            lockedTime = 0f;
            while (car.SpeedKmh > 1f && time - t0 < 10f)
            {
                Step(new DriverCommand { brake = 1f, steer = steer });
                // 走っているのに前輪が止まっている時間を数える
                if (car.SpeedKmh > 15f && Mathf.Abs(car.Wheels[0].omega) < 1f) lockedTime += Dt;
                if (car.SpeedKmh > 15f) maxDrift = Mathf.Max(maxDrift, Mathf.Abs(DriftAngle()));
            }
            distance = Vector3.Distance(start, car.transform.position);
            sideways = car.transform.position.x - start.x;
        }

        [Test]
        public void ABSがあるとロックせず_短い距離で止まれる()
        {
            BrakeFrom100(false, 0f, out float without, out _, out float lockedWithout);
            TearDown(); SetUp();
            BrakeFrom100(true, 0f, out float with, out _, out float lockedWith);
            Report($"ABS: 制動距離 ABS無し={without:0.0}m(前輪ロック{lockedWithout:0.00}s) ABS有り={with:0.0}m(前輪ロック{lockedWith:0.00}s)");

            Assert.Less(with, without, "ABS有りのほうが短い");
            Assert.Less(with, 39f, "理想(約36m)に近い距離で止まる");
            Assert.Less(lockedWith, 0.15f, "ABS有りではほとんどロックしない");
            Assert.Greater(lockedWithout, 1f, "ABS無しではロックする");
        }

        [Test]
        public void ABSがあるとブレーキを踏んだまま曲がれる()
        {
            BrakeFrom100(false, 0.25f, out _, out float sideWithout, out _);
            TearDown(); SetUp();
            BrakeFrom100(true, 0.25f, out _, out float sideWith, out _, out float maxDrift);
            Report($"ABS: フルブレーキ中に右へ切ったときの横移動 ABS無し={sideWithout:0.0}m ABS有り={sideWith:0.0}m（ABS有りの最大ドリフト角{maxDrift:0}°）");
            Assert.Less(maxDrift, 25f, "曲がれるが、スピンはしない");

            Assert.Greater(sideWith, 2f, "ABS有りなら曲がれる");
            Assert.Greater(sideWith, sideWithout * 2f, "ABS無し（ロック）ではほとんど曲がれない");
        }

        [Test]
        public void TCSを入れると発進時の空転が抑えられる()
        {
            // 0-100km/hのタイムと、60km/hまでの平均スリップ率（どれだけ空転していたか）を測る
            float Launch(bool tcs, out float meanSlip, out float maxSlip)
            {
                TearDown(); SetUp();
                car.aids.tcs = tcs;
                Settle(1f);
                float t0 = time, t100 = -1f, slipSum = 0f;
                int count = 0;
                maxSlip = 0f;
                while (time - t0 < 15f && t100 < 0f)
                {
                    Step(new DriverCommand { throttle = 1f });
                    float slip = Mathf.Max(car.Wheels[2].slipRatio, car.Wheels[3].slipRatio);
                    maxSlip = Mathf.Max(maxSlip, slip);
                    if (car.SpeedKmh < 60f) { slipSum += slip; count++; }
                    if (car.SpeedKmh >= 100f) t100 = time - t0;
                }
                meanSlip = slipSum / Mathf.Max(count, 1);
                return t100;
            }
            float off = Launch(false, out float meanOff, out float maxOff);
            float on = Launch(true, out float meanOn, out float maxOn);
            Report($"TCS: 0-100km/h TCS切={off:0.00}s(スリップ率 平均{meanOff:0.00} 最大{maxOff:0.00}) TCS入={on:0.00}s(スリップ率 平均{meanOn:0.00} 最大{maxOn:0.00})");

            Assert.Less(meanOn, meanOff * 0.7f, "TCS有りでは空転が減る");
            Assert.Less(meanOn, 0.25f, "TCS有りでは、ほぼグリップしたまま加速する");
            Assert.Less(on, off + 0.45f, "TCS有りでも加速は大きくは遅くならない");
        }

        /// <summary>70km/hを保ちながらゆっくり切り足していき、出せた最大の横Gを返す。</summary>
        float MeasureMaxLateralG()
        {
            const float targetKmh = 70f;
            LaunchAt(targetKmh, 3, autoShift: false);
            float maxG = 0f, smoothedG = 0f;
            for (int i = 0; i < 2500; i++)
            {
                float steer = Mathf.Min(0.45f, i * Dt * 0.02f);
                float throttle = Mathf.Clamp01(0.3f + (targetKmh - car.SpeedKmh) * 0.15f);
                Step(new DriverCommand { steer = steer, throttle = throttle });
                smoothedG = Mathf.Lerp(smoothedG, car.LocalAccelG.x, 0.05f);
                maxG = Mathf.Max(maxG, smoothedG);
            }
            return maxG;
        }

        [Test]
        public void ネガティブキャンバーのほうがコーナリングで踏ん張れる()
        {
            // 前後とも、タイヤの上側を内側へ3度倒した場合（ネガティブ）と、外側へ3度倒した場合（ポジティブ）を比べる
            spec.front.camberDeg = spec.rear.camberDeg = -3f;
            float negative = MeasureMaxLateralG();
            TearDown(); SetUp();
            spec.front.camberDeg = spec.rear.camberDeg = 3f;
            float positive = MeasureMaxLateralG();
            TearDown(); SetUp();
            spec.front.camberDeg = spec.rear.camberDeg = 0f;
            float zero = MeasureMaxLateralG();
            Report($"キャンバー: 最大横G ネガティブ3°={negative:0.000} ゼロ={zero:0.000} ポジティブ3°={positive:0.000}");

            Assert.Greater(negative, zero, "ネガティブキャンバーは、まっすぐ立てたタイヤより踏ん張る");
            Assert.Greater(zero, positive, "ポジティブキャンバーは踏ん張りが落ちる");
        }

        [Test]
        public void ダウンフォースは速度の2乗に比例してタイヤの荷重を増やす()
        {
            // 分かりやすいよう、大きめのウイングを付けたことにする
            spec.aero.downforceFront = 0.6f;
            spec.aero.downforceRear = 1.0f;
            float weight = spec.body.mass * 9.81f;

            float LoadAt(float kmh)
            {
                LaunchAt(kmh, 4, autoShift: false);
                // 速度を保ったまま2秒走らせて車体の揺れを落ち着かせる
                for (int i = 0; i < 200; i++)
                    Step(new DriverCommand { throttle = Mathf.Clamp01(0.3f + (kmh - car.SpeedKmh) * 0.2f) });
                float total = 0f;
                foreach (WheelState w in car.Wheels) total += w.load;
                return total;
            }
            float at100 = LoadAt(100f) - weight;
            float at200 = LoadAt(200f) - weight;
            float expected200 = 0.5f * 1.2f * (200f / 3.6f) * (200f / 3.6f) * 1.6f;
            Report($"ダウンフォース: 100km/hで+{at100:0}N 200km/hで+{at200:0}N（計算値 +{expected200:0}N）");

            Assert.AreEqual(expected200, at200, expected200 * 0.1f, "計算どおりの力が荷重に加わる");
            Assert.AreEqual(4f, at200 / at100, 0.5f, "速度が2倍なら力は4倍");
        }

        [Test]
        public void 右に切ると右に曲がる()
        {
            LaunchAt(60f, 2, autoShift: false);
            for (int i = 0; i < 150; i++) Step(new DriverCommand { steer = 0.1f, throttle = 0.2f });
            Report($"旋回方向: ヨー角={YawDeg:0.0}° 横G={car.LocalAccelG.x:0.00} x={car.transform.position.x:0.0}m");
            Assert.Greater(YawDeg, 5f, "車の向きが右へ回る");
            Assert.Greater(car.transform.position.x, 1f, "右へ移動する");
            Assert.Greater(car.LocalAccelG.x, 0.1f, "右向きの横Gが出る");
        }

        [Test]
        public void 定常旋回の最大横Gがタイヤの摩擦係数に見合う()
        {
            const float targetKmh = 70f;
            LaunchAt(targetKmh, 3, autoShift: false);

            float maxG = 0f, smoothedG = 0f, steerAtMax = 0f;
            float frontSlipAtMax = 0f, rearSlipAtMax = 0f;
            for (int i = 0; i < 2500; i++)
            {
                float steer = Mathf.Min(0.45f, i * Dt * 0.02f); // 25秒かけてゆっくり切り足す
                float throttle = Mathf.Clamp01(0.3f + (targetKmh - car.SpeedKmh) * 0.15f); // 速度を保つ
                Step(new DriverCommand { steer = steer, throttle = throttle });
                smoothedG = Mathf.Lerp(smoothedG, car.LocalAccelG.x, 0.05f);
                if (smoothedG > maxG)
                {
                    maxG = smoothedG;
                    steerAtMax = car.SteerAngleDeg;
                    frontSlipAtMax = car.Wheels[1].slipAngleRad * Mathf.Rad2Deg;
                    rearSlipAtMax = car.Wheels[3].slipAngleRad * Mathf.Rad2Deg;
                }
            }
            Report($"定常旋回: 最大横G={maxG:0.00} そのときの舵角={steerAtMax:0.0}° 前輪スリップ角={frontSlipAtMax:0.0}° 後輪スリップ角={rearSlipAtMax:0.0}° 終了時速度={car.SpeedKmh:0}km/h");

            // 摩擦係数1.05のタイヤなら、荷重移動のロスを含めて0.9〜1.05G程度になるはず
            Assert.That(maxG, Is.InRange(0.85f, 1.08f));
        }

        [Test]
        public void ATモードでもサイドブレーキやロック中に勝手に変速しない()
        {
            car.aids.abs = false; // フットブレーキでも後輪をロックさせて確かめるため、ABSは切る
            // 80km/h・2速・ATで直進中にサイドブレーキを0.6秒引く
            LaunchAt(80f, 2, autoShift: true);
            float redline = spec.engine.redlineRpm, maxRpm = 0f;
            var gears = new StringBuilder();
            for (int i = 0; i < 60; i++)
            {
                Step(new DriverCommand { handbrake = 1f });
                Assert.AreEqual(2, car.Powertrain.Gear, "サイドブレーキ中はギアを保つ");
                Assert.IsFalse(car.Powertrain.IsShifting, "サイドブレーキ中は変速を始めない");
            }
            // 離してアクセルを踏む: 2速のまま加速でき、エンジンが回りすぎない
            for (int i = 0; i < 100; i++)
            {
                Step(new DriverCommand { throttle = 0.5f });
                maxRpm = Mathf.Max(maxRpm, car.Powertrain.EngineRpm);
            }
            gears.Append($"サイド後={car.Powertrain.Gear}速/{car.SpeedKmh:0}km/h");
            Assert.AreEqual(2, car.Powertrain.Gear, "離した直後も2速のまま");

            // 150km/h・4速からフルブレーキ（後輪がロックする）→ 途中で離す → 止まるまでブレーキ
            LaunchAt(150f, 4, autoShift: true);
            for (int i = 0; i < 150; i++)
            {
                Step(new DriverCommand { brake = 1f });
                maxRpm = Mathf.Max(maxRpm, car.Powertrain.EngineRpm);
            }
            gears.Append($" ロック中={car.Powertrain.Gear}速/{car.SpeedKmh:0}km/h");
            for (int i = 0; i < 100; i++)
            {
                Step(new DriverCommand());
                maxRpm = Mathf.Max(maxRpm, car.Powertrain.EngineRpm);
            }
            gears.Append($" 離した後={car.Powertrain.Gear}速/{car.SpeedKmh:0}km/h/{car.Powertrain.EngineRpm:0}rpm");
            for (int i = 0; i < 600 && car.SpeedKmh > 0.5f; i++)
            {
                Step(new DriverCommand { brake = 0.5f });
                maxRpm = Mathf.Max(maxRpm, car.Powertrain.EngineRpm);
            }
            for (int i = 0; i < 100; i++) Step(new DriverCommand());
            gears.Append($" 停止後={car.Powertrain.Gear}速");
            Report($"AT変速: {gears} 最高回転={maxRpm:0}rpm(レブリミット{redline:0})");

            Assert.Less(maxRpm, redline + 300f, "シフトダウンでエンジンが回りすぎない");
            Assert.AreEqual(1, car.Powertrain.Gear, "止まったら1速に戻る");
        }

        // ---- 本番と同じ入力補正（DriveAssist）を通した確認 ----------------------

        struct DriftResult
        {
            public float longest, maxAngle, minSpeed;
            public float totalYaw; // 車の向きが変わった量の合計 [度]（その場で回り続けていないかの確認用）
            public float meanAngle, meanSpeed, minAngleLate, maxAngleLate; // 後半の平均など
            public bool spun;
            public string log;
            /// <summary>アクセル全開でドリフトしている間（角度 15° 以上）に、補助が削ったアクセルの割合の平均（0 = 削っていない）。</summary>
            public float meanThrottleCut;
        }

        /// <summary>
        /// 入力を与えて走らせる。補正は本番と同じ DriveAssist を通す。ATモード（初期設定と同じ）。
        /// inputs には (経過時間, 0.15秒前に見えたドリフト角) → そのときの入力 を返す関数を渡す。
        /// 0.15秒前の値を渡すのは、人間の反応の遅れを再現するため。
        /// </summary>
        int driveLogEvery = 50; // Drive のログを何ステップごとに出すか

        DriftResult Drive(ControlProfile profile, float entryKmh, int gear, float seconds, System.Func<float, float, RawInput> inputs)
        {
            // 本番と同じく、タイヤの温度と摩耗も計算する（UseRearTires で状態を決めたテストはそのまま使う）
            if (!car.simulateTires) { car.simulateTires = true; car.FitNewTires(); }
            if (entryKmh > 1f) LaunchAt(entryKmh, gear, autoShift: true);
            else { Settle(1f); car.Powertrain.AutoShift = true; } // 止まった状態から始める
            var assist = new DriveAssist();
            float t0 = time, driftTime = 0f, angleSum = 0f, cutSum = 0f;
            int count = 0, cutCount = 0;
            var r = new DriftResult { minSpeed = 999f, minAngleLate = 999f, maxAngleLate = -999f };
            var log = new StringBuilder();
            var seenBuffer = new float[15];
            int index = 0;

            while (time - t0 < seconds)
            {
                float t = time - t0;
                float drift = DriftAngle();
                float seen = seenBuffer[index];
                seenBuffer[index] = drift;
                index = (index + 1) % seenBuffer.Length;

                RawInput raw = inputs(t, seen);
                DriverCommand cmd = assist.Process(profile, raw, car, Dt);
                Step(cmd);

                r.maxAngle = Mathf.Max(r.maxAngle, Mathf.Abs(drift));
                r.minSpeed = Mathf.Min(r.minSpeed, car.SpeedKmh);
                if (raw.throttle > 0.9f && Mathf.Abs(drift) > 15f) { cutSum += 1f - cmd.throttle / raw.throttle; cutCount++; }
                if (drift > 15f && drift < 70f) { driftTime += Dt; r.longest = Mathf.Max(r.longest, driftTime); }
                else driftTime = 0f;
                r.totalYaw += Mathf.Abs(car.Body.angularVelocity.y) * Mathf.Rad2Deg * Dt;
                if (t > seconds * 0.4f) { angleSum += drift; r.meanSpeed += car.SpeedKmh; count++; r.minAngleLate = Mathf.Min(r.minAngleLate, drift); r.maxAngleLate = Mathf.Max(r.maxAngleLate, drift); }
                if (Mathf.RoundToInt(t * 100f) % driveLogEvery == 0)
                    log.Append($"\n  t={t:0.00}s 速度={car.SpeedKmh:0}km/h {car.Powertrain.Gear}速 後輪滑り角={car.RearAxleSlipAngleDeg:0}° 前輪滑り角={car.FrontAxleSlipAngleDeg:0}° ドリフト角={drift:0}° 舵角={car.SteerAngleDeg:0}° 入力(左右={raw.steer:0.0} アクセル={raw.throttle:0.0}) 実アクセル={cmd.throttle:0.00} ブレーキ={cmd.brake:0.0}{(car.AbsActive ? "(ABS)" : "")} 抑制={assist.SpinGuardCut:0.00} 空転抑制={assist.TractionCut:0.00} {car.Powertrain.EngineRpm:0}rpm 後輪スリップ率={car.Wheels[3].slipRatio:0.00} 横G={car.LocalAccelG.x:0.00}");
                if (Mathf.Abs(drift) > 110f) { r.spun = true; break; }
                // 止まったあともブレーキを押し続けると、ATはバックに入る（仕様）。
                // 後ろ向きに走るとスピンと見分けがつかないので、バックに入ったらそこで計測を終える
                if (car.Powertrain.Gear < 0) break;
            }
            if (count > 0) { r.meanAngle = angleSum / count; r.meanSpeed /= count; }
            if (cutCount > 0) r.meanThrottleCut = cutSum / cutCount;
            r.log = log.ToString();
            return r;
        }

        static string Summary(DriftResult r)
        {
            return $"最大角={r.maxAngle:0}° ドリフト最長={r.longest:0.0}s 後半[角 平均{r.meanAngle:0}° 範囲{r.minAngleLate:0}〜{r.maxAngleLate:0}° 速度{r.meanSpeed:0}km/h] 最低速度={r.minSpeed:0}km/h {(r.spun ? "スピン" : "")}";
        }

        [Test]
        public void キーボード_高速でキーを押しっぱなしにしてもスピンしない()
        {
            // 100km/hで右キーを4秒押し続ける（アクセルは離す）
            DriftResult r = Drive(ControlProfile.Keyboard(), 100f, 3, 4f, (t, seen) => new RawInput { steer = 1f });
            Report("キーボード 100km/hで右キー押しっぱなし: " + Summary(r) + r.log);
            Assert.IsFalse(r.spun);
            Assert.Less(r.maxAngle, 20f, "大きく滑らない");
        }

        [Test]
        public void キーボード_曲がりながらアクセル全開にしてもスピンしない()
        {
            // 50km/hで右キーとアクセルを押しっぱなしにする（一番スピンしやすい操作）
            DriftResult r = Drive(ControlProfile.Keyboard(), 50f, 2, 10f, (t, seen) => new RawInput { steer = 1f, throttle = 1f });
            Report("キーボード 50km/hで右キー+アクセル押しっぱなし: " + Summary(r) + r.log);
            Assert.IsFalse(r.spun);
            Assert.Less(r.maxAngle, 75f);
        }

        /// <summary>
        /// ヘアピンが難しい理由を調べる（2026-12-07）。
        /// ユーザーの走りの記録では、ヘアピンの入口・出口で 60〜72km/h のまま、→（曲がるキー）と ↑（アクセル全開）を押し続けていた。
        /// キーボードの補助は、アクセルを踏んでいる間だけ切れる量を 4° 増やす（powerAllowanceDeg）。
        /// これを 0 にすると曲がり方が変わるかを、平らな場所で比べる（数値を残すだけ。合否は付けない）。
        /// 曲がる半径 = 進んだ距離 ÷ 進む向きが変わった角度。半径 30m のヘアピンを 65km/h で回るには、横 1.1G くらい要る
        /// </summary>
        [Test]
        public void ヘアピンの調査_全開で曲がるキーを押し続けたとき_アクセルで増える切れ量のあり_なし()
        {
            var sb = new StringBuilder();
            foreach (int gear in new[] { 2, 3 })
            foreach (float power in new[] { 4f, 0f })
            {
                TearDown(); SetUp();
                ControlProfile profile = ControlProfile.Keyboard();
                profile.steering.powerAllowanceDeg = power;
                Vector3 lastPos = Vector3.zero, lastVel = Vector3.zero;
                float distance = 0f, turned = 0f, maxDrift = 0f, maxLatG = 0f, maxFrontSlip = 0f, radius15 = -1f, radius25 = -1f;
                bool started = false;
                DriftResult r = Drive(profile, 65f, gear, 2.5f, (t, seen) =>
                {
                    Vector3 pos = car.transform.position, vel = car.Body.linearVelocity;
                    vel.y = 0f;
                    if (started)
                    {
                        distance += Vector3.Distance(pos, lastPos);
                        turned += Mathf.Abs(Vector3.SignedAngle(lastVel, vel, Vector3.up));
                    }
                    started = true;
                    lastPos = pos; lastVel = vel;
                    maxDrift = Mathf.Max(maxDrift, Mathf.Abs(DriftAngle()));
                    maxLatG = Mathf.Max(maxLatG, Mathf.Abs(car.LocalAccelG.x));
                    // 外側（左）の前輪の滑り角。限界は約 8°
                    maxFrontSlip = Mathf.Max(maxFrontSlip, Mathf.Abs(car.Wheels[0].slipAngleRad * Mathf.Rad2Deg));
                    float r0 = turned > 0.5f ? distance / (turned * Mathf.Deg2Rad) : -1f;
                    if (radius15 < 0f && t >= 1.5f) radius15 = r0;
                    if (radius25 < 0f && t >= 2.45f) radius25 = r0;
                    return new RawInput { steer = 1f, throttle = 1f };
                });
                sb.Append($"\n  65km/h {gear}速 アクセルで増える切れ量 {power:0}°: 曲がる半径(平均) 1.5秒まで{radius15:0}m 2.5秒まで{radius25:0}m " +
                          $"横G 最大{maxLatG:0.00} 外側の前輪の滑り角 最大{maxFrontSlip:0}° ドリフト角 最大{maxDrift:0}° 終わり{car.SpeedKmh:0}km/h {(r.spun ? "スピン" : "")}");
            }
            Report("ヘアピンの調査（→と↑を押し続ける）:" + sb);
        }

        /// <summary>
        /// ヘアピンで、減速してからドリフトに入るときの AT のギアの選び方を比べる（2026-12-07 の試し。数値を残すだけ）。
        /// ユーザーの記録では、40〜55km/h で全開にすると AT が 1 速まで落とし、後輪が空転して回転の上限に張りついていた
        /// （空転している間は変速しないため）。
        /// ・空転していても、上限に当たり続けたら上げる（GearboxSpec.upshiftAtLimiterWhileSliding）: 切（いま）/ 入
        /// （キックダウンの上限を 4000rpm にする案も試したが、ブレーキ中のシフトダウンで ↑ の前に 1 速に入っているので効かなかった）
        /// 減速（↓）→ ↓と→ を 0.3 秒 → → と ↑。20° になったら、35° を超えたら ←、15° を切ったら → を押す（↑ は押しっぱなし）
        /// </summary>
        [Test]
        public void ヘアピンの調査_減速してからドリフトに入るときの_ATのギアの選び方()
        {
            var sb = new StringBuilder();
            var configs = new (string name, bool upshift)[]
            {
                ("いま（空転中は変速しない）", false),
                ("空転中も上限で上げる", true),
            };
            foreach ((float entry, float turn) in new[] { (70f, 40f), (80f, 45f), (90f, 50f) })
            foreach (var c in configs)
            {
                TearDown(); SetUp();
                car.spec.gearbox.upshiftAtLimiterWhileSliding = c.upshift;
                int phase = 0;
                float accelAt = 0f, firstGearTime = 0f, limiterTime = 0f, maxDrift = 0f, driftSum = 0f, kmhAt3 = -1f;
                int driftCount = 0, gearAtAccel = 0;
                string gears = "";
                DriftResult r = Drive(ControlProfile.Keyboard(), entry, 3, 8f, (t, seen) =>
                {
                    float kmh = car.Body.linearVelocity.magnitude * 3.6f;
                    if (phase == 0 && kmh <= turn) { phase = 1; accelAt = t; }
                    if (phase == 1 && t - accelAt >= 0.3f) { phase = 2; accelAt = t; }
                    if (phase < 2) return new RawInput { steer = phase == 1 ? 1f : 0f, brake = 1f };
                    float since = t - accelAt;
                    if (gearAtAccel == 0) gearAtAccel = car.Powertrain.Gear;
                    if (since < 4f)
                    {
                        if (car.Powertrain.Gear == 1) firstGearTime += Dt;
                        if (car.Powertrain.EngineRpm >= car.spec.engine.redlineRpm - 200f) limiterTime += Dt;
                        float drift = Mathf.Abs(DriftAngle());
                        maxDrift = Mathf.Max(maxDrift, drift);
                        if (since >= 1f) { driftSum += drift; driftCount++; }
                        string g = car.Powertrain.Gear.ToString();
                        if (!gears.EndsWith(g)) gears += (gears.Length > 0 ? "→" : "") + g;
                    }
                    if (kmhAt3 < 0f && since >= 3f) kmhAt3 = kmh;
                    // 「ヘアピンの立ち上がり」のテストと同じ押し方: 20° になるまで → と ↑、そのあとは角度を見て ←→ を押し分ける
                    if (phase == 2 && seen >= 20f) phase = 3;
                    if (phase == 2) return new RawInput { steer = 1f, throttle = 1f };
                    float steer = seen > 35f ? -1f : (seen < 15f ? 1f : 0f);
                    return new RawInput { steer = steer, throttle = 1f };
                });
                sb.Append($"\n  {entry:0}→{turn:0}km/h {c.name}: ↑のときのギア{gearAtAccel}速 ギア{gears} 1速{firstGearTime:0.0}秒 上限{limiterTime:0.0}秒 " +
                          $"ドリフト角 最大{maxDrift:0}° 1〜4秒の平均{(driftCount > 0 ? driftSum / driftCount : 0f):0}° 3秒後{kmhAt3:0}km/h{(r.spun ? " スピン" : "")}");
            }
            Report("ヘアピンの調査（減速→ドリフト、AT のギア）:" + sb);
        }

        /// <summary>
        /// コーナーごとの振り返りの「こつ」（入口で Q を押して 1 段落としておく）が、AT で本当に働くかを確かめる（2026-12-07）。
        /// ユーザーの Kazakiri 16M のドリフトの周（第 2・3 コーナー）と同じ入り方: 4 速・137km/h から ↓（ブレーキ）、
        /// 126km/h で ↑ も押す（両押し）、120km/h でサイドブレーキを 0.15 秒、そのあと ↑ 押しっぱなしで角度を見て ←→ を押し分ける（25〜38°）。
        /// Q を押さない（いまの周）・ブレーキ中 125km/h で押す・早すぎる 135km/h で押す、を比べる。
        /// </summary>
        [Test]
        public void AT_入口でQを押して1段落とすと_ドリフト中もそのギアのまま走れる()
        {
            var sb = new StringBuilder();
            var results = new System.Collections.Generic.Dictionary<string, (float meters, float time3rd, bool spun, string gears)>();
            foreach ((string name, float qAt) in new[] { ("Q を押さない", -1f), ("ブレーキ中 125km/h で Q", 125f), ("早すぎる 135km/h で Q", 135f) })
            {
                TearDown(); SetUp();
                Object.DestroyImmediate(car.gameObject);
                Object.DestroyImmediate(spec);
                spec = CarSpecFactory.CreateMRLightCoupe();
                car = CarFactory.Create(spec, withVisuals: false);
                car.externalStepping = true;
                car.simulateTires = false;
                car.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Physics.SyncTransforms();

                ControlProfile profile = ControlProfile.Keyboard();
                profile.driftStart = false; // ユーザーの記録はドリフト補助 切
                int phase = 0;
                float hbAt = 0f, time3rd = 0f, minRpm = 99999f, maxRpm = 0f;
                bool pressed = false;
                string gears = "";
                Vector3 start = Vector3.zero;
                float meters = 0f;
                DriftResult r = Drive(profile, 137f, 4, 6.5f, (t, seen) =>
                {
                    float kmh = car.Body.linearVelocity.magnitude * 3.6f;
                    string g = car.Powertrain.IsShifting ? "-" : car.Powertrain.Gear.ToString();
                    if (g != "-" && !gears.EndsWith(g)) gears += (gears.Length > 0 ? "→" : "") + g;
                    if (qAt > 0f && !pressed && kmh <= qAt && phase <= 1) { car.ShiftDown(); pressed = true; }
                    if (phase == 0 && kmh <= 126f) phase = 1;                 // ↑ も押す（両押し）
                    if (phase == 1 && kmh <= 120f) { phase = 2; hbAt = t; }   // サイドブレーキ
                    if (phase == 2 && t - hbAt >= 0.15f) { phase = 3; start = car.Body.position; hbAt = t; }
                    if (phase == 0) return new RawInput { brake = 1f };
                    if (phase == 1) return new RawInput { brake = 1f, throttle = 1f };
                    if (phase == 2) return new RawInput { steer = 1f, throttle = 1f, handbrake = 1f };
                    // ドリフト中: 角度を見て ←→ を押し分ける（↑ は押しっぱなし）
                    float since = t - hbAt;
                    if (since < 5f)
                    {
                        if (car.Powertrain.Gear == 3 && !car.Powertrain.IsShifting) time3rd += Dt;
                        if (since > 0.5f) { minRpm = Mathf.Min(minRpm, car.Powertrain.EngineRpm); maxRpm = Mathf.Max(maxRpm, car.Powertrain.EngineRpm); }
                        meters = Vector3.Distance(start, car.Body.position);
                    }
                    float steer = seen > 38f ? -1f : (seen < 25f ? 1f : 0f);
                    return new RawInput { steer = steer, throttle = 1f };
                });
                results[name] = (meters, time3rd, r.spun, gears);
                sb.Append($"\n  {name}: ギア {gears}  ドリフトの 5 秒で 3 速だった時間 {time3rd:0.0}秒  回転 {minRpm:0}〜{maxRpm:0}rpm  " +
                          $"5 秒で進んだ直線距離 {meters:0}m  最大角 {r.maxAngle:0}° 最低 {r.minSpeed:0}km/h{(r.spun ? " スピン" : "")}");
            }
            Report("AT で入口の Q（Kazakiri 16M・ユーザーの入り方）:" + sb);
            var noQ = results["Q を押さない"];
            var q = results["ブレーキ中 125km/h で Q"];
            Assert.Less(noQ.time3rd, 0.5f, "Q を押さないと、ドリフト中は 4 速のまま（いまの周と同じ）");
            Assert.Greater(q.time3rd, 4f, "ブレーキ中に Q で落とすと、ドリフトの間ずっと 3 速のまま（AT が上げ直さない）");
            Assert.IsFalse(q.spun, "落としてもスピンしない");
        }

        /// <summary>
        /// AT で回りすぎるシフトダウンを受け付けなくしたあとも（ユーザーの決定、2026-12-07）、ユーザーの Oboro GT の入り方でドリフトに入れるか。
        /// ユーザーの記録の入り方: 4 速・約 140km/h から ↓（ブレーキ）→ ↓ を離して ↑ と Q を続けて 2 回（4→3→2）→ 曲がる向きのキー。
        /// サイドブレーキは使わない。いまは 2 回目（3→2）が 125km/h では回りすぎる（2 速の上限 約 111km/h）ので、受け付けず 3 速のまま入る。
        /// 比べる: Q を 2 回（2 回目は受け付けない）・Q を 1 回・110km/h まで落としてから Q を 2 回。
        /// 車はユーザーのセーブと同じ（フルエアロ・ブレーキ・2way LSD・フル軽量化・車高調（サーキット）・ドリフト用タイヤ）。
        /// </summary>
        [Test]
        public void AT_回りすぎるQを受け付けなくても_OboroGTのブレーキングドリフトに入れる()
        {
            var sb = new StringBuilder();
            var results = new System.Collections.Generic.Dictionary<string, (DriftResult r, float maxAngle, float over15, string q, string gears)>();
            foreach ((string name, float qAt, int presses) in new[] { ("Q を 2 回（125km/h）", 125f, 2), ("Q を 1 回（125km/h）", 125f, 1), ("Q を 2 回（110km/h まで落としてから）", 108f, 2) })
            {
                TearDown(); SetUp();
                Object.DestroyImmediate(car.gameObject);
                Object.DestroyImmediate(spec);
                spec = CarSpecFactory.CreateFRGT();
                car = CarFactory.Create(spec, withVisuals: false);
                RebuildCar("drift", "aero2", "brake2", "lsd2", "weight3", "susp2");
                ControlProfile profile = ControlProfile.Keyboard();
                profile.driftStart = false; // ユーザーはドリフト補助 切
                int phase = 0, pressed = 0;
                float qTime = 0f, turnAt = 0f, maxAngle = 0f, over15 = 0f;
                string qs = "", gears = "";
                DriftResult r = Drive(profile, 140f, 4, 7f, (t, seen) =>
                {
                    float kmh = car.Body.linearVelocity.magnitude * 3.6f;
                    string g = car.Powertrain.IsShifting ? "-" : car.Powertrain.Gear.ToString();
                    if (g != "-" && !gears.EndsWith(g)) gears += (gears.Length > 0 ? "→" : "") + g;
                    if (phase == 0 && kmh <= qAt) { phase = 1; qTime = t; }
                    if (phase == 1 && pressed < presses && t - qTime >= 0.12f * pressed)
                    {
                        int from = car.Powertrain.TargetGear;
                        float rpm = car.Powertrain.RoadRpm(from - 1);
                        qs += (qs.Length > 0 ? "・" : "") + car.ShiftDown() + $"({from}→{from - 1} {kmh:0}km/h {rpm:0}rpm)";
                        pressed++;
                        if (pressed == presses) { phase = 2; turnAt = t; }
                    }
                    if (phase == 0) return new RawInput { brake = 1f };
                    if (phase == 1) return new RawInput { throttle = 1f };
                    float angle = Mathf.Abs(DriftAngle());
                    if (t - turnAt < 5f)
                    {
                        maxAngle = Mathf.Max(maxAngle, angle);
                        if (angle >= 15f) over15 += Dt;
                    }
                    if (phase == 2 && seen >= 20f) phase = 3;
                    if (phase == 2) return new RawInput { steer = 1f, throttle = 1f };
                    float steer = seen > 38f ? -1f : (seen < 25f ? 1f : 0f);
                    return new RawInput { steer = steer, throttle = 1f };
                });
                results[name] = (r, maxAngle, over15, qs, gears);
                sb.Append($"\n  {name}: Q の結果 {qs}  ギア {gears}  最大角 {maxAngle:0}°  15°以上 {over15:0.0}秒  最低 {r.minSpeed:0}km/h{(r.spun ? " スピン" : "")}");
            }
            Report("AT で回りすぎる Q を受け付けないときの、Oboro GT のブレーキングドリフト（ユーザーの入り方）:" + sb);
            var two = results["Q を 2 回（125km/h）"];
            StringAssert.Contains("・" + DownshiftResult.OverRev, two.q, "125km/h では 3→2 は回りすぎるので受け付けない");
            Assert.IsFalse(two.r.spun, "スピンしない");
            Assert.Greater(two.maxAngle, 20f, "2 回目を受け付けなくても、ドリフトに入れる");
            Assert.Greater(two.over15, 1.5f, "ドリフトが続く");
        }

        /// <summary>
        /// ユーザーの試走（2026-12-07）を、上達と切り分けて確かめる（数値を残すだけ。合否は付けない）。
        /// 試走はアッカーマン率 0 → 0.25 → 0.5 → 0.75 → 1 の順に走ったので、上達の分と区別できない。
        /// さらに 0 の走りだけ、後輪が 65〜75% 減っていた。そこで、同じ押し方にそろえて比べる。
        /// 車はユーザーのセーブと同じ: Kaze 200T に 6 つのパーツ（切れ角 50° のキット・LSD・軽量化・車高調・ブレーキ・エアロ）とドリフト用タイヤ。
        /// 押し方は「ヘアピンの調査_減速してから…」と同じ（減速 → ↓と→ を 0.3 秒 → →と↑ → 20° からは角度を見て ←→ を押し分ける。↑ は押しっぱなし）。
        /// 角度を見てから押すまでの遅れは 0.15 秒と 0.4 秒の 2 通り（遅いほど人に近い）。
        /// </summary>
        [Test]
        public void ヘアピンの調査_ユーザーの車で_アッカーマン率と後輪の減りを比べる()
        {
            var sb = new StringBuilder();
            string[] userParts = { "aero2", "weight3", "susp1", "steer1", "lsd2", "brake2" };
            foreach (float rearWear in new[] { 0.05f, 0.7f })
            foreach (float delay in new[] { 0.15f, 0.4f })
            foreach (float ack in new[] { 0f, 0.75f, 1f })
            {
                int spins = 0, runs = 0;
                float angleSum = 0f, speedSum = 0f;
                var parts = new StringBuilder();
                foreach ((float entry, float turn) in new[] { (70f, 40f), (80f, 45f), (90f, 50f) })
                {
                    TearDown(); SetUp();
                    RebuildCar("drift", userParts);
                    spec.steering.ackermann = ack;
                    UseRearTires(rearWear, 60f); // ユーザーの記録では、ドリフト中の後輪は 55〜60℃くらい
                    int phase = 0;
                    float accelAt = 0f, maxDrift = 0f, driftSum = 0f, kmhAt3 = -1f;
                    int driftCount = 0;
                    // 遅れて見えるドリフト角（delay 秒前の角度）
                    var history = new float[Mathf.Max(1, Mathf.RoundToInt(delay / Dt))];
                    int head = 0;
                    DriftResult r = Drive(ControlProfile.Keyboard(), entry, 3, 8f, (t, seen) =>
                    {
                        float now = DriftAngle();
                        float late = history[head];
                        history[head] = now;
                        head = (head + 1) % history.Length;
                        float kmh = car.Body.linearVelocity.magnitude * 3.6f;
                        if (phase == 0 && kmh <= turn) { phase = 1; accelAt = t; }
                        if (phase == 1 && t - accelAt >= 0.3f) { phase = 2; accelAt = t; }
                        if (phase < 2) return new RawInput { steer = phase == 1 ? 1f : 0f, brake = 1f };
                        float since = t - accelAt;
                        if (since < 4f)
                        {
                            maxDrift = Mathf.Max(maxDrift, Mathf.Abs(now));
                            if (since >= 1f) { driftSum += Mathf.Abs(now); driftCount++; }
                        }
                        if (kmhAt3 < 0f && since >= 3f) kmhAt3 = kmh;
                        if (phase == 2 && late >= 20f) phase = 3;
                        if (phase == 2) return new RawInput { steer = 1f, throttle = 1f };
                        float steer = late > 35f ? -1f : (late < 15f ? 1f : 0f);
                        return new RawInput { steer = steer, throttle = 1f };
                    });
                    runs++;
                    if (r.spun) spins++;
                    else { angleSum += driftCount > 0 ? driftSum / driftCount : 0f; speedSum += kmhAt3; }
                    parts.Append($" {entry:0}→{turn:0}[{(r.spun ? "スピン" : $"最大{maxDrift:0}° 平均{(driftCount > 0 ? driftSum / driftCount : 0f):0}° 3秒後{kmhAt3:0}km/h")}]");
                }
                int ok = runs - spins;
                sb.Append($"\n  後輪{rearWear * 100f:0}% 遅れ{delay:0.00}秒 アッカーマン{ack:0.00}: スピン{spins}/{runs} " +
                          $"平均角{(ok > 0 ? angleSum / ok : 0f):0}° 3秒後{(ok > 0 ? speedSum / ok : 0f):0}km/h |{parts}");
            }
            Report("ヘアピンの調査（ユーザーの車・アッカーマン率と後輪の減り）:" + sb);
        }

        /// <summary>
        /// アッカーマン率を 0.5 以上にすると、熱いタイヤで切り返したあとの速さが急に落ちる（0.25 で 46km/h → 0.5 で 11km/h）。
        /// その理由を見るため、同じ操作（70km/h → と↑で 25° から 1 秒 → ← と↑を押し続ける）を 0.25 と 0.5 で、0.25 秒ごとに記録する。
        /// </summary>
        [Test]
        public void アッカーマンの調査_熱いタイヤで切り返したあとの速さ()
        {
            var sb = new StringBuilder();
            int savedEvery = driveLogEvery;
            driveLogEvery = 25;
            foreach (float ack in new[] { 0.25f, 0.5f })
            {
                TearDown(); SetUp();
                spec.steering.ackermann = ack;
                car.simulateTires = true;
                car.tires[0] = car.tires[1] = new TireState { wear = 0.02f, temperature = 45f };
                car.tires[2] = car.tires[3] = new TireState { wear = 0.27f, temperature = 115f };
                FeelResult f = TryDrift(70f, 3, 8f, t => RightAndThrottle, 25f, 1f, t => new RawInput { steer = -1f, throttle = 1f });
                sb.Append($"\n アッカーマン{ack:0.00}: {f.angleAtChange:0}°で切り替え→ {(f.switchTime >= 0f ? $"{f.switchTime:0.0}秒で反対向き" : "反対向きにならない")} " +
                          $"最大{f.maxAngle:0}° 終了時{f.endSpeed:0}km/h{(f.spun ? " スピン" : "")}{f.log}");
            }
            driveLogEvery = savedEvery;
            Report("アッカーマンの調査（熱いタイヤで切り返し）:" + sb);
        }

        /// <summary>
        /// アクセルの効き方（EngineSpec.throttleProgression）を比べる（2026-12-07 の試し。数値を残すだけ）。
        /// ・アクセル半分で、全開の何割の空気を吸えるか（回転ごと）
        /// ・まっすぐ、アクセル半分で発進したときの 3 秒後の速さ
        /// </summary>
        [Test]
        public void アクセルの効き方の調査_アクセル半分の発進()
        {
            var sb = new StringBuilder();
            float original = spec.engine.throttleProgression;
            foreach (float p in new[] { 0f, 0.5f, 1f })
            {
                TearDown(); SetUp();
                spec.engine.throttleProgression = p;
                sb.Append($"\n  効き方{p:0.0}: 全開の何割の空気 [アクセル 1/4・1/2・3/4]");
                foreach (float rpm in new[] { 1500f, 3000f, 5000f, 7000f })
                    sb.Append($" {rpm:0}rpm[{car.Powertrain.EffectiveThrottle(0.25f, rpm):0.00}・{car.Powertrain.EffectiveThrottle(0.5f, rpm):0.00}・{car.Powertrain.EffectiveThrottle(0.75f, rpm):0.00}]");
                Settle(1f);
                car.Powertrain.AutoShift = true;
                float s0 = time;
                while (time - s0 < 3f) Step(new DriverCommand { throttle = 0.5f });
                sb.Append($" / アクセル半分の発進: 3秒で{car.SpeedKmh:0.0}km/h");
            }
            spec.engine.throttleProgression = original;
            Report("アクセルの効き方:" + sb);
        }

        [Test]
        public void キーボード_サイドブレーキで振り出して押しっぱなしでもスピンしない()
        {
            // 80km/hで右キー → サイドブレーキ0.4秒 → 右キーとアクセルを押しっぱなし
            DriftResult r = Drive(ControlProfile.Keyboard(), 80f, 2, 10f, (t, seen) => new RawInput
            {
                steer = 1f,
                handbrake = t > 0.25f && t < 0.65f ? 1f : 0f,
                throttle = t >= 0.65f ? 1f : 0f
            });
            Report("キーボード サイドブレーキ0.4秒→押しっぱなし: " + Summary(r) + r.log);
            Assert.IsFalse(r.spun);
            Assert.Less(r.maxAngle, 75f);
            Assert.Greater(r.longest, 6f, "ドリフトが6秒以上続く");
            Assert.That(r.meanAngle, Is.InRange(20f, 45f), "ドリフト角");
        }

        [Test]
        public void キーボード_キーを左右に押し分けてもスピンしない()
        {
            // サイドブレーキで振り出したあと、アクセルは押しっぱなし。
            // 角度が浅ければ曲がる側のキー、深ければ逆のキー、ちょうどよければ離す。
            DriftResult r = Drive(ControlProfile.Keyboard(), 80f, 2, 12f, (t, seen) =>
            {
                if (t < 0.5f) return new RawInput { steer = 1f, handbrake = t > 0.25f ? 1f : 0f };
                float steer = seen < 20f ? 1f : seen > 40f ? -1f : 0f;
                return new RawInput { steer = steer, throttle = 1f };
            });
            Report("キーボード 左右の押し分け: " + Summary(r) + r.log);
            Assert.IsFalse(r.spun);
            Assert.Less(r.maxAngle, 60f);
        }

        [Test]
        public void キーボード_停止からアクセルとハンドルを同時に押してもその場で回らない()
        {
            // 一番最初にやりそうな操作: 止まった状態で ↑ と → を押しっぱなし
            DriftResult r = Drive(ControlProfile.Keyboard(), 0f, 1, 8f, (t, seen) => new RawInput { steer = 1f, throttle = 1f });
            Report($"キーボード 停止から右キー+アクセル: 向きの変化の合計={r.totalYaw:0}° " + Summary(r) + r.log);
            Assert.IsFalse(r.spun);
            Assert.Less(r.maxAngle, 75f);
        }

        [Test]
        public void キーボード_発進してすぐハンドルを切ってもスピンしない()
        {
            // ↑ を1秒押してから → も押す（1速で加速中に曲がる）
            DriftResult r = Drive(ControlProfile.Keyboard(), 0f, 1, 8f, (t, seen) => new RawInput { steer = t > 1f ? 1f : 0f, throttle = 1f });
            Report("キーボード 発進1秒後に右キー: " + Summary(r) + r.log);
            Assert.IsFalse(r.spun);
            Assert.Less(r.maxAngle, 75f);
        }

        [Test]
        public void キーボード_低速で曲がりながらアクセル全開にしてもスピンしない()
        {
            DriftResult r = Drive(ControlProfile.Keyboard(), 25f, 1, 8f, (t, seen) => new RawInput { steer = 1f, throttle = 1f });
            Report("キーボード 25km/hで右キー+アクセル: " + Summary(r) + r.log);
            Assert.IsFalse(r.spun);
            Assert.Less(r.maxAngle, 75f);
        }

        [Test]
        public void キーボード_まっすぐ発進は空転を抑えて加速できる()
        {
            DriftResult r = Drive(ControlProfile.Keyboard(), 0f, 1, 7f, (t, seen) => new RawInput { throttle = 1f });
            Report($"キーボード 直線発進: 7秒後の速度={car.SpeedKmh:0}km/h 横ずれ={car.transform.position.x:0.00}m " + Summary(r) + r.log);
            Assert.Greater(car.SpeedKmh, 90f, "補助が効いていても十分に加速する");
            Assert.Less(Mathf.Abs(car.transform.position.x), 1f, "まっすぐ進む");
        }

        [Test]
        public void キーボード_ブレーキと曲がるキーを同時に押し続けてもスピンしない()
        {
            // 120km/hで ↓ と → を止まるまで押しっぱなし（ABSが効くので曲がりながら減速する）
            DriftResult r = Drive(ControlProfile.Keyboard(), 120f, 4, 7f, (t, seen) => new RawInput { steer = 1f, brake = 1f });
            Report("キーボード 120km/hでブレーキ+右キー押しっぱなし: " + Summary(r) + r.log);
            Assert.IsFalse(r.spun);
            Assert.Less(r.maxAngle, 30f, "大きく滑らない");
        }

        [Test]
        public void キーボード_曲がっている途中でブレーキを踏んでもスピンしない()
        {
            // 100km/hで → を押し、1.5秒後から ↓ も押す（コーナーの途中でのブレーキ）
            DriftResult r = Drive(ControlProfile.Keyboard(), 100f, 3, 7f, (t, seen) => new RawInput { steer = 1f, brake = t > 1.5f ? 1f : 0f });
            Report("キーボード 旋回中にブレーキ: " + Summary(r) + r.log);
            Assert.IsFalse(r.spun);
            Assert.Less(r.maxAngle, 30f, "大きく滑らない");
        }

        [Test]
        public void キーボード_ブレーキを踏んでから曲がってもスピンしない()
        {
            // 120km/hで ↓ を1秒、そのあと ↓ と → を押しっぱなし
            DriftResult r = Drive(ControlProfile.Keyboard(), 120f, 4, 7f, (t, seen) => new RawInput { steer = t > 1f ? 1f : 0f, brake = 1f });
            Report("キーボード ブレーキしてから右キー: " + Summary(r) + r.log);
            Assert.IsFalse(r.spun);
            Assert.Less(r.maxAngle, 30f, "大きく滑らない");
        }

        // ---- タイヤの消耗 -------------------------------------------------------

        string TireSummary()
        {
            TireState[] t = car.tires;
            return $"摩耗[前 {t[0].wear * 100f:0}% {t[1].wear * 100f:0}% / 後 {t[2].wear * 100f:0}% {t[3].wear * 100f:0}%] " +
                   $"温度[前 {t[0].temperature:0}℃ {t[1].temperature:0}℃ / 後 {t[2].temperature:0}℃ {t[3].temperature:0}℃]";
        }

        [Test]
        public void 消耗_ドリフトを続けると後輪が先に熱くなり早く減る()
        {
            car.simulateTires = true;
            var log = new StringBuilder();
            // キーボードで右キー+アクセルを押しっぱなしにして90秒ドリフトする
            DriftResult r = default;
            float nextLog = 0f;
            r = Drive(ControlProfile.Keyboard(), 80f, 2, 90f, (t, seen) =>
            {
                if (t >= nextLog) { log.Append($"\n  {t:0}s: {TireSummary()} 速度{car.SpeedKmh:0}km/h ドリフト角{seen:0}°"); nextLog += 15f; }
                return new RawInput { steer = 1f, handbrake = t > 0.25f && t < 0.65f ? 1f : 0f, throttle = t >= 0.65f ? 1f : 0f };
            });
            TireState[] tires = car.tires;
            float front = 0.5f * (tires[0].wear + tires[1].wear), rear = 0.5f * (tires[2].wear + tires[3].wear);
            float frontTemp = 0.5f * (tires[0].temperature + tires[1].temperature), rearTemp = 0.5f * (tires[2].temperature + tires[3].temperature);
            Report($"消耗 90秒ドリフト: {TireSummary()} 最大角={r.maxAngle:0}° {(r.spun ? "スピン" : "")}" + log);

            Assert.IsFalse(r.spun, "タイヤが熱くなり減ってきてもスピンしない");
            Assert.Greater(rear, front * 2f, "後輪のほうがずっと早く減る");
            Assert.Greater(rearTemp, frontTemp + 15f, "後輪のほうが熱くなる");
            Assert.That(rear, Is.InRange(0.15f, 0.7f), "90秒のドリフトで後輪が15〜70%減る");
            Assert.Greater(rearTemp, 90f, "後輪は適温を超えて熱くなる");
            Assert.Less(Mathf.Max(tires[2].temperature, tires[3].temperature), 132f, "ドリフトを続けても、熱ダレでスピンするほど（約140℃）は熱くならない");

            // そのあと、滑らせずに普通に走ると冷えていく（摩耗は戻らない）
            float hottest = Mathf.Max(tires[2].temperature, tires[3].temperature);
            float wornBefore = tires[2].wear;
            var assist = new DriveAssist();
            for (int i = 0; i < 3000; i++)
            {
                float throttle = Mathf.Clamp01(0.3f + (80f - car.SpeedKmh) * 0.1f);
                Step(assist.Process(ControlProfile.Keyboard(), new RawInput { throttle = throttle > 0.5f ? 1f : 0f }, car, Dt));
            }
            float cooled = Mathf.Max(car.tires[2].temperature, car.tires[3].temperature);
            Report($"消耗 ドリフト後に30秒ふつうに走行: 後輪の最高温度 {hottest:0}℃ → {cooled:0}℃ 摩耗 {wornBefore * 100f:0}% → {car.tires[2].wear * 100f:0}%");
            Assert.Less(cooled, hottest - 25f, "30秒ふつうに走れば25℃以上冷える");
            Assert.Less(car.tires[2].wear - wornBefore, 0.02f, "ふつうに走る間はほとんど減らない");
        }

        [Test]
        public void 消耗_普通に走るだけならほとんど減らない()
        {
            car.simulateTires = true;
            // 90km/hを保って、半径約180mの大きな円を2分走る（滑らせない走り方。横Gは約0.35G）
            // ※まっすぐ2分走るとテスト用の地面（4km四方）からはみ出してしまうため、円を描く
            LaunchAt(90f, 3, autoShift: true);
            float maxDistance = 0f, maxDrift = 0f;
            for (int i = 0; i < 12000; i++)
            {
                float throttle = Mathf.Clamp01(0.3f + (90f - car.SpeedKmh) * 0.1f);
                Step(new DriverCommand { steer = 0.02f, throttle = throttle });
                maxDistance = Mathf.Max(maxDistance, new Vector2(car.transform.position.x, car.transform.position.z).magnitude);
                maxDrift = Mathf.Max(maxDrift, Mathf.Abs(DriftAngle()));
            }
            Report($"消耗 2分の普通の走行: {TireSummary()} 速度{car.SpeedKmh:0}km/h 横G{car.LocalAccelG.x:0.00} 最大ドリフト角{maxDrift:0.0}° 原点からの最大距離{maxDistance:0}m");
            Assert.Less(maxDistance, 1500f, "テスト用の地面の上を走っている");
            Assert.That(car.SpeedKmh, Is.InRange(80f, 100f), "90km/h前後を保っている");
            foreach (TireState t in car.tires)
            {
                Assert.Less(t.wear, 0.03f, "2分で3%も減らない");
                Assert.That(t.temperature, Is.InRange(30f, 75f), "ほどほどの温度で落ち着く");
            }
        }

        [Test]
        public void 消耗_すり減ったタイヤはコーナリングとブレーキの性能が落ちる()
        {
            car.simulateTires = true;
            car.tireWearScale = 0f; // 計測中に摩耗が進まないよう固定する

            float MaxG(float wear)
            {
                TearDown(); SetUp();
                car.simulateTires = true;
                car.tireWearScale = 0f;
                for (int i = 0; i < 4; i++) car.tires[i] = new TireState { wear = wear, temperature = spec.front.tire.optimalTemperature };
                return MeasureMaxLateralG();
            }
            float Braking(float wear)
            {
                TearDown(); SetUp();
                car.simulateTires = true;
                car.tireWearScale = 0f;
                LaunchAt(100f, 3, autoShift: false);
                for (int i = 0; i < 4; i++) car.tires[i] = new TireState { wear = wear, temperature = spec.front.tire.optimalTemperature };
                Settle(0.3f); // 速度の表示値などを最新にしてから測り始める
                Vector3 start = car.transform.position;
                float t0 = time;
                while (car.SpeedKmh > 1f && time - t0 < 12f) Step(new DriverCommand { brake = 1f });
                return Vector3.Distance(start, car.transform.position);
            }

            float gNew = MaxG(0f), gHalf = MaxG(0.5f), gWorn = MaxG(0.95f);
            float bNew = Braking(0f), bWorn = Braking(0.95f);
            Report($"消耗 すり減りの影響: 最大横G 新品={gNew:0.00} 半分={gHalf:0.00} 95%摩耗={gWorn:0.00} / 100km/hからの制動距離 新品={bNew:0.0}m 95%摩耗={bWorn:0.0}m");

            Assert.Less(gHalf, gNew, "半分減ると少し落ちる");
            Assert.Less(gWorn, gNew * 0.8f, "ほぼ使い切ると2割以上落ちる");
            Assert.Greater(bWorn, bNew * 1.2f, "制動距離が2割以上伸びる");
        }

        [Test]
        public void 消耗_後輪だけすり減るとお尻が流れやすくなる()
        {
            // 同じ速度・同じ舵角で曲がったとき、後輪が減っていると車体が大きく横を向く（オーバーステア）
            float SlideAngle(float rearWear)
            {
                TearDown(); SetUp();
                car.simulateTires = true;
                car.tireWearScale = 0f;
                LaunchAt(80f, 3, autoShift: false);
                float opt = spec.front.tire.optimalTemperature;
                car.tires[0] = car.tires[1] = new TireState { wear = 0f, temperature = opt };
                car.tires[2] = car.tires[3] = new TireState { wear = rearWear, temperature = opt };
                float maxAngle = 0f;
                for (int i = 0; i < 400; i++)
                {
                    float throttle = Mathf.Clamp01(0.3f + (80f - car.SpeedKmh) * 0.15f);
                    Step(new DriverCommand { steer = Mathf.Min(0.12f, i * Dt * 0.1f), throttle = throttle });
                    maxAngle = Mathf.Max(maxAngle, Mathf.Abs(DriftAngle()));
                }
                return maxAngle;
            }
            float fresh = SlideAngle(0f), worn = SlideAngle(0.95f);
            Report($"消耗 後輪だけ摩耗: 同じ舵角での最大ドリフト角 新品={fresh:0.0}° 後輪95%摩耗={worn:0.0}°");
            Assert.Greater(worn, fresh + 3f, "後輪が減っていると、同じ操作でも大きく滑る");
        }

        /// <summary>前輪はほぼ新品、後輪は指定の摩耗で熱くなった状態（ドリフトを続けたあとを想定）にする。</summary>
        void UseRearTires(float wear, float temperature = 115f)
        {
            car.simulateTires = true;
            car.tireWearScale = 0f; // 計測中に摩耗が進まないよう固定する
            car.tires[0] = car.tires[1] = new TireState { wear = 0.03f, temperature = 45f };
            car.tires[2] = car.tires[3] = new TireState { wear = wear, temperature = temperature };
        }

        /// <summary>キーボードで 50km/hから → と ↑ を押しっぱなし（一番雑な操作）にした結果。</summary>
        DriftResult LazyKeyboardDrift(float rearWear, float rearTemperature)
        {
            TearDown(); SetUp(); UseRearTires(rearWear, rearTemperature);
            return Drive(ControlProfile.Keyboard(), 50f, 2, 10f, (t, seen) => new RawInput { steer = 1f, throttle = 1f });
        }

        /// <summary>キーボードで 50km/hから → を押しっぱなし、↑ はドリフト角が深くなったら離す（加減する操作）。</summary>
        DriftResult CarefulKeyboardDrift(float rearWear, float rearTemperature)
        {
            TearDown(); SetUp(); UseRearTires(rearWear, rearTemperature);
            return Drive(ControlProfile.Keyboard(), 50f, 2, 10f, (t, seen) => new RawInput { steer = 1f, throttle = seen < 25f ? 1f : 0f });
        }

        static string Outcome(DriftResult r) => r.spun ? "スピン" : $"最大{r.maxAngle:0}° 後半平均{r.meanAngle:0}°";

        [Test]
        public void 消耗_摩耗と熱で後輪が滑りやすくなる度合い()
        {
            float opt = spec.rear.tire.optimalTemperature;
            var log = new StringBuilder();
            var lazyWear = new System.Collections.Generic.Dictionary<float, DriftResult>();
            foreach (float wear in new[] { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 0.9f })
            {
                lazyWear[wear] = LazyKeyboardDrift(wear, opt);
                DriftResult careful = CarefulKeyboardDrift(wear, opt);
                log.Append($"\n  摩耗{wear * 100f:0}%・適温{opt:0}℃: 押しっぱなし→{Outcome(lazyWear[wear])} / 加減→{Outcome(careful)}");
            }
            var lazyHeat = new System.Collections.Generic.Dictionary<float, DriftResult>();
            foreach (float temp in new[] { 100f, 120f, 140f })
            {
                lazyHeat[temp] = LazyKeyboardDrift(0f, temp);
                DriftResult careful = CarefulKeyboardDrift(0f, temp);
                log.Append($"\n  新品・{temp:0}℃: 押しっぱなし→{Outcome(lazyHeat[temp])} / 加減→{Outcome(careful)}");
            }
            foreach (float wear in new[] { 0.4f, 0.6f })
            {
                DriftResult lazy = LazyKeyboardDrift(wear, 120f);
                DriftResult careful = CarefulKeyboardDrift(wear, 120f);
                log.Append($"\n  摩耗{wear * 100f:0}%・120℃: 押しっぱなし→{Outcome(lazy)} / 加減→{Outcome(careful)}");
            }
            Report("消耗 後輪の状態とキーボード操作(50km/hから→+↑):" + log);

            Assert.IsFalse(lazyWear[0f].spun, "新品・適温ならスピンしない");
            Assert.IsFalse(lazyWear[0.2f].spun, "2割減ったくらいではまだ押しっぱなしで走れる（いきなり難しくならない）");
            Assert.IsFalse(lazyWear[0.4f].spun, "4割減っても適温なら押しっぱなしで走れる");
            Assert.IsFalse(lazyWear[0.6f].spun, "6割減っても適温なら押しっぱなしで走れる");
            // 8割を超えると急に難しくなる（交換どき。画面は 8 割で交換をすすめる）。
            // 駆動ロスを入れて後輪を回す力が 13% 弱くなってから（2026-12-05）、ちょうど 8 割ではまだ押しっぱなしで走れるので、9 割で確かめる
            Assert.IsTrue(lazyWear[0.9f].spun || lazyWear[0.9f].maxAngle > lazyWear[0f].maxAngle + 15f,
                          "8割を超えると急に難しくなる（9割では押しっぱなしで走れない）");
            Assert.IsFalse(lazyHeat[120f].spun, "120℃（ドリフトを続けたときの温度）なら押しっぱなしで走れる");
        }

        /// <summary>キーボードで右ドリフトを続ける操作（サイドブレーキで振り出して → と ↑ を押しっぱなし）。</summary>
        static RawInput HeldDriftRight(float t) => new RawInput
        {
            steer = 1f,
            handbrake = t > 0.25f && t < 0.65f ? 1f : 0f,
            throttle = t >= 0.65f ? 1f : 0f
        };

        /// <summary>キーボードで速度を保ちながら、まっすぐ走る操作。</summary>
        RawInput Cruise(float targetKmh) => new RawInput { throttle = car.SpeedKmh < targetKmh ? 1f : 0f };

        /// <summary>
        /// 実際の遊び方を再現する: 右ドリフトを driftSeconds 秒続け（後輪は左右で摩耗と温度が違う状態になる）、
        /// 4秒まっすぐ走ってから、reentrySteer の方向へ → (or ←) と ↑ を押しっぱなしで曲がり直す。
        /// </summary>
        void SessionReentry(float driftSeconds, float reentrySteer, out bool spunInDrift, out bool spunOnReentry, out float reentryMaxAngle, out string tireState)
        {
            float straightEnd = driftSeconds + 4f, end = straightEnd + 6f;
            float maxAngle = 0f;
            string state = "";
            DriftResult r = Drive(ControlProfile.Keyboard(), 80f, 2, end, (t, seen) =>
            {
                if (t < driftSeconds) return HeldDriftRight(t);
                if (t < straightEnd) return Cruise(60f);
                if (state == "") state = TireSummary();
                maxAngle = Mathf.Max(maxAngle, Mathf.Abs(DriftAngle()));
                return new RawInput { steer = reentrySteer, throttle = 1f };
            });
            spunInDrift = r.spun && state == "";
            spunOnReentry = r.spun && state != "";
            reentryMaxAngle = maxAngle;
            tireState = state;
        }

        [Test]
        public void 消耗_ドリフトを続けたあと_まっすぐ走ってから曲がり直してもスピンしない()
        {
            var log = new StringBuilder();
            var spun = new System.Collections.Generic.List<string>();
            foreach (float seconds in new[] { 60f, 90f })
            foreach (float dir in new[] { 1f, -1f })
            {
                TearDown(); SetUp();
                SessionReentry(seconds, dir, out bool inDrift, out bool onReentry, out float maxAngle, out string tires);
                string name = $"{seconds:0}秒ドリフト後に{(dir > 0 ? "右" : "左")}へ";
                log.Append($"\n  {name}: {(inDrift ? "ドリフト中にスピン" : onReentry ? "曲がり直しでスピン" : $"スピンせず 最大{maxAngle:0}°")}  曲がり直す直前の{tires}");
                if (inDrift || onReentry) spun.Add(name);
            }
            Report("消耗 ドリフトを続けたあと、まっすぐ4秒→押しっぱなしで曲がり直す:" + log);
            Assert.IsEmpty(spun, "スピンした条件: " + string.Join(", ", spun));
        }

        [Test]
        public void 消耗_ドリフトを続けたあとでも_まっすぐ加速と急ブレーキで車が振られない()
        {
            const float drift = 90f;
            float straightEnd = drift + 4f, accelEnd = straightEnd + 3f;
            float accelMax = 0f, brakeMax = 0f, headingAtAccel = 0f, headingTurnAccel = 0f, headingTurnBrake = 0f;
            float brakeStart = 0f, brakeDistance = 0f;
            Vector3 brakeFrom = Vector3.zero;
            string tires = "";
            bool braking = false;
            // ドリフトの終わりから加速の終わりまで、0.5 秒ごとの様子（スピンしたときに理由を見るため）
            var trace = new StringBuilder();
            float nextTrace = drift - 1f;
            DriftResult r = Drive(ControlProfile.Keyboard(), 80f, 2, accelEnd + 8f, (t, seen) =>
            {
                if (t >= nextTrace && t < accelEnd)
                {
                    trace.Append($"\n    {t:0.0}s {car.SpeedKmh:0}km/h {car.Powertrain.Gear}速 ドリフト角{DriftAngle():0}° " +
                                 $"回る速さ{car.Body.angularVelocity.y * Mathf.Rad2Deg:0}°/s 舵{car.SteerAngleDeg:0.0}° アクセル{car.command.throttle:0.00}");
                    nextTrace += 0.5f;
                }
                if (t < drift) return HeldDriftRight(t);
                if (t < straightEnd) return Cruise(50f);
                if (t < accelEnd)
                {
                    if (tires == "") { tires = TireSummary(); headingAtAccel = YawDeg; }
                    accelMax = Mathf.Max(accelMax, Mathf.Abs(DriftAngle()));
                    headingTurnAccel = Mathf.Max(headingTurnAccel, Mathf.Abs(Mathf.DeltaAngle(headingAtAccel, YawDeg)));
                    return new RawInput { throttle = 1f };
                }
                if (!braking) { braking = true; brakeStart = YawDeg; brakeFrom = car.transform.position; }
                if (car.SpeedKmh > 10f) brakeMax = Mathf.Max(brakeMax, Mathf.Abs(DriftAngle()));
                headingTurnBrake = Mathf.Max(headingTurnBrake, Mathf.Abs(Mathf.DeltaAngle(brakeStart, YawDeg)));
                brakeDistance = Vector3.Distance(brakeFrom, car.transform.position);
                return new RawInput { brake = 1f };
            });
            Report($"消耗 90秒ドリフト後の直線: 全開加速中 最大ドリフト角{accelMax:0.0}° 向きの変化{headingTurnAccel:0.0}° / 急ブレーキ中 最大ドリフト角{brakeMax:0.0}° 向きの変化{headingTurnBrake:0.0}° 制動距離{brakeDistance:0.0}m  {tires}" + trace);

            Assert.IsFalse(r.spun);
            Assert.Less(accelMax, 12f, "左右の後輪の減り方が違っても、まっすぐ加速できる");
            Assert.Less(brakeMax, 8f, "左右の後輪の減り方が違っても、まっすぐ止まれる");
        }

        [Test]
        public void 消耗_ドリフトを4分続けたときのタイヤの寿命()
        {
            var log = new StringBuilder();
            float nextLog = 0f, reach50 = -1f, reach80 = -1f;
            DriftResult r = Drive(ControlProfile.Keyboard(), 80f, 2, 240f, (t, seen) =>
            {
                float outer = Mathf.Max(car.tires[2].wear, car.tires[3].wear);
                if (reach50 < 0f && outer >= 0.5f) reach50 = t;
                if (reach80 < 0f && outer >= 0.8f) reach80 = t;
                if (t >= nextLog) { log.Append($"\n  {t:0}s: {TireSummary()} 速度{car.SpeedKmh:0}km/h ドリフト角{seen:0}°"); nextLog += 30f; }
                return HeldDriftRight(t);
            });
            string end = r.spun ? $"{time:0}秒付近でスピン" : "最後までスピンせず";
            Report($"消耗 ドリフト4分: 外側の後輪が50%減るまで{(reach50 < 0f ? "-" : reach50.ToString("0") + "秒")} 80%減るまで{(reach80 < 0f ? "-" : reach80.ToString("0") + "秒")} {end}" + log);

            Assert.That(reach50, Is.GreaterThan(60f).Or.EqualTo(-1f), "1分のドリフトでは半分も減らない");
        }

        // ---- 雨 ---------------------------------------------------------------

        /// <summary>路面を濡らす（waterDepth は水の深さ [mm]）。</summary>
        void WetRoad(float waterDepthMm)
        {
            car.trackWetness = 1f;
            car.waterDepthMm = waterDepthMm;
        }

        [Test]
        public void 雨_濡れた路面では止まるまでの距離が伸び_曲がれる限界も下がる()
        {
            BrakeFrom100(true, 0f, out float dryBrake, out _, out _);
            float dryG = MeasureMaxLateralGAfterReset();
            TearDown(); SetUp(); WetRoad(0f);
            BrakeFrom100(true, 0f, out float wetBrake, out _, out _);
            TearDown(); SetUp(); WetRoad(0f);
            float wetG = MeasureMaxLateralG();
            Report($"雨: 100km/hからの制動距離(ABS) 乾燥={dryBrake:0.0}m 濡れ={wetBrake:0.0}m / 最大横G 乾燥={dryG:0.00} 濡れ={wetG:0.00}");

            Assert.That(wetBrake, Is.InRange(dryBrake * 1.25f, dryBrake * 1.6f), "濡れると制動距離が3〜6割伸びる");
            Assert.That(wetG, Is.InRange(dryG * 0.65f, dryG * 0.8f), "曲がれる限界は2〜3割下がる");
        }

        float MeasureMaxLateralGAfterReset()
        {
            TearDown(); SetUp();
            return MeasureMaxLateralG();
        }

        [Test]
        public void 雨_水たまりを高速で走るとハイドロプレーニングでハンドルが効かなくなる()
        {
            // 130km/hで少しハンドルを切ったとき、1.5秒で車の向きがどれだけ変わるか
            float Turn(float waterDepth, out float hydro)
            {
                TearDown(); SetUp(); WetRoad(waterDepth);
                LaunchAt(130f, 4, autoShift: false);
                float start = YawDeg;
                hydro = 0f;
                for (int i = 0; i < 150; i++)
                {
                    Step(new DriverCommand { steer = 0.06f, throttle = 0.4f });
                    hydro = Mathf.Max(hydro, car.MaxHydroplaning);
                }
                return Mathf.Abs(Mathf.DeltaAngle(start, YawDeg));
            }
            float wetOnly = Turn(0f, out float h0);
            float puddles = Turn(4f, out float h4);
            float slowTurn;
            {
                TearDown(); SetUp(); WetRoad(4f);
                LaunchAt(60f, 2, autoShift: false);
                float start = YawDeg;
                for (int i = 0; i < 150; i++) Step(new DriverCommand { steer = 0.06f, throttle = 0.2f });
                slowTurn = Mathf.Abs(Mathf.DeltaAngle(start, YawDeg));
            }
            Report($"雨: 130km/hで少し切ったときの向きの変化 濡れただけ={wetOnly:0.0}°(浮き{h0 * 100f:0}%) 水深4mm={puddles:0.0}°(浮き{h4 * 100f:0}%) / 水深4mmを60km/h={slowTurn:0.0}°");

            Assert.Greater(h4, 0.8f, "水深4mmを130km/hで走るとタイヤが浮く");
            Assert.Less(puddles, wetOnly * 0.5f, "ハイドロプレーニング中は曲がらない");
            Assert.Greater(slowTurn, 5f, "同じ水たまりでも、速度を落とせば曲がれる");
        }

        [Test]
        public void 雨_水の中を走ると水の抵抗で減速する()
        {
            float Coast(float depth)
            {
                TearDown(); SetUp(); WetRoad(depth);
                LaunchAt(100f, 4, autoShift: false);
                for (int i = 0; i < 300; i++) Step(new DriverCommand());
                return car.SpeedKmh;
            }
            float noWater = Coast(0f), water = Coast(3f);
            Report($"雨: 100km/hからアクセルを離して3秒後の速度 水なし={noWater:0.0}km/h 水深3mm={water:0.0}km/h");
            Assert.Less(water, noWater - 2f);
        }

        [Test]
        public void 雨_キーボード操作でもスピンしない()
        {
            var log = new StringBuilder();
            var spun = new System.Collections.Generic.List<string>();
            void Check(string name, float depth, float kmh, int gear, float seconds, System.Func<float, float, RawInput> inputs)
            {
                TearDown(); SetUp(); WetRoad(depth);
                DriftResult r = Drive(ControlProfile.Keyboard(), kmh, gear, seconds, inputs);
                log.Append($"\n  {name}: {(r.spun ? "スピン" : $"最大{r.maxAngle:0}° 後半平均{r.meanAngle:0}° 速度{r.meanSpeed:0}km/h")}");
                if (r.spun) { spun.Add(name); log.Append(r.log.Replace("\n", "\n    ")); }
            }
            foreach (float depth in new[] { 0f, 3f })
            {
                string road = depth > 0f ? "大雨(水深3mm)" : "濡れた路面";
                Check($"{road} 停止から→+↑", depth, 0f, 1, 8f, (t, seen) => new RawInput { steer = 1f, throttle = 1f });
                Check($"{road} 50km/hで→+↑", depth, 50f, 2, 10f, (t, seen) => new RawInput { steer = 1f, throttle = 1f });
                Check($"{road} 100km/hで→のみ", depth, 100f, 3, 5f, (t, seen) => new RawInput { steer = 1f });
                Check($"{road} 120km/hでブレーキ後に→", depth, 120f, 4, 7f, (t, seen) => new RawInput { steer = t > 1f ? 1f : 0f, brake = 1f });
                Check($"{road} サイドブレーキ→押しっぱなし", depth, 80f, 2, 10f, (t, seen) => HeldDriftRight(t));
                Check($"{road} 50km/hで→、↑は角度25°超で離す", depth, 50f, 2, 10f, (t, seen) => new RawInput { steer = 1f, throttle = seen < 25f ? 1f : 0f });
                Check($"{road} サイドブレーキ→、↑は角度25°超で離す", depth, 80f, 2, 10f, (t, seen) =>
                {
                    RawInput input = HeldDriftRight(t);
                    if (t >= 0.65f) input.throttle = seen < 25f ? 1f : 0f;
                    return input;
                });
            }
            Report("雨 キーボード操作:" + log);
            Assert.IsEmpty(spun, "スピンした条件: " + string.Join(", ", spun));
        }

        [Test]
        public void 雨_同じ時間ドリフトしても_雨の中ではタイヤが温まりにくい()
        {
            // 乾燥と雨で、同じ10秒のドリフト（どちらもドリフトし続けていることを確認）を比べる
            car.simulateTires = true;
            DriftResult dry = Drive(ControlProfile.Keyboard(), 80f, 2, 10f, (t, seen) => HeldDriftRight(t));
            float dryTemp = Mathf.Max(car.tires[2].temperature, car.tires[3].temperature);
            string dryTires = TireSummary();
            TearDown(); SetUp(); WetRoad(0f);
            car.simulateTires = true;
            DriftResult wet = Drive(ControlProfile.Keyboard(), 80f, 2, 10f, (t, seen) => HeldDriftRight(t));
            float wetTemp = Mathf.Max(car.tires[2].temperature, car.tires[3].temperature);
            Report($"雨: 10秒ドリフト 乾燥 {dryTires}（ドリフト{dry.longest:0.0}s）/ 濡れ {TireSummary()}（ドリフト{wet.longest:0.0}s）");

            Assert.Greater(dry.longest, 8f, "乾燥: 10秒のほとんどでドリフトしている");
            Assert.Greater(wet.longest, 8f, "雨: 10秒のほとんどでドリフトしている");
            Assert.Less(wetTemp, dryTemp - 5f, "同じ時間ドリフトしても、雨だとタイヤが温まりにくい");
        }

        [Test]
        public void 雨_水たまりでハイドロプレーニングしているときのキーボード操作()
        {
            // 水深3mmの路面を130km/hで走り、タイヤが浮いている状態でいろいろな操作をする
            var log = new StringBuilder();
            var spun = new System.Collections.Generic.List<string>();
            void Check(string name, System.Func<float, float, RawInput> inputs)
            {
                TearDown(); SetUp(); WetRoad(3f);
                float maxRpm = 0f, maxHydro = 0f;
                DriftResult r = Drive(ControlProfile.Keyboard(), 130f, 4, 7f, (t, seen) =>
                {
                    maxRpm = Mathf.Max(maxRpm, car.Powertrain.EngineRpm);
                    maxHydro = Mathf.Max(maxHydro, car.MaxHydroplaning);
                    return inputs(t, seen);
                });
                log.Append($"\n  {name}: {(r.spun ? "スピン" : $"最大{r.maxAngle:0}°")} 浮き最大{maxHydro * 100f:0}% 最高{maxRpm:0}rpm 終了時{car.Powertrain.Gear}速 {car.SpeedKmh:0}km/h");
                if (r.spun) { spun.Add(name); log.Append(r.log.Replace("\n", "\n    ")); }
            }
            Check("↑押しっぱなし→3秒で離す", (t, seen) => new RawInput { throttle = t < 3f ? 1f : 0f });
            Check("→を3秒押して離す", (t, seen) => new RawInput { steer = t < 3f ? 1f : 0f });
            Check("→と↑を押しっぱなし", (t, seen) => new RawInput { steer = 1f, throttle = 1f });
            Check("→を押しながら↓", (t, seen) => new RawInput { steer = 1f, brake = t > 1f ? 1f : 0f });
            Check("↓だけ", (t, seen) => new RawInput { brake = 1f });
            Report("雨 ハイドロプレーニング中のキーボード操作(水深3mm・130km/hから):" + log);
            Assert.IsEmpty(spun, "スピンした操作: " + string.Join(", ", spun));
        }

        /// <summary>
        /// カウンターを当てながらアクセル全開で続けるドリフト（人がやる操作に近い）。
        /// 角度が 35° を超えたら逆の向きのキーで戻し、20° より浅ければ曲がる向きのキーで深める。
        /// </summary>
        static RawInput CounterDrift(float t, float seen)
        {
            if (t < 0.25f) return new RawInput { steer = 1f };
            if (t < 0.65f) return new RawInput { steer = 1f, handbrake = 1f };
            float steer = seen > 35f ? -1f : seen < 20f ? 1f : 0f;
            return new RawInput { steer = steer, throttle = 1f };
        }

        [Test]
        public void 雨_アクセル全開でドリフトを続けると_補助がアクセルを削りすぎない()
        {
            // 2026-12-08: 1 章の雨の峠バトルで「雨の時にドリフトすると、アクセルを踏んでいても全く加速しない」。
            // 走りの記録では、スピン抑制が車に渡すアクセルを 54〜99% 削っていた（乾いた道では 10% ほど）
            // ユーザーと同じく、ドリフト補助を切って遊ぶ（補助が入のときは、雨では前の強さで効かせる）
            ControlProfile NoAssist() { ControlProfile k = ControlProfile.Keyboard(); k.driftStart = false; return k; }
            DriftResult dry = Drive(NoAssist(), 60f, 2, 12f, CounterDrift);
            TearDown(); SetUp(); WetRoad(0f);
            // 2026-12-11: ユーザーが「雨の補助を弱める」を選んだ（「前へは進むが、スピンしやすくなる（自分で立て直す）」を承知のうえ）。
            // 補助が切なら、雨でもアクセルを削りすぎない。3 回目の試走では、ドリフトの途中で ←→ を離している時間が長く、そのとき
            // 補助がアクセルを平均 56% 削っていた。ここでは、曲がる向きのキーでドリフトを始め、1.5 秒後に ←→ を離す（アクセルは全開のまま）
            DriftResult wet = Drive(NoAssist(), 60f, 2, 12f, (t, seen) => { RawInput r = HeldDriftRight(t); if (t > 1.5f) r.steer = 0f; return r; });
            Report($"雨 キーを離してアクセル全開のドリフト: 濡れ {Summary(wet)} 削った割合{wet.meanThrottleCut:0.00}" + wet.log);
            Assert.Less(wet.meanThrottleCut, 0.35f, "雨でも、補助が切ならアクセルを削りすぎない");

            // 前と同じ、雑なキーの押し方（20°〜35° はキーを離し、深くなってから逆のキー）。補助を弱めたので回ることもある（記録だけ）
            TearDown(); SetUp(); WetRoad(0f);
            DriftResult rough = Drive(NoAssist(), 60f, 2, 12f, CounterDrift);
            Report($"雨 カウンターでアクセル全開のドリフト: 乾燥 {Summary(dry)} 削った割合{dry.meanThrottleCut:0.00} / 濡れ {Summary(rough)} 削った割合{rough.meanThrottleCut:0.00}");

            // ドリフト補助が入（はじめての人向け）なら、同じ雑な操作（深い角度でもアクセル全開）でも回らない
            TearDown(); SetUp(); WetRoad(0f);
            ControlProfile assisted = ControlProfile.Keyboard(); assisted.driftStart = true;
            DriftResult helped = Drive(assisted, 60f, 2, 12f, CounterDrift);
            Report($"雨 ドリフト補助が入でカウンター: {Summary(helped)} 削った割合{helped.meanThrottleCut:0.00}");
            Assert.IsFalse(helped.spun, "ドリフト補助が入なら、雨でもスピンしない");

            // キーボードのふつうの遊び方: 曲がる向きのキーとアクセルを押したまま、カウンターは補助が当てる（2026-12-09。
            // 前の直しでは、これを「雑な操作」とみなしてアクセルを 8〜9 割削っていた）
            TearDown(); SetUp(); WetRoad(0f);
            DriftResult held = Drive(NoAssist(), 60f, 2, 12f, (t, seen) => HeldDriftRight(t));
            Report($"雨 曲がる向きのキーを押したままのドリフト: {Summary(held)} 削った割合{held.meanThrottleCut:0.00}" + held.log);
            Assert.IsFalse(held.spun, "雨でもスピンしない");
            Assert.Less(held.meanThrottleCut, 0.45f, "キーを押したままのドリフトでも、補助がアクセルを削りすぎない");
        }

        [Test]
        public void 雨_ドリフト中に雨が降り出してもスピンしない()
        {
            // 晴れの路面でドリフトを20秒続け、そこで天気を大雨に切り替える（数字キー6と同じ: 6秒かけて移り変わる）
            var weather = new Mocer.Environment.WeatherSimulation(
                Mocer.Environment.WeatherPresets.CreateDefaults(), null, new Mocer.Environment.TrackWaterParams());
            weather.SetWeatherInstant(Mocer.Environment.WeatherPresets.Sunny, true);
            bool switched = false;
            float wetAtEnd = 0f;
            DriftResult r = Drive(ControlProfile.Keyboard(), 80f, 2, 50f, (t, seen) =>
            {
                if (!switched && t >= 20f) { weather.SetWeather(Mocer.Environment.WeatherPresets.HeavyRain, 6f); switched = true; }
                weather.Step(Dt);
                car.trackWetness = weather.Surface.wetness;
                car.waterDepthMm = weather.Surface.waterDepthMm;
                car.ambientTemperature = weather.Current.ambientTemperature;
                wetAtEnd = weather.Surface.wetness;
                return HeldDriftRight(t);
            });
            Report($"雨 ドリフト中に大雨: {Summary(r)} 終了時の路面 濡れ{wetAtEnd * 100f:0}% 水深{weather.Surface.waterDepthMm:0.0}mm" + r.log);
            Assert.IsFalse(r.spun);
            Assert.Greater(wetAtEnd, 0.95f, "最後には路面が濡れている");
        }

        // ---- ガレージでチューンした車 -----------------------------------------------

        /// <summary>車を、指定のパーツとタイヤを付けた性能で作り直す。</summary>
        void RebuildCar(string tireId, params string[] partIds)
        {
            var parts = new System.Collections.Generic.List<Mocer.Garage.PartDefinition>();
            foreach (string id in partIds) parts.Add(Mocer.Garage.PartCatalog.Find(id));
            // 最終減速比は、その車のもとの値のまま（TuningSetup の初期値は Kaze 200T の 4.083 なので、ほかの車では変わってしまう）
            var tuning = new Mocer.Garage.TuningSetup { finalDrive = spec.gearbox.finalDrive };
            CarSpec built = Mocer.Garage.CarBuild.Build(spec, parts, Mocer.Garage.PartCatalog.FindTire(tireId), tuning);
            Object.DestroyImmediate(car.gameObject);
            Object.DestroyImmediate(spec);
            spec = built;
            car = CarFactory.Create(spec, withVisuals: false);
            car.externalStepping = true;
            car.simulateTires = false;
            car.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Physics.SyncTransforms();
        }

        float ZeroTo100()
        {
            Settle(1f);
            car.Powertrain.AutoShift = true;
            float t0 = time;
            while (time - t0 < 20f && car.SpeedKmh < 100f) Step(new DriverCommand { throttle = 1f });
            return time - t0;
        }

        [Test]
        public void チューン_パーツを付けるほど速く_よく曲がり_よく止まる()
        {
            float stockAccel = ZeroTo100();
            TearDown(); SetUp();
            float stockG = MeasureMaxLateralG();
            TearDown(); SetUp();
            BrakeFrom100(true, 0f, out float stockBrake, out _, out _);

            string[] full = { "engine3", "turbo3", "weight3", "susp2", "brake2", "aero2", "lsd1" };
            TearDown(); SetUp(); RebuildCar("semislick", full);
            float fullAccel = ZeroTo100();
            TearDown(); SetUp(); RebuildCar("semislick", full);
            float fullG = MeasureMaxLateralG();
            TearDown(); SetUp(); RebuildCar("semislick", full);
            BrakeFrom100(true, 0f, out float fullBrake, out _, out _);
            Report($"チューン: 0-100km/h {stockAccel:0.00}s→{fullAccel:0.00}s / 最大横G {stockG:0.00}→{fullG:0.00} / 100km/hからの制動 {stockBrake:0.0}m→{fullBrake:0.0}m");

            Assert.Less(fullAccel, stockAccel - 0.8f, "加速が速くなる");
            Assert.Greater(fullG, stockG + 0.08f, "よく曲がる");
            Assert.Less(fullBrake, stockBrake - 3f, "よく止まる");
        }

        // ---- ドリフトのしやすさ（キーボード） ------------------------------------------

        /// <summary>ドリフトのしやすさを測った結果。</summary>
        struct FeelResult
        {
            public float startTime;      // ドリフト角が20度に届くまでの時間（届かなければ -1）
            public float keptAfter;      // 操作を切り替えた（キーを離した・逆に押した）あと、同じ向きのドリフトが15度以上続いた時間
            public float switchTime;     // 切り返しで、反対向きに15度以上になるまでの時間（-1 = できなかった）
            public float angleAtChange;  // 操作を切り替えた瞬間のドリフト角
            public float maxAngle, endSpeed;
            public bool spun, changed;
            public string log;
        }

        /// <summary>
        /// キーボード操作でドリフトを試す。
        /// まず first の操作をし、ドリフト角が changeAngle 度に届いてから holdAfterReach 秒たったら then の操作に切り替える
        /// （changeAngle が負なら切り替えない）。切り替えたあと、同じ向きのドリフトが続いた時間と、反対向きになるまでの時間を測る。
        /// </summary>
        FeelResult TryDrift(float kmh, int gear, float seconds, System.Func<float, RawInput> first,
                            float changeAngle = -1f, float holdAfterReach = 0f, System.Func<float, RawInput> then = null)
        {
            var f = new FeelResult { startTime = -1f, switchTime = -1f };
            float reachedAt = -1f, changedAt = -1f;
            bool keeping = true;
            DriftResult r = Drive(ControlProfile.Keyboard(), kmh, gear, seconds, (t, seen) =>
            {
                float a = DriftAngle();
                if (f.startTime < 0f && Mathf.Abs(a) >= 20f) f.startTime = t;
                if (changeAngle > 0f && reachedAt < 0f && a >= changeAngle) reachedAt = t;
                if (changedAt < 0f && reachedAt >= 0f && t >= reachedAt + holdAfterReach)
                {
                    changedAt = t;
                    f.angleAtChange = a;
                    f.changed = true;
                }
                if (changedAt >= 0f)
                {
                    if (keeping && a >= 15f) f.keptAfter = t - changedAt; else keeping = false;
                    if (f.switchTime < 0f && a <= -15f) f.switchTime = t - changedAt;
                    return then(t - changedAt);
                }
                return first(t);
            });
            f.spun = r.spun;
            f.maxAngle = r.maxAngle;
            f.endSpeed = car.SpeedKmh;
            f.log = r.log;
            return f;
        }

        static readonly RawInput RightAndThrottle = new RawInput { steer = 1f, throttle = 1f };

        /// <summary>
        /// 実際にキーボードでドリフトしようとする操作をひととおり試し、始めやすさ・続けやすさ・スピン・切り返しを測る。
        /// prepare でタイヤの状態などを決める。
        /// </summary>
        string MeasureDriftFeel(System.Action prepare, out int spins, out int notStarted, out int notKept, out int notSwitched, string logRun = null)
        {
            var log = new StringBuilder();
            int spinCount = 0, startFails = 0, keepFails = 0, switchFails = 0;
            void Run(string name, float kmh, int gear, float seconds, System.Func<float, RawInput> first,
                     float changeAngle = -1f, float hold = 0f, System.Func<float, RawInput> then = null, string kind = "start")
            {
                TearDown(); SetUp(); prepare?.Invoke();
                FeelResult f = TryDrift(kmh, gear, seconds, first, changeAngle, hold, then);
                string text;
                if (f.spun) text = "スピン";
                else if (kind == "start") text = f.startTime >= 0f ? $"{f.startTime:0.0}秒で20°" : $"始まらない(最大{f.maxAngle:0}°)";
                else if (!f.changed) text = $"切り替える前に{changeAngle:0}°に届かない(最大{f.maxAngle:0}°)";
                else if (kind == "keep") text = $"{f.angleAtChange:0}°で切り替え→ そのまま{f.keptAfter:0.0}秒続いた";
                else text = $"{f.angleAtChange:0}°で切り替え→ " + (f.switchTime >= 0f ? $"{f.switchTime:0.0}秒で反対向き" : "反対向きにならない");
                log.Append($"\n  {name}: {text} 終了時{f.endSpeed:0}km/h");
                if (name == logRun) log.Append(f.log);
                if (f.spun) { spinCount++; return; }
                if (kind == "start" && (f.startTime < 0f || f.startTime > 1.2f)) startFails++;
                if (kind == "keep" && (!f.changed || f.keptAfter < 2f)) keepFails++;
                if (kind == "switch" && (!f.changed || f.switchTime < 0f || f.switchTime > 1.2f)) switchFails++;
            }
            // 始める: アクセルだけ / ブレーキで荷重を前に移してから / サイドブレーキで
            Run("50km/h 2速 →と↑", 50f, 2, 6f, t => RightAndThrottle);
            Run("70km/h 3速 →と↑", 70f, 3, 6f, t => RightAndThrottle);
            Run("90km/h 3速 →と↑", 90f, 3, 6f, t => RightAndThrottle);
            Run("70km/h 3速 ↓0.5秒→と↑", 70f, 3, 6f, t => t < 0.5f ? new RawInput { steer = 1f, brake = 1f } : RightAndThrottle);
            Run("70km/h 3速 Shift0.4秒→と↑", 70f, 3, 6f, t => HeldDriftRight(t));
            // 続ける: 25°まで振り出したら、→を離して↑だけ / ↑を一瞬離して踏み直す
            Run("→と↑で25°→ ↑だけ", 70f, 3, 9f, t => RightAndThrottle, 25f, 0f, t => new RawInput { throttle = 1f }, "keep");
            Run("→と↑で25°から1秒→ ↑を0.3秒離して踏み直す", 70f, 3, 9f, t => RightAndThrottle, 25f, 1f,
                t => new RawInput { steer = 1f, throttle = t < 0.3f ? 0f : 1f }, "keep");
            // 切り返し: 右ドリフトしてから ←と↑
            Run("70km/h →と↑で25°から1秒→ ←と↑", 70f, 3, 8f, t => RightAndThrottle, 25f, 1f, t => new RawInput { steer = -1f, throttle = 1f }, "switch");
            Run("50km/h →と↑で25°から0.5秒→ ←と↑", 50f, 2, 8f, t => RightAndThrottle, 25f, 0.5f, t => new RawInput { steer = -1f, throttle = 1f }, "switch");
            spins = spinCount; notStarted = startFails; notKept = keepFails; notSwitched = switchFails;
            return log.ToString();
        }

        /// <summary>プレイヤーのセーブと同じくらい使ったタイヤ（後輪2割すり減り・温まっている）。</summary>
        void UsedTires()
        {
            car.simulateTires = true;
            car.tires[0] = car.tires[1] = new TireState { wear = 0.1f, temperature = 50f };
            car.tires[2] = car.tires[3] = new TireState { wear = 0.2f, temperature = 68f };
        }

        [Test]
        public void ドリフトのしやすさ_キーボード()
        {
            string fresh = MeasureDriftFeel(null, out int s1, out int n1, out int k1, out int w1, "70km/h 3速 Shift0.4秒→と↑");
            Report($"ドリフトのしやすさ（新品タイヤ）: スピン{s1} 始まらない{n1} 続かない{k1} 切り返せない{w1}{fresh}");
            string used = MeasureDriftFeel(UsedTires, out int s2, out int n2, out int k2, out int w2);
            Report($"ドリフトのしやすさ（後輪2割すり減り）: スピン{s2} 始まらない{n2} 続かない{k2} 切り返せない{w2}{used}");
            // 1分ほどドリフトを続けたあとの後輪（熱い・3割近く減っている）。グリップが落ちているので、きっかけ補助は控えめになる
            string hot = MeasureDriftFeel(() =>
            {
                car.simulateTires = true;
                car.tires[0] = car.tires[1] = new TireState { wear = 0.02f, temperature = 45f };
                car.tires[2] = car.tires[3] = new TireState { wear = 0.27f, temperature = 115f };
            }, out int s3, out int n3, out int k3, out int w3);
            Report($"ドリフトのしやすさ（ドリフトを続けたあと 後輪115℃・27%）: スピン{s3} 始まらない{n3} 続かない{k3} 切り返せない{w3}{hot}");

            // どの操作でもスピンせず、ドリフトが始まり（20°まで1.2秒以内）、2秒以上続き、1.2秒以内に切り返せる
            Assert.AreEqual(0, s1 + s2, "スピンしない");
            Assert.AreEqual(0, n1 + n2, "ドリフトが始まる");
            Assert.AreEqual(0, k1 + k2, "←→を離したり↑を一瞬離したりしても、ドリフトが続く");
            Assert.AreEqual(0, w1 + w2, "切り返せる");
        }

        // ---- ブレーキングドリフト ---------------------------------------------------------

        /// <summary>ブレーキングドリフトを1回試した結果。時間は、アクセルを踏み始めた時点から数える。</summary>
        struct BrakeDriftResult
        {
            public float startAfter;      // アクセルを踏んでからドリフト角が20°に届くまで [秒]（-1 = 届かない）
            public float longest;         // 15°以上のドリフトが続いた最長の時間 [秒]
            public float maxAngle;        // 最大のドリフト角 [度]
            public float turned;          // ↓を離してから車の向きが変わった量 [度]（ヘアピンなら150°前後が要る）
            public float turnedIn2s;      // ↓を離してから2秒で、車の向きが変わった量 [度]
            public float speedAtThrottle; // アクセルを踏み始めたときの速さ [km/h]
            public int gearAtThrottle;
            public float rpmAtThrottle;
            public bool spun;
            public string log;
        }

        /// <summary>
        /// キーボードでのブレーキングドリフトを再現する。
        /// entryKmh で直進 → ↓ で turnKmh まで減速 → ↓ を押したまま → を trail 秒（ブレーキを残して切り込む）
        /// → ↓ を離して → と ↑ を押し続ける。
        /// </summary>
        BrakeDriftResult TryBrakingDrift(float entryKmh, int gear, float turnKmh, float trail, float window = 4f)
        {
            var b = new BrakeDriftResult { startAfter = -1f };
            int phase = 0;
            float phaseAt = 0f, run = 0f, lastYaw = 0f, turned = 0f;
            DriftResult r = Drive(ControlProfile.Keyboard(), entryKmh, gear, 14f, (t, seen) =>
            {
                float a = DriftAngle();
                // 速さは車体の動きから直接読む（car.SpeedKmh は物理を1ステップ進めるまで更新されず、最初の一瞬は 0 のため）
                float kmh = car.Body.linearVelocity.magnitude * 3.6f;
                if (phase == 0 && kmh <= turnKmh) { phase = 1; phaseAt = t; }
                if (phase == 1 && t - phaseAt >= trail)
                {
                    phase = 2; phaseAt = t; lastYaw = YawDeg;
                    b.speedAtThrottle = kmh;
                    b.gearAtThrottle = car.Powertrain.Gear;
                    b.rpmAtThrottle = car.Powertrain.EngineRpm;
                }
                if (phase == 2)
                {
                    float since = t - phaseAt;
                    if (since <= window)
                    {
                        turned += Mathf.Abs(Mathf.DeltaAngle(lastYaw, YawDeg));
                        if (since <= 2f) b.turnedIn2s = turned;
                        if (b.startAfter < 0f && a >= 20f) b.startAfter = since;
                        run = a >= 15f ? run + Dt : 0f;
                        b.longest = Mathf.Max(b.longest, run);
                        b.maxAngle = Mathf.Max(b.maxAngle, a);
                    }
                    lastYaw = YawDeg;
                    if (since > window) return default; // 計測が終わったら手を離す
                    return new RawInput { steer = 1f, throttle = 1f };
                }
                return new RawInput { steer = phase == 1 ? 1f : 0f, brake = 1f };
            });
            b.turned = turned;
            b.spun = r.spun;
            b.log = r.log;
            return b;
        }

        /// <summary>ブレーキングドリフトをいくつかの速さ・やり方で試して、結果を1行ずつ返す。</summary>
        string MeasureBrakingDrift(System.Action prepare, out int spins, out int notStarted, out int notKept, string logRun = null)
        {
            var log = new StringBuilder();
            int spinCount = 0, startFails = 0, keepFails = 0;
            void Run(string name, float entry, int gear, float turnKmh, float trail)
            {
                TearDown(); SetUp(); prepare?.Invoke();
                driveLogEvery = 10;
                BrakeDriftResult b = TryBrakingDrift(entry, gear, turnKmh, trail);
                driveLogEvery = 50;
                string text = b.spun ? "スピン"
                    : (b.startAfter >= 0f ? $"{b.startAfter:0.00}秒で20°" : $"始まらない(最大{b.maxAngle:0}°)")
                      + $" 最長{b.longest:0.0}秒 最大{b.maxAngle:0}° 向きの変化 2秒で{b.turnedIn2s:0}° 4秒で{b.turned:0}°";
                log.Append($"\n  {name}: {text}（↑を踏んだとき {b.speedAtThrottle:0}km/h {b.gearAtThrottle}速 {b.rpmAtThrottle:0}rpm）");
                if (name == logRun) log.Append(b.log);
                if (b.spun) { spinCount++; return; }
                // 遅い速さ（20km/h台・1速）からは、平らな所で→と↑を押したとき（1.2秒）より少し時間がかかるので、1.5秒まで
                if (b.startAfter < 0f || b.startAfter > 1.5f) startFails++;
                else if (b.longest < 1.5f) keepFails++;
            }
            Run("100→50km/h ↓のあと →と↑", 100f, 3, 50f, 0f);
            Run("100→50km/h ↓と→0.3秒 →と↑", 100f, 3, 50f, 0.3f);
            Run("100→40km/h ↓と→0.5秒 →と↑", 100f, 3, 40f, 0.5f);
            Run("80→35km/h ↓と→0.3秒 →と↑", 80f, 3, 35f, 0.3f);
            Run("120→60km/h ↓と→0.3秒 →と↑", 120f, 4, 60f, 0.3f);
            Run("90→45km/h ↓と→0.6秒 →と↑", 90f, 3, 45f, 0.6f);
            spins = spinCount; notStarted = startFails; notKept = keepFails;
            return log.ToString();
        }

        /// <summary>
        /// ヘアピンのように、ブレーキでしっかり減速してから曲がるキーと↑でドリフトに入れるか（2026-12-02 のユーザーの声）。
        /// 直す前は、遅いコーナー（20km/h台）で 20° になるまで 2〜2.8 秒かかり、ドリフトも 1.3〜1.7 秒で終わっていた。
        /// </summary>
        [Test]
        public void ブレーキングドリフト_キーボード()
        {
            string fresh = MeasureBrakingDrift(null, out int s1, out int n1, out int k1);
            Report($"ブレーキングドリフト（新品タイヤ）: スピン{s1} 始まらない{n1} 続かない{k1}{fresh}");
            string used = MeasureBrakingDrift(UsedTires, out int s2, out int n2, out int k2);
            Report($"ブレーキングドリフト（後輪2割すり減り）: スピン{s2} 始まらない{n2} 続かない{k2}{used}");

            // どの速さ・やり方でも、スピンせず、↑を踏んでから1.5秒以内に20°になり、1.5秒以上続く
            Assert.AreEqual(0, s1 + s2, "スピンしない");
            Assert.AreEqual(0, n1 + n2, "ドリフトが始まる");
            Assert.AreEqual(0, k1 + k2, "ドリフトが続く");
        }

        // ---- タイヤの煙・跡・音（本当に滑っているときだけ出す） ---------------------------------------

        struct EffectResult
        {
            public float seconds;     // 測った時間 [秒]
            public float smoke;       // どれかのタイヤから煙が出ていた時間 [秒]
            public float red;         // タイヤの表示が赤（滑っている）だった時間 [秒]
            public float squeal;      // 鳴きの強さの平均 0〜1
            public float drifting;    // ドリフト角 15° 以上の時間 [秒]
            public float smokeWhileDrifting; // そのうち煙が出ていた時間 [秒]
        }

        /// <summary>操作しながら、煙・跡（TireEffects と同じ計算）・鳴き（CarAudio と同じ計算）・タイヤの表示の色を測る。15km/h 未満は数えない。</summary>
        EffectResult MeasureEffects(float kmh, int gear, float seconds, System.Func<float, float, RawInput> inputs, bool abs = true)
        {
            var e = new EffectResult();
            car.aids.abs = abs;
            float squealSum = 0f;
            Drive(ControlProfile.Keyboard(), kmh, gear, seconds, (t, seen) =>
            {
                if (car.Body.linearVelocity.magnitude * 3.6f >= 15f && t > 0f)
                {
                    float smoke = 0f, squeal = 0f, slip = 0f;
                    foreach (WheelState w in car.Wheels)
                    {
                        if (!w.grounded) continue;
                        smoke = Mathf.Max(smoke, Mocer.Effects.TireEffects.LevelOf(w));
                        squeal = Mathf.Max(squeal, Mocer.Audio.CarAudio.SquealLevelOf(w));
                        slip = Mathf.Max(slip, w.SlipToPeak);
                    }
                    e.seconds += Dt;
                    if (smoke > 0.02f) e.smoke += Dt;
                    if (slip > 1.5f) e.red += Dt;
                    squealSum += squeal * Dt;
                    if (Mathf.Abs(DriftAngle()) >= 15f) { e.drifting += Dt; if (smoke > 0.02f) e.smokeWhileDrifting += Dt; }
                }
                return inputs(t, seen);
            });
            e.squeal = e.seconds > 0f ? squealSum / e.seconds : 0f;
            return e;
        }

        static string Describe(EffectResult e) =>
            $"{e.seconds:0.0}秒のうち 煙{e.smoke:0.00}秒 表示が赤{e.red:0.00}秒 鳴き平均{e.squeal:0.00}" +
            (e.drifting > 0f ? $" / ドリフト{e.drifting:0.0}秒のうち煙{e.smokeWhileDrifting:0.0}秒" : "");

        /// <summary>
        /// 煙とタイヤの跡は、ゴムが本当に路面をこすっているとき（ロック・ドリフト）だけ出て、ABS のブレーキではほとんど出ない。
        /// 以前は「こすれる速さ」だけで決めていて、100km/h を超えると ABS のブレーキでも煙と跡が出て、
        /// タイヤの表示もずっと赤になり、ロックしているように見えた（2026-12-03 のユーザーの声「ブレーキ中のタイヤのロックが気になる」）。
        /// </summary>
        [Test]
        public void タイヤの煙と跡は_本当に滑っているときだけ出る()
        {
            TearDown(); SetUp();
            EffectResult straight = MeasureEffects(140f, 4, 6f, (t, seen) => new RawInput { brake = 1f });
            TearDown(); SetUp();
            EffectResult turning = MeasureEffects(120f, 4, 7f, (t, seen) => new RawInput { steer = 1f, brake = 1f });
            TearDown(); SetUp();
            EffectResult locked = MeasureEffects(100f, 3, 5f, (t, seen) => new RawInput { brake = 1f }, abs: false);
            TearDown(); SetUp();
            EffectResult handbrake = MeasureEffects(80f, 2, 6f, (t, seen) => HeldDriftRight(t));
            TearDown(); SetUp();
            EffectResult power = MeasureEffects(50f, 2, 6f, (t, seen) => new RawInput { steer = 1f, throttle = 1f });
            Report("タイヤの煙・跡・鳴き:" +
                   $"\n  140km/hから↓（ABS）: {Describe(straight)}" +
                   $"\n  120km/hから↓+→（ABS）: {Describe(turning)}" +
                   $"\n  100km/hから↓（ABSなし・ロック）: {Describe(locked)}" +
                   $"\n  サイドブレーキで振り出したドリフト: {Describe(handbrake)}" +
                   $"\n  50km/hで→+↑のドリフト: {Describe(power)}");

            Assert.Less(straight.smoke, 0.3f, "ABS のまっすぐのブレーキでは、煙はほとんど出ない");
            Assert.Less(straight.red, straight.seconds * 0.3f, "ABS のブレーキでは、タイヤの表示はほとんど赤にならない");
            Assert.Less(turning.smoke, turning.seconds * 0.2f, "ABS で曲がりながらのブレーキでも、煙はほとんど出ない");
            Assert.Greater(locked.smoke, locked.seconds * 0.8f, "ロックしたら煙が出る");
            Assert.Greater(locked.squeal, straight.squeal, "ロックしたほうが、ABS のブレーキより強く鳴く");
            Assert.Greater(handbrake.smokeWhileDrifting, handbrake.drifting * 0.5f, "ドリフト中は煙が出る");
            Assert.Greater(power.smokeWhileDrifting, power.drifting * 0.5f, "アクセルのドリフトでも煙が出る");
        }

        // ---- ブレーキを残したまま曲がり始めたときの、車の向きの変わり方（物理の確認） ----------------

        /// <summary>
        /// まっすぐブレーキで turnKmh まで減速 → ブレーキ（brake の強さ）を残したまま → を seconds 秒押す。その間のいちばん大きいドリフト角 [度]。
        /// directSteer が 0 以上なら、キーボードの補助を通さずに、最大舵角のその割合まで 0.25 秒で切る。
        /// brakeKey を渡すと、曲がり始めてからの時間に応じてブレーキのキーを押す・離す（キーボードで Space を小刻みに押す人）。
        /// prepare は、新品のタイヤを付けたあとに呼ぶ（すり減ったタイヤにするなど）。
        /// </summary>
        float BrakeTurnInAngle(float frontBias, float brake, float entryKmh, int gear, float turnKmh, float directSteer, out bool spun,
                               System.Func<float, float> brakeKey = null, System.Action prepare = null, float seconds = 0.8f)
        {
            spec.brakes.frontBias = frontBias; // ガレージの「ブレーキ配分（前）」と同じ値
            car.simulateTires = true;
            car.FitNewTires();
            prepare?.Invoke();
            LaunchAt(entryKmh, gear, autoShift: true);
            var assist = new DriveAssist();
            ControlProfile profile = ControlProfile.Keyboard();
            bool turning = false;
            float turnAt = 0f, maxAngle = 0f;
            spun = false;
            for (float t = 0f; t < 8f; t += Dt)
            {
                if (!turning && car.Body.linearVelocity.magnitude * 3.6f <= turnKmh) { turning = true; turnAt = t; }
                if (turning && t - turnAt >= seconds) break;
                float turnBrake = brakeKey != null ? brakeKey(t - turnAt) : brake; // brakeKey: 曲がり始めてからの時間 → ブレーキのキー（0 か 1）
                var raw = new RawInput { brake = turning ? turnBrake : 1f, steer = turning ? 1f : 0f };
                DriverCommand cmd = assist.Process(profile, raw, car, Dt);
                if (turning && directSteer >= 0f) cmd.steer = directSteer * Mathf.Clamp01((t - turnAt) / 0.25f);
                Step(cmd);
                if (turning) maxAngle = Mathf.Max(maxAngle, DriftAngle());
                if (Mathf.Abs(DriftAngle()) > 110f) { spun = true; break; }
                // 止まったあともブレーキを押し続けると、AT はバックに入る（仕様）。後ろ向きに走るとスピンと見分けがつかないので、そこで終える
                if (car.Powertrain.Gear < 0) break;
            }
            return maxAngle;
        }

        /// <summary>
        /// ブレーキを強く踏んだまま曲がり始めると、4輪ともブレーキでグリップを使い切っていて、曲がる力がほとんど残らない。
        /// 前輪が先に滑って（アンダーステア）、後ろはほとんど出ない。本物の ABS 付きの車と同じ。
        /// ブレーキを少しゆるめて（トレールブレーキ）、前後の配分を後ろ寄りにすると、後ろが出やすくなる。
        /// キーボードの補助を通さずにハンドルを大きく切っても、全開のブレーキでは後ろはほとんど出ない
        /// ＝止めているのは補助ではなく物理（2026-12-03 に「Space と ←→ だけでも後ろが出るように」を調べた記録。docs/pitfalls.md）。
        /// キーボードで Space を小刻みに押しても 10° ほどで、ドリフトにはならない。後輪がすり減っていてもスピンはしない。
        /// </summary>
        [Test]
        public void ブレーキ全開で曲がると前が滑り_ゆるめて後ろ寄りの配分にすると後ろが出る()
        {
            var log = new StringBuilder();
            bool anySpin = false;
            foreach ((float entry, int gear, float turn) in new[] { (100f, 3, 60f), (120f, 4, 75f) })
            {
                TearDown(); SetUp();
                float full = BrakeTurnInAngle(0.64f, 1f, entry, gear, turn, -1f, out bool s1);
                TearDown(); SetUp();
                float fullDirect = BrakeTurnInAngle(0.64f, 1f, entry, gear, turn, 0.6f, out bool s2);
                TearDown(); SetUp();
                float trail = BrakeTurnInAngle(0.5f, 0.6f, entry, gear, turn, -1f, out bool s3);
                // キーボードで Space を小刻みに押す（0.2 秒押して 0.1 秒離す）・後ろ寄りの配分・後輪が 8 割減り、を 3 秒。スピンしないか
                TearDown(); SetUp();
                float taps = BrakeTurnInAngle(0.5f, 1f, entry, gear, turn, -1f, out bool s4, t => (t % 0.3f) < 0.2f ? 1f : 0f,
                    () => { car.tires[0] = car.tires[1] = new TireState { wear = 0.3f, temperature = 60f }; car.tires[2] = car.tires[3] = new TireState { wear = 0.8f, temperature = 80f }; }, 3f);
                anySpin |= s1 | s2 | s3 | s4;
                log.Append($"\n  {entry:0}→{turn:0}km/h: 全開ブレーキ{full:0}° 全開＋補助なしで大きく切る{fullDirect:0}° ゆるめて(6割)後ろ寄り(前50%){trail:0}° Spaceを小刻みに・後ろ寄り・後輪8割減りで3秒{taps:0}°{(s4 ? " スピン" : "")}");

                Assert.Less(full, 10f, "全開のブレーキで曲がり始めても、後ろはほとんど出ない（前が先に滑る）");
                Assert.Less(fullDirect, 12f, "補助を通さずに大きく切っても、全開のブレーキでは後ろはほとんど出ない");
                Assert.Greater(trail, full + 5f, "ブレーキをゆるめて後ろ寄りの配分にすると、後ろが出やすい");
            }
            Report($"ブレーキを残したまま→を0.8秒（いちばん大きいドリフト角。小刻みの押し方だけ3秒）:{log}");
            Assert.IsFalse(anySpin, "どの操作でもスピンしない");
        }

        /// <summary>
        /// ヘアピンの立ち上がりで↑を押しっぱなしにしても、1速の回転の上限に張りついたままにならず、2速に上がって加速していく。
        /// 後輪が少し空転していると、車速から求めた回転はシフトアップの回転に届かないので、
        /// 以前は 1速・7150rpm・58km/h のまま、9秒たっても2速に上がらなかった（2026-12-02 にユーザーが「加速しなくなる」と報告）。
        /// 操作は、人がやるように、ドリフト角が大きければ逆のキー、小さければ曲がる向きのキーを押す。
        /// </summary>
        [Test]
        public void ヘアピンの立ち上がりで_アクセルを踏みっぱなしでも_1速の上限で止まらず2速に上がる()
        {
            var log = new StringBuilder();
            bool allShifted = true, anySpin = false;
            foreach ((float entry, float turn) in new[] { (80f, 35f), (100f, 50f) })
            {
                TearDown(); SetUp();
                int phase = 0;
                float accelAt = 0f, shiftedAfter = -1f, maxKmh = 0f;
                DriftResult r = Drive(ControlProfile.Keyboard(), entry, 3, 9f, (t, seen) =>
                {
                    float kmh = car.Body.linearVelocity.magnitude * 3.6f;
                    if (phase == 0 && kmh <= turn) { phase = 1; accelAt = t; }
                    if (phase == 1 && t - accelAt >= 0.3f) { phase = 2; accelAt = t; }
                    if (phase < 2) return new RawInput { steer = phase == 1 ? 1f : 0f, brake = 1f };
                    maxKmh = Mathf.Max(maxKmh, kmh);
                    if (shiftedAfter < 0f && car.Powertrain.Gear >= 2) shiftedAfter = t - accelAt;
                    if (phase == 2 && seen >= 20f) phase = 3;
                    if (phase == 2) return new RawInput { steer = 1f, throttle = 1f };
                    float steer = seen > 35f ? -1f : (seen < 15f ? 1f : 0f);
                    return new RawInput { steer = steer, throttle = 1f };
                });
                log.Append($"\n  {entry:0}→{turn:0}km/h: {(shiftedAfter >= 0f ? $"↑を踏んでから{shiftedAfter:0.0}秒で2速" : "2速に上がらない")} ↑のあとの最高{maxKmh:0}km/h{(r.spun ? " スピン" : "")}");
                if (shiftedAfter < 0f) allShifted = false;
                if (r.spun) anySpin = true;
            }
            Report($"ヘアピンの立ち上がり（↑を押しっぱなし・←→は角度を見て押し分ける）:{log}");

            Assert.IsFalse(anySpin, "スピンしない");
            Assert.IsTrue(allShifted, "1速の回転の上限に張りついたままにならず、2速に上がる");
        }

        // ---- 車種（M9） ---------------------------------------------------------------

        /// <summary>車をほかの車種に取り替える（素の性能）。</summary>
        void UseCar(System.Func<CarSpec> create)
        {
            Object.DestroyImmediate(car.gameObject);
            Object.DestroyImmediate(spec);
            spec = create();
            car = CarFactory.Create(spec, withVisuals: false);
            car.externalStepping = true;
            car.simulateTires = false;
            car.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Physics.SyncTransforms();
        }

        // ---- 大きく空転したときのタイヤの力（2026-12-07） ------------------------------------

        /// <summary>すべてのタイヤの「大きく空転したときの力の落ち方」を変える（調査・比べる用）。</summary>
        void SetSpinLoss(float loss, float start, float full)
        {
            foreach (WheelState w in car.Wheels)
            {
                w.tire.spinGripLoss = loss;
                w.tire.spinLossStartRatio = start;
                w.tire.spinLossFullRatio = full;
            }
        }

        /// <summary>
        /// ゼロヨンの 1 本を、ゼロヨンの場面を使わずに走らせる（調査用）。キーボードと同じ入力の補助（DriveAssist）を通す。
        /// 止まってクラッチを切り、アクセル全開で 1.5 秒待つ（launchRpm が 0 なら回転の上限まで回る）→ 一気につなぐ →
        /// MT で、車の速さから求めた回転が、いちばん速く加速できる回転（シフトのランプが緑になる回転）に届いたら上げる。
        /// startGear: 発進のギア。assist: 発進の空転抑制（launchTraction。ゼロヨンの場面ではいまは 0）。
        /// 時間は、ゼロヨンと同じく 0.3m 動いた時から数える。spinOver はスリップ率が力の落ち始め（spinLossStartRatio）を超えていた時間。
        /// </summary>
        (float sixty, float et, float maxSpin, float spinOver) DragLaunch(float launchRpm, bool tcs, int startGear, float assist)
        {
            Settle(1f);
            spec.engine.launchControlRpm = launchRpm;
            car.aids.tcs = tcs;
            car.Powertrain.AutoShift = false;
            car.Powertrain.SetGearImmediate(startGear);
            ControlProfile profile = ControlProfile.Keyboard();
            profile.driftStart = false;
            profile.launchTraction = assist;
            var driveAssist = new DriveAssist();
            for (int i = 0; i < 150; i++) Step(driveAssist.Process(profile, new RawInput { throttle = 1f, brake = 1f, clutch = 1f }, car, Dt));
            Vector3 start = car.transform.position;
            float lossStart = car.Wheels[2].tire.spinLossStartRatio;
            float t0 = -1f, sixty = -1f, maxSpin = 0f, over = 0f, limit = time + 40f;
            while (time < limit)
            {
                Powertrain pt = car.Powertrain;
                if (!pt.IsShifting && pt.Gear >= 1 && pt.Gear < pt.GearCount && ShiftPoint.RoadRpm(car) >= ShiftPoint.BestUpshiftRpm(spec, pt.Gear))
                    pt.ShiftUp();
                Step(driveAssist.Process(profile, new RawInput { throttle = 1f }, car, Dt));
                float d = Vector3.Dot(car.transform.position - start, Vector3.forward);
                if (t0 < 0f && d >= DragRules.StartMoveDistance) t0 = time;
                float spin = 0f;
                foreach (WheelState w in car.Wheels) if (w.driven) spin = Mathf.Max(spin, w.slipRatio);
                maxSpin = Mathf.Max(maxSpin, spin);
                if (spin > lossStart) over += Dt;
                if (t0 >= 0f && sixty < 0f && d >= 18.288f + DragRules.StartMoveDistance) sixty = time - t0;
                if (t0 >= 0f && d >= DragRules.ZeroYon + DragRules.StartMoveDistance) return (sixty, time - t0, maxSpin, over);
            }
            return (sixty, -1f, maxSpin, over);
        }

        /// <summary>いちばんチューンしたときのパーツ（エンジン・ターボ・軽量化・足まわり・ブレーキ・エアロ・LSD）。</summary>
        static readonly string[] FullTune = { "engine3", "turbo3", "weight3", "susp2", "brake2", "aero2", "lsd1" };

        /// <summary>
        /// id の車を作る。oboro_user はユーザーの Oboro GT（セーブのパーツ: フルエアロ・ブレーキ・LSD・フル軽量化・足まわり＋ドリフト用タイヤ）。
        /// 「〇〇_full」は、その車をいちばんチューンして、セミスリックのタイヤにしたもの。
        /// </summary>
        void UseCatalogCar(string id)
        {
            bool full = id.EndsWith("_full");
            string baseId = id == "oboro_user" ? "oboro" : full ? id.Substring(0, id.Length - 5) : id;
            UseCar(() => CarCatalog.Create(baseId));
            if (id == "oboro_user") RebuildCar("drift", "aero2", "brake2", "lsd2", "weight3", "susp2");
            if (full) RebuildCar("semislick", FullTune);
        }

        static string CarLabel(string id) => id == "oboro_user" ? "Oboro GT（ユーザーのパーツ）"
            : id.EndsWith("_full") ? CarCatalog.Find(id.Substring(0, id.Length - 5)).name + "（フルチューン）" : CarCatalog.Find(id).name;

        /// <summary>全部の車の id と、ユーザーの Oboro GT（oboro_user）と、チューンした車 3 台（後輪駆動のターボ・4WD・ミッドシップ）。</summary>
        static System.Collections.Generic.List<string> AllCarsAndUserOboro()
        {
            var ids = new System.Collections.Generic.List<string>();
            foreach (CarModel m in CarCatalog.Models) ids.Add(m.id);
            ids.Add("oboro_user");
            ids.Add("kaze200t_full");
            ids.Add("ikazuchi_full");
            ids.Add("hibari_full");
            return ids;
        }

        /// <summary>
        /// 発進の目安（LaunchAdvisor、2026-12-07）の確かめ。走り屋の AI と、ゼロヨンの振り返りが使う。
        /// 大きく空転するとタイヤの力が落ちる（TireModel.SpinLossFactor）ので、車ごとにいちばん速い発進の回転が違う。
        /// 全部の車（とユーザーの Oboro GT）で、目安どおりの発進が、いろいろな発進（回転 2000〜5500・回転の上限・TCS）の
        /// いちばん速いものから 0.1 秒以内か（チューンした車は 0.2 秒以内。パーツの組み合わせは無数にあり、目安はおおまか）。
        /// 目安が「TCS 切」の車では、TCS を入れると遅いか（振り返りで「切ったほうが速い」と言うため）。
        /// AI の強さの順（走り屋 = 目安・中級 = 目安 ＋1000rpm・ルーキー = 上限まで TCS なし）で、発進が遅くなっていくか。
        /// </summary>
        [Test]
        public void 発進の目安どおりなら_いちばん速い発進から0点1秒以内()
        {
            var sb = new StringBuilder();
            var variants = new (string name, float rpm, bool tcs)[]
            {
                ("2000", 2000f, false), ("2500", 2500f, false), ("3000", 3000f, false), ("3500", 3500f, false), ("4000", 4000f, false),
                ("4500", 4500f, false), ("5500", 5500f, false), ("上限", 0f, false), ("TCS2000", 2000f, true), ("TCS上限", 0f, true),
            };
            var failures = new System.Collections.Generic.List<string>();
            foreach (string id in AllCarsAndUserOboro())
            {
                TearDown(); SetUp(); UseCatalogCar(id);
                LaunchPlan plan = LaunchAdvisor.Plan(spec);
                float peak = 0f;
                for (float rpm = LaunchAdvisor.LowestRpm; rpm <= spec.engine.redlineRpm; rpm += 100f) peak = Mathf.Max(peak, LaunchAdvisor.LaunchForceRatio(spec, rpm));
                float planEt = DragLaunch(plan.rpm, plan.tcs, 1, 0f).et;
                // 中級の AI の発進（目安より 1000rpm 高い。目安が上限までなら上限まで）
                TearDown(); SetUp(); UseCatalogCar(id);
                float overRpm = plan.rpm > 0f ? plan.rpm + 1000f : 0f;
                float overEt = DragLaunch(overRpm >= spec.engine.redlineRpm ? 0f : overRpm, plan.tcs, 1, 0f).et;
                float limiterEt = 0f;
                float best = float.MaxValue, bestTcs = float.MaxValue;
                string bestName = "";
                sb.Append($"\n  {CarLabel(id),-26} 力の比の最大 {peak:0.00} 目安 {DragReviewPlan(plan),-14} → {planEt:0.000}秒 |");
                foreach (var v in variants)
                {
                    TearDown(); SetUp(); UseCatalogCar(id);
                    float et = DragLaunch(v.rpm, v.tcs, 1, 0f).et;
                    sb.Append($" {v.name} {et:0.00}");
                    if (!v.tcs && v.rpm > 0f) sb.Append($"(比{LaunchAdvisor.LaunchForceRatio(spec, v.rpm):0.00})");
                    if (et > 0f && et < best) { best = et; bestName = v.name; }
                    if (v.tcs && et > 0f) bestTcs = Mathf.Min(bestTcs, et);
                    if (v.name == "上限") limiterEt = et;
                }
                sb.Append($" | 中級(目安+1000) {overEt:0.00}");
                if (overEt < planEt - 0.02f || limiterEt < overEt - 0.02f)
                    failures.Add($"{CarLabel(id)}: AI の強さの順にならない（目安 {planEt:0.000}・目安+1000 {overEt:0.000}・上限 {limiterEt:0.000}）");
                sb.Append($" | いちばん速い {bestName} {best:0.000}（目安との差 {planEt - best:+0.000;-0.000}）");
                float tolerance = id.EndsWith("_full") ? 0.2f : 0.1f;
                if (planEt <= 0f || planEt > best + tolerance) failures.Add($"{CarLabel(id)}: 目安 {planEt:0.000} / いちばん速い {bestName} {best:0.000}");
                if (!plan.tcs && bestTcs < planEt - 0.02f) failures.Add($"{CarLabel(id)}: 目安は TCS 切だが、TCS のほうが速い（{bestTcs:0.000} < {planEt:0.000}）");
            }
            Report("発進の目安（ゼロヨン 400m、MT・ランプが緑で上げる）:" + sb);
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }

        static string DragReviewPlan(LaunchPlan p) => Mocer.Race.DragReview.PlanText(p);


        /// <summary>
        /// 大きく空転したときにタイヤの力を落とす変更（2026-12-07）が、ドリフトに効かないことの確かめ。
        /// ユーザーの走りの記録では、40km/h より遅いドリフトで、スリップ率 1.5 を超える時間が少しあった（スピンもこのあたり）。
        /// いちばん空転しやすい場面（ユーザーの Oboro GT・ドリフト補助 切・後輪が 80% 減った・遅い速さの 1 速から → と ↑ → 角度を見て ←→）で、
        /// 落とす（0.35）と落とさない（0）で、角度・スピン・終わりの速さが同じか。
        /// </summary>
        [Test]
        public void 大きな空転で力を落としても_遅い1速のドリフトは変わらない()
        {
            var sb = new StringBuilder();
            foreach (float entry in new[] { 25f, 35f })
            {
                var results = new (bool spun, float maxAngle, float endSpeed, float maxKappa)[2];
                float[] losses = { 0f, 0.35f };
                for (int k = 0; k < 2; k++)
                {
                    TearDown(); SetUp(); UseCatalogCar("oboro_user");
                    UseRearTires(0.8f, 95f);
                    SetSpinLoss(losses[k], 1.5f, 4f);
                    ControlProfile profile = ControlProfile.Keyboard();
                    profile.driftStart = false;
                    bool turning = true;
                    float maxKappa = 0f;
                    DriftResult r = Drive(profile, entry, 1, 6f, (t, seen) =>
                    {
                        maxKappa = Mathf.Max(maxKappa, Mathf.Max(car.Wheels[2].slipRatio, car.Wheels[3].slipRatio));
                        if (turning && seen >= 20f) turning = false;
                        if (turning) return new RawInput { steer = 1f, throttle = 1f };
                        float steer = seen > 35f ? -1f : (seen < 15f ? 1f : 0f);
                        return new RawInput { steer = steer, throttle = 1f };
                    });
                    results[k] = (r.spun, r.maxAngle, car.SpeedKmh, maxKappa);
                    sb.Append($"\n  {entry:0}km/h 落とし{losses[k]:0.00}: {(r.spun ? "スピン" : "スピンなし")} 最大{r.maxAngle:0.0}° スリップ率の最大{maxKappa:0.00} 終わり{car.SpeedKmh:0.0}km/h");
                }
                Assert.AreEqual(results[0].spun, results[1].spun, $"{entry}km/h: スピンするかが変わった");
                Assert.AreEqual(results[0].maxAngle, results[1].maxAngle, 1f, $"{entry}km/h: いちばん大きい角度が変わった");
                Assert.AreEqual(results[0].endSpeed, results[1].endSpeed, 1f, $"{entry}km/h: 終わりの速さが変わった");
            }
            Report("大きな空転で力を落とす変更と、遅い 1 速のドリフト（ユーザーの Oboro GT・補助 切・後輪 80% 減り）:" + sb);
        }

        /// <summary>
        /// 大きな空転で力を落とす変更（2026-12-07）が、スリップ率が 1.5 を超える遅い場面で、どれだけ効くかを測る。
        /// ユーザーの走りの記録では、40km/h より遅いドリフトの時間の約 8% で 1.5 を超えていた（多くは 60〜90° の、ほとんどスピンしている所）。
        /// 上の「遅い 1 速のドリフト」は 1.5 に届かないので、ここでは届く場面を選ぶ: Kaze 200T（序章で使う車）で、止まった所と 15km/h から、
        /// → と ↑ を押しっぱなしで円を描く（序章の「はじめてのドリフト」に近い）。キーボードの補助あり / 切（発進の空転抑制も切）、乾いた / 濡れた路面。
        /// 落とす（0.35）と落とさない（0）を比べ、数値を残す。
        /// 確かめること: 落とさないときに、どれかの場面で本当に 1.5 を超えている（この比べ方に意味がある）。
        /// 止まった所から発進した直後（キーボードの「発進の空転抑制」が効いている間）は、スピンするか・角度・速さが変わらない。
        /// 走ってきて遅いコーナーに入った場面（発進の空転抑制は効かない）では、15km/h で全開・切りきりを続けると、
        /// 落とさないと平均 40° 前後でゆっくり回り続け、落とすとスピンする（ドリフト補助の入 / 切どちらも。Kaze 200T とユーザーの Oboro GT。
        /// 20・25km/h は変わらない。2026-12-07）。それは数値を残すだけにする（docs/drag-race.md 5 節）。
        /// </summary>
        [Test]
        public void 大きな空転で力を落とす変更_スリップ率が1点5を超える低速の円でどれだけ変わるか()
        {
            var sb = new StringBuilder();
            bool crossed = false;
            foreach (bool assistOn in new[] { true, false })
            foreach (float entry in new[] { 0f, 15f })
            foreach (float wet in new[] { 0f, 1f })
            {
                sb.Append($"\n  補助{(assistOn ? "あり" : "切")} {(entry > 0f ? $"{entry:0}km/h から" : "止まった所から")} {(wet > 0f ? "濡れ" : "乾き")}:");
                var res = new (bool spun, float maxAngle, float meanSpeed)[2];
                float[] losses = { 0f, 0.35f };
                for (int k = 0; k < 2; k++)
                {
                    float loss = losses[k];
                    TearDown(); SetUp(); UseCatalogCar("kaze200t");
                    car.trackWetness = wet;
                    SetSpinLoss(loss, 1.5f, 4f);
                    ControlProfile profile = ControlProfile.Keyboard();
                    if (!assistOn) { profile.driftStart = false; profile.launchTraction = 0f; }
                    float maxKappa = 0f, over = 0f;
                    DriftResult r = Drive(profile, entry, 1, 6f, (t, seen) =>
                    {
                        float kappa = Mathf.Max(car.Wheels[2].slipRatio, car.Wheels[3].slipRatio);
                        maxKappa = Mathf.Max(maxKappa, kappa);
                        if (kappa > 1.5f) over += Dt;
                        return new RawInput { steer = 1f, throttle = 1f };
                    });
                    if (loss <= 0f && maxKappa > 1.5f) crossed = true;
                    res[k] = (r.spun, r.maxAngle, r.meanSpeed);
                    sb.Append($"  [落とし{loss:0.00}: {(r.spun ? "スピン" : "スピンなし")} 最大{r.maxAngle:0}° 後半の平均{r.meanAngle:0}°・{r.meanSpeed:0}km/h" +
                              $" 回った角度{r.totalYaw:0}° スリップ率の最大{maxKappa:0.0}（1.5 超え {over:0.0}秒）]");
                }
                if (assistOn)
                {
                    string where = $"発進の空転抑制あり {entry}km/h 濡れ{wet}";
                    Assert.AreEqual(res[0].spun, res[1].spun, $"{where}: スピンするかが変わった");
                    Assert.AreEqual(res[0].maxAngle, res[1].maxAngle, 1f, $"{where}: いちばん大きい角度が変わった");
                    Assert.AreEqual(res[0].meanSpeed, res[1].meanSpeed, 1f, $"{where}: 速さが変わった");
                }
            }
            // 走ってきて遅いコーナーに入った場面: ゲームでは、いちど 11km/h より遅くならないと「発進の空転抑制」は効かない
            // （DriveAssist の launching）。テストの車は止まった所から始めたことになるので、抑制を 0 にしてそろえる。
            // ユーザーの Oboro GT（ユーザーのパーツ）と Kaze 200T で、ゲームのドリフト補助 入 / 切（きっかけ補助だけ）、15・20・25km/h（数値を残すだけ）
            foreach (string id in new[] { "oboro_user", "kaze200t" })
            foreach (bool assistOn in new[] { true, false })
            foreach (float entry in new[] { 15f, 20f, 25f })
            {
                sb.Append($"\n  {CarLabel(id)} 走ってきた所から ドリフト補助{(assistOn ? "入" : "切")} {entry:0}km/h 乾き:");
                foreach (float loss in new[] { 0f, 0.35f })
                {
                    TearDown(); SetUp(); UseCatalogCar(id);
                    SetSpinLoss(loss, 1.5f, 4f);
                    ControlProfile profile = ControlProfile.Keyboard();
                    profile.driftStart = assistOn;
                    profile.launchTraction = 0f;
                    float maxKappa = 0f, over = 0f;
                    DriftResult r = Drive(profile, entry, 1, 6f, (t, seen) =>
                    {
                        float kappa = Mathf.Max(car.Wheels[2].slipRatio, car.Wheels[3].slipRatio);
                        maxKappa = Mathf.Max(maxKappa, kappa);
                        if (kappa > 1.5f) over += Dt;
                        return new RawInput { steer = 1f, throttle = 1f };
                    });
                    sb.Append($"  [落とし{loss:0.00}: {(r.spun ? "スピン" : "スピンなし")} 最大{r.maxAngle:0}° 後半の平均{r.meanAngle:0}°・{r.meanSpeed:0}km/h" +
                              $" 回った角度{r.totalYaw:0}° スリップ率の最大{maxKappa:0.0}（1.5 超え {over:0.0}秒）]");
                }
            }
            Report("大きな空転で力を落とす変更と、低速で → と ↑ を押しっぱなしの円（6 秒）:" + sb);
            Assert.IsTrue(crossed, "どの場面でもスリップ率が 1.5 に届かない（比べる意味がない）");
        }

        /// <summary>
        /// 車種ごとの基本の確かめ: 加速・ブレーキ・曲がる力と、キーボード操作でスピンしないか。
        /// 全部のテストを車種の数だけ回すと時間がかかりすぎるので、要点だけ。
        /// </summary>
        string CarBattery(CarModel model, out bool spun, out float accel, out float braking, out float lateralG)
        {
            var log = new StringBuilder();
            TearDown(); SetUp(); UseCar(model.create);
            float power = Mocer.Garage.CarStats.PeakPower(spec, out float atRpm);
            accel = ZeroTo100();
            TearDown(); SetUp(); UseCar(model.create);
            BrakeFrom100(true, 0f, out braking, out _, out _);
            TearDown(); SetUp(); UseCar(model.create);
            lateralG = MeasureMaxLateralG();
            log.Append($"{model.name}（{spec.drivetrain.LayoutName}・{power:0}PS/{atRpm:0}rpm・{spec.body.mass:0}kg）: 0-100 {accel:0.00}s 制動 {braking:0.0}m 横G {lateralG:0.00}");

            bool anySpin = false;
            void Check(string name, float kmh, int gear, float seconds, System.Func<float, float, RawInput> inputs)
            {
                TearDown(); SetUp(); UseCar(model.create);
                DriftResult r = Drive(ControlProfile.Keyboard(), kmh, gear, seconds, inputs);
                log.Append($"\n    {name}: {(r.spun ? "スピン" : $"最大{r.maxAngle:0}° 後半平均{r.meanAngle:0}°")}");
                if (r.spun) { anySpin = true; log.Append(r.log.Replace("\n", "\n      ")); }
            }
            Check("50km/hで→+↑", 50f, 2, 10f, (t, seen) => new RawInput { steer = 1f, throttle = 1f });
            Check("サイドブレーキ→押しっぱなし", 80f, 2, 10f, (t, seen) => HeldDriftRight(t));
            Check("停止から→+↑", 0f, 1, 8f, (t, seen) => new RawInput { steer = 1f, throttle = 1f });
            Check("120km/hでブレーキ後に→", 120f, 4, 7f, (t, seen) => new RawInput { steer = t > 1f ? 1f : 0f, brake = 1f });
            Check("100km/hで→のみ", 100f, 3, 5f, (t, seen) => new RawInput { steer = 1f });
            Check("曲がっている途中でブレーキ", 80f, 3, 6f, (t, seen) => new RawInput { steer = 1f, throttle = t < 2f ? 1f : 0f, brake = t >= 2f ? 1f : 0f });
            spun = anySpin;
            return log.ToString();
        }

        [Test]
        public void 車種_どの車も現実的な性能で_キーボード操作でスピンしない()
        {
            var log = new StringBuilder("車種ごとの性能とキーボード操作:");
            var failures = new System.Collections.Generic.List<string>();
            foreach (CarModel model in CarCatalog.Models)
            {
                if (model.id == CarCatalog.StarterId) continue; // Kaze 200T はほかのテストで確かめている
                log.Append("\n  " + CarBattery(model, out bool spun, out float accel, out float braking, out float g));
                if (spun) failures.Add(model.name + " スピン");
                if (accel < 4f || accel > 11f) failures.Add($"{model.name} 0-100 {accel:0.0}s");
                if (braking < 28f || braking > 45f) failures.Add($"{model.name} 制動 {braking:0.0}m");
                if (g < 0.8f || g > 1.15f) failures.Add($"{model.name} 横G {g:0.00}");
            }
            Report(log.ToString());
            Assert.IsEmpty(failures, string.Join(", ", failures));
        }

        [Test]
        public void 車種_ドリフトのしやすさと_4WDのサイドブレーキターン()
        {
            var log = new StringBuilder("車種ごとのドリフトのしやすさ（キーボード）:");
            foreach (CarModel model in CarCatalog.Models)
            {
                if (model.id == CarCatalog.StarterId) continue;
                string text = MeasureDriftFeel(() => UseCar(model.create), out int s, out int n, out int k, out int w);
                log.Append($"\n  {model.name}: スピン{s} 始まらない{n} 続かない{k} 切り返せない{w}{text.Replace("\n", "\n  ")}");
            }
            // 4WD: サイドブレーキで後輪を止めて向きを変えられるか（前後をつなぐカップリングが邪魔しないか）
            TearDown(); SetUp(); UseCar(CarSpecFactory.CreateAWDSedan);
            LaunchAt(60f, 2, autoShift: true);
            float maxAngle = 0f;
            for (float t = 0f; t < 2f; t += Dt)
            {
                Step(new DriverCommand { steer = 0.5f, handbrake = t < 0.6f ? 1f : 0f });
                maxAngle = Mathf.Max(maxAngle, Mathf.Abs(DriftAngle()));
            }
            log.Append($"\n  Ikazuchi 4WD サイドブレーキターン（60km/hで0.6秒）: 最大{maxAngle:0}°");
            Report(log.ToString());
            Assert.Greater(maxAngle, 25f, "4WDでもサイドブレーキで向きを変えられる");
        }

        [Test]
        public void チューン_フルパワーやドリフト仕様でもキーボード操作でスピンしない()
        {
            var setups = new (string name, string tire, string[] parts)[]
            {
                ("パワーだけ（エンジン・タービンLv3、タイヤはノーマル）", "sport", new[] { "engine3", "turbo3" }),
                ("ドリフト仕様（パワー＋切れ角・2way・ドリフトタイヤ）", "drift", new[] { "engine3", "turbo3", "steer2", "lsd2", "weight2", "susp1" }),
                ("グリップ仕様（フルチューン＋セミスリック）", "semislick", new[] { "engine3", "turbo3", "weight3", "susp2", "brake2", "aero2", "lsd1" })
            };
            var log = new StringBuilder();
            var spun = new System.Collections.Generic.List<string>();
            foreach (var setup in setups)
            {
                void Check(string name, float kmh, int gear, float seconds, System.Func<float, float, RawInput> inputs)
                {
                    TearDown(); SetUp(); RebuildCar(setup.tire, setup.parts);
                    DriftResult r = Drive(ControlProfile.Keyboard(), kmh, gear, seconds, inputs);
                    log.Append($"\n  {setup.name} {name}: {(r.spun ? "スピン" : $"最大{r.maxAngle:0}° 後半平均{r.meanAngle:0}°")}");
                    if (r.spun) spun.Add(setup.name + " " + name);
                }
                Check("50km/hで→+↑", 50f, 2, 10f, (t, seen) => new RawInput { steer = 1f, throttle = 1f });
                Check("サイドブレーキ→押しっぱなし", 80f, 2, 10f, (t, seen) => HeldDriftRight(t));
                Check("停止から→+↑", 0f, 1, 8f, (t, seen) => new RawInput { steer = 1f, throttle = 1f });
                Check("120km/hでブレーキ後に→", 120f, 4, 7f, (t, seen) => new RawInput { steer = t > 1f ? 1f : 0f, brake = 1f });
            }
            Report("チューンした車のキーボード操作:" + log);
            Assert.IsEmpty(spun, "スピンした条件: " + string.Join(", ", spun));
        }

        [Test]
        public void タイヤ購入_お金があれば新品になり_足りなければ買えない()
        {
            car.simulateTires = true;
            for (int i = 0; i < 4; i++) car.tires[i] = new TireState { wear = 0.7f, temperature = 90f };
            var rich = new Mocer.Save.PlayerProfile { money = 20000 };
            Assert.IsTrue(Mocer.Save.TireShop.TryBuy(car, rich));
            Assert.AreEqual(20000 - Mocer.Garage.PartCatalog.FindTire(rich.tireCompound).price, rich.money);
            Assert.AreEqual(0f, car.tires[2].wear, "新品になる");
            Assert.AreEqual(4, rich.tires.Count, "セーブデータにもタイヤの状態が書かれる");

            for (int i = 0; i < 4; i++) car.tires[i] = new TireState { wear = 0.7f, temperature = 90f };
            var poor = new Mocer.Save.PlayerProfile { money = 10000 };
            Assert.IsFalse(Mocer.Save.TireShop.TryBuy(car, poor));
            Assert.AreEqual(10000, poor.money, "お金は減らない");
            Assert.AreEqual(0.7f, car.tires[2].wear, 1e-5f, "タイヤも変わらない");
        }

        [Test]
        public void ドリフト採点_キーボードで振り出して押しっぱなしのドリフトで点が入る()
        {
            // サイドブレーキで振り出して→と↑を15秒押しっぱなし（テスト広場と同じ平らな地面）
            var scorer = new DriftScorer();
            long banked = 0;
            DriftResult r = Drive(ControlProfile.Keyboard(), 80f, 2, 15f, (t, seen) =>
            {
                DriftEvent e = scorer.Update(Dt, car.BodySlipAngleDeg, car.SpeedKmh, false, false);
                if (e == DriftEvent.ChainBanked) banked++;
                return HeldDriftRight(t);
            });
            scorer.Finish();
            Report($"ドリフト採点: 15秒の押しっぱなしドリフトで {scorer.Total:N0}点（最大の連続 {scorer.BestChain:N0}点、途中で確定{banked}回） 平均角{r.meanAngle:0}° 平均速度{r.meanSpeed:0}km/h");
            Assert.Greater(scorer.Total, 10000, "しっかり点が入る");
        }

        [Test]
        public void 消耗_新品に交換すると元に戻る()
        {
            car.simulateTires = true;
            for (int i = 0; i < 4; i++) car.tires[i] = new TireState { wear = 0.9f, temperature = 120f };
            car.FitNewTires();
            foreach (TireState t in car.tires)
            {
                Assert.AreEqual(0f, t.wear);
                Assert.AreEqual(car.startTireTemperature, t.temperature);
            }
        }

        [Test]
        public void ゲームパッド_スティックとアクセルを保ってドリフトを維持できる()
        {
            // サイドブレーキで振り出したあと、スティックを少し倒したまま、アクセルを8割で保つ
            DriftResult r = Drive(ControlProfile.Gamepad(), 80f, 2, 12f, (t, seen) =>
            {
                if (t < 0.5f) return new RawInput { steer = 1f, handbrake = t > 0.25f ? 1f : 0f };
                return new RawInput { steer = 0.6f, throttle = 0.8f };
            });
            Report("ゲームパッド スティック0.6+アクセル0.8を保持: " + Summary(r) + r.log);
            Assert.IsFalse(r.spun);
            Assert.Greater(r.longest, 6f, "ドリフトが6秒以上続く");
            Assert.That(r.meanAngle, Is.InRange(20f, 45f), "ドリフト角");
        }

        [Test]
        public void ゲームパッド_高速でスティックを倒しきってもスピンしない()
        {
            DriftResult r = Drive(ControlProfile.Gamepad(), 100f, 3, 4f, (t, seen) => new RawInput { steer = 1f });
            Report("ゲームパッド 100km/hでスティック全倒し: " + Summary(r) + r.log);
            Assert.IsFalse(r.spun);
        }
    }
}
