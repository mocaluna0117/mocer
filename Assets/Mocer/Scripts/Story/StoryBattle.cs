using System.Collections.Generic;
using Mocer.Environment;
using Mocer.Hud;
using Mocer.Race;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.UI;

namespace Mocer.Story
{
    /// <summary>
    /// ストーリーの峠バトル（1 章。StoryDirector が、TougeBattle のシーンを読み込んだときに付ける）。
    ///   - 相手の車（StoryBattleSpec.carId）と腕を入れる。速さは車と腕だけで出す（物理は変えない）
    ///   - 天気は夜（雨の勝負は夜の雨）
    ///   - タイヤ: ふつうは、はじめに鷲尾が新品に替える。「減ったタイヤで負ける場面」は、決めた減り方にする
    ///   - 画面の下に、相手の短い台詞（台詞のファイルの &lt;頭&gt;_はじめ・_2本目・_勝ち・_負け）。
    ///     1 本目は透が先行、2 本目は相手が先行（TougeBattle の決まり）なので、_はじめ は透が前を走る前提で書く
    ///   - 終わったら: 勝ったら次へ。負けたら、勝たないと進めない勝負は Enter でもう一度、話の上で負ける勝負はそのまま次へ
    /// </summary>
    public class StoryBattle : MonoBehaviour
    {
        /// <summary>いま動いているストーリーの峠バトル（無ければ null）。</summary>
        public static StoryBattle Current { get; private set; }

        /// <summary>結果が出てから次へ進むまで、少なくとも待つ秒数（結果の欄を読む時間）。</summary>
        public const float AfterResultSeconds = 5f;

        StoryBattleSpec spec;
        StoryScript script;
        StoryDirector director;
        TougeBattle battle;
        BattleHUD hud;

        /// <summary>相手の腕・車を入れた峠バトル（テスト用）。</summary>
        public TougeBattle Battle => battle;

        /// <summary>この勝負の決まり（テスト用）。</summary>
        public StoryBattleSpec Spec => spec;

        /// <summary>結果が出て、次へ進むのを待っているか。</summary>
        public bool Leaving { get; private set; }

        BattleOutcome? shownOutcome;
        int shownHeat;
        float afterResult;
        bool finished;

        // 画面の下の台詞
        readonly Queue<StoryLine> lines = new Queue<StoryLine>();
        StoryLine showing;
        float lineLeft;
        RectTransform lineBox;
        Text lineName, lineText;

        /// <summary>勝負の決まりと台詞を渡す（StoryDirector が、シーンを読み込んだすぐあと＝ほかの物の Start より前に呼ぶ）。</summary>
        public void Setup(StoryBattleSpec spec, StoryScript script, StoryDirector director)
        {
            Current = this;
            this.spec = spec;
            this.script = script ?? new StoryScript();
            this.director = director;
            battle = FindAnyObjectByType<TougeBattle>();
            hud = FindAnyObjectByType<BattleHUD>();
            if (battle == null)
            {
                Debug.LogWarning("[Story] 峠バトルのシーンに TougeBattle がありません");
                return;
            }

            // 相手の腕と賞金。Tab で強さを変えられないようにする（TougeBattle.Start より前に入れる）
            battle.storyMode = true;
            battle.storySkill = spec.Skill();
            battle.storyPrizeLevel = spec.prizeLevel;
            battle.Began += OnBattleBegan;

            // 相手の車を、決めた車に作り直す（シーンに置いてあるのは Kaze 200T）
            VehicleController opponent = battle.opponent;
            if (opponent != null && !string.IsNullOrEmpty(spec.carId))
            {
                CarSpec carSpec = spec.BuildCar();
                if (carSpec != null)
                {
                    opponent.spec = carSpec;
                    opponent.Setup();
                    if (CarFactory.HasVisuals(opponent)) CarFactory.RebuildBody(opponent, LookFor(spec));
                    opponent.gameObject.name = $"Rival_{spec.opponent}（{CarCatalog.Find(spec.carId).name}）";
                }
            }

            // 天気: 夜。雨の勝負は夜の雨（天気のキーでは変えられないようにする）
            WeatherSystem weather = FindAnyObjectByType<WeatherSystem>();
            if (weather != null)
            {
                weather.allowKeyControl = false;
                if (spec.rain)
                {
                    weather.presets.Add(NightRain());
                    weather.SetWeather(weather.presets.Count - 1, true);
                }
                else weather.SetWeather(WeatherPresets.Night, true);
            }
        }

        /// <summary>夜の雨（決まった天気の一覧には無いので、この勝負のときだけ足す）。</summary>
        public static WeatherSettings NightRain() => new WeatherSettings
        {
            name = "夜の雨", rain = 0.8f, cloudCover = 1f, fogDensity = 0.006f, timeOfDay = 22f, ambientTemperature = 12f, dampness = 0f
        };

        /// <summary>相手の車の見た目。御堂は章ごとの Yogiri 280R の姿、ほかの人はその車の初めの色。</summary>
        static CarLook LookFor(StoryBattleSpec spec)
        {
            if (spec.carId == MidoCar.CarId) return MidoCar.Look(Mocer.Save.GameProfile.Current.story.chapter);
            return new CarLook();
        }

        void OnDestroy()
        {
            if (battle != null) battle.Began -= OnBattleBegan;
            if (Current == this) Current = null;
        }

