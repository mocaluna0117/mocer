using UnityEngine;

namespace Mocer.Vehicle
{
    /// <summary>
    /// 駆動系: エンジン → クラッチ → 変速機 → デフ → 後輪、の力の流れを計算する。
    ///
    /// 車輪の回転は変化がとても速いので、物理1ステップ(1/100秒)をさらに細かく分けて
    /// （サブステップ）計算する。こうしないと、ホイールスピンやロックの計算が暴れてしまう。
    ///
    /// 車輪の並びは [0]=左前, [1]=右前, [2]=左後, [3]=右後。M1では後輪駆動(FR)のみ。
    /// </summary>
    /// <summary>手でシフトダウンしたときの結果。</summary>
    public enum DownshiftResult
    {
        /// <summary>1 段下げ始めた。</summary>
        Shifted,
        /// <summary>AT で、下げると回転の上限を超えるので受け付けなかった。</summary>
        OverRev,
        /// <summary>これより下がない（バック）・車が動かせないなど。</summary>
        NotPossible,
    }

    public class Powertrain
    {
        const int FrontLeft = 0;
        const int FrontRight = 1;
        const int RearLeft = 2;
        const int RearRight = 3;
        const float RpmToRad = Mathf.PI * 2f / 60f; // rpm → rad/s
        const float RadToRpm = 60f / (Mathf.PI * 2f);

        readonly CarSpec spec;

        // ---- 状態 ----------------------------------------------------------
        /// <summary>エンジンの回転の速さ [rad/s]。</summary>
        public float EngineOmega { get; private set; }

        /// <summary>現在のギア。-1=バック, 0=ニュートラル, 1以上=前進。</summary>
        public int Gear { get; private set; } = 1;

        /// <summary>true ならATモード（自動変速）。</summary>
        public bool AutoShift = true;

        /// <summary>true の間、ATモードでも自動でシフトダウンしない（車体側が、滑っている最中などに立てる）。</summary>
        public bool HoldGear;

        /// <summary>
        /// HoldGear 中でも、アクセルを踏み込んだときのキックダウン（力の出る回転へのシフトダウン）だけは許すか。
        /// コーナリング中に踏み込んでも高いギアのままだと力が足りず、お尻を出すきっかけが作れないため。
        /// 横に滑っている最中は車体側が false にする（滑りながらの変速は挙動を乱すため）。
        /// </summary>
        public bool KickdownWhileHeld;

        /// <summary>サイドブレーキを引いたとき自動でクラッチを切るか（エンスト防止の補助）。</summary>
        public bool HandbrakeCutsClutch = true;

        /// <summary>
        /// ATモードで、ブレーキを強く踏んでいる間は早めにシフトダウンして、エンジンの回転を高めに保つか。
        /// 上手な人がブレーキしながら行う「ヒール・アンド・トウ」の代わり（スポーツ用のATも同じことをする）。
        /// 回転が下がったまま（ターボが効かない回転のまま）コーナーに入ると、アクセルを踏んでも力が出るまで時間がかかり、
        /// ブレーキで減速したあとのドリフト（ブレーキングドリフト）のきっかけが作れないため。
        /// </summary>
        public bool BrakeDownshift = true;

        /// <summary>いまのブレーキの踏み具合 0〜1（車体側が毎ステップ書き込む。ブレーキ中のシフトダウンの判断に使う）。</summary>
        public float BrakeInput;

        /// <summary>GearboxSpec.upshiftAtLimiterWhileSliding で、上限に当たり続けてから上げるまでの時間 [秒]。</summary>
        public const float LimiterUpshiftDelay = 0.3f;

        float limiterTime; // 空転しながら回転の上限に当たっている時間 [秒]

        /// <summary>
        /// ブレーキ中のシフトダウンで、落としたあとの回転がこれ以下なら1段下げる [rpm]。
        /// 「シフトアップする回転 − この値」を上限にする（車ごとに回せる回転が違うため）。
        /// </summary>
        public const float BrakeDownshiftMargin = 1000f;

        /// <summary>クラッチのつながり具合 0〜1（表示用）。</summary>
        public float ClutchEngagement { get; private set; }

        /// <summary>いま変速中か。</summary>
        public bool IsShifting => shiftTimer > 0f;

        /// <summary>レブリミッターが作動中か。</summary>
        public bool LimiterActive { get; private set; }

        /// <summary>
        /// ローンチコントロールが効いているか（回転の上限を「発進の回転」まで下げている間）。
        /// 止まっていて（<see cref="LaunchControlMaxSpeed"/> より遅い）、ドライバーがクラッチを切っている
        /// （クラッチペダルを踏んでいるか、サイドブレーキでクラッチが切れている）ときだけ効く。
        /// </summary>
        public bool LaunchControlActive { get; private set; }

