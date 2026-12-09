using UnityEngine;

namespace Mocer.Vehicle
{
    /// <summary>
    /// いちばん速く加速できるシフトアップの回転数を、エンジンの力の出方（トルクカーブ）とギアの比から計算する。
    ///
    /// 考え方: タイヤを回す力は「エンジンのトルク × ギアの比」。いまのギアのまま回転を上げたときの力と、
    /// 次のギアに上げた直後（回転は ギアの比の割合だけ下がる）の力を比べ、次のギアのほうが強くなる回転で上げるのがいちばん速い。
    /// 回転の上限まで、いまのギアのほうが強ければ、上限の手前で上げる。
    /// いまの 6 台は、どれも高回転まで力が落ちきらないので、どのギアも「上限の手前」が答えになる
    /// （2026-12-03 に測って確かめた: 車速から求めた回転が上限の手前になったら上げると、AT とほぼ同じ（−0.05〜+0.02 秒）で、
    /// 650rpm 早く上げると 0.04〜0.22 秒遅い）。チューンでトルクカーブが変わったときのために、計算で求める。
    /// 注意: 発進で空転していると、エンジンの回転だけが上限に当たる。そこで上げると早すぎて遅くなる
    /// （Oboro GT は 22km/h で 2 速に上げてしまい 0.4 秒遅かった）。シフトの判断には「車速から求めた回転」を使う。
    /// ドラッグレースのシフトのランプと AI に使う。
    /// </summary>
    public static class ShiftPoint
    {
        /// <summary>回転の上限（レブリミット）のどれだけ手前までに上げるか [rpm]（燃料カットに当たらないように）。</summary>
        public const float LimiterMargin = 150f;

        /// <summary>gear（1 から）から次のギアへ上げるのに、いちばん速い回転数 [rpm]。いちばん上のギアなら回転の上限の手前。</summary>
        public static float BestUpshiftRpm(CarSpec spec, int gear)
        {
            EngineSpec e = spec.engine;
            float[] ratios = spec.gearbox.ratios;
            float limit = e.redlineRpm - LimiterMargin;
            if (gear < 1 || gear >= ratios.Length) return limit;
            float now = ratios[gear - 1], next = ratios[gear];
            // 低い回転から順に、次のギアのほうが強くなる最初の回転を探す（25rpm きざみ）
            for (float rpm = e.idleRpm * 2f; rpm <= limit; rpm += 25f)
            {
                float forceNow = Torque(e, rpm) * now;
                float forceNext = Torque(e, rpm * next / now) * next;
                if (forceNext >= forceNow) return rpm;
            }
            return limit;
        }

        /// <summary>アクセル全開で、その回転を保ったときのトルク [N·m]（ターボはその回転でかかりきった状態。トルクカーブそのもの）。</summary>
        static float Torque(EngineSpec e, float rpm) => Mathf.Max(0f, e.torqueCurve.Evaluate(rpm));

        /// <summary>
        /// その回転で出る力（馬力）が、いちばん力の出る回転の何割か（0〜1）。
        /// 馬力は「トルク × 回転」に比例する。コーナーの振り返りで「ギアが高すぎて、力の出ない回転だった」を見分けるのに使う。
        /// </summary>
        public static float PowerRatio(EngineSpec e, float rpm) => PowerRatio(e, rpm, MaxPower(e));

        /// <summary>PowerRatio の、いちばん大きい力（MaxPower）を先に求めておく形（毎ステップ呼ぶとき用）。</summary>
        public static float PowerRatio(EngineSpec e, float rpm, float maxPower)
        {
            float r = Mathf.Min(rpm, e.redlineRpm);
            return maxPower > 0f ? Torque(e, r) * r / maxPower : 0f;
        }

        /// <summary>いちばん大きい「トルク × 回転」（回転の上限まで、50rpm きざみで探す）。</summary>
        public static float MaxPower(EngineSpec e)
        {
            float max = 0f;
            for (float rpm = e.idleRpm; rpm <= e.redlineRpm; rpm += 50f) max = Mathf.Max(max, Torque(e, rpm) * rpm);
            return max;
        }

        /// <summary>車速から求めた、ギア gear でのエンジン回転数 [rpm]（RoadRpm のギアを選べる形）。</summary>
        public static float RoadRpmInGear(VehicleController car, int gear)
        {
            if (car == null || car.Powertrain == null || car.Wheels == null || car.Wheels.Length < 4 || gear == 0) return 0f;
            float radius = car.Wheels[2].radius;
            if (radius <= 0f) return 0f;
            float speed = Mathf.Max(0f, car.ForwardSpeed);
            return speed / radius * 60f / (2f * Mathf.PI) * Mathf.Abs(car.Powertrain.TotalRatio(gear));
        }

