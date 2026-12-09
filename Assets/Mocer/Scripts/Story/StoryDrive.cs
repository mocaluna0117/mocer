using System.Collections.Generic;
using Mocer.AI;
using Mocer.Environment;
using Mocer.Hud;
using Mocer.Controls;
using Mocer.Race;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Mocer.Story
{
    /// <summary>
    /// ストーリーの走る出来事（StoryDirector が、走るシーンを読み込んだときに付ける）。
    ///   画面の下: 助手席の人（鷲尾）の短い台詞と、いまの目標・使うキー
    ///   序章 3（夜の駐車場 = テスト広場）: 60km/h まで加速 → 止まる → 後ろを滑らせて円を描く（合わせて 3 秒）
    ///   序章 4（夜の霧坂）: 走行ラインの色とブレーキの目安 → 終わり近くで後ろから来た車（御堂）に抜かれる → ゴール
    /// 天気はいつも夜。やり直しは一時停止メニューの「やり直す」（シーンを読み込み直して、この出来事の最初から）。
    /// </summary>
    public class StoryDrive : MonoBehaviour
    {
        /// <summary>いま動いている走る出来事（無ければ null）。</summary>
        public static StoryDrive Current { get; private set; }

        // ---- 駐車場の目標 ----
        public const float TargetSpeedKmh = 60f;
        public const float StopSpeedKmh = 3f;
        public const float DriftAngleDeg = 15f;   // これより大きく後ろが流れていれば、ドリフトしている
        public const float DriftMinSpeedKmh = 15f;
        public const float DriftSeconds = 3f;     // ドリフトの合計がこの秒数になったら終わり
        public const float DriftHintAfter = 40f;  // ドリフトの目標でこの秒数たったら、こつを言う

        // ---- 霧坂の台詞を出す場所（ゴールまでの割合） ----
        public const float BrakeLineAt = 0.2f;
        public const float DriftLineAt = 0.45f;
        public const float RivalAt = 0.60f; // 2026-12-09 に 0.70 → 0.60（ユーザーが速いと、最後まで追いつかなかった）

        /// <summary>後ろから来る車（御堂の車 Yogiri 280R。ユーザーの四面図 M1 から作った。2026-12-07 までは Oboro GT の暗い色で代わりにしていた）。</summary>
        public const string RivalCarId = MidoCar.CarId;

        DriveKind kind;
        StoryScript script;
        StoryDirector director;

        VehicleController car;
        PlayerDriverInput input;
        CourseSession session;
        TrackRuntime track;

        /// <summary>いまの段階（駐車場: 0 加速 1 止まる 2 ドリフト 3 おわり / 霧坂: 0 走る 1 ゴール）。テスト用。</summary>
        public int Phase { get; private set; }

        /// <summary>駐車場のドリフトの合計秒数。</summary>
        public float DriftTime { get; private set; }

        /// <summary>後ろから来た車（霧坂。出したあと）。</summary>
        public VehicleController Rival { get; private set; }

        /// <summary>後ろから来た車に抜かれたか。</summary>
        public bool Overtaken { get; private set; }

        float phaseTime;
        bool hintShown, brakeShown, driftShown, finished;
        float finishWait = -1f;
        float rivalDistance;

        // 画面の下の台詞と目標
        readonly Queue<StoryLine> lines = new Queue<StoryLine>();
        StoryLine showing;
        float lineLeft;
        RectTransform lineBox;
        Text lineName, lineText, goalText, keyText, progressText;
        string goal = "";

        // 画面の説明（@説明。チュートリアル）: 台詞の上の、色の違う欄に出す
        RectTransform guideBox;
        Text guideText;
        float guideLeft;

        /// <summary>いま画面に出している説明（@説明。出していなければ空）。テスト用。</summary>
        public string GuideText => guideBox != null && guideBox.gameObject.activeSelf ? guideText.text : "";

        /// <summary>出来事の種類と台詞を渡す（StoryDirector が呼ぶ）。</summary>
        public void Setup(DriveKind kind, StoryScript script, StoryDirector director)
        {
            this.kind = kind;
            this.script = script ?? new StoryScript();
            this.director = director;
        }

        void Awake() { Current = this; }

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        void Start()
        {
            input = FindAnyObjectByType<PlayerDriverInput>();
            car = input != null ? input.GetComponent<VehicleController>() : null;
            session = FindAnyObjectByType<CourseSession>();
            track = FindAnyObjectByType<TrackRuntime>();

            // 天気はいつも夜（序章は夜の話）
            WeatherSystem weather = FindAnyObjectByType<WeatherSystem>();
            if (weather != null) weather.SetWeather(WeatherPresets.Night, true);

            if (session != null) session.storyMode = true;
            TelemetryHUD hud = FindAnyObjectByType<TelemetryHUD>();
            if (hud != null)
            {
                // 画面の下に台詞を出すので、左下のタイヤの欄と操作説明を隠す
                hud.hideTirePanel = true;
                hud.showHelp = false;
            }

            BuildUI();
            if (kind == DriveKind.ParkingLot) Say("3_駐車場_はじめ");
            else Say("4_霧坂_はじめ");
        }

        // ---- 進み方 ----------------------------------------------------------

        void Update()
        {
            UpdateLines(Time.deltaTime);
            if (car == null || finished) return;
            phaseTime += Time.deltaTime;
            if (kind == DriveKind.ParkingLot) UpdateParkingLot();
            else UpdateKirisaka();

            // 最後の台詞を言い終えたら、次の出来事へ
            if (finishWait >= 0f && showing == null && lines.Count == 0)
            {
                finishWait += Time.deltaTime;
                if (finishWait > 1.2f)
                {
                    finished = true;
                    if (director != null) director.DriveFinished();
                }
            }
        }

        void UpdateParkingLot()
        {
            float speed = Mathf.Abs(car.SpeedKmh);
            switch (Phase)
            {
                case 0: // 60km/h まで加速
                    progressText.text = $"{speed:0} / {TargetSpeedKmh:0} km/h";
                    if (speed >= TargetSpeedKmh) NextPhase("3_駐車場_止まる");
                    break;
                case 1: // ブレーキで止まる
                    progressText.text = $"{speed:0} km/h";
                    if (speed < StopSpeedKmh) NextPhase("3_駐車場_ドリフト");
                    break;
                case 2: // 後ろを滑らせて円を描く
                    if (speed > DriftMinSpeedKmh && Mathf.Abs(SlipAngle()) > DriftAngleDeg) DriftTime += Time.deltaTime;
                    progressText.text = $"ドリフト {DriftTime:0.0} / {DriftSeconds:0} 秒";
                    if (!hintShown && phaseTime > DriftHintAfter && DriftTime < DriftSeconds * 0.5f)
                    {
                        hintShown = true;
                        Say("3_駐車場_ドリフトのこつ");
                    }
                    if (DriftTime >= DriftSeconds)
                    {
                        NextPhase("3_駐車場_おわり");
                        progressText.text = "";
                        finishWait = 0f;
                    }
                    break;
            }
        }

        void UpdateKirisaka()
        {
            if (session == null || session.Progress == null || session.RunLength <= 0f) return;
            float fraction = 1f - session.RemainingDistance / session.RunLength;
            progressText.text = Phase == 0 ? $"ゴールまで {session.RemainingDistance / 1000f:0.00} km" : "";

            if (Phase == 0)
            {
                if (!brakeShown && fraction >= BrakeLineAt) { brakeShown = true; Say("4_霧坂_ブレーキ"); }
                if (!driftShown && fraction >= DriftLineAt) { driftShown = true; Say("4_霧坂_ドリフト"); }
                if (Rival == null && fraction >= RivalAt) SpawnRival();
                if (Rival != null && !Overtaken) CheckOvertaken();
                if (session.Result != null)
                {
                    // ゴール: 止める
                    Phase = 1;
                    if (input != null) input.inputLocked = true;
                    Say("4_霧坂_おわり");
                    goal = "";
                    RefreshGoal();
                    finishWait = 0f;
                }
            }
        }

        void NextPhase(string section)
        {
            Phase++;
            phaseTime = 0f;
            Say(section);
        }

        /// <summary>車の向きと進む向きのずれ [度]（後ろが流れているほど大きい）。</summary>
        float SlipAngle()
        {
            if (car.Body == null) return 0f;
            Vector3 local = car.transform.InverseTransformDirection(car.Body.linearVelocity);
            float speed = new Vector2(local.x, local.z).magnitude;
            return speed > 2f ? Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg : 0f;
        }

        // ---- 霧坂: 後ろから来る車 ----------------------------------------------

        /// <summary>プレイヤーの 55m 後ろに、走っている状態で相手の車を出す。</summary>
        void SpawnRival()
        {
            if (track == null || track.Path == null) return;
            TrackPath path = track.Path;
            float playerDistance = session.Progress.Distance;
            // 30m 後ろ（55m では、ユーザーが速く走ると最後まで追いつかなかった。2026-12-09）
            float d = Mathf.Max(0f, playerDistance - 30f);
            TrackFrame f = path.Evaluate(d);

            CarSpec spec = StoryChapters.Mido1.BuildCar(); // 1 章と同じ、仕上げた Yogiri 280R
            CarLook look = MidoCar.Look(Mocer.Save.GameProfile.Current.story.chapter);
            Rival = CarFactory.Create(spec, true, null, look);
            Rival.gameObject.name = "Rival_御堂（Yogiri 280R）";
            SceneManager.MoveGameObjectToScene(Rival.gameObject, gameObject.scene);
            Rival.Teleport(f.position + f.up * 0.05f, f.Rotation);
            float speed = Mathf.Clamp(Mathf.Abs(car.SpeedKmh) + 30f, 70f, 140f);
            LaunchAt(Rival, f.forward, speed);

            var ai = Rival.gameObject.AddComponent<AIDriver>();
            ai.track = track;
            ai.skill = StoryChapters.Mido1.Skill();
            ai.skill.passWhenSlowerThan = 0.99f; // 少しでも速ければ抜いていく（2026-12-09 まで、ユーザーの試走で「全く抜かれる気配がない」） // 1 章と同じ腕（とても速い。2026-12-08 までは走り屋で、ユーザーの試走では抜いていかなかった）
            ai.Initialize();
            ai.ResetProgress(d);
            rivalDistance = d;
            Say("4_霧坂_後ろから");
        }

        /// <summary>車をいきなり、その速さで走っている状態にする（車輪とエンジンの回転も合わせる）。</summary>
        public static void LaunchAt(VehicleController v, Vector3 forward, float speedKmh)
        {
            float speed = speedKmh / 3.6f;
            v.Body.linearVelocity = forward * speed;
            foreach (WheelState w in v.Wheels) w.omega = speed / w.radius;
            // 回転数がレッドゾーンの 8 割に収まる、いちばん低いギア
            float wheelRpm = speed / v.Wheels[2].radius * 60f / (2f * Mathf.PI);
            float limit = v.spec.engine.redlineRpm * 0.8f;
            int gear = 1;
            for (int g = 1; g <= v.Powertrain.GearCount; g++)
            {
                gear = g;
                if (wheelRpm * v.Powertrain.TotalRatio(g) <= limit) break;
            }
            v.Powertrain.SetGearImmediate(gear);
            v.Powertrain.SetEngineRpm(wheelRpm * v.Powertrain.TotalRatio(gear));
        }

        void CheckOvertaken()
        {
            if (Rival.Body == null) return;
            rivalDistance = track.Path.Project(Rival.Body.position, rivalDistance, 80f).distance;
            if (rivalDistance > session.Progress.Distance + 6f)
            {
                Overtaken = true;
                Say("4_霧坂_抜かれた");
            }
        }

        /// <summary>この出来事を最初からやり直す（シーンを読み込み直す。一時停止メニューの「やり直す」）。</summary>
        public void Restart()
        {
            if (input != null) input.inputLocked = false;
            SceneManager.LoadScene(gameObject.scene.name);
        }

        // ---- 画面の下の台詞と目標 ----------------------------------------------------

        /// <summary>台詞のファイルの場面を、画面の下に順に出す。目標（@目標）があれば入れ替える。</summary>
        void Say(string section)
        {
            StorySection s = script.Get(section);
            if (s == null)
            {
                Debug.LogWarning($"[Story] 台詞の場面「{section}」がありません");
                return;
            }
            if (!string.IsNullOrEmpty(s.goal))
            {
                goal = s.goal;
                RefreshGoal();
            }
            if (!string.IsNullOrEmpty(s.guide)) ShowGuide(s.guide);
            foreach (StoryLine l in s.lines) lines.Enqueue(l);
        }

        /// <summary>
        /// 画面の説明（@説明）を出す。台詞とは別に、台詞より長く出しておく（走りながら読むので）:
        /// 1 文字 0.15 秒、短くても 8 秒。
        /// </summary>
        void ShowGuide(string text)
        {
            guideText.text = text;
            guideLeft = Mathf.Max(8f, text.Length * 0.15f);
            // 文の長さに合わせて、欄の高さを決める（見出しの行 + 文）
            float height = 34f + Mathf.Ceil(guideText.preferredHeight);
            guideBox.sizeDelta = new Vector2(guideBox.sizeDelta.x, height);
            guideBox.gameObject.SetActive(true);
        }

        void UpdateGuide(float dt)
        {
            if (guideBox == null || !guideBox.gameObject.activeSelf) return;
            guideLeft -= dt;
            if (guideLeft <= 0f) guideBox.gameObject.SetActive(false);
        }

        void UpdateLines(float dt)
        {
            UpdateGuide(dt);
            if (showing != null)
            {
                lineLeft -= dt;
                if (lineLeft > 0f) return;
                showing = null;
            }
            if (lines.Count == 0)
            {
                lineBox.gameObject.SetActive(false);
                return;
            }
            showing = lines.Dequeue();
            // 読む時間: 1 文字 0.11 秒、短くても 2.5 秒
            lineLeft = Mathf.Max(2.5f, showing.text.Length * 0.11f);
            lineBox.gameObject.SetActive(true);
            lineName.text = showing.IsNarration ? "" : showing.speaker;
            lineText.text = showing.text;
        }

        void RefreshGoal()
        {
            goalText.text = string.IsNullOrEmpty(goal) ? "" : "目標  " + goal;
            keyText.text = KeyHint();
        }

        /// <summary>いまの目標に使うキー（キー配置に合わせる）。</summary>
        string KeyHint()
        {
            if (string.IsNullOrEmpty(goal)) return "";
            KeyboardLayout k = input != null ? input.Layout : KeyboardLayouts.Default;
            string steer = KeyboardLayout.DescribePair(k.steerLeft, k.steerRight);
            string throttle = KeyboardLayout.Describe(k.throttle);
            string brake = KeyboardLayout.Describe(k.brake);
            string hand = KeyboardLayout.Describe(k.handbrake);
            if (kind == DriveKind.ParkingLot)
            {
                switch (Phase)
                {
                    case 0: return $"アクセル {throttle} / RT    ハンドル {steer} / 左スティック";
                    case 1: return $"ブレーキ {brake} / LT";
                    default: return $"ハンドル {steer}    アクセル {throttle}    サイドブレーキ {hand} / A";
                }
            }
            return $"ブレーキ {brake} / LT    サイドブレーキ {hand} / A    R でコースに戻る    Esc で一時停止";
        }

        void BuildUI()
        {
            RectTransform root = MenuKit.CreateCanvas(transform, "StoryDriveCanvas", 150, out _);

            // 目標（画面の下の真ん中）
            RectTransform goalBox = Bottom(root, "Goal", 0f, 14f, 760f, 62f);
            goalBox.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.025f, 0.035f, 0.72f);
            goalText = MenuKit.Label(goalBox, 18, 6, 520, 28, 18, FontStyle.Bold);
            goalText.color = StoryStyle.Accent;
            progressText = MenuKit.Label(goalBox, 520, 6, 222, 28, 17, FontStyle.Bold, TextAnchor.MiddleRight);
            progressText.color = StoryStyle.TextColor;
            keyText = MenuKit.Label(goalBox, 18, 34, 724, 22, 13);
            keyText.color = StoryStyle.SubColor;

            // 助手席の人の台詞（目標の上）
            lineBox = Bottom(root, "Line", 0f, 84f, 760f, 74f);
            lineBox.gameObject.AddComponent<Image>().color = StoryStyle.PanelColor;
            RectTransform edge = MenuKit.Place(new GameObject("Edge", typeof(RectTransform)), lineBox, 0, 0, 4, 74);
            edge.gameObject.AddComponent<Image>().color = StoryStyle.Accent;
            lineName = MenuKit.Label(lineBox, 20, 6, 300, 24, 16, FontStyle.Bold);
            lineName.color = StoryStyle.Accent;
            lineText = MenuKit.Label(lineBox, 20, 30, 724, 40, 19);
            lineText.color = StoryStyle.TextColor;
            lineText.alignment = TextAnchor.UpperLeft;
            lineBox.gameObject.SetActive(false);

            // 画面の説明（台詞の上）。人物の台詞と見分けやすいよう、見出し「ガイド」と青い縁にする
            guideBox = Bottom(root, "Guide", 0f, 168f, 760f, 70f);
            guideBox.gameObject.AddComponent<Image>().color = new Color(0.03f, 0.06f, 0.10f, 0.82f);
            RectTransform guideEdge = MenuKit.Place(new GameObject("Edge", typeof(RectTransform)), guideBox, 0, 0, 4, 400);
            guideEdge.anchorMin = new Vector2(0f, 0f); // 縁は欄の高さいっぱいに伸ばす
            guideEdge.anchorMax = new Vector2(0f, 1f);
            guideEdge.offsetMin = new Vector2(0f, 0f);
            guideEdge.offsetMax = new Vector2(4f, 0f);
            guideEdge.gameObject.AddComponent<Image>().color = GuideColor;
            Text guideTitle = MenuKit.Label(guideBox, 20, 6, 300, 22, 14, FontStyle.Bold);
            guideTitle.text = "ガイド";
            guideTitle.color = GuideColor;
            guideText = MenuKit.Label(guideBox, 20, 30, 724, 40, 16);
            guideText.color = StoryStyle.TextColor;
            guideText.alignment = TextAnchor.UpperLeft;
            guideText.horizontalOverflow = HorizontalWrapMode.Wrap;
            guideText.verticalOverflow = VerticalWrapMode.Overflow;
            guideBox.gameObject.SetActive(false);
            RefreshGoal();
        }

        /// <summary>画面の説明（ガイド）の色（人物の台詞の色と見分けやすい青）。</summary>
        static readonly Color GuideColor = new Color(0.45f, 0.75f, 1f);

        /// <summary>画面の下の真ん中を基準に置く（横長・縦長の画面でも真ん中にそろう）。y は下からの高さ。</summary>
        static RectTransform Bottom(RectTransform parent, string name, float x, float y, float width, float height)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }
    }

    /// <summary>
    /// 御堂 怜の車（Yogiri 280R）の、章ごとの見た目。
    /// ユーザー: エアロは「物語が進むにつれ、性能が良さそうなやつに変わっていく感じにしたい」（2026-12-07）。
    /// 章ごとに、リアウイングの段階（CarLook.wing）・GT ウイングの形・フルエアロの部品を出すかを、ここで決める。
    /// いまは序章だけ: ユーザーの図のとおりの姿（描いたスポイラー = 段階 1 + カナード・スプリッター・サイドスカート）。
    /// あとの章の姿はユーザーと決める（docs/car-looks.md の「Yogiri 280R」）。見た目だけで、走りは変わらない。
    /// </summary>
    public static class MidoCar
    {
        public const string CarId = "yogiri";

        /// <summary>その章で、御堂の車をどう見せるか（色はいまは暗い色。ユーザーが決めたら替える）。</summary>
        public static CarLook Look(int chapter)
        {
            return new CarLook
            {
                paint = new Color(0.16f, 0.17f, 0.19f),
                rim = new Color(0.1f, 0.1f, 0.11f),
                wing = 1,             // 描いたスポイラー
                forceFullAero = true, // 描いたカナード・スプリッター・サイドスカート
            };
        }
    }
}