        /// <summary>ローンチコントロールが効く、車の速さの上限 [m/s]（約 7km/h）。走っている最中のサイドブレーキでは効かない。</summary>
        public const float LaunchControlMaxSpeed = 2f;

        /// <summary>エンジン回転数 [rpm]。</summary>
        public float EngineRpm => EngineOmega * RadToRpm;

        /// <summary>ターボの過給の度合い 0〜1（ブースト）。アクセルを踏むと少し遅れて上がる。</summary>
        public float Boost { get; private set; }

        /// <summary>直前のステップでエンジンが出していたトルク [N·m]（表示用）。</summary>
        public float EngineTorque { get; private set; }

        float shiftTimer;       // 変速の残り時間
        int pendingGear;        // 変速後に入るギア
        float shiftCooldown;    // 連続変速を防ぐ待ち時間
        bool revMatchShift;     // いまの変速が「ブレーキ中のシフトダウン」で、回転合わせの空ぶかしをするか

        // 駆動輪の「路面の速さ」から求めた、ギア比 1 あたりのエンジン回転 [rpm] と、駆動輪の半径 [m]。
        // 毎ステップ（変速中・滑っている最中も）更新する。AT で Q を押したとき、回りすぎないかを調べるのに使う
        float roadRpmPerRatioNow;
        float drivenRadius = 0.3f;

        public Powertrain(CarSpec spec)
        {
            this.spec = spec;
            EngineOmega = spec.engine.idleRpm * RpmToRad;
            pendingGear = Gear;
        }

        public int GearCount => spec.gearbox.ratios.Length;

        /// <summary>指定ギアの総減速比（ギア比×最終減速比）。バックは負、ニュートラルは0。</summary>
        public float TotalRatio(int gear)
        {
            if (gear == 0) return 0f;
            if (gear < 0) return -spec.gearbox.reverseRatio * spec.gearbox.finalDrive;
            int i = Mathf.Clamp(gear, 1, GearCount) - 1;
            return spec.gearbox.ratios[i] * spec.gearbox.finalDrive;
        }

        // ---- 変速の操作 -----------------------------------------------------
        public void ShiftUp()
        {
            int from = IsShifting ? pendingGear : Gear;
            if (from < GearCount) BeginShift(from + 1);
        }

        /// <summary>
        /// 1 段下げる（キーボードの Q・ゲームパッドの X/□）。
        /// AT のときは、本物の AT の手動モードと同じく、下げると回転の上限を超える速さなら受け付けない
        /// （ユーザーの決定、2026-12-07。それまでは、152km/h で 3 速 → 2 速のような、回りすぎるシフトダウンもできた）。
        /// MT は自分で操作する前提なので、これまでどおり受け付ける（本物の MT も、回りすぎる所へ入れられてしまう）。
        /// </summary>
        public DownshiftResult ShiftDown()
        {
            int from = TargetGear;
            if (from <= -1) return DownshiftResult.NotPossible;
            int target = from - 1;
            if (AutoShift && target >= 1 && RoadRpm(target) > spec.engine.redlineRpm) return DownshiftResult.OverRev;
            BeginShift(target);
            return DownshiftResult.Shifted;
        }

        /// <summary>変速が終わったときに入っているギア（変速中なら、入れようとしているギア）。</summary>
        public int TargetGear => IsShifting ? pendingGear : Gear;

        /// <summary>いまの車の速さのまま、そのギアに入れたときのエンジン回転 [rpm]（車輪が滑っていないとしたとき）。</summary>
        public float RoadRpm(int gear) => roadRpmPerRatioNow * Mathf.Abs(TotalRatio(gear));

        /// <summary>そのギアで回転の上限まで回したときの車の速さ [km/h]（AT で Q を受け付ける速さの上限）。</summary>
        public float RedlineSpeedKmh(int gear)
        {
            float ratio = Mathf.Abs(TotalRatio(gear));
            if (ratio <= 0f) return 0f;
            return spec.engine.redlineRpm / ratio / RadToRpm * drivenRadius * 3.6f;
        }

        /// <summary>駆動輪の路面の速さを覚える（毎ステップ。変速中・滑っている最中も）。</summary>
        void UpdateRoadSpeed(WheelState[] wheels)
        {
            if (wheels == null || wheels.Length < 4) return;
            int a = RearLeft, b = RearRight;
            if (wheels[RearLeft].driveShare <= 0f && wheels[FrontLeft].driveShare > 0f) { a = FrontLeft; b = FrontRight; }
            drivenRadius = Mathf.Max(wheels[a].radius, 0.05f);
            float roadSpeed = 0.5f * (Mathf.Abs(wheels[a].vLong) + Mathf.Abs(wheels[b].vLong));
            roadRpmPerRatioNow = roadSpeed / drivenRadius * RadToRpm;
        }

