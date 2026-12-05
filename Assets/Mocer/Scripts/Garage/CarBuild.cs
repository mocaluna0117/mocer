using System.Collections.Generic;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Garage
{
    /// <summary>
    /// 車の「素の性能」に、付けたパーツ・タイヤの種類・セッティングを反映して、実際に走る性能データを作る。
    /// 元のデータ（アセット）は書き換えず、複製を作って返す。
    /// </summary>
    public static class CarBuild
    {
        public static CarSpec Build(CarSpec baseSpec, IEnumerable<PartDefinition> parts, TireCompound tire, TuningSetup tuning)
        {
            CarSpec spec = Object.Instantiate(baseSpec); // 中身ごと丸ごと複製される
            spec.name = baseSpec.name + " (チューン)";
            bool hasSuspension = false, hasLsd = false;

            float torqueScale = 1f, boostTorqueScale = 1f;
            DifferentialSpec drivenDiff = DrivenDiff(spec);
            foreach (PartDefinition p in parts)
            {
                if (p == null || !Fits(p, baseSpec)) continue;
                hasSuspension |= p.UnlocksSuspensionTuning;
                hasLsd |= p.UnlocksLsdTuning;

                torqueScale *= p.torqueScale;
                boostTorqueScale *= p.boostTorqueScale;
                spec.engine.redlineRpm += p.redlineAdd;
                if (p.boostGain >= 0f) spec.engine.boostGain = p.boostGain;
                spec.engine.turboLag += p.turboLagAdd;
                spec.engine.spoolStartRpm += p.spoolAdd;
                spec.engine.fullBoostRpm += p.spoolAdd * 1.4f;

                spec.body.mass += p.massAdd;
                spec.body.comHeight += p.comHeightAdd;

                foreach (AxleSpec axle in new[] { spec.front, spec.rear })
                {
                    axle.springRate *= p.springScale;
                    axle.damperBump *= p.damperScale;
                    axle.damperRebound *= p.damperScale;
                    axle.antiRollBar *= p.antiRollScale;
                }

                if (p.steerAngle > 0f) spec.steering.maxAngleDeg = p.steerAngle;
                if (p.lsdPreload >= 0f)
                {
                    drivenDiff.type = DifferentialType.LimitedSlip;
                    drivenDiff.preloadTorque = p.lsdPreload;
                    drivenDiff.lockPower = p.lsdLockPower;
                    drivenDiff.lockCoast = p.lsdLockCoast;
                }

                spec.brakes.maxTorque *= p.brakeScale;
                spec.brakes.handbrakeTorque *= p.handbrakeScale;

                spec.aero.downforceFront += p.downforceFrontAdd;
                spec.aero.downforceRear += p.downforceRearAdd;
                spec.aero.dragArea += p.dragAdd;
            }

            // 重さが変わったら、回りにくさ（慣性モーメント）も同じ割合で変える
            float massRatio = spec.body.mass / baseSpec.body.mass;
            spec.body.inertia = baseSpec.body.inertia * massRatio;

            // トルクカーブ: エンジンは全体を、タービンは過給がかかる回転数ほど強く持ち上げる
            spec.engine.torqueCurve = ScaleTorque(baseSpec.engine.torqueCurve, torqueScale, boostTorqueScale,
                                                  spec.engine.spoolStartRpm, spec.engine.fullBoostRpm, spec.engine.redlineRpm - baseSpec.engine.redlineRpm);
            // クラッチが滑らないよう、トルクに合わせて容量を上げる。変速はレブリミットに合わせる
            float peak = CarStats.PeakTorque(spec);
            spec.gearbox.clutchMaxTorque = Mathf.Max(baseSpec.gearbox.clutchMaxTorque, peak * 1.7f);
            spec.gearbox.upshiftRpm = spec.engine.redlineRpm - 300f;

            // タイヤの種類
            TireCompound compound = tire ?? PartCatalog.DefaultTire;
            ApplyTire(spec.front.tire, baseSpec.front.tire, compound);
            ApplyTire(spec.rear.tire, baseSpec.rear.tire, compound);

            // セッティング
            if (tuning != null)
            {
                spec.gearbox.finalDrive = tuning.finalDrive;
                spec.front.camberDeg = tuning.camberFront;
                spec.rear.camberDeg = tuning.camberRear;
                spec.brakes.frontBias = tuning.brakeBias;
                // 発進の回転（ローンチコントロール）。0 なら使わない。回転の上限以上でも、エンジン側で使わない扱いになる
                spec.engine.launchControlRpm = tuning.launchRpm;
                if (hasSuspension)
                {
                    spec.body.comHeight += tuning.rideHeight;
                    spec.front.springRate *= tuning.springFront;
                    spec.rear.springRate *= tuning.springRear;
                    spec.front.damperBump *= tuning.damperFront;
                    spec.front.damperRebound *= tuning.damperFront;
                    spec.rear.damperBump *= tuning.damperRear;
                    spec.rear.damperRebound *= tuning.damperRear;
                    spec.front.antiRollBar *= tuning.antiRollFront;
                    spec.rear.antiRollBar *= tuning.antiRollRear;
                }
                if (hasLsd)
                {
                    if (tuning.lsdLockPower >= 0f) drivenDiff.lockPower = tuning.lsdLockPower;
                    if (tuning.lsdLockCoast >= 0f) drivenDiff.lockCoast = tuning.lsdLockCoast;
                    if (tuning.lsdPreload >= 0f) drivenDiff.preloadTorque = tuning.lsdPreload;
                }
            }
            return spec;
        }

        /// <summary>LSDのパーツ・セッティングが効くデフ（FFは前輪のデフ、ほかは後輪のデフ）。</summary>
        public static DifferentialSpec DrivenDiff(CarSpec spec)
        {
            return spec.drivetrain != null && spec.drivetrain.layout == DriveLayout.FrontWheelDrive && spec.drivetrain.frontDifferential != null
                ? spec.drivetrain.frontDifferential
                : spec.differential;
        }

        /// <summary>そのパーツを、この車に付けられるか（タービンのパーツはターボ車だけ）。</summary>
        public static bool Fits(PartDefinition part, CarSpec spec)
        {
            if (part.category == PartCategory.Turbo) return spec.engine.turbo;
            return true;
        }

        static void ApplyTire(TireParams target, TireParams source, TireCompound c)
        {
            target.peakFrictionLat = source.peakFrictionLat * c.gripScale;
            target.peakFrictionLong = source.peakFrictionLong * c.gripScale;
            target.slideGripRatio = Mathf.Clamp(source.slideGripRatio + c.slideAdd, 0.5f, 0.98f);
            target.wearEnergy = source.wearEnergy * c.wearScale;
            target.optimalTemperature = c.optimalTemperature;
            target.temperatureWindow = c.temperatureWindow;
            target.wetGripFactor = c.wetGrip;
        }

        /// <summary>トルクカーブを持ち上げる。レブリミットを上げたぶん、高回転側も少し伸ばす。</summary>
        static AnimationCurve ScaleTorque(AnimationCurve curve, float scale, float boostScale, float spoolStart, float fullBoost, float redlineAdd)
        {
            var keys = new List<Keyframe>();
            foreach (Keyframe k in curve.keys)
            {
                float boost = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(spoolStart, fullBoost, k.time));
                keys.Add(new Keyframe(k.time, k.value * scale * Mathf.Lerp(1f, boostScale, boost)));
            }
            if (redlineAdd > 0f)
            {
                // 最後の点の先に、レブリミットの上げ幅だけ高回転側の点を足す（その回転でもトルクが出るように）
                Keyframe last = keys[keys.Count - 1];
                Keyframe before = keys[keys.Count - 2];
                keys[keys.Count - 1] = new Keyframe(last.time, before.value * 0.92f);
                keys.Add(new Keyframe(last.time + redlineAdd, last.value));
            }
            var keyArray = keys.ToArray();
            for (int i = 0; i < keyArray.Length; i++)
            {
                if (i > 0) keyArray[i].inTangent = (keyArray[i].value - keyArray[i - 1].value) / (keyArray[i].time - keyArray[i - 1].time);
                if (i < keyArray.Length - 1) keyArray[i].outTangent = (keyArray[i + 1].value - keyArray[i].value) / (keyArray[i + 1].time - keyArray[i].time);
            }
            return new AnimationCurve(keyArray);
        }
    }

    /// <summary>画面に出す性能の数字。</summary>
    public static class CarStats
    {
        /// <summary>最高出力 [PS]（馬力）。</summary>
        public static float PeakPower(CarSpec spec, out float atRpm)
        {
            float best = 0f;
            atRpm = 0f;
            for (float rpm = 1000f; rpm <= spec.engine.redlineRpm; rpm += 50f)
            {
                float kw = spec.engine.torqueCurve.Evaluate(rpm) * rpm * Mathf.PI * 2f / 60f / 1000f;
                if (kw > best) { best = kw; atRpm = rpm; }
            }
            return best * 1000f / 735.5f;
        }

        /// <summary>最大トルク [N·m]。</summary>
        public static float PeakTorque(CarSpec spec)
        {
            float best = 0f;
            for (float rpm = 1000f; rpm <= spec.engine.redlineRpm; rpm += 50f)
                best = Mathf.Max(best, spec.engine.torqueCurve.Evaluate(rpm));
            return best;
        }

        /// <summary>パワーウェイトレシオ [kg/PS]（小さいほど速い）。</summary>
        public static float PowerToWeight(CarSpec spec) => spec.body.mass / Mathf.Max(PeakPower(spec, out _), 1f);

        /// <summary>タイヤのグリップ（前後の平均の摩擦係数）。</summary>
        public static float Grip(CarSpec spec) => (spec.front.tire.peakFrictionLat + spec.rear.tire.peakFrictionLat) * 0.5f;
    }
}
