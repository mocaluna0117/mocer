using System;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Controls
{
    /// <summary>補正をかける前の「生の入力」。</summary>
    public struct RawInput
    {
        public float steer;      // -1〜1
        public float throttle;   // 0〜1
        public float brake;      // 0〜1
        public float handbrake;  // 0〜1
        public float clutch;     // 0〜1
    }

    /// <summary>
    /// 入力デバイスごとの補正の設定。
    /// ゲームパッドは細かく加減できるので補正は弱め、キーボードは押す/離すしか無いので補正を強めにする。
    /// </summary>
    [Serializable]
    public class ControlProfile
    {
        /// <summary>設定の版。補正の初期値を見直したら上げる（古いシーンに保存された設定を、新しい初期値に置き換えるため）。</summary>
        public const int CurrentVersion = 3; // 3: ブレーキングドリフトの補助（brakeDriftMinKmh など）を足した

        [Tooltip("設定の版（自動で管理。古い版の設定は、ゲーム開始時に新しい初期値へ置き換わる）")]
        public int version;

        public SteeringFilter steering = new SteeringFilter();

        [Header("スピン抑制")]
        [Tooltip("ドリフト角が大きくなりすぎたとき、自動でアクセルを戻す強さ。0=なし 〜 1=強い")]
        [Range(0f, 1f)] public float spinGuard = 0.6f;

        [Tooltip("アクセルを戻し始めるドリフト角 [度]")]
        public float spinGuardStartDeg = 28f;

        [Tooltip("ここまで角度が増えるとアクセルを完全に戻す、その幅 [度]")]
        public float spinGuardRangeDeg = 22f;

        [Header("滑りやすい路面への対応")]
        [Tooltip("雨・すり減ったタイヤ・熱ダレなどで後輪のグリップが落ちているとき、スピン抑制を早め・強めに効かせる。\n乾いた路面・新品タイヤでは何も変わらない")]
        public bool adaptToGrip = true;

        [Header("発進・低速の空転抑制")]
        [Tooltip("低速で駆動輪が空転しすぎたとき、自動でアクセルを戻す強さ。0=なし 〜 1=強い。\n速度が上がると効かなくなるので、ドリフト中のホイールスピンは妨げない")]
        [Range(0f, 1f)] public float launchTraction = 0.5f;

        [Header("ペダルのなめらか化（キーボード用）")]
        [Tooltip("アクセル/ブレーキが踏み込まれる速さ [1/秒]。0なら入力そのまま")]
        public float pedalRise = 0f;

        [Tooltip("アクセル/ブレーキが戻る速さ [1/秒]。0なら入力そのまま")]
        public float pedalFall = 0f;

        [Tooltip("ブレーキの上限。ABSを切って走るとき、キーボードでロックしにくくしたい場合に下げる")]
        [Range(0.3f, 1f)] public float maxBrake = 1f;

        [Tooltip("ドリフト中（ドリフト角が大きいとき）にアクセルが戻る速さ [1/秒]。0なら pedalFall のまま。\n" +
                 "キーボードで↑を一瞬離しただけでドリフトが終わらないよう、ゆっくり戻す")]
        public float driftPedalFall = 0f;

        [Header("ドリフトのきっかけ補助")]
        [Tooltip("コーナーで曲がる向きのキーと↑を押し続けたとき、自動でサイドブレーキを一瞬引いてお尻を出す。\n" +
                 "実際のドリフトでも使う方法（サイドブレーキで後輪を一瞬止め、離した瞬間にクラッチがつながる勢いで後輪を空転させる）")]
        public bool driftStart = false;

        [Tooltip("自動で引くサイドブレーキの長さ [秒]")]
        public float driftStartPulse = 0.2f;

        [Tooltip("きっかけ補助を使い始める速さ [km/h]（ふだん）。遅いと引かなくても回りやすく、回りすぎを防ぐため")]
        public float driftStartMinKmh = 45f;

        [Tooltip("ブレーキで減速した直後（ブレーキングドリフト）に、きっかけ補助を使い始める速さ [km/h]。\n" +
                 "ブレーキで減速した直後は、ヘアピンのような遅いコーナーでもお尻を出すきっかけが要るため、低い速さから使う")]
        public float brakeDriftMinKmh = 32f;

        [Tooltip("ブレーキを離してから、この時間 [秒] のうちは「ブレーキで減速した直後」とみなす")]
        public float brakeDriftWindow = 1f;
        /// <summary>ゲームパッド向けの初期設定。</summary>
        public static ControlProfile Gamepad()
        {
            return new ControlProfile
            {
                version = CurrentVersion,
                steering = new SteeringFilter(), // SteeringFilter の初期値がゲームパッド向け
                spinGuard = 0.6f,
                spinGuardStartDeg = 32f
            };
        }

        /// <summary>キーボード向けの初期設定。</summary>
        public static ControlProfile Keyboard()
        {
            return new ControlProfile
            {
                version = CurrentVersion,
                steering = new SteeringFilter
                {
                    deadzone = 0f,
                    curve = 1f,
                    inputRise = 4f,
                    inputFall = 9f,
                    steerSpeedDeg = 160f,
                    counterSteerAssist = 0.9f, // 前輪はほぼ進行方向を基準にする（1にすると完全に自動）
                    catchGain = 0.12f,
                    slipAllowanceDeg = 7f,     // タイヤが一番グリップする滑り角(約8度)の手前まで
                    powerAllowanceDeg = 4f,
                    gripFadeStartDeg = 7f,     // アクセルを離している間は、後輪が滑ったら早めに切り込みを止める
                    gripFadeEndDeg = 14f,
                    driftFadeStartDeg = 28f,   // アクセルを踏んでいる間は、ドリフト角28〜45度まで許す
                    driftFadeEndDeg = 45f,
                    driftHoldInput = 0.5f,     // ドリフト中に←→を離しても、ドリフトを保つ
                    handbrakeRelease = 0.7f,   // サイドブレーキ中は前輪を自動で逆に向けすぎない
                    unwindSpeedScale = 2f      // グリップが戻ったら、カウンターを素早く戻す（振り返し防止）
                    // counterInputScale（逆向きのキーを弱める）と brakeTurnIn（ドリフト中のブレーキで曲がる向きのキーを効かせる）は、
                    // 試したが初期設定では使わない。どちらも、切り返しの遅れやスピンが増えたため（docs/pitfalls.md）
                },
                spinGuard = 0.8f,
                spinGuardStartDeg = 31f,
                launchTraction = 0.8f,
                pedalRise = 3.5f,
                pedalFall = 9f,
                driftPedalFall = 1.5f,
                driftStart = true,
                maxBrake = 1f
            };
        }
    }

    /// <summary>
    /// 生の入力に補正をかけて、車への指示（DriverCommand）を作る。
    /// MonoBehaviour ではないので、テストからも同じ処理を使える。
    /// </summary>
    public class DriveAssist
    {
        float steerAngleDeg;
        float throttle, brake;
        float lastDrift, driftRate;
        float intentTime, pulseLeft, startCooldown, sinceDrift = 99f, sinceBrake = 99f;
        bool launching = true; // 止まりかけてから、まだ速度が出ていない（発進中）か

        /// <summary>ドリフトのきっかけ補助がサイドブレーキを引いているか（表示用）。</summary>
        public bool DriftStartActive => pulseLeft > 0f;

        /// <summary>ドリフトのきっかけ補助が最後にサイドブレーキを引いてからの時間 [秒]（調査・テスト用）。</summary>
        public float SinceDriftStart { get; private set; } = 99f;

        /// <summary>スピン抑制がアクセルを絞っている割合 0〜1（表示用）。</summary>
        public float SpinGuardCut { get; private set; }

        /// <summary>発進時の空転抑制がアクセルを絞っている割合 0〜1（表示用）。</summary>
        public float TractionCut { get; private set; }

        /// <summary>後輪のグリップの落ち具合 0=いつもどおり 〜 1=大きく落ちている（表示用）。</summary>
        public float LowGrip { get; private set; }

        /// <summary>
        /// グリップの落ち具合（LowGrip）がこれ以上だと、ドリフトのきっかけ補助（自動のサイドブレーキ）はお休みする。
        /// 雨・すり減ったタイヤ・熱ダレのときに自動で引くと、立て直せずにスピンしやすいため。
        /// 後輪のグリップが新品・適温・乾いた路面の約 9 割（0.95 − 0.25×0.2）を下回ると、お休みになる。
        /// </summary>
        public const float DriftStartMaxLowGrip = 0.2f;

        /// <summary>雨のとき、これより深い角度（とその手前 8°）では、回らないようアクセルを強く戻す [度]。</summary>
        public const float EmergencyAngleDeg = 48f;

        /// <summary>雨のとき、角度がこれより速く増えていたら、回らないようアクセルを強く戻す [度/秒]。</summary>
        public const float EmergencyRateDegPerSec = 60f;

        /// <summary>グリップが落ちているので、ドリフトのきっかけ補助がお休みしているか（表示用）。</summary>
        public bool DriftStartPaused => LowGrip >= DriftStartMaxLowGrip;

        public void Reset()
        {
            steerAngleDeg = 0f;
            throttle = brake = 0f;
            lastDrift = driftRate = 0f;
            intentTime = pulseLeft = startCooldown = 0f;
            sinceDrift = sinceBrake = 99f;
            launching = true;
            SpinGuardCut = 0f;
            TractionCut = 0f;
        }

        public DriverCommand Process(ControlProfile profile, RawInput raw, VehicleController vehicle, float dt)
        {
            // 車の速さ。横を向いて滑っているときも正しく測れるよう、前方向の成分ではなく速さそのものを使う
            float speed = vehicle.SpeedKmh / 3.6f;

            // ---- ペダル（キーボードはじわっと変化させる） ----
            // ドリフト中は、アクセルを一瞬離しただけで終わらないよう、ゆっくり戻す（ブレーキを踏んだらすぐ戻す）
            bool drifting = speed > 6f && Mathf.Abs(vehicle.BodySlipAngleDeg) > 12f && raw.brake < 0.1f;
            float throttleFall = drifting && profile.driftPedalFall > 0f ? profile.driftPedalFall : profile.pedalFall;
            throttle = Smooth(throttle, Mathf.Clamp01(raw.throttle), profile.pedalRise, throttleFall, dt);
            brake = Smooth(brake, Mathf.Clamp01(raw.brake) * profile.maxBrake, profile.pedalRise, profile.pedalFall, dt);

            // 後輪のグリップの落ち具合（雨・摩耗・熱など）。スピン抑制ときっかけ補助で使う
            LowGrip = profile.adaptToGrip ? Mathf.Clamp01((0.95f - RearGripRatio(vehicle)) / 0.25f) : 0f;

            // ---- ドリフトのきっかけ補助 ----
            // すでにコーナーを曲がっている最中（横Gが出ている）に、曲がる向きのキーと↑を押し続けたら、
            // 「ドリフトしたい」とみなして、サイドブレーキを一瞬だけ自動で引く
            float handbrake = Mathf.Clamp01(raw.handbrake);
            startCooldown = Mathf.Max(0f, startCooldown - dt);
            pulseLeft = Mathf.Max(0f, pulseLeft - dt);
            float lateralG = vehicle.LocalAccelG.x; // 右へ曲がっているときは+
            // ドリフトが終わった直後（同じコーナーの中）にもう一度引くと、回りすぎて壁に当たりやすいので、少し間をあける
            sinceDrift = Mathf.Abs(vehicle.BodySlipAngleDeg) > 12f && speed > 5f ? 0f : sinceDrift + dt;
            // ブレーキで減速した直後か（ブレーキングドリフト）。そのときは、ヘアピンのような遅いコーナーでも使う
            sinceBrake = raw.brake > 0.5f ? 0f : sinceBrake + dt;
            bool afterBraking = sinceBrake < profile.brakeDriftWindow;
            float minKmh = afterBraking ? Mathf.Min(profile.brakeDriftMinKmh, profile.driftStartMinKmh) : profile.driftStartMinKmh;
            bool wantsDrift = profile.driftStart && Mathf.Abs(raw.steer) > 0.9f && raw.throttle > 0.9f && raw.brake < 0.1f
                              && speed > minKmh / 3.6f && speed < 110f / 3.6f
                              && sinceDrift > 1.5f
                              && LowGrip < DriftStartMaxLowGrip // 雨・すり減ったタイヤ・熱ダレのときは使わない（立て直せずスピンしやすいため）
                              // 曲がり始めているか（ブレーキの直後は切り始めたばかりで横Gがまだ小さいので、低めで判断する）
                              && lateralG * Mathf.Sign(raw.steer) > (afterBraking ? 0.3f : 0.45f);
            intentTime = wantsDrift ? intentTime + dt : 0f;
            SinceDriftStart += dt;
            if (intentTime > 0.15f && startCooldown <= 0f)
            {
                SinceDriftStart = 0f;
                // 遅いほど短く引く（遅いと少しのきっかけで大きく回るため）
                float slow = Mathf.InverseLerp(profile.driftStartMinKmh, minKmh, speed * 3.6f);
                pulseLeft = profile.driftStartPulse * Mathf.Lerp(1f, 0.6f, slow);
                startCooldown = 2f;
                intentTime = 0f;
            }
            if (pulseLeft > 0f)
            {
                handbrake = 1f;
                // 引いている間はアクセルを控えめにする。全開のままだとエンジンが吹け上がり、
                // 離した瞬間のクラッチの衝撃が強すぎて（特にパワーのある車で）スピンするため
                throttle = Mathf.Min(throttle, 0.4f);
            }

            // ---- ステアリング ----
            profile.steering.SetAngle(steerAngleDeg);
            // ドリフト中のブレーキで曲がる向きのキーを効かせる設定（brakeTurnIn）は、後輪のグリップがほぼ落ちていないときだけ使う
            // （後輪が 25% すり減って熱い程度でも、ブレーキで後ろが軽くなると回りすぎて、立て直せなかったため）
            float brakeForSteer = LowGrip < 0.05f ? Mathf.Clamp01(raw.brake) : 0f;
            float steer = profile.steering.Update(raw.steer, speed, vehicle.FrontAxleSlipAngleDeg, vehicle.RearAxleSlipAngleDeg,
                                                  vehicle.spec.steering.maxAngleDeg, dt, vehicle.spec.body.wheelbase, throttle,
                                                  handbrake, brakeForSteer);
            steerAngleDeg = profile.steering.AngleDeg;

            // ---- スピン抑制 ----
            // ドリフト角が大きい、または急に増えているとき、アクセルを自動で戻して後輪のグリップを回復させる。
            float drift = speed > 2.5f ? Mathf.Abs(vehicle.BodySlipAngleDeg) : 0f;
            float blend = 1f - Mathf.Exp(-dt / 0.1f);
            driftRate = Mathf.Lerp(driftRate, (drift - lastDrift) / Mathf.Max(dt, 1e-4f), blend);
            lastDrift = drift;

            // グリップが落ちているほど（雨など）、車が回り始めるのが速く、立て直せる余裕も小さい。
            // そこで、効き始める角度を早め、角度の増える速さにも敏感にし、最大でアクセルを全部戻せるようにする
            float rearSlip = 0f;
            foreach (WheelState w in vehicle.Wheels)
                if (w.driven) rearSlip = Mathf.Max(rearSlip, w.slipRatio);

            // 雨（グリップが落ちている）ときの強さ（2026-12-09 に作り直した）:
            //  ・ふだん（ドリフトを続けている）: 乾いた道より少し強いくらい。効き始め −6°・強さ +0.15 まで・空転では 3 割まで
            //  ・回りそうなとき（角度がとても深い・角度が急に増えている）だけ、前の強さ（効き始め −12°・最大で全部戻す・空転でも戻す）
            // 前は「曲がる向きのキーを押したまま」を雑な操作とみなして強く効かせていたが、キーボードでは、曲がる向きのキーを押したまま
            // ドリフトし、カウンターは補助が当てるのがふつうの遊び方なので、雨のドリフトでアクセルの 8〜9 割を削っていた
            // （ユーザーの試走「やはりドリフト中にアクセルを踏んでも全くと言っていいほど、推進力がなくてドリフトができません」）
            //  ・ドリフト補助が入（はじめての人向け）のときは、いつも前の強さ（雑な操作でも回らないことを先にする）。
            //    ユーザーはドリフト補助を切って遊んでいる（走りの記録）。同じキーの押し方でも、補助の入・切で分ける
            float danger = profile.driftStart ? 1f
                : Mathf.Clamp01(Mathf.Max((drift - (EmergencyAngleDeg - 8f)) / 8f, (driftRate - EmergencyRateDegPerSec) / 40f));
            // ドリフト補助が切のときは、回りそうなときの強め方も半分にする（2026-12-11、ユーザーが「雨の補助を弱める」を選んだ。
            // 3 回目の試走で、雨のドリフトの 40° より深い所では、補助がアクセルを 9 割〜全部戻していた。前へ進むかわりに、回りやすくなる）
            float careless = LowGrip * danger * (profile.driftStart ? 1f : 0.5f); // 前の強さで効かせる割合
            // ふだんの、少しだけ強める割合。ドリフト補助を切っているときは、逆向きのキーで自分でカウンターを当てているときだけ強める
            // （強めないと、キーで当てるカウンターでは回った）。曲がる向きのキーを押したまま（カウンターは補助が当てる。キーボードのふつうの
            // ドリフト）は強めない（強めると、アクセルを 4〜5 割削って 4km/h まで遅くなった。2026-12-09）。
            // ←→ を離しているときも強めない（2026-12-11。3 回目の試走で、雨の 30〜40° のドリフトの半分近くはキーを離していて、そのとき
            // 補助がアクセルを平均 56% 削っていた（乾いた道は 13%）。ユーザー: 「あまりにもアクセルが効かなさすぎる」）
            bool counteringByKey = raw.steer * vehicle.RearAxleSlipAngleDeg > 0.1f; // 逆向き（滑っている側）のキーで自分でカウンター
            float controlled = LowGrip * (1f - danger) * (profile.driftStart || counteringByKey ? 1f : 0f);
            float start = profile.spinGuardStartDeg - 12f * careless - 6f * controlled;
            float rateScale = Mathf.Lerp(150f, 70f, careless) - 40f * controlled;
            float over = (drift - start) / Mathf.Max(profile.spinGuardRangeDeg, 1f) + Mathf.Max(0f, driftRate) / rateScale;
            float strength = 0f, wheelspin = 0f;
            if (profile.spinGuard > 0f)
            {
                strength = Mathf.Lerp(profile.spinGuard, 1f, careless);
                strength = Mathf.Lerp(strength, Mathf.Min(1f, profile.spinGuard + 0.15f), controlled);
                // 滑りやすい路面では、後輪の空転そのものも抑える（空転すると横に踏ん張れなくなるため）。操っているときは 3 割まで
                wheelspin = careless * Mathf.Clamp01((rearSlip - 0.35f) / 0.4f)
                          + 0.3f * controlled * Mathf.Clamp01((rearSlip - 0.5f) / 0.5f);
            }
            SpinGuardCut = Mathf.Max(strength * Mathf.Clamp01(over), wheelspin);

            // ---- 発進・低速の空転抑制 ----
            // 止まった状態からアクセル全開にすると後輪が激しく空転し、少しでもハンドルを切っているとその場で回ってしまう。
            // 発進して速度が出るまで（約50km/hまで）のあいだだけ、空転しすぎたらアクセルを戻す。
            // 走ってきてブレーキで減速したとき（ヘアピンなど）は「発進」ではないので効かせない。
            // 効かせると、ヘアピンの出口でアクセルを踏んでも後輪が滑らず、ドリフトが始まらない（ブレーキングドリフトができない）
            if (speed < 3f) launching = true;
            else if (speed > 14f) launching = false;
            float lowSpeed = launching ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(6f, 14f, speed)) : 0f;
            float targetCut = profile.launchTraction * lowSpeed * Mathf.Clamp01((rearSlip - 0.2f) / 0.4f);
            // 急に戻すとガクガクするので、戻すのは速く・踏み直すのはゆっくり
            TractionCut = Mathf.MoveTowards(TractionCut, targetCut, (targetCut > TractionCut ? 12f : 4f) * dt);

            return new DriverCommand
            {
                steer = steer,
                throttle = throttle * (1f - Mathf.Max(SpinGuardCut, TractionCut)),
                brake = brake,
                handbrake = handbrake,
                clutch = Mathf.Clamp01(raw.clutch)
            };
        }

        /// <summary>
        /// 駆動輪（後輪）のグリップが、乾いた路面・新品・適温のときの何倍か。
        /// 雨・摩耗・温度・ハイドロプレーニング・路面の種類（芝など）をまとめて反映する。
        /// </summary>
        /// <param name="courseWetness">
        /// true なら、いまタイヤの下にある路面ではなく「コース全体のぬれ具合と水の深さ」で考える。
        /// 雨の日でもトンネルの中だけは乾いているので、いまの路面だけを見ると、トンネルを出た先のぬれたカーブまで
        /// 乾いたつもりで速さを決めてしまう（AI が大雨のトンネルの出口でスピンした）。先の道の速さを決めるときに使う。
        /// 水の深さは、ふつうの路面のぶん（水たまりの区間は深くなるが、そこまでは見ない）。
        /// </param>
        public static float RearGripRatio(VehicleController vehicle, bool courseWetness = false)
        {
            float sum = 0f;
            int count = 0;
            foreach (WheelState w in vehicle.Wheels)
            {
                if (!w.driven || w.tire == null) continue;
                TireConditions conditions = w.conditions;
                if (courseWetness)
                {
                    conditions.wetness = Mathf.Max(conditions.wetness, vehicle.trackWetness);
                    // いまの速さで、ふつうのぬれた路面を走ったときのハイドロプレーニング（タイヤが水に浮く度合い）
                    float floating = TireModel.HydroplaningAmount(w.tire, Mathf.Abs(w.vLong), vehicle.waterDepthMm, conditions.wear);
                    conditions.hydroplaning = Mathf.Max(conditions.hydroplaning, floating);
                }
                sum += TireModel.GripMultiplier(w.tire, w.tire.referenceLoad, conditions);
                count++;
            }
            return count > 0 ? sum / count : 1f;
        }

        static float Smooth(float current, float target, float rise, float fall, float dt)
        {
            float rate = target > current ? rise : fall;
            return rate > 0f ? Mathf.MoveTowards(current, target, rate * dt) : target;
        }
    }
}