        /// <summary>指定のギアへ変速を始める。変速中は一時的に駆動が切れる。</summary>
        public void BeginShift(int targetGear)
        {
            targetGear = Mathf.Clamp(targetGear, -1, GearCount);
            if (targetGear == Gear && !IsShifting) return;
            pendingGear = targetGear;
            shiftTimer = spec.gearbox.shiftTime;
            shiftCooldown = spec.gearbox.shiftTime + 0.35f;
            revMatchShift = false; // 回転合わせは、ブレーキ中のシフトダウンのときだけ（UpdateShifting で立てる）
        }

        /// <summary>待ち時間なしでギアを入れる（リセット時やテスト用）。</summary>
        public void SetGearImmediate(int gear)
        {
            Gear = Mathf.Clamp(gear, -1, GearCount);
            pendingGear = Gear;
            shiftTimer = 0f;
            revMatchShift = false;
        }

        public void ResetEngine()
        {
            EngineOmega = spec.engine.idleRpm * RpmToRad;
            LimiterActive = false;
            LaunchControlActive = false;
            Boost = 0f;
        }

        /// <summary>エンジン回転数を直接指定する（走行中の状態から始めるテスト用）。</summary>
        public void SetEngineRpm(float rpm)
        {
            EngineOmega = Mathf.Max(0f, rpm) * RpmToRad;
        }

        // ---- エンジン -------------------------------------------------------
        /// <summary>
        /// エンジンが出すトルク [N·m]。アクセルを戻すと内部抵抗でマイナス（エンジンブレーキ）になる。
        /// </summary>
        public float ComputeEngineTorque(float omega, float throttle)
        {
            EngineSpec e = spec.engine;
            float rpm = omega * RadToRpm;

            // アクセルの効き方（低い回転では、浅く踏んでも力が出る）。アイドリング維持の自動のアクセルには掛けない
            throttle = EffectiveThrottle(throttle, rpm);

            // アイドリング維持: 回転が落ちすぎたら自動で少しアクセルを開ける
            if (rpm < e.idleRpm)
                throttle = Mathf.Max(throttle, Mathf.Clamp01((e.idleRpm - rpm) / 150f));

            // レブリミッター: 上限を超えたら燃料カット。少し下がるまで復帰しない。
            // ローンチコントロールが効いている間は、上限を「発進の回転」まで下げる（しくみは同じ燃料カット）
            float limit = LaunchControlActive ? e.launchControlRpm : e.redlineRpm;
            if (rpm > limit) LimiterActive = true;
            else if (rpm < limit - 150f) LimiterActive = false;
            if (LimiterActive) throttle = 0f;

            // トルクカーブは「ブーストがかかりきった状態」の値。まだかかっていない分だけ割り引く
            float full = Mathf.Max(0f, e.torqueCurve.Evaluate(rpm)) * TurboFactor(rpm);
            float friction = e.frictionBase + e.frictionPerKrpm * rpm / 1000f;
            return throttle * (full + friction) - friction;
        }

        /// <summary>
        /// ペダルの踏み量 throttle（0〜1）から、エンジンが実際に吸える空気の割合（0〜1）を求める。
        ///
        /// アクセルは、エンジンが吸う空気を絞る弁（スロットル）を開け閉めする。
        /// 低い回転では、エンジンが 1 秒に吸いたい空気が少ないので、弁を少し開けただけで足りて、全開に近い力が出る。
        /// 高い回転では、たくさん吸いたいので、弁の開き方どおりに力が絞られる。
        /// これを「1 − (1 − 踏み量)^k」で表す。k は低い回転（アイドリング）で LowRpmProgression、回転の上限で 1（比例）。
        /// EngineSpec.throttleProgression（0〜1）で、比例（0）と本物寄り（1）の間を決める。0 なら踏み量そのまま（前と同じ）。
        /// 踏み量が 0 と 1 のときは、どの値でも 0 と 1 のまま（全開の力とエンジンブレーキは変わらない）。
        /// </summary>
        public float EffectiveThrottle(float throttle, float rpm)
        {
            EngineSpec e = spec.engine;
            float progression = Mathf.Clamp01(e.throttleProgression);
            if (progression <= 0f || throttle <= 0f || throttle >= 1f) return throttle;
            float high = Mathf.InverseLerp(e.idleRpm, e.redlineRpm, rpm); // 0 = アイドリング、1 = 回転の上限
            float k = Mathf.Lerp(1f, Mathf.Lerp(LowRpmProgression, 1f, high), progression);
            return 1f - Mathf.Pow(1f - throttle, k);
        }

        /// <summary>アイドリング付近での k（大きいほど、浅く踏んでも力が出る）。3 なら、アクセル半分で全開の約 9 割の空気。</summary>
        public const float LowRpmProgression = 3f;

