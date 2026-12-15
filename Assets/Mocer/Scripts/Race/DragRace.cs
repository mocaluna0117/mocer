using System.Collections.Generic;
using Mocer.AI;
using Mocer.Controls;
using Mocer.Hud;
using Mocer.Save;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mocer.Race
{
    /// <summary>
    /// ドラッグレース（ゼロヨン）を進める。決まりは DragRules、合図の進み方は DragStartSignal を参照。
    ///
    /// 1 本の流れ:
    ///  1. 並ぶ（Staging）: 左右の車線のスタートラインに並べて、少しのあいだ止めておく（車が落ち着くまで）
    ///  2. 合図（Signal）: 合図の手順が進む。プレイヤーは自由に操作できる（サイドブレーキ＋アクセルで回転を上げて待つ）。
    ///     この間に 0.3m 動いたらフライングで、その場で負け
    ///  3. 走る（Running）: 合図のあと。0.3m 動いた時刻が反応時間。400m 進んだらゴール。
    ///     タイヤの接地点がセンターラインを越えたら、その場で負け
    ///  4. 結果（HeatResult）: 勝ち負けを見せて、2 台をゆっくり止める。3 本勝負で決まっていなければ、車線を入れ替えて次の本へ
    ///  5. 終わり（Finished）: 賞金と記録をセーブする
    ///
    /// 時間はすべて「合図の瞬間 = 0」で数える。100 分の 1 秒ごとの計算の間に線を越えた瞬間は、前後の位置から割り出す。
    /// Enter でやり直し、Tab で相手の強さを変える（勝負の最初から）、G でガレージへ。
    ///
    /// 変速: プレイヤーの車は、ゼロヨンでは MT（E で自分でシフトアップ）で始める（ユーザーの希望、2026-12-03）。
    /// M で AT に切り替えたら、次のゼロヨンからも AT で始まるようにセーブに覚える（PlayerProfile.dragShift）。
    /// ほかのコースはシーンが始まるといつも AT なので、ここでの設定は残らない。
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class DragRace : MonoBehaviour
    {
        public enum Phase { Staging, Signal, Running, HeatResult, Finished }

        public TrackRuntime track;
        public VehicleController player;
        public VehicleController opponent;

        [Tooltip("並んでから合図の手順が始まるまで [秒]（車が落ち着くのを待つ）")]
        public float stagingSeconds = 1.0f;

        [Tooltip("1 本の結果を見せてから、次の本を始めるまで [秒]")]
        public float heatPause = 4f;

        [Tooltip("先にゴールした車から、この秒数たってもゴールしなければ、ゴールできなかったことにする")]
        public float runoutSeconds = 8f;

        [Tooltip("どちらもゴールしないまま、合図からこの秒数たったら、その本を終える")]
        public float maxRunSeconds = 40f;

        [Tooltip("true にすると FixedUpdate で自動計算しない（テストから手動で Tick を呼ぶ用）")]
        public bool externalStepping;

        /// <summary>乱数の種（テストで同じ結果にするため。null なら毎回ちがう）。Initialize の前に決める。</summary>
        public int? seed;

        // ---- ストーリーのゼロヨン（2 章の埠頭。StoryDrag が、シーンを読み込んだすぐあと＝Start より前に入れる） ----
        /// <summary>ストーリーの勝負か。相手の強さを Tab で変えられず、記録（勝った回数・車ごとのいちばん速いタイム）を付けない。
        /// 勝負の形は 1 本勝負、合図は人の振り下ろしに決まる。</summary>
        [System.NonSerialized] public bool storyMode;
        /// <summary>ストーリーの相手の腕（null なら中級）。</summary>
        [System.NonSerialized] public DragSkill storySkill;
        /// <summary>ストーリーの勝負で、勝ったときにもらうお金（賭け金。負けたときに払うのは StoryDrag）。</summary>
        [System.NonSerialized] public long storyStake;
        /// <summary>ストーリーで合図を出す人（DragStartProps の候補の番号。-1 ならいつものようにランダム）。2 章では七瀬 灯の代わりの人。</summary>
        [System.NonSerialized] public int storyStarter = -1;
        /// <summary>勝負を最初から始めたとき（やり直しも）に呼ぶ。</summary>
        public event System.Action Began;

        public Phase State { get; private set; } = Phase.Staging;
        public DragFormat Format { get; private set; }
        public DragSignalKind SignalKind { get; private set; }
        public int Level { get; private set; }
        public DragSkill Skill { get; private set; }
        public DragStartSignal Signal { get; private set; }

        /// <summary>何本目か（0 = 1 本目）。</summary>
        public int Heat { get; private set; }

        /// <summary>
        /// この場所で始めた勝負の数（勝負を始めるたびに 1 増える。Enter のやり直しでも増える）。
        /// 振り下ろす人（DragStartProps）が、新しい勝負に気づいて人を選び直すのに使う。
        /// </summary>
        public int MatchNumber { get; private set; }

        /// <summary>プレイヤーが左の車線か（1 本ごとに入れ替える）。</summary>
        public bool PlayerOnLeft => Heat % 2 == 0;

        /// <summary>合図の手順が始まってからの時間 [秒]（並んでいる間は 0）。</summary>
        public float SignalClock { get; private set; }

        /// <summary>合図からの時間 [秒]（合図の前は負）。</summary>
        public float SinceGo => Signal != null ? SignalClock - Signal.goTime : -1f;

        /// <summary>並んでいる残り時間 [秒]。</summary>
        public float StagingLeft { get; private set; }

        public DragRun PlayerRun { get; private set; } = new DragRun();
        public DragRun OpponentRun { get; private set; } = new DragRun();

        /// <summary>スタートから何 m 進んだか（プレイヤー・相手）。</summary>
        public float PlayerDistance => PlayerRun.distance;
        public float OpponentDistance => OpponentRun.distance;

        public readonly List<DragHeatResult> Heats = new List<DragHeatResult>();
        public int PlayerWins { get; private set; }
        public int OpponentWins { get; private set; }

        /// <summary>勝負の結果（終わるまでは null）。</summary>
        public bool? Won { get; private set; }
        public long Prize { get; private set; }
        public long Bonus { get; private set; }
        public bool FirstWin { get; private set; }

        /// <summary>この本で、プレイヤーの車のいちばん速いタイム（ET）を更新したか。</summary>
        public bool NewBestEt { get; private set; }

        /// <summary>この本が終わってからの時間 [秒]（結果を見せている間。画面の切り替えに使う）。</summary>
        public float SinceHeatEnd => State == Phase.HeatResult ? heatPause - pauseLeft : 0f;

        /// <summary>この本の判定（結果を見せている間）。</summary>
        public DragHeatResult LastHeat => Heats.Count > 0 ? Heats[Heats.Count - 1] : null;

        /// <summary>いま走っている本の、プレイヤーの振り返りの記録（走り終わったら、その本の DragHeatResult.review に入る）。</summary>
        public DragReview PlayerReview => playerReview;

        /// <summary>この強さ・勝負の形で勝った回数（記録）。</summary>
        public long Wins => GameProfile.Current.FindRecord(DragRules.RecordId(def.id, Format, Level))?.bestScore is long w && w > 0 ? w : 0;

        /// <summary>いま乗っている車の、いちばん速いタイム（ET）[秒]（記録なしは -1）。</summary>
        public float BestEt => GameProfile.Current.FindRecord(DragRules.TimeRecordId(def.id, GameProfile.Current.currentCar))?.bestTime ?? -1f;

        public TrackDefinition Definition => def;
        public float RunLength => DragRules.ZeroYon;
        public DragDriver OpponentDriver => rivalDriver;

        TrackDefinition def;
        TrackPath path;
        DragDriver rivalDriver;
        DragDriver playerDriver; // テストでプレイヤーの車を AI に運転させるとき
        PlayerDriverInput playerInput;
        System.Random random;
        Lane playerLane = new Lane(), opponentLane = new Lane();
        float pauseLeft;
        float firstFinishClock = -1f;
        bool initialized;
        DragReview playerReview;
        float[] bestShiftRpm; // ギアごとの、いちばん速くなるシフトの回転（毎ステップ計算しないよう、本の始めに出しておく）

        /// <summary>1 台ぶんの、走っている間の記録。</summary>
        class Lane
        {
            public float side;            // 車線の向き（左 -1・右 +1）
            public float startTrack;      // 並んだ位置（コース上の距離 [m]）
            public float hint;            // 位置の手がかり
            public float prevDistance;    // 前の計算での、スタートからの距離 [m]
            public float prevClock;       // 前の計算の、合図からの時間 [秒]
            public bool done;             // ゴールしたか（反則したか）
        }

        void Start()
        {
            Initialize();
            BeginMatch();
        }

        public void Initialize()
        {
            if (initialized) return;
            def = track.definition;
            path = track.Path;
            random = seed.HasValue ? new System.Random(seed.Value) : new System.Random();
            rivalDriver = opponent.GetComponent<DragDriver>();
            playerDriver = player.GetComponent<DragDriver>();
            playerInput = player.GetComponent<PlayerDriverInput>();
            PlayerProfile profile = GameProfile.Current;
            Level = Mathf.Clamp(profile.dragLevel, 0, DragSkill.Levels.Length - 1);
            Format = profile.dragFormat == 1 ? DragFormat.BestOfThree : DragFormat.Single;
            SignalKind = profile.dragSignal == 1 ? DragSignalKind.Flagger : DragSignalKind.Tree;
            Skill = DragSkill.Level(Level);
            if (storyMode)
            {
                // ストーリー: 夜の埠頭の賭けのゼロヨンは、いつも 1 本勝負・人の振り下ろし。相手の腕は話で決まる
                Format = DragFormat.Single;
                SignalKind = DragSignalKind.Flagger;
                Skill = (storySkill ?? DragSkill.Level(1)).Clone();
            }
            // スタートで、ブレーキを踏んで待っているうちに AT がバックに入らないようにする
            player.autoReverse = false;
            opponent.autoReverse = false;
            // 発進の空転を抑える補助は、ゼロヨンでは使わない（アクセルを絞ると、かえって遅くなる。2026-12-03 に測った）
            if (playerInput != null)
            {
                playerInput.keyboard.launchTraction = 0f;
                playerInput.gamepad.launchTraction = 0f;
            }
            // R で戻すときは、自分の車線のいまの場所へ（センターラインの上に置かない）
            player.resetPoseProvider = () => LanePose(playerLane, player);
            opponent.resetPoseProvider = () => LanePose(opponentLane, opponent);
            initialized = true;
        }

        /// <summary>勝負の設定を、セーブの値から読み直して最初からやり直す（ガレージで変えたあと・テスト用）。</summary>
        public void Reinitialize()
        {
            initialized = false;
            Initialize();
            BeginMatch();
        }

        /// <summary>相手の強さを変えて、勝負を最初からやり直す。</summary>
        public void SetLevel(int level)
        {
            GameProfile.Current.dragLevel = Mathf.Clamp(level, 0, DragSkill.Levels.Length - 1);
            GameProfile.Save();
            Reinitialize();
            GameMessages.Post($"相手: {Skill.name}", 3f);
        }

        void Update()
        {
            Keyboard keys = Keyboard.current;
            Gamepad pad = Gamepad.current;
            if (Mocer.Core.GamePause.InputBlocked) return;
            bool restart = keys != null && (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame);
            bool nextLevel = !storyMode && ((keys != null && keys.tabKey.wasPressedThisFrame) || (pad != null && pad.rightStickButton.wasPressedThisFrame));
            if (nextLevel) SetLevel((Level + 1) % DragSkill.Levels.Length);
            else if (restart) BeginMatch();
        }

        void FixedUpdate()
        {
            if (!externalStepping) Tick(Time.fixedDeltaTime);
        }

        void OnDestroy()
        {
            if (player != null) player.autoReverse = true;
            if (opponent != null) opponent.autoReverse = true;
        }

        /// <summary>勝負を最初（1 本目）から始める。</summary>
        public void BeginMatch()
        {
            Initialize();
            MatchNumber++;
            Heats.Clear();
            PlayerWins = OpponentWins = 0;
            Won = null;
            Prize = Bonus = 0;
            FirstWin = false;
            if (opponent.tires != null) opponent.FitNewTires(); // 相手は毎回、新品のタイヤで走る
            Heat = 0;
            BeginHeat();
            Began?.Invoke();
        }

        void BeginHeat()
        {
            Signal = SignalKind == DragSignalKind.Tree ? DragStartSignal.Tree() : DragStartSignal.Flagger(random);
            float leftSide = -1f, rightSide = 1f;
            playerLane = new Lane { side = PlayerOnLeft ? leftSide : rightSide };
            opponentLane = new Lane { side = PlayerOnLeft ? rightSide : leftSide };
            Place(player, playerLane);
            Place(opponent, opponentLane);
            ApplyPlayerShift();
            PlayerRun = new DragRun();
            OpponentRun = new DragRun();
            BeginReview();
            NewBestEt = false;
            firstFinishClock = -1f;
            SignalClock = 0f;
            StagingLeft = stagingSeconds;
            State = Phase.Staging;
            Lock(player, true);
            Lock(opponent, true);
            if (rivalDriver != null) rivalDriver.Prepare(path, opponentLane.startTrack, opponentLane.side * TrackLibrary.DragLaneOffset, Skill, random);
            if (playerDriver != null) playerDriver.Prepare(path, playerLane.startTrack, playerLane.side * TrackLibrary.DragLaneOffset, playerDriver.skill, random);
        }

        /// <summary>
        /// プレイヤーの車の変速を、ゼロヨン用の設定にする（ふだんは MT。セーブの dragShift）。
        /// ギアは並べたとき（Teleport）に 1 速へ戻っている。
        /// </summary>
        void ApplyPlayerShift()
        {
            if (playerDriver != null || !player.IsReady) return; // テストで AI が運転しているときは、AI が決める
            player.Powertrain.AutoShift = GameProfile.Current.dragShift == 1;
        }

        /// <summary>プレイヤーが M で AT / MT を切り替えたら、次からもそれで始まるようにセーブに覚える。</summary>
        void RememberPlayerShift()
        {
            if (playerDriver != null || !player.IsReady) return;
            int now = player.Powertrain.AutoShift ? 1 : 0;
            PlayerProfile profile = GameProfile.Current;
            if (profile.dragShift == now) return;
            profile.dragShift = now;
            GameProfile.Save();
            GameMessages.Post(now == 1 ? "ゼロヨンは AT で走ります（M で MT に戻せます）" : "ゼロヨンは MT で走ります（E でシフトアップ）", 3f);
        }

        /// <summary>前輪がスタートラインに乗るように、車線に並べる。</summary>
        void Place(VehicleController car, Lane lane)
        {
            float frontAxle = FrontAxleOffset(car);
            lane.startTrack = def.startDistance - frontAxle;
            TrackFrame f = path.Evaluate(lane.startTrack);
            car.Teleport(f.position + f.right * (lane.side * TrackLibrary.DragLaneOffset) + f.up * 0.05f, f.Rotation);
            lane.hint = lane.startTrack;
        }

        /// <summary>車の位置（重心のあたり）から前輪の軸までの距離 [m]。</summary>
        static float FrontAxleOffset(VehicleController car)
        {
            BodySpec body = car.spec.body;
            // 前輪と後輪の重さの割合から、重心が前輪の軸から何 m 後ろかを出す（前が重いほど前輪に近い）
            return body.wheelbase * (1f - Mathf.Clamp01(body.frontWeightRatio));
        }

        /// <param name="brake">走っているときのブレーキの強さ</param>
        void Lock(VehicleController car, bool locked, float brake = 1f)
        {
            if (car == player && playerInput != null) { playerInput.inputLocked = locked; playerInput.lockedBrake = brake; }
            DragDriver driver = car == player ? playerDriver : rivalDriver;
            if (driver != null && locked) driver.HoldStill();
        }

        /// <summary>1 ステップぶん進める（物理が動いたあとに呼ぶ）。</summary>
        public void Tick(float dt)
        {
            if (!initialized || player.Body == null || opponent.Body == null) return;
            RememberPlayerShift();
            switch (State)
            {
                case Phase.Staging:
                    StagingLeft -= dt;
                    if (StagingLeft <= 0f)
                    {
                        // 落ち着いた位置を「スタートの位置」にする（ここから 0.3m 動いたら動き出したとみなす）
                        Settle(player, playerLane);
                        Settle(opponent, opponentLane);
                        State = Phase.Signal;
                        SignalClock = 0f;
                        Lock(player, false);
                        if (rivalDriver != null) rivalDriver.Stage();
                        if (playerDriver != null) playerDriver.Stage();
                    }
                    break;

                case Phase.Signal:
                case Phase.Running:
                    SignalClock += dt;
                    if (State == Phase.Signal && Signal.IsGo(SignalClock))
                    {
                        State = Phase.Running;
                        if (rivalDriver != null) rivalDriver.Go();
                        if (playerDriver != null) playerDriver.Go();
                    }
                    Track(player, playerLane, PlayerRun);
                    Track(opponent, opponentLane, OpponentRun);
                    SampleReview(dt);
                    CheckHeatEnd();
                    break;

                case Phase.HeatResult:
                    pauseLeft -= dt;
                    if (pauseLeft <= 0f)
                    {
                        if (DragRules.IsDecided(Format, PlayerWins, OpponentWins)) FinishMatch();
                        else
                        {
                            Heat++;
                            BeginHeat();
                        }
                    }
                    break;
            }
        }

        void Settle(VehicleController car, Lane lane)
        {
            TrackProjection p = path.Project(car.Body.position, lane.startTrack, 20f);
            lane.startTrack = p.distance;
            lane.hint = p.distance;
            lane.prevDistance = 0f;
            lane.prevClock = SinceGo;
        }

        /// <summary>1 台の位置を測り、動き出し・60ft・半分・ゴール・反則を記録する。</summary>
        void Track(VehicleController car, Lane lane, DragRun run)
        {
            float clock = SinceGo;
            TrackProjection p = path.Project(car.Body.position, lane.hint, 30f);
            lane.hint = p.distance;
            float d = p.distance - lane.startTrack;
            if (!lane.done)
            {
                run.distance = d;
                // 線を越えた瞬間（前の計算と今の計算の間）を、位置の変化から割り出す
                float Cross(float mark) => lane.prevClock + (clock - lane.prevClock) * Mathf.Clamp01((mark - lane.prevDistance) / Mathf.Max(1e-5f, d - lane.prevDistance));

                if (!run.started && Mathf.Abs(d) >= DragRules.StartMoveDistance)
                {
                    run.started = true;
                    run.startTime = d > 0f ? Cross(DragRules.StartMoveDistance) : clock;
                    if (run.startTime < 0f || d < 0f)
                    {
                        // 合図より前に動いた（または後ろへ動いた）: フライング
                        Foul(run, lane, DragFoul.JumpStart, run.startTime);
                    }
                }
                if (run.started && !lane.done)
                {
                    if (run.sixtyFootTime < 0f && d >= DragRules.SixtyFeet) run.sixtyFootTime = Cross(DragRules.SixtyFeet) - run.startTime;
                    if (run.halfTime < 0f && d >= RunLength * 0.5f) run.halfTime = Cross(RunLength * 0.5f) - run.startTime;
                    if (d >= RunLength)
                    {
                        run.finished = true;
                        run.finishTime = Cross(RunLength);
                        run.trapSpeedKmh = car.SpeedKmh;
                        run.distance = RunLength;
                        lane.done = true;
                        if (firstFinishClock < 0f) firstFinishClock = clock;
                        StopAfterFinish(car);
                    }
                    else if (State == Phase.Running && CrossedCenter(car, lane))
                        Foul(run, lane, DragFoul.CrossedCenter, clock);
                }
            }
            lane.prevDistance = d;
            lane.prevClock = clock;
        }

        /// <summary>タイヤの接地点が、センターラインを越えて相手の車線に入ったか。</summary>
        bool CrossedCenter(VehicleController car, Lane lane)
        {
            foreach (WheelState w in car.Wheels)
            {
                if (!w.grounded) continue;
                TrackProjection p = path.Project(w.contactPoint, lane.hint, 10f);
                if (p.lateral * lane.side < 0f) return true;
            }
            return false;
        }

        void Foul(DragRun run, Lane lane, DragFoul foul, float time)
        {
            if (run.foul != DragFoul.None) return;
            run.foul = foul;
            run.foulTime = time;
            lane.done = true;
        }

        /// <summary>ゴールした車を止める（プレイヤーも自動でゆっくりブレーキ。ゴールのあとにすることはないので）。</summary>
        void StopAfterFinish(VehicleController car)
        {
            if (car == player && playerInput != null) { playerInput.inputLocked = true; playerInput.lockedBrake = 0.5f; }
            DragDriver driver = car == player ? playerDriver : rivalDriver;
            if (driver != null) driver.CoolDown();
        }

        void CheckHeatEnd()
        {
            bool foul = PlayerRun.foul != DragFoul.None || OpponentRun.foul != DragFoul.None;
            bool bothDone = PlayerRun.finished && OpponentRun.finished;
            bool runout = firstFinishClock >= 0f && SinceGo > firstFinishClock + runoutSeconds;
            bool timeUp = SinceGo > maxRunSeconds;
            if (foul || bothDone || runout || timeUp) EndHeat();
        }

        void EndHeat()
        {
            DragHeatResult result = DragRules.Judge(PlayerRun, OpponentRun);
            // 振り返り: 同じ車の前の 1 本と比べられるようにしてから、この 1 本を覚える
            if (playerReview != null)
            {
                playerReview.Finish(PlayerRun, DragReview.PreviousFor(playerReview.carId));
                DragReview.Remember(playerReview);
                result.review = playerReview;
            }
            Heats.Add(result);
            if (result.playerWon) PlayerWins++;
            else OpponentWins++;
            RecordBestEt();
            // 2 台ともゆっくり止める
            if (playerInput != null) { playerInput.inputLocked = true; playerInput.lockedBrake = 0.5f; }
            if (playerDriver != null) playerDriver.CoolDown();
            if (rivalDriver != null) rivalDriver.CoolDown();
            State = Phase.HeatResult;
            pauseLeft = heatPause;
        }

        /// <summary>反則なしでゴールしたら、車ごとのいちばん速いタイムを記録する。</summary>
        void RecordBestEt()
        {
            if (storyMode) return; // ストーリーの勝負は、フリー走行の記録に入れない
            if (!PlayerRun.finished || PlayerRun.foul != DragFoul.None) return;
            float et = PlayerRun.Elapsed;
            PlayerProfile profile = GameProfile.Current;
            EventRecord record = profile.RecordFor(DragRules.TimeRecordId(def.id, profile.currentCar));
            record.runs++;
            if (record.bestTime < 0f || et < record.bestTime)
            {
                record.bestTime = et;
                NewBestEt = true;
            }
            GameProfile.Save();
        }

        void FinishMatch()
        {
            bool won = PlayerWins > OpponentWins;
            Prize = storyMode ? (won ? storyStake : 0) : DragRules.Prize(Level, Format, won);
            PlayerProfile profile = GameProfile.Current;
            // ストーリーの勝負は、フリー走行の記録（勝った回数・初勝利ボーナス）に入れない
            EventRecord record = storyMode ? new EventRecord() : profile.RecordFor(DragRules.RecordId(def.id, Format, Level));
            record.runs++;
            if (won && !storyMode)
            {
                FirstWin = record.bestScore <= 0;
                record.bestScore = Mathf.Max(0, (int)record.bestScore) + 1; // 勝った回数
                record.bestRank = "S";
                if (FirstWin) Bonus = Mathf.RoundToInt(Prize * DragRules.FirstWinBonus);
            }
            profile.Earn(Prize + Bonus);
            ProfileTireLink.Store(player, profile);
            GameProfile.Save();
            Won = won;
            State = Phase.Finished;
        }

        // ---- 振り返り（走り終わったあとに、何を直せば速くなるかを見せる。DragReview） ----

        /// <summary>この本の、プレイヤーの振り返りの記録を始める。</summary>
        void BeginReview()
        {
            playerReview = null;
            if (!player.IsReady) return;
            EngineSpec e = player.spec.engine;
            playerReview = new DragReview
            {
                carId = GameProfile.Current.currentCar,
                signal = SignalKind,
                heatNumber = Heat + 1,
                launchSetting = e.launchControlRpm > 0f && e.launchControlRpm < e.redlineRpm ? e.launchControlRpm : 0f,
                plan = LaunchAdvisor.Plan(player.spec),
                hasPlan = true
            };
            // 力が落ち始めるスリップ率は、駆動輪のタイヤから取る（パーツで変わってもよいように、車に付いているタイヤを見る）
            foreach (WheelState w in player.Wheels)
                if (w.driven && w.tire != null) { playerReview.spinLossStart = w.tire.spinLossStartRatio; break; }
            int gears = player.Powertrain.GearCount;
            bestShiftRpm = new float[gears + 1];
            for (int g = 1; g <= gears; g++) bestShiftRpm[g] = ShiftPoint.BestUpshiftRpm(player.spec, g);
        }

        /// <summary>プレイヤーの車の、いまの状態を振り返りに記録する（合図を待つ間と、走っている間）。</summary>
        void SampleReview(float dt)
        {
            if (playerReview == null || !player.IsReady) return;
            Powertrain pt = player.Powertrain;
            int gear = pt.Gear;
            var sample = new DragSample
            {
                sinceGo = SinceGo,
                moving = PlayerRun.started && !playerLane.done,
                distance = PlayerRun.distance,
                gear = gear,
                gearCount = pt.GearCount,
                shifting = pt.IsShifting,
                autoShift = pt.AutoShift,
                roadRpm = ShiftPoint.RoadRpm(player),
                engineRpm = pt.EngineRpm,
                bestUpshiftRpm = bestShiftRpm[Mathf.Clamp(gear, 1, bestShiftRpm.Length - 1)],
                drivenSlip = MaxDrivenSlip(player),
                speedKmh = player.SpeedKmh,
                throttle = player.command.throttle,
                launchControl = pt.LaunchControlActive,
                clutchCut = pt.ClutchEngagement < 0.5f,
                tcs = player.aids.tcs
            };
            playerReview.Sample(sample, dt);
        }

        /// <summary>駆動輪の滑り率のいちばん大きい値（空転の判断に使う。画面の「空転中」と同じ値）。</summary>
        public static float MaxDrivenSlip(VehicleController car)
        {
            float slip = 0f;
            if (car == null || car.Wheels == null) return slip;
            foreach (WheelState w in car.Wheels) if (w.driven) slip = Mathf.Max(slip, w.slipRatio);
            return slip;
        }

        /// <summary>R で戻すときの置き場所: 自分の車線の、いまいる場所。</summary>
        Pose LanePose(Lane lane, VehicleController car)
        {
            float distance = lane.hint;
            TrackFrame f = path.Evaluate(distance);
            return new Pose(f.position + f.right * (lane.side * TrackLibrary.DragLaneOffset) + f.up * 0.3f, f.Rotation);
        }
    }
}
