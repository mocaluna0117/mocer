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
    ///   賭けのゼロヨン（2 章）: ゼロヨンのシーンを読み込み、StoryDrag を付ける（相手の車・腕・賭け金・台詞）
    ///   借りを返す（2 章）: 舞台のシーンで StoryRepayView を出す
    ///   サーキットの公式戦（3 章）: サーキットレースのシーンを読み込み、StoryRace を付ける（相手 5 台の車・腕・罰則・台詞）
    ///   公式のドリフト大会（3 章）: サーキット（湾岸）のシーンを読み込み、StoryContest を付ける（相手の点・1 周を 2 本・罰則・台詞）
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
        public StoryDrag Drag { get; private set; }
        public StoryRace Race { get; private set; }
        /// <summary>いま動いている公式のドリフト大会（3 章。無ければ null）。</summary>
        public StoryContest Contest { get; private set; }
        public StoryRepayView Repay { get; private set; }

        /// <summary>この章の台詞。</summary>
        public StoryScript Script { get; private set; }

        bool driveDone;
        bool loadingTitle;

        // ---- 会話の途中で Esc → タイトルへ（2026-12-11、ユーザーの依頼「試走のたびに会話を Tab で飛ばすのがめんどう」） ----
        /// <summary>1 回目の Esc のあと、2 回目を待つ秒数。この間にもう一度押すとタイトルへ戻る。</summary>
        public const float QuitConfirmSeconds = 3f;
        float quitPromptLeft;          // 「もう一度 Esc でタイトルへ」を出しておく残りの秒数（0 なら出していない）
        GameObject quitPrompt;         // その文字の欄（はじめて Esc を押したときに作る）

        /// <summary>「もう一度 Esc でタイトルへ」を出しているか（テスト用）。</summary>
        public bool QuitPromptVisible => quitPromptLeft > 0f;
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

        /// <summary>
        /// 会話・車選び・部品選び（走らない画面）で Esc（ゲームパッドは Start）を見る。
        /// 走る場面では一時停止メニュー（PauseMenu）が Esc を使うので、ここでは見ない。
        /// </summary>
        void Update()
        {
            if (aborted || loadingTitle) return;
            bool onStage = Conversation != null || Choice != null || Tune != null || Repay != null;
            if (!onStage)
            {
                HideQuitPrompt();
                return;
            }
            if (quitPromptLeft > 0f)
            {
                quitPromptLeft -= Time.unscaledDeltaTime;
                if (quitPromptLeft <= 0f) HideQuitPrompt();
            }
            var keys = UnityEngine.InputSystem.Keyboard.current;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            bool esc = (keys != null && keys.escapeKey.wasPressedThisFrame) || (pad != null && pad.startButton.wasPressedThisFrame);
            if (esc) PressQuit();
        }

        /// <summary>
        /// Esc を押したのと同じ（テストからも呼ぶ）。1 回目は「もう一度 Esc でタイトルへ」を出し、
        /// それが出ている間にもう一度押すとタイトルへ戻る。進みは出来事の最初でセーブしてあるので、
        /// 「続きから」で、いまの出来事（この会話など）の最初から始まる。
        /// </summary>
        public void PressQuit()
        {
            if (aborted || loadingTitle) return;
            if (quitPromptLeft > 0f)
            {
                HideQuitPrompt();
                GameProfile.Save(); // 部品選びの途中で買ったものも残す（進みはいまの出来事のまま）
                ToTitle();
                return;
            }
            ShowQuitPrompt();
        }

        void ShowQuitPrompt()
        {
            if (quitPrompt == null)
            {
                // 会話の画面（並び順 200）より手前に、画面の上の真ん中に小さな欄を出す
                RectTransform root = MenuKit.CreateCanvas(transform, "QuitPromptCanvas", 250, out _);
                quitPrompt = root.gameObject;
                RectTransform panel = MenuKit.Place(new GameObject("QuitPrompt", typeof(RectTransform)), root, 390, 12, 500, 44);
                var back = panel.gameObject.AddComponent<UnityEngine.UI.Image>();
                back.color = new Color(0.02f, 0.02f, 0.03f, 0.88f);
                back.raycastTarget = false; // クリックで会話を進めるのを邪魔しない
                UnityEngine.UI.Text text = MenuKit.Label(panel, 0, 0, 500, 44, 18, FontStyle.Bold, TextAnchor.MiddleCenter);
                text.text = "もう一度 Esc でタイトルへ（続きから、この場面の最初に戻れます）";
                text.color = StoryStyle.TextColor;
                text.raycastTarget = false;
            }
            quitPrompt.SetActive(true);
            quitPromptLeft = QuitConfirmSeconds;
        }

        void HideQuitPrompt()
        {
            quitPromptLeft = 0f;
            if (quitPrompt != null && quitPrompt.activeSelf) quitPrompt.SetActive(false);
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
                    case StepKind.Repay: yield return RunRepay(); break;
                    case StepKind.Drive:
                    case StepKind.Battle:
                    case StepKind.Drag:
                    case StepKind.Race:
                    case StepKind.Contest: yield return RunDrive(CurrentStep); break;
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
            Tune = StoryTuneView.Show(Script, CurrentStep != null ? CurrentStep.tuneParts : null);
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

        // ---- 借りを返す（2 章。賭けで稼いだお金で、鷲尾への借金を返す） ----------------

        IEnumerator RunRepay()
        {
            yield return EnsureStage();
            Repay = StoryRepayView.Show(Script);
            while (!Repay.Done && !aborted)
            {
                if (AutoSkipTalk) break; // テスト: 返さずに進む
                yield return null;
            }
            if (aborted) yield break;
            GameProfile.Save();
            Destroy(Repay.gameObject);
            Repay = null;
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
            Drag = null;
            Race = null;
            Contest = null;
            SceneManager.LoadScene(step.Scene);
            while (!driveDone && !aborted) yield return null;
            Drive = null;
            Battle = null;
            Drag = null;
            Race = null;
            Contest = null;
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
            if (CurrentStep != null && CurrentStep.kind == StepKind.Drag && scene.name == CurrentStep.Scene)
            {
                // 賭けのゼロヨン（やり直しで読み込み直したときも）→ 相手・賭け金・振り下ろす人を入れる（シーンの物の Start より前）
                var go = new GameObject("StoryDrag");
                SceneManager.MoveGameObjectToScene(go, scene);
                Drag = go.AddComponent<StoryDrag>();
                Drag.Setup(CurrentStep.drag, Script, this);
                if (AutoFinishDrive) driveDone = true;
                return;
            }
            if (CurrentStep != null && CurrentStep.kind == StepKind.Race && scene.name == CurrentStep.Scene)
            {
                // サーキットの公式戦（やり直しで読み込み直したときも）→ 相手 5 台・罰則・天気を入れる（シーンの物の Start より前）
                var go = new GameObject("StoryRace");
                SceneManager.MoveGameObjectToScene(go, scene);
                Race = go.AddComponent<StoryRace>();
                Race.Setup(CurrentStep.race, Script, this);
                if (AutoFinishDrive) driveDone = true;
                return;
            }
            if (CurrentStep != null && CurrentStep.kind == StepKind.Contest && scene.name == CurrentStep.Scene)
            {
                // 公式のドリフト大会（やり直しで読み込み直したときも）→ 相手の点・罰則・天気・1 周を入れる（シーンの物の Start より前）
                var go = new GameObject("StoryContest");
                SceneManager.MoveGameObjectToScene(go, scene);
                Contest = go.AddComponent<StoryContest>();
                Contest.Setup(CurrentStep.contest, Script, this);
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