        /// <summary>
        /// 車速から求めた、いまのギアでのエンジン回転数 [rpm]（駆動輪が空転していても、実際の速さに合った回転）。
        /// シフトのランプと AI のシフトの判断に使う。
        /// </summary>
        public static float RoadRpm(VehicleController car)
        {
            if (car == null || car.Powertrain == null || car.Wheels == null || car.Wheels.Length < 4) return 0f;
            float radius = car.Wheels[2].radius;
            if (radius <= 0f) return 0f;
            float speed = Mathf.Max(0f, car.ForwardSpeed);
            return speed / radius * 60f / (2f * Mathf.PI) * Mathf.Abs(car.Powertrain.TotalRatio(car.Powertrain.Gear));
        }
    }

    /// <summary>ゼロヨンの発進の仕方（キーボードでもできる工夫: 発進の回転と TCS）。</summary>
    public struct LaunchPlan
    {
        /// <summary>待つ回転 [rpm]。0 なら回転の上限まで（ローンチコントロールを使わない）。</summary>
        public float rpm;
        /// <summary>TCS（空転を抑える装置）を入れるか。</summary>
        public bool tcs;
    }

    /// <summary>
    /// ゼロヨンの発進の仕方を、車の性能から決める（2026-12-07）。走り屋の AI と、走り終わったあとの振り返りが使う。
    ///
    /// 大きく空転するとタイヤの力が落ちる（TireModel.SpinLossFactor）ので、回転を上げすぎた発進は遅い。
    /// 「1 速で、エンジンの力がタイヤを押す力」と「加速しているときに駆動輪が出せる力」の比（LaunchForceRatio）で決める:
    ///  ・4WD: 回転の上限まで・TCS なし（4 輪で押すので、回転を下げると、つないだ瞬間にエンジンの回転が引き下げられて遅い。
    ///    4WD は TCS を入れると、どの車でも遅かった。フルチューンの Ikazuchi 4WD だけは 5500rpm が上限より 0.16 秒速く、比では決めきれない）
    ///  ・1 速のいちばん大きい比が TcsRatio を超える力の強い車: TCS を入れて、いちばん低い回転（2000rpm）から
    ///    （どの回転で発進しても、つないだあとに大きく空転するため）
    ///  ・それ以外: 比が HookUpRatio（前輪駆動は HookUpRatioFF、ミッドシップは HookUpRatioMR）を超えない、いちばん高い回転から
    /// 値は、全部の車（とチューンした車）でゼロヨンを走らせて決めた（VehicleScenarioTests の「発進の目安どおりなら」のテストで、
    /// いちばん速い発進と比べて確かめている）。値は測って合わせたもので、物理の式から出したものではない。
    /// </summary>
    public static class LaunchAdvisor
    {
        /// <summary>この比を超える力で発進すると、つないだ瞬間に大きく空転しやすい（後輪駆動・ミッドシップ。測って決めた）。</summary>
        public const float HookUpRatio = 1.05f;
        /// <summary>
        /// 前輪駆動の HookUpRatio。前輪駆動は、加速すると重さが駆動輪（前）から離れるので、少し超えただけで急に遅くなる
        /// （Tsumuji 16V: 比 1.03 の 4500rpm が 14.96 秒、比 1.05 を超える手前の 4800rpm が 15.15 秒。2026-12-07 に測った）。
        /// </summary>
        public const float HookUpRatioFF = 1.0f;
        /// <summary>
        /// ミッドシップの HookUpRatio。比が 1 に近づくと急に遅くなる（フルチューンの Hibari MR: 比 0.94 の 4000rpm が 12.35 秒、
        /// 比 0.97 の 4500rpm が 12.53 秒。2026-12-07 に測った）。チューンしていない 2 台は、比がここまで届かない（上限まで）。
        /// </summary>
        public const float HookUpRatioMR = 0.95f;
        /// <summary>1 速のいちばん大きい比がこれを超える車は、TCS を入れて低い回転から発進する（測って決めた）。</summary>
        public const float TcsRatio = 1.45f;
        /// <summary>ガレージで決められる発進の回転のいちばん下 [rpm]（TuningSetup.LaunchRpmMin と同じ）。</summary>
        public const float LowestRpm = 2000f;

