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
    /// <summary>レースに出ている1台。</summary>
    public class RaceEntrant
    {
        public string name;
        public VehicleController car;
        public AIDriver ai;
        public bool isPlayer;
        public TrackProgress progress;
        public int lapsDone;
        public float lapStart;
        public float bestLap = -1f;
        public float finishTime = -1f;
        public float finalProgress;   // ゴールした瞬間の距離（順位を固定するため）
        public int position;
        public bool Finished => finishTime >= 0f;
        /// <summary>公式戦のコースアウトの罰則を数えるもの（CircuitRace.trackLimits のときだけ使う）。</summary>
        public readonly TrackLimits limits = new TrackLimits();
        /// <summary>罰則で足す秒数。</summary>
        public float Penalty => limits.PenaltyTime;
        /// <summary>ゴールのタイムに罰則を足したもの（順位はこれで決める）。</summary>
        public float TotalTime => finishTime + Penalty;
    }

    /// <summary>
    /// サーキットレース（プレイヤー＋AI 5台、3周）を進める。
    ///
    ///  ・スタートは2列のグリッドに止まって並ぶ（AIは速い順）。プレイヤーは最後尾から
    ///  ・カウントダウン（3, 2, 1, GO）のあいだは全員止まっている
    ///  ・3周してゴール。プレイヤーがゴールしたら、ほかの車のゴールを最大 waitAfterPlayer 秒待って結果を出す
    ///  ・ゴールしたAIも、そのまま周回を続ける（コース上で止まって邪魔にならないように）
    ///  ・Enter でやり直し、Tab でクラス（相手の強さ）を変える、G でガレージへ
    ///  ・ストーリー（3 章「表の扉」の公式戦）では、StoryRace が相手の名前・腕・賞金を決める（Tab で変えられない・記録に入れない）。
    ///    公式戦では、コースアウトの罰則（TrackLimits。4 輪とも白線の外へ出て、速さを保って戻ったら +3 秒）を使う
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class CircuitRace : MonoBehaviour
    {
        public enum Phase { Countdown, Running, Finished }

        public TrackRuntime track;
        public VehicleController player;
        public List<VehicleController> rivals = new List<VehicleController>();

        [Tooltip("周回数")]
        public int laps = 3;

        [Tooltip("カウントダウンの長さ [秒]")]
        public float countdownSeconds = 3f;

        [Tooltip("プレイヤーがゴールしてから、ほかの車のゴールを待つ時間 [秒]")]
        public float waitAfterPlayer = 20f;

        [Tooltip("true にすると FixedUpdate で自動計算しない（テストから手動で Tick を呼ぶ用）")]
        public bool externalStepping;

        /// <summary>相手の名前（架空）。</summary>
        public static readonly string[] RivalNames = { "高橋", "中村", "小林", "山本", "伊藤" };

        // ---- ストーリー（3 章の公式戦。StoryRace が、シーンを読み込んだすぐあと＝Start より前に入れる） ----
        /// <summary>ストーリーの勝負（Tab で強さを変えられない・記録に入れない・賞金は storyPrizeLevel）。</summary>
        [System.NonSerialized] public bool storyMode;
        /// <summary>画面の上に出すレースの名前（ストーリーのとき）。</summary>
        [System.NonSerialized] public string storyTitle;
        /// <summary>相手の名前（ストーリーのとき。rivals と同じ順）。</summary>
        [System.NonSerialized] public List<string> storyNames;
        /// <summary>相手の腕（ストーリーのとき。rivals と同じ順。ばらつきは付けない）。</summary>
        [System.NonSerialized] public List<AISkill> storySkills;
        /// <summary>賞金の段階（RaceRules.Prize のクラス。ストーリーのとき）。</summary>
        [System.NonSerialized] public int storyPrizeLevel;
        /// <summary>公式戦のコースアウトの罰則（TrackLimits）を使うか。</summary>
        [System.NonSerialized] public bool trackLimits;

        /// <summary>レースを最初から始めたとき（やり直しも）。</summary>
        public event System.Action Began;
        /// <summary>だれかがコースアウトした・戻ったとき（罰則のありなし）。</summary>
        public event System.Action<RaceEntrant, TrackLimits.Result> TrackLimitEvent;

        public Phase State { get; private set; } = Phase.Countdown;
        public float CountdownLeft { get; private set; }
        public float RaceTime { get; private set; }
        public int Level { get; private set; }
        public string ClassName => AISkill.Levels[Level].name;
        public float LapLength { get; private set; }
        public TrackDefinition Definition => def;

        public readonly List<RaceEntrant> Entrants = new List<RaceEntrant>();
        public RaceEntrant PlayerEntrant { get; private set; }

        /// <summary>いまの順位の順に並べた出走者。</summary>
        public readonly List<RaceEntrant> Standings = new List<RaceEntrant>();

        public long Prize { get; private set; }
        public long Bonus { get; private set; }
        public bool FirstWin { get; private set; }

        /// <summary>このクラスで優勝した回数（記録）。</summary>
        public long Wins => GameProfile.Current.FindRecord(RaceRules.RecordId(def.id, Level))?.bestScore is long w && w > 0 ? w : 0;

        TrackDefinition def;
        TrackPath path;
        PlayerDriverInput playerInput;
        AIDriver playerAi; // テストでプレイヤーの車をAIに運転させるとき
        bool initialized;

        void Start()
        {
            Initialize();
            BeginRace();
        }

        public void Initialize()
        {
            if (initialized) return;
            def = track.definition;
            path = track.Path;
            LapLength = path.Length;
            playerInput = player.GetComponent<PlayerDriverInput>();
            playerAi = player.GetComponent<AIDriver>();
            Level = Mathf.Clamp(storyMode ? storyPrizeLevel : GameProfile.Current.raceLevel, 0, AISkill.Levels.Length - 1);

            Entrants.Clear();
            for (int i = 0; i < rivals.Count; i++)
            {
                string name = storyNames != null && i < storyNames.Count ? storyNames[i] : RivalNames[i % RivalNames.Length];
                var e = new RaceEntrant { name = name, car = rivals[i], ai = rivals[i].GetComponent<AIDriver>() };
                Entrants.Add(e);
            }
            PlayerEntrant = new RaceEntrant { name = "あなた", car = player, ai = playerAi, isPlayer = true };
            Entrants.Add(PlayerEntrant); // プレイヤーは最後尾から
            foreach (RaceEntrant e in Entrants)
            {
                e.progress = new TrackProgress(path, def.startDistance);
                RaceEntrant entrant = e;
                e.car.resetPoseProvider = () => SafePose(entrant);
            }
            ApplyLevel();
            initialized = true;
        }

        /// <summary>
        /// 相手の強さ: クラスの強さを中心に、少しずつ速さをばらつかせる。
        /// グリッドは予選と同じく速い順（ポールポジションがいちばん速い）。遅い順に並べると、先頭の遅い車の後ろに
        /// 全員が数珠つなぎになって抜けず、ポールの車がいつも勝ってしまったため。プレイヤーは最後尾から追い上げる。
        /// </summary>
        void ApplyLevel()
        {
            int n = 0;
            foreach (RaceEntrant e in Entrants)
            {
                if (e.isPlayer || e.ai == null) continue;
                if (storyMode && storySkills != null && n < storySkills.Count)
                {
                    // ストーリー: 相手ごとに決めた腕（StoryRace。ばらつきは付けない）
                    AISkill story = storySkills[n].Clone();
                    story.name = $"{e.name}（{story.tier}）";
                    e.ai.skill = story;
                    n++;
                    continue;
                }
                AISkill skill = AISkill.Level(Level);
                float spread = (2 - n) * 0.03f; // +0.06（ポール）〜 -0.06（プレイヤーのすぐ前）
                // 車の限界（横G 約0.92）を超える見込みで走るとスピンするので、上限を設ける
                skill.grip = Mathf.Min(skill.grip + spread, 0.91f);
                skill.brakeG = Mathf.Min(skill.brakeG + spread, 0.82f);
                skill.name = $"{skill.name}{n + 1}";
                e.ai.skill = skill;
                n++;
            }
        }

        public void SetLevel(int level)
        {
            if (storyMode) return; // ストーリーでは相手の強さを変えない
            Level = Mathf.Clamp(level, 0, AISkill.Levels.Length - 1);
            GameProfile.Current.raceLevel = Level;
            GameProfile.Save();
            ApplyLevel();
            BeginRace();
            GameMessages.Post($"クラス: {ClassName}", 3f);
        }

        void Update()
        {
            Keyboard keys = Keyboard.current;
            Gamepad pad = Gamepad.current;
            if (Mocer.Core.GamePause.InputBlocked) return; // 一時停止中はキーを受け付けない
            // ゲームパッドでやり直すときは、Start（一時停止メニュー）の「やり直す」を使う
            bool restart = keys != null && (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame);
            bool nextLevel = !storyMode && ((keys != null && keys.tabKey.wasPressedThisFrame) || (pad != null && pad.rightStickButton.wasPressedThisFrame));
            if (nextLevel) SetLevel((Level + 1) % AISkill.Levels.Length);
            else if (restart) BeginRace();
        }

        void FixedUpdate()
        {
            if (!externalStepping) Tick(Time.fixedDeltaTime);
        }

        /// <summary>グリッドに並べて、カウントダウンから始める。</summary>
        public void BeginRace()
        {
            Initialize();
            for (int i = 0; i < Entrants.Count; i++)
            {
                RaceEntrant e = Entrants[i];
                float distance = GridDistance(i, out float lateral);
                TrackFrame f = path.Evaluate(distance);
                Vector3 right = Vector3.Cross(f.up, f.forward).normalized;
                e.car.Teleport(f.position + right * lateral + f.up * 0.05f, f.Rotation);
                e.progress.Reset(distance);
                e.lapsDone = 0;
                e.lapStart = 0f;
                e.bestLap = -1f;
                e.finishTime = -1f;
                e.position = i + 1;
                if (e.ai != null) { e.ai.ResetProgress(distance); e.ai.coolDown = false; }
                e.limits.Reset();
                if (!e.isPlayer && e.car.tires != null) e.car.FitNewTires(); // 相手は毎回、新品のタイヤで走る
                Lock(e, true);
            }
            RaceTime = 0f;
            CountdownLeft = countdownSeconds;
            Prize = Bonus = 0;
            FirstWin = false;
            State = Phase.Countdown;
            UpdateStandings();
            Began?.Invoke();
        }

        /// <summary>グリッドの位置（i=0 がポールポジション）。2列で、右の列は半車身うしろ。</summary>
        public float GridDistance(int slot, out float lateral)
        {
            int row = slot / 2, column = slot % 2;
            lateral = column == 0 ? -2.6f : 2.6f;
            return def.startDistance - def.gridBehind - row * 10f - column * 5f;
        }

        void Lock(RaceEntrant e, bool locked)
        {
            if (e.isPlayer && playerInput != null) { playerInput.inputLocked = locked; playerInput.lockedBrake = 1f; }
            if (e.ai != null) { e.ai.hold = locked; e.ai.holdBrake = 1f; }
        }

        /// <summary>1ステップぶん進める（物理が動いたあとに呼ぶ）。</summary>
        public void Tick(float dt)
        {
            if (!initialized) return;
            foreach (RaceEntrant e in Entrants)
                if (e.car.Body != null) e.progress.Update(e.car.Body.position);

            switch (State)
            {
                case Phase.Countdown:
                    CountdownLeft -= dt;
                    if (CountdownLeft <= 0f)
                    {
                        State = Phase.Running;
                        foreach (RaceEntrant e in Entrants) Lock(e, false);
                    }
                    break;

                case Phase.Running:
                    RaceTime += dt;
                    foreach (RaceEntrant e in Entrants)
                    {
                        if (e.Finished) continue;
                        if (trackLimits) CheckTrackLimits(e);
                        int done = Mathf.Max(0, Mathf.FloorToInt(e.progress.Progress / LapLength));
                        if (done > e.lapsDone)
                        {
                            float lap = RaceTime - e.lapStart;
                            if (e.bestLap < 0f || lap < e.bestLap) e.bestLap = lap;
                            e.lapStart = RaceTime;
                            e.lapsDone = done;
                        }
                        if (e.lapsDone >= laps)
                        {
                            e.finishTime = RaceTime;
                            e.finalProgress = e.progress.Progress;
                        }
                    }
                    UpdateStandings();
                    bool allDone = Entrants.TrueForAll(e => e.Finished);
                    bool waitedEnough = PlayerEntrant.Finished && RaceTime > PlayerEntrant.finishTime + waitAfterPlayer;
                    // プレイヤーがいつまでもゴールしないとき（止まってしまった、など）は、最後の車のゴールから90秒で打ち切る
                    float lastRival = -1f;
                    foreach (RaceEntrant e in Entrants) if (!e.isPlayer && e.Finished) lastRival = Mathf.Max(lastRival, e.finishTime);
                    bool giveUp = !PlayerEntrant.Finished && Entrants.TrueForAll(e => e.isPlayer || e.Finished) && RaceTime > lastRival + 90f;
                    if (allDone || waitedEnough || giveUp) FinishRace();
                    break;
            }
        }

        /// <summary>公式戦のコースアウトの罰則（TrackLimits）。プレイヤーには、その場で画面に知らせる。</summary>
        void CheckTrackLimits(RaceEntrant e)
        {
            if (e.car.Body == null) return;
            // 速さは、車の向きに関係のない、地面に沿った動きの速さ（横向きに滑っていても、その速さで比べる）
            Vector3 v = e.car.Body.linearVelocity;
            float speed = new Vector2(v.x, v.z).magnitude;
            TrackLimits.Result r = e.limits.Update(e.progress.Lateral, def.HalfWidth, speed, e.progress.Jumped);
            if (r == TrackLimits.Result.None) return;
            TrackLimitEvent?.Invoke(e, r);
            if (!e.isPlayer) return;
            if (r == TrackLimits.Result.Penalty)
                GameMessages.Post($"コースアウト（4 輪とも白線の外で、速さを保った）: ゴールのタイムに +{TrackLimits.PenaltySeconds:0} 秒", new Color(1f, 0.55f, 0.4f));
            else if (r == TrackLimits.Result.NoPenalty)
                GameMessages.Post("コースアウト: 速さを落としたので、罰則はなし", new Color(1f, 0.85f, 0.4f));
        }

        void UpdateStandings()
        {
            var list = new List<(float, float)>();
            // ゴールした車は、罰則を足したタイムで比べる
            foreach (RaceEntrant e in Entrants) list.Add((e.Finished ? e.TotalTime : -1f, e.Finished ? e.finalProgress : e.progress.Progress));
            List<int> order = RaceRules.Order(list);
            Standings.Clear();
            for (int i = 0; i < order.Count; i++)
            {
                RaceEntrant e = Entrants[order[i]];
                e.position = i + 1;
                Standings.Add(e);
            }
        }

        void FinishRace()
        {
            UpdateStandings();
            int position = PlayerEntrant.Finished ? PlayerEntrant.position : Entrants.Count; // ゴールできなければ最下位
            Prize = RaceRules.Prize(Level, position);

            PlayerProfile profile = GameProfile.Current;
            // ストーリーの勝負は、フリー走行の記録（優勝の回数・ベストラップ・初優勝ボーナス）に入れない
            EventRecord record = storyMode ? new EventRecord() : profile.RecordFor(RaceRules.RecordId(def.id, Level));
            record.runs++;
            if (record.bestPosition <= 0 || position < record.bestPosition) record.bestPosition = position;
            if (position == 1)
            {
                FirstWin = !storyMode && record.bestScore <= 0;
                record.bestScore = Mathf.Max(0, (int)record.bestScore) + 1; // 優勝した回数
                if (FirstWin) Bonus = Mathf.RoundToInt(Prize * RaceRules.FirstWinBonus);
            }
            if (PlayerEntrant.bestLap > 0f && (record.bestTime < 0f || PlayerEntrant.bestLap < record.bestTime)) record.bestTime = PlayerEntrant.bestLap;
            profile.Earn(Prize + Bonus);
            ProfileTireLink.Store(player, profile);
            GameProfile.Save();
            // AIはレースが終わっても周回を続ける（コース上で止まると、まだ走っているプレイヤーの邪魔になるため）
            State = Phase.Finished;
        }

        /// <summary>
        /// R で戻すときの置き場所: いまいる場所のコースの中心。ほかの車が近ければ、重ならないよう10mずつ手前へずらす。
        /// </summary>
        Pose SafePose(RaceEntrant entrant)
        {
            float distance = entrant.progress.Distance;
            for (int tries = 0; tries < 6; tries++)
            {
                bool clear = true;
                foreach (RaceEntrant other in Entrants)
                {
                    if (other == entrant || other.car.Body == null) continue;
                    TrackProjection op = path.Project(other.car.Body.position, distance, 60f);
                    if (Mathf.Abs(path.DeltaDistance(distance, op.distance)) < 8f) { clear = false; break; }
                }
                if (clear) break;
                distance -= 10f;
            }
            TrackFrame f = path.Evaluate(distance);
            return new Pose(f.position + f.up * 0.3f, f.Rotation);
        }
    }
}
