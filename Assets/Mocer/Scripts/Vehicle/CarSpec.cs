using System;
using UnityEngine;

namespace Mocer.Vehicle
{
    /// <summary>デフ（左右の駆動輪に力を分ける装置）の種類。</summary>
    public enum DifferentialType
    {
        /// <summary>オープン: 左右が自由に違う速さで回れる。片輪が空転すると力が逃げる。</summary>
        Open,
        /// <summary>LSD: 左右の回転差をある程度まで抑える。ドリフト向き。</summary>
        LimitedSlip,
        /// <summary>直結（デフロック）: 左右が常に同じ速さで回る。ドリフトは安定するが小回りが苦手。</summary>
        Locked
    }

    /// <summary>車体の形（見た目だけ。箱を組み合わせた仮のボディの形を変える）。</summary>
    public enum BodyStyle { Coupe, Hatchback, Roadster, Midship, Sedan, GT }

    /// <summary>車体の寸法と重さ。</summary>
    [Serializable]
    public class BodySpec
    {
        [Tooltip("車両重量 [kg]（ドライバー込み）")]
        public float mass = 1310f;

        [Tooltip("ホイールベース（前後の車軸の距離）[m]")]
        public float wheelbase = 2.475f;

        [Tooltip("前輪にかかる重さの割合。0.54 = フロント54% : リア46%")]
        [Range(0.3f, 0.7f)] public float frontWeightRatio = 0.54f;

        [Tooltip("重心の高さ [m]。高いほどロール（傾き）と荷重移動が大きい")]
        public float comHeight = 0.47f;

        [Tooltip("回りにくさ（慣性モーメント）[kg·m²]。x=ピッチ（前後の傾き）, y=ヨー（向き）, z=ロール（左右の傾き）")]
        public Vector3 inertia = new Vector3(1750f, 1900f, 480f);

        [Tooltip("ボディの大きさ [m]。x=幅, y=高さ, z=長さ（当たり判定と仮の見た目に使う）")]
        public Vector3 size = new Vector3(1.70f, 1.10f, 4.45f);

        [Tooltip("ボディ下面と地面のすき間 [m]")]
        public float groundClearance = 0.14f;

        [Tooltip("車体の形（見た目だけ）")]
        public BodyStyle style = BodyStyle.Coupe;

        [Tooltip("見た目の 3D モデル（Resources/Cars/ の中の名前。空なら、箱を組み合わせた仮のボディ）。見た目だけで、走りには使わない")]
        public string visualModel = "";
    }

    /// <summary>車軸1本分（前または後ろ）のサスペンションとタイヤ。</summary>
    [Serializable]
    public class AxleSpec
    {
        [Tooltip("トレッド（左右のタイヤの距離）[m]")]
        public float track = 1.47f;

        [Header("サスペンション")]
        [Tooltip("バネの硬さ [N/m]。1m縮めるのに必要な力")]
        public float springRate = 38000f;

        [Tooltip("ダンパー（縮むとき）[N·s/m]。揺れを抑える力")]
        public float damperBump = 2600f;

        [Tooltip("ダンパー（伸びるとき）[N·s/m]")]
        public float damperRebound = 4600f;

        [Tooltip("スタビライザー [N/m]。左右の縮み量の差を抑えてロールを減らす")]
        public float antiRollBar = 14000f;

        [Tooltip("設計位置から縮める量 [m]")]
        public float bumpTravel = 0.09f;

        [Tooltip("設計位置から伸びられる量 [m]")]
        public float droopTravel = 0.10f;

        [Tooltip("底付き時に効く硬いバネ [N/m]")]
        public float bumpStopRate = 250000f;

        [Tooltip("キャンバー角 [度]。マイナス=タイヤの上側が内側へ倒れている（ネガティブキャンバー）。\nコーナーで外側のタイヤが路面にしっかり当たるようになる")]
        public float camberDeg = -1.5f;

        [Tooltip("サスペンションが1m縮んだときにキャンバーがマイナス側へ増える量 [度/m]。\n車体が傾いてもタイヤを立てておくための仕組み")]
        public float camberGainDegPerM = 12f;

        [Header("ホイールとタイヤ")]
        [Tooltip("タイヤ半径 [m]")]
        public float wheelRadius = 0.316f;

        [Tooltip("タイヤ幅 [m]（見た目用）")]
        public float wheelWidth = 0.215f;

        [Tooltip("ホイール+タイヤの回りにくさ [kg·m²]")]
        public float wheelInertia = 1.1f;

        public TireParams tire = new TireParams();
    }