        // ---- ターボ ---------------------------------------------------------
        /// <summary>その回転数で、十分待てばブーストがどこまでかかるか 0〜1。低回転では排気が弱くかからない。</summary>
        float SteadyBoost(float rpm)
        {
            EngineSpec e = spec.engine;
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(e.spoolStartRpm, e.fullBoostRpm, rpm));
        }

        /// <summary>
        /// いまのブーストで出せるトルクが、トルクカーブの何倍か。
        /// アクセルを踏んだ直後はブーストがまだ低いので1より小さく、時間がたつと1になる。
        /// </summary>
        float TurboFactor(float rpm)
        {
            EngineSpec e = spec.engine;
            if (!e.turbo) return 1f;
            float factor = (1f + e.boostGain * Boost) / (1f + e.boostGain * SteadyBoost(rpm));
            return Mathf.Min(factor, 1.05f);
        }

        /// <summary>
        /// ブーストを1ステップ進める。アクセルを踏むと遅れて上がり、戻すと下がる。
        /// 回転数が高いほど排気の勢いが強く、立ち上がりが速い。
        /// </summary>
        public void UpdateBoost(float throttle, float dt)
        {
            EngineSpec e = spec.engine;
            if (!e.turbo)
            {
                Boost = 0f;
                return;
            }
            float rpm = EngineRpm;
            // ブーストは吸う空気の量で決まるので、エンジンの力と同じ「アクセルの効き方」を使う
            float target = EffectiveThrottle(Mathf.Clamp01(throttle), rpm) * SteadyBoost(rpm);
            float tau = target > Boost
                ? e.turboLag * Mathf.Clamp(4000f / Mathf.Max(rpm, 500f), 0.6f, 2.5f)
                : 0.35f; // アクセルを戻したとき。タービンは惰性で回り続けるので、すぐには落ちない
            Boost += (target - Boost) * (1f - Mathf.Exp(-dt / Mathf.Max(tau, 0.01f)));
        }

        /// <summary>ブーストを直接指定する（テスト用）。</summary>
        public void SetBoost(float boost) { Boost = Mathf.Clamp01(boost); }

