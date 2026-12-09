using UnityEngine;

namespace Mocer.Vehicle
{
    /// <summary>
    /// 車の性能データ（CarSpec）の初期値をコードで作る。
    /// エディタのセットアップメニューとテストの両方から使うため、ここに1か所にまとめている。
    /// </summary>
    public static class CarSpecFactory
    {
        /// <summary>
        /// 1台目: 架空のFRターボクーペ「Kaze 200T」。
        /// 2.0Lターボ・約250馬力・後輪駆動という、90年代の国産ドリフト車によくある構成を想定した数値。
        /// </summary>
        public static CarSpec CreateFRTurboCoupe()
        {
            var spec = ScriptableObject.CreateInstance<CarSpec>();
            spec.name = "Kaze200T";
            spec.displayName = "Kaze 200T";

            // ---- 車体 ----
            spec.body = new BodySpec
            {
                mass = 1310f,
                wheelbase = 2.475f,
                frontWeightRatio = 0.54f,
                comHeight = 0.47f,
                inertia = new Vector3(1750f, 1900f, 480f),
                size = new Vector3(1.70f, 1.10f, 4.45f),
                groundClearance = 0.14f,
                visualModel = "Kaze200T" // ユーザーの図から Claude が Blender で作った 3D モデル（2026-12-06）
            };

            // ---- 前輪 ----
            spec.front = new AxleSpec
            {
                track = 1.47f,
                springRate = 38000f,
                damperBump = 2600f,
                damperRebound = 4600f,
                antiRollBar = 14000f,
                bumpTravel = 0.09f,
                droopTravel = 0.10f,
                bumpStopRate = 250000f,
                wheelRadius = 0.316f,
                wheelWidth = 0.215f,
                wheelInertia = 1.1f,
                camberDeg = -1.5f,
                camberGainDegPerM = 12f,
                // 前輪はグリップ重視（カウンターステアがしっかり効くように）
                tire = new TireParams { peakFrictionLat = 1.08f, peakFrictionLong = 1.10f }
            };

            // ---- 後輪 ----
            spec.rear = new AxleSpec
            {
                track = 1.46f,
                springRate = 32000f,
                damperBump = 2300f,
                damperRebound = 4000f,
                antiRollBar = 6000f,
                bumpTravel = 0.09f,
                droopTravel = 0.10f,
                bumpStopRate = 250000f,
                wheelRadius = 0.316f,
                wheelWidth = 0.225f,
                wheelInertia = 1.2f,
                camberDeg = -1.0f,
                camberGainDegPerM = 10f,
                // 後輪は前より少しグリップを落とし、滑ってからも粘る性格にする（ドリフト車の定番）
                tire = new TireParams { peakFrictionLat = 1.00f, peakFrictionLong = 1.05f, slideGripRatio = 0.86f }
            };

            // ---- エンジン（2.0Lターボ。最大トルク約280N·m、最高出力約250馬力/6400rpm） ----
            spec.engine = new EngineSpec
            {
                torqueCurve = LinearCurve(
                    500f, 90f,
                    1000f, 125f,
                    2000f, 175f,
                    3000f, 240f,
                    3600f, 272f,
                    4800f, 280f,
                    6000f, 278f,
                    6400f, 270f,
                    7000f, 238f,
                    7600f, 190f),
                idleRpm = 900f,
                redlineRpm = 7200f,
                inertia = 0.20f,
                frictionBase = 15f,
                frictionPerKrpm = 9f,
                turbo = true,
                boostGain = 0.7f,
                spoolStartRpm = 1800f,
                fullBoostRpm = 3400f,
                turboLag = 0.4f
            };

            // ---- 変速機（5速） ----
            spec.gearbox = new GearboxSpec
            {
                ratios = new[] { 3.321f, 1.902f, 1.308f, 1.000f, 0.759f },
                reverseRatio = 3.382f,
                finalDrive = 4.083f,
                shiftTime = 0.22f,
                clutchMaxTorque = 480f,
                launchRpmStart = 1200f,
                launchRpmFull = 4000f,
                upshiftRpm = 6900f,
                downshiftRpm = 2600f
            };

            // ---- デフ（2way寄りのLSD） ----
            spec.differential = new DifferentialSpec
            {
                type = DifferentialType.LimitedSlip,
                preloadTorque = 80f,
                lockPower = 0.55f,
                lockCoast = 0.40f
            };

            spec.brakes = new BrakeSpec { maxTorque = 5500f, frontBias = 0.64f, handbrakeTorque = 2600f };
            spec.steering = new SteeringSpec { maxAngleDeg = 40f };
            // 市販車＋小さなリアウイング程度の、ひかえめなダウンフォース
            spec.aero = new AeroSpec { dragArea = 0.57f, downforceFront = 0.05f, downforceRear = 0.12f };
            return spec;
        }

        // ---- 2台目以降（M9） -------------------------------------------------------------
        // どれも実在しない架空の車。数値は、同じくらいの大きさ・排気量の国産車によくある値を想定している。

        /// <summary>車体の大きさと重さから、回りにくさ（慣性モーメント）をおおよそ求める（Kaze 200T と同じ割合）。</summary>
        static Vector3 InertiaFor(float mass, Vector3 size, float yawScale = 1f)
        {
            float yaw = 0.77f * mass * (size.z * size.z + size.x * size.x) / 12f * yawScale;
            float roll = 1.07f * mass * (size.x * size.x + size.y * size.y) / 12f;
            return new Vector3(yaw * 0.92f, yaw, roll);
        }

        static AxleSpec Axle(float track, float spring, float damperBump, float damperRebound, float antiRoll,
                             float radius, float width, float inertia, float camber, TireParams tire)
        {
            return new AxleSpec
            {
                track = track, springRate = spring, damperBump = damperBump, damperRebound = damperRebound,
                antiRollBar = antiRoll, bumpTravel = 0.09f, droopTravel = 0.10f, bumpStopRate = 250000f,
                wheelRadius = radius, wheelWidth = width, wheelInertia = inertia, camberDeg = camber,
                camberGainDegPerM = 11f, tire = tire
            };
        }

