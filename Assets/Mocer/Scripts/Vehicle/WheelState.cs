using UnityEngine;

namespace Mocer.Vehicle
{
    /// <summary>
    /// 車輪1つ分の状態と計算。
    /// 「回転の速さ(omega)」を持ち、路面との速度差からタイヤの力を求める。
    /// MonoBehaviour ではないので、テストから単体で動かせる。
    /// </summary>
    public class WheelState
    {
        // ---- 固定の値（車の仕様から決まる） --------------------------------
        public string name;
        public float radius = 0.316f;    // タイヤ半径 [m]
        public float inertia = 1.1f;     // 回転のしにくさ（慣性モーメント）[kg·m²]
        public TireParams tire;
        public bool driven;              // 駆動輪か（エンジンの力が伝わるか）
        public float driveShare;         // エンジンの力のうち、この車輪に配る割合（後輪駆動なら後輪が0.5ずつ）
        public bool steered;             // 操舵輪か（ハンドルで向きが変わるか）

        // ---- 物理ステップごとに車体側から渡される値 --------------------------
        public bool grounded;            // 接地しているか
        public float load;               // タイヤにかかる荷重 [N]
        public float vLong;              // 接地点がタイヤの前方向へ進む速さ [m/s]
        public float vLat;               // 接地点がタイヤの右方向へ滑る速さ [m/s]
        public float brakeTorque;        // ブレーキが出せる最大トルク [N·m]
        public TireConditions conditions;
        public float stepDt = 0.01f;     // 物理ステップの長さ [s]（低速時の安定化に使う）

        // ---- 状態 ----------------------------------------------------------
        public float omega;              // 回転の速さ [rad/s]（+で前進方向）
        public float lagTanAlpha;        // 応答の遅れを入れた滑り角の tan（横力の計算に使う）
        public float spinAngle;          // 見た目用の回転角 [rad]

        // ---- 結果（車体に加える力とテレメトリ） ------------------------------
        public float fx;                 // 前後力 [N]
        public float fy;                 // 横力 [N]
        public float slipRatio;          // スリップ率
        public float slipAngleRad;       // スリップ角 [rad]
        public float compression;        // サスペンションの縮み量 [m]（設計位置=0）
        public Vector3 contactPoint;     // 接地点（ワールド座標）
        public Vector3 contactNormal;    // 路面の向き
        public Vector3 forwardDir;       // タイヤの前方向（路面に沿う）
        public Vector3 sideDir;          // タイヤの右方向（路面に沿う）

        /// <summary>
        /// スリップを計算するときの分母に使う速度の下限 [m/s]。
        /// 停止付近では「速度で割る」計算が発散するため、これより遅いときはこの値で割る。
        /// </summary>
        public const float MinSlipSpeed = 3f;

        /// <summary>
        /// 滑りで発生している熱 [W]。力 × 滑っている速さ（前後と横の合計）。
        /// タイヤが路面をこすっている激しさを表し、温度上昇と摩耗のもとになる。
        /// </summary>
        public float SlidePower
        {
            get
            {
                if (!grounded) return 0f;
                float slipLong = omega * radius - vLong; // 回転と路面の速度差
                return Mathf.Abs(fx * slipLong) + Mathf.Abs(fy * vLat);
            }
        }

        /// <summary>路面に対してタイヤがこすれる速さ [m/s]（横すべり ＋ 回転と進む速さの差）。</summary>
        public float RubSpeed
        {
            get
            {
                float slipLong = omega * radius - vLong;
                return Mathf.Sqrt(vLat * vLat + slipLong * slipLong);
            }
        }

        /// <summary>いまの滑りが「いちばんグリップする滑り」の何倍か（TireModel.SlipToPeak）。</summary>
        public float SlipToPeak => tire != null ? TireModel.SlipToPeak(tire, slipRatio, slipAngleRad) : 10f;

        /// <summary>
        /// ゴムが本当に路面をこすって滑っている速さ [m/s]。煙とタイヤの跡に使う。
        /// 限界の手前のずれ（ゴムのよじれ）は数えないので、速いときの ABS のブレーキや、限界ぎりぎりのコーナリングでは小さい。
        /// </summary>
        public float SlidingSpeed => RubSpeed * TireModel.SlidingShare(SlipToPeak);

