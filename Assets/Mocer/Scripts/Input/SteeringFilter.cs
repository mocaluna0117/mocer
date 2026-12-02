using System;
using UnityEngine;

// 名前空間を "Input" にすると Unity 標準の Input クラスと紛らわしいので "Controls" にしている
namespace Mocer.Controls
{
    /// <summary>
    /// スティックやキーの入力を、実際の前輪の舵角に変換する。
    ///
    /// 入力をそのまま舵角にすると、高速で少し動かしただけでタイヤの限界を超えてスピンしてしまう。
    /// そこで次の補正をかける。
    ///
    ///  1. 入力のなめらか化: キーボードのような「押す/離す」だけの入力を、じわっと変化させる。
    ///  2. 感度カーブ: スティックの中央付近を鈍くして、細かい操作をしやすくする。
    ///  3. カウンターステア補助: 前輪を「いま進んでいる方向」へ自動で向ける。
    ///     実車でもハンドルから手を離すと前輪は進行方向を向こうとする（セルフアライニング）。
    ///     入力は「進行方向から、さらに何度切るか」＝前輪の滑り角 の指示になる。
    ///     タイヤは滑り角が約8度のとき一番グリップするので、それ以上切っても曲がらず滑るだけ。
    ///     だから入力で切れる角度は、その付近までに制限する。
    ///  4. 切り込みの抑制: 後輪が滑り始めたら、滑りを増やす方向の入力を自動で弱める。
    ///     これが無いと、前輪だけが曲がり続けて後ろが回り込み、スピンする。
    ///     アクセルを踏んでいる間は「ドリフトしたい」とみなして、深い角度まで許す。
    ///  5. 滑りの速さへの反応: 急に滑り出したら、その速さに応じて素早くカウンターを当てる。
    ///  6. 舵の速さの制限: 一瞬で切れないようにする。
    /// </summary>
    [Serializable]
    public class SteeringFilter
    {
        [Header("入力")]
        [Tooltip("スティックの遊び（この量までは入力なしとみなす）")]
        [Range(0f, 0.3f)] public float deadzone = 0.08f;

        [Tooltip("感度カーブ。1=そのまま、大きいほど中央付近が鈍くなる")]
        [Range(1f, 3f)] public float curve = 1.6f;

        [Tooltip("入力が増える速さ [1/秒]。0ならなめらか化しない（キーボード用）")]
        public float inputRise = 0f;

        [Tooltip("入力が戻る速さ [1/秒]。0ならなめらか化しない（キーボード用）")]
        public float inputFall = 0f;

        [Tooltip("舵が動く速さ [度/秒]")]
        public float steerSpeedDeg = 170f;

        [Tooltip("カウンターを戻す（前輪を進行方向へ向け直す）ときの速さの倍率。\n" +
                 "後輪のグリップが急に戻ったときにカウンターが残っていると、お尻が反対へ振られる（振り返し）ため、戻すのは速くする")]
        public float unwindSpeedScale = 1f;

        [Header("カウンターステア補助")]
        [Tooltip("補助の強さ。0=なし（全部自分で当てる）〜 1=前輪が常に進行方向を基準にする")]
        [Range(0f, 1f)] public float counterSteerAssist = 0.85f;

        [Tooltip("急に滑り出したときに追加で当てるカウンターの量 [度 / (度/秒)]")]
        public float catchGain = 0.10f;

        [Header("入力で切れる角度")]
        [Tooltip("進行方向から切れる角度 [度]。タイヤが一番グリップする滑り角(約8度)が目安。小さいほど穏やか")]
        public float slipAllowanceDeg = 9f;

        [Tooltip("アクセルを踏んでいるときだけ追加で切れる角度 [度]")]
        public float powerAllowanceDeg = 4f;

        [Header("切り込みの抑制（後輪の滑り角 [度] で判断）")]
        [Tooltip("アクセルを離しているとき、後輪がこの角度まで滑ったら切り込みを弱め始める")]
        public float gripFadeStartDeg = 8f;
        [Tooltip("アクセルを離しているとき、この角度で切り込みを完全に止める")]
        public float gripFadeEndDeg = 16f;
        [Tooltip("アクセル全開のとき、後輪がこの角度まで滑ったら切り込みを弱め始める")]
        public float driftFadeStartDeg = 28f;
        [Tooltip("アクセル全開のとき、この角度で切り込みを完全に止める")]
        public float driftFadeEndDeg = 45f;

        [Header("ドリフトのしやすさ")]
        [Tooltip("ドリフト中（アクセルを踏んで後輪が滑っている間）に←→を離したとき、ドリフトを保つために自動で残す切り込みの量（0〜1）。\n" +
                 "0 だと前輪がまっすぐ進行方向を向いて、ドリフトがすぐ終わる。キーボード向け")]
        [Range(0f, 1f)] public float driftHoldInput = 0f;

        [Tooltip("サイドブレーキを引いている間、カウンターステア補助を弱める割合（0〜1）。\n" +
                 "補助が強いままだと、前輪が自動で逆を向いてしまい、サイドブレーキで車の向きを変えられない")]
        [Range(0f, 1f)] public float handbrakeRelease = 0f;