        /// <summary>FFのホットハッチ「Tsumuji 16V」。1.6L・高回転型・約167馬力・1060kg。安定していて扱いやすい。</summary>
        /// <summary>最初の 6 台の 1 台（FR・約 120 馬力・1040kg にそろえる。MakeStarter）。</summary>
        public static CarSpec CreateFFHatch() => MakeStarter(RawFFHatch(), 1040f, 0.55f);

        /// <summary>CreateFFHatch の、最初の 6 台にそろえる前の形（いまは MakeStarter の材料。2026-12-08 までの性能）。</summary>
        static CarSpec RawFFHatch()
        {
            var spec = ScriptableObject.CreateInstance<CarSpec>();
            spec.name = "Tsumuji16V";
            spec.displayName = "Tsumuji 16V";
            var size = new Vector3(1.69f, 1.36f, 3.95f);
            spec.body = new BodySpec { mass = 1060f, wheelbase = 2.45f, frontWeightRatio = 0.62f, comHeight = 0.48f,
                                       inertia = InertiaFor(1060f, size), size = size, groundClearance = 0.14f, style = BodyStyle.Hatchback,
                                       visualModel = "Tsumuji16V" }; // ユーザーの図（五車種のシート）から Claude が Blender で作った 3D モデル（2026-12-06）
            spec.front = Axle(1.47f, 32000f, 2300f, 4000f, 9000f, 0.30f, 0.195f, 0.9f, -1.5f,
                              new TireParams { peakFrictionLat = 1.05f, peakFrictionLong = 1.08f });
            // 後ろのスタビを強めにして、アクセルを戻したときに少しお尻が回る（FFでも曲がりやすく）
            spec.rear = Axle(1.45f, 26000f, 2000f, 3600f, 12000f, 0.30f, 0.195f, 0.9f, -1.0f,
                             new TireParams { peakFrictionLat = 1.02f, peakFrictionLong = 1.05f, slideGripRatio = 0.86f });
            spec.engine = new EngineSpec
            {
                torqueCurve = LinearCurve(500f, 70f, 1000f, 90f, 2000f, 115f, 3000f, 130f, 4000f, 140f, 5000f, 148f,
                                          6000f, 157f, 7000f, 160f, 7600f, 155f, 8200f, 140f, 8600f, 120f),
                idleRpm = 900f, redlineRpm = 8200f, inertia = 0.13f, frictionBase = 12f, frictionPerKrpm = 7f, turbo = false, boostGain = 0f
            };
            spec.gearbox = new GearboxSpec { ratios = new[] { 3.23f, 2.10f, 1.46f, 1.11f, 0.87f }, reverseRatio = 3.15f, finalDrive = 4.40f,
                                             shiftTime = 0.2f, clutchMaxTorque = 270f, launchRpmStart = 1200f, launchRpmFull = 4200f,
                                             upshiftRpm = 7900f, downshiftRpm = 3000f };
            spec.drivetrain = new DrivetrainSpec
            {
                layout = DriveLayout.FrontWheelDrive,
                // 前輪には、ゆるく効くLSD（ヘリカル式を想定）
                frontDifferential = new DifferentialSpec { type = DifferentialType.LimitedSlip, preloadTorque = 30f, lockPower = 0.25f, lockCoast = 0.05f }
            };
            spec.differential = new DifferentialSpec { type = DifferentialType.Open, preloadTorque = 0f, lockPower = 0f, lockCoast = 0f };
            spec.brakes = new BrakeSpec { maxTorque = 4300f, frontBias = 0.66f, handbrakeTorque = 2000f };
            spec.steering = new SteeringSpec { maxAngleDeg = 38f };
            spec.aero = new AeroSpec { dragArea = 0.62f, downforceFront = 0.02f, downforceRear = 0.04f };
            return spec;
        }

        /// <summary>FRの軽いオープンカー「Kogarashi S」。1.8L・約150馬力・1020kg。軽くて素直で、ドリフトの練習向き。</summary>
        /// <summary>最初の 6 台の 1 台（FR・約 120 馬力・1020kg にそろえる。MakeStarter）。</summary>
        public static CarSpec CreateFRRoadster() => MakeStarter(RawFRRoadster(), 1020f, 0.51f);

        /// <summary>CreateFRRoadster の、最初の 6 台にそろえる前の形（いまは MakeStarter の材料。2026-12-08 までの性能）。</summary>
        static CarSpec RawFRRoadster()
        {
            var spec = ScriptableObject.CreateInstance<CarSpec>();
            spec.name = "KogarashiS";
            spec.displayName = "Kogarashi S";
            var size = new Vector3(1.68f, 1.23f, 3.95f);
            spec.body = new BodySpec { mass = 1020f, wheelbase = 2.27f, frontWeightRatio = 0.51f, comHeight = 0.44f,
                                       inertia = InertiaFor(1020f, size), size = size, groundClearance = 0.13f, style = BodyStyle.Roadster,
                                       visualModel = "KogarashiS" }; // ユーザーの図（五車種のシート）から Claude が Blender で作った 3D モデル（屋根の無い車。2026-12-06）
            spec.front = Axle(1.42f, 30000f, 2200f, 3900f, 11000f, 0.30f, 0.205f, 0.95f, -1.5f,
                              new TireParams { peakFrictionLat = 1.06f, peakFrictionLong = 1.08f });
            spec.rear = Axle(1.43f, 26000f, 2000f, 3500f, 5000f, 0.30f, 0.205f, 1.0f, -1.0f,
                             new TireParams { peakFrictionLat = 1.00f, peakFrictionLong = 1.04f, slideGripRatio = 0.87f });
            spec.engine = new EngineSpec
            {
                torqueCurve = LinearCurve(500f, 80f, 1000f, 100f, 2000f, 130f, 3000f, 150f, 4000f, 162f, 5000f, 170f,
                                          5500f, 172f, 6500f, 165f, 7000f, 155f, 7400f, 140f, 7800f, 120f),
                idleRpm = 850f, redlineRpm = 7200f, inertia = 0.14f, frictionBase = 12f, frictionPerKrpm = 7f, turbo = false, boostGain = 0f
            };
            spec.gearbox = new GearboxSpec { ratios = new[] { 3.76f, 2.27f, 1.65f, 1.26f, 1.00f, 0.84f }, reverseRatio = 3.76f, finalDrive = 4.10f,
                                             shiftTime = 0.2f, clutchMaxTorque = 300f, launchRpmStart = 1200f, launchRpmFull = 4000f,
                                             upshiftRpm = 6900f, downshiftRpm = 2600f };
            spec.differential = new DifferentialSpec { type = DifferentialType.LimitedSlip, preloadTorque = 60f, lockPower = 0.5f, lockCoast = 0.3f };
            // 軽くて短い車は回りやすいので、サイドブレーキは控えめ（強いと一瞬で回りすぎる）
            spec.brakes = new BrakeSpec { maxTorque = 4200f, frontBias = 0.62f, handbrakeTorque = 1500f };
            // 回りやすい車なので、カウンターを当てる余裕を少し大きく
            spec.steering = new SteeringSpec { maxAngleDeg = 43f };
            spec.aero = new AeroSpec { dragArea = 0.55f, downforceFront = 0.03f, downforceRear = 0.05f };
            return spec;
        }