        /// <summary>タイヤが鳴く元になる速さ [m/s]。限界の少し手前から数える（音に使う）。</summary>
        public float SquealSpeed => RubSpeed * TireModel.SquealShare(SlipToPeak);

        /// <summary>このタイヤが出せる力のうち、いま何割使っているか（1以上で限界）。</summary>
        public float GripUsage
        {
            get
            {
                if (load <= 1f || tire == null) return 0f;
                float grip = TireModel.GripMultiplier(tire, load, conditions);
                float nx = fx / (tire.peakFrictionLong * grip * load);
                float ny = fy / (tire.peakFrictionLat * grip * load);
                return Mathf.Sqrt(nx * nx + ny * ny);
            }
        }

        /// <summary>スリップ率を求める。回転の速さと路面の速さの差を、速度で割ったもの。</summary>
        public float SlipRatioFor(float wheelOmega)
        {
            float denom = Mathf.Max(Mathf.Abs(vLong), MinSlipSpeed);
            return (wheelOmega * radius - vLong) / denom;
        }

        /// <summary>
        /// 横すべりの「応答の遅れ」を1ステップ進める（物理ステップごとに1回呼ぶ）。
        /// タイヤはゴムがたわんでから力が出るので、緩和長ぶん転がるまで横力が追いつかない。
        /// 速く走っているほど早く追いつく。
        /// </summary>
        public void UpdateLateralLag(float dt)
        {
            if (!grounded || tire == null)
            {
                lagTanAlpha = 0f;
                return;
            }
            float denom = Mathf.Max(Mathf.Abs(vLong), MinSlipSpeed);
            float target = vLat / denom;
            float length = Mathf.Max(tire.relaxationLength, 0.01f);
            // 極低速では遅れが長すぎて車がふらつくので、6m/s相当より遅くはしない
            float rate = Mathf.Max(Mathf.Abs(vLong), 6f) / length;
            lagTanAlpha += (target - lagTanAlpha) * (1f - Mathf.Exp(-rate * dt));
        }

        /// <summary>
        /// 指定した回転の速さのときにタイヤが出す力を求める。
        /// </summary>
        public void EvaluateTire(float wheelOmega, out float outFx, out float outFy)
        {
            outFx = 0f;
            outFy = 0f;
            if (!grounded || load <= 0f || tire == null) return;

            float denom = Mathf.Max(Mathf.Abs(vLong), MinSlipSpeed);
            float slipSpeed = wheelOmega * radius - vLong; // 回転と路面の速度差 [m/s]
            float kappa = slipSpeed / denom;

            TireModel.Evaluate(tire, load, kappa, lagTanAlpha, conditions, out outFx, out outFy);

            // --- 停止付近の安定化 ---
            // 速度がほぼゼロのとき、計算上の力が「1ステップで滑りを打ち消す以上」に
            // 大きくなると振動してしまう。そこで、このタイヤが支えている質量を
            // 1ステップで止められる力の半分までに抑える。走行中は効かない程度の上限。
            float massShare = load / 9.81f;
            float limit = 0.5f * massShare / Mathf.Max(stepDt, 1e-4f);
            outFx = Mathf.Clamp(outFx, -limit * Mathf.Abs(slipSpeed), limit * Mathf.Abs(slipSpeed));
            outFy = Mathf.Clamp(outFy, -limit * Mathf.Abs(vLat), limit * Mathf.Abs(vLat));
        }

        /// <summary>
        /// 「回転が少し速くなったとき、前後力がどれだけ増えるか」[N per rad/s]。
        /// 車輪の回転を安定して計算する（陰解法）ために使う。0未満にはしない。
        /// </summary>
        public float LongitudinalStiffness(float wheelOmega, float currentFx)
        {
            if (!grounded || load <= 0f) return 0f;
            const float dOmega = 0.5f;
            EvaluateTire(wheelOmega + dOmega, out float fxPlus, out _);
            return Mathf.Max(0f, (fxPlus - currentFx) / dOmega);
        }
    }
}