    /// <summary>エンジン。</summary>
    [Serializable]
    public class EngineSpec
    {
        [Tooltip("アクセル全開時のトルク [N·m]。横軸=回転数(rpm)")]
        public AnimationCurve torqueCurve = new AnimationCurve();

        [Tooltip("アイドリング回転数 [rpm]")]
        public float idleRpm = 900f;

        [Tooltip("レブリミット [rpm]。これを超えると燃料カットされる")]
        public float redlineRpm = 7200f;

        [Tooltip("ローンチコントロールで止めておく回転 [rpm]。0 なら使わない（回転の上限まで回る）。\n" +
                 "止まっていて、クラッチを切っている間（サイドブレーキを引いても切れる）だけ、この回転で燃料をカットして、それ以上回らないようにする。\n" +
                 "発進の回転を毎回そろえるための装置で、本物のチューニングカーにもある。ガレージのセッティング「発進の回転」で決める")]
        public float launchControlRpm = 0f;

        [Tooltip("エンジン回転部分の回りにくさ [kg·m²]。小さいほど吹け上がりが速い")]
        public float inertia = 0.20f;

        [Tooltip("エンジン内部の抵抗 [N·m]（回転数によらない分）")]
        public float frictionBase = 15f;

        [Tooltip("エンジン内部の抵抗 [N·m / 1000rpm]。エンジンブレーキの強さを決める")]
        public float frictionPerKrpm = 9f;

        [Tooltip("アクセルの効き方 0〜1（2026-12-07 に試しに作った。どれにするかはユーザーと決める）。\n" +
                 "0 = アクセルの量とエンジンの力が比例する（アクセル半分なら、全開の約半分の力）。前と同じ。\n" +
                 "1 = 本物のエンジンに近い効き方。アクセルは吸う空気を絞る弁なので、空気をあまり吸わない低い回転では、浅く踏んでも全開に近い力が出る。" +
                 "高い回転ほど、アクセルの量どおりの力に近づく。全開とアクセルを離したときの力は変わらない")]
        [Range(0f, 1f)] public float throttleProgression = 0f;

        [Header("ターボ")]
        [Tooltip("ターボ付きか。ターボは排気の勢いで空気を押し込むので、踏んでから力が出るまでに遅れ（ターボラグ）がある")]
        public bool turbo = true;

        [Tooltip("過給（ブースト）がかかりきったとき、トルクが何割増えるか。0.7 = 7割増し")]
        public float boostGain = 0.7f;

        [Tooltip("ブーストがかかり始める回転数 [rpm]")]
        public float spoolStartRpm = 1800f;

        [Tooltip("ブーストが最大までかかる回転数 [rpm]")]
        public float fullBoostRpm = 3400f;

        [Tooltip("ターボラグ [秒]。踏んでからブーストが立ち上がるまでの時間の目安（4000rpm時）")]
        public float turboLag = 0.4f;
    }

    /// <summary>変速機とクラッチ。</summary>
    [Serializable]
    public class GearboxSpec
    {
        [Tooltip("各ギアのギア比（1速から順に）")]
        public float[] ratios = { 3.321f, 1.902f, 1.308f, 1.000f, 0.759f };

        [Tooltip("AT で、駆動輪が空転していても、回転の上限に 0.3 秒当たり続けたら 1 段上げるか（2026-12-07 に試しに作った。どうするかはユーザーと決める）。\n" +
                 "切（前と同じ）: 空転している間は変速しない。ヘアピンでブレーキして 1 速に入ったまま全開にすると、後輪が空転して回転の上限に張りつくことがある")]
        public bool upshiftAtLimiterWhileSliding = false;

        [Tooltip("バックギアのギア比")]
        public float reverseRatio = 3.382f;

        [Tooltip("最終減速比（デフのギア比）")]
        public float finalDrive = 4.083f;

        [Tooltip("変速にかかる時間 [s]。この間は駆動が切れる")]
        public float shiftTime = 0.22f;

        [Tooltip("クラッチが伝えられる最大トルク [N·m]")]
        public float clutchMaxTorque = 480f;

        [Tooltip("自動クラッチがつながり始める回転数 [rpm]")]
        public float launchRpmStart = 1200f;

        [Tooltip("自動クラッチが完全につながる回転数 [rpm]")]
        public float launchRpmFull = 4000f;

        [Tooltip("ATモードでシフトアップする回転数 [rpm]")]
        public float upshiftRpm = 6900f;

        [Tooltip("ATモードでシフトダウンする回転数 [rpm]")]
        public float downshiftRpm = 2600f;
    }