        /// <summary>MRの軽いスポーツカー「Hibari MR」。1.8L・高回転型・約190馬力・1000kg。よく曲がるが、限界を超えると急に回る。</summary>
        public static CarSpec CreateMRSports()
        {
            var spec = ScriptableObject.CreateInstance<CarSpec>();
            spec.name = "HibariMR";
            spec.displayName = "Hibari MR";
            var size = new Vector3(1.70f, 1.20f, 3.90f);
            // エンジンが真ん中にあり、重さが後ろ寄り（後輪がよく踏ん張るぶん、限界を超えると急に回る）
            spec.body = new BodySpec { mass = 1000f, wheelbase = 2.40f, frontWeightRatio = 0.42f, comHeight = 0.45f,
                                       inertia = InertiaFor(1000f, size), size = size, groundClearance = 0.13f, style = BodyStyle.Midship,
                                       visualModel = "HibariMR" }; // ユーザーの図（五車種のシート）から Claude が Blender で作った 3D モデル（2026-12-06）
            spec.front = Axle(1.45f, 30000f, 2200f, 3900f, 9000f, 0.30f, 0.195f, 0.9f, -1.5f,
                              new TireParams { peakFrictionLat = 1.04f, peakFrictionLong = 1.06f });
            spec.rear = Axle(1.45f, 38000f, 2600f, 4400f, 7000f, 0.31f, 0.225f, 1.1f, -1.2f,
                             new TireParams { peakFrictionLat = 1.06f, peakFrictionLong = 1.10f, slideGripRatio = 0.84f });
            spec.engine = new EngineSpec
            {
                torqueCurve = LinearCurve(500f, 80f, 1000f, 100f, 2000f, 125f, 3000f, 145f, 4000f, 160f, 5000f, 170f,
                                          6000f, 180f, 7000f, 185f, 7600f, 180f, 8000f, 168f, 8400f, 150f),
                idleRpm = 900f, redlineRpm = 8000f, inertia = 0.13f, frictionBase = 12f, frictionPerKrpm = 7f, turbo = false, boostGain = 0f
            };
            spec.gearbox = new GearboxSpec { ratios = new[] { 3.17f, 2.05f, 1.48f, 1.16f, 0.94f, 0.79f }, reverseRatio = 3.17f, finalDrive = 4.31f,
                                             shiftTime = 0.2f, clutchMaxTorque = 320f, launchRpmStart = 1200f, launchRpmFull = 4200f,
                                             upshiftRpm = 7700f, downshiftRpm = 3000f };
            spec.drivetrain = new DrivetrainSpec { layout = DriveLayout.RearWheelDrive, engine = EnginePosition.Mid };
            spec.differential = new DifferentialSpec { type = DifferentialType.LimitedSlip, preloadTorque = 60f, lockPower = 0.5f, lockCoast = 0.3f };
            spec.brakes = new BrakeSpec { maxTorque = 4400f, frontBias = 0.58f, handbrakeTorque = 1400f };
            spec.steering = new SteeringSpec { maxAngleDeg = 42f };
            spec.aero = new AeroSpec { dragArea = 0.58f, downforceFront = 0.04f, downforceRear = 0.08f };
            return spec;
        }

