using System.Collections.Generic;
using Mocer.Environment;
using UnityEngine;

namespace Mocer.Vehicle
{
    /// <summary>
    /// 車1台の物理をまとめる本体。毎物理ステップ(1/100秒)で次の順に計算する。
    ///
    ///  1. サスペンション: 各輪から真下にレイ（見えない線）を飛ばして地面までの距離を測り、
    ///     バネとダンパーの力で車体を支える。この力がそのまま「タイヤの荷重」になる。
    ///  2. 接地点の速度から、各タイヤのスリップ（滑り）を求める。
    ///  3. 駆動系（Powertrain）がエンジン〜車輪の回転を進め、タイヤの力を求める。
    ///  4. タイヤの力を接地点に加える。加減速やコーナリングで車体が傾き、荷重が移動する。
    ///
    /// Unity標準の WheelCollider は使わない（挙動を自分で完全に決められるようにするため）。
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class VehicleController : MonoBehaviour
    {
        [Header("車の性能データ")]
        public CarSpec spec;

        [Header("設定")]
        [Tooltip("サスペンションのレイが当たるレイヤー（自分の車体には当てない）")]
        public LayerMask groundMask = ~0;

        [Tooltip("駆動系を1ステップあたり何分割して計算するか。多いほど精密")]
        [Range(1, 16)] public int drivetrainSubsteps = 8;

        [Tooltip("見た目のホイール（左前・右前・左後・右後の順）。無くても物理は動く")]
        public Transform[] wheelVisuals = new Transform[4];

        [Tooltip("見た目のブレーキ（ホイールと同じ順）。ホイールと一緒に上下し、ハンドルで向きを変えるが、回らない。無くてもよい")]
        public Transform[] brakeVisuals = new Transform[0];

        [Tooltip("true にすると FixedUpdate で自動計算しない（テストから手動で Step を呼ぶ用）")]
        public bool externalStepping;

        [Header("運転を助ける電子制御")]
        public DrivingAids aids = new DrivingAids();

        [Header("タイヤの消耗")]
        [Tooltip("タイヤの温度と摩耗を計算するか。切ると常に「新品・適温」として扱う")]
        public bool simulateTires = true;

        [Tooltip("摩耗の速さの倍率。1=標準、2=2倍速く減る、0=減らない（温度だけ変化する）")]
        [Range(0f, 20f)] public float tireWearScale = 1f;

        [Header("天候（シーンに WeatherSystem があれば、そちらが毎ステップ書き込む）")]
        [Tooltip("気温（℃）")]
        public float ambientTemperature = 25f;

        [Tooltip("路面の濡れ具合 0〜1")]
        [Range(0f, 1f)] public float trackWetness = 0f;

        [Tooltip("路面にたまった水の深さ [mm]。深いと高速でハイドロプレーニングが起きる")]
        public float waterDepthMm = 0f;

        [Tooltip("水の中を走るときの抵抗 [N / (mm·m/s)]。水が深く速いほど、タイヤが水を押しのける力で減速する")]
        public float waterDragPerMm = 1.8f;

        [Header("タイヤの状態")]
        [Tooltip("走り始めのタイヤ温度（℃）。ガレージから出てすぐの、少し温まった状態を想定。\n普通に走るだけだと30℃前後まで冷え、滑らせると温まる")]
        public float startTireTemperature = 45f;

        [Tooltip("4輪のタイヤの状態（左前・右前・左後・右後）。再生中に値が変わっていく")]
        public TireState[] tires = new TireState[4];

        // タイヤが一度でも装着（初期化）されたか。false なら Setup で新品を付ける
        [SerializeField, HideInInspector] bool tiresFitted;

        [Header("ライト")]
        [Tooltip("ヘッドライト（夜や霧のとき、WeatherSystem が点ける）")]
        public Light[] headlights = new Light[0];

        /// <summary>
        /// R でリセットしたときの置き場所を決める関数（コースがあるシーンでは、タイム計測がコースの中心を返す）。
        /// null ならその場で車を起こすだけ。
        /// </summary>
        public System.Func<Pose> resetPoseProvider;

        /// <summary>
        /// AT のとき、止まってブレーキを踏み続けるとバックに入るか（ふだんは true）。
        /// ドラッグレースのスタートで、ブレーキを踏んで待っているうちにバックへ走り出さないよう、false にする。
        /// </summary>
        [System.NonSerialized] public bool autoReverse = true;

        // ---- ドライバーからの指示（入力スクリプトやAIが毎フレーム書き込む） ----
        [HideInInspector] public DriverCommand command;

        // ---- 外から読める状態 ----------------------------------------------
        public Rigidbody Body { get; private set; }
        public WheelState[] Wheels { get; private set; }
        public Powertrain Powertrain { get; private set; }
        public bool IsReady => Wheels != null;

        /// <summary>いまABSがブレーキをゆるめているか（表示用）。</summary>
        public bool AbsActive { get; private set; }
        /// <summary>いまTCSがアクセルを戻しているか（表示用）。</summary>
        public bool TcsActive { get; private set; }

        /// <summary>シーンにある車すべて（天候システムなどが、車を探す手間を省くために使う）。</summary>
        public static IReadOnlyList<VehicleController> All => all;
        static readonly List<VehicleController> all = new List<VehicleController>();

        /// <summary>壁や物にぶつかったとき（ぶつかった強さ [N·s] が渡される）。地面への接地は含まない。</summary>
        public event System.Action<float> WallHit;

        /// <summary>壁や物にぶつかった回数。</summary>
        public int WallHitCount { get; private set; }

        /// <summary>ほかの車とぶつかった回数。</summary>
        public int CarContactCount { get; private set; }

        /// <summary>後輪の下の路面の、水のたまりやすさ（0 = トンネルの中などぬれない路面、1 = 普通）。水しぶきの量に使う。</summary>
        public float RearSurfaceWater => Mathf.Max(surfaceWater[2], surfaceWater[3]);

        /// <summary>
        /// タイヤの下の路面のぬれ具合（0〜1。4輪でいちばんぬれている所）。雨でもトンネルの中は 0。
        /// タイヤの音やタイヤの煙の「ぬれているか」に使う（コース全体のぬれ具合は trackWetness）。
        /// </summary>
        public float SurfaceWetness => trackWetness * Mathf.Clamp01(Mathf.Max(Mathf.Max(surfaceWater[0], surfaceWater[1]), Mathf.Max(surfaceWater[2], surfaceWater[3])));

        /// <summary>前の車の後ろで、空気抵抗がどれだけ減っているか（0〜0.45。スリップストリーム）。</summary>
        public float Slipstream { get; private set; }

        /// <summary>
        /// スリップストリーム: 同じ向きに走っている車の真後ろ 4〜30m にいると、空気抵抗が最大45%減る（近いほど大きい）。
        /// 長いストレートで後ろの車が追いつき、横に並びかけられる。
        /// </summary>
        float SlipstreamReduction(Vector3 direction, float speed)
        {
            float best = 0f;
            foreach (VehicleController other in all)
            {
                if (other == this || other.Body == null) continue;
                Vector3 rel = other.Body.position - Body.position;
                float along = Vector3.Dot(rel, direction);
                if (along < 4f || along > 30f) continue;
                float side = (rel - direction * along).magnitude;
                if (side > 1.4f) continue;
                if (Vector3.Dot(other.Body.linearVelocity, direction) < speed * 0.6f) continue;
                best = Mathf.Max(best, 0.45f * (1f - (along - 4f) / 26f));
            }
            return best;
        }

        /// <summary>この強さ [N·s] 以上の衝突だけを「ぶつかった」と数える（軽くかすっただけは数えない）</summary>
        public float wallHitThreshold = 400f;

        /// <summary>4輪のうち一番大きいハイドロプレーニングの度合い 0〜1（表示用）。</summary>
        public float MaxHydroplaning { get; private set; }

        /// <summary>速度 [km/h]。</summary>
        public float SpeedKmh { get; private set; }
        /// <summary>車の前方向への速度 [m/s]（バック中は負）。</summary>
        public float ForwardSpeed { get; private set; }
        /// <summary>車体の横すべり角 [度]。車の向きと進行方向のズレ＝ドリフト角。右へ流れていると+。</summary>
        public float BodySlipAngleDeg { get; private set; }
        /// <summary>車体から見た加速度 [G]。x=横(右が+), z=前後(加速が+)。</summary>
        public Vector3 LocalAccelG { get; private set; }
        /// <summary>現在の前輪の舵角 [度]（右が+）。</summary>
        public float SteerAngleDeg { get; private set; }
        /// <summary>前軸の位置での横すべり角 [度]。ステアリング補助が使う。</summary>
        public float FrontAxleSlipAngleDeg { get; private set; }
        /// <summary>後軸の位置での横すべり角 [度]。後輪がどれだけ横に流れているか。</summary>
        public float RearAxleSlipAngleDeg { get; private set; }

        // ---- 内部 ----------------------------------------------------------
        const float AirDensity = 1.2f; // 空気の密度 [kg/m³]
        const float Gravity = 9.81f;

        Vector3[] anchors;       // 各輪のレイの出発点（車体のローカル座標）
        AxleSpec[] axleOf;       // 各輪が属する車軸の設定
        float[] staticLoad;      // 止まっているときの各輪の荷重 [N]
        float[] springForce;     // 作業用
        readonly float[] wheelSteerDeg = new float[4]; // 各輪の切れ角 [度]（右が+）。アッカーマンで内側と外側が違う
        float reverseHoldTimer;  // バックに入れるまでブレーキを踏み続けた時間
        readonly float[] absRelease = { 1f, 1f, 1f, 1f }; // ABSがブレーキを伝える割合（1=全部伝える）
        float tcsCut;            // TCSがアクセルを絞っている割合
        float tcsIntegral;       // TCS: 空転が続いた量の積み重ね
        readonly float[] wheelLeanLocalDeg = new float[4]; // 車体から見たタイヤの傾き（右へ倒れていると+）。見た目用
        Vector3 lastVelocity;
        readonly Dictionary<Collider, TrackSurface> surfaceCache = new Dictionary<Collider, TrackSurface>();
        readonly float[] surfaceWater = { 1f, 1f, 1f, 1f }; // 各輪の下の路面の、水のたまりやすさ（地面に着くまでは「普通の路面」）

        void Awake()
        {
            if (spec != null && !IsReady) Setup();
        }

        void OnEnable()
        {
            if (!all.Contains(this)) all.Add(this);
        }

        void OnDisable()
        {
            all.Remove(this);
        }

        // 車体が何かにぶつかった。横向きの面（壁・ガードレール・コーンなど）との衝突だけを数える
        void OnCollisionEnter(Collision collision)
        {
            if (collision.contactCount == 0) return;
            // ほかの車との接触は別に数える（バトルで追突していないかの確認用）
            if (collision.rigidbody != null && collision.rigidbody.GetComponent<VehicleController>() != null)
            {
                CarContactCount++;
                return;
            }
            Vector3 normal = collision.GetContact(0).normal;
            if (Mathf.Abs(normal.y) > 0.6f) return; // 地面との接触は除く
            float impulse = collision.impulse.magnitude;
            if (impulse < wallHitThreshold) return;
            WallHitCount++;
            WallHit?.Invoke(impulse);
        }

        /// <summary>
        /// spec の内容に合わせて、車体（Rigidbody）・車輪・駆動系を準備する。
        /// パーツ交換やセッティング変更で spec を書き換えたら、もう一度呼ぶと反映される。
        /// </summary>
        public void Setup()
        {
            Body = GetComponent<Rigidbody>();
            BodySpec b = spec.body;

            // --- 車体の質量と重心 ---
            // 車の原点は「ホイールベースの中央・地面の高さ」。前軸は +z、後軸は -z にある。
            Body.mass = b.mass;
            Body.automaticCenterOfMass = false;
            Body.centerOfMass = new Vector3(0f, b.comHeight, b.wheelbase * (b.frontWeightRatio - 0.5f));
            Body.automaticInertiaTensor = false;
            Body.inertiaTensor = b.inertia;
            Body.inertiaTensorRotation = Quaternion.identity;
            Body.linearDamping = 0f;   // 空気抵抗は自分で計算するので、Unity側の減衰は0
            Body.angularDamping = 0f;
            Body.maxAngularVelocity = 20f;
            Body.sleepThreshold = 0f;  // 止まっていてもサスペンション計算を続けるため、スリープさせない
            Body.interpolation = RigidbodyInterpolation.Interpolate; // 描画をなめらかにする
            // 展示用（物理で動かさない）車は、動く車用の衝突判定が使えないので切り替える
            Body.collisionDetectionMode = Body.isKinematic ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.ContinuousDynamic;

            // --- 車輪 ---
            float halfBase = b.wheelbase * 0.5f;
            Wheels = new WheelState[4];
            anchors = new Vector3[4];
            axleOf = new AxleSpec[4];
            staticLoad = new float[4];
            springForce = new float[4];
            string[] names = { "FL", "FR", "RL", "RR" };

            for (int i = 0; i < 4; i++)
            {
                bool isFront = i < 2;
                bool isLeft = i % 2 == 0;
                AxleSpec axle = isFront ? spec.front : spec.rear;
                axleOf[i] = axle;

                // レイは「設計位置のホイール中心から、縮みストローク分だけ上」から真下へ飛ばす
                anchors[i] = new Vector3(
                    (isLeft ? -0.5f : 0.5f) * axle.track,
                    axle.wheelRadius + axle.bumpTravel,
                    isFront ? halfBase : -halfBase);

                float axleShare = isFront ? b.frontWeightRatio : 1f - b.frontWeightRatio;
                staticLoad[i] = b.mass * Gravity * axleShare * 0.5f;

                // 駆動方式に合わせて、エンジンの力を配る割合を決める（左右で半分ずつ）
                DrivetrainSpec drive = spec.drivetrain ?? new DrivetrainSpec();
                float frontShare = drive.FrontShare;
                float driveShare = (isFront ? frontShare : 1f - frontShare) * 0.5f;

                Wheels[i] = new WheelState
                {
                    name = names[i],
                    radius = axle.wheelRadius,
                    inertia = axle.wheelInertia,
                    tire = axle.tire,
                    driven = driveShare > 0f,
                    driveShare = driveShare,
                    steered = isFront,
                    conditions = TireConditions.Ideal(axle.tire),
                    contactNormal = Vector3.up
                };
            }

            // タイヤの状態。まだ装着していなければ、走り始めの温度の新品として始める
            if (tires == null || tires.Length != 4) { tires = new TireState[4]; tiresFitted = false; }
            if (!tiresFitted) FitNewTires();

            int keepGear = Powertrain != null ? Powertrain.Gear : 1;
            bool keepAuto = Powertrain == null || Powertrain.AutoShift;
            Powertrain = new Powertrain(spec) { AutoShift = keepAuto };
            Powertrain.SetGearImmediate(keepGear);
            surfaceCache.Clear();
        }

        void FixedUpdate()
        {
            if (!externalStepping && IsReady) Step(Time.fixedDeltaTime);
        }

        /// <summary>
        /// 物理を1ステップ進める（力を加えるところまで。実際に車体を動かすのはUnityの物理エンジン）。
        /// </summary>
        public void Step(float dt)
        {
            Transform t = transform;
            Vector3 up = t.up;
            Vector3 velocity = Body.linearVelocity;
            ForwardSpeed = Vector3.Dot(velocity, t.forward);

            // ---------- 0. ドライバーの指示を整理 ----------
            float throttle = Mathf.Clamp01(command.throttle);
            float brake = Mathf.Clamp01(command.brake);
            float handbrake = Mathf.Clamp01(command.handbrake);
            HandleAutoReverse(ref throttle, ref brake, dt);

            SteerAngleDeg = Mathf.Clamp(command.steer, -1f, 1f) * spec.steering.maxAngleDeg;
            UpdateWheelSteerAngles();

            // ---------- 1. サスペンション ----------
            for (int i = 0; i < 4; i++)
            {
                WheelState w = Wheels[i];
                AxleSpec axle = axleOf[i];
                Vector3 origin = t.TransformPoint(anchors[i]);
                float rayLength = axle.bumpTravel + axle.droopTravel + axle.wheelRadius;

                if (Physics.Raycast(origin, -up, out RaycastHit hit, rayLength, groundMask, QueryTriggerInteraction.Ignore))
                {
                    w.grounded = true;
                    w.contactPoint = hit.point;
                    w.contactNormal = hit.normal;
                    // 縮み量: 設計位置で0、縮むと+、伸びると-
                    w.compression = axle.wheelRadius + axle.bumpTravel - hit.distance;

                    // バネ: 「止まっているときの荷重」を基準に、縮んだ分だけ強く押し返す
                    float force = staticLoad[i] + axle.springRate * w.compression;

                    // ダンパー: 縮む/伸びる速さに比例して動きを抑える（縮みと伸びで強さが違う）
                    float compressSpeed = -Vector3.Dot(Body.GetPointVelocity(hit.point), up);
                    force += compressSpeed * (compressSpeed > 0f ? axle.damperBump : axle.damperRebound);

                    // バンプストップ: ストロークを使い切ったら硬いゴムに当たる
                    float over = w.compression - (axle.bumpTravel - 0.01f);
                    if (over > 0f) force += axle.bumpStopRate * over;

                    springForce[i] = force;
                    TrackSurface surface = SurfaceOf(hit.collider);
                    w.conditions.surfaceGrip = surface != null ? surface.grip : 1f;
                    surfaceWater[i] = surface != null ? surface.waterFactor : 1f;
                }
                else
                {
                    w.grounded = false;
                    w.compression = -axle.droopTravel; // 伸びきり
                    w.contactNormal = up;
                    springForce[i] = 0f;
                }
            }

            // スタビライザー: 左右の縮み量の差に比例した力で、ロール（左右の傾き）を抑える
            ApplyAntiRollBar(0, 1, spec.front.antiRollBar);
            ApplyAntiRollBar(2, 3, spec.rear.antiRollBar);

            // ---------- 2. 荷重を決めて車体を支え、各タイヤの滑りを求める ----------
            float rearBrakeShare = 1f - spec.brakes.frontBias;
            bool absNow = false;
            for (int i = 0; i < 4; i++)
            {
                WheelState w = Wheels[i];
                bool isFront = i < 2;

                w.load = w.grounded ? Mathf.Max(0f, springForce[i]) : 0f;

                // タイヤの状態（摩耗・温度）と路面の濡れを、タイヤモデルへの入力として渡す
                if (simulateTires)
                {
                    w.conditions.wear = tires[i].wear;
                    w.conditions.temperature = tires[i].temperature;
                }
                // 路面のぬれ具合。水がたまらない路面（トンネルの中: waterFactor 0）はぬれない
                w.conditions.wetness = trackWetness * Mathf.Clamp01(surfaceWater[i]);

                // タイヤの向き（路面に沿うように、路面の法線成分を取り除く）
                Vector3 wheelForward = w.steered
                    ? t.rotation * (Quaternion.AngleAxis(wheelSteerDeg[i], Vector3.up) * Vector3.forward)
                    : t.forward;
                Vector3 n = w.contactNormal;
                Vector3 fwd = Vector3.ProjectOnPlane(wheelForward, n).normalized;
                w.forwardDir = fwd;
                w.sideDir = Vector3.Cross(n, fwd); // タイヤの右方向

                // キャンバー: タイヤが路面に対してどれだけ傾いているか。
                // 設定値（マイナス=上側が内側へ）に、サスペンションが縮んだ分の変化を足す。
                // 車体がロールするとタイヤも一緒に傾くので、車体の向きから路面に対する傾きを求める。
                AxleSpec axle = axleOf[i];
                bool isLeft = i % 2 == 0;
                float camber = axle.camberDeg - axle.camberGainDegPerM * Mathf.Clamp(w.compression, -axle.droopTravel, axle.bumpTravel);
                float leanLocal = isLeft ? -camber : camber; // 左輪のネガティブキャンバーは、上側が右（車の内側）へ倒れる
                wheelLeanLocalDeg[i] = leanLocal;
                float leanRad = leanLocal * Mathf.Deg2Rad;
                Vector3 wheelUp = t.TransformDirection(new Vector3(Mathf.Sin(leanRad), Mathf.Cos(leanRad), 0f));
                w.conditions.camberDeg = Mathf.Asin(Mathf.Clamp(Vector3.Dot(wheelUp, w.sideDir), -1f, 1f)) * Mathf.Rad2Deg;

                if (w.grounded)
                {
                    Body.AddForceAtPosition(n * w.load, w.contactPoint);
                    Vector3 pointVelocity = Body.GetPointVelocity(w.contactPoint);
                    w.vLong = Vector3.Dot(pointVelocity, fwd);
                    w.vLat = Vector3.Dot(pointVelocity, w.sideDir);

                    // ハイドロプレーニング: 水が深く、速く走っているほどタイヤが水に浮く
                    w.conditions.hydroplaning = TireModel.HydroplaningAmount(
                        w.tire, Mathf.Abs(w.vLong), waterDepthMm * surfaceWater[i], w.conditions.wear);
                }
                else
                {
                    w.vLat = 0f; // 浮いている間は横すべり無し。vLong は直前の値のまま回り続ける
                    w.conditions.hydroplaning = 0f;
                }

                // ブレーキ: 前後に配分。サイドブレーキは後輪だけ
                float share = isFront ? spec.brakes.frontBias : rearBrakeShare;
                float footBrake = brake * spec.brakes.maxTorque * share * 0.5f;

                // ABS: タイヤがロックしかけたら（路面よりずっと遅く回っていたら）ブレーキを素早くゆるめ、
                // 回転が戻ったらまた効かせる。これを1秒に何回も繰り返して、ロック寸前の一番効く状態を保つ。
                // ロックしないのでブレーキ中もハンドルが効く。止まる直前は切って、きちんと停止できるようにする。
                if (aids.abs && w.grounded && Mathf.Abs(w.vLong) > 2f)
                {
                    bool locking = w.slipRatio < -aids.absSlipRatio && footBrake > 0f;
                    absRelease[i] = locking
                        ? Mathf.Max(0.05f, absRelease[i] - 14f * dt)
                        : Mathf.Min(1f, absRelease[i] + 5f * dt);
                    if (footBrake > 0f && absRelease[i] < 0.95f) absNow = true;
                    footBrake *= absRelease[i];
                }
                else
                {
                    absRelease[i] = 1f;
                }

                w.brakeTorque = footBrake;
                if (!isFront) w.brakeTorque += handbrake * spec.brakes.handbrakeTorque;
            }
            AbsActive = absNow;

            // TCS: 駆動輪が空転したらアクセルを戻す。ドリフトしたいときは切っておく。
            // 「いまの空転の大きさ」に応じてすぐ戻す分と、「空転が続いた量」に応じてじわっと戻す分を足し合わせる。
            // 前者だけだと戻す→踏む→戻すを繰り返してガクガクし、後者だけだと反応が遅れるため。
            if (aids.tcs)
            {
                float spin = 0f;
                foreach (WheelState w in Wheels)
                    if (w.driven && w.grounded) spin = Mathf.Max(spin, w.slipRatio);
                float error = spin - aids.tcsSlipRatio; // 目標より空転していれば+
                tcsIntegral = Mathf.Clamp(tcsIntegral + error * (error > 0f ? 6f : 15f) * dt, 0f, 0.6f);
                // 戻しすぎるとターボのブーストまで抜けて加速が鈍るので、最大でも75%までにする
                float targetCut = Mathf.Clamp(tcsIntegral + Mathf.Max(0f, error) * 1.2f, 0f, 0.75f);
                tcsCut = Mathf.MoveTowards(tcsCut, targetCut, 25f * dt);
            }
            else
            {
                tcsCut = 0f;
                tcsIntegral = 0f;
            }
            TcsActive = tcsCut > 0.05f && throttle > 0.05f;
            throttle *= 1f - tcsCut;

            // 横に滑っている最中やきついコーナリング中は、ATに勝手にシフトダウンさせない（挙動が乱れるため）。
            // ただしコーナリング中に踏み込んだときのキックダウンは許す（力が足りずにドリフトのきっかけが作れないため）
            bool slipHold = SpeedKmh > 15f && Mathf.Abs(BodySlipAngleDeg) > 10f;
            bool cornerHold = SpeedKmh > 15f && Mathf.Abs(LocalAccelG.x) > 0.6f;
            Powertrain.HoldGear = slipHold || cornerHold;
            Powertrain.KickdownWhileHeld = !slipHold;
            Powertrain.BrakeInput = brake; // ブレーキ中のシフトダウンの判断に使う

            // ---------- 3. 駆動系と車輪の回転 ----------
            Powertrain.Simulate(Wheels, throttle, command.clutch, handbrake, dt, drivetrainSubsteps);

            // ---------- 4. タイヤの力を接地点に加える ----------
            for (int i = 0; i < 4; i++)
            {
                WheelState w = Wheels[i];
                if (!w.grounded) continue;
                Body.AddForceAtPosition(w.forwardDir * w.fx + w.sideDir * w.fy, w.contactPoint);

                // 水の抵抗: たまった水をタイヤが押しのける力。水が深く速いほど大きい
                float depth = waterDepthMm * surfaceWater[i];
                if (depth > 0f && waterDragPerMm > 0f)
                    Body.AddForceAtPosition(-w.forwardDir * (waterDragPerMm * depth * w.vLong), w.contactPoint);
            }
            float maxHydro = 0f;
            foreach (WheelState w in Wheels) maxHydro = Mathf.Max(maxHydro, w.conditions.hydroplaning);
            MaxHydroplaning = maxHydro;

            // ---------- 4.5 タイヤの温度と摩耗を進める ----------
            if (simulateTires)
            {
                for (int i = 0; i < 4; i++)
                {
                    WheelState w = Wheels[i];
                    // 風で冷える速さは、車の速度とタイヤの回転の速いほうで決める（ロックして滑っている間も風は当たる）
                    float airSpeed = Mathf.Max(Mathf.Abs(w.vLong), Mathf.Abs(w.omega * w.radius));
                    TireThermalModel.Step(w.tire, ref tires[i], w.SlidePower, w.load, airSpeed,
                                          ambientTemperature, trackWetness, dt, tireWearScale);
                }
            }

            // ---------- 5. 空気の力（どちらも速度の2乗に比例） ----------
            // 空気抵抗: 進行方向の逆向き。前の車のすぐ後ろ（スリップストリーム）では、空気を押しのけなくてよいぶん小さくなる
            float speed = velocity.magnitude;
            Slipstream = speed > 15f ? SlipstreamReduction(velocity / speed, speed) : 0f;
            if (speed > 0.1f)
                Body.AddForce(-0.5f * AirDensity * spec.aero.dragArea * (1f - Slipstream) * speed * velocity);

            // ダウンフォース: 車体を路面に押し付ける力。前後の車軸の位置に加えるので、そのままタイヤの荷重が増える。
            // 高速コーナーほどグリップが上がるが、低速ではほとんど効かない。
            float dynamicPressure = 0.5f * AirDensity * ForwardSpeed * ForwardSpeed;
            float halfWheelbase = spec.body.wheelbase * 0.5f;
            if (spec.aero.downforceFront != 0f)
                Body.AddForceAtPosition(-up * dynamicPressure * spec.aero.downforceFront,
                                        t.TransformPoint(new Vector3(0f, spec.front.wheelRadius, halfWheelbase)));
            if (spec.aero.downforceRear != 0f)
                Body.AddForceAtPosition(-up * dynamicPressure * spec.aero.downforceRear,
                                        t.TransformPoint(new Vector3(0f, spec.rear.wheelRadius, -halfWheelbase)));

            // ---------- 6. 表示・補助用の値 ----------
            UpdateTelemetry(velocity, dt);
        }

        void ApplyAntiRollBar(int left, int right, float rate)
        {
            if (rate <= 0f) return;
            // 両輪とも浮いているときは力が出ない
            if (!Wheels[left].grounded && !Wheels[right].grounded) return;
            float force = rate * (Wheels[left].compression - Wheels[right].compression);
            if (Wheels[left].grounded) springForce[left] += force;
            if (Wheels[right].grounded) springForce[right] -= force;
        }

        /// <summary>
        /// 左右の前輪の切れ角を決める（アッカーマン機構）。
        ///
        /// 曲がるとき、内側の前輪は外側より小さい円を回る。左右を同じ角度にすると、
        /// 2 本の前輪が別々の点を中心に回ろうとして、横に引っぱり合う（低速で切りきると、ほとんど進まなくなる）。
        /// 本物の車は、内側の前輪を多く切って、左右が同じ点を中心に回るようにしてある。
        ///
        /// ハンドルの角度 SteerAngleDeg は「多く切れる内側の前輪」の角度にする。
        /// 外側の前輪は、左右がぴったり同じ点を中心に回る角度（cot 外 = cot 内 + トレッド / ホイールベース）へ、
        /// アッカーマン率の分だけ近づける。ドリフトでカウンターを当てたとき、荷重がかかる側（曲がる向きの外側）は
        /// カウンターの向きでは内側になるので、いちばん大きく切れる角度は前と変わらない。
        /// </summary>
        void UpdateWheelSteerAngles()
        {
            float inner = SteerAngleDeg;
            float outer = OuterSteerAngleDeg(inner, spec.front.track, spec.body.wheelbase, spec.steering.ackermann);
            for (int i = 0; i < 4; i++)
            {
                if (!Wheels[i].steered) { wheelSteerDeg[i] = 0f; continue; }
                // 右に切る（+）ときは右の前輪（1 番）が内側、左に切るときは左の前輪（0 番）が内側
                bool isRightSide = anchors[i].x > 0f;
                bool isInner = inner >= 0f ? isRightSide : !isRightSide;
                wheelSteerDeg[i] = isInner ? inner : outer;
            }
        }

        /// <summary>
        /// 内側の前輪の切れ角 innerDeg（右が+）のときの、外側の前輪の切れ角 [度]。
        /// ackermann = 0 なら内側と同じ、1 なら左右がぴったり同じ点を中心に回る角度。
        /// </summary>
        public static float OuterSteerAngleDeg(float innerDeg, float track, float wheelbase, float ackermann)
        {
            float a = Mathf.Abs(innerDeg);
            if (a < 1e-3f || ackermann <= 0f || wheelbase <= 0f) return innerDeg;
            // cot 外 = cot 内 + T/L を、tan で書き直したもの（内側が 90° 近くでも割り算がこわれない）
            float tanInner = Mathf.Tan(a * Mathf.Deg2Rad);
            float ideal = Mathf.Atan(tanInner / (1f + tanInner * track / wheelbase)) * Mathf.Rad2Deg;
            return Mathf.Sign(innerDeg) * Mathf.Lerp(a, ideal, Mathf.Clamp01(ackermann));
        }

        /// <summary>各輪の切れ角 [度]（右が+）。前輪の左右はアッカーマン率の分だけ違う。</summary>
        public float WheelSteerAngleDeg(int index) => wheelSteerDeg[index];

        /// <summary>
        /// ATモードのとき、止まってブレーキを踏み続けるとバックに入り、
        /// バック中はアクセルとブレーキの役割を入れ替える（多くのレースゲームと同じ操作）。
        /// </summary>
        void HandleAutoReverse(ref float throttle, ref float brake, float dt)
        {
            if (!Powertrain.AutoShift || !autoReverse) return;

            int gear = Powertrain.IsShifting ? 0 : Powertrain.Gear;
            if (Powertrain.Gear == -1 && !Powertrain.IsShifting)
            {
                // バック中: 止まってアクセルを踏んだら1速へ
                if (ForwardSpeed > -1f && throttle > 0.3f && brake < 0.1f)
                {
                    Powertrain.BeginShift(1);
                    return;
                }
                float tmp = throttle; throttle = brake; brake = tmp;
                return;
            }

            if (gear == 0 && !Powertrain.IsShifting && throttle > 0.1f)
            {
                Powertrain.BeginShift(1); // ニュートラルでアクセルを踏んだら1速へ
                return;
            }

            if (Powertrain.Gear >= 0 && ForwardSpeed < 1f && brake > 0.3f && throttle < 0.1f)
            {
                reverseHoldTimer += dt;
                if (reverseHoldTimer > 0.3f && !Powertrain.IsShifting)
                {
                    Powertrain.BeginShift(-1);
                    reverseHoldTimer = 0f;
                }
            }
            else
            {
                reverseHoldTimer = 0f;
            }
        }

        /// <summary>コライダーに付いている路面の種類（無ければ null = 普通のアスファルト）。毎回探すと重いので覚えておく。</summary>
        TrackSurface SurfaceOf(Collider col)
        {
            if (col == null) return null;
            if (!surfaceCache.TryGetValue(col, out TrackSurface surface))
            {
                surface = col.GetComponentInParent<TrackSurface>();
                surfaceCache[col] = surface;
            }
            return surface;
        }

        void UpdateTelemetry(Vector3 velocity, float dt)
        {
            Transform t = transform;
            Vector3 localVel = t.InverseTransformDirection(velocity);
            float planarSpeed = new Vector2(localVel.x, localVel.z).magnitude;
            SpeedKmh = planarSpeed * 3.6f;

            // ドリフト角: ある程度の速度が出ているときだけ意味がある
            BodySlipAngleDeg = planarSpeed > 2f
                ? Mathf.Atan2(localVel.x, Mathf.Abs(localVel.z)) * Mathf.Rad2Deg
                : 0f;

            // 前軸・後軸の位置での横すべり角（ステアリング補助用）
            float halfBase = spec.body.wheelbase * 0.5f;
            FrontAxleSlipAngleDeg = AxleSlipAngle(new Vector3(0f, spec.front.wheelRadius, halfBase));
            RearAxleSlipAngleDeg = AxleSlipAngle(new Vector3(0f, spec.rear.wheelRadius, -halfBase));

            Vector3 accel = (velocity - lastVelocity) / Mathf.Max(dt, 1e-5f);
            LocalAccelG = t.InverseTransformDirection(accel) / Gravity;
            lastVelocity = velocity;
        }

        /// <summary>
        /// 車体の指定位置（ローカル座標）での横すべり角 [度]。進行方向が車の向きより右なら+。
        /// 前へ進んでいる間だけ有効（真横近くまで滑っていても値が出る）。止まっているときやバック中は0。
        /// </summary>
        float AxleSlipAngle(Vector3 localPoint)
        {
            Vector3 v = transform.InverseTransformDirection(Body.GetPointVelocity(transform.TransformPoint(localPoint)));
            bool movingForward = v.z > 0.3f && new Vector2(v.x, v.z).magnitude > 2f;
            return movingForward ? Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg : 0f;
        }

        // ---- 外から呼ぶ操作 -------------------------------------------------
        public void ShiftUp() { if (IsReady) Powertrain.ShiftUp(); }
        /// <summary>1 段下げる。AT で回りすぎる速さなら受け付けない（<see cref="Powertrain.ShiftDown"/>）。</summary>
        public DownshiftResult ShiftDown() => IsReady ? Powertrain.ShiftDown() : DownshiftResult.NotPossible;
        public void ToggleAutoShift() { if (IsReady) Powertrain.AutoShift = !Powertrain.AutoShift; }
        /// <summary>4輪とも新品タイヤに交換する。</summary>
        public void FitNewTires()
        {
            for (int i = 0; i < 4; i++)
                tires[i] = new TireState { wear = 0f, temperature = startTireTemperature };
            tiresFitted = true;
        }

        public void ToggleAbs() { aids.abs = !aids.abs; }
        public void ToggleTcs() { aids.tcs = !aids.tcs; }

        /// <summary>
        /// 車を指定の位置・向きに置き直し、速度と回転をすべて0に戻す。
        /// </summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            Body.position = position;
            Body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            Body.linearVelocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            lastVelocity = Vector3.zero;
            foreach (WheelState w in Wheels) { w.omega = 0f; w.lagTanAlpha = 0f; }
            for (int i = 0; i < 4; i++) absRelease[i] = 1f;
            tcsCut = 0f;
            tcsIntegral = 0f;
            Powertrain.ResetEngine();
            Powertrain.SetGearImmediate(1);
        }

