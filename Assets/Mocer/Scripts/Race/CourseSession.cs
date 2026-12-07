using System.Collections.Generic;
using Mocer.Hud;
using Mocer.Save;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mocer.Race
{
    /// <summary>1回の走行の結果。</summary>
    public class RunResult
    {
        public CourseEvent courseEvent;
        public float time;            // タイムアタック: タイム [秒]（周回コースはこの走行のベストラップ）
        public long score;            // ドリフト: 得点
        public bool valid;            // 記録として有効か（タイムアタックでコースアウトした周しかない、などは無効）
        public Rank rank;
        public long prize;            // 賞金
        public long bonus;            // ランク初達成ボーナス
        public bool newBest;          // 自己ベスト更新
        public bool rankUp;           // 初めてそのランクを取った
        public long moneyAfter;       // 受け取ったあとの所持金
        public readonly List<string> laps = new List<string>(); // 各周のタイム（表示用）
    }

    /// <summary>
    /// コースでのイベント（タイムアタック・ドリフト）を進める。
    ///
    ///  ・車をスタート位置に置き、スタートラインを越えたら計測を始める
    ///  ・タイムアタック: サーキットは3周のベストラップ、峠はゴールまでのタイム
    ///  ・ドリフト: サーキットは2周、峠はゴールまでの間のドリフトの得点
    ///  ・走り終わったらランクと賞金を決めて、所持金と自己ベストをセーブする
    ///  ・コースの外へ大きく出ると、その周のタイムは無効。逆走すると警告
    ///  ・R でコースの上に戻す。Enter / Start でやり直す。Tab / 右スティック押し込みでモード切り替え
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class CourseSession : MonoBehaviour
    {
        public TrackRuntime track;
        public VehicleController car;

        [Tooltip("最初のモード")]
        public EventMode startMode = EventMode.TimeAttack;

        [Tooltip("true にすると FixedUpdate で自動計算しない（テストから手動で Tick を呼ぶ用）")]
        public bool externalStepping;

        [Tooltip("コースの外にこの秒数以上いたら「コースアウト」にする")]
        public float offTrackSeconds = 0.4f;

        /// <summary>
        /// ストーリーの走り（StoryDrive が入れる）。賞金と記録を付けず、Enter（やり直し）と Tab（モード切替）のキーも使わない。
        /// やり直しは一時停止メニューの「やり直す」で、ストーリーの出来事ごと最初から（StoryDrive.Restart）。
        /// </summary>
        [System.NonSerialized] public bool storyMode;

        public LapTimer Timer { get; private set; }
        public TrackProgress Progress { get; private set; }
        public DriftScorer Drift { get; private set; }

        /// <summary>このコースのイベント一覧と、いま選んでいるイベント。</summary>
        public List<CourseEvent> Events { get; private set; }
        public CourseEvent CurrentEvent { get; private set; }
        public EventMode Mode => CurrentEvent.mode;

        /// <summary>走り終わったときの結果（走行中は null）。</summary>
        public RunResult Result { get; private set; }

        public bool WrongWay { get; private set; }
        public bool OffTrack { get; private set; }

        /// <summary>ゴール（峠）または1周（サーキット）の距離 [m]。</summary>
        public float RunLength { get; private set; }

        public TimingEvent LastEvent { get; private set; }
        public float SinceLastEvent { get; private set; } = 999f;
        public DriftEvent LastDriftEvent { get; private set; }
        public float SinceDriftEvent { get; private set; } = 999f;

        public TrackDefinition Definition => def;

        /// <summary>峠でゴールまでの残り距離 [m]。</summary>
        public float RemainingDistance => Mathf.Max(0f, RunLength - Progress.Progress);

        /// <summary>いまのイベントの自己ベスト（無ければ null）。</summary>
        public EventRecord Record => GameProfile.Current.FindRecord(CurrentEvent.id);

        TrackDefinition def;
        TrackPath path;
        float offTrackTimer, wrongWayTimer;
        int wallHits;
        bool initialized;
        readonly List<(float time, bool valid)> lapTimes = new List<(float, bool)>();

        void Start()
        {
            Initialize();
            PlaceOnGrid();
        }

        /// <summary>準備（Start で自動的に呼ばれる。テストからも呼べる）。</summary>
        public void Initialize()
        {
            if (initialized) return;
            def = track.definition;
            path = track.Path;
            Events = EventCatalog.For(def);
            CurrentEvent = Events.Find(e => e.mode == startMode) ?? Events[0];
            RunLength = def.RunLength(path);
            Timer = new LapTimer(def.closed, RunLength, def.sectors);
            Progress = new TrackProgress(path, def.startDistance);
            Drift = new DriftScorer();
            car.resetPoseProvider = NearestPose;
            car.WallHit += OnWallHit;
            initialized = true;
        }

        void OnDestroy()
        {
            if (car != null) car.WallHit -= OnWallHit;
        }

        void OnWallHit(float impulse)
        {
            wallHits++;
        }

        void Update()
        {
            Keyboard keys = Keyboard.current;
            Gamepad pad = Gamepad.current;
            if (Mocer.Core.GamePause.InputBlocked || storyMode) return; // 一時停止中・ストーリーの走りではキーを受け付けない
            // ゲームパッドでやり直すときは、Start（一時停止メニュー）の「やり直す」を使う
            bool restart = keys != null && (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame);
            bool switchMode = (keys != null && keys.tabKey.wasPressedThisFrame) || (pad != null && pad.rightStickButton.wasPressedThisFrame);
            if (switchMode) SwitchMode();
            else if (restart) Restart();
        }

        void FixedUpdate()
        {
            if (!externalStepping) Tick(Time.fixedDeltaTime);
        }

        /// <summary>次のモード（タイムアタック ⇔ ドリフト）に切り替えて、スタートからやり直す。</summary>
        public void SwitchMode()
        {
            int i = Events.IndexOf(CurrentEvent);
            CurrentEvent = Events[(i + 1) % Events.Count];
            Restart();
            GameMessages.Post($"モード: {CurrentEvent.displayName}", 3f);
        }

        /// <summary>1ステップぶん進める（物理が動いたあとに呼ぶ）。</summary>
        public void Tick(float dt)
        {
            if (!initialized || car == null || car.Body == null) return;

            float previous = Progress.Progress;
            Progress.Update(car.Body.position);
            bool hitWall = wallHits > 0;
            wallHits = 0;

            // コースアウト: 路面の端からはみ出した距離で判定する
            OffTrack = Mathf.Abs(Progress.Lateral) > def.HalfWidth + def.offTrackMargin;
            offTrackTimer = OffTrack ? offTrackTimer + dt : 0f;

            // 逆走: コースの進む向きと反対に走り続けている
            TrackFrame frame = path.Evaluate(Progress.Distance);
            float along = Vector3.Dot(car.Body.linearVelocity, frame.forward);
            wrongWayTimer = along < -3f ? wrongWayTimer + dt : 0f;
            WrongWay = wrongWayTimer > 1f;

            if (Result != null) return; // 走り終わったあとは計測しない

            if (Progress.Jumped) Timer.Invalidate("コースから大きく外れたため");
            if (offTrackTimer > offTrackSeconds) Timer.Invalidate("コースアウト");

            TimingEvent e = Timer.Update(previous, Progress.Progress, dt);
            if (e != TimingEvent.None)
            {
                LastEvent = e;
                SinceLastEvent = 0f;
            }
            else
            {
                SinceLastEvent += dt;
            }
            if (e == TimingEvent.Lap || e == TimingEvent.Finished) lapTimes.Add((Timer.LastLap.Value, Timer.LastLapValid));

            // ドリフトの採点（計測中だけ）
            if (Mode == EventMode.Drift && Timer.Phase != TimingPhase.WaitingForStart)
            {
                // 車の向きと進む向きのずれを -180〜180度で測る（90度を超えたら後ろ向きに滑っている＝スピン）
                Vector3 local = car.transform.InverseTransformDirection(car.Body.linearVelocity);
                float speed = new Vector2(local.x, local.z).magnitude;
                float angle = speed > 2f ? Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg : 0f;
                bool advancing = along > 3f;
                DriftEvent d = Drift.Update(dt, angle, speed * 3.6f, offTrackTimer > offTrackSeconds, hitWall, advancing);
                if (d != DriftEvent.None)
                {
                    LastDriftEvent = d;
                    SinceDriftEvent = 0f;
                }
                else
                {
                    SinceDriftEvent += dt;
                }
            }

            bool complete = def.closed ? e == TimingEvent.Lap && Timer.Lap > CurrentEvent.laps : e == TimingEvent.Finished;
            if (complete) FinishRun();
        }

        /// <summary>走り終わった: ランクと賞金を決め、記録とお金をセーブする。</summary>
        void FinishRun()
        {
            Drift.Finish();
            var result = new RunResult { courseEvent = CurrentEvent };
            if (storyMode)
            {
                // ストーリーの走りは、記録と賞金を付けない（走り終えたことだけを伝える）
                result.valid = true;
                result.time = Timer.Time;
                result.moneyAfter = GameProfile.Current.money;
                Result = result;
                return;
            }
            foreach (var lap in lapTimes) result.laps.Add(LapTimer.Format(lap.time) + (lap.valid ? "" : "（無効）"));

            float value;
            if (Mode == EventMode.TimeAttack)
            {
                float best = float.MaxValue;
                foreach (var lap in lapTimes)
                    if (lap.valid && lap.time < best) best = lap.time;
                result.valid = best < float.MaxValue;
                result.time = result.valid ? best : (lapTimes.Count > 0 ? lapTimes[lapTimes.Count - 1].time : Timer.Time);
                value = result.time;
            }
            else
            {
                result.valid = true;
                result.score = Drift.Total;
                result.time = Timer.Time;
                value = result.score;
            }

            result.rank = CurrentEvent.Evaluate(value, result.valid);
            result.prize = CurrentEvent.Prize(result.rank);

            PlayerProfile profile = GameProfile.Current;
            EventRecord record = profile.RecordFor(CurrentEvent.id);
            record.runs++;
            Rank previousRank = EventCatalog.ParseRank(record.bestRank);
            result.rankUp = result.rank > previousRank;
            if (result.rankUp)
            {
                result.bonus = Mathf.RoundToInt(result.prize * CurrentEvent.firstRankBonus);
                record.bestRank = result.rank.ToString();
            }
            if (Mode == EventMode.TimeAttack)
            {
                result.newBest = result.valid && (record.bestTime < 0f || result.time < record.bestTime);
                if (result.newBest) record.bestTime = result.time;
            }
            else
            {
                result.newBest = result.score > record.bestScore;
                if (result.newBest) record.bestScore = result.score;
            }

            profile.Earn(result.prize + result.bonus);
            result.moneyAfter = profile.money;
            ProfileTireLink.Store(car, profile);
            GameProfile.Save();
            Result = result;
        }

        /// <summary>スタート位置に戻して、最初からやり直す。</summary>
        public void Restart()
        {
            Timer.Reset();
            Drift.Reset();
            Result = null;
            lapTimes.Clear();
            PlaceOnGrid();
        }

        /// <summary>車をスタート位置（スタートラインの少し手前）に置く。</summary>
        public void PlaceOnGrid()
        {
            float gridDistance = def.startDistance - def.gridBehind;
            TrackFrame f = path.Evaluate(gridDistance);
            car.Teleport(f.position + f.up * 0.05f, f.Rotation);
            Progress.Reset(gridDistance);
            offTrackTimer = wrongWayTimer = 0f;
            WrongWay = OffTrack = false;
            SinceLastEvent = SinceDriftEvent = 999f;
            LastEvent = TimingEvent.None;
            LastDriftEvent = DriftEvent.None;
            wallHits = 0;
        }

        /// <summary>いまいる場所の、コースの中心の位置と向き（R でリセットしたときの置き場所）。</summary>
        Pose NearestPose()
        {
            TrackFrame f = path.Evaluate(Progress.Distance);
            return new Pose(f.position + f.up * 0.3f, f.Rotation);
        }
    }
}