        /// <summary>4WDのターボセダン「Ikazuchi 4WD」。2.0Lターボ・約290馬力・1420kg。前35:後65で力を配る（後ろ寄りなのでドリフトもできる）。</summary>
        public static CarSpec CreateAWDSedan()
        {
            var spec = ScriptableObject.CreateInstance<CarSpec>();
            spec.name = "Ikazuchi4WD";
            spec.displayName = "Ikazuchi 4WD";
            var size = new Vector3(1.74f, 1.44f, 4.45f);
            spec.body = new BodySpec { mass = 1420f, wheelbase = 2.62f, frontWeightRatio = 0.58f, comHeight = 0.50f,
                                       inertia = InertiaFor(1420f, size), size = size, groundClearance = 0.15f, style = BodyStyle.Sedan,
                                       visualModel = "Ikazuchi4WD" }; // ユーザーの図（五車種のシート）から Claude が Blender で作った 3D モデル（2026-12-06）
            spec.front = Axle(1.51f, 40000f, 2700f, 4800f, 13000f, 0.32f, 0.225f, 1.2f, -1.5f,
                              new TireParams { peakFrictionLat = 1.06f, peakFrictionLong = 1.08f });
            spec.rear = Axle(1.51f, 36000f, 2500f, 4400f, 9000f, 0.32f, 0.225f, 1.2f, -1.0f,
                             new TireParams { peakFrictionLat = 1.03f, peakFrictionLong = 1.07f, slideGripRatio = 0.85f });
            spec.engine = new EngineSpec
            {
                torqueCurve = LinearCurve(500f, 100f, 1000f, 140f, 2000f, 210f, 3000f, 320f, 3600f, 370f, 4400f, 380f,
                                          5600f, 360f, 6400f, 330f, 7000f, 290f, 7400f, 250f),
                idleRpm = 900f, redlineRpm = 7000f, inertia = 0.22f, frictionBase = 16f, frictionPerKrpm = 10f,
                turbo = true, boostGain = 0.8f, spoolStartRpm = 2200f, fullBoostRpm = 3600f, turboLag = 0.45f
            };
            spec.gearbox = new GearboxSpec { ratios = new[] { 3.64f, 2.38f, 1.76f, 1.35f, 1.06f, 0.84f }, reverseRatio = 3.55f, finalDrive = 3.90f,
                                             shiftTime = 0.22f, clutchMaxTorque = 600f, launchRpmStart = 1400f, launchRpmFull = 4200f,
                                             upshiftRpm = 6700f, downshiftRpm = 2800f };
            spec.drivetrain = new DrivetrainSpec
            {
                layout = DriveLayout.AllWheelDrive, frontTorqueShare = 0.35f, centerLock = 0.35f, centerPreload = 80f,
                frontDifferential = new DifferentialSpec { type = DifferentialType.Open, preloadTorque = 0f, lockPower = 0f, lockCoast = 0f }
            };
            spec.differential = new DifferentialSpec { type = DifferentialType.LimitedSlip, preloadTorque = 80f, lockPower = 0.5f, lockCoast = 0.35f };
            spec.brakes = new BrakeSpec { maxTorque = 6200f, frontBias = 0.62f, handbrakeTorque = 2800f };
            spec.steering = new SteeringSpec { maxAngleDeg = 38f };
            spec.aero = new AeroSpec { dragArea = 0.62f, downforceFront = 0.06f, downforceRear = 0.12f };
            return spec;
        }

        /// <summary>FRのツインターボGT「Oboro GT」。約320馬力・1480kg。いちばん速いが重い。</summary>
        public static CarSpec CreateFRGT()
        {
            var spec = ScriptableObject.CreateInstance<CarSpec>();
            spec.name = "OboroGT";
            spec.displayName = "Oboro GT";
            var size = new Vector3(1.78f, 1.30f, 4.60f);
            spec.body = new BodySpec { mass = 1480f, wheelbase = 2.65f, frontWeightRatio = 0.53f, comHeight = 0.48f,
                                       inertia = InertiaFor(1480f, size), size = size, groundClearance = 0.13f, style = BodyStyle.GT,
                                       visualModel = "OboroGT" }; // ユーザーの図（五車種のシート）から Claude が Blender で作った 3D モデル（2026-12-06）
            spec.front = Axle(1.52f, 42000f, 2800f, 5000f, 15000f, 0.33f, 0.235f, 1.3f, -1.5f,
                              new TireParams { peakFrictionLat = 1.10f, peakFrictionLong = 1.12f });
            spec.rear = Axle(1.53f, 38000f, 2600f, 4600f, 7000f, 0.33f, 0.255f, 1.4f, -1.0f,
                             new TireParams { peakFrictionLat = 1.04f, peakFrictionLong = 1.08f, slideGripRatio = 0.86f });
            spec.engine = new EngineSpec
            {
                torqueCurve = LinearCurve(500f, 110f, 1000f, 160f, 2000f, 260f, 3000f, 380f, 3600f, 410f, 4400f, 420f,
                                          5600f, 405f, 6400f, 375f, 7000f, 330f, 7400f, 285f),
                idleRpm = 850f, redlineRpm = 7000f, inertia = 0.24f, frictionBase = 18f, frictionPerKrpm = 11f,
                turbo = true, boostGain = 0.75f, spoolStartRpm = 2400f, fullBoostRpm = 3800f, turboLag = 0.5f
            };
            spec.gearbox = new GearboxSpec { ratios = new[] { 3.31f, 2.13f, 1.55f, 1.18f, 1.00f, 0.79f }, reverseRatio = 3.38f, finalDrive = 3.69f,
                                             shiftTime = 0.22f, clutchMaxTorque = 680f, launchRpmStart = 1300f, launchRpmFull = 4000f,
                                             upshiftRpm = 6700f, downshiftRpm = 2700f };
            spec.differential = new DifferentialSpec { type = DifferentialType.LimitedSlip, preloadTorque = 100f, lockPower = 0.55f, lockCoast = 0.4f };
            spec.brakes = new BrakeSpec { maxTorque = 6800f, frontBias = 0.63f, handbrakeTorque = 3000f };
            spec.steering = new SteeringSpec { maxAngleDeg = 40f };
            spec.aero = new AeroSpec { dragArea = 0.62f, downforceFront = 0.08f, downforceRear = 0.16f };
            return spec;
        }

        // ---- 「はじめ」の 4 台（2026-12-07。ユーザーの四面図 H1〜H4 から） ------------------------
        // 序章の終わりに選ぶ安い車（docs/car-lineup.md の枠 H1〜H4）。馬力・重さ・駆動・持ち味は、その枠の値。
        // ホイールベース・トレッド・タイヤの大きさ・車体の大きさは、3D モデル（design/out/<車>/config.json の physics）と同じ値にする
        // （ずれると、EditMode のテスト「すべての車の3Dモデル_…」で、タイヤの穴の位置が合わずに落ちる）。

        /// <summary>
        /// FRの軽いクーペ「Kazahana 160」（枠 H1。80 年代）。1.6L 高回転・約130馬力・950kg。
        /// 軽くて素直。力は小さいが、滑り出しが分かりやすく、ドリフトの基本を覚えやすい。
        /// </summary>
        /// <summary>最初の 6 台の 1 台（FR・約 120 馬力・1000kg にそろえる。MakeStarter）。</summary>
        public static CarSpec CreateFRLightCoupe() => MakeStarter(RawFRLightCoupe(), 1000f, 0.53f);