        // ---- メインの計算 ---------------------------------------------------
        /// <summary>
        /// 物理1ステップ分、駆動系と4輪の回転を進める。
        /// 結果として各 WheelState の omega / fx / fy / slipRatio が更新される。
        /// </summary>
        /// <param name="wheels">4輪（荷重や接地点の速度は呼び出し側が入れておく）</param>
        /// <param name="throttle">アクセル 0〜1</param>
        /// <param name="clutchPedal">クラッチペダル 0(つなぐ)〜1(切る)</param>
        /// <param name="handbrake">サイドブレーキ 0〜1</param>
        /// <param name="dt">物理ステップの長さ [s]</param>
        /// <param name="substeps">何分割して計算するか</param>
        public void Simulate(WheelState[] wheels, float throttle, float clutchPedal, float handbrake,
                             float dt, int substeps)
        {
            substeps = Mathf.Max(1, substeps);
            float h = dt / substeps;

            UpdateRoadSpeed(wheels);
            UpdateShifting(wheels, throttle, dt);

            // 変速中はアクセルを一瞬戻す（実車のシフト操作と同じ）
            float engineThrottle = IsShifting ? 0f : throttle;
            float ratio = IsShifting ? 0f : TotalRatio(Gear);

            // 各輪の力の合計（最後に平均して車体へ渡す）
            int n = wheels.Length;

            // 駆動輪に力を配る割合が決まっていなければ（車輪を直接作ったテストなど）、駆動輪で等分する
            int drivenCount = 0;
            float shareTotal = 0f;
            for (int i = 0; i < n; i++) if (wheels[i].driven) { drivenCount++; shareTotal += wheels[i].driveShare; }
            if (drivenCount > 0 && shareTotal <= 0f)
                for (int i = 0; i < n; i++) if (wheels[i].driven) wheels[i].driveShare = 1f / drivenCount;

            // ATの「ブレーキ中のシフトダウン」では、クラッチが切れている間に、新しいギアで回るはずの回転まで
            // 自動で空ぶかしする（回転合わせ）。合わせないと、つながった瞬間に急なエンジンブレーキがかかり、後輪がロックしかける。
            // ふつうのシフトダウン（キックダウンなど）では、これまでどおり空ぶかししない
            // （すべてのシフトダウンでやると、車の速さの落ち方が変わり、手応えが変わってしまうため）。
            // MTでは自分で操作する前提なので、何もしない
            if (revMatchShift && AutoShift && IsShifting && pendingGear > 0 && Gear > 0 && pendingGear < Gear)
            {
                float carrier = 0f;
                for (int i = 0; i < n; i++)
                    if (wheels[i].driveShare > 0f) carrier += wheels[i].driveShare * wheels[i].omega;
                float matched = Mathf.Abs(carrier * TotalRatio(pendingGear));
                engineThrottle = Mathf.Clamp01((matched - EngineOmega) / (matched * 0.08f + 1f));
            }
            for (int i = 0; i < n; i++)
            {
                wheels[i].stepDt = dt;
                wheels[i].fx = 0f;
                wheels[i].fy = 0f;
                wheels[i].UpdateLateralLag(dt);
            }

            // ローンチコントロールを効かせるか（止まっていて、ドライバーがクラッチを切っている間だけ）
            LaunchControlActive = LaunchControlArmed(wheels, clutchPedal, handbrake);

            UpdateBoost(LimiterActive ? 0f : engineThrottle, dt);

            // 駆動ロス: エンジンの力がギア・シャフト・デフを通る間に、一部が摩擦で失われる。
            // エンジンがタイヤを押しているとき（クラッチのトルクが正）だけ、タイヤに届く力を efficiency 倍にする。
            // タイヤ側からエンジンを回しているとき（エンジンブレーキ）は割り引かない
            // （本物では、こちらでも摩擦が少し足されるが、ブレーキからのドリフトの手応えが変わるので、いまは入れていない）
            float efficiency = spec.drivetrain != null ? spec.drivetrain.Efficiency : DrivetrainSpec.DefaultEfficiency(DriveLayout.RearWheelDrive);

            // サブステップ開始時点のタイヤ力
            var curFx = s_curFx;
            var effInertia = s_effInertia;
            for (int i = 0; i < n; i++)
                wheels[i].EvaluateTire(wheels[i].omega, out curFx[i], out _);

            float lastEngineTorque = 0f;
            float lastEngagement = 0f;

            for (int step = 0; step < substeps; step++)
            {
                // 1. 「実効的な回りにくさ」を求める。
                //    タイヤは回転が速くなるほど路面から押し返されるので、その分だけ回りにくい。
                //    これを足しておくと、細かく刻まなくても計算が発散しない（陰解法）。
                for (int i = 0; i < n; i++)
                {
                    WheelState w = wheels[i];
                    float k = w.LongitudinalStiffness(w.omega, curFx[i]);
                    effInertia[i] = w.inertia + h * k * w.radius;
                }

                // 2. エンジントルク
                float engineTorque = ComputeEngineTorque(EngineOmega, engineThrottle);
                lastEngineTorque = engineTorque;

                // 3. クラッチ
                //    「エンジンと駆動輪の回転を一致させるのに必要なトルク」を求め、
                //    クラッチが伝えられる上限で頭打ちにする。上限を超えた分は滑る（半クラッチ）。
                //    デフ入力の回転 = 駆動輪の回転を、配る力の割合で重み付けした平均
                //    （後輪駆動なら左右の平均。4WDも、前後に決まった割合で力を配るデフなら同じ形になる）
                float carrierOmega = 0f;
                for (int i = 0; i < n; i++)
                    if (wheels[i].driveShare > 0f) carrierOmega += wheels[i].driveShare * wheels[i].omega;
                float clutchTorque = 0f;
                float transfer = 1f; // クラッチのトルクのうち、駆動輪まで届く割合（駆動ロス）
                float engagement = ComputeClutchEngagement(carrierOmega, ratio, clutchPedal, handbrake);
                lastEngagement = engagement;
                if (ratio != 0f && engagement > 0f)
                {
                    float invCarrierInertia = 0f;
                    float carrierAccel = 0f;
                    for (int i = 0; i < n; i++)
                    {
                        float share = wheels[i].driveShare;
                        if (share <= 0f) continue;
                        invCarrierInertia += share * share * (1f / effInertia[i]);
                        // クラッチが無かった場合の、駆動輪の回転の加速度
                        carrierAccel += share * (-curFx[i] * wheels[i].radius / effInertia[i]);
                    }
                    // クラッチが無かった場合の、エンジンの回転の加速度
                    float engineAccel = engineTorque / spec.engine.inertia;
                    // 回転を一致させるのに要るトルク。分子の向き（正 = エンジンがタイヤを押す）で、駆動ロスがかかるかが決まる。
                    // 駆動ロスがかかると、タイヤ側に届く力が efficiency 倍になるので、分母の「タイヤ側の回りやすさ」の項も efficiency 倍になる
                    float mismatch = (EngineOmega - ratio * carrierOmega) / h + engineAccel - ratio * carrierAccel;
                    transfer = mismatch >= 0f ? efficiency : 1f;
                    float syncTorque = mismatch / (1f / spec.engine.inertia + transfer * ratio * ratio * invCarrierInertia);
                    float capacity = spec.gearbox.clutchMaxTorque * engagement;
                    clutchTorque = Mathf.Clamp(syncTorque, -capacity, capacity);
                }

                EngineOmega += h * (engineTorque - clutchTorque) / spec.engine.inertia;
                if (EngineOmega < 0f) EngineOmega = 0f;

                // 4. 車輪の回転を進める（駆動トルク − タイヤが路面から受ける反力）
                float driveTorque = clutchTorque * ratio * transfer; // デフに入るトルク（駆動ロスを引いたあと）。駆動輪に、決まった割合で配る
                for (int i = 0; i < n; i++)
                {
                    WheelState w = wheels[i];
                    float torque = -curFx[i] * w.radius;
                    if (w.driven) torque += w.driveShare * driveTorque;
                    w.omega += h * torque / effInertia[i];
                }

                // 5. デフの差動制限（LSD・直結）
                //    左右の回転差を無くすのに必要なトルクを求め、デフが出せる上限で頭打ちにする。
                //    駆動している車軸ごと（後輪駆動なら後ろ、FFなら前、4WDは前後とも）
                DrivetrainSpec drive = spec.drivetrain;
                float frontShare = wheels[FrontLeft].driveShare + wheels[FrontRight].driveShare;
                float rearShare = wheels[RearLeft].driveShare + wheels[RearRight].driveShare;
                if (frontShare > 0f && drive != null)
                    LockAxle(wheels, FrontLeft, FrontRight, DiffLockCapacity(drive.frontDifferential, driveTorque * frontShare), effInertia, h);
                if (rearShare > 0f)
                    LockAxle(wheels, RearLeft, RearRight, DiffLockCapacity(spec.differential, driveTorque * rearShare), effInertia, h);

                // 4WD: 前後の回転差を抑える（センターデフ・カップリング）。
                // サイドブレーキを引いている間は切る（後輪だけを止めて向きを変えられるように。ラリー車と同じ）
                if (frontShare > 0f && rearShare > 0f && drive != null && handbrake <= 0.5f)
                {
                    float capacity = drive.centerLock * Mathf.Abs(driveTorque) + drive.centerPreload;
                    float aFront = 0.25f * (1f / effInertia[FrontLeft] + 1f / effInertia[FrontRight]);
                    float aRear = 0.25f * (1f / effInertia[RearLeft] + 1f / effInertia[RearRight]);
                    float frontOmega = 0.5f * (wheels[FrontLeft].omega + wheels[FrontRight].omega);
                    float rearOmega = 0.5f * (wheels[RearLeft].omega + wheels[RearRight].omega);
                    float centerTorque = Mathf.Clamp((rearOmega - frontOmega) / (h * (aFront + aRear)), -capacity, capacity);
                    for (int i = 0; i < 2; i++) wheels[i].omega += h * 0.5f * centerTorque / effInertia[i];
                    for (int i = 2; i < 4; i++) wheels[i].omega -= h * 0.5f * centerTorque / effInertia[i];
                }

                // 6. ブレーキと転がり抵抗（どちらも「回転を止めようとする」摩擦）
                //    回転を止めるのに必要なトルクを上限として、逆回転まではさせない。
                for (int i = 0; i < n; i++)
                {
                    WheelState w = wheels[i];
                    float rolling = w.grounded && w.tire != null ? w.tire.rollingResistance * w.load * w.radius : 0f;
                    float capacity = w.brakeTorque + rolling;
                    if (capacity <= 0f) continue;
                    float stopTorque = w.omega * effInertia[i] / h;
                    float brake = Mathf.Clamp(stopTorque, -capacity, capacity);
                    w.omega -= h * brake / effInertia[i];
                }

                // 7. 進めた後の回転でタイヤ力を求め直す（これが車体に伝わる力）
                for (int i = 0; i < n; i++)
                {
                    WheelState w = wheels[i];
                    w.EvaluateTire(w.omega, out float fx, out float fy);
                    curFx[i] = fx;
                    w.fx += fx;
                    w.fy += fy;
                    w.spinAngle += w.omega * h;
                }
            }

            // サブステップの平均を、この物理ステップの力とする
            float inv = 1f / substeps;
            for (int i = 0; i < n; i++)
            {
                WheelState w = wheels[i];
                w.fx *= inv;
                w.fy *= inv;
                w.slipRatio = w.SlipRatioFor(w.omega);
                w.slipAngleRad = Mathf.Atan(w.lagTanAlpha);
                if (w.spinAngle > 1000f || w.spinAngle < -1000f) w.spinAngle %= Mathf.PI * 2f;
            }

            EngineTorque = lastEngineTorque;
            ClutchEngagement = lastEngagement;
        }

