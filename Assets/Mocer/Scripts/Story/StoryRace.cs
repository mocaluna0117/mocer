using System.Collections.Generic;
using Mocer.AI;
using Mocer.Environment;
using Mocer.Hud;
using Mocer.Race;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Story
{
    /// <summary>
    /// ストーリーのサーキットレース（3 章「表の扉」の湾岸サーキットの公式戦。StoryDirector が、CircuitRace のシーンを読み込んだときに付ける）。
    ///   - 相手 5 台の名前・車・腕（StoryRaceSpec.rivals）を入れる。速さは車と腕だけで出す（物理は変えない。7 節の決まり）
    ///   - 表の勝負なので、コースアウトは罰則（TrackLimits。4 輪とも白線の外で速さを保ったら +3 秒）。天気は昼（変えられない）
    ///   - タイヤ: はじめに新品にする（チームが用意する）。3 周の間の減り方は、走り方しだい
    ///   - 画面の下に、無線の短い台詞（台詞のファイルの &lt;頭&gt;_はじめ・_最終周・_罰則・_勝ち・_負け）
    ///   - 終わったら: 決めた順位までにゴールしたら次へ。届かなければ Enter でもう一度
    /// </summary>
    public class StoryRace : MonoBehaviour
    {
        /// <summary>いま動いているストーリーのサーキットレース（無ければ null）。</summary>
        public static StoryRace Current { get; private set; }

        /// <summary>結果が出てから次へ進むまで、少なくとも待つ秒数（結果の欄を読む時間）。</summary>
        public const float AfterResultSeconds = 6f;

        StoryRaceSpec spec;
        StoryScript script;
        StoryDirector director;
        CircuitRace race;
        RaceHUD hud;
        TelemetryHUD tele;

        /// <summary>相手の腕・車を入れたサーキットレース（テスト用）。</summary>
        public CircuitRace Race => race;
        /// <summary>このレースの決まり（テスト用）。</summary>
        public StoryRaceSpec Spec => spec;
        /// <summary>結果が出て、次へ進むのを待っているか。</summary>
        public bool Leaving { get; private set; }
        /// <summary>結果が出たか（このレースで）。</summary>
        public bool ResultShown { get; private set; }
        /// <summary>このレースで、罰則の無線（_罰則）を出したか（テスト用）。</summary>
        public bool SaidPenaltyLine => saidPenalty;

        float afterResult;
        bool finished, saidLastLap, saidPenalty;

        // 画面の下の台詞（峠バトル・ゼロヨンと同じ）
        readonly StoryLineBox lineBox = new StoryLineBox();

        /// <summary>レースの決まりと台詞を渡す（StoryDirector が、シーンを読み込んだすぐあと＝ほかの物の Start より前に呼ぶ）。</summary>
        public void Setup(StoryRaceSpec spec, StoryScript script, StoryDirector director)
        {
            Current = this;
            this.spec = spec;
            this.script = script ?? new StoryScript();
            this.director = director;
            race = FindAnyObjectByType<CircuitRace>();
            hud = FindAnyObjectByType<RaceHUD>();
            if (race == null)
            {
                Debug.LogWarning("[Story] サーキットレースのシーンに CircuitRace がありません");
                return;
            }

            // レースの決まり（CircuitRace.Start より前に入れる）
            race.storyMode = true;
            race.storyTitle = spec.title;
            race.storyPrizeLevel = spec.prizeLevel;
            race.laps = spec.laps;
            race.trackLimits = spec.trackLimits;
            race.storyNames = new List<string>();
            race.storySkills = new List<AISkill>();
            race.Began += OnRaceBegan;
            race.TrackLimitEvent += OnTrackLimit;

            // 相手の車を、決めた車に作り直す（シーンに置いてあるのは Kaze 200T）
            int n = Mathf.Min(race.rivals.Count, spec.rivals != null ? spec.rivals.Length : 0);
            for (int i = 0; i < race.rivals.Count; i++)
            {
                StoryRival rival = i < n ? spec.rivals[i] : null;
                race.storyNames.Add(rival != null ? rival.name : CircuitRace.RivalNames[i % CircuitRace.RivalNames.Length]);
                race.storySkills.Add(AISkill.Tier(rival != null ? rival.tier : "C"));
                VehicleController car = race.rivals[i];
                if (rival == null || car == null || string.IsNullOrEmpty(rival.carId)) continue;
                CarSpec carSpec = rival.BuildCar();
                if (carSpec == null) continue;
                car.spec = carSpec;
                car.Setup();
                // 色は、その車の買ったときの色（同じ色の車が並ばないよう、同じ車が 2 台目なら次の色）
                if (CarFactory.HasVisuals(car)) CarFactory.RebuildBody(car, LookFor(rival.carId, i));
                car.gameObject.name = $"Rival_{rival.name}（{CarCatalog.Find(rival.carId).name}）";
            }

            // 天気: 昼の晴れ（公式戦。天気のキーでは変えられないようにする）
            WeatherSystem weather = FindAnyObjectByType<WeatherSystem>();
            if (weather != null)
            {
                weather.allowKeyControl = false;
                weather.SetWeather(WeatherPresets.Sunny, true);
            }
        }

        /// <summary>相手の車の見た目（その車の初めの色。前に同じ車がいれば、色をずらす）。</summary>
        CarLook LookFor(string carId, int index)
        {
            int paint = CarCatalog.Find(carId).defaultPaint;
            for (int j = 0; j < index; j++) if (spec.rivals[j].carId == carId) paint++;
            return new CarLook { paint = CarLooks.Paint(paint % CarLooks.Paints.Length), rim = CarLooks.Rim(0) };
        }

        void OnDestroy()
        {
            if (race != null)
            {
                race.Began -= OnRaceBegan;
                race.TrackLimitEvent -= OnTrackLimit;
            }
            if (Current == this) Current = null;
        }

        void Start()
        {
            tele = FindAnyObjectByType<TelemetryHUD>();
            if (tele != null)
            {
                // 画面の下に台詞を出すので、操作説明は隠す。
                // 左下のタイヤの欄は、台詞を出している間だけ隠す（台詞の箱と重なるため。Update）。
                // 3 周のタイヤの持ちを教える章なので、ふだんは見えるようにしておく
                tele.hideTirePanel = true;
                tele.showHelp = false;
                // 右下のお金と天気の欄も隠す（天気は決まっていて、途中でタイヤを買えず、ガレージへも行けない。台詞の箱とも重なる）
                tele.hideMoneyAndWeather = true;
            }
            lineBox.Build(transform, "StoryRaceCanvas");
            Say(spec.lines + "_はじめ");
            // BeginRace は CircuitRace.Start で呼ばれる。ここより先に呼ばれていても、タイヤを合わせ直す
            OnRaceBegan();
        }

        /// <summary>レースを最初から始めたとき（やり直しも）: タイヤを新品にし、結果の表示を消す。</summary>
        void OnRaceBegan()
        {
            if (race == null || race.player == null) return;
            if (race.player.tires != null) race.player.FitNewTires(); // チームが新品を用意してくれた
            afterResult = 0f;
            Leaving = false;
            ResultShown = false;
            saidLastLap = saidPenalty = false;
            if (hud != null) hud.StoryResultHint = "";
        }

        /// <summary>プレイヤーが初めて罰則を受けたら、無線でひとこと（_罰則。無ければ出さない）。</summary>
        void OnTrackLimit(RaceEntrant e, TrackLimits.Result r)
        {
            if (!e.isPlayer || r != TrackLimits.Result.Penalty || saidPenalty) return;
            saidPenalty = true;
            if (script.Get(spec.lines + "_罰則") != null) Say(spec.lines + "_罰則");
        }

        void Update()
        {
            lineBox.Update(Time.deltaTime);
            // タイヤの欄: 台詞を出している間と、結果を出したあとは隠す（台詞の箱と重なるため）
            if (tele != null) tele.hideTirePanel = !lineBox.Idle || ResultShown;
            if (race == null || finished || race.PlayerEntrant == null) return;

            // 最終周に入ったら、無線でひとこと（_最終周。無ければ出さない）
            RaceEntrant me = race.PlayerEntrant;
            if (!saidLastLap && race.State == CircuitRace.Phase.Running && !me.Finished && me.lapsDone == race.laps - 1 && race.laps > 1)
            {
                saidLastLap = true;
                if (script.Get(spec.lines + "_最終周") != null) Say(spec.lines + "_最終周");
            }

            if (race.State == CircuitRace.Phase.Finished && !ResultShown)
            {
                ResultShown = true;
                int position = me.Finished ? me.position : race.Entrants.Count;
                bool won = spec.Passed(position);
                // 次の会話を分けるために覚えておく
                Mocer.Save.GameProfile.Current.story.lastWon = won;
                Mocer.Save.GameProfile.Save();
                Say(spec.lines + (won ? "_勝ち" : "_負け"));
                Leaving = won;
                if (hud != null)
                    hud.StoryResultHint = won ? "まもなく次へ進みます"
                                              : $"{spec.needPosition} 位までに入ると先へ進めます。Enter でもう一度";
            }

            if (Leaving)
            {
                afterResult += Time.deltaTime;
                if (afterResult >= AfterResultSeconds && lineBox.Idle)
                {
                    finished = true;
                    if (director != null) director.DriveFinished();
                }
            }
        }

        // ---- 画面の下の台詞 ----------------------------------------------------------

        void Say(string section) => lineBox.Say(script, section);

        /// <summary>いま画面の下に出している台詞（テスト用。無ければ null）。</summary>
        public StoryLine Showing => lineBox.Showing;

        /// <summary>画面の下の台詞を出し終わったか（順番待ちも無い。テスト用）。</summary>
        public bool LinesIdle => lineBox.Idle;
    }
}