        /// <summary>CreateFRLightCoupe の、最初の 6 台にそろえる前の形（いまは MakeStarter の材料。2026-12-08 までの性能）。</summary>
        static CarSpec RawFRLightCoupe()
        {
            var spec = ScriptableObject.CreateInstance<CarSpec>();
            spec.name = "Kazahana160";
            spec.displayName = "Kazahana 160";
            var size = new Vector3(1.755f, 1.32f, 4.28f); // 3D モデルのボディの大きさ（幅・高さ・長さ）
            spec.body = new BodySpec { mass = 950f, wheelbase = 2.40f, frontWeightRatio = 0.53f, comHeight = 0.47f,
                                       inertia = InertiaFor(950f, size), size = size, groundClearance = 0.14f, style = BodyStyle.Coupe,
                                       visualModel = "Kazahana160" }; // ユーザーの四面図 H1 から Claude が Blender で作った 3D モデル（2026-12-07）
            spec.front = Axle(1.49f, 28000f, 2100f, 3700f, 10000f, 0.30f, 0.205f, 0.9f, -1.5f,
                              new TireParams { peakFrictionLat = 1.05f, peakFrictionLong = 1.07f });
            // 後ろのスタビは弱め（後輪が踏ん張りすぎず、アクセルで素直に滑り出す）
            spec.rear = Axle(1.49f, 24000f, 1900f, 3300f, 4500f, 0.30f, 0.205f, 0.95f, -1.0f,
                             new TireParams { peakFrictionLat = 1.00f, peakFrictionLong = 1.04f, slideGripRatio = 0.87f });
            // 1.6L・4 気筒の高回転型（最大トルク約150N·m/5000rpm、最高出力約132馬力/6600〜7200rpm）
            spec.engine = new EngineSpec
            {
                torqueCurve = LinearCurve(500f, 60f, 1000f, 80f, 2000f, 105f, 3000f, 125f, 4000f, 140f, 5000f, 150f,
                                          5800f, 148f, 6600f, 140f, 7200f, 128f, 7600f, 112f, 8000f, 90f),
                idleRpm = 850f, redlineRpm = 7600f, inertia = 0.12f, frictionBase = 11f, frictionPerKrpm = 7f, turbo = false, boostGain = 0f
            };
            spec.gearbox = new GearboxSpec { ratios = new[] { 3.587f, 2.022f, 1.384f, 1.000f, 0.861f }, reverseRatio = 3.484f, finalDrive = 4.30f,
                                             shiftTime = 0.2f, clutchMaxTorque = 260f, launchRpmStart = 1200f, launchRpmFull = 4000f,
                                             upshiftRpm = 7300f, downshiftRpm = 2800f };
            spec.differential = new DifferentialSpec { type = DifferentialType.LimitedSlip, preloadTorque = 50f, lockPower = 0.45f, lockCoast = 0.3f };
            // 軽い車なので、サイドブレーキは控えめ（Kogarashi S と同じ考え方）
            spec.brakes = new BrakeSpec { maxTorque = 4000f, frontBias = 0.62f, handbrakeTorque = 1500f };
            spec.steering = new SteeringSpec { maxAngleDeg = 42f };
            // 80 年代の角ばった形で、ダウンフォースはほとんど無い
            spec.aero = new AeroSpec { dragArea = 0.60f, downforceFront = 0.03f, downforceRear = 0.04f };
            return spec;
        }

        /// <summary>
        /// FRのクーペ「Murakumo 250」（枠 H2。90 年代）。2.5L 直列6気筒・ターボなし・約180馬力・1250kg。
        /// 重めで安定していて、滑り出しがゆっくり（急には回らない）。
        /// </summary>
        /// <summary>最初の 6 台の 1 台（FR・約 120 馬力・1080kg にそろえる。MakeStarter）。</summary>
        public static CarSpec CreateFRSixCoupe() => MakeStarter(RawFRSixCoupe(), 1080f, 0.54f);

        /// <summary>CreateFRSixCoupe の、最初の 6 台にそろえる前の形（いまは MakeStarter の材料。2026-12-08 までの性能）。</summary>
        static CarSpec RawFRSixCoupe()
        {
            var spec = ScriptableObject.CreateInstance<CarSpec>();
            spec.name = "Murakumo250";
            spec.displayName = "Murakumo 250";
            var size = new Vector3(1.785f, 1.385f, 4.46f); // 3D モデルのボディの大きさ（幅・高さ・長さ）
            // 回りにくさを少し大きく（重くて長い車。向きがゆっくり変わる）。
            // style = GT は、エンジンの音を 6 気筒にするため（CarAudio は GT の形を 6 気筒の音にしている）
            spec.body = new BodySpec { mass = 1250f, wheelbase = 2.50f, frontWeightRatio = 0.55f, comHeight = 0.49f,
                                       inertia = InertiaFor(1250f, size, 1.05f), size = size, groundClearance = 0.14f, style = BodyStyle.GT,
                                       visualModel = "Murakumo250" }; // ユーザーの四面図 H2 から Claude が Blender で作った 3D モデル（2026-12-07）
            spec.front = Axle(1.50f, 36000f, 2500f, 4400f, 14000f, 0.32f, 0.225f, 1.15f, -1.5f,
                              new TireParams { peakFrictionLat = 1.06f, peakFrictionLong = 1.08f });
            // 後輪は、滑ってからも力が残る（slideGripRatio が大きい）ので、滑り出しがゆっくりで、急に抜けない
            spec.rear = Axle(1.50f, 30000f, 2200f, 3900f, 6500f, 0.32f, 0.225f, 1.2f, -1.0f,
                             new TireParams { peakFrictionLat = 1.01f, peakFrictionLong = 1.05f, slideGripRatio = 0.88f });
            // 2.5L・直列6気筒（最大トルク約232N·m/4800rpm、最高出力約181馬力/6200rpm）。低い回転から力がある
            spec.engine = new EngineSpec
            {
                torqueCurve = LinearCurve(500f, 110f, 1000f, 150f, 2000f, 190f, 3000f, 210f, 4000f, 225f, 4800f, 232f,
                                          5600f, 222f, 6200f, 205f, 6800f, 180f, 7200f, 155f),
                idleRpm = 800f, redlineRpm = 7000f, inertia = 0.20f, frictionBase = 15f, frictionPerKrpm = 9f, turbo = false, boostGain = 0f
            };
            spec.gearbox = new GearboxSpec { ratios = new[] { 3.57f, 2.06f, 1.39f, 1.000f, 0.84f }, reverseRatio = 3.54f, finalDrive = 3.92f,
                                             shiftTime = 0.22f, clutchMaxTorque = 400f, launchRpmStart = 1200f, launchRpmFull = 3800f,
                                             upshiftRpm = 6700f, downshiftRpm = 2600f };
            spec.differential = new DifferentialSpec { type = DifferentialType.LimitedSlip, preloadTorque = 70f, lockPower = 0.45f, lockCoast = 0.25f };
            spec.brakes = new BrakeSpec { maxTorque = 5400f, frontBias = 0.64f, handbrakeTorque = 2400f };
            spec.steering = new SteeringSpec { maxAngleDeg = 40f };
            spec.aero = new AeroSpec { dragArea = 0.62f, downforceFront = 0.04f, downforceRear = 0.06f };
            return spec;
        }