        // 毎ステップ配列を作り直さないための作業用バッファ
        static readonly float[] s_curFx = new float[4];
        static readonly float[] s_effInertia = new float[4];

        /// <summary>
        /// ローンチコントロール（発進の回転で、エンジンが回りすぎないように止めておく装置）を効かせるか。
        /// 本物の「2 ステップ」と呼ばれるものと同じく、クラッチを切っている間だけ回転の上限を下げ、
        /// クラッチをつないだ瞬間に、ふだんの上限へ戻す。
        ///  ・「発進の回転」が決めてあり、回転の上限より低い。
        ///  ・ドライバーがクラッチを切っている（クラッチペダル、またはサイドブレーキで自動で切れている）。
        ///  ・止まっている（接地している車輪の、路面の速さが <see cref="LaunchControlMaxSpeed"/> より遅い）。
        ///    走っている最中にサイドブレーキでドリフトするときなどには効かない。
        /// </summary>
        bool LaunchControlArmed(WheelState[] wheels, float clutchPedal, float handbrake)
        {
            float launchRpm = spec.engine.launchControlRpm;
            if (launchRpm <= 0f || launchRpm >= spec.engine.redlineRpm) return false;
            bool clutchCut = clutchPedal > 0.5f || (HandbrakeCutsClutch && handbrake > 0.5f);
            if (!clutchCut) return false;
            float speed = 0f;
            for (int i = 0; i < wheels.Length; i++)
                if (wheels[i].grounded) speed = Mathf.Max(speed, Mathf.Abs(wheels[i].vLong));
            return speed < LaunchControlMaxSpeed;
        }

