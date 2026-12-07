using System;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.AI
{
    /// <summary>
    /// ドラッグレースの AI の強さ。違いは「反応の速さ」「発進の回転」「シフトの正確さ」。
    /// （峠やサーキットの AISkill は、コーナーの速さとブレーキの決まりなので、まっすぐな道では差が出ない。だから別に持つ）
    /// </summary>
    [Serializable]
    public class DragSkill
    {
        public string name = "中級";

        [Tooltip("合図から、クラッチをつなぐまでの遅れ [秒]（人の反応の速さ）。画面に出る反応時間は、これに車が 0.3m 動くまでの時間が足される")]
        public float reaction = 0.3f;

        [Tooltip("反応の遅れのばらつき [秒]（この幅で毎回変わる）")]
        public float reactionSpread = 0.05f;

        [Tooltip("待っている間に保つエンジンの回転 [rpm]（低いと発進で力が足りず、高すぎると大きく空転してタイヤの力が落ちる）。\n" +
                 "0 なら回転の上限まで回す。planLaunch が true なら使わず、車ごとの目安（LaunchAdvisor）にする")]
        public float launchRpm = 4500f;

        [Tooltip("true なら、発進の回転と TCS を車ごとの目安（LaunchAdvisor.Plan）で決める")]
        public bool planLaunch;

        [Tooltip("planLaunch のとき、目安よりどれだけ高い回転で待ってしまうか [rpm]（0 なら目安どおり。回転の上限は超えない）")]
        public float overPlanRpm;

        [Tooltip("いちばん速いシフトの回転より、どれだけ早く上げてしまうか [rpm]（この範囲で毎回変わる）")]
        public float shiftEarlyMin = 100f, shiftEarlyMax = 400f;

        public DragSkill Clone() => (DragSkill)MemberwiseClone();

        /// <summary>
        /// 3 段階の強さ。名前は峠バトル・サーキットレースとそろえる。
        /// 走り屋の反応 0.18 秒は、人としてはかなり速い（ふつうは 0.25〜0.35 秒）。
        /// 発進（2026-12-07 から。大きく空転するとタイヤの力が落ちるようになったため）。どの車でも「走り屋 ≧ 中級 ≧ ルーキー」になるよう、
        /// 車ごとの目安（LaunchAdvisor）からのずれで決める（決まった回転にすると、車によって 4500rpm が上限まで回すより遅い、などが起きる）:
        ///  ・ルーキー: 回転の上限まで回して待つ・TCS なし（2 輪駆動の多くは大きく空転する。4WD・MR は目安と同じ）
        ///  ・中級: 目安より 1000rpm 高い回転で待つ（TCS は目安どおり）
        ///  ・走り屋: 目安どおり（回転と TCS）
        /// </summary>
        public static readonly DragSkill[] Levels =
        {
            new DragSkill { name = "ルーキー", reaction = 0.45f, reactionSpread = 0.08f, launchRpm = 0f, shiftEarlyMin = 400f, shiftEarlyMax = 900f },
            new DragSkill { name = "中級", reaction = 0.30f, reactionSpread = 0.05f, planLaunch = true, overPlanRpm = 1000f, shiftEarlyMin = 100f, shiftEarlyMax = 400f },
            new DragSkill { name = "走り屋", reaction = 0.18f, reactionSpread = 0.03f, planLaunch = true, shiftEarlyMin = 0f, shiftEarlyMax = 120f }
        };

        public static DragSkill Level(int level) => Levels[Mathf.Clamp(level, 0, Levels.Length - 1)].Clone();
    }

    /// <summary>
    /// ドラッグレースの AI の運転手。まっすぐな車線を走るだけなので、峠の AIDriver よりずっと単純。
    ///
    ///  ・待つ（Stage）: クラッチを切ってアクセルで回転を StageRpm に保つ。ブレーキも踏んで動かない
    ///  ・合図（Go を呼ぶ）: 反応の遅れのあと、クラッチをつないでアクセル全開
    ///  ・走る: 車線の中心を保つようにハンドルを切り、シフトは自分で上げる（MT。車速から求めた回転で判断）
    ///  ・ゴールのあと（CoolDown）: ゆっくりブレーキをかけて止まる
    /// TCS（空転を抑える装置）は、ふだんは使わない（力の強くない車では、使うと遅い）。
    /// 中級と走り屋は、車ごとの目安（LaunchAdvisor）が「TCS を入れる」なら入れる（力の強い車は、大きく空転するとタイヤの力が落ちるため）。
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    [DefaultExecutionOrder(-10)] // 車の物理より先に指示を出す
    public class DragDriver : MonoBehaviour
    {
        public enum Mode
        {
            /// <summary>止まっている（サイドブレーキ）。</summary>
            Hold,
            /// <summary>スタートラインで、回転を上げて合図を待つ。</summary>
            Stage,
            /// <summary>合図を見て、走っている。</summary>
            Run,
            /// <summary>ゴールのあと、ゆっくり止まる。</summary>
            CoolDown
        }

        public DragSkill skill = DragSkill.Level(1);

        [Tooltip("true にすると FixedUpdate で自動で運転しない（テストから Drive を呼ぶ用）")]
        public bool externalStepping;

        [Tooltip("true なら AT に任せる（自分でシフトしない）。MT のいちばん速い回転で上げるのと比べるテスト用")]
        public bool automatic;

        public Mode CurrentMode { get; private set; } = Mode.Hold;

        /// <summary>この走りで、合図からクラッチをつなぐまでの遅れ [秒]（毎回ばらつく）。</summary>
        public float ReactionDelay { get; private set; }

        /// <summary>スタートラインで待つエンジンの回転 [rpm]（Prepare で決める）。</summary>
        public float StageRpm { get; private set; }

        /// <summary>このギアから上げる回転 [rpm]（gear 1 から。0 番は使わない）。</summary>
        public float ShiftRpm(int gear) => shiftRpm != null && gear > 0 && gear < shiftRpm.Length ? shiftRpm[gear] : 0f;

        public VehicleController Car { get; private set; }

        TrackPath path;
        float lane;       // 走る車線の中心（センターラインから右へ [m]。左の車線は -）
        float hint;       // コース上の位置の手がかり
        float sinceGo;    // 合図からの時間 [秒]
        float[] shiftRpm;
        System.Random random = new System.Random();

        void Awake()
        {
            Car = GetComponent<VehicleController>();
        }

        /// <summary>1 本ぶんの準備。車線と強さを決め、反応とシフトのばらつきを引く。</summary>
        /// <param name="trackDistance">いまいる場所（コース上の距離 [m]）</param>
        public void Prepare(TrackPath path, float trackDistance, float lane, DragSkill skill, System.Random random)
        {
            if (Car == null) Car = GetComponent<VehicleController>();
            this.path = path;
            this.lane = lane;
            this.skill = skill;
            if (random != null) this.random = random;
            hint = trackDistance;
            sinceGo = 0f;
            CurrentMode = Mode.Hold;
            ReactionDelay = Mathf.Max(0.05f, skill.reaction + skill.reactionSpread * (float)(this.random.NextDouble() * 2.0 - 1.0));
            // シフトの回転: いちばん速い回転から、強さに合わせて少し早めにずらす
            int gears = Car.spec.gearbox.ratios.Length;
            shiftRpm = new float[gears];
            for (int g = 1; g < gears; g++)
            {
                float early = Mathf.Lerp(skill.shiftEarlyMin, skill.shiftEarlyMax, (float)this.random.NextDouble());
                shiftRpm[g] = ShiftPoint.BestUpshiftRpm(Car.spec, g) - early;
            }
            // 発進の回転と TCS: 車ごとの目安（＋ずれ）か、決まった回転（0 なら上限まで）。回転の上限は超えない
            float redline = Car.spec.engine.redlineRpm;
            bool tcs = false;
            StageRpm = skill.launchRpm > 0f ? skill.launchRpm : redline;
            if (skill.planLaunch)
            {
                LaunchPlan plan = LaunchAdvisor.Plan(Car.spec);
                StageRpm = (plan.rpm > 0f ? plan.rpm : redline) + skill.overPlanRpm;
                tcs = plan.tcs;
            }
            StageRpm = Mathf.Min(StageRpm, redline);
            Car.aids.tcs = tcs;
            Car.aids.abs = true;
        }

        /// <summary>止まって待つ（サイドブレーキ）。</summary>
        public void HoldStill() => CurrentMode = Mode.Hold;

        /// <summary>スタートラインで回転を上げて待つ。ふだんは MT にして、自分でシフトする。</summary>
        public void Stage()
        {
            CurrentMode = Mode.Stage;
            Car.Powertrain.AutoShift = automatic;
        }

        /// <summary>合図が出た。反応の遅れのあと走り出す。</summary>
        public void Go()
        {
            if (CurrentMode != Mode.Stage) return;
            CurrentMode = Mode.Run;
            sinceGo = 0f;
        }

        /// <summary>ゴールした（または勝負が決まった）。ゆっくり止まる。</summary>
        public void CoolDown()
        {
            CurrentMode = Mode.CoolDown;
            Car.Powertrain.AutoShift = true; // 止まるまでにギアを落とす
        }

        void FixedUpdate()
        {
            if (!externalStepping && Car != null && Car.IsReady) Car.command = Drive(Time.fixedDeltaTime);
        }

        public DriverCommand Drive(float dt)
        {
            if (Car == null || !Car.IsReady || path == null) return DriverCommand.Stop(Car != null ? Car.ForwardSpeed : 0f);
            float steer = LaneSteer();
            switch (CurrentMode)
            {
                case Mode.Stage:
                {
                    // クラッチを切って、アクセルで回転を保つ（回りすぎたら戻す）。ブレーキも踏んでおく
                    float throttle = Mathf.Clamp01((StageRpm - Car.Powertrain.EngineRpm) / 600f);
                    return new DriverCommand { clutch = 1f, throttle = throttle, brake = 1f };
                }
                case Mode.Run:
                {
                    sinceGo += dt;
                    if (sinceGo < ReactionDelay)
                    {
                        float throttle = Mathf.Clamp01((StageRpm - Car.Powertrain.EngineRpm) / 600f);
                        return new DriverCommand { clutch = 1f, throttle = throttle, brake = 1f };
                    }
                    // シフト: 車速から求めた回転が、決めた回転に届いたら上げる（空転で回転計だけ上がっても上げない）
                    Powertrain pt = Car.Powertrain;
                    if (!pt.AutoShift && !pt.IsShifting && pt.Gear >= 1 && pt.Gear < pt.GearCount && ShiftPoint.RoadRpm(Car) >= ShiftRpm(pt.Gear))
                        pt.ShiftUp();
                    return new DriverCommand { steer = steer, throttle = 1f };
                }
                case Mode.CoolDown:
                {
                    // 0.35G くらいで止まる（止まったらサイドブレーキ）
                    var cmd = DriverCommand.Stop(Car.ForwardSpeed, 0.35f);
                    cmd.steer = steer;
                    return cmd;
                }
                default:
                    return DriverCommand.Stop(Car.ForwardSpeed);
            }
        }

        /// <summary>車線の中心を保つハンドル（-1〜1）。前輪の位置で、車線からのずれと向きのずれを直す。</summary>
        float LaneSteer()
        {
            float v = Car.Body.linearVelocity.magnitude;
            float wheelbase = Car.spec.body.wheelbase;
            Vector3 front = Car.transform.position + Car.transform.forward * (wheelbase * 0.5f);
            TrackProjection p = path.Project(front, hint, 40f);
            if (p.sqrDistance > 30f * 30f) p = path.ProjectGlobal(front);
            hint = p.distance;
            TrackFrame ahead = path.Evaluate(p.distance + Mathf.Clamp(v * 0.25f, 0f, 8f));
            float headingError = Vector3.SignedAngle(Flat(Car.transform.forward), Flat(ahead.forward), Vector3.up);
            float crossTrack = Mathf.Atan2(-1.2f * (p.lateral - lane), v + 2f) * Mathf.Rad2Deg;
            return Mathf.Clamp((headingError + crossTrack) / Car.spec.steering.maxAngleDeg, -1f, 1f);
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }
    }
}