        /// <summary>
        /// 4WDのクーペ「Nowaki AWD」（枠 H3。90 年代）。1.8L ターボ・約160馬力・1150kg。
        /// 雨と立ち上がりに強い。前に 4 割の力を配るので、ドリフトは続けにくい（Ikazuchi 4WD は 3.5 割）。
        /// </summary>
        /// <summary>最初の 6 台の 1 台（FR・約 120 馬力・1080kg にそろえる。MakeStarter）。</summary>
        public static CarSpec CreateAWDCoupe() => MakeStarter(RawAWDCoupe(), 1080f, 0.54f);

        /// <summary>CreateAWDCoupe の、最初の 6 台にそろえる前の形（いまは MakeStarter の材料。2026-12-08 までの性能）。</summary>
        static CarSpec RawAWDCoupe()
        {
            var spec = ScriptableObject.CreateInstance<CarSpec>();
            spec.name = "NowakiAWD";
            spec.displayName = "Nowaki AWD";
            var size = new Vector3(1.775f, 1.33f, 4.28f); // 3D モデルのボディの大きさ（幅・高さ・長さ）
            spec.body = new BodySpec { mass = 1150f, wheelbase = 2.50f, frontWeightRatio = 0.60f, comHeight = 0.49f,
                                       inertia = InertiaFor(1150f, size), size = size, groundClearance = 0.15f, style = BodyStyle.Coupe,
                                       visualModel = "NowakiAWD" }; // ユーザーの四面図 H3 から Claude が Blender で作った 3D モデル（2026-12-07）
            spec.front = Axle(1.50f, 36000f, 2500f, 4400f, 12000f, 0.30f, 0.215f, 1.0f, -1.5f,
                              new TireParams { peakFrictionLat = 1.05f, peakFrictionLong = 1.08f });
            spec.rear = Axle(1.50f, 32000f, 2300f, 4000f, 8000f, 0.30f, 0.215f, 1.0f, -1.0f,
                             new TireParams { peakFrictionLat = 1.03f, peakFrictionLong = 1.06f, slideGripRatio = 0.85f });
            // 1.8L・4 気筒ターボ（ブーストはひかえめ。最大トルク約212N·m/4400rpm、最高出力約161馬力/6000rpm）
            spec.engine = new EngineSpec
            {
                torqueCurve = LinearCurve(500f, 85f, 1000f, 110f, 2000f, 150f, 2800f, 190f, 3600f, 208f, 4400f, 212f,
                                          5200f, 205f, 6000f, 188f, 6600f, 165f, 7000f, 145f),
                idleRpm = 900f, redlineRpm = 7000f, inertia = 0.16f, frictionBase = 13f, frictionPerKrpm = 8f,
                turbo = true, boostGain = 0.6f, spoolStartRpm = 2000f, fullBoostRpm = 3400f, turboLag = 0.4f
            };
            spec.gearbox = new GearboxSpec { ratios = new[] { 3.48f, 2.21f, 1.52f, 1.16f, 0.86f }, reverseRatio = 3.33f, finalDrive = 4.11f,
                                             shiftTime = 0.22f, clutchMaxTorque = 380f, launchRpmStart = 1400f, launchRpmFull = 4000f,
                                             upshiftRpm = 6600f, downshiftRpm = 2800f };
            spec.drivetrain = new DrivetrainSpec
            {
                layout = DriveLayout.AllWheelDrive, frontTorqueShare = 0.40f, centerLock = 0.40f, centerPreload = 60f,
                frontDifferential = new DifferentialSpec { type = DifferentialType.Open, preloadTorque = 0f, lockPower = 0f, lockCoast = 0f }
            };
            spec.differential = new DifferentialSpec { type = DifferentialType.LimitedSlip, preloadTorque = 50f, lockPower = 0.4f, lockCoast = 0.2f };
            spec.brakes = new BrakeSpec { maxTorque = 5000f, frontBias = 0.63f, handbrakeTorque = 2300f };
            spec.steering = new SteeringSpec { maxAngleDeg = 38f };
            spec.aero = new AeroSpec { dragArea = 0.62f, downforceFront = 0.04f, downforceRear = 0.06f };
            return spec;
        }

        /// <summary>
        /// MRの小さなクーペ「Kazakiri 16M」（枠 H4。80〜90 年代）。1.6L 高回転・約140馬力・950kg。
        /// よく曲がるが、限界を超えると急に回る（Hibari MR より力が小さく、軽くて短い）。
        /// </summary>
        /// <summary>最初の 6 台の 1 台（FR・約 120 馬力・1000kg にそろえる。MakeStarter）。</summary>
        public static CarSpec CreateMRLightCoupe() => MakeStarter(RawMRLightCoupe(), 1000f, 0.52f);