        /// <summary>
        /// クラッチのつながり具合 0〜1 を決める（自動クラッチ）。
        ///  ・走っているとき（車輪側の回転がアイドリングより十分高い）は完全につなぐ。
        ///  ・発進時は、エンジン回転が上がるにつれて徐々につなぐ（半クラッチ）。
        ///  ・止まりかけたら切って、エンストを防ぐ。
        /// </summary>
        float ComputeClutchEngagement(float carrierOmega, float ratio, float clutchPedal, float handbrake)
        {
            if (ratio == 0f) return 0f;
            if (HandbrakeCutsClutch && handbrake > 0.5f) return 0f;

            GearboxSpec g = spec.gearbox;
            float idle = spec.engine.idleRpm;
            // 車輪側から見たエンジン回転数。ギアと逆向きに転がっているときは負になる
            float gearboxRpm = carrierOmega * ratio * RadToRpm;
            float lockByWheel = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(idle, idle + 600f, gearboxRpm));
            float launch = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(g.launchRpmStart, g.launchRpmFull, EngineRpm));
            float auto = Mathf.Max(lockByWheel, launch);
            return auto * (1f - Mathf.Clamp01(clutchPedal));
        }

        /// <summary>左右の車輪の回転差を、デフが出せる上限までのトルクで抑える。</summary>
        static void LockAxle(WheelState[] wheels, int left, int right, float lockCapacity, float[] effInertia, float h)
        {
            if (lockCapacity <= 0f) return;
            WheelState l = wheels[left], r = wheels[right];
            float invSum = 1f / effInertia[left] + 1f / effInertia[right];
            float lockTorque = (l.omega - r.omega) / (h * invSum);
            lockTorque = Mathf.Clamp(lockTorque, -lockCapacity, lockCapacity);
            l.omega -= h * lockTorque / effInertia[left];
            r.omega += h * lockTorque / effInertia[right];
        }

        /// <summary>デフが左右の回転差を抑えられる最大トルク [N·m]。driveTorque はその車軸に入るトルク。</summary>
        float DiffLockCapacity(DifferentialSpec d, float driveTorque)
        {
            switch (d.type)
            {
                case DifferentialType.Locked:
                    return float.MaxValue;
                case DifferentialType.LimitedSlip:
                    // 前進方向に押しているとき=加速側、逆=減速側（バックのときは符号が逆になる）
                    bool power = driveTorque * Mathf.Sign(TotalRatio(Gear) == 0f ? 1f : TotalRatio(Gear)) >= 0f;
                    float lockRatio = power ? d.lockPower : d.lockCoast;
                    return d.preloadTorque + lockRatio * Mathf.Abs(driveTorque);
                default:
                    return 0f;
            }
        }

        /// <summary>変速タイマーを進め、ATモードなら自動で変速する。</summary>
        void UpdateShifting(WheelState[] wheels, float throttle, float dt)
        {
            if (shiftCooldown > 0f) shiftCooldown -= dt;

            if (shiftTimer > 0f)
            {
                shiftTimer -= dt;
                if (shiftTimer <= 0f)
                {
                    shiftTimer = 0f;
                    Gear = pendingGear;
                }
                return;
            }

            if (!AutoShift || Gear < 1 || shiftCooldown > 0f) return;

            GearboxSpec g = spec.gearbox;

            // 駆動輪が空転・ロックしている間（ドリフト中、サイドブレーキ中、ブレーキでロック中）は変速しない。
            // 車輪の回転数が当てにならず、勝手にギアが変わると挙動が乱れるため。
            // （後輪駆動のときは、これまでどおり後輪の左右で判断する。ほかの駆動方式は駆動輪で）
            int a = RearLeft, b = RearRight;
            if (wheels[RearLeft].driveShare <= 0f && wheels[FrontLeft].driveShare > 0f) { a = FrontLeft; b = FrontRight; }
            WheelState wa = wheels[a], wb = wheels[b];
            float maxSlip = Mathf.Max(Mathf.Abs(wa.slipRatio), Mathf.Abs(wb.slipRatio));
            if (wheels[FrontLeft].driveShare > 0f && wheels[RearLeft].driveShare > 0f)
                maxSlip = Mathf.Max(maxSlip, Mathf.Max(Mathf.Abs(wheels[FrontLeft].slipRatio), Mathf.Abs(wheels[FrontRight].slipRatio)));
            bool sliding = maxSlip > 0.25f;
            if (sliding)
            {
                // 試し（初期値は切）: 空転したまま回転の上限に当たり続けているなら、1 段上げる
                if (g.upshiftAtLimiterWhileSliding && Gear < GearCount && throttle > 0.5f)
                {
                    limiterTime = EngineRpm > spec.engine.redlineRpm - 300f ? limiterTime + dt : 0f;
                    if (limiterTime > LimiterUpshiftDelay)
                    {
                        limiterTime = 0f;
                        BeginShift(Gear + 1);
                    }
                }
                return;
            }
            limiterTime = 0f;

            // 「路面の速さ」から、いまのギアでのエンジン回転数を求める（車輪の回転ではなく実際の車速を使う）
            float roadSpeed = 0.5f * (Mathf.Abs(wa.vLong) + Mathf.Abs(wb.vLong));
            float roadRpmPerRatio = roadSpeed / wa.radius * RadToRpm; // これにギア比を掛けると回転数になる
            float currentRpm = roadRpmPerRatio * Mathf.Abs(TotalRatio(Gear));

            // シフトアップは、ふだんは車速から求めた回転で判断する。
            // ただし、後輪が少し空転している（滑り率 0.25 未満）と、車速から求めた回転はシフトアップの回転に届かないのに、
            // エンジンは回転の上限に当たっていて、1速のまま加速しなくなることがあった（ヘアピンの立ち上がりで 58km/h のまま）。
            // そこで、クラッチがつながっていて、エンジンが回転の上限のすぐ手前まで来ていたら、それでも上げる。
            // （シフトアップの回転で判断すると、発進でわずかに空転しただけで早めに上がり、加速が遅くなったため、上限の手前にする）
            bool atLimiter = ClutchEngagement > 0.9f && EngineRpm > spec.engine.redlineRpm - 100f;
            if (Gear < GearCount && (currentRpm > g.upshiftRpm || atLimiter) && throttle > 0.1f)
            {
                BeginShift(Gear + 1);
                return;
            }

            // きついコーナリング中や横滑り中はシフトダウンしない（エンジンブレーキで後輪が流れるため）
            if (Gear > 1 && (!HoldGear || KickdownWhileHeld))
            {
                float safeRpm = g.upshiftRpm - 900f; // シフトダウン後にこれ以下なら回りすぎない
                int target = Gear;
                bool brakeShift = false;

                if (roadSpeed < 2f)
                {
                    if (!HoldGear) target = 1; // ほぼ止まっているなら一気に1速へ
                }
                else if (throttle > 0.85f && currentRpm < g.downshiftRpm + 1400f)
                {
                    // キックダウン: 踏み込んだら、力の出る回転域(約5000rpmまで)に入る一番低いギアへ落とす。
                    // 高回転すぎるギアへ落とすと、急なエンジンブレーキとホイールスピンで挙動が乱れる
                    float kickdownRpm = Mathf.Min(safeRpm, 5000f);
                    while (target > 1 && roadRpmPerRatio * TotalRatio(target - 1) < kickdownRpm) target--;
                }
                else if (BrakeDownshift && BrakeInput > 0.3f && throttle < 0.1f
                         && roadRpmPerRatio * TotalRatio(Gear - 1) < g.upshiftRpm - BrakeDownshiftMargin)
                {
                    // ブレーキ中は、1段下げても回りすぎない速さまで落ちたら、すぐに1段下げる（回転を合わせて落とす）。
                    // こうしておくと、コーナーの入口でアクセルを踏んだとき、すぐに力が出る
                    target = Gear - 1;
                    brakeShift = true;
                }
                else if (!HoldGear && currentRpm < g.downshiftRpm && roadRpmPerRatio * TotalRatio(Gear - 1) < safeRpm)
                {
                    target = Gear - 1; // 回転が落ちたら1段下げる
                }

                if (target != Gear)
                {
                    BeginShift(target);
                    revMatchShift = brakeShift;
                }
            }
        }
    }
}