        [Tooltip("ドリフト中に、逆向きのキー（カウンターの向き）を押したときに足す切れ角の割合（0〜1）。1 だと弱めない。\n" +
                 "カウンターは補助が自動で当てているので、目いっぱい足すと当てすぎてドリフトが終わることがある。\n" +
                 "ただし弱めると、切り返しが遅れ、回りすぎたときに立て直しにくくなる（試した結果、初期設定は 1 のまま）")]
        [Range(0f, 1f)] public float counterInputScale = 1f;

        [Tooltip("アクセル（またはサイドブレーキ）でドリフトしている途中にブレーキを踏んだとき、曲がる向きのキーを効かせるか（0〜1）。\n" +
                 "0 だと、ブレーキ中は後輪が滑ると曲がる向きのキーが止まり、補助のカウンターだけになってドリフトが終わる。\n" +
                 "1 にするとドリフトが続いたまま内側へ向くが、タイヤが少し減っているだけで回りすぎてスピンしやすい（初期設定は 0）")]
        [Range(0f, 1f)] public float brakeTurnIn = 0f;

        [Tooltip("ドリフト中のブレーキで、曲がる向きのキーを弱め始める後輪の滑り角 [度]")]
        public float brakeFadeStartDeg = 28f;

        [Tooltip("ドリフト中のブレーキで、曲がる向きのキーを完全に止める後輪の滑り角 [度]。\n" +
                 "ブレーキ中はアクセルを戻すスピン抑制が効かないので、回りすぎる前に止める")]
        public float brakeFadeEndDeg = 45f;

        /// <summary>現在の舵角 [度]。</summary>
        public float AngleDeg { get; private set; }

        // アクセルかサイドブレーキでドリフトに入っていて、まだ後輪が滑っているか（ブレーキ中の切り込みを許すかの判断に使う）
        bool inPowerDrift;

        float smoothedInput;
        float lastRearSlip, rearSlipRate;

        public void Reset()
        {
            AngleDeg = 0f;
            smoothedInput = 0f;
            lastRearSlip = rearSlipRate = 0f;
            inPowerDrift = false;
        }

        /// <summary>舵角を引き継ぐ（入力デバイスを切り替えたときに舵が飛ばないようにする）。</summary>
        public void SetAngle(float angleDeg) { AngleDeg = angleDeg; }

        /// <summary>
        /// 入力から舵角を更新して、-1〜1（最大舵角に対する割合）で返す。
        /// 滑り角は「進行方向が車の向きより右なら+」。右コーナーでお尻が外へ流れているときは-になる。
        /// </summary>
        /// <param name="rawInput">スティックやキーの左右 -1〜1</param>
        /// <param name="speed">車の速さ [m/s]（向きに関係なく、進んでいる速さ）</param>
        /// <param name="frontSlipAngleDeg">前軸の位置での横すべり角 [度]</param>
        /// <param name="rearSlipAngleDeg">後軸の位置での横すべり角 [度]</param>
        /// <param name="maxAngleDeg">前輪の最大舵角 [度]</param>
        /// <param name="dt">経過時間 [s]</param>
        /// <param name="wheelbase">ホイールベース [m]</param>
        /// <param name="throttle">アクセルの踏み具合 0〜1</param>
        /// <param name="handbrake">サイドブレーキ 0〜1。引いている間は「向きを変えたい」とみなす</param>
        /// <param name="brake">ブレーキ 0〜1（ドリフト中のブレーキで、曲がる向きのキーを効かせるかの判断に使う）</param>
        public float Update(float rawInput, float speed, float frontSlipAngleDeg, float rearSlipAngleDeg,
                            float maxAngleDeg, float dt, float wheelbase = 2.5f, float throttle = 0f, float handbrake = 0f,
                            float brake = 0f)
        {
            throttle = Mathf.Clamp01(throttle);
            handbrake = Mathf.Clamp01(handbrake);
            // 「お尻を出したい」度合い。アクセルを踏んでいるか、サイドブレーキを引いているとき
            float intent = Mathf.Max(throttle, handbrake);

            // アクセルかサイドブレーキでドリフトに入ったか。後輪の滑りが収まったら終わり
            float rearSlideNow = Mathf.Abs(rearSlipAngleDeg);
            if (intent > 0.5f && rearSlideNow > 15f) inPowerDrift = true;
            else if (rearSlideNow < 8f) inPowerDrift = false;
            // ドリフトの途中でブレーキを踏んだときは、ドリフトを続けたいとみなして、曲がる向きのキーを効かせる（4. で使う）。
            // （グリップで走っているときのブレーキは、これまでどおり。後輪が滑り始めたら切り込みを止めて、スピンを防ぐ）
            bool brakeTurn = brakeTurnIn > 0f && inPowerDrift && brake > 0.1f;

            // 1. 入力のなめらか化（キーボード用）。戻すときや逆方向へは素早く
            if (inputRise > 0f || inputFall > 0f)
            {
                bool returning = Mathf.Abs(rawInput) < Mathf.Abs(smoothedInput) || rawInput * smoothedInput < 0f;
                float rate = returning ? inputFall : inputRise;
                smoothedInput = rate > 0f ? Mathf.MoveTowards(smoothedInput, rawInput, rate * dt) : rawInput;
            }
            else
            {
                smoothedInput = rawInput;
            }

            // 2. 遊びと感度カーブ
            float magnitude = Mathf.InverseLerp(deadzone, 1f, Mathf.Abs(smoothedInput));
            float input = Mathf.Sign(smoothedInput) * Mathf.Pow(magnitude, curve);

            // 補助は低速では効かせない（低速では普通のハンドルとして動く）
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 8f, speed));