        /// <summary>
        /// 車を起こして止める（ひっくり返ったとき・コースから外れたとき用）。
        /// コースがあるシーンでは、いまいる場所のコースの中心に戻す。
        /// </summary>
        public void ResetInPlace()
        {
            if (resetPoseProvider != null)
            {
                Pose pose = resetPoseProvider();
                Teleport(pose.position, pose.rotation);
                return;
            }
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            Teleport(transform.position + Vector3.up * 0.3f, Quaternion.LookRotation(forward.normalized, Vector3.up));
        }

        // ---- 見た目 ---------------------------------------------------------
        void Update()
        {
            if (!IsReady || wheelVisuals == null) return;
            for (int i = 0; i < 4 && i < wheelVisuals.Length; i++)
            {
                Transform visual = wheelVisuals[i];
                if (visual == null) continue;
                WheelState w = Wheels[i];
                AxleSpec axle = axleOf[i];

                // ホイール中心の高さ = 設計位置(半径) + 縮み量
                float y = axle.wheelRadius + Mathf.Clamp(w.compression, -axle.droopTravel, axle.bumpTravel);
                visual.localPosition = new Vector3(anchors[i].x, y, anchors[i].z);

                // 向き = ハンドルの切れ角 → キャンバー（傾き）→ 回転 の順に重ねる
                float steer = w.steered ? wheelSteerDeg[i] : 0f; // 左右の前輪で角度が違う（アッカーマン）
                Quaternion steerAndLean = Quaternion.Euler(0f, steer, 0f) * Quaternion.Euler(0f, 0f, -wheelLeanLocalDeg[i]);
                visual.localRotation = steerAndLean * Quaternion.Euler(w.spinAngle * Mathf.Rad2Deg, 0f, 0f);

                // ブレーキ（キャリパー）は回らないので、回転だけを除いて同じ位置・向きにする
                if (brakeVisuals != null && i < brakeVisuals.Length && brakeVisuals[i] != null)
                    brakeVisuals[i].SetLocalPositionAndRotation(visual.localPosition, steerAndLean);
            }
        }

        void OnDrawGizmosSelected()
        {
            if (!IsReady) return;
            // 選択中、各輪のタイヤ力をシーンビューに線で表示する（緑=前後、赤=横、黄=荷重）
            foreach (WheelState w in Wheels)
            {
                if (!w.grounded) continue;
                Gizmos.color = Color.yellow;
                Gizmos.DrawLine(w.contactPoint, w.contactPoint + w.contactNormal * w.load * 0.0002f);
                Gizmos.color = Color.green;
                Gizmos.DrawLine(w.contactPoint, w.contactPoint + w.forwardDir * w.fx * 0.0003f);
                Gizmos.color = Color.red;
                Gizmos.DrawLine(w.contactPoint, w.contactPoint + w.sideDir * w.fy * 0.0003f);
            }
        }
    }
}