        /// <summary>
        /// 1 速で、その回転のエンジンの力がタイヤを押す力 ÷ 加速しているときに駆動輪が出せる力。
        /// 加速すると重さが後ろへ移るので、後輪駆動は出せる力が増え、前輪駆動は減る（重心の高さ ÷ ホイールベースで決まる）。
        /// </summary>
        public static float LaunchForceRatio(CarSpec spec, float rpm)
        {
            float limit = DrivenLimit(spec);
            if (limit <= 0f || spec.gearbox.ratios.Length == 0) return 0f;
            float torque = Mathf.Max(0f, spec.engine.torqueCurve.Evaluate(rpm));
            float wheelRadius = spec.drivetrain.FrontShare >= 0.999f ? spec.front.wheelRadius : spec.rear.wheelRadius;
            float force = torque * Mathf.Abs(spec.gearbox.ratios[0]) * spec.gearbox.finalDrive * spec.drivetrain.Efficiency / Mathf.Max(wheelRadius, 0.1f);
            return force / limit;
        }

        /// <summary>加速しているときに、駆動輪が出せるいちばん大きい力 [N]（止まっているときの重さ ＋ 加速で移る重さ）。</summary>
        static float DrivenLimit(CarSpec spec)
        {
            const float g = 9.81f;
            BodySpec b = spec.body;
            float front = b.mass * g * b.frontWeightRatio, rear = b.mass * g * (1f - b.frontWeightRatio);
            float hl = b.comHeight / Mathf.Max(b.wheelbase, 0.5f);
            float muF = spec.front.tire.peakFrictionLong, muR = spec.rear.tire.peakFrictionLong;
            float fs = spec.drivetrain.FrontShare;
            // 加速の力 F で、前から後ろへ F × 重心の高さ ÷ ホイールベース の重さが移る
            float rearLimit = fs >= 0.999f ? float.MaxValue : muR * rear / Mathf.Max((1f - fs) - muR * hl, 0.05f);
            float frontLimit = fs <= 0.001f ? float.MaxValue : muF * front / (fs + muF * hl);
            return Mathf.Min(rearLimit, frontLimit);
        }

        /// <summary>その車で、いちばん速いと見込める発進の仕方。</summary>
        public static LaunchPlan Plan(CarSpec spec)
        {
            EngineSpec e = spec.engine;
            if (spec.drivetrain.layout == DriveLayout.AllWheelDrive) return new LaunchPlan { rpm = 0f };
            float peak = 0f;
            for (float rpm = LowestRpm; rpm <= e.redlineRpm; rpm += 100f) peak = Mathf.Max(peak, LaunchForceRatio(spec, rpm));
            if (peak > TcsRatio) return new LaunchPlan { rpm = LowestRpm, tcs = true };
            // 低い回転から上げていき、比が HookUpRatio を超える手前の回転にする（最後まで超えなければ上限まで）
            float hookUp = spec.drivetrain.layout == DriveLayout.FrontWheelDrive ? HookUpRatioFF
                : spec.drivetrain.engine == EnginePosition.Mid ? HookUpRatioMR : HookUpRatio;
            float best = LowestRpm;
            for (float rpm = LowestRpm; rpm <= e.redlineRpm; rpm += 100f)
            {
                if (LaunchForceRatio(spec, rpm) > hookUp) return new LaunchPlan { rpm = best };
                best = rpm;
            }
            // 最後まで空転しない（力の小さい車）: いちばんトルクが出る回転の 500 手前。回転の上限まで上げてつなぐと、
            // クラッチが長く滑って、かえって遅かった（2026-12-08 に約 120 馬力にそろえた最初の 6 台で 0.2〜0.3 秒。
            // いちばん速かったのは、トルクの山の 500 手前あたり）。トルクの山が上限の近くの車（高回転型）は、ほぼ上限になる
            float torquePeak = LowestRpm, most = 0f;
            for (float rpm = LowestRpm; rpm <= e.redlineRpm; rpm += 100f)
            {
                float t = e.torqueCurve.Evaluate(rpm);
                if (t > most) { most = t; torquePeak = rpm; }
            }
            float launch = torquePeak - 500f;
            return new LaunchPlan { rpm = launch >= e.redlineRpm - 600f ? 0f : Mathf.Max(LowestRpm, launch) };
        }
    }
}