            // ドリフトの維持: アクセルを踏んで後輪が滑っているときに←→を離したら、ドリフトしている向きへ少し切り込みを残す。
            // 前輪がまっすぐ進行方向を向くと、前輪が横に踏ん張らず、後輪の力だけで車がまっすぐに戻ってしまうため
            if (driftHoldInput > 0f && Mathf.Abs(input) < 0.05f)
            {
                float sliding = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 15f, Mathf.Abs(rearSlipAngleDeg)));
                input = -Mathf.Sign(rearSlipAngleDeg) * driftHoldInput * sliding * throttle * fade;
            }

            // 3. カウンターステア補助。大きく滑ったら補助を最大まで強める
            float bigSlide = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(15f, 35f, Mathf.Abs(frontSlipAngleDeg)));
            float assist = Mathf.Lerp(counterSteerAssist, 1f, bigSlide) * fade * (1f - handbrakeRelease * handbrake);
            float assistAngle = assist * frontSlipAngleDeg;

            // 4. 切り込みの抑制: 後輪の滑りを増やす方向の入力を、滑り角に応じて弱める
            float rearSlide = Mathf.Abs(rearSlipAngleDeg);
            bool steeringIntoSlide = input * rearSlipAngleDeg < 0f;
            if (steeringIntoSlide)
            {
                float start = Mathf.Lerp(gripFadeStartDeg, driftFadeStartDeg, intent);
                float end = Mathf.Lerp(gripFadeEndDeg, driftFadeEndDeg, intent);
                if (brakeTurn)
                {
                    // ドリフト中のブレーキ: 弱め始める角度を、ブレーキ用の値まで広げる
                    start = Mathf.Lerp(start, Mathf.Max(start, brakeFadeStartDeg), brakeTurnIn);
                    end = Mathf.Lerp(end, Mathf.Max(end, brakeFadeEndDeg), brakeTurnIn);
                }
                input *= 1f - fade * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, rearSlide));
            }

            // 4b. カウンターの当てすぎを防ぐ: 後輪が滑っているときに逆向き（カウンターの向き）のキーを押したら、足す量を弱める。
            // カウンターの基本は補助（3.）が当てているので、キーは「少し多めに当てる」くらいにする
            if (counterInputScale < 1f && input * rearSlipAngleDeg > 0f)
            {
                float sliding = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 15f, rearSlide));
                input *= Mathf.Lerp(1f, counterInputScale, sliding * fade);
            }

            // 入力で切れる角度。補助が受け持たない分だけ、旋回に必要な舵角（速度の2乗に反比例）を足す
            float v = Mathf.Max(speed, 1f);
            float neededDeg = Mathf.Atan(wheelbase * 9.81f / (v * v)) * Mathf.Rad2Deg;
            float range = (1f - counterSteerAssist * fade) * neededDeg
                          + Mathf.Lerp(maxAngleDeg, slipAllowanceDeg + powerAllowanceDeg * throttle, fade);
            range = Mathf.Min(range, maxAngleDeg);

            // 5. 滑りの速さへの反応（滑りが増えていれば強く当て、収まってきたら早めに戻す）
            float blend = 1f - Mathf.Exp(-dt / 0.08f);
            rearSlipRate = Mathf.Lerp(rearSlipRate, (rearSlipAngleDeg - lastRearSlip) / Mathf.Max(dt, 1e-4f), blend);
            lastRearSlip = rearSlipAngleDeg;
            float catchAngle = catchGain * fade * Mathf.Clamp(rearSlipRate, -200f, 200f);

            float target = Mathf.Clamp(assistAngle + catchAngle + input * range, -maxAngleDeg, maxAngleDeg);

            // 6. 舵の速さを制限して目標へ近づける。カウンターを戻す向き（進行方向へ近づける向き）は速く
            bool unwinding = Mathf.Abs(target - assistAngle) < Mathf.Abs(AngleDeg - assistAngle) && (AngleDeg - assistAngle) * (target - AngleDeg) < 0f;
            float speedLimit = steerSpeedDeg * (unwinding ? unwindSpeedScale : 1f);
            AngleDeg = Mathf.MoveTowards(AngleDeg, target, speedLimit * dt);
            return maxAngleDeg > 0f ? AngleDeg / maxAngleDeg : 0f;
        }
    }
}
