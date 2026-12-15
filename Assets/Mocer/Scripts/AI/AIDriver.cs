using System;
using Mocer.Controls;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.AI
{
    /// <summary>AIの強さ（走り方の決まりごと）。</summary>
    [Serializable]
    public class AISkill
    {
        public string name = "普通";

        [Tooltip("「このくらい曲がれるはず」という見込みの摩擦係数。大きいほどコーナーを速く回る（大きすぎるとはみ出す）")]
        public float grip = 0.75f;

        [Tooltip("ブレーキで落とす減速の見込み [G]。大きいほどブレーキを遅らせる")]
        public float brakeG = 0.55f;

        [Tooltip("きついヘアピンでサイドブレーキを使ってドリフトで向きを変えるか")]
        public bool driftHairpins;

        [Tooltip("峠で、前の車がこの割合（出したい速さに対して）より遅ければ抜きにいく。大きいほど、少しの隙でも抜きにいく")]
        [Range(0.5f, 1f)] public float passWhenSlowerThan = 0.9f;

        [Tooltip("腕前の段階（E〜SS。ストーリーの相手。空ならふつうの強さ）")]
        public string tier = "";

        [Tooltip("峠で、目標の速さより遅ければアクセル全開にするか（上手な人の踏み方。切なら、目標に近づくほど控えめに踏む）")]
        public bool fullThrottle;

        [Tooltip("空転防止（TCS）を使うか。上手な人は切って、立ち上がりで少し滑らせながら加速する")]
        public bool tcs = true;

        [Tooltip("峠で、ブレーキを思いきり踏める強さの何割で見込むか（大きいほど、ぎりぎりまでブレーキを遅らせる）")]
        [Range(0.6f, 1f)] public float brakePlan = 0.85f;

        public AISkill Clone() => (AISkill)MemberwiseClone();

        /// <summary>
        /// 腕前の段階（Tier。2026-12-10、ユーザー: 「相手によって腕前が変わるようにしたい。Tierみたいなのを細かく設ける感じとか？
        /// 御堂はトップクラスみたいな感じで」）。
        /// 峠では、grip と brakeG は「その車のタイヤが出せる限界（摩擦係数）の何割まで使うか」（AIDriver.TireMu を掛ける）。
        /// サーキット（走行ラインを使わない）では、いままでどおり、そのままの値で走る。
        ///   E  はじめたばかり / D  走り始めて少し / C  そこそこ走れる / B  峠の常連 / A  チームの主力 / S  名の知れた走り屋 / SS  トップクラス
        /// </summary>
        public static readonly AISkill[] Tiers =
        {
            new AISkill { tier = "E", name = "E（はじめたばかり）", grip = 0.66f, brakeG = 0.55f, passWhenSlowerThan = 0.8f },
            new AISkill { tier = "D", name = "D（走り始めて少し）", grip = 0.72f, brakeG = 0.62f, passWhenSlowerThan = 0.82f },
            new AISkill { tier = "C", name = "C（そこそこ走れる）", grip = 0.78f, brakeG = 0.7f, passWhenSlowerThan = 0.85f },
            new AISkill { tier = "B", name = "B（峠の常連）", grip = 0.84f, brakeG = 0.8f, passWhenSlowerThan = 0.88f },
            new AISkill { tier = "A", name = "A（チームの主力）", grip = 0.89f, brakeG = 0.88f, passWhenSlowerThan = 0.91f },
            // S と SS は、立ち上がりでアクセル全開・ブレーキをぎりぎりまで遅らせる（上手な人の走り方）。TCS を切ると、霧坂の 2.6km あたりで立ち上がりに回った
            new AISkill { tier = "S", name = "S（名の知れた走り屋）", grip = 0.91f, brakeG = 0.95f, passWhenSlowerThan = 0.94f, fullThrottle = true, brakePlan = 0.9f },
            // SS は限界の 92%。S との差は小さい（AI はもうタイヤの限界の近くで走っていて、これより攻めると 1 か所の滑りで 5 秒失う。
            // 93% / ブレーキ 1.0 / 見込み 0.95 では、力の小さい車で S より遅くなった。2026-12-11）
            new AISkill { tier = "SS", name = "SS（トップクラス）", grip = 0.92f, brakeG = 0.97f, passWhenSlowerThan = 0.97f, fullThrottle = true, brakePlan = 0.92f },
        };

        /// <summary>その段階の腕前（知らない段階なら C）。</summary>
        public static AISkill Tier(string id)
        {
            foreach (AISkill t in Tiers) if (t.tier == id) return t.Clone();
            return Tiers[2].Clone();
        }

        /// <summary>
        /// 3段階の強さ。峠「霧坂」（約3.5kmに延ばしたあと）を1台で走ったときのタイムの目安（ノーマルの車）:
        /// ルーキー 約2分45秒 / 中級 約2分33秒 / 走り屋 約2分24秒。
        /// （延ばす前の約1.8kmの峠では、約1分27秒 / 約1分21秒 / 約1分16秒だった）
        /// 走り屋のヘアピンのドリフト（driftHairpins）は、道を広げたあとは遅くなりガードレールにこするので、いまは使っていない。
        /// </summary>
        public static readonly AISkill[] Levels =
        {
            new AISkill { name = "ルーキー", grip = 0.66f, brakeG = 0.5f },
            new AISkill { name = "中級", grip = 0.78f, brakeG = 0.65f },
            new AISkill { name = "走り屋", grip = 0.9f, brakeG = 0.8f, driftHairpins = false },
        };

        public static AISkill Level(int index) => Levels[Mathf.Clamp(index, 0, Levels.Length - 1)].Clone();
    }

    /// <summary>
    /// AIドライバー。プレイヤーと同じ車の物理の上で、ハンドル・アクセル・ブレーキを操作して走る（ズルはしない）。
    ///
    ///  ・ハンドル: 道の真ん中の線をなぞる（Stanley法）。
    ///    車の向きとコースの向きのずれ・中心からの横のずれを打ち消し、カーブに合わせた舵角を先に足す。
    ///    （レコードラインも試したが、狭い峠では壁に近づきすぎてかえって遅かったので使っていない）
    ///  ・速さ: 先のカーブを見て、曲がれる速さまでブレーキで落とす。雨やタイヤの状態で曲がれる見込みを下げる。
    ///  ・前に車がいるとき: 追突しないよう、止まれる距離を保って速さを合わせる。
    ///  ・止まってしまったら: しばらくしたら自分でコースに戻る。
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    [DefaultExecutionOrder(-10)] // 車の物理より先に指示を出す
    public class AIDriver : MonoBehaviour
    {
        public TrackRuntime track;
        public AISkill skill = new AISkill();

        [Tooltip("true の間はブレーキを踏んで止まっている（スタート前のカウントダウンなど）")]
        public bool hold;

        [Tooltip("hold の間、走っていればこの強さでブレーキをかける")]
        public float holdBrake = 1f;

        [Tooltip("true の間は、ハンドルと前の車への注意はそのままに、ゆっくり減速して止まる（ゴールしたあと）")]
        public bool coolDown;

        [Tooltip("true にすると FixedUpdate で自動計算しない（テストから Drive を呼ぶ用）")]
        public bool externalStepping;

        [Tooltip("止まってから自分でコースに戻るまでの時間 [秒]")]
        public float recoverAfter = 3f;

        public VehicleController Car { get; private set; }

        /// <summary>いま目指している速さ [km/h]（表示・テスト用）。</summary>
        public float TargetSpeedKmh { get; private set; }

        /// <summary>前の車に合わせて速さを抑えているか（表示・テスト用）。</summary>
        public bool Following { get; private set; }

        /// <summary>止まっている車をよけるため、中心線から右へずらしている量 [m]（表示・テスト用）。</summary>
        public float LaneOffset => laneOffset;

        /// <summary>自分でコースに戻った回数。</summary>
        public int Recoveries { get; private set; }

        TrackPath path;
        TrackDefinition def;
        float distanceHint;
        float stuckTimer;

        // ---- 前の車にふさがれて動けないとき（2026-12-10、ユーザー: 「相手の前でスピンしてしまった時に、私の車が邪魔で進めなくなっている
        //      ことがありました。そういう場合にはきちんとバックをして、追い抜いていくようにすることはできない？」） ----
        float blockedClose;   // すぐ前（5m 以内）の車にふさがれて、ほとんど動けていない時間
        float reverseLeft;    // バックしている残りの時間
        float escapeLeft;     // バックのあと、空いている側へ出て抜けていく残りの時間
        float escapeLane;     // 抜けていく横の位置
        bool closeBlocker;    // このステップで、すぐ前に車がいたか
        float blockerLateral; // その車の横の位置
        float reverseFrom;    // バックを始めたコース上の位置

        /// <summary>前の車にふさがれてバックした回数（テスト用）。</summary>
        public int Reversals { get; private set; }

        /// <summary>いまバックしているか（テスト用）。</summary>
        public bool Reversing => reverseLeft > 0f;
        float laneOffset; // 中心線から右へずらして走る量 [m]（止まっている車をよけるとき）
        readonly System.Collections.Generic.Dictionary<VehicleController, float> slowTime = new System.Collections.Generic.Dictionary<VehicleController, float>();
        float blockedTotal; // 止まっている車の後ろで、抜けられずに止まっている時間
        VehicleController passTarget; // いま抜こうとしている車
        float passLane, passTime, passCooldown;
        readonly System.Collections.Generic.List<(float delta, float lateral)> nearby = new System.Collections.Generic.List<(float, float)>();
        readonly System.Collections.Generic.List<float> mirrors = new System.Collections.Generic.List<float>(); // 後ろから速く来る車の横位置
        readonly System.Collections.Generic.Dictionary<VehicleController, float> lastSpeed = new System.Collections.Generic.Dictionary<VehicleController, float>();
        readonly System.Collections.Generic.Dictionary<VehicleController, float> otherDecel = new System.Collections.Generic.Dictionary<VehicleController, float>();

        /// <summary>いま、ほかの車を抜こうとしているか（表示・テスト用）。</summary>
        public bool Passing => passTarget != null;

        /// <summary>追い抜きを始めた回数（テスト用）。</summary>
        public int PassAttempts { get; private set; }
        float flickLeft, sinceFlick = 99f; // ヘアピンでのサイドブレーキ（ドリフトのきっかけ）
        float flickDir;                     // ドリフトする向き（右カーブなら+1）
        float coolTarget = 999f;            // ゴール後に落としていく目標の速さ

        [Tooltip("ヘアピンでドリフトしている時間 [秒]（サイドブレーキのあと、この間は角度を保つ）")]
        public float driftHoldSeconds = 1.2f;

        [Tooltip("ヘアピンでのドリフトの角度の目標 [度]")]
        public float driftTargetAngle = 20f;

        /// <summary>ヘアピンでサイドブレーキを使った回数（テスト用）。</summary>
        public int Flicks { get; private set; }

        /// <summary>サイドブレーキを使った場所（コース上の距離 [m]。テスト用）。</summary>
        public readonly System.Collections.Generic.List<float> FlickPlaces = new System.Collections.Generic.List<float>();

        void Awake()
        {
            Car = GetComponent<VehicleController>();
        }

        void Start() { Initialize(); }

        /// <summary>
        /// AI が走る走行ライン（アウト・イン・アウト。画面の走行ラインと同じ作り方）。コースごとに 1 回だけ作る。
        /// 2026-12-08 までは道の真ん中の線を走り、そこで曲がれる速さを計算していたので、道幅いっぱいに走る人よりずっと遅かった
        /// （ユーザーの試走「強そうにしている割に弱い」）。
        /// </summary>
        RacingLine line;
        static readonly System.Collections.Generic.Dictionary<TrackPath, RacingLine> lines = new System.Collections.Generic.Dictionary<TrackPath, RacingLine>();

        /// <summary>
        /// その車のタイヤが出せる横の摩擦係数（前と後ろの小さいほう。タイヤの種類も入っている）。峠では、腕前（grip・brakeG）にこれを掛ける。
        /// 2026-12-10 までは掛けていなかったので、AI はどのタイヤでも摩擦係数 1 のつもりで走り、セミスリック（約 1.25）の御堂でも
        /// ヘアピン以外のコーナーが遅かった（ユーザー: 「まだまだヘアピン以外のコーナリングが遅い」）。サーキットは 1（前のまま）
        /// </summary>
        float TireMu => line != null && Car != null ? Mathf.Min(Car.spec.front.tire.peakFrictionLat, Car.spec.rear.tire.peakFrictionLat) : 1f;

        /// <summary>ブレーキで落とせる見込み [G]（峠ではタイヤの摩擦係数を掛ける）。</summary>
        float BrakeG => skill.brakeG * TireMu;

        /// <summary>道の端から、AI の走行ラインを離す距離 [m]（車の幅の半分＋ゆとり）。</summary>
        public const float LineEdgeMargin = 2.0f;

        /// <summary>そのコースの、AI が走る走行ライン。</summary>
        public static RacingLine LineFor(TrackPath path, float halfWidth)
        {
            if (path == null) return null;
            if (!lines.TryGetValue(path, out RacingLine l))
            {
                l = new RacingLine(path, halfWidth, LineEdgeMargin);
                lines[path] = l;
            }
            return l;
        }

        /// <summary>走行ラインの横の位置 [m]（道の真ん中から右が+）。</summary>
        float LineLateral(float distance) => line != null ? line.LateralAt(distance) : 0f;

        /// <summary>いま、走行ライン以外を走っているか（抜く・よける・並ぶ・近くに車がいる。前のステップで決めたもの）。</summary>
        bool laneSpecial;

        /// <summary>
        /// 横に車が並んでいるか（前のステップで決めたもの）。並んでいるときは、走行ラインではなく、
        /// 前と同じ「道の真ん中を基準に、抜く・よける」走り方にする（ラインへ寄ると、横の車にぶつかる）。
        /// 真後ろを追うときはラインのまま（道の真ん中を走らせたら、前の車に離されすぎた。2026-12-08）
        /// </summary>
        bool traffic;
        float trafficHold;

        /// <summary>走行ラインのいちばんきつい曲がり具合（前後 4m の中で）[1/m]。</summary>
        float LineCurvature(float distance)
        {
            if (line == null) return MaxCurvature(path, distance);
            float r = float.MaxValue;
            for (float w = -4f; w <= 4f; w += 2f) r = Mathf.Min(r, line.RadiusAt(distance + w));
            return 1f / Mathf.Max(r, 1f);
        }

        public void Initialize()
        {
            if (path != null || track == null) return;
            path = track.Path;
            def = track.definition;
            // 走行ラインを走るのは峠だけ（2026-12-08）。サーキットは前の走り方（道の真ん中を基準に、抜く・よける）のまま
            // （ユーザーの試走で「走りやすい」、相手の強さに不満は無かった。ラインで走らせると、速いコーナーの手前で止まりきれず回った）
            line = def.kind == TrackKind.Touge ? LineFor(path, def.HalfWidth) : null;
            // AIも、車に付いている ABS と TCS（空転防止）を使う（プレイヤーもボタンで入れられる装備）
            if (Car != null)
            {
                Car.aids.abs = true;
                Car.aids.tcs = true;
            }
            distanceHint = path.ProjectGlobal(transform.position).distance;
        }

        /// <summary>コース上の位置の手がかりをやり直す（スタート位置へ置き直したとき）。</summary>
        public void ResetProgress(float trackDistance)
        {
            distanceHint = trackDistance;
            stuckTimer = 0f;
            laneOffset = 0f;
            laneSpecial = false;
            traffic = false;
            blockedClose = reverseLeft = escapeLeft = 0f;
            trafficHold = 0f;
            passTarget = null;
            slowTime.Clear();
            lastSpeed.Clear();
            otherDecel.Clear();
            blockedTotal = 0f;
        }

        void FixedUpdate()
        {
            if (!externalStepping) Car.command = Drive(Time.fixedDeltaTime);
        }

        /// <summary>1ステップぶんの操作を決める。</summary>
        public DriverCommand Drive(float dt)
        {
            Initialize();
            if (path == null || Car == null || !Car.IsReady) return default;
            if (hold)
            {
                stuckTimer = 0f;
                return DriverCommand.Stop(Car.ForwardSpeed, holdBrake);
            }

            Vector3 velocity = Car.Body.linearVelocity;
            float v = velocity.magnitude;

            float wheelbase = Car.spec.body.wheelbase;
            Vector3 front = Car.transform.position + Car.transform.forward * (wheelbase * 0.5f);
            TrackProjection p = path.Project(front, distanceHint, 40f);
            if (p.sqrDistance > 30f * 30f) p = path.ProjectGlobal(front);
            distanceHint = p.distance;


            // ---- ハンドル ----
            // 少し先の「走りたい所」をねらって切る（ピュアパーシュート: 後ろの車軸から、ねらう点へ円弧で向かう切れ角）。
            // 2026-12-08 までは道の真ん中の向きに合わせ、横のずれをゆっくり直していたので、左右に動く走行ラインに付いていけず、
            // ラインから 3m ずれてヘアピンで回ることがあった
            float pursuit = Mathf.Clamp(v * 0.35f, 4f, 16f);  // ねらう点までの距離（速いほど遠く。遠すぎると内側を大きく切って、ラインから外れた）
            float aimLateral = !laneSpecial ? LineLateral(p.distance + pursuit) : laneOffset;
            TrackFrame aimFrame = path.Evaluate(p.distance + pursuit);
            Vector3 aim = aimFrame.position + aimFrame.right * aimLateral;
            Vector3 rear = Car.transform.position - Car.transform.forward * (wheelbase * 0.5f);
            Vector3 toAim = Flat(aim - rear);
            float alpha = Vector3.SignedAngle(Flat(Car.transform.forward), toAim, Vector3.up) * Mathf.Deg2Rad;
            float aimDistance = Mathf.Max(new Vector2(aim.x - rear.x, aim.z - rear.z).magnitude, 1f);
            float steerDeg = Mathf.Atan(2f * wheelbase * Mathf.Sin(alpha) / aimDistance) * Mathf.Rad2Deg;
            if (line == null)
            {
                // 走行ラインを使わないコース（サーキット）は、前のハンドルの決め方のまま（道の真ん中の向き＋横のずれ＋曲がり具合）
                float lookAhead = Mathf.Clamp(v * 0.25f, 0f, 8f);
                TrackFrame ahead = path.Evaluate(p.distance + lookAhead);
                float headingError = Vector3.SignedAngle(Flat(Car.transform.forward), Flat(ahead.forward), Vector3.up);
                float crossTrack = Mathf.Atan2(-1.2f * (p.lateral - laneOffset), v + 2f) * Mathf.Rad2Deg;
                steerDeg = headingError + crossTrack + Mathf.Atan(wheelbase * ahead.curvature) * Mathf.Rad2Deg;
            }
            // 滑っているときは、進んでいる向きの分だけ前輪を戻す（カウンター）。後ろが流れて向きが変わりすぎるのを抑える
            if (v > 3f && line != null)
            {
                float travel = Vector3.SignedAngle(Flat(Car.transform.forward), Flat(velocity), Vector3.up); // 進む向き（右が+）
                steerDeg += Mathf.Clamp(travel, -30f, 30f) * 0.9f;
            }

            // ---- 速さ ----
            // 雨・タイヤの摩耗や熱でグリップが落ちていれば、そのぶん曲がれる見込みを下げる
            // 先の道の速さを決めるグリップ。雨の日は、乾いたトンネルの中でも「コース全体のぬれ具合と水の深さ」で考える
            float grip = skill.grip * TireMu * Mathf.Clamp(DriveAssist.RearGripRatio(Car, true), 0.3f, 1.1f);
            float target = PlanSpeed(p.distance, v, grip, laneSpecial || line == null ? laneOffset : p.lateral, laneSpecial || line == null);

            // ---- まわりの車 ----
            //  ・前の車: 追突しないよう、相手の速さまで止まれる距離を保つ。遅い車には横から並びかけて抜く
            //  ・止まっている車: 横をゆっくり抜ける（抜けなければ、プレイヤーの R と同じく先へ置き直す）
            //  ・横に並んでいる車: そちらへ寄らない（離れる）
            Following = false;
            // ふだんは走行ラインを走る（少し先のラインの位置へ。抜く・よける・並ぶときは下で変える）。近くに車がいれば道の真ん中を基準に
            float wantedLane = traffic ? 0f : LineLateral(p.distance + v * 0.2f);
            bool nearTraffic = false;
            bool laneFromParked = false, laneFromSide = false;
            TrackProjection self = path.Project(Car.Body.position, p.distance, 20f); // 自分の車の中心
            float length = Car.spec.body.size.z;
            float planned = target;                         // まわりの車がいなければ出したい速さ
            float decel = BrakeG * 9.81f * 0.85f;
            float lookFor = Mathf.Max(60f, v * v / (2f * decel) + 30f); // 速いほど遠くの車まで見る（止まるのに要る距離＋ゆとり）
            float laneLimit = def.HalfWidth - 1.2f;         // 追い抜きで、車の中心を道の真ん中からずらせる限界
            nearby.Clear();
            closeBlocker = false;
            mirrors.Clear();
            foreach (VehicleController other in VehicleController.All)
            {
                if (other == Car || other.Body == null) continue;
                TrackProjection op = path.Project(other.Body.position, self.distance, lookFor + 10f);
                float centerDelta = path.DeltaDistance(self.distance, op.distance); // 相手の中心が、自分の中心より何m前か
                float gap = centerDelta - length;                                  // 前の車のお尻までのすき間
                if (gap > lookFor) continue;                                       // 遠い
                if (centerDelta < -length - 0.5f)
                {
                    // 後ろの車（ミラー）: 30m 以内で、こちらより速く近づいてくる車は覚えておく（その側へ寄らないため）
                    if (centerDelta > -30f)
                    {
                        float behindSpeed = Vector3.Dot(other.Body.linearVelocity, path.Evaluate(op.distance).forward);
                        if (behindSpeed > v - 1f) mirrors.Add(op.lateral);
                    }
                    continue;
                }
                float latSep = Mathf.Abs(op.lateral - self.lateral);              // 横のずれ（車の中心どうし）
                if (centerDelta > 0f && gap < 3f && latSep < 1.9f) { closeBlocker = true; blockerLateral = op.lateral; } // すぐ前をふさいでいる（重なっている）
                if (Mathf.Abs(centerDelta) < length + 3f) nearTraffic = true;       // 横に並んでいる（重なっている）
                if (Mathf.Abs(centerDelta) < length + 3f) nearby.Add((centerDelta, op.lateral));
                float otherSpeed = Mathf.Max(0f, Vector3.Dot(other.Body.linearVelocity, path.Evaluate(op.distance).forward));
                // 相手がどれだけ強くブレーキをかけているか（速さの変わり方から）
                lastSpeed.TryGetValue(other, out float previous);
                otherDecel.TryGetValue(other, out float braking);
                braking = Mathf.Lerp(braking, Mathf.Max(0f, (previous - otherSpeed) / Mathf.Max(dt, 1e-4f)), 1f - Mathf.Exp(-dt / 0.1f));
                lastSpeed[other] = otherSpeed;
                otherDecel[other] = braking;
                // 2秒以上ほとんど動いていない車を「止まっている」とみなす（スタート直後の相手は除く）
                slowTime.TryGetValue(other, out float slow);
                slow = otherSpeed < 3f ? slow + dt : 0f;
                slowTime[other] = slow;
                bool parked = slow > 2f && gap < 40f;
                // 道の外（エスケープゾーンなど）で横に大きく離れて止まっている車は、気にしない
                if (parked && Mathf.Abs(op.lateral) > def.HalfWidth + 1f && latSep > 3f) continue;
                if (parked)
                {
                    // 止まっている車: 横を通れる側（いまいる側を優先）へ寄せながら、ゆっくり近づいて抜ける
                    float limit = Mathf.Min(def.WallDistance - 1.3f, def.HalfWidth + 0.5f); // 車の中心が寄れる限界
                    float side = line != null ? 2.8f : 2.4f; // 峠は少し広めに空けて横を通る（2026-12-08）
                    float right = op.lateral + side, left = op.lateral - side;
                    bool rightOk = right <= limit, leftOk = left >= -limit;
                    float lane = rightOk && leftOk ? (Mathf.Abs(right - self.lateral) < Mathf.Abs(left - self.lateral) ? right : left)
                               : rightOk ? right : left;
                    wantedLane = Mathf.Clamp(lane, -limit, limit);
                    laneFromParked = true;
                    target = Mathf.Min(target, 30f / 3.6f);
                    if (latSep > 2.4f) { blockedTotal = 0f; continue; } // もう横にずれていれば当たらない（車幅1.7m＋ゆとり）
                    // 2m 以上ずれていれば、横をゆっくり通れる（2.4m に届くまで止まっていたので、あと少しの所で動けなくなった。2026-12-10）
                    if (latSep > 2.0f) { blockedTotal = 0f; if (8f / 3.6f < target) { target = 8f / 3.6f; Following = true; } continue; }
                    // まだ横にずれきっていない: すき間が2.5mあるうちは這うように進み（進まないと横へ動けない）、
                    // それより近ければ止まる。近すぎて動けないまま4秒たったら、プレイヤーの R と同じく先へ置き直す
                    // バックしたあと空いている側へ抜けるときは、1m 空いていれば進む（2.5m では、向きを変えても少し進んでは止まり、抜けられなかった）
                    float creep = gap > (escapeLeft > 0f ? 1.0f : 2.5f) ? 10f / 3.6f : 0f;
                    if (creep < target) { target = creep; Following = true; }
                    blockedTotal = creep <= 0f && v < 0.5f ? blockedTotal + dt : 0f;
                    if (blockedTotal > 4f)
                    {
                        // どうしても抜けられない: コースに置き直す（止まっている車の先の、ほかの車がいない所）
                        float at = FreeDistance(op.distance + length + 12f);
                        TrackFrame f = path.Evaluate(at);
                        Car.Teleport(f.position + f.up * 0.3f, f.Rotation);
                        ResetProgress(at);
                        Recoveries++;
                        return new DriverCommand();
                    }
                    continue;
                }

                // 横に並んでいる車: そちらへ寄らず、離れる側へ
                if (Mathf.Abs(centerDelta) < length + 1.5f && latSep < 2.6f && !laneFromParked)
                {
                    float away = self.lateral >= op.lateral ? 1f : -1f;
                    wantedLane = Mathf.Clamp(op.lateral + away * 2.9f, -laneLimit, laneLimit);
                    laneFromSide = true;
                }
                if (centerDelta < 0f) continue;          // 横か後ろにいる（前ではない）

                // 遅い車に追いついた: 空いている側（次のコーナーの内側を優先）へ出て、並びかける
                // （2台が横に並べる広い道だけ。峠のような狭い道では抜きにいかず、後ろに付いていく）
                // 峠（走行ラインを走る）では、前の車がはっきり遅いとき（出したい速さの passWhenSlowerThan より遅い）に抜きにいく
                // （ユーザー: 「こちらがミスをして、スピンをして、少しの間、かなり減速していても追い抜いてこない」。
                //   同じくらいの速さの車を峠で抜こうとすると、横からぶつかった。2026-12-08）
                bool worthPassing = line == null ? planned > otherSpeed + 1f : otherSpeed < planned * skill.passWhenSlowerThan;
                // 峠では、横へ動き終わるまでの間（0.8 秒）がある所からだけ始める（近すぎる所から抜きにいき、横へ動ききれずにぶつかった）
                bool passRange = line == null ? gap < 30f : gap < Mathf.Max(30f, v * 2.5f) && gap > (v - otherSpeed) * 0.8f + 4f;
                if (passTarget == null && passCooldown <= 0f && passRange && latSep < 2.4f && worthPassing && laneLimit >= 3.5f)
                {
                    float inside = Mathf.Sign(path.Evaluate(self.distance + 80f).curvature);
                    float best = float.NaN;
                    foreach (float side in new[] { inside == 0f ? 1f : inside, inside == 0f ? -1f : -inside })
                    {
                        float lane = op.lateral + side * 3.0f;
                        if (Mathf.Abs(lane) > laneLimit || !LaneFree(lane, self.distance, other)) continue;
                        best = lane;
                        break;
                    }
                    if (!float.IsNaN(best))
                    {
                        PassAttempts++;
                        passTarget = other;
                        passLane = best;
                        passTime = 0f;
                    }
                }

                // 横にずれていれば当たらない。ただし峠（走行ラインを走る）では、相手の所まで行ったときの自分の横の位置
                // （ラインの位置か、抜く・よけるときの横の位置）でも確かめる。いまだけずれていても、ラインが相手の所へ寄っていくと、
                // 相手が急に遅くなっても気づかず、全開のまま追突した（2026-12-08）
                float latLater = line != null ? Mathf.Abs((laneSpecial ? laneOffset : LineLateral(op.distance)) - op.lateral) : latSep;
                if (latSep > 2.4f && latLater > 2.4f && gap > 0f) continue;
                // 相手がいまのブレーキで止まるまでに進む距離＋すき間のうちに、こちらも止まれる速さを保つ
                // （相手がブレーキをかけていなければ、相手の速さまで落とせればよい。急ブレーキならそのぶん早めに落とす）。
                // 実際のブレーキはもっと強くかけられるので、余裕がある。
                // 相手が止まりそうなときは 8m 手前で止まる（近すぎると、よけるためにハンドルを切っても横へ動けない）
                float minGap = Mathf.Lerp(8f, 3f, Mathf.InverseLerp(3f, 10f, otherSpeed));
                float room = Mathf.Max(0f, gap - minGap - v * 0.15f);
                float otherStop = otherSpeed * otherSpeed / (2f * Mathf.Max(decel, braking * 1.2f));
                float safe = Mathf.Sqrt(2f * decel * (room + otherStop));
                if (safe < target)
                {
                    target = safe;
                    Following = true;
                }
            }

            // 追い抜きの途中: 抜き終わる（相手の5m先へ出る）か、あきらめる（10秒たつ・離される）まで、横のレーンを走る
            if (passTarget != null)
            {
                passTime += dt;
                TrackProjection tp = path.Project(passTarget.Body.position, self.distance, 80f);
                float d = path.DeltaDistance(self.distance, tp.distance);
                bool done = d < -length - 5f;
                bool giveUp = passTime > 10f || d > 50f || !passTarget.isActiveAndEnabled;
                if (done || giveUp)
                {
                    passTarget = null;
                    if (giveUp) passCooldown = 4f; // あきらめたら、しばらくは抜きにいかない（レーンを行ったり来たりしない）
                }
                else if (!laneFromParked && !laneFromSide && line == null) wantedLane = passLane; // サーキットは前のとおり
                else if (!laneFromParked && !laneFromSide)
                {
                    // 抜く相手も走行ラインに沿って横へ動くので、相手のいまの横の位置から、決めた側へ 3m の所を走る
                    // （決めた位置のままだと、相手がこちらへ寄ってきて横からぶつかった。2026-12-08）
                    float side = Mathf.Sign(passLane - tp.lateral);
                    if (side == 0f) side = 1f;
                    wantedLane = Mathf.Clamp(tp.lateral + side * 3.0f, -laneLimit, laneLimit);
                }
            }
            passCooldown = Mathf.Max(0f, passCooldown - dt);

            // 横へ動くのは、動く先が空いているときだけ（横に並んでいる車がその側にいれば、いまの位置で待つ）
            if (!laneFromSide && Mathf.Abs(wantedLane - self.lateral) > 0.3f)
            {
                float dir = Mathf.Sign(wantedLane - self.lateral);
                float reach = Mathf.Abs(wantedLane - self.lateral) + 2.0f; // 動く幅＋車の幅ぶん
                bool blocked = false;
                foreach (var n in nearby)
                {
                    if (Mathf.Abs(n.delta) > length + 2f) continue;           // 前後に十分離れている
                    float toward = (n.lateral - self.lateral) * dir;           // 動く側に、どれだけ離れているか
                    if (toward > 0.3f && toward < reach) { blocked = true; break; }
                }
                // 後ろから速い車が来ている側へは、大きく寄らない（真後ろの車は除く。横へ1m以上動くときだけ）
                if (Mathf.Abs(wantedLane - self.lateral) > 1f)
                    foreach (float lateral in mirrors)
                    {
                        float toward = (lateral - self.lateral) * dir;
                        if (toward > 0.8f && toward < reach) { blocked = true; break; }
                    }
                if (blocked) wantedLane = laneOffset; // いまのレーンのまま待つ
            }
            // ふさがれてバックしたあとは、空いている側へ出て抜けていく
            if (escapeLeft > 0f)
            {
                if (reverseLeft <= 0f) escapeLeft -= dt; // バックが終わってから数える
                if (!laneFromSide) wantedLane = escapeLane;
                laneFromParked = true; // ライン以外を走る（横へ動く速さも、よけるときと同じ）
            }
            // 近くに車がいるかは、少し長く覚えておく（離れた瞬間にラインへ戻ろうとして、横へ大きく動かないように）
            trafficHold = nearTraffic ? 2f : Mathf.Max(0f, trafficHold - dt);
            traffic = trafficHold > 0f;
            bool special = laneFromParked || laneFromSide || passTarget != null || traffic;
            // 横へ動く速さ: ラインに沿うときは 6m/s（ラインの動きに付いていける速さ）。それ以外（サーキットも）は前のとおり 1.5m/s
            // 峠で抜くときは 3m/s（1.5m/s では、大きく遅れた車の横へ出るのが間に合わなかった）
            float laneRate = line == null ? 1.5f : passTarget != null ? 3f : special ? 1.5f : 6f;
            // 走行ラインに乗って走っているときは、ねらう横の位置をラインにぴったり合わせる。
            // 6m/s で追いかけると、ラインが左右に速く動く所（峠の 2.6km 付近の S 字）で遅れて「ラインから外れた」扱いになり、
            // 遅れた位置をねらって外の壁へ寄り、次のヘアピンで回った（2026-12-10）
            if (line != null && !special && !laneSpecial) laneOffset = wantedLane;
            else laneOffset = Mathf.MoveTowards(laneOffset, wantedLane, laneRate * dt);
            // ライン以外を走るとき（抜く・よける・並ぶ）か。ラインから 0.8m 以上離れている間も、ラインに戻るまでは同じ扱い
            // 比べる相手は「ラインに乗っていればねらう位置」（少し先のライン）。いまの位置のラインと比べると、ラインが左右に速く動く所では
            // ラインに乗っていても 0.8m 以上ずれて「外れた」扱いになり、コーナーの途中で急ブレーキを踏んで外へはらんだ（2026-12-10）
            laneSpecial = special || Mathf.Abs(laneOffset - LineLateral(self.distance + v * 0.2f)) > 0.8f;
            // ゴールしたあと: 0.35G くらいでゆっくり速さを落とす（急に止まると、すぐ後ろの車が追突するため）
            if (coolDown)
            {
                coolTarget = Mathf.Max(0f, Mathf.Min(coolTarget, v) - 0.35f * 9.81f * dt);
                target = Mathf.Min(target, coolTarget);
            }
            else coolTarget = 999f;
            TargetSpeedKmh = target * 3.6f;

            // 止まっている車をよけるとき（低速）: 抜けたい横位置へ向けて大きく切る（ふつうの追従では横へ動くのが遅すぎるため）
            if (Mathf.Abs(wantedLane) > 0.01f && v < 15f / 3.6f && Mathf.Abs(wantedLane - self.lateral) > 0.3f)
            {
                float relHeading = Vector3.SignedAngle(Flat(path.Evaluate(self.distance).forward), Flat(Car.transform.forward), Vector3.up);
                float desiredHeading = Mathf.Clamp((wantedLane - self.lateral) * 20f, -40f, 40f);
                steerDeg = (desiredHeading - relHeading) * 1.5f;
            }
            var cmd = new DriverCommand { steer = Mathf.Clamp(steerDeg / Car.spec.steering.maxAngleDeg, -1f, 1f) };
            if (v < target) cmd.throttle = line != null && skill.fullThrottle && target - v > 0.5f ? 1f : Mathf.Clamp01((target - v) * 0.35f + 0.15f);
            else cmd.brake = Mathf.Clamp01((v - target) * 0.25f);
            // 腕前によって TCS を使うか。ただし 30km/h より遅いときは使う（切ったまま全開にすると、滑って遅くなったあと、
            // その場で回り続けた。2026-12-10）
            Car.aids.tcs = skill.tcs || v < 30f / 3.6f;
            // 大きく切っているときは、ブレーキを弱める（タイヤは、強く止まるのと強く曲がるのを同時にはできない）
            // ただし、前の車に追いついて速さを合わせているときは、ぶつからないことが先なので弱めない（弱めたら追突した）
            if (v > 8f && !Following && line != null) cmd.brake *= Mathf.Clamp01(1.3f - Mathf.Abs(cmd.steer) * 1.2f);
            // ほぼ止まったら、ブレーキではなくサイドブレーキで止めておく（ブレーキを踏み続けるとATがバックに入るため）
            if (target < 0.5f && Mathf.Abs(Car.ForwardSpeed) < 1.5f) cmd = DriverCommand.Stop(Car.ForwardSpeed);

            // ---- ヘアピンのドリフト（走り屋）: 入り口でサイドブレーキを一瞬引いて向きを変え、角度を保って回る ----
            sinceFlick += dt;
            bool goodGrip = DriveAssist.RearGripRatio(Car, true) > 0.85f; // 雨・すり減ったタイヤ・熱ダレでは使わない
            // （同じヘアピンで2回引かないよう、前に引いてから6秒は間をあける）
            if (skill.driftHairpins && goodGrip && !Following && flickLeft <= 0f && sinceFlick > 6f && v > 40f / 3.6f && v < 75f / 3.6f)
            {
                float here = Mathf.Abs(path.Evaluate(p.distance).curvature);
                float soon = MaxCurvature(path, p.distance + v * 0.5f);
                if (soon > HairpinCurvature && here < soon * 0.7f && Mathf.Abs(Car.BodySlipAngleDeg) < 5f) // ヘアピンだけ
                {
                    flickLeft = 0.3f;
                    sinceFlick = 0f;
                    flickDir = Mathf.Sign(path.Evaluate(p.distance + v * 0.5f).curvature);
                    Flicks++;
                    FlickPlaces.Add(p.distance);
                }
            }
            bool drifting = sinceFlick < driftHoldSeconds && goodGrip;
            // ドリフトの角度（曲がる向きへ回っている角度。右カーブで右へ回っていれば+）
            float driftAngle = -Car.BodySlipAngleDeg * flickDir;
            if (flickLeft > 0f)
            {
                flickLeft -= dt;
                cmd.handbrake = 1f;
                cmd.brake = 0f;
                cmd.throttle = 0.3f; // 引いている間はアクセルを控えめに（離した瞬間に後輪が空転しすぎないよう）
            }
            else if (drifting)
            {
                // 前輪を進む向きにそろえ（カウンター）、角度が足りなければ切り込み、多すぎればカウンターを足す。
                // アクセルで後輪を空転させ続ける。道の真ん中からずれすぎたら、少しだけ戻す
                float err = driftTargetAngle - driftAngle;
                float steer = Car.FrontAxleSlipAngleDeg + flickDir * Mathf.Clamp(err * 0.6f, -15f, 15f)
                              + Mathf.Clamp(-2f * (self.lateral - laneOffset), -10f, 10f);
                cmd.steer = Mathf.Clamp(steer / Car.spec.steering.maxAngleDeg, -1f, 1f);
                cmd.brake = 0f;
                cmd.throttle = Mathf.Clamp(0.55f + 0.02f * err, 0.2f, 1f);
                if (driftAngle > 50f) cmd.throttle = 0f; // 回りすぎ: アクセルを戻して立て直す
            }

            // お尻が流れ始めたら、アクセルを戻して立て直す（人がやるのと同じ）。ヘアピンでドリフトしている間は除く
            float slide = Mathf.Abs(Car.BodySlipAngleDeg);
            if (!drifting && v > 2f && slide > 5f) // 遅いときも（5m/s 未満を除いていたので、滑って遅くなったあと全開のまま回った）
            {
                cmd.throttle *= Mathf.Clamp01(1f - (slide - 5f) / 12f);
                // ただし、アクセルを全部離すと後ろが軽くなって、かえって回る（後輪駆動の車。2026-12-08、御堂の車が中速のコーナーで回った）。
                // 滑っている間は少しだけ踏んでおく（人も、カウンターを当てながら軽く踏んで車を落ち着かせる）
                if (line != null && slide < 40f && v > 8f && cmd.brake < 0.05f) cmd.throttle = Mathf.Max(cmd.throttle, 0.25f); // ブレーキ中は踏まない
            }
            // 曲がりながらのブレーキでお尻が出始めたら、ブレーキをゆるめる（踏んだままだと回ってしまう）
            // （ヘアピンのドリフトから立ち直る間は、ブレーキで速さを落とす必要があるので除く）
            // 雨やすり減ったタイヤのときも除く（グリップが低いと、ブレーキで速さを落とさないとはみ出すため）
            // ドリフトで回るヘアピンの手前も除く（しっかり速さを落としてから、サイドブレーキで向きを変えるため）
            bool recovering = sinceFlick < driftHoldSeconds + 1.2f;
            bool hairpinAhead = skill.driftHairpins && MaxCurvature(path, p.distance + v * 1.5f) > HairpinCurvature;
            if (!recovering && !hairpinAhead && goodGrip && v > 5f && slide > 4f) cmd.brake *= Mathf.Clamp01(1f - (slide - 4f) / 6f);

            // ---- すぐ前の車にふさがれて動けない: バックして、空いている側から抜ける ----
            blockedClose = closeBlocker && v < 1f && !coolDown && !hold && reverseLeft <= 0f ? blockedClose + dt : 0f;
            if (blockedClose > 1.5f)
            {
                blockedClose = 0f;
                reverseLeft = 3f; // バックに入るまでに約 1 秒かかるので、長めに（5m 下がったら、そこで終える）
                reverseFrom = self.distance;
                escapeLeft = 6f; // バックが終わってから数える（下）
                float laneLimitHere = def.HalfWidth - 1.2f;
                float away = Mathf.Sign(self.lateral - blockerLateral);
                if (away == 0f) away = -Mathf.Sign(blockerLateral);
                if (away == 0f) away = 1f;
                // 横を向いた車は、車の長さぶん道をふさぐので、3.6m 離れた所を通る
                float lane = blockerLateral + away * 3.6f;
                if (Mathf.Abs(lane) > laneLimitHere) lane = blockerLateral - away * 3.6f; // そちらは道の外: 反対側から
                escapeLane = Mathf.Clamp(lane, -laneLimitHere, laneLimitHere);
                Reversals++;
            }
            if (reverseLeft > 0f)
            {
                // AT は、止まってブレーキを踏み続けるとバックに入り、バック中はブレーキがアクセルになる（人と同じ操作）。
                // 前を空いている側へ向けたいので、バック中はハンドルを逆へ切る（バックすると、切った向きと逆へ前が向く）
                reverseLeft -= dt;
                stuckTimer = 0f;
                // 5m 下がったら終える（下がりすぎると、道の端まで行って、また真ん中へ戻ってきた）
                if (path.DeltaDistance(self.distance, reverseFrom) > 5f) reverseLeft = 0f;
                float toward = Mathf.Sign(escapeLane - self.lateral);
                // バックの速さは 9km/h くらいまで（それより速ければ、アクセル役のブレーキを離す）
                float gas = Car.ForwardSpeed < -2.5f ? 0f : 0.8f;
                return new DriverCommand { brake = gas, steer = -toward };
            }

            // ---- 止まってしまったら、自分でコースに戻る ----
            Vector3 local = Car.transform.InverseTransformDirection(velocity);
            bool backwards = Mathf.Abs(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg) > 100f && v > 2f;
            // ゴール後にわざと止まっているときは「止まってしまった」に数えない
            stuckTimer = !coolDown && ((v < 1f && !Following) || backwards) ? stuckTimer + dt : 0f;
            if (stuckTimer > recoverAfter)
            {
                Car.ResetInPlace();
                stuckTimer = 0f;
                Recoveries++;
            }
            return cmd;
        }

        /// <summary>
        /// 出してよい速さ [m/s]。先のカーブ（180m先まで）それぞれについて、
        /// 「そのカーブを曲がれる速さ」と「そこまでのブレーキで落とせる速さ」の小さいほうを取る。
        /// </summary>
        /// <param name="lane">いまの横の位置 [m]（ライン以外を走るときは、走りたい横の位置）</param>
        /// <param name="offLine">抜く・よける・並ぶために、走行ライン以外を走っているか</param>
        float PlanSpeed(float distance, float v, float grip, float lane, bool offLine)
        {
            float target = 70f;
            float horizon = Mathf.Max(180f, v * v / (2f * BrakeG * 9.81f) + 40f); // 速いほど先まで見る
            int samples = 0;
            for (float s = 0f; s <= horizon && samples < planCurvature.Length; s += 3f)
            {
                // 道の真ん中からずれて走るとき、カーブの内側なら半径が小さくなる（真ん中の線の曲がり具合を、横のずれで直したもの）
                float k = MaxCurvature(path, distance + s);
                if (Mathf.Abs(lane) > 0.1f && (line != null || s < 80f)) // サーキット（ラインなし）は前のとおり 80m 先まで
                {
                    float c = path.Evaluate(distance + s).curvature;
                    k /= Mathf.Max(0.3f, 1f - c * lane);
                }
                if (offLine)
                {
                    // ライン以外を走っている: 80m 先まではいまの横の位置で、その先はラインに戻る見込みで
                    if (s >= 80f) k = LineCurvature(distance + s);
                }
                else
                {
                    // 走行ラインを走っている: 近くは「いまの車の位置」、40m 先にかけてラインの曲がり具合へなめらかに移す。
                    // ラインから少し外れただけで、急に真ん中の線の計算へ切り替えると、目標の速さがコーナーの直前で急に下がり、
                    // 止まりきれずに回った（2026-12-08）
                    // ただし、ラインに乗っている（0.5m 以内）ときはラインの曲がり具合だけで見る（いまの位置で計算すると、ゆるい S 字の
                    // たびに目標の速さが下がり、ブレーキを小刻みに踏んで遅かった。ユーザー: S 字を直線的に抜ける人に追いつかれる。2026-12-09）
                    float off = Mathf.Clamp01((Mathf.Abs(lane - LineLateral(distance)) - 0.5f) / 2f);
                    // 雨（グリップが 15% 以上落ちている）では、いつも用心する（ラインから外れて、大雨で壁に当たった）
                    if (grip < skill.grip * TireMu * 0.85f) off = 1f;
                    k = Mathf.Lerp(LineCurvature(distance + s), k, off * (1f - Mathf.Clamp01(s / 40f)));
                }
                float corner = Mathf.Sqrt(grip * 9.81f / Mathf.Max(k, 1e-4f));
                if (line != null) { planCurvature[samples++] = k; continue; } // 峠は下でまとめて計算する
                // サーキット（ラインなし）は前のとおり: まっすぐ止まるつもりで、先のコーナーから逆算する
                float allowed = Mathf.Sqrt(corner * corner + 2f * BrakeG * 9.81f * Mathf.Max(0f, s - v * 0.3f));
                target = Mathf.Min(target, allowed);
            }
            if (line == null) return target;

            // ---- 峠: 曲がりながらのブレーキを考えて、先から手前へ速さを逆算する ----
            // タイヤが出せる力には限りがあり（摩擦円）、曲がるのに使っている分だけ、ブレーキに使える力が減る。
            // 前は「まっすぐ止まるつもり」で見込んだので、ラインが左右に大きく振れる所（峠の 2.6km 付近）で、
            // 曲がりながら強くブレーキを踏んでお尻が出て、外の壁へはらんだ（2026-12-10）
            // ブレーキは、思いきり踏める強さの brakePlan 割で見込む（100% だとコーナーの手前で止まりきれなかった。2026-12-08）
            float brakeDecel = BrakeG * skill.brakePlan * 9.81f;
            float reaction = v * 0.3f;  // 踏みかえるまでに進む距離
            float vAhead = 70f;
            for (int i = samples - 1; i >= 0; i--)
            {
                float k = planCurvature[i];
                if (i < samples - 1)
                {
                    // この区間で、曲がるのに使う力の割合（0〜1）。残りがブレーキに使える（少なくとも 3 割は使える見込み）
                    float lateralShare = Mathf.Clamp01(vAhead * vAhead * k / (grip * 9.81f));
                    float brakeShare = Mathf.Sqrt(Mathf.Max(0.09f, 1f - lateralShare * lateralShare));
                    vAhead = Mathf.Sqrt(vAhead * vAhead + 2f * brakeDecel * brakeShare * 3f);
                }
                vAhead = Mathf.Min(vAhead, Mathf.Sqrt(grip * 9.81f / Mathf.Max(k, 1e-4f)));
                // 踏みかえるまでの距離の中は、ブレーキが間に合わないので、そこのコーナーの速さそのもの
                if (i * 3f <= reaction) target = Mathf.Min(target, vAhead);
            }
            return target;
        }

        /// <summary>峠の速さの計算で使う、先の道の曲がり具合（毎回作らないように取っておく）。</summary>
        readonly float[] planCurvature = new float[256];

        /// <summary>
        /// コース上の位置 distance の近く（8m先〜40m手前）にほかの車がいれば、いなくなるまで10mずつ先へずらす。
        /// 手前を広く見るのは、置き直した直後（止まっている）に、後ろから来た車に追突されないため。
        /// </summary>
        float FreeDistance(float distance)
        {
            for (int tries = 0; tries < 12; tries++)
            {
                bool clear = true;
                foreach (VehicleController other in VehicleController.All)
                {
                    if (other == Car || other.Body == null) continue;
                    TrackProjection op = path.Project(other.Body.position, distance, 60f);
                    float d = path.DeltaDistance(distance, op.distance); // 相手が置き場所より何m先か
                    if (d > -40f && d < 8f) { clear = false; break; }
                }
                if (clear) break;
                distance += 10f;
            }
            return distance;
        }

        /// <summary>横の位置 lane に、まわり（前後12m）の車がいないか（抜こうとしている相手は除く）。</summary>
        bool LaneFree(float lane, float distance, VehicleController ignore)
        {
            foreach (VehicleController other in VehicleController.All)
            {
                if (other == Car || other == ignore || other.Body == null) continue;
                TrackProjection op = path.Project(other.Body.position, distance, 40f);
                if (Mathf.Abs(path.DeltaDistance(distance, op.distance)) < 12f && Mathf.Abs(op.lateral - lane) < 2.4f) return false;
            }
            return true;
        }

        /// <summary>
        /// ヘアピンとみなす曲がり具合（半径 30m 未満）。峠のヘアピンは半径 28m で作ってある。
        /// 2026-12-16 までは半径 22m 未満だった（前半のヘアピンを点で置いていたころは、つなぎ目が 22m 未満になっていた。
        /// なめらかな円弧で描き直したら見つからなくなった）。
        /// </summary>
        const float HairpinCurvature = 1f / 30f;

        static float MaxCurvature(TrackPath path, float at)
        {
            float k = 0f;
            for (float w = -4f; w <= 4f; w += 2f) k = Mathf.Max(k, Mathf.Abs(path.Evaluate(at + w).curvature));
            return k;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z).normalized;
    }
}