        /// <summary>CreateMRLightCoupe の、最初の 6 台にそろえる前の形（いまは MakeStarter の材料。2026-12-08 までの性能）。</summary>
        static CarSpec RawMRLightCoupe()
        {
            var spec = ScriptableObject.CreateInstance<CarSpec>();
            spec.name = "Kazakiri16M";
            spec.displayName = "Kazakiri 16M";
            var size = new Vector3(1.695f, 1.235f, 3.95f); // 3D モデルのボディの大きさ（幅・高さ・長さ）
            // エンジンが真ん中にあり、重さが後ろ寄り。重いものが真ん中に集まっているので、回りにくさは少し小さい（向きがすぐ変わる）
            spec.body = new BodySpec { mass = 950f, wheelbase = 2.30f, frontWeightRatio = 0.43f, comHeight = 0.44f,
                                       inertia = InertiaFor(950f, size, 0.95f), size = size, groundClearance = 0.13f, style = BodyStyle.Midship,
                                       visualModel = "Kazakiri16M" }; // ユーザーの四面図 H4 から Claude が Blender で作った 3D モデル（2026-12-07）
            // タイヤの半径は前後同じ（3D モデルの車輪の大きさ）。幅は後ろを少し太く（重さが後ろ寄りなので）
            spec.front = Axle(1.46f, 28000f, 2100f, 3700f, 8500f, 0.29f, 0.185f, 0.85f, -1.5f,
                              new TireParams { peakFrictionLat = 1.03f, peakFrictionLong = 1.05f });
            // 後輪はよく踏ん張るが、滑ると力が落ちやすい（slideGripRatio が小さい = 限界を超えると急に回る）
            spec.rear = Axle(1.46f, 34000f, 2400f, 4200f, 6500f, 0.29f, 0.195f, 0.95f, -1.2f,
                             new TireParams { peakFrictionLat = 1.05f, peakFrictionLong = 1.09f, slideGripRatio = 0.84f });
            // 1.6L・4 気筒の高回転型（最大トルク約150N·m/5000rpm、最高出力約140馬力/7000rpm）
            spec.engine = new EngineSpec
            {
                torqueCurve = LinearCurve(500f, 65f, 1000f, 85f, 2000f, 110f, 3000f, 128f, 4000f, 142f, 5000f, 150f,
                                          6000f, 148f, 7000f, 140f, 7400f, 132f, 7800f, 115f, 8200f, 95f),
                idleRpm = 900f, redlineRpm = 7800f, inertia = 0.12f, frictionBase = 11f, frictionPerKrpm = 7f, turbo = false, boostGain = 0f
            };
            spec.gearbox = new GearboxSpec { ratios = new[] { 3.166f, 1.904f, 1.392f, 1.031f, 0.815f }, reverseRatio = 3.25f, finalDrive = 4.31f,
                                             shiftTime = 0.2f, clutchMaxTorque = 260f, launchRpmStart = 1200f, launchRpmFull = 4200f,
                                             upshiftRpm = 7400f, downshiftRpm = 3000f };
            spec.drivetrain = new DrivetrainSpec { layout = DriveLayout.RearWheelDrive, engine = EnginePosition.Mid };
            spec.differential = new DifferentialSpec { type = DifferentialType.LimitedSlip, preloadTorque = 50f, lockPower = 0.45f, lockCoast = 0.25f };
            spec.brakes = new BrakeSpec { maxTorque = 4000f, frontBias = 0.58f, handbrakeTorque = 1300f };
            spec.steering = new SteeringSpec { maxAngleDeg = 42f };
            spec.aero = new AeroSpec { dragArea = 0.56f, downforceFront = 0.03f, downforceRear = 0.06f };
            return spec;
        }

        /// <summary>
        /// 御堂 怜（ライバル）の車「Yogiri 280R」（夜霧。枠 M1。90 年代の FR）。2.5L 直列6気筒ターボ・約320馬力・1300kg。
        /// ユーザー: 「結構速めにしてほしい」（2026-12-07）→ いまの車でいちばん速くした（峠の AI のタイム・0-100km/h・横G）。
        /// 名前の「280」は、カタログの馬力（90 年代の日本の車は、カタログでは 280 馬力までにしていた）。本当の力は約 320 馬力で、
        /// 軽く作り（R）、グリップの高いタイヤと、描いたエアロ（スポイラー・カナード・スプリッター）の押さえつける力がある。
        /// 速く、よく曲がり、滑らせても後ろが粘る（走り屋のエースの車）。ユーザーの四面図 M1 から Claude が Blender で作った 3D モデル（2026-12-07）。
        /// ストーリーをクリアするまでは、ガレージで買えない（CarModel.afterStoryClear）。
        /// </summary>
        public static CarSpec CreateFRTurboSixCoupe()
        {
            var spec = ScriptableObject.CreateInstance<CarSpec>();
            spec.name = "Yogiri280R";
            spec.displayName = "Yogiri 280R";
            var size = new Vector3(1.815f, 1.355f, 4.446f); // 3D モデルのボディの大きさ（幅・高さ・長さ）
            // style = GT は、エンジンの音を 6 気筒にするため（CarAudio は GT の形を 6 気筒の音にしている）
            // 1300kg: 「R」は軽くした型（炭素のボンネット・薄いガラスなど）。重心も少し低い
            spec.body = new BodySpec { mass = 1300f, wheelbase = 2.525f, frontWeightRatio = 0.53f, comHeight = 0.46f,
                                       inertia = InertiaFor(1300f, size), size = size, groundClearance = 0.13f, style = BodyStyle.GT,
                                       visualModel = "Yogiri280R" }; // ユーザーの四面図 M1 から Claude が Blender で作った 3D モデル（2026-12-07）
            // 足回りは硬め、タイヤはグリップの高いスポーツタイヤ（Oboro GT より前 +0.03・後ろ +0.04）
            spec.front = Axle(1.51f, 46000f, 3000f, 5200f, 16000f, 0.317f, 0.235f, 1.3f, -1.8f,
                              new TireParams { peakFrictionLat = 1.13f, peakFrictionLong = 1.15f });
            // 後輪は前より少しグリップを落とし、滑ってからも粘る（Kaze 200T と同じ考え方）
            spec.rear = Axle(1.51f, 40000f, 2700f, 4700f, 7000f, 0.317f, 0.245f, 1.4f, -1.2f,
                             new TireParams { peakFrictionLat = 1.08f, peakFrictionLong = 1.11f, slideGripRatio = 0.86f });
            // 2.5L・直列6気筒ターボ（最大トルク約415N·m/4400rpm、最高出力約320馬力/6200rpm。カタログでは 280 馬力）
            spec.engine = new EngineSpec
            {
                torqueCurve = LinearCurve(500f, 115f, 1000f, 160f, 2000f, 255f, 2800f, 350f, 3600f, 405f, 4400f, 415f,
                                          5200f, 405f, 6000f, 375f, 6600f, 340f, 7000f, 305f, 7400f, 260f),
                idleRpm = 850f, redlineRpm = 7200f, inertia = 0.21f, frictionBase = 17f, frictionPerKrpm = 10f,
                turbo = true, boostGain = 0.75f, spoolStartRpm = 2000f, fullBoostRpm = 3400f, turboLag = 0.42f
            };
            spec.gearbox = new GearboxSpec { ratios = new[] { 3.25f, 1.955f, 1.31f, 1.000f, 0.753f }, reverseRatio = 3.38f, finalDrive = 3.92f,
                                             shiftTime = 0.2f, clutchMaxTorque = 640f, launchRpmStart = 1300f, launchRpmFull = 4200f,
                                             upshiftRpm = 6900f, downshiftRpm = 2700f };
            spec.differential = new DifferentialSpec { type = DifferentialType.LimitedSlip, preloadTorque = 100f, lockPower = 0.6f, lockCoast = 0.45f };
            spec.brakes = new BrakeSpec { maxTorque = 7000f, frontBias = 0.63f, handbrakeTorque = 2900f };
            spec.steering = new SteeringSpec { maxAngleDeg = 40f };
            // 描いたエアロ（スポイラー・カナード・スプリッター）で、前も後ろも押さえつける
            spec.aero = new AeroSpec { dragArea = 0.62f, downforceFront = 0.09f, downforceRear = 0.15f };
            return spec;
        }

