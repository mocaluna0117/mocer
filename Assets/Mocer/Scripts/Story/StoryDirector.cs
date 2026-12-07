using System.Collections;
using Mocer.Core;
using Mocer.Hud;
using Mocer.Save;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mocer.Story
{
    /// <summary>
    /// ストーリーの進め役。章の出来事（StoryChapters）を順に行う。シーンをまたいで残る（DontDestroyOnLoad）。
    ///   会話・車選び: 何も無い「舞台」のシーンをその場で作り、会話の画面（ConversationView）や車選びの画面（CarChoiceView）を出す
    ///   走る: テスト広場や峠のシーンを読み込み、StoryDrive を付ける（目標と、助手席の人の台詞）
    ///   峠バトル: 峠バトルのシーンを読み込み、StoryBattle を付ける（相手の車・腕・天気・台詞）
    ///   章を終えたら、次の章があればそのまま続ける（章の名前を出して、次の章の最初から）
    /// 進みは出来事の最初でセーブする。途中でタイトルへ戻ったら、次はその出来事の最初から。
    /// </summary>
    public class StoryDirector : MonoBehaviour
    {
        /// <summary>いま動いている進め役（ストーリーの途中でなければ null）。</summary>
        public static StoryDirector Current { get; private set; }

        /// <summary>ストーリーの途中か（一時停止メニューのガレージへ、などを隠すため）。</summary>
        public static bool Active => Current != null;

        // ---- テスト用（ふだんは使わない） ----
        /// <summary>会話をすぐに飛ばす。</summary>
        public static bool AutoSkipTalk;
        /// <summary>走る出来事を、シーンを読み込んだらすぐに終えたことにする。</summary>
        public static bool AutoFinishDrive;
        /// <summary>車選びで、この車を自動で選ぶ（null なら自分で選ぶ）。</summary>
        public static string AutoChooseCar;

        /// <summary>いまの出来事（テスト用）。</summary>
        public StoryStep CurrentStep { get; private set; }
        public ConversationView Conversation { get; private set; }
        public CarChoiceView Choice { get; private set; }
        public StoryTuneView Tune { get; private set; }
        public StoryDrive Drive { get; private set; }
        public StoryBattle Battle { get; private set; }

        /// <summary>この章の台詞。</summary>
        public StoryScript Script { get; private set; }

        bool driveDone;
        bool loadingTitle;
        bool aborted;
        Scene stage;
        int stageCount;

        /// <summary>ストーリーを始める（続きから）。セーブの story.step の出来事から始まる。</summary>
        public static StoryDirector Begin()
        {
            if (Current != null) return Current;
            var go = new GameObject("StoryDirector");
            DontDestroyOnLoad(go);
            Current = go.AddComponent<StoryDirector>();
            return Current;
        }

        void OnEnable() { SceneManager.sceneLoaded += OnSceneLoaded; }

        void OnDisable() { SceneManager.sceneLoaded -= OnSceneLoaded; }

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        void Start()
        {
            StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            StoryState s = GameProfile.Current.story;
            // 前の章を終えたところでやめていたら（古いセーブ）、次の章へ
            StoryChapters.AdvanceChapter(s);
            while (true)
            {
                yield return RunChapter(s);
                if (aborted) yield break;
                if (!StoryChapters.AdvanceChapter(s)) break; // 次の章がまだ無い
            }

            // 作ってある章を終えた → タイトルへ
            GameProfile.Save();
            ToTitle();
        }

        /// <summary>いまの章の出来事を、セーブの step から最後まで行う。</summary>
        IEnumerator RunChapter(StoryState s)
        {
            StoryStep[] steps = StoryChapters.Steps(s.chapter);
            Script = StoryScript.Load(StoryChapters.ScriptName(s.chapter));

            while (s.step < steps.Length)
            {
                // 出来事の最初でセーブする（途中でやめたら、次はこの出来事の最初から）
                GameProfile.Save();
                CurrentStep = steps[s.step];
                string title = s.step == 0 ? StoryChapters.ChapterTitle(s.chapter) : null;
                switch (CurrentStep.kind)
                {
                    case StepKind.Talk: yield return RunTalk(CurrentStep.SectionFor(s.lastWon), title); break;
                    case StepKind.Tune: yield return RunTune(); break;
                    case StepKind.Drive:
                    case StepKind.Battle: yield return RunDrive(CurrentStep); break;
                    case StepKind.ChooseCar: yield return RunChooseCar(); break;
                }
                if (aborted) yield break;
                s.step++;
            }
        }

        // ---- 会話 ------------------------------------------------------------

        IEnumerator RunTalk(string section, string chapterTitle)
        {
            yield return EnsureStage();
            StorySection sec = Script.Get(section);
            if (sec == null) Debug.LogWarning($"[Story] 台詞の場面「{section}」がありません");
            Conversation = ConversationView.Show(sec, chapterTitle);
            while (!Conversation.Done && !aborted)
            {
                if (AutoSkipTalk) Conversation.SkipAll();
                yield return null;
            }
            if (Conversation != null) Destroy(Conversation.gameObject);
            Conversation = null;
        }

        // ---- 車を仕上げる（鷲尾の工場の中古部品） -------------------------------

        IEnumerator RunTune()
        {
            yield return EnsureStage();
            Tune = StoryTuneView.Show(Script);
            while (!Tune.Done && !aborted)
            {
                if (AutoSkipTalk) break; // テスト: 何も買わずに進む
                yield return null;
            }
            if (aborted) yield break;
            GameProfile.Save();
            Destroy(Tune.gameObject);
            Tune = null;
        }

        // ---- 車選び ----------------------------------------------------------

        IEnumerator RunChooseCar()
        {
            if (GameProfile.Current.HasCar) yield break; // もう選んである（選んだあとにやめて、続きから始めたとき）
            yield return EnsureStage();
            Choice = CarChoiceView.Show(Script);
            while (Choice.Chosen == null && !aborted)
            {
                if (AutoChooseCar != null) Choice.Choose(AutoChooseCar);
                yield return null;
            }
            if (aborted) yield break;
            if (!StoryLogic.ChooseCar(GameProfile.Current, Choice.Chosen))
                Debug.LogWarning($"[Story] 車「{Choice.Chosen}」を選べませんでした");
            GameProfile.Save();
            Destroy(Choice.gameObject);
            Choice = null;
        }

        // ---- 走る ------------------------------------------------------------

        IEnumerator RunDrive(StoryStep step)
        {
            if (!Application.CanStreamedLevelBeLoaded(step.Scene))
            {
                // シーンが無い（ユーザーがまだ作っていない）ときは、走る出来事を飛ばす
                GameMessages.Post($"「{step.Scene}」のシーンがありません（メニューの「すべてのシーンを作成」で作れます）。走る場面を飛ばします", new Color(1f, 0.5f, 0.4f));
                yield break;
            }
            driveDone = false;
            Drive = null;
            Battle = null;
            SceneManager.LoadScene(step.Scene);
            while (!driveDone && !aborted) yield return null;
            Drive = null;
            Battle = null;
        }

        /// <summary>走る出来事の目標を、すべてこなした（StoryDrive が呼ぶ）。</summary>
        public void DriveFinished()
        {
            driveDone = true;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            // ストーリーの途中でタイトル（やガレージ）へ行った → ストーリーを終える（進みはセーブ済み）
            if (scene.name == "Title" || scene.name == "Garage")
            {
                if (!loadingTitle) Abort();
                return;
            }
            // 走るシーン（やり直しで読み込み直したときも）→ 目標と台詞を付ける
            if (CurrentStep != null && CurrentStep.kind == StepKind.Battle && scene.name == CurrentStep.Scene)
            {
                // 峠バトル（やり直しで読み込み直したときも）→ 相手と決まりを入れる（シーンの物の Start より前）
                var go = new GameObject("StoryBattle");
                SceneManager.MoveGameObjectToScene(go, scene);
                Battle = go.AddComponent<StoryBattle>();
                Battle.Setup(CurrentStep.battle, Script, this);
                if (AutoFinishDrive) driveDone = true;
                return;
            }
            if (CurrentStep != null && CurrentStep.kind == StepKind.Drive && scene.name == CurrentStep.Scene)
            {
                var go = new GameObject("StoryDrive");
                SceneManager.MoveGameObjectToScene(go, scene);
                Drive = go.AddComponent<StoryDrive>();
                Drive.Setup(CurrentStep.drive, Script, this);
                if (AutoFinishDrive) driveDone = true;
            }
        }

        /// <summary>ストーリーを途中で終える（進みはセーブ済み。次は「続きから」でこの出来事の最初から）。</summary>
        public void Abort()
        {
            if (aborted) return;
            aborted = true;
            StopAllCoroutines();
            Destroy(gameObject);
        }

        void ToTitle()
        {
            loadingTitle = true;
            GamePause.Set(false);
            if (Application.CanStreamedLevelBeLoaded("Title")) SceneManager.LoadScene("Title");
            Destroy(gameObject);
        }

        // ---- 舞台（会話と車選びのための、何も無いシーン） -----------------------------

        /// <summary>
        /// 会話と車選びの舞台のシーンを用意する。いまのシーン（タイトルや峠）を閉じて、カメラとライトだけの新しいシーンにする。
        /// シーンのファイルは作らない（その場で作る）ので、シーンを作り直さなくても動く。
        /// </summary>
        IEnumerator EnsureStage()
        {
            if (stage.IsValid() && stage.isLoaded && SceneManager.GetActiveScene() == stage) yield break;
            GamePause.Set(false);
            Scene old = SceneManager.GetActiveScene();
            stage = SceneManager.CreateScene($"StoryStage{++stageCount}");
            SceneManager.SetActiveScene(stage);
            if (old.IsValid() && old.isLoaded && old != stage)
            {
                AsyncOperation unload = SceneManager.UnloadSceneAsync(old);
                while (unload != null && !unload.isDone) yield return null;
            }

            // カメラ（車選びで車を写す）とライト
            var camGo = new GameObject("StoryCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = StoryStyle.BackTop;
            cam.transform.SetPositionAndRotation(new Vector3(0f, 1.25f, -6.2f), Quaternion.Euler(8f, 0f, 0f));
            cam.fieldOfView = 40f;
            camGo.tag = "MainCamera";
            camGo.AddComponent<AudioListener>();
            var lightGo = new GameObject("StoryLight");
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.color = new Color(1f, 0.9f, 0.8f);
            lightGo.transform.rotation = Quaternion.Euler(35f, -30f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.32f, 0.33f, 0.38f);
            RenderSettings.fog = false;
            MenuKit.EnsureEventSystem();
        }
    }
}
