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
        /// <summary>入ってよい速さを、何 m 先までのいちばん急な所で決めるか（短いと、奥で急になるコーナーに速すぎて入る）。</summary>
        public float entryLookMeters = 40f;
        /// <summary>直線で目標の速さを超えたとき、1 m/s ごとにどれだけブレーキを踏むか。</summary>
        public float brakeGain = 0.4f;
        /// <summary>コーナーの手前で、道の真ん中から外側へ何 m 寄るか。</summary>
        public float entryLateral = 3f;
        /// <summary>もうコーナーの中にいる（グリップのまま、ドリフトに入る速さまで落ちるのを待っている）ときは、外ではなく少し内を狙うか。
        /// 外を狙い続けると、入る前に外の縁まで流れていた。湾岸 1 周を 8 通りずつ 2 回走り比べて、点は同じくらい（中央 13,413・13,728 点、
        /// 切は 13,640・14,164 点）だが、1 周が約 12 秒速く、失敗・立て直しが 2 割減った（2026-12-17）。</summary>
        public bool gripCornerAware = true;
        /// <summary>ドリフトに入ってよいギアは、driftGear から何段上まで（0 = driftGear のときだけ）。</summary>
        public int entryGearsAbove = 1;
        /// <summary>直線で寄るとき、横に流れる勢いを何秒ぶん見込むか（外へ寄りすぎない。0 = 見込まない）。</summary>
        public float gripLateralDamp = 0f;
        /// <summary>コーナーの中で、曲がるキーをどれだけ押すか（1 = いっぱい）。</summary>
        public float holdSteer = 0.8f;
        /// <summary>内側へ 1m 寄りすぎるごとに、曲がるキーをどれだけゆるめるか。</summary>
        public float inwardGain = 0.2f;
        /// <summary>角度が 1 度足りないごとに、曲がるキーをどれだけ押し込むか。</summary>
        public float angleSteerGain = 0.02f;
        /// <summary>コーナーの手前で、このギアまで落とす。</summary>
        public int driftGear = 2;
        /// <summary>これより遅いときは、ドリフトに入らずグリップで回る [m/s]（ユーザーの記録のドリフトは 42km/h から。
        /// 立て直しのあとの 1 速・30km/h で入ると、すぐ反対側の外へ出ていた。2026-12-17）。</summary>
        public float minEntrySpeed = 40f / 3.6f;
        /// <summary>コーナーの終わりを、何秒先の道で見るか（早めに車をまっすぐへ戻し始める）。</summary>
        public float exitLookSeconds = 0.4f;
        /// <summary>内側へのずれを、何秒先まで見込むか。</summary>
        public float inwardPredictSeconds = 1.2f;
        /// <summary>ドリフト中に目指す横の位置（道の真ん中から内側へ何 m）。</summary>
        public float holdLateral = 2f;
        /// <summary>外へふくらんだとき、曲がるキーを押し足す量の上限（押し足しすぎて回らないように。大きい = 上限なし。
        /// 湾岸 1 周を 4 通りずつ走り比べて、上限なしは中央 913 点、0.4 は 8,303 点。0.25 は 0.4 より少し悪かった。2026-12-17）。
        /// 内側へ寄りすぎたときにゆるめる量には、上限を付けない（付けると、内へ切れ込んで道の外へ出た。2026-12-17）。</summary>
        public float outwardLimit = 0.4f;
        /// <summary>角度の勢い（増える速さ）を何秒ぶん見込むか（回りすぎる前に、曲がるキーをゆるめる。0 = 見込まない）。
        /// 湾岸 1 周を 8 通りずつ走り比べて、0 → 0.25 で中央 13,168 → 14,164 点・平均 12,071 → 14,733 点（2026-12-17）。</summary>
        public float anglePredictSeconds = 0.25f;
        /// <summary>ドリフト中、少し先の道で回れる速さの何倍を超えたら、アクセルを戻すか（大きい = 戻さない）。</summary>
        public float holdSpeedFactor = 99f;
        /// <summary>ドリフト中の速さを決める「少し先」を、何秒先まで見るか（その間のいちばん急な所で決める）。</summary>
        public float holdLookSeconds = 0.5f;
        /// <summary>立て直し中、滑りが小さいうちは道へ戻る向きにハンドルを切るか（切 = 前輪を進む向きにそろえるだけ。
        /// 切のときは、外へ流れながら芝まで出ていた。湾岸 1 周を 4 通りずつ走り比べて、切は中央 3,056 点、入は 8,303 点。2026-12-17）。</summary>
        public bool recoverTowardTrack = true;
        /// <summary>道がゆるくなるほど、曲がるキーをゆるめるか。</summary>
        public bool useTaper = true;

        /// <summary>出口で、横に流れて道の縁へ向かっていたら、曲がるキーで道の内へ戻すか（出口で角度が残ったまま、道の外へ流れていた）。</summary>
        public bool exitLateralGuard = true;
        /// <summary>出口の見張りが、何秒先の横の位置を見込むか。</summary>
        public float exitGuardLook = 0.8f;
        /// <summary>出口の見張りが効き始める所（道の縁から何 m 内側）。</summary>
        public float exitGuardMargin = 1.5f;
        /// <summary>出口の見張りの押す強さ（越えそうな 1m あたりのキーの量）。</summary>
        public float exitGuardGain = 0.3f;
        /// <summary>出口の見張りが効いているとき、アクセルも戻すか（押す強さに合わせて、アクセルを 0.1 まで戻す）。</summary>
        public bool exitGuardLift = false;
        /// <summary>コーナーの終わりのすぐ先（何秒ぶんの道のり）に反対向きのコーナーがあれば、出口の処理をせず、そのまま反対へつなぐ（振り返し）。0 = つながない。
        /// 出口の見張りと合わせて、湾岸 1 周を 8 通りずつ走り比べ、中央 12,246 → 15,445 点・平均 12,012 → 15,905 点（2026-12-17）。</summary>
        public float linkSeconds = 1.8f;
        /// <summary>シフトダウンが回りすぎで断られたとき、次に試すまでの秒数（ふつうは 0.4 秒ごと）。</summary>
        public float shiftRetrySeconds = 0.4f;

        /// <summary>操作の遅れ [秒]。ドリフト中（補助を通す間）のキーの直しを、決めてからこの秒数のあいだ変えずに押し続ける（人の反応の遅さの代わり。0 = 遅れなし）。</summary>
        public float reactionSeconds;

        /// <summary>腕前の段階（E〜SS。空ならいまの設定のまま）。</summary>
        public string Tier { get; private set; } = "";

        /// <summary>
        /// 腕前の段階（レースの AI の AISkill.Tiers と同じ E〜SS）に合わせて、走り方を決める（2026-12-17、Claude の案。ユーザーの確かめ待ち）。
        /// 低い段階ほど角度が浅い（採点は 35° までは深いほど点が高く、浅いとドリフトが途中で抜けやすい）。A は出口の見張りを、S と SS は
        /// 反対向きのコーナーへのつなぎ（振り返し）も覚えている。S と SS は同じ（いまの AI の上限。上の差は車で付ける）。
        /// 湾岸 1 周を 16 通りずつ走らせた中央（Yogiri 280R）: E 約 2,300・D 約 4,400・C 約 10,600・B 約 13,700・A 約 15,000・S/SS 約 14,800〜15,200 点。
        /// 試して外したもの: 操作の遅れ（reactionSeconds）は 0.05 秒で約 16,000 → 2,600 点に崩れた。入る速さを ×1.0 にすると、目標の速さを
        /// 上からなぞるので入る条件をほとんど満たさない。急なコーナーだけドリフトさせると、いちばん点の取れる 642m の左 R68 を外して点が崩れる。
        /// SS をさらに上げる案（入る速さ ×1.15・見込む横の力 0.9）は、どちらも悪くなった。
        /// </summary>
        public void ApplyTier(string tier)
        {
            Tier = tier;
            switch (tier)
            {
                case "E": Set(22f, 100f, false, 0f); break;
                case "D": Set(26f, 100f, false, 0f); break;
                case "C": Set(30f, 100f, false, 0f); break;
                case "B": Set(33f, 100f, false, 0f); break;
                case "A": Set(35f, 100f, true, 0f); break;
                case "S": Set(35f, 100f, true, 1.8f); break;
                default: Set(35f, 100f, true, 1.8f); Tier = "SS"; break;
            }

            void Set(float angle, float maxRadius, bool guard, float link)
            {
                targetAngle = angle;
                minDriftCurvature = 1f / maxRadius;
                exitLateralGuard = guard;
                linkSeconds = link;
            }
        }

        public enum Phase { Grip, Entry, Hold, Exit, Recover, Link }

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
        /// <summary>止まって動けず、バックした回数。</summary>
        public int Reversals { get; private set; }
        /// <summary>バックしても抜けられず、コースへ戻した回数（人の R と同じ）。</summary>
        public int Resets { get; private set; }
        /// <summary>いま目指している速さ [m/s]。</summary>
        public float TargetSpeed { get; private set; }
        /// <summary>直前に押したキー（テスト・調べ用）。</summary>
        public RawInput LastInput { get; private set; }
        /// <summary>シフトダウンを試した回数と、回りすぎるので断られた回数（調べ用）。</summary>
        public int ShiftDownTries { get; private set; }
        public int ShiftDownRefused { get; private set; }
        /// <summary>ドリフトに入ったときのギアごとの回数（調べ用。[2] = 2 速）。</summary>
        public readonly int[] EntriesByGear = new int[8];

        readonly VehicleController car;
        readonly TrackPath path;
        readonly float halfWidth;
        readonly TrackProgress progress;
        readonly DriveAssist assist = new DriveAssist();
        readonly ControlProfile profile;
        float phaseTime, lowAngleTime, latVel, lastLat, sinceShift = 9f;
        float angleRate, lastAngle, lastAngleSign;
        float stuckTime, reverseLeft;
        int stuckAttempts;
        RawInput heldRaw;          // 操作の遅れ: いま押し続けているキー
        Phase heldPhase;
        bool heldValid;
        float sinceDecision = 9f;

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
            float angleSign = State == Phase.Grip || State == Phase.Recover ? aheadSign : Direction;
            DriftAngle = -slip * angleSign;
            if (angleSign != lastAngleSign)
            {
                // 角度を測る向きが変わった: 勢いを 0 から測り直す（符号が変わったぶんを、勢いと見間違えない）
                lastAngleSign = angleSign;
                lastAngle = DriftAngle;
                angleRate = 0f;
            }
            // 角度の勢い [度/秒]（なめらかにする）
            float rawRate = dt > 0f ? (DriftAngle - lastAngle) / dt : 0f;
            angleRate = Mathf.Lerp(angleRate, Mathf.Clamp(rawRate, -400f, 400f), Mathf.Clamp01(dt * 15f));
            lastAngle = DriftAngle;
            TargetSpeed = PlanSpeed(d, v);

            // コースの外へ大きく出た・回った: 立て直す
            if (State != Phase.Recover && (Mathf.Abs(lat) > halfWidth + 1f || Mathf.Abs(slip) > 95f && car.SpeedKmh > 5f))
            {
                SetState(Phase.Recover);
                Recoveries++;
            }

            var raw = new RawInput();
            bool direct = false; // true = 補助を通さず、そのまま車へ渡す
            bool recoverSteer = false; // true = 立て直し中（滑りが小さいうちは、道へ戻る向きを優先する）
            switch (State)
            {
                case Phase.Grip:
                {
                    // コーナーが近いときは外側へ寄る（ドリフトで回る弧を大きく取る）
                    float soon = Curvature(d + Mathf.Max(20f, v * 2f));
                    float latTarget = Mathf.Abs(soon) > minDriftCurvature ? -Mathf.Sign(soon) * entryLateral : 0f;
                    float hereK = Curvature(d);
                    if (gripCornerAware && Mathf.Abs(hereK) > minDriftCurvature) latTarget = Mathf.Sign(hereK) * 1f; // もうコーナーの中: 少し内へ
                    // 横へ流れているぶんだけ、狙う所を反対へずらす（前のコーナーの勢いで、外へ行き過ぎない）
                    latTarget = Mathf.Clamp(latTarget - latVel * gripLateralDamp, -(halfWidth - 1.5f), halfWidth - 1.5f);
                    raw.steer = Pursuit(d, v, latTarget);
                    SpeedControl(ref raw, v, TargetSpeed);
                    direct = true; // 直線は、ハンドルを直接切る（補助を通すと、道に沿う細かいハンドルが効きにくい）
                    // コーナーの手前の減速中に、2 速まで 1 段ずつ落とす（人の Q と同じ。回りすぎるギアは車のほうが受け付けない）
                    // （ブレーキの量では決めない。目標の速さに遅れずに落とせているときは、踏む量が小さく、落とし忘れた。2026-12-17）
                    bool slowing = raw.brake > 0.02f || raw.throttle < 0.35f;
                    if (slowing && car.Powertrain.Gear > driftGear && sinceShift > 0.4f && Mathf.Abs(soon) > minDriftCurvature)
                    {
                        ShiftDownTries++;
                        sinceShift = 0f;
                        if (car.ShiftDown() == DownshiftResult.OverRev)
                        {
                            // まだ速すぎた: すぐに試し直す（0.4 秒待つと、その間に落ちきって、3 速のままドリフトに入っていた）
                            ShiftDownRefused++;
                            sinceShift = 0.4f - shiftRetrySeconds;
                        }
                    }
                    // ドリフトで回れる速さまで落ちてから入る（速すぎるとサイドブレーキで回ってしまう）
                    int gear = car.Powertrain.Gear;
                    bool gearOk = gear >= driftGear && gear <= driftGear + entryGearsAbove;
                    if (cornerAhead && v >= minEntrySpeed && gearOk && v < CornerSpeed(d, entryLookMeters) * entrySpeedFactor && Mathf.Abs(slip) < 8f)
                    {
                        Direction = aheadSign;
                        SetState(Phase.Entry);
                        Entries++;
                        EntriesByGear[Mathf.Clamp(gear, 0, 7)]++;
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
                        lastAngle = DriftAngle;
                        angleRate = 0f;
                    }
                    // コーナーが終わる: まっすぐに戻す
                    float exitCheck = Curvature(d + Mathf.Max(4f, v * exitLookSeconds));
                    if (Mathf.Abs(exitCheck) < minDriftCurvature * 0.5f || Mathf.Sign(exitCheck) != Direction && !cornerAhead)
                    {
                        if (linkSeconds > 0f && OppositeCornerWithin(d, Mathf.Max(10f, v * linkSeconds)))
                        {
                            SetState(Phase.Link);
                            goto case Phase.Link;
                        }
                        SetState(Phase.Exit);
                        goto case Phase.Exit;
                    }
                    // 内側へ寄りすぎていれば +（いまの横の動きから、少し先の位置を見込む）。目標は内側へ 2m
                    float inward = Direction * (lat + latVel * inwardPredictSeconds - Direction * holdLateral);
                    float taper = 1f;
                    if (useTaper)
                    {
                        // 少し先の道がゆるいほど、曲がるキーをゆるめる（ゆるいのに同じだけ回ると、内側へ入る）
                        float k = Mathf.Abs(Curvature(d + Mathf.Max(8f, v * 0.6f)));
                        taper = Mathf.Clamp01((k - 0.5f * minDriftCurvature) / (1.5f * minDriftCurvature));
                    }
                    // 角度は、勢いを見込んだ少し先の角度で見る（勢いよく増えているときは、深くなる前にゆるめる）
                    float angleSoon = DriftAngle + angleRate * anglePredictSeconds;
                    float lateralTerm = Mathf.Max(inwardGain * inward, -outwardLimit);
                    float key = holdSteer * taper - lateralTerm + angleSteerGain * (targetAngle - angleSoon);
                    if (angleSoon > targetAngle + 15f) key = Mathf.Min(key, 0f); // 回りすぎ: 押さずに、補助のカウンターに任せる
                    raw.steer = Direction * Mathf.Clamp(key, -0.5f, 1f);
                    raw.throttle = angleSoon > targetAngle + 15f ? 0.6f : 1f; // 深すぎたら少し戻す
                    // いまの道で回れる速さより速い（外へふくらむ）: アクセルを戻して速さを落とす
                    float holdK = 0f;
                    for (float x = 6f; x <= Mathf.Max(6f, v * holdLookSeconds); x += 4f) holdK = Mathf.Max(holdK, Mathf.Abs(Curvature(d + x)));
                    float holdSpeed = Mathf.Sqrt(driftMu * Gravity / Mathf.Max(holdK, 1e-4f));
                    if (v > holdSpeed * holdSpeedFactor) raw.throttle = Mathf.Min(raw.throttle, 0.5f);
                    // 角度が抜けてしまった（グリップが戻った）: まだコーナーの中なら、もう一度サイドブレーキで入る
                    lowAngleTime = Mathf.Abs(DriftAngle) < 6f && cornerAhead ? lowAngleTime + dt : 0f;
                    if (lowAngleTime > 0.5f && v >= minEntrySpeed)
                    {
                        SetState(Phase.Entry);
                        Entries++;
                    }
                    break;
                }
                case Phase.Link:
                {
                    // 反対向きのコーナーへつなぐ: 曲がるキーを離してアクセルは踏んだまま、補助のカウンターで車を振り戻す。
                    // 次のコーナーが近づいたら（上の Hold の「反対向きのコーナーが続く」）、曲がるキーを反対へ押して振り返す
                    raw.steer = ExitGuard(lat);
                    raw.throttle = GuardThrottle(1f, raw.steer);
                    if (cornerAhead && aheadSign != Direction)
                    {
                        Direction = aheadSign;
                        Transitions++;
                        SetState(Phase.Hold);
                    }
                    else if (Mathf.Abs(slip) < 6f || phaseTime > 2.5f) SetState(Phase.Grip); // 角度が抜けた・つなげなかった
                    break;
                }
                case Phase.Exit:
                {
                    // 曲がるキーを離し、アクセルを控えて、補助に車をまっすぐに戻してもらう
                    raw.steer = ExitGuard(lat);
                    raw.throttle = GuardThrottle(0.5f, raw.steer);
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
                    // 止まったまま動けない（壁やタイヤバリアに押し付けている）: バックして離れる。同じ所で 3 回バックしても抜けなければ、
                    // 人の R と同じく道の上へ戻す（車を戻し、補助を最初の状態にする。PlayerDriverInput の R と同じ）
                    if (car.SpeedKmh > 10f) stuckAttempts = 0;
                    stuckTime = car.SpeedKmh < 3f && reverseLeft <= 0f ? stuckTime + dt : 0f;
                    if (stuckTime > 1.5f)
                    {
                        stuckTime = 0f;
                        stuckAttempts++;
                        if (stuckAttempts >= 3)
                        {
                            car.ResetInPlace();
                            assist.Reset();
                            stuckAttempts = 0;
                            Resets++;
                        }
                        else
                        {
                            reverseLeft = 3f; // AT がバックに入るまでに約 1 秒かかるので、長めに
                            Reversals++;
                        }
                    }
                    if (reverseLeft > 0f)
                    {
                        // AT は、止まってブレーキを踏み続けるとバックに入り、バック中はブレーキがアクセルになる（人と同じ操作）。
                        // バックすると、切った向きと逆へ前が向くので、道の真ん中へ向けたい向きと逆へ切る
                        reverseLeft -= dt;
                        float toCenter = -Mathf.Sign(lat);
                        float facing = Mathf.Sign(Vector3.Dot(car.transform.forward, path.Evaluate(path.WrapDistance(d)).forward));
                        LastInput = raw;
                        return new DriverCommand { brake = car.ForwardSpeed < -2.5f ? 0f : 0.8f, steer = -toCenter * facing };
                    }
                    // 道へ戻る。道の外にいるときは、真ん中ではなく近い側の車線を、離れているほど遠くに狙う
                    // （真ん中の 8m 先を狙うと、道を真横に横切って、そのまま反対側の外へ出ていた。2026-12-17）
                    float back = Mathf.Abs(lat) > halfWidth - 2.5f ? Mathf.Sign(lat) * (halfWidth - 2.5f) : lat;
                    raw.steer = Pursuit(d, v, back, 1.5f * Mathf.Abs(lat - back));
                    if (v > 30f / 3.6f) raw.brake = 0.5f;
                    else raw.throttle = 0.5f;
                    direct = true;
                    recoverSteer = true;
                    // 終えるのは、道の上で、車が道に沿って向き、横へ流れていないとき
                    float heading = Vector3.SignedAngle(path.Evaluate(path.WrapDistance(d)).forward, Vector3.ProjectOnPlane(car.transform.forward, Vector3.up), Vector3.up);
                    if (Mathf.Abs(lat) < halfWidth - 1f && Mathf.Abs(slip) < 10f && phaseTime > 0.5f && Mathf.Abs(heading) < 20f && Mathf.Abs(latVel) < 3f)
                    {
                        stuckAttempts = 0;
                        SetState(Phase.Grip);
                    }
                    break;
                }
            }
            // 操作の遅れ: 同じ走り方のあいだは、決めてから reactionSeconds が経つまで、前に決めたキーを押し続ける
            // （走り方が変わったとき（サイドブレーキで入る・出口など）は、すぐに新しいキーにする）
            if (!direct && reactionSeconds > 0f)
            {
                sinceDecision += dt;
                if (heldValid && heldPhase == State && sinceDecision < reactionSeconds) raw = heldRaw;
                else
                {
                    heldRaw = raw;
                    heldPhase = State;
                    heldValid = true;
                    sinceDecision = 0f;
                }
            }
            else heldValid = false;
            LastInput = raw;
            if (direct)
            {
                // 直線・立て直し: ハンドルの割合・ペダルをそのまま渡す（お尻が流れたら、前輪を進む向きにそろえる）
                var cmd = new DriverCommand { steer = raw.steer, throttle = raw.throttle, brake = raw.brake, handbrake = raw.handbrake };
                if (Mathf.Abs(slip) > 6f)
                {
                    // 前輪を進む向きにそろえる（カウンター）。立て直し中で滑りが小さいうちは、道へ戻る向きも混ぜる
                    float align = Mathf.Clamp(car.FrontAxleSlipAngleDeg / MaxSteer, -1f, 1f);
                    float mix = recoverSteer && recoverTowardTrack ? Mathf.Clamp01((25f - Mathf.Abs(slip)) / 15f) * 0.6f : 0f;
                    cmd.steer = Mathf.Clamp(Mathf.Lerp(align, raw.steer, mix), -1f, 1f);
                    cmd.throttle = Mathf.Min(cmd.throttle, 0.3f);
                }
                return cmd;
            }
            return assist.Process(profile, raw, car, dt);
        }

        /// <summary>
        /// 出口・つなぎの間の曲がるキー。ふつうは離す（0）。exitLateralGuard が入なら、少し先（0.8 秒）に道の縁（端から 1.5m）を
        /// 越えそうなとき、道の内へ向けて押す（越えそうな量に合わせて強く）。
        /// </summary>
        float ExitGuard(float lat)
        {
            if (!exitLateralGuard) return 0f;
            float predicted = lat + latVel * exitGuardLook;
            float over = Mathf.Abs(predicted) - (halfWidth - exitGuardMargin);
            if (over <= 0f) return 0f;
            return -Mathf.Sign(predicted) * Mathf.Clamp01(over * exitGuardGain);
        }

        /// <summary>出口の見張りが効いているときのアクセル（exitGuardLift が入なら、押す強さに合わせて 0.1 まで戻す）。</summary>
        float GuardThrottle(float baseThrottle, float guardSteer)
        {
            if (!exitGuardLift) return baseThrottle;
            return Mathf.Lerp(baseThrottle, 0.1f, Mathf.Abs(guardSteer));
        }

        /// <summary>いまのドリフトと反対向きのコーナー（minDriftCurvature より急）が、meters m 先までにあるか。</summary>
        bool OppositeCornerWithin(float d, float meters)
        {
            for (float x = 4f; x <= meters; x += 4f)
            {
                float k = Curvature(d + x);
                if (Mathf.Abs(k) > minDriftCurvature && Mathf.Sign(k) != Direction) return true;
            }
            return false;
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

        /// <summary>すぐ先（meters m まで）のいちばん急な所を、ドリフトで回れる速さ [m/s]。</summary>
        float CornerSpeed(float d, float meters)
        {
            float k = 0f;
            for (float x = 0f; x <= meters; x += 4f) k = Mathf.Max(k, Mathf.Abs(Curvature(d + x)));
            return Mathf.Sqrt(driftMu * Gravity / Mathf.Max(k, 1e-4f));
        }

        void SpeedControl(ref RawInput raw, float v, float target)
        {
            if (v > target)
            {
                raw.brake = Mathf.Clamp((v - target) * brakeGain, 0f, 1f);
                raw.throttle = 0f;
            }
            else raw.throttle = Mathf.Clamp((target - v) * 0.3f + 0.3f, 0f, 1f);
        }

        /// <summary>先の点（横に latTarget ずらした所）へ向かう、曲がるキーの押し方（-1〜1。追いかけ方式）。extraLook だけ遠くを見る。</summary>
        float Pursuit(float d, float v, float latTarget, float extraLook = 0f)
        {
            float look = Mathf.Max(8f, v * 0.9f) + extraLook;
            TrackFrame f = path.Evaluate(path.WrapDistance(d + look));
            Vector3 local = car.transform.InverseTransformPoint(f.position + f.right * latTarget);
            float alpha = Mathf.Atan2(local.x, Mathf.Max(local.z, 0.1f));
            float wheelbase = car.spec.body.wheelbase;
            float deg = Mathf.Atan2(2f * wheelbase * Mathf.Sin(alpha), look) * Mathf.Rad2Deg;
            return Mathf.Clamp(deg / MaxSteer, -1f, 1f);
        }
    }
}