    /// <summary>デフ。</summary>
    [Serializable]
    public class DifferentialSpec
    {
        public DifferentialType type = DifferentialType.LimitedSlip;

        [Tooltip("LSD: 何もしなくても効いている固定の拘束トルク [N·m]")]
        public float preloadTorque = 80f;

        [Tooltip("LSD: 加速時、駆動トルクの何割まで左右を拘束するか")]
        [Range(0f, 1f)] public float lockPower = 0.55f;

        [Tooltip("LSD: 減速時（エンジンブレーキ）、何割まで拘束するか。0なら1way、lockPowerと同じなら2way")]
        [Range(0f, 1f)] public float lockCoast = 0.40f;
    }

    /// <summary>駆動方式（どの車輪にエンジンの力を伝えるか）。</summary>
    public enum DriveLayout
    {
        /// <summary>後輪駆動（FR・MR）。アクセルでお尻を出しやすい。</summary>
        RearWheelDrive,
        /// <summary>前輪駆動（FF）。安定しているが、踏みすぎると曲がりにくい（アンダーステア）。</summary>
        FrontWheelDrive,
        /// <summary>四輪駆動（4WD）。立ち上がりの加速が強く、雨にも強い。</summary>
        AllWheelDrive
    }

    /// <summary>エンジンの位置（重さの配分と、表示用）。</summary>
    public enum EnginePosition { Front, Mid }

    /// <summary>駆動系の配置。</summary>
    [Serializable]
    public class DrivetrainSpec
    {
        public DriveLayout layout = DriveLayout.RearWheelDrive;
        public EnginePosition engine = EnginePosition.Front;

        [Tooltip("4WD: 前輪へ配る力の割合（0.4 = 前40% : 後60%）")]
        [Range(0.1f, 0.9f)] public float frontTorqueShare = 0.4f;

        [Tooltip("4WD: 前後の回転差を抑える強さ（駆動トルクの何割まで）。大きいほど直結に近い")]
        [Range(0f, 1f)] public float centerLock = 0.3f;

        [Tooltip("4WD: 前後の回転差を抑える固定の拘束トルク [N·m]")]
        public float centerPreload = 60f;

        [Tooltip("前輪のデフ（FF・4WD）")]
        public DifferentialSpec frontDifferential = new DifferentialSpec { type = DifferentialType.Open, preloadTorque = 0f, lockPower = 0f, lockCoast = 0f };

        [Tooltip("駆動系の伝達効率（エンジンの力のうち、タイヤまで届く割合）。0 なら駆動方式の標準の値を使う（2 輪駆動 0.87、4WD 0.82）。\n" +
                 "本物の車では、ギア・プロペラシャフト・デフの摩擦で力の一部が熱になって失われる（駆動ロス）。")]
        [Range(0f, 1f)] public float efficiency = 0f;

        /// <summary>2 輪駆動（FR・MR・FF）の標準の伝達効率（駆動ロス 13%）。</summary>
        public const float TwoWheelDriveEfficiency = 0.87f;
        /// <summary>4WD の標準の伝達効率（駆動ロス 18%。前後に力を分ける部品が多いぶん、失われる力が多い）。</summary>
        public const float AllWheelDriveEfficiency = 0.82f;

        /// <summary>
        /// 実際に使う伝達効率 0〜1。efficiency が 0（決めていない。古いシーンに残った車もこうなる）なら、駆動方式の標準の値。
        /// </summary>
        public float Efficiency => efficiency > 0f ? Mathf.Clamp01(efficiency) : DefaultEfficiency(layout);

        /// <summary>駆動方式ごとの標準の伝達効率。</summary>
        public static float DefaultEfficiency(DriveLayout layout)
            => layout == DriveLayout.AllWheelDrive ? AllWheelDriveEfficiency : TwoWheelDriveEfficiency;

        /// <summary>前輪に配る力の割合。</summary>
        public float FrontShare => layout == DriveLayout.FrontWheelDrive ? 1f : layout == DriveLayout.AllWheelDrive ? frontTorqueShare : 0f;

        /// <summary>表示用の名前（FR / FF / MR / 4WD）。</summary>
        public string LayoutName => layout == DriveLayout.FrontWheelDrive ? "FF" : layout == DriveLayout.AllWheelDrive ? "4WD"
                                  : engine == EnginePosition.Mid ? "MR" : "FR";
    }

    /// <summary>ブレーキ。</summary>
    [Serializable]
    public class BrakeSpec
    {
        [Tooltip("4輪合計の最大ブレーキトルク [N·m]")]
        public float maxTorque = 5500f;

