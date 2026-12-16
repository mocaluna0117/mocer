using Mocer.Environment;
using Mocer.Hud;
using Mocer.Race;
using Mocer.Save;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Story
{
    /// <summary>
    /// ストーリーのゼロヨン（2 章「埠頭」の賭けのゼロヨン。StoryDirector が、DragRace のシーンを読み込んだときに付ける）。
    ///   - 相手の車（StoryDragSpec.carId。プレイヤーと同じ車のこともある）と腕を入れる。速さは車と腕だけで出す（物理は変えない）
    ///   - 1 本勝負・合図は人の振り下ろし。合図を出すのは七瀬 灯（3D の灯ができるまでは、候補の 1 人が代わりに出る）
    ///   - 天気は夜
    ///   - 賭け金: 勝てば相手の賭け金をもらい（DragRace が払う）、負ければ払う（StoryLogic.PayStake。足りない分は鷲尾への借り）
    ///   - 画面の下に、相手の短い台詞（台詞のファイルの &lt;頭&gt;_はじめ・_勝ち・_負け）
    ///   - 終わったら: 勝ったら次へ。負けたら、勝たないと進めない勝負は Enter でもう一度（もう一度走って負ければ、また払う）
    /// </summary>
    public class StoryDrag : MonoBehaviour
    {
        /// <summary>いま動いているストーリーのゼロヨン（無ければ null）。</summary>
        public static StoryDrag Current { get; private set; }

        /// <summary>結果が出てから次へ進むまで、少なくとも待つ秒数（結果の欄と振り返りを読む時間）。</summary>
        public const float AfterResultSeconds = 6f;

        /// <summary>
        /// 合図を出す人（DragStartProps の候補の番号）。0 = ピンクのジャケットとジーンズの人（Female_Adult_05）。
        /// 3D の七瀬 灯ができるまでは、この人が灯の代わりに合図を出す。
        /// </summary>
        public const int AkariStandIn = 0;

        StoryDragSpec spec;
        StoryScript script;
        StoryDirector director;
        DragRace race;
        DragHUD hud;
        readonly StoryLineBox lineBox = new StoryLineBox();

        bool resultHandled;
        float afterResult;
        bool finished;

        /// <summary>相手の腕・車を入れたゼロヨン（テスト用）。</summary>
        public DragRace Race => race;

        /// <summary>この勝負の決まり（テスト用）。</summary>
        public StoryDragSpec Spec => spec;

        /// <summary>結果が出て、次へ進むのを待っているか。</summary>
        public bool Leaving { get; private set; }

        /// <summary>いま画面の下に出している台詞（テスト用。無ければ null）。</summary>
        public StoryLine Showing => lineBox.Showing;

        /// <summary>勝負の決まりと台詞を渡す（StoryDirector が、シーンを読み込んだすぐあと＝ほかの物の Start より前に呼ぶ）。</summary>
        public void Setup(StoryDragSpec spec, StoryScript script, StoryDirector director)
        {
            Current = this;
            this.spec = spec;
            this.script = script ?? new StoryScript();
            this.director = director;
            race = FindAnyObjectByType<DragRace>();
            hud = FindAnyObjectByType<DragHUD>();
            if (race == null)
            {
                Debug.LogWarning("[Story] ゼロヨンのシーンに DragRace がありません");
                return;
            }

            // 決まり（DragRace.Start → Initialize より前に入れる）
            race.storyMode = true;
            race.storySkill = spec.Skill();
            race.storyStake = spec.stake;
            race.storyStarter = AkariStandIn;
            race.Began += OnMatchBegan;

            // 相手の車を、決めた車に作り直す（シーンに置いてあるのは Kaze 200T）
            VehicleController opponent = race.opponent;
            string carId = spec.ResolveCarId(GameProfile.Current.currentCar);
            if (opponent != null && !string.IsNullOrEmpty(carId) && CarCatalog.Find(carId) != null)
            {
                CarSpec carSpec = spec.BuildCar(GameProfile.Current.currentCar);
                if (carSpec != null)
                {
                    opponent.spec = carSpec;
                    opponent.Setup();
                    if (CarFactory.HasVisuals(opponent)) CarFactory.RebuildBody(opponent, new CarLook());
                    opponent.gameObject.name = $"Rival_{spec.opponent}（{CarCatalog.Find(carId).name}）";
                }
            }

            // 天気: 夜（天気のキーでは変えられないようにする）
            WeatherSystem weather = FindAnyObjectByType<WeatherSystem>();
            if (weather != null)
            {
                weather.allowKeyControl = false;
                weather.SetWeather(WeatherPresets.Night, true);
            }
        }

        void OnDestroy()
        {
            if (race != null) race.Began -= OnMatchBegan;
            if (Current == this) Current = null;
        }

        void Start()
        {
            lineBox.Build(transform, "StoryDragCanvas");
            lineBox.Say(script, spec.lines + "_はじめ");
            OnMatchBegan();
        }

        /// <summary>勝負を最初から始めたとき（やり直しも）: 結果の表示を消す。</summary>
        void OnMatchBegan()
        {
            resultHandled = false;
            afterResult = 0f;
            Leaving = false;
            if (hud != null)
            {
                hud.StoryResultHint = "";
                hud.StoryCard = Card();
            }
        }

        /// <summary>
        /// 画面の左上に出す賭けのカード（走り出す前だけ出る）: 相手と車・賭け金・鷲尾への借り
        /// （所持金は、すぐ上のお金の欄に出ているので、ここには書かない）。
        /// 負けて払ったあとのやり直しでも、そのときの借りを出す（OnMatchBegan のたびに作り直す）。
        /// </summary>
        string Card()
        {
            PlayerProfile p = GameProfile.Current;
            string carId = spec.ResolveCarId(p.currentCar);
            CarModel model = string.IsNullOrEmpty(carId) ? null : CarCatalog.Find(carId);
            // 太字の指定（<b>）は使わない（Unity が字を太く描くと、にじんで見えるため）。名前は少し大きく、車は灰色
            string car = model != null ? $"   <color=#9AA0A6>{model.name}</color>" : "";
            string stake = spec.stake > 0 ? $"賭け金 <color=#FF8C33>¥{spec.stake:N0}</color>" : "賭け金なし";
            string debt = p.story.debt > 0 ? $"\n<color=#9AA0A6>鷲尾への借り ¥{p.story.debt:N0}</color>" : "";
            return $"<size=16>{spec.opponent}</size>{car}\n{stake}{debt}";
        }

        void Update()
        {
            lineBox.Update(Time.deltaTime);
            if (race == null || finished) return;

            if (race.Won.HasValue && !resultHandled)
            {
                resultHandled = true;
                bool won = race.Won.Value;
                PlayerProfile p = GameProfile.Current;
                long borrowed = 0;
                if (!won) borrowed = StoryLogic.PayStake(p, spec.stake); // 勝ったときは、DragRace が賭け金を払ってくれている
                p.story.lastWon = won;
                GameProfile.Save();
                lineBox.Say(script, spec.lines + (won ? "_勝ち" : "_負け"));
                Leaving = won || !spec.mustWin;
                if (hud != null)
                {
                    string money = borrowed > 0 ? $"（足りない ¥{borrowed:N0} は鷲尾への借りに）  " : "";
                    hud.StoryResultHint = money + (Leaving ? "まもなく次へ進みます" : "勝つと先へ進めます。Enter でもう一度");
                }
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
    }
}
