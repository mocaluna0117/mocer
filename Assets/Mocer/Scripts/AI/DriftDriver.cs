using Mocer.Controls;
using Mocer.Race;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.AI
{
    /// <summary>
    /// ドリフトして点を出す AI（公式のドリフト大会の相手。docs/story.md の 11 節・18 節。2026-12-16〜 試作）。
    ///
    /// いまの相手の AI（AIDriver）は、速く走るためにグリップで曲がる。ドリフトの採点（DriftScorer）で点を取るには、
    /// コーナーごとに車を横に向け、角度を保ったまま回り、次のコーナーへつなぐ走りが要る。
    /// レースの強さを変えないよう、AIDriver とは別のしくみにした（物理には触らない）。
    ///
    /// **人と同じ操作で走る**: この AI が決めるのは「キーの押し方」（曲がるキー・アクセル・ブレーキ・サイドブレーキ）だけ。
    /// それを、人がキーボードで遊ぶときと同じ操作の補助（DriveAssist。カウンターを自動で当てる・回りすぎを抑える）に通して車へ渡す。
    /// ユーザーの走りの記録（2026-12-16 に調べた）では、ドリフト中はアクセルのキーを押しっぱなしにし、曲がるキーをコーナーの向きへ
    /// 押したまま、前輪のカウンターは補助が当てていた（角度は中央 35°・速さ 42〜85km/h・ほとんど 2 速）。それと同じ形にする。
    ///
    /// 走り方:
    ///  ・直線（Grip）: 走行ラインの外側へ寄り、コーナーの手前で、ドリフトで回れる速さまで落とし、2 速まで落とす（人の Q と同じ）
    ///  ・入口（Entry）: 曲がるキーとアクセルを押したまま、サイドブレーキを一瞬引いてお尻を出す
    ///  ・コーナーの中（Hold）: アクセルは押したまま。内側へ寄りすぎたら曲がるキーをゆるめ（補助のカウンターが増えて外へ）、
    ///    外へふくらんだら押し込む。角度が深すぎたらアクセルを少し戻す
    ///  ・反対向きのコーナーが続くとき: 曲がるキーを反対へ（振り返し。採点の倍率が上がる）
    ///  ・出口（Exit）: 曲がるキーを離し、アクセルを控えて、補助に車をまっすぐに戻してもらう
    ///  ・立て直し（Recover）: コースの外へ出た・回ったときは、ゆっくり道へ戻る
    /// MonoBehaviour ではないので、テストから直接使える。
    /// </summary>
    public class DriftDriver
    {
        /// <summary>コーナーの中で目指すドリフトの角度 [度]（採点は 35〜50 度でいちばん点が高い）。</summary>
        public float targetAngle = 35f;
        /// <summary>ドリフトで回るときに使えると見込む横の力（重さの何倍）。コーナーの手前で落とす速さを決める。</summary>
        public float driftMu = 0.85f;
        /// <summary>この曲がり（1/半径）より急なコーナーは、ドリフトで回る。</summary>
        public float minDriftCurvature = 1f / 100f;
        /// <summary>コーナーの手前で減速するときの強さ [m/s²]。</summary>
        public float brakeDecel = 6f;
        /// <summary>これより速くは走らない [m/s]。</summary>
        public float maxSpeed = 160f / 3.6f;
        /// <summary>ドリフトに入ってよい速さ（ドリフトで回れる速さの何倍まで）。</summary>
        public float entrySpeedFactor = 1.1f;
        /// <summary>コーナーの中で、曲がるキーをどれだけ押すか（1 = いっぱい）。</summary>
        public float holdSteer = 0.8f;
        /// <summary>内側へ 1m 寄りすぎるごとに、曲がるキーをどれだけゆるめるか。</summary>
        public float inwardGain = 0.2f;
        /// <summary>角度が 1 度足りないごとに、曲がるキーをどれだけ押し込むか。</summary>
        public float angleSteerGain = 0.02f;
        /// <summary>コーナーの手前で、このギアまで落とす。</summary>
        public int driftGear = 2;
        /// <summary>コーナーの終わりを、何秒先の道で見るか（早めに車をまっすぐへ戻し始める）。</summary>
        public float exitLookSeconds = 0.4f;
        /// <summary>内側へのずれを、何秒先まで見込むか。</summary>
        public float inwardPredictSeconds = 1.2f;
        /// <summary>道がゆるくなるほど、曲がるキーをゆるめるか。</summary>
        public bool useTaper = true;

        public enum Phase { Grip, Entry, Hold, Exit, Recover }

        /// <summary>いまの走り方。</summary>
        public Phase State { get; private set; }
        /// <summary>いまドリフトで回っているコーナーの向き（右 = +1、左 = -1）。</summary>
        public float Direction { get; private set; }
        /// <summary>曲がる向きへ回っている角度 [度]（コーナーの内側へ鼻先が向いていれば +）。</summary>
        public float DriftAngle { get; private set; }
        /// <summary>サイドブレーキでドリフトに入った回数。</summary>
        public int Entries { get; private set; }
        /// <summary>振り返した回数。</summary>
        public int Transitions { get; private set; }
        /// <summary>立て直した回数（コースの外へ出た・回った）。</summary>
        public int Recoveries { get; private set; }
        /// <summary>いま目指している速さ [m/s]。</summary>
        public float TargetSpeed { get; private set; }
        /// <summary>直前に押したキー（テスト・調べ用）。</summary>
        public RawInput LastInput { get; private set; }

        readonly VehicleController car;
        readonly TrackPath path;
        readonly float halfWidth;
        readonly TrackProgress progress;
        readonly DriveAssist assist = new DriveAssist();
        readonly ControlProfile profile;
        float phaseTime, lowAngleTime, latVel, lastLat, sinceShift = 9f;

        const float Gravity = 9.81f;
        const float EntrySeconds = 0.3f;

        public DriftDriver(VehicleController car, TrackRuntime track, float startDistance)
        {
            this.car = car;
            path = track.Path;
            halfWidth = track.definition.HalfWidth;
            progress = new TrackProgress(path, startDistance);
            progress.Reset(startDistance);
            // 人がキーボードで遊ぶときと同じ補助。ドリフトのきっかけ補助（自動のサイドブレーキ）は使わない（自分で引く）
            profile = ControlProfile.Keyboard();
            profile.driftStart = false;
        }

        /// <summary>コースの上の場所（テスト用）。</summary>
        public TrackProgress Progress => progress;

        /// <summary>1 歩ぶんの操作を決める。</summary>
        public DriverCommand Drive(float dt)
        {
            progress.Update(car.Body.position);
            float d = progress.Distance;
            float lat = progress.Lateral;
            float v = Mathf.Max(0f, car.ForwardSpeed);
            latVel = dt > 0f ? Mathf.Clamp((lat - lastLat) / dt, -20f, 20f) : 0f;
            lastLat = lat;
            phaseTime += dt;
            sinceShift += dt;

            // 少し先のコーナー（向きと急さ）
            float ahead = Curvature(d + Mathf.Max(6f, v * 0.5f));
            float aheadSign = Mathf.Sign(ahead);
            bool cornerAhead = Mathf.Abs(ahead) > minDriftCurvature;
            float slip = car.BodySlipAngleDeg;
            DriftAngle = -slip * (State == Phase.Grip || State == Phase.Recover ? aheadSign : Direction);
            TargetSpeed = PlanSpeed(d, v);

            // コースの外へ大きく出た・回った: 立て直す
            if (State != Phase.Recover && (Mathf.Abs(lat) > halfWidth + 1f || Mathf.Abs(slip) > 95f && car.SpeedKmh > 5f))
            {
                SetState(Phase.Recover);
                Recoveries++;
            }

            var raw = new RawInput();
            bool direct = false; // true = 補助を通さず、そのまま車へ渡す
            switch (State)
            {
                case Phase.Grip:
                {
                    // コーナーが近いときは外側へ寄る（ドリフトで回る弧を大きく取る）
                    float soon = Curvature(d + Mathf.Max(20f, v * 2f));
                    float latTarget = Mathf.Abs(soon) > minDriftCurvature ? -Mathf.Sign(soon) * (halfWidth - 3f) : 0f;
                    raw.steer = Pursuit(d, v, latTarget);
                    SpeedControl(ref raw, v, TargetSpeed);
                    direct = true; // 直線は、ハンドルを直接切る（補助を通すと、道に沿う細かいハンドルが効きにくい）
                    // コーナーの手前の減速中に、2 速まで 1 段ずつ落とす（人の Q と同じ。回りすぎるギアは車のほうが受け付けない）
                    if (raw.brake > 0.1f && car.Powertrain.Gear > driftGear && sinceShift > 0.4f && Mathf.Abs(soon) > minDriftCurvature)
                    {
                        car.ShiftDown();
                        sinceShift = 0f;
                    }
                    // ドリフトで回れる速さまで落ちてから入る（速すぎるとサイドブレーキで回ってしまう）
                    if (cornerAhead && v > 30f / 3.6f && v < CornerSpeed(d) * entrySpeedFactor && Mathf.Abs(slip) < 8f)
                    {
                        Direction = aheadSign;
                        SetState(Phase.Entry);
                        Entries++;
                        assist.Reset(); // ここから補助を通す（前の操作の名残を消す）
                    }
                    break;
                }
                case Phase.Entry:
                {
                    // 曲がるキーとアクセルを押したまま、サイドブレーキを一瞬引いて、お尻を出す
                    raw.steer = Direction;
                    raw.throttle = 1f;
                    raw.handbrake = 1f;
                    if (phaseTime >= EntrySeconds || DriftAngle > targetAngle * 0.6f) SetState(Phase.Hold);
                    break;
                }
                case Phase.Hold:
                {
                    // 反対向きのコーナーが続く: 振り返す
                    if (cornerAhead && aheadSign != Direction)
                    {
                        Direction = aheadSign;
                        Transitions++;
                        SetState(Phase.Hold);
                        DriftAngle = -slip * Direction;
                    }
                    // コーナーが終わる: まっすぐに戻す
                    float exitCheck = Curvature(d + Mathf.Max(4f, v * exitLookSeconds));
                    if (Mathf.Abs(exitCheck) < minDriftCurvature * 0.5f || Mathf.Sign(exitCheck) != Direction && !cornerAhead)
                    {
                        SetState(Phase.Exit);
                        goto case Phase.Exit;
                    }
                    // 内側へ寄りすぎていれば +（いまの横の動きから、少し先の位置を見込む）。目標は内側へ 2m
                    float inward = Direction * (lat + latVel * inwardPredictSeconds - Direction * 2f);
                    float taper = 1f;
                    if (useTaper)
                    {
                        // 少し先の道がゆるいほど、曲がるキーをゆるめる（ゆるいのに同じだけ回ると、内側へ入る）
                        float k = Mathf.Abs(Curvature(d + Mathf.Max(8f, v * 0.6f)));
                        taper = Mathf.Clamp01((k - 0.5f * minDriftCurvature) / (1.5f * minDriftCurvature));
                    }
                    float key = holdSteer * taper - inwardGain * inward + angleSteerGain * (targetAngle - DriftAngle);
                    raw.steer = Direction * Mathf.Clamp(key, -0.5f, 1f);
                    raw.throttle = DriftAngle > targetAngle + 15f ? 0.6f : 1f; // 深すぎたら少し戻す
                    // 角度が抜けてしまった（グリップが戻った）: まだコーナーの中なら、もう一度サイドブレーキで入る
                    lowAngleTime = Mathf.Abs(DriftAngle) < 6f && cornerAhead ? lowAngleTime + dt : 0f;
                    if (lowAngleTime > 0.5f && v > 30f / 3.6f)
                    {
                        SetState(Phase.Entry);
                        Entries++;
                    }
                    break;
                }
                case Phase.Exit:
                {
                    // 曲がるキーを離し、アクセルを控えて、補助に車をまっすぐに戻してもらう
                    raw.steer = 0f;
                    raw.throttle = 0.5f;
                    if (Mathf.Abs(slip) < 6f) SetState(Phase.Grip);
                    else if (cornerAhead && phaseTime > 0.3f)
                    {
                        // すぐ次のコーナー: そのままドリフトでつなぐ
                        Direction = aheadSign;
                        SetState(Phase.Hold);
                    }
                    break;
                }
                case Phase.Recover:
                {
                    // ゆっくり道の真ん中へ戻る
                    raw.steer = Pursuit(d, v, 0f);
                    if (v > 30f / 3.6f) raw.brake = 0.5f;
                    else raw.throttle = 0.5f;
                    direct = true;
                    if (Mathf.Abs(lat) < halfWidth - 1f && Mathf.Abs(slip) < 10f && phaseTime > 0.5f) SetState(Phase.Grip);
                    break;
                }
            }
            LastInput = raw;
            if (direct)
            {
                // 直線・立て直し: ハンドルの割合・ペダルをそのまま渡す（お尻が流れたら、前輪を進む向きにそろえる）
                var cmd = new DriverCommand { steer = raw.steer, throttle = raw.throttle, brake = raw.brake, handbrake = raw.handbrake };
                if (Mathf.Abs(slip) > 6f)
                {
                    cmd.steer = Mathf.Clamp(car.FrontAxleSlipAngleDeg / MaxSteer, -1f, 1f);
                    cmd.throttle = Mathf.Min(cmd.throttle, 0.3f);
                }
                return cmd;
            }
            return assist.Process(profile, raw, car, dt);
        }

        void SetState(Phase next)
        {
            State = next;
            phaseTime = 0f;
            lowAngleTime = 0f;
        }

        float MaxSteer => car.spec.steering.maxAngleDeg;

        float Curvature(float distance) => path.Evaluate(path.WrapDistance(distance)).curvature;

        /// <summary>
        /// 先のコーナーを、ドリフトで回れる速さ（横の力 driftMu から）に間に合うように落とすための、いまの目標の速さ。
        /// </summary>
        float PlanSpeed(float d, float v)
        {
            float look = v * v / (2f * brakeDecel) + 30f;
            float target = maxSpeed;
            for (float x = 0f; x <= look; x += 5f)
            {
                float k = Mathf.Abs(Curvature(d + x));
                float corner = Mathf.Sqrt(driftMu * Gravity / Mathf.Max(k, 1e-4f));
                target = Mathf.Min(target, Mathf.Sqrt(corner * corner + 2f * brakeDecel * x));
            }
            return target;
        }

        /// <summary>すぐ先（40m）のコーナーを、ドリフトで回れる速さ [m/s]。</summary>
        float CornerSpeed(float d)
        {
            float k = 0f;
            for (float x = 0f; x <= 40f; x += 4f) k = Mathf.Max(k, Mathf.Abs(Curvature(d + x)));
            return Mathf.Sqrt(driftMu * Gravity / Mathf.Max(k, 1e-4f));
        }

        static void SpeedControl(ref RawInput raw, float v, float target)
        {
            if (v > target)
            {
                raw.brake = Mathf.Clamp((v - target) * 0.4f, 0f, 1f);
                raw.throttle = 0f;
            }
            else raw.throttle = Mathf.Clamp((target - v) * 0.3f + 0.3f, 0f, 1f);
        }

        /// <summary>先の点（横に latTarget ずらした所）へ向かう、曲がるキーの押し方（-1〜1。追いかけ方式）。</summary>
        float Pursuit(float d, float v, float latTarget)
        {
            float look = Mathf.Max(8f, v * 0.9f);
            TrackFrame f = path.Evaluate(path.WrapDistance(d + look));
            Vector3 local = car.transform.InverseTransformPoint(f.position + f.right * latTarget);
            float alpha = Mathf.Atan2(local.x, Mathf.Max(local.z, 0.1f));
            float wheelbase = car.spec.body.wheelbase;
            float deg = Mathf.Atan2(2f * wheelbase * Mathf.Sin(alpha), look) * Mathf.Rad2Deg;
            return Mathf.Clamp(deg / MaxSteer, -1f, 1f);
        }
    }
}