        void Start()
        {
            TelemetryHUD tele = FindAnyObjectByType<TelemetryHUD>();
            if (tele != null)
            {
                // 画面の下に台詞を出すので、左下のタイヤの欄と操作説明を隠す
                tele.hideTirePanel = true;
                tele.showHelp = false;
            }
            BuildUI();
            Say(spec.lines + "_はじめ");
            // BeginBattle は TougeBattle.Start で呼ばれる。ここより先に呼ばれていても、タイヤを合わせ直す
            OnBattleBegan();
        }

        /// <summary>バトルを最初から始めたとき（やり直しも）: タイヤを決まりの状態にし、結果の表示を消す。</summary>
        void OnBattleBegan()
        {
            if (battle == null || battle.player == null || battle.player.tires == null) return;
            VehicleController player = battle.player;
            if (spec.playerWear > 0f)
            {
                // 何本も走ったあとの、減ったタイヤ（話のために、決めた減り方にする）
                for (int i = 0; i < 4; i++)
                    player.tires[i] = new TireState { wear = spec.playerWear, temperature = player.startTireTemperature };
            }
            else player.FitNewTires(); // 鷲尾が新品に替えてくれた
            shownOutcome = null;
            shownHeat = 0;
            afterResult = 0f;
            Leaving = false;
            if (hud != null) hud.StoryResultHint = "";
            ApplyHeatSkill();
        }

        /// <summary>抜きにいく目安を、いまの 1 本に合わせる（後追いで「見る」相手は、1 本目は大きく遅れたときだけ抜く）。</summary>
        void ApplyHeatSkill()
        {
            if (battle == null || battle.Skill == null) return;
            float normal = spec.Skill().passWhenSlowerThan;
            // 0.5: プレイヤーが出したい速さの半分より遅い（スピン・止まった）ときだけ抜く
            battle.Skill.passWhenSlowerThan = spec.watchWhenChasing && battle.PlayerLeads ? 0.5f : normal;
        }

        void Update()
        {
            UpdateLines(Time.deltaTime);
            if (battle == null || finished) return;

            // 2 本目（相手が先行）が始まったら、2 本目の台詞（<頭>_2本目。無ければ出さない）
            if (battle.Heat != shownHeat)
            {
                shownHeat = battle.Heat;
                ApplyHeatSkill();
                if (shownHeat == 1 && script.Get(spec.lines + "_2本目") != null) Say(spec.lines + "_2本目");
            }

            if (battle.Outcome.HasValue && shownOutcome == null)
            {
                shownOutcome = battle.Outcome.Value;
                bool won = shownOutcome == BattleOutcome.Win;
                // 次の会話を分けるために覚えておく（話の上で負ける勝負に勝ったとき）
                Mocer.Save.GameProfile.Current.story.lastWon = won;
                Mocer.Save.GameProfile.Save();
                Say(spec.lines + (won ? "_勝ち" : "_負け"));
                Leaving = won || !spec.mustWin;
                if (hud != null)
                    hud.StoryResultHint = Leaving ? "まもなく次へ進みます" : "勝つと先へ進めます。Enter でもう一度";
            }

            if (Leaving)
            {
                afterResult += Time.deltaTime;
                if (afterResult >= AfterResultSeconds && showing == null && lines.Count == 0)
                {
                    finished = true;
                    if (director != null) director.DriveFinished();
                }
            }
        }

        // ---- 画面の下の台詞（StoryDrive と同じ見た目） ----------------------------------

        void Say(string section)
        {
            StorySection s = script.Get(section);
            if (s == null)
            {
                Debug.LogWarning($"[Story] 台詞の場面「{section}」がありません");
                return;
            }
            foreach (StoryLine l in s.lines) lines.Enqueue(l);
        }

        /// <summary>いま画面の下に出している台詞（テスト用。無ければ null）。</summary>
        public StoryLine Showing => showing;

        void UpdateLines(float dt)
        {
            if (lineBox == null) return;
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
            lineLeft = Mathf.Max(2.5f, showing.text.Length * 0.11f); // 1 文字 0.11 秒、短くても 2.5 秒
            lineBox.gameObject.SetActive(true);
            lineName.text = showing.IsNarration ? "" : showing.speaker;
            lineText.text = showing.text;
        }

        void BuildUI()
        {
            RectTransform root = MenuKit.CreateCanvas(transform, "StoryBattleCanvas", 150, out _);
            var go = new GameObject("Line", typeof(RectTransform)) { layer = 5 };
            lineBox = (RectTransform)go.transform;
            lineBox.SetParent(root, false);
            lineBox.anchorMin = lineBox.anchorMax = lineBox.pivot = new Vector2(0.5f, 0f);
            lineBox.anchoredPosition = new Vector2(0f, 24f);
            lineBox.sizeDelta = new Vector2(760f, 74f);
            go.AddComponent<Image>().color = StoryStyle.PanelColor;
            RectTransform edge = MenuKit.Place(new GameObject("Edge", typeof(RectTransform)), lineBox, 0, 0, 4, 74);
            edge.gameObject.AddComponent<Image>().color = StoryStyle.Accent;
            lineName = MenuKit.Label(lineBox, 20, 6, 300, 24, 16, FontStyle.Bold);
            lineName.color = StoryStyle.Accent;
            lineText = MenuKit.Label(lineBox, 20, 30, 724, 40, 19);
            lineText.color = StoryStyle.TextColor;
            lineText.alignment = TextAnchor.UpperLeft;
            lineBox.gameObject.SetActive(false);
        }
    }
}