        [Tooltip("前輪に配分する割合。大きいほど前が先にロックする")]
        [Range(0.4f, 0.8f)] public float frontBias = 0.64f;

        [Tooltip("サイドブレーキのトルク（後輪1つあたり）[N·m]")]
        public float handbrakeTorque = 2600f;
    }

    /// <summary>運転を助ける電子制御。プレイ中にオン/オフできる。</summary>
    [Serializable]
    public class DrivingAids
    {
        [Tooltip("ABS: ブレーキでタイヤがロックしそうになったら自動でゆるめる。ブレーキ中もハンドルが効く")]
        public bool abs = true;

        [Tooltip("ABSが作動するスリップ率（この割合以上タイヤが路面より遅く回ったらゆるめる）")]
        public float absSlipRatio = 0.13f;

        [Tooltip("TCS: 駆動輪が空転したら自動でアクセルを戻す。ドリフトしたいときは切る")]
        public bool tcs = false;

        [Tooltip("TCSが作動するスリップ率")]
        public float tcsSlipRatio = 0.2f;
    }

    /// <summary>ステアリング。</summary>
    [Serializable]
    public class SteeringSpec
    {
        [Tooltip("前輪が切れる最大角度 [度]。ドリフト車は大きめ")]
        public float maxAngleDeg = 40f;

        [Tooltip("アッカーマン率 0〜1。曲がるとき、内側の前輪を外側より多く切る度合い。\n" +
                 "曲がるとき、内側の前輪は外側より小さい円を回るので、本物の車は内側を多く切って、左右の前輪が同じ点を中心に回るようにしてある（アッカーマン機構）。\n" +
                 "1 = 左右の前輪がぴったり同じ点を中心に回る角度。0 = 左右とも同じ角度（低速で切りきると、左右の前輪が引っぱり合って進みにくい）。\n" +
                 "ハンドルの角度（SteerAngleDeg）は、多く切れる内側の前輪の角度。外側の前輪をこの割合で少なく切る。\n" +
                 "大きくすると、低速で切りきったときは進みやすいが、ドリフトでカウンターを当てたときは左右の前輪の向きがずれて、ドリフト中の速さが落ちる\n" +
                 "（本物のドリフト車がアッカーマンを減らすのと同じ理由）。\n" +
                 "初期値 0.75（2026-12-07 にユーザーが試走して決めた。0〜1 を走り比べて「0.75 や 1.00 だとヘアピンのドリフトのコントロールがしやすい」。\n" +
                 "1 は長いドリフトで遅くなり、ドリフトが終わりにくくなるので 0.75。6 台すべて同じ。docs/pitfalls.md）")]
        [Range(0f, 1f)] public float ackermann = 0.75f;
    }

    /// <summary>空力。</summary>
    [Serializable]
    public class AeroSpec
    {
        [Tooltip("空気抵抗の大きさ Cd×前面投影面積 [m²]")]
        public float dragArea = 0.57f;

        [Tooltip("前輪側のダウンフォース係数×面積 [m²]。速度の2乗に比例して前輪を路面に押し付ける")]
        public float downforceFront = 0f;

        [Tooltip("後輪側のダウンフォース係数×面積 [m²]。ウイングを付けると増える")]
        public float downforceRear = 0f;
    }

    /// <summary>
    /// 車1台分の「素の性能」をまとめたデータ。
    /// ScriptableObject なので、Projectウィンドウでアセットとして保存し、Inspectorで数値を調整できる。
    /// 車種の追加やアップグレードは、このデータを増やす／書き換えることで行う。
    /// </summary>
    [CreateAssetMenu(menuName = "MOCER/Car Spec（車の性能データ）", fileName = "NewCarSpec")]
    public class CarSpec : ScriptableObject
    {
        [Tooltip("ゲーム内で表示する車名")]
        public string displayName = "New Car";

        public BodySpec body = new BodySpec();
        [Tooltip("前の車軸")] public AxleSpec front = new AxleSpec();
        [Tooltip("後ろの車軸")] public AxleSpec rear = new AxleSpec();
        public EngineSpec engine = new EngineSpec();
        public GearboxSpec gearbox = new GearboxSpec();
        [Tooltip("後輪のデフ")]
        public DifferentialSpec differential = new DifferentialSpec();
        [Tooltip("駆動方式（FR / FF / MR / 4WD）")]
        public DrivetrainSpec drivetrain = new DrivetrainSpec();
        public BrakeSpec brakes = new BrakeSpec();
        public SteeringSpec steering = new SteeringSpec();
        public AeroSpec aero = new AeroSpec();
    }
}
