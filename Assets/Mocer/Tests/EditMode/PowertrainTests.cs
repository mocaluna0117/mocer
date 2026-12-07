using NUnit.Framework;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>
    /// 駆動系（エンジン・クラッチ・デフ・ブレーキ）の計算テスト。
    /// 車体は使わず、車輪4つに荷重と路面速度を直接与えて確かめる。
    /// </summary>
    public class PowertrainTests
    {
        const float Dt = 0.01f;
        const int Substeps = 8;

        CarSpec spec;
        Powertrain powertrain;
        WheelState[] wheels;

        [SetUp]
        public void SetUp()
        {
            spec = CarSpecFactory.CreateFRTurboCoupe();
            powertrain = new Powertrain(spec) { AutoShift = false };
            SetUpWheels();
        }

        void SetUpWheels()
        {
            wheels = new WheelState[4];
            for (int i = 0; i < 4; i++)
            {
                AxleSpec axle = i < 2 ? spec.front : spec.rear;
                wheels[i] = new WheelState
                {
                    radius = axle.wheelRadius,
                    inertia = axle.wheelInertia,
                    tire = axle.tire,
                    driven = i >= 2,
                    steered = i < 2,
                    conditions = TireConditions.Ideal(axle.tire),
                    grounded = false,
                    load = 0f
                };
            }
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(spec);
        }

        void Run(float seconds, float throttle, float clutch = 0f, float handbrake = 0f)
        {
            int steps = Mathf.RoundToInt(seconds / Dt);
            for (int i = 0; i < steps; i++)
                powertrain.Simulate(wheels, throttle, clutch, handbrake, Dt, Substeps);
        }

        void GroundRear(float load, float groundSpeed)
        {
            for (int i = 2; i < 4; i++)
            {
                wheels[i].grounded = true;
                wheels[i].load = load;
                wheels[i].vLong = groundSpeed;
                wheels[i].vLat = 0f;
            }
        }

        [Test]
        public void ニュートラルでアクセルを離すとアイドリングで安定する()
        {
            powertrain.SetGearImmediate(0);
            Run(3f, 0f);
            Assert.That(powertrain.EngineRpm, Is.InRange(spec.engine.idleRpm - 150f, spec.engine.idleRpm + 100f));
        }

        [Test]
        public void 空ぶかししてもレブリミットを大きく超えない()
        {
            powertrain.SetGearImmediate(0);
            float max = 0f;
            for (int i = 0; i < 300; i++)
            {
                powertrain.Simulate(wheels, 1f, 0f, 0f, Dt, Substeps);
                max = Mathf.Max(max, powertrain.EngineRpm);
            }
            Assert.Less(max, spec.engine.redlineRpm + 250f);
            Assert.Greater(powertrain.EngineRpm, spec.engine.redlineRpm - 600f, "リミット付近を維持する");
        }

        [Test]
        public void クラッチがつながるとエンジンと駆動輪の回転が一致する()
        {
            // 後輪を浮かせた状態（ジャッキアップ）で1速全開
            powertrain.SetGearImmediate(1);
            Run(2f, 1f);
            float ratio = powertrain.TotalRatio(1);
            float carrier = 0.5f * (wheels[2].omega + wheels[3].omega);
            Assert.AreEqual(powertrain.EngineOmega, carrier * ratio, powertrain.EngineOmega * 0.01f);
            Assert.Greater(carrier, 10f, "車輪が回っている");
        }

        /// <summary>
        /// 後輪を浮かせて、回転の上限まで回したエンジンを 1 速につなぐ（クラッチは滑っていて、伝えるトルクは上限で決まる）。
        /// 1 ステップのあとの後輪の回転の速さを返す。efficiency は駆動系の伝達効率（0 なら駆動方式の標準）。
        /// </summary>
        float WheelSpeedAfterDump(float efficiency)
        {
            spec.drivetrain.efficiency = efficiency;
            powertrain = new Powertrain(spec) { AutoShift = false };
            for (int i = 0; i < 4; i++) wheels[i].omega = 0f;
            powertrain.SetGearImmediate(0);
            Run(1f, 1f);
            powertrain.SetGearImmediate(1);
            powertrain.Simulate(wheels, 1f, 0f, 0f, Dt, Substeps);
            return 0.5f * (wheels[2].omega + wheels[3].omega);
        }

        [Test]
        public void 駆動ロスの分だけ_駆動輪に届く力が減る()
        {
            Assert.AreEqual(DrivetrainSpec.TwoWheelDriveEfficiency, spec.drivetrain.Efficiency, 1e-6f, "後輪駆動の標準は 2 輪駆動の値");
            float lossless = WheelSpeedAfterDump(1f);
            float withLoss = WheelSpeedAfterDump(0f);
            Assert.Greater(lossless, 5f, "クラッチから後輪へ力が届いている");
            Assert.AreEqual(DrivetrainSpec.TwoWheelDriveEfficiency, withLoss / lossless, 0.01f,
                "クラッチが同じトルクを伝えても、後輪に届くのは 87%");
        }

        [Test]
        public void 駆動ロスがあっても_エンジンブレーキの強さは変わらない()
        {
            // 後輪を浮かせて、アイドリングのエンジンを、速く回っている後輪に 3 速でつなぐ（アクセルは離したまま）。
            // 後輪がエンジンを回す向き（エンジンブレーキ）だけなので、駆動ロスがあっても無くても同じになるはず
            float[] after = new float[2];
            float[] efficiencies = { 1f, 0f };
            for (int k = 0; k < 2; k++)
            {
                spec.drivetrain.efficiency = efficiencies[k];
                powertrain = new Powertrain(spec) { AutoShift = false };
                powertrain.SetGearImmediate(3);
                for (int i = 0; i < 4; i++) wheels[i].omega = 0f;
                for (int i = 2; i < 4; i++) wheels[i].omega = 120f;
                Run(0.5f, 0f);
                after[k] = 0.5f * (wheels[2].omega + wheels[3].omega);
            }
            Assert.Less(after[0], 120f - 5f, "エンジンブレーキで後輪の回転が落ちる");
            Assert.AreEqual(after[0], after[1], 0.5f, "エンジンブレーキは駆動ロスで弱くならない");
        }

        /// <summary>
        /// 1 速に入れたまま、アクセル全開で 1.5 秒待ち、最後の 0.5 秒のいちばん高い回転・低い回転を返す。
        /// 後輪は接地させ、路面の速さ groundSpeed で転がしておく（0 なら止まっている）。
        /// </summary>
        (float max, float min) RevWhileWaiting(float launchRpm, float clutch, float handbrake, float groundSpeed)
        {
            spec.engine.launchControlRpm = launchRpm;
            powertrain = new Powertrain(spec) { AutoShift = false };
            powertrain.SetGearImmediate(1);
            GroundRear(3000f, groundSpeed);
            float max = 0f, min = 99999f;
            for (int i = 0; i < 150; i++)
            {
                for (int k = 2; k < 4; k++) wheels[k].omega = groundSpeed / wheels[k].radius; // 車輪は路面と同じ速さで転がっている
                powertrain.Simulate(wheels, 1f, clutch, handbrake, Dt, Substeps);
                if (i >= 100) { max = Mathf.Max(max, powertrain.EngineRpm); min = Mathf.Min(min, powertrain.EngineRpm); }
            }
            return (max, min);
        }

        [Test]
        public void ローンチコントロールは_止まってクラッチを切っている間だけ_発進の回転で止める()
        {
            float redline = spec.engine.redlineRpm;
            // サイドブレーキ（クラッチが自動で切れる）＋ アクセル全開で待つ
            var held = RevWhileWaiting(4000f, 0f, 1f, 0f);
            Assert.IsTrue(powertrain.LaunchControlActive, "止まってサイドブレーキを引いている間は効いている");
            Assert.Less(held.max, 4000f + 250f, "発進の回転を大きく超えない");
            Assert.Greater(held.min, 4000f - 500f, "発進の回転の近くを保つ");

            // クラッチペダルで切っても同じ
            var pedal = RevWhileWaiting(4000f, 1f, 0f, 0f);
            Assert.Less(pedal.max, 4000f + 250f, "クラッチペダルで切っても効く");

            // 使わない（0）なら、これまでどおり回転の上限まで回る
            var unused = RevWhileWaiting(0f, 0f, 1f, 0f);
            Assert.IsFalse(powertrain.LaunchControlActive);
            Assert.Greater(unused.max, redline - 200f, "使わなければ、回転の上限まで回る");

            // 走っている最中（約 54km/h）のサイドブレーキでは効かない（ドリフトの手応えを変えない）
            var moving = RevWhileWaiting(4000f, 0f, 1f, 15f);
            Assert.IsFalse(powertrain.LaunchControlActive, "走っている最中は効かない");
            Assert.Greater(moving.max, redline - 200f, "走っている最中は、回転の上限まで回る");

            // 回転の上限より高く決めてあっても、ふだんの上限で止まる（使わない扱い）
            var tooHigh = RevWhileWaiting(redline + 500f, 0f, 1f, 0f);
            Assert.IsFalse(powertrain.LaunchControlActive);
            Assert.Less(tooHigh.max, redline + 250f);
        }

        [Test]
        public void ローンチコントロールは_クラッチをつないだら外れて_回転の上限まで回る()
        {
            // 後輪を浮かせて（ジャッキアップ）、サイドブレーキ＋全開で 4000rpm で待ち、サイドブレーキを離す
            spec.engine.launchControlRpm = 4000f;
            powertrain = new Powertrain(spec) { AutoShift = false };
            powertrain.SetGearImmediate(1);
            Run(1f, 1f, 0f, 1f);
            Assert.IsTrue(powertrain.LaunchControlActive);
            Assert.Less(powertrain.EngineRpm, 4000f + 250f);
            Run(2f, 1f);
            Assert.IsFalse(powertrain.LaunchControlActive, "クラッチがつながったら外れる");
            Assert.Greater(powertrain.EngineRpm, spec.engine.redlineRpm - 600f, "つないだあとは、ふだんの上限まで回る");
        }

        [Test]
        public void 四輪駆動の標準の駆動ロスは二輪駆動より大きい()
        {
            CarSpec awd = CarSpecFactory.CreateAWDSedan();
            try
            {
                Assert.AreEqual(DriveLayout.AllWheelDrive, awd.drivetrain.layout);
                Assert.AreEqual(DrivetrainSpec.AllWheelDriveEfficiency, awd.drivetrain.Efficiency, 1e-6f);
                Assert.Less(awd.drivetrain.Efficiency, spec.drivetrain.Efficiency);
            }
            finally { Object.DestroyImmediate(awd); }
        }

        [Test]
        public void クラッチを切ると駆動輪に力が伝わらない()
        {
            powertrain.SetGearImmediate(1);
            Run(1f, 1f, clutch: 1f);
            Assert.AreEqual(0f, wheels[2].omega, 0.01f);
            Assert.AreEqual(0f, wheels[3].omega, 0.01f);
        }

        [Test]
        public void オープンデフは片輪が浮くとそちらだけ空転する()
        {
            spec.differential.type = DifferentialType.Open;
            powertrain.SetGearImmediate(1);
            // 左後輪だけ接地して止まっている。右後輪は浮いている
            wheels[2].grounded = true; wheels[2].load = 3000f; wheels[2].vLong = 0f;
            Run(1.5f, 0.5f);
            Assert.Greater(wheels[3].omega, wheels[2].omega + 5f);
        }

        [Test]
        public void 直結デフは左右が同じ速さで回る()
        {
            spec.differential.type = DifferentialType.Locked;
            powertrain.SetGearImmediate(1);
            wheels[2].grounded = true; wheels[2].load = 3000f; wheels[2].vLong = 0f;
            Run(1.5f, 0.5f);
            Assert.AreEqual(wheels[2].omega, wheels[3].omega, 0.05f);
        }

        [Test]
        public void LSDはオープンデフより接地している側に力を伝える()
        {
            wheels[2].grounded = true; wheels[2].load = 3000f; wheels[2].vLong = 0f;

            spec.differential.type = DifferentialType.Open;
            powertrain.SetGearImmediate(1);
            Run(1f, 0.6f);
            float openForce = wheels[2].fx;

            SetUp();
            wheels[2].grounded = true; wheels[2].load = 3000f; wheels[2].vLong = 0f;
            spec.differential.type = DifferentialType.LimitedSlip;
            powertrain.SetGearImmediate(1);
            Run(1f, 0.6f);
            float lsdForce = wheels[2].fx;

            Assert.Greater(lsdForce, openForce + 100f);
        }

        [Test]
        public void ブレーキは回転を止めるが逆回転はさせない()
        {
            powertrain.SetGearImmediate(0);
            wheels[0].omega = 80f; // 浮いた前輪を回しておく
            wheels[0].brakeTorque = 1500f;
            Run(0.5f, 0f);
            Assert.AreEqual(0f, wheels[0].omega, 1e-3f);
        }

        [Test]
        public void 発進時の駆動力はタイヤの限界を超えない()
        {
            powertrain.SetGearImmediate(1);
            float load = 3200f;
            GroundRear(load, 0f);
            float maxForce = 0f;
            for (int i = 0; i < 200; i++)
            {
                powertrain.Simulate(wheels, 1f, 0f, 0f, Dt, Substeps);
                maxForce = Mathf.Max(maxForce, wheels[2].fx);
            }
            float limit = spec.rear.tire.peakFrictionLong * load * 1.16f; // 荷重感度による上振れを含めた上限
            Assert.Greater(maxForce, load * 0.5f, "しっかり駆動力が出ている");
            Assert.Less(maxForce, limit);
        }

        [Test]
        public void 止まっている路面で全開にするとホイールスピンする()
        {
            powertrain.SetGearImmediate(1);
            GroundRear(3200f, 0f);
            Run(2f, 1f);
            Assert.Greater(wheels[2].slipRatio, 0.5f);
            Assert.Greater(powertrain.EngineRpm, 3000f);
        }

        [Test]
        public void 走行中にブレーキを強く踏むとロックする()
        {
            powertrain.SetGearImmediate(0);
            for (int i = 0; i < 4; i++)
            {
                wheels[i].grounded = true;
                wheels[i].load = 3300f;
                wheels[i].vLong = 30f;
                wheels[i].omega = 30f / wheels[i].radius; // 路面と同じ速さで転がっている
                wheels[i].brakeTorque = 2500f;            // タイヤの限界(約1150N·m)を大きく超えるブレーキ
            }
            Run(0.5f, 0f);
            Assert.AreEqual(0f, wheels[0].omega, 0.5f, "ロックして回転が止まる");
            Assert.Less(wheels[0].fx, -2500f, "滑りながらも減速する力は出ている");
        }

        [Test]
        public void 弱いブレーキならロックせず_ブレーキトルクに見合った力が出る()
        {
            powertrain.SetGearImmediate(0);
            const float torque = 600f;
            for (int i = 0; i < 4; i++)
            {
                wheels[i].grounded = true;
                wheels[i].load = 3300f;
                wheels[i].vLong = 30f;
                wheels[i].omega = 30f / wheels[i].radius;
                wheels[i].brakeTorque = torque;
            }
            Run(0.5f, 0f);
            Assert.Greater(wheels[0].omega, 80f, "回り続けている");
            float rolling = wheels[0].tire.rollingResistance * wheels[0].load;
            float expected = -(torque / wheels[0].radius + rolling);
            Assert.AreEqual(expected, wheels[0].fx, Mathf.Abs(expected) * 0.03f);
        }

        [Test]
        public void ターボは踏んでから遅れて効き_かかりきるとトルクカーブどおりになる()
        {
            const float rpm = 4000f;
            float omega = rpm * Mathf.PI * 2f / 60f;
            float curve = spec.engine.torqueCurve.Evaluate(rpm);

            powertrain.SetEngineRpm(rpm);
            powertrain.SetBoost(0f);
            float offBoost = powertrain.ComputeEngineTorque(omega, 1f);
            Assert.Less(offBoost, curve * 0.75f, "ブーストがかかる前はトルクが小さい");

            // 回転数を保ったままアクセルを踏み続ける
            float timeTo90 = -1f;
            for (int i = 0; i < 300; i++)
            {
                powertrain.UpdateBoost(1f, Dt);
                if (timeTo90 < 0f && powertrain.Boost >= 0.9f) timeTo90 = (i + 1) * Dt;
            }
            Assert.That(timeTo90, Is.InRange(0.4f, 1.6f), "9割までかかる時間（ターボラグ）");
            Assert.AreEqual(curve, powertrain.ComputeEngineTorque(omega, 1f), curve * 0.02f, "かかりきったらカーブどおり");

            // アクセルを戻すとブーストは抜ける
            for (int i = 0; i < 300; i++) powertrain.UpdateBoost(0f, Dt);
            Assert.Less(powertrain.Boost, 0.05f);
        }

        [Test]
        public void ターボ無しのエンジンは遅れなくトルクが出る()
        {
            spec.engine.turbo = false;
            const float rpm = 4000f;
            float omega = rpm * Mathf.PI * 2f / 60f;
            powertrain.SetEngineRpm(rpm);
            float torque = powertrain.ComputeEngineTorque(omega, 1f);
            Assert.AreEqual(spec.engine.torqueCurve.Evaluate(rpm), torque, 1f);
        }

        [Test]
        public void 横力は緩和長ぶん転がるまで遅れて立ち上がる()
        {
            WheelState w = wheels[0];
            w.grounded = true; w.load = 3500f; w.vLong = 20f; w.vLat = 1f;
            w.omega = w.vLong / w.radius;
            float target = w.vLat / w.vLong;

            w.UpdateLateralLag(Dt);
            Assert.Less(w.lagTanAlpha, target * 0.6f, "1ステップ(0.2m)では追いつかない");
            for (int i = 0; i < 20; i++) w.UpdateLateralLag(Dt);
            Assert.AreEqual(target, w.lagTanAlpha, target * 0.02f, "4m転がれば追いつく");

            // 同じ距離なら、速度が違っても同じだけ追いつく（時間ではなく距離で決まる）
            var fast = new WheelState { grounded = true, load = 3500f, vLong = 40f, vLat = 2f, tire = w.tire, radius = w.radius };
            var slow = new WheelState { grounded = true, load = 3500f, vLong = 20f, vLat = 1f, tire = w.tire, radius = w.radius };
            fast.UpdateLateralLag(Dt);                         // 0.4m
            slow.UpdateLateralLag(Dt); slow.UpdateLateralLag(Dt); // 0.2m × 2
            Assert.AreEqual(slow.lagTanAlpha, fast.lagTanAlpha, 0.002f);
        }

        [Test]
        public void ATモードは回転が上がるとシフトアップする()
        {
            powertrain.AutoShift = true;
            powertrain.SetGearImmediate(1);
            // 後輪が路面と同じ速さで転がっている状態を作り、路面を加速させていく
            float speed = 5f;
            for (int i = 0; i < 600; i++)
            {
                speed += 0.08f;
                for (int w = 2; w < 4; w++)
                {
                    wheels[w].grounded = true;
                    wheels[w].load = 3200f;
                    wheels[w].vLong = speed;
                    wheels[w].omega = speed / wheels[w].radius;
                }
                powertrain.Simulate(wheels, 0.5f, 0f, 0f, Dt, Substeps);
            }
            Assert.GreaterOrEqual(powertrain.Gear, 3, $"53m/s(約190km/h)なら3速以上のはず");
        }

        // ---- アクセルの効き方（2026-12-07 の試し） ----

        [Test]
        public void アクセルの効き方0なら_踏み量そのまま()
        {
            spec.engine.throttleProgression = 0f;
            foreach (float rpm in new[] { 1000f, 3000f, 6000f })
            foreach (float a in new[] { 0f, 0.25f, 0.5f, 0.75f, 1f })
                Assert.AreEqual(a, powertrain.EffectiveThrottle(a, rpm), 0f, $"{rpm}rpm 踏み量{a}");
        }

        [Test]
        public void アクセルの効き方1なら_低い回転では浅く踏んでも力が出て_高い回転では踏み量に近い()
        {
            spec.engine.throttleProgression = 1f;
            float idle = spec.engine.idleRpm, redline = spec.engine.redlineRpm;
            // アイドリングでは k = 3: アクセル半分で 1 − 0.5³ = 0.875
            Assert.AreEqual(0.875f, powertrain.EffectiveThrottle(0.5f, idle), 1e-4f);
            // 回転の上限では比例（踏み量そのまま）
            Assert.AreEqual(0.5f, powertrain.EffectiveThrottle(0.5f, redline), 1e-4f);
            // 全開と、離したときは変わらない（全開の力・エンジンブレーキは同じ）
            Assert.AreEqual(1f, powertrain.EffectiveThrottle(1f, 2000f));
            Assert.AreEqual(0f, powertrain.EffectiveThrottle(0f, 2000f));
            // 踏むほど、回転が低いほど大きい
            Assert.Less(powertrain.EffectiveThrottle(0.25f, 2000f), powertrain.EffectiveThrottle(0.5f, 2000f));
            Assert.Greater(powertrain.EffectiveThrottle(0.5f, 2000f), powertrain.EffectiveThrottle(0.5f, 5000f));
        }

        /// <summary>後輪を、滑らずに路面の速さ kmh で転がっている状態にして、1 ステップ進める（アクセルは離している）。</summary>
        void RollAt(float kmh, int gear)
        {
            powertrain.SetGearImmediate(gear);
            float v = kmh / 3.6f;
            for (int i = 2; i < 4; i++)
            {
                wheels[i].vLong = v;
                wheels[i].omega = v / wheels[i].radius;
            }
            powertrain.Simulate(wheels, 0f, 0f, 0f, Dt, Substeps);
        }

        /// <summary>
        /// AT で Q を押したとき、下げると回転の上限を超える速さなら受け付けない（本物の AT の手動モードと同じ。ユーザーの決定、2026-12-07）。
        /// MT はこれまでどおり受け付ける。境目は「そのギアで上限まで回したときの速さ」。
        /// </summary>
        [Test]
        public void ATでは回りすぎるシフトダウンを受け付けず_MTでは受け付ける()
        {
            powertrain = new Powertrain(spec) { AutoShift = true };
            RollAt(100f, 3);
            float limit2 = powertrain.RedlineSpeedKmh(2);
            Assert.That(limit2, Is.InRange(60f, 160f), "2 速の上限の速さ");

            RollAt(limit2 + 3f, 3);
            Assert.Greater(powertrain.RoadRpm(2), spec.engine.redlineRpm, "上限の速さより速いと、2 速では回りすぎる");
            Assert.AreEqual(DownshiftResult.OverRev, powertrain.ShiftDown(), "AT: 回りすぎるので受け付けない");
            Assert.AreEqual(3, powertrain.TargetGear, "3 速のまま");

            RollAt(limit2 - 3f, 3);
            Assert.AreEqual(DownshiftResult.Shifted, powertrain.ShiftDown(), "AT: 上限の速さより遅ければ下げる");
            Assert.AreEqual(2, powertrain.TargetGear);
            // 続けて押したとき（変速中）は、入れようとしているギアから数える: 2 速 → 1 速は、この速さでは回りすぎる
            Assert.AreEqual(DownshiftResult.OverRev, powertrain.ShiftDown(), "続けて押しても、1 速は回りすぎるので受け付けない");
            Assert.AreEqual(2, powertrain.TargetGear);

            powertrain = new Powertrain(spec) { AutoShift = false };
            RollAt(limit2 + 3f, 3);
            Assert.AreEqual(DownshiftResult.Shifted, powertrain.ShiftDown(), "MT: 回りすぎる速さでも、これまでどおり下げられる");
            Assert.AreEqual(2, powertrain.TargetGear);
        }

        /// <summary>
        /// ユーザーに伝えた目安（Oboro GT: 3 速 約 150km/h・2 速 約 110km/h・1 速 約 70km/h）と、上限の速さが合っている。
        /// </summary>
        [Test]
        public void OboroGTの_ATでQを受け付ける速さの上限は_伝えた目安どおり()
        {
            Object.DestroyImmediate(spec);
            spec = CarSpecFactory.CreateFRGT();
            SetUpWheels();
            powertrain = new Powertrain(spec) { AutoShift = true };
            RollAt(100f, 4);
            Assert.AreEqual(152f, powertrain.RedlineSpeedKmh(3), 3f);
            Assert.AreEqual(111f, powertrain.RedlineSpeedKmh(2), 3f);
            Assert.AreEqual(71f, powertrain.RedlineSpeedKmh(1), 3f);
        }
    }
}
