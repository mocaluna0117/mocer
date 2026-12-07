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
}