        /// <summary>
        /// (rpm, トルク) の組を順に並べて、点と点を直線でつないだカーブを作る。
        /// </summary>
        /// <summary>最初の 6 台（区分「はじめ」）のいちばん大きい力 [馬力]。</summary>
        public const float StarterHp = 120f;

        /// <summary>
        /// 最初の 6 台を、同じくらいの性能にそろえる（2026-12-08、ユーザーが決めた:
        /// 「もういっそのこと全部FRにするのはどうかな？ そして、6台とも同じ値段、ほぼ同じ性能にして、最初の愛車感をしっかりと出す」、
        /// 性能は「約120馬力・重さもそろえる」）。
        ///  ・駆動はみな FR（エンジンは前）
        ///  ・サスペンション・タイヤ・LSD・ブレーキは、Kazahana 160 の FR の設定（ドリフトしやすい）にそろえる
        ///  ・その車の形（大きさ・ホイールベース・トレッド・タイヤの大きさ・3D モデル）と、エンジンの性格（回転の上がり方・ターボ）・
        ///    ギア比・空気抵抗・切れ角は残す（乗り味の違い）
        ///  ・いちばん大きい力を StarterHp にそろえる（トルクカーブの形はそのまま、高さだけ変える）
        /// </summary>
        static CarSpec MakeStarter(CarSpec own, float mass, float frontWeightRatio)
        {
            CarSpec chassis = RawFRLightCoupe();
            own.drivetrain = new DrivetrainSpec { layout = DriveLayout.RearWheelDrive, engine = EnginePosition.Front };
            own.body.mass = mass;
            own.body.frontWeightRatio = frontWeightRatio;
            own.body.inertia = InertiaFor(mass, own.body.size);
            foreach (var (mine, theirs) in new[] { (own.front, chassis.front), (own.rear, chassis.rear) })
            {
                mine.springRate = theirs.springRate;
                mine.damperBump = theirs.damperBump;
                mine.damperRebound = theirs.damperRebound;
                mine.antiRollBar = theirs.antiRollBar;
                mine.camberDeg = theirs.camberDeg;
                mine.tire = theirs.tire;
            }
            own.differential = chassis.differential;
            own.brakes = chassis.brakes;
            // いちばん大きい力をそろえる（馬力 = トルク × 回転 × 2π / 60 / 745.7）
            float hp = ShiftPoint.MaxPower(own.engine) * 2f * Mathf.PI / 60f / 745.7f;
            float scale = hp > 1f ? StarterHp / hp : 1f;
            var keys = own.engine.torqueCurve.keys;
            for (int i = 0; i < keys.Length; i++)
            {
                // 高さと一緒に傾き（接線）も同じ倍率にして、折れ線の形（LinearCurve）を保つ
                keys[i].value *= scale;
                keys[i].inTangent *= scale;
                keys[i].outTangent *= scale;
            }
            own.engine.torqueCurve = new AnimationCurve(keys);
            own.gearbox.clutchMaxTorque = Mathf.Min(own.gearbox.clutchMaxTorque, chassis.gearbox.clutchMaxTorque * 1.2f);
            Object.DestroyImmediate(chassis);
            return own;
        }

        public static AnimationCurve LinearCurve(params float[] rpmAndTorque)
        {
            var keys = new Keyframe[rpmAndTorque.Length / 2];
            for (int i = 0; i < keys.Length; i++)
                keys[i] = new Keyframe(rpmAndTorque[i * 2], rpmAndTorque[i * 2 + 1]);

            // 隣の点への傾きを接線に設定して、折れ線にする
            for (int i = 0; i < keys.Length; i++)
            {
                if (i > 0)
                    keys[i].inTangent = (keys[i].value - keys[i - 1].value) / (keys[i].time - keys[i - 1].time);
                if (i < keys.Length - 1)
                    keys[i].outTangent = (keys[i + 1].value - keys[i].value) / (keys[i + 1].time - keys[i].time);
            }
            return new AnimationCurve(keys);
        }
    }
}
