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
    /// 峠バトル（AIと1対1・先行後追い）を進める。決まりは BattleRules を参照。
    ///
    ///  ・1本目はプレイヤーが先行、2本目はAIが先行。後追いは先行の startGap m 後ろに並ぶ
    ///  ・カウントダウン（3, 2, 1, GO）のあいだは2台とも止まっている
    ///  ・ゴールしたあと、プレイヤーは自分で止まる（タイムアタックと同じ）。AIはハンドルを切りながらゆっくり止まる
    ///  ・Enter でやり直し、Tab で相手の強さを変える（バトルの最初から）、G でガレージへ
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class TougeBattle : MonoBehaviour
    {
        public enum Phase { Countdown, Running, HeatResult, Finished }

        public TrackRuntime track;
        public VehicleController player;
        public VehicleController opponent;

        [Tooltip("後追いが、先行の何m後ろからスタートするか")]
        public float startGap = 10f;

        [Tooltip("カウントダウンの長さ [秒]")]
        public float countdownSeconds = 3f;

        [Tooltip("1本目の結果を見せてから、2本目を始めるまで [秒]")]
        public float heatPause = 4f;

        [Tooltip("true にすると FixedUpdate で自動計算しない（テストから手動で Tick を呼ぶ用）")]
        public bool externalStepping;

        // ---- ストーリーの峠バトル（StoryBattle が、シーンを読み込んだときに入れる） ----
        /// <summary>ストーリーの勝負か。相手の強さを Tab で変えられず、記録（勝った回数）を付けない。</summary>
        [System.NonSerialized] public bool storyMode;
        /// <summary>ストーリーの相手の腕（null なら、セーブの battleLevel の強さ）。</summary>
        [System.NonSerialized] public AISkill storySkill;
        /// <summary>ストーリーの勝負の賞金の段階（BattleRules.Prize の相手の強さ）。</summary>
        [System.NonSerialized] public int storyPrizeLevel;
        /// <summary>バトルを最初から始めたとき（やり直しも）に呼ぶ。ストーリーがタイヤを替えるのに使う。</summary>
        public event System.Action Began;

        public Phase State { get; private set; } = Phase.Countdown;

        /// <summary>何本目か（0 = 1本目）。</summary>
        public int Heat { get; private set; }
        public bool PlayerLeads => Heat == 0;

        /// <summary>カウントダウンの残り [秒]。</summary>
        public float CountdownLeft { get; private set; }

        /// <summary>この本のスタートからの時間 [秒]。</summary>
        public float HeatTime { get; private set; }

        public float PlayerFinish { get; private set; } = -1f;
        public float OpponentFinish { get; private set; } = -1f;

        public TrackProgress PlayerProgress { get; private set; }
        public TrackProgress OpponentProgress { get; private set; }

        public readonly List<HeatResult> Heats = new List<HeatResult>();

        /// <summary>バトルの結果（終わるまでは null）。</summary>
        public BattleOutcome? Outcome { get; private set; }
        public float Total { get; private set; }
        public long Prize { get; private set; }
        public long Bonus { get; private set; }
        public bool FirstWin { get; private set; }

        public int Level { get; private set; }
        public AISkill Skill { get; private set; }
        public float RunLength { get; private set; }
        public TrackDefinition Definition => def;

        /// <summary>プレイヤーが相手より何m前にいるか（後ろならマイナス）。</summary>
        public float GapMeters => PlayerProgress.Progress - OpponentProgress.Progress;

        /// <summary>この強さの相手に勝った回数（記録）。</summary>
        public long Wins => GameProfile.Current.FindRecord(BattleRules.RecordId(def.id, Level))?.bestScore is long w && w > 0 ? w : 0;

        TrackDefinition def;
        TrackPath path;
        AIDriver ai;
        PlayerDriverInput playerInput;
        AIDriver playerAi; // テストでプレイヤーの車をAIに運転させるとき
        float pauseLeft;
        bool initialized;

        void Start()
        {
            Initialize();
            BeginBattle();
        }

        public void Initialize()
        {
            if (initialized) return;
            def = track.definition;
            path = track.Path;
            RunLength = def.RunLength(path);
            PlayerProgress = new TrackProgress(path, def.startDistance);
            OpponentProgress = new TrackProgress(path, def.startDistance);
            ai = opponent.GetComponent<AIDriver>();
            playerInput = player.GetComponent<PlayerDriverInput>();
            playerAi = player.GetComponent<AIDriver>();
            Level = Mathf.Clamp(GameProfile.Current.battleLevel, 0, AISkill.Levels.Length - 1);
            ApplyLevel();
            player.resetPoseProvider = () => SafePose(PlayerProgress, opponent);
            opponent.resetPoseProvider = () => SafePose(OpponentProgress, player);
            initialized = true;
        }

        void ApplyLevel()
        {
            if (storyMode && storySkill != null)
            {
                Level = Mathf.Clamp(storyPrizeLevel, 0, AISkill.Levels.Length - 1);
                Skill = storySkill.Clone();
                if (ai != null) ai.skill = Skill;
                return;
            }
            Skill = AISkill.Level(Level);
            if (ai != null) ai.skill = Skill;
        }

        /// <summary>相手の強さを変えて、バトルを最初からやり直す。</summary>
        public void SetLevel(int level)
        {
            Level = Mathf.Clamp(level, 0, AISkill.Levels.Length - 1);
            GameProfile.Current.battleLevel = Level;
            GameProfile.Save();
            ApplyLevel();
            BeginBattle();
            GameMessages.Post($"相手: {Skill.name}", 3f);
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
            else if (restart) BeginBattle();
        }

        void FixedUpdate()
        {
            if (!externalStepping) Tick(Time.fixedDeltaTime);
        }

        /// <summary>バトルを最初（1本目）から始める。</summary>
        public void BeginBattle()
        {
            Initialize();
            Heats.Clear();
            Outcome = null;
            if (opponent.tires != null) opponent.FitNewTires(); // 相手は毎回、新品のタイヤで走る
            Prize = Bonus = 0;
            Total = 0f;
            FirstWin = false;
            Heat = 0;
            Began?.Invoke();
            BeginHeat();
        }

        void BeginHeat()
        {
            float grid = def.startDistance - def.gridBehind;
            VehicleController leader = PlayerLeads ? player : opponent;
            VehicleController chaser = PlayerLeads ? opponent : player;
            Place(leader, grid);
            Place(chaser, grid - startGap);
            PlayerProgress.Reset(PlayerLeads ? grid : grid - startGap);
            OpponentProgress.Reset(PlayerLeads ? grid - startGap : grid);
            PlayerFinish = OpponentFinish = -1f;
            HeatTime = 0f;
            SetCoolDown(player, false);
            SetCoolDown(opponent, false);
            CountdownLeft = countdownSeconds;
            State = Phase.Countdown;
            Lock(player, true);
            Lock(opponent, true);
        }

        void Place(VehicleController car, float distance)
        {
            TrackFrame f = path.Evaluate(distance);
            car.Teleport(f.position + f.up * 0.05f, f.Rotation);
            AIDriver driver = car.GetComponent<AIDriver>();
            if (driver != null) driver.ResetProgress(distance);
        }

        /// <param name="brake">走っているときのブレーキの強さ（ゴール後は後ろの車が追突しないよう、ゆるめに止まる）</param>
        void Lock(VehicleController car, bool locked, float brake = 1f)
        {
            if (playerInput != null && car == player) { playerInput.inputLocked = locked; playerInput.lockedBrake = brake; }
            AIDriver driver = car == player ? playerAi : ai;
            if (driver != null) { driver.hold = locked; driver.holdBrake = brake; }
        }

        void SetCoolDown(VehicleController car, bool on)
        {
            AIDriver driver = car == player ? playerAi : ai;
            if (driver != null) driver.coolDown = on;
        }

        /// <summary>1ステップぶん進める（物理が動いたあとに呼ぶ）。</summary>
        public void Tick(float dt)
        {
            if (!initialized || player.Body == null || opponent.Body == null) return;
            PlayerProgress.Update(player.Body.position);
            OpponentProgress.Update(opponent.Body.position);

            switch (State)
            {
                case Phase.Countdown:
                    CountdownLeft -= dt;
                    if (CountdownLeft <= 0f)
                    {
                        State = Phase.Running;
                        Lock(player, false);
                        Lock(opponent, false);
                    }
                    break;

                case Phase.Running:
                    HeatTime += dt;
                    if (PlayerFinish < 0f && PlayerProgress.Progress >= RunLength)
                    {
                        PlayerFinish = HeatTime;
                        SetCoolDown(player, true); // AIが運転しているとき（テスト）は、ゆっくり止まる
                    }
                    if (OpponentFinish < 0f && OpponentProgress.Progress >= RunLength)
                    {
                        OpponentFinish = HeatTime;
                        SetCoolDown(opponent, true); // ハンドルと前の車への注意はそのままに、ゆっくり止まる
                    }
                    bool bothDone = PlayerFinish >= 0f && OpponentFinish >= 0f;
                    float first = PlayerFinish >= 0f ? PlayerFinish : OpponentFinish;
                    bool timeUp = first >= 0f && HeatTime > first + BattleRules.DnfSeconds;
                    if (bothDone || timeUp) EndHeat();
                    break;

                case Phase.HeatResult:
                    pauseLeft -= dt;
                    if (pauseLeft <= 0f)
                    {
                        if (Heat == 0)
                        {
                            Heat = 1;
                            BeginHeat();
                        }
                        else FinishBattle();
                    }
                    break;
            }
        }

        void EndHeat()
        {
            Heats.Add(BattleRules.Judge(PlayerLeads, PlayerFinish, OpponentFinish));
            Lock(player, true, 0.35f);
            Lock(opponent, true, 0.35f);
            State = Phase.HeatResult;
            pauseLeft = heatPause;
        }

        void FinishBattle()
        {
            Total = BattleRules.Total(Heats);
            BattleOutcome outcome = BattleRules.Outcome(Total);
            Prize = BattleRules.Prize(Level, outcome);

            PlayerProfile profile = GameProfile.Current;
            // ストーリーの勝負は、フリー走行の記録（勝った回数・初勝利ボーナス）に入れない
            EventRecord record = storyMode ? new EventRecord() : profile.RecordFor(BattleRules.RecordId(def.id, Level));
            record.runs++;
            if (outcome == BattleOutcome.Win && !storyMode)
            {
                FirstWin = record.bestScore <= 0;
                record.bestScore = Mathf.Max(0, (int)record.bestScore) + 1; // 勝った回数
                record.bestRank = "S";
                if (FirstWin) Bonus = Mathf.RoundToInt(Prize * BattleRules.FirstWinBonus);
            }
            profile.Earn(Prize + Bonus);
            ProfileTireLink.Store(player, profile);
            GameProfile.Save();
            Outcome = outcome;
            State = Phase.Finished;
        }

        /// <summary>
        /// R で戻すときの置き場所: いまいる場所のコースの中心。ただし相手の車が近いときは、重ならないよう10m手前に置く。
        /// </summary>
        Pose SafePose(TrackProgress progress, VehicleController other)
        {
            float distance = progress.Distance;
            if (other != null && other.Body != null)
            {
                TrackProjection op = path.Project(other.Body.position, distance, 60f);
                if (Mathf.Abs(path.DeltaDistance(distance, op.distance)) < 8f) distance -= 10f;
            }
            TrackFrame f = path.Evaluate(distance);
            return new Pose(f.position + f.up * 0.3f, f.Rotation);
        }
    }
}
