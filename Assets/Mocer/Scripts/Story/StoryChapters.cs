namespace Mocer.Story
{
    /// <summary>出来事の種類。</summary>
    public enum StepKind
    {
        Talk,      // 会話の画面（台詞のファイルの場面を 1 つ見せる）
        Drive,     // 走る（シーンを読み込み、助手席の人が短く言う。目標をこなすと次へ）
        ChooseCar, // 工場の中古車から 1 台を選ぶ
        Battle,    // 峠バトル（霧坂。相手の人・車・腕・天気を決めて、1 対 1 で 2 本走る。StoryBattle）
        Tune,      // 鷲尾の工場で、中古の部品を半値で買って付ける（StoryTuneView）
        Drag,      // 夜の埠頭の賭けのゼロヨン（2 章。相手の人・車・腕・賭け金を決めて、1 本勝負。StoryDrag）
        Repay,     // 鷲尾への借金を返す（2 章。返す額を選ぶ。StoryRepayView）
        Race,      // 湾岸サーキットの公式戦（3 章。相手 5 台の人・車・腕を決めて、3 周。コースアウトは罰則。StoryRace）
        Contest,   // 湾岸サーキットの公式のドリフト大会（3 章。1 台ずつ 1 周を 2 本走り、良いほうの点で順位。コースアウトは罰則。StoryContest）
    }

    /// <summary>
    /// ストーリーの峠バトルの相手と決まり（1 章。docs/story.md の 4 節）。
    /// 相手の速さは、相手の車と腕（AI の上手さ）で出す。物理は変えない（7 節の決まり）。
    /// </summary>
    public class StoryBattleSpec
    {
        public string opponent;     // 相手の名前（台詞の人の名前と同じ。画面にも出す）
        public string carId;        // 相手の車（CarCatalog の id）
        public string[] parts;      // 相手の車に付いている部品（PartCatalog の id。無ければ null）
        public string tire;         // 相手の車のタイヤ（PartCatalog のタイヤの id。null ならはじめのタイヤ）
        public string tier;         // 相手の腕前の段階（AISkill.Tiers の E〜SS）
        public bool rain;           // 雨の峠（夜の雨）
        public bool mustWin;        // 勝つまで先へ進めない（負けたら Enter でもう一度）。false なら勝っても負けても進む（話の上で負ける勝負）
        public float playerWear;    // 0 なら、はじめに鷲尾が新品のタイヤに替える。0 より大きければ、自分の車のタイヤをこの減り方にする（減ったタイヤで負ける場面）
        public string lines;        // 台詞のファイルの場面の名前の頭（<頭>_はじめ・<頭>_勝ち・<頭>_負け）
        public int prizeLevel;      // 賞金の段階（BattleRules.Prize の相手の強さ）
        // 後追い（1 本目）では抜かずに、真後ろに付いて「見る」（御堂: 「後ろから見せてもらう」）。
        // プレイヤーがスピンして止まったときなど、大きく遅れたときだけ抜く。
        // ユーザーの試走（2026-12-11）: 「後追いのときに抜く感じの文章じゃないのに、平気で抜いてくることに違和感」
        public bool watchWhenChasing;
        // 相手の車の力の倍率（トルク全体に掛ける。部品のあとに掛ける）。1 ならそのまま。
        // 御堂の Yogiri は章ごとに仕上がっていく（1 章はまだ仕上げ前で、力はプレイヤーの車に近い。腕で勝つ相手。2026-12-11 ユーザーが決めた）。
        // 大門の Murakumo は大きいエンジンに載せ替えた（力で押してくる相手。直線で迫ってくる。2026-12-11 ユーザーが決めた）
        public float powerScale = 1f;

        /// <summary>相手の車の性能データ（部品とタイヤを付けたもの）。</summary>
        public Mocer.Vehicle.CarSpec BuildCar() => BuildStoryCar(carId, parts, tire, powerScale);

        /// <summary>
        /// ストーリーの相手の車を作る（峠バトルとゼロヨンで共通）。部品・タイヤ・話のための力の倍率を付ける。
        /// </summary>
        public static Mocer.Vehicle.CarSpec BuildStoryCar(string carId, string[] parts, string tire, float powerScale)
        {
            Mocer.Vehicle.CarSpec baseSpec = Mocer.Vehicle.CarCatalog.Create(carId);
            if ((parts == null || parts.Length == 0) && string.IsNullOrEmpty(tire) && powerScale == 1f) return baseSpec;
            var list = new System.Collections.Generic.List<Mocer.Garage.PartDefinition>();
            if (parts != null) foreach (string id in parts) { var part = Mocer.Garage.PartCatalog.Find(id); if (part != null) list.Add(part); }
            // 話のための力の倍率（お店では買えない。エンジンの部品として、トルクに掛ける）
            if (powerScale != 1f)
                list.Add(new Mocer.Garage.PartDefinition { id = "story_power", category = Mocer.Garage.PartCategory.Engine, name = "（話のための力）", torqueScale = powerScale });
            Mocer.Vehicle.CarSpec built = Mocer.Garage.CarBuild.Build(baseSpec, list, Mocer.Garage.PartCatalog.FindTire(tire),
                                                                      Mocer.Garage.TuningSetup.FromSpec(baseSpec));
            UnityEngine.Object.DestroyImmediate(baseSpec);
            return built;
        }

        /// <summary>相手の腕（AI の上手さ）。</summary>
        public Mocer.AI.AISkill Skill()
        {
            Mocer.AI.AISkill s = Mocer.AI.AISkill.Tier(tier);
            s.name = string.IsNullOrEmpty(tier) ? opponent : $"{opponent}（{tier}）"; // 画面に「御堂（SS）」のように出す
            return s;
        }
    }

    /// <summary>
    /// ストーリーのゼロヨンの相手と決まり（2 章「埠頭」。docs/story.md の 4 節・17 節）。
    /// 夜の埠頭の賭けのゼロヨン。合図はいつも人の振り下ろし（スターターは七瀬 灯）、1 本勝負（3 本勝負は 5 章で教える）。
    /// 賭け金: 勝てば相手の賭け金をもらい、負ければ払う。お金が足りないときは、足りない分を鷲尾への借りに足す
    /// （お金が無くても走れて、先へ進めなくなることはない。2026-12-16 ユーザーが決めた）。
    /// </summary>
    public class StoryDragSpec
    {
        /// <summary>carId にこれを入れると、相手はプレイヤーと同じ車に乗る（車の差の無い、腕だけの勝負）。</summary>
        public const string SameCarAsPlayer = "=player";

        public string opponent;     // 相手の名前（台詞の人の名前と同じ。画面にも出す）
        public string carId;        // 相手の車（CarCatalog の id。SameCarAsPlayer ならプレイヤーと同じ車）
        public string[] parts;      // 相手の車に付いている部品（無ければ null）
        public string tire;         // 相手の車のタイヤ（null ならはじめのタイヤ）
        public float powerScale = 1f; // 相手の車の力の倍率（StoryBattleSpec と同じ）
        public Mocer.AI.DragSkill skill; // 相手の腕（反応・発進の回転・シフトの正確さ）
        public long stake;          // 賭け金（円）。0 なら、お金は動かない（戸川の車を取り戻す勝負など）
        public bool mustWin;        // 勝つまで先へ進めない（負けたら Enter でもう一度。もう一度走るたびに、負けたら賭け金を払う）
        public string lines;        // 台詞のファイルの場面の名前の頭（<頭>_はじめ・<頭>_勝ち・<頭>_負け）

        /// <summary>相手の車の id（プレイヤーと同じ車なら、いまのプレイヤーの車）。</summary>
        public string ResolveCarId(string playerCar) => carId == SameCarAsPlayer ? playerCar : carId;

        /// <summary>相手の車の性能データ。</summary>
        public Mocer.Vehicle.CarSpec BuildCar(string playerCar) =>
            StoryBattleSpec.BuildStoryCar(ResolveCarId(playerCar), parts, tire, powerScale);

        /// <summary>相手の腕（画面に「沢井（ルーキー）」のように出す名前を付けたもの）。</summary>
        public Mocer.AI.DragSkill Skill()
        {
            Mocer.AI.DragSkill s = (skill ?? Mocer.AI.DragSkill.Level(1)).Clone();
            s.name = $"{opponent}（{(skill != null ? skill.name : "中級")}）";
            return s;
        }
    }

    /// <summary>ストーリーのサーキットレースの相手 1 台（3 章の公式戦）。</summary>
    public class StoryRival
    {
        public string name;          // 相手の名前（画面の順位表に出す）
        public string carId;         // 相手の車（CarCatalog の id）
        public string[] parts;       // 相手の車に付いている部品（無ければ null）
        public string tire;          // 相手の車のタイヤ（null ならはじめのタイヤ）
        public string tier;          // 腕前の段階（AISkill.Tiers の E〜SS）
        public float powerScale = 1f; // 相手の車の力の倍率（StoryBattleSpec と同じ）

        /// <summary>相手の車の性能データ。</summary>
        public Mocer.Vehicle.CarSpec BuildCar() => StoryBattleSpec.BuildStoryCar(carId, parts, tire, powerScale);
    }

    /// <summary>
    /// ストーリーのサーキットレースの決まり（3 章「表の扉」。湾岸サーキットの公式戦。docs/story.md の 4 節・18 節）。
    /// 表の勝負なので、コースアウトは罰則（TrackLimits。7 節の決まり）。昼に走る。
    /// 相手の速さは、相手の車と腕で出す。物理は変えない（7 節）。
    /// </summary>
    public class StoryRaceSpec
    {
        public string title;          // 画面の上に出すレースの名前
        public StoryRival[] rivals;   // 相手（グリッドの前から順。シーンの相手の車は 5 台）
        public int laps = 3;          // 周回数
        public int needPosition;      // この順位までにゴールすると先へ進める（負けたら Enter でもう一度）。0 なら何位でも進む
        public string lines;          // 台詞のファイルの場面の名前の頭（<頭>_はじめ・_最終周・_勝ち・_負け）
        public int prizeLevel;        // 賞金の段階（RaceRules.Prize のクラス: 0 ルーキー・1 中級・2 走り屋）
        public bool trackLimits = true; // コースアウトの罰則を使う（公式戦）

        /// <summary>先へ進める順位か。</summary>
        public bool Passed(int position) => needPosition <= 0 || (position >= 1 && position <= needPosition);
    }

    /// <summary>
    /// ドリフト大会の相手の 1 本。相手の点は、相手の AI（DriftDriver）が本当に走って出した点を、ここに書いておく
    /// （7 節の決まり: 相手を遅くして勝たせない。点は作らない）。測り方は PlayMode の DriftDriverTests
    /// 「試作_大会の相手の点を測る」: 目標の角度を少しずつずらして 16 本走らせ、罰則のあとの点の低い順に並べて、
    /// 5 番目を 1 本目、12 番目を 2 本目にする（2 本走ったときの、ふつうの悪いほうと良いほう）。同じ設定なら毎回同じ点になる。
    /// </summary>
    public struct ContestRun
    {
        public long raw;       // 採点の点（罰則の前。CourseSession の走り終わりの点）
        public int offTracks;  // コースアウトと R（道に戻す）の回数（罰則に使う）
        public float jitter;   // この走りの、目標の角度のずらし [度]（測り直すときに使う）

        public ContestRun(long raw, int offTracks, float jitter)
        {
            this.raw = raw;
            this.offTracks = offTracks;
            this.jitter = jitter;
        }
    }

    /// <summary>ストーリーのドリフト大会の出場者 1 人（3 章の公式のドリフト大会）。</summary>
    public class StoryContestEntrant
    {
        public string name;          // 名前（画面の順位表に出す）
        public string carId;         // 車（CarCatalog の id）
        public string[] parts;       // 車に付いている部品（無ければ null）
        public string tire;          // 車のタイヤ（null ならはじめのタイヤ）
        public string tier;          // 腕前の段階（DriftDriver.ApplyTier の E〜SS）
        public float powerScale = 1f; // 車の力の倍率（StoryBattleSpec と同じ）
        public ContestRun[] runs;    // 1 本目・2 本目（AI が本当に走った点。上の ContestRun の説明）

        /// <summary>車の性能データ（公式戦の相手と同じ作り方）。</summary>
        public Mocer.Vehicle.CarSpec BuildCar() => StoryBattleSpec.BuildStoryCar(carId, parts, tire, powerScale);
    }

    /// <summary>
    /// ストーリーのドリフト大会の決まり（3 章「表の扉」。湾岸サーキットの公式のドリフト大会。docs/story.md の 18 節）。
    /// 1 台ずつ走る。1 本 = 湾岸 laps 周。runs 本走って、いちばん良い点で順位を決める。
    /// 表の勝負なので、コースアウトは罰則（7 節の決まり）: コースアウトと R（道に戻す）1 回ごとに、その走りの点から offTrackCut の割合を引く。
    /// コースアウトは、ドリフトの採点が連続を失うのと同じ決まり（道の縁から 2.5m より外に 0.4 秒より長くいた）。
    /// </summary>
    public class StoryContestSpec
    {
        public string title;                   // 画面の上に出す大会の名前
        public StoryContestEntrant[] entrants; // 相手（プレイヤーより先に走る順）
        public int runs = 2;                   // 何本走るか（いちばん良い点で順位）
        public int laps = 1;                   // 1 本で何周走るか
        public int needPosition = 1;           // この順位までに入ると先へ進める（届かなければ Enter でもう一度）
        public float offTrackCut = 0.1f;       // コースアウト（と R）1 回ごとに、その走りの点から引く割合
        public string lines;                   // 台詞のファイルの場面の名前の頭（<頭>_はじめ・_1本目・_勝ち・_負け）
        public int prizeLevel;                 // 賞金の段階（RaceRules.Prize のクラス: 0 ルーキー・1 中級・2 走り屋）

        /// <summary>罰則のあとの点（コースアウトと R 1 回ごとに offTrackCut の割合を引く。何回でも 0 点にはならない）。</summary>
        public long Final(long raw, int offTracks) =>
            (long)System.Math.Round(raw * System.Math.Pow(1.0 - offTrackCut, System.Math.Max(0, offTracks)));

        /// <summary>相手の 1 本の、罰則のあとの点。</summary>
        public long Final(ContestRun run) => Final(run.raw, run.offTracks);

        /// <summary>相手の、shown 本目までのいちばん良い点（まだ走っていなければ 0）。</summary>
        public long BestOf(StoryContestEntrant e, int shown)
        {
            long best = 0;
            if (e?.runs == null) return 0;
            for (int i = 0; i < e.runs.Length && i < shown; i++) best = System.Math.Max(best, Final(e.runs[i]));
            return best;
        }

        /// <summary>プレイヤーのいちばん良い点で何位か（相手は全部の本数のいちばん良い点で比べる。同じ点ならプレイヤーが上）。</summary>
        public int PlayerPosition(long playerBest)
        {
            int position = 1;
            if (entrants != null)
                foreach (StoryContestEntrant e in entrants)
                    if (BestOf(e, runs) > playerBest) position++;
            return position;
        }

        /// <summary>先へ進める順位か。</summary>
        public bool Passed(int position) => needPosition <= 0 || (position >= 1 && position <= needPosition);
    }

    /// <summary>走る出来事の種類（StoryDrive が、種類ごとに目標と台詞を出す）。</summary>
    public enum DriveKind
    {
        ParkingLot, // 序章 3: 夜の駐車場（テスト広場）。操作・止まる・円を描くはじめてのドリフト
        Kirisaka,   // 序章 4・5: 夜の霧坂。走行ラインの色とブレーキの目安。終わり近くで後ろの車に抜かれる
    }

    /// <summary>ストーリーの出来事 1 つ。</summary>
    public class StoryStep
    {
        public StepKind kind;
        public string section;  // Talk: 台詞のファイルの場面の名前
        public string sectionIfWon; // Talk: すぐ前の峠バトルに勝っていたら、こちらの場面を出す（話の上で負ける勝負に勝ったとき）
        public DriveKind drive; // Drive: 走る出来事の種類
        public StoryBattleSpec battle; // Battle: 相手と決まり
        public StoryDragSpec drag;     // Drag: 相手と決まり
        public StoryRaceSpec race;     // Race: 相手と決まり
        public StoryContestSpec contest; // Contest: 相手と決まり
        public string[] tuneParts;     // Tune: 並べる中古の部品（null なら StoryChapters.TuneParts）

        public static StoryStep Talk(string section) => new StoryStep { kind = StepKind.Talk, section = section };
        public static StoryStep Talk(string section, string ifWon) => new StoryStep { kind = StepKind.Talk, section = section, sectionIfWon = ifWon };
        public static StoryStep Tune() => new StoryStep { kind = StepKind.Tune };
        public static StoryStep Tune(string[] parts) => new StoryStep { kind = StepKind.Tune, tuneParts = parts };

        /// <summary>出来事の短い説明（開発用の「途中から」の一覧に出す）。</summary>
        public string Label
        {
            get
            {
                switch (kind)
                {
                    case StepKind.Talk: return "会話  " + section;
                    case StepKind.Drive: return drive == DriveKind.ParkingLot ? "走る  夜の駐車場（練習）" : "走る  夜の霧坂（御堂に抜かれる）";
                    case StepKind.ChooseCar: return "車選び";
                    case StepKind.Battle:
                        return $"峠バトル  {battle.opponent}（{battle.lines}）" + (battle.rain ? "・雨" : "") + (battle.playerWear > 0f ? "・減ったタイヤ" : "")
                               + (battle.mustWin ? "" : "・負ける勝負");
                    case StepKind.Tune: return "部品を付ける（鷲尾の中古部品）";
                    case StepKind.Drag:
                        return $"ゼロヨン  {drag.opponent}（{drag.lines}）" + (drag.stake > 0 ? $"・賭け ¥{drag.stake:N0}" : "") + (drag.mustWin ? "" : "・負ける勝負");
                    case StepKind.Repay: return "借金を返す";
                    case StepKind.Race:
                        return $"サーキット  {race.title}" + (race.needPosition > 0 ? $"・{race.needPosition} 位まで" : "");
                    case StepKind.Contest:
                        return $"ドリフト大会  {contest.title}" + (contest.needPosition > 0 ? $"・{contest.needPosition} 位まで" : "");
                    default: return kind.ToString();
                }
            }
        }

        /// <summary>会話で出す場面（すぐ前の峠バトルに勝っていて、勝ったときの場面があれば、そちら）。</summary>
        public string SectionFor(bool lastWon) => lastWon && !string.IsNullOrEmpty(sectionIfWon) ? sectionIfWon : section;
        public static StoryStep Drive(DriveKind drive) => new StoryStep { kind = StepKind.Drive, drive = drive };
        public static StoryStep ChooseCar() => new StoryStep { kind = StepKind.ChooseCar };
        public static StoryStep Battle(StoryBattleSpec spec) => new StoryStep { kind = StepKind.Battle, battle = spec };
        public static StoryStep Drag(StoryDragSpec spec) => new StoryStep { kind = StepKind.Drag, drag = spec };
        public static StoryStep Repay() => new StoryStep { kind = StepKind.Repay };
        public static StoryStep Race(StoryRaceSpec spec) => new StoryStep { kind = StepKind.Race, race = spec };
        public static StoryStep Contest(StoryContestSpec spec) => new StoryStep { kind = StepKind.Contest, contest = spec };

        /// <summary>走る出来事・峠バトル・ゼロヨン・サーキットレースで読み込むシーン。</summary>
        public string Scene => kind == StepKind.Battle ? "TougeBattle" : kind == StepKind.Drag ? "DragRace"
                             : kind == StepKind.Race ? "CircuitRace" : kind == StepKind.Contest ? "Circuit"
                             : drive == DriveKind.ParkingLot ? "SkidPad" : "Touge";
    }

    /// <summary>
    /// 章ごとの出来事の並び（docs/story.md の 4 節「各章の出来事」）。台詞は Resources/Story/&lt;章&gt;.txt。
    /// いまは序章と 1 章（2026-12-08）。章を終えると、次の章があればそのまま続く。
    /// </summary>
    public static class StoryChapters
    {
        /// <summary>序章「夜の霧坂」の台詞のファイル（Resources/Story/prologue.txt）。</summary>
        public const string PrologueScript = "prologue";
        /// <summary>1 章「走り屋」の台詞のファイル（Resources/Story/chapter1.txt）。</summary>
        public const string Chapter1Script = "chapter1";

        public static readonly StoryStep[] Prologue =
        {
            StoryStep.Talk("1_霧坂の夜"),          // 1. 家の車で霧坂を下り、壊してしまう
            StoryStep.Talk("2_工場"),              // 2. 鷲尾の工場。「理屈はいい。走ってみろ」
            StoryStep.Drive(DriveKind.ParkingLot), // 3. 夜の駐車場。鷲尾が助手席から教える
            StoryStep.Drive(DriveKind.Kirisaka),   // 4・5. 霧坂。終わり近くで御堂に抜かれる
            StoryStep.Talk("5_工場_車がほしい"),    // 6. 自分の車がほしい
            StoryStep.ChooseCar(),                 //    中古車 6 台から選ぶ（お金は鷲尾に借りる）
            StoryStep.Talk("6_工場_決めた"),        //    序章おわり
        };

        // ---- 1 章の相手（速さは、相手の車と腕で決める。透の車は約 120 馬力の FR） ----
        // 腕前は段階（Tier。AISkill.Tiers）で決める: 戸川 D・仁科 E（雨）・大門 C（力は大きい）・御堂 SS（1 章の車は仕上げ前）（2026-12-10、ユーザー: 「御堂はトップクラス」）
        // 2026-12-08 に作り直した（ユーザーの試走: 御堂に普通に勝てた・相手が弱い）。AI を走行ラインで走らせ、峠を 12m に広げ、
        // 最初の車を約 120 馬力にそろえたあとで、霧坂を AI 1 台で走った秒数（StoryChapterOneTests）:
        //   最初の車  走り屋 約 153 秒・少し慣れた人（0.82 / 0.7）約 159 秒（雨 約 187 秒）
        //   この峠は曲がりくねっていて、力の差より曲がる速さで決まる（部品で力を足しても AI は 1〜2 秒しか変わらない）

        // 部品の一覧は、使う相手より前に書く（static の値は上から順に作られるので、後に書くと空のまま使われる）
        /// <summary>御堂の車に付いている部品（1 章）。</summary>
        // 1 章の御堂の Yogiri は、まだ仕上げ前（軽量化と足だけ。力は MidoPower で約 190 馬力に抑える）。
        // 2026-12-10 までは エンジン 3・ターボ 2 で約 480 馬力だったが、ユーザーの試走で「車の性能（スタート時の加速や直線）で抜かれる」
        // 「腕で負ける感じにしたい」→ 章ごとに強くする（2026-12-11 ユーザーが決めた）
        public static readonly string[] MidoParts = { "weight2", "susp2" };
        /// <summary>1 章の御堂の Yogiri の力の倍率（約 320 馬力 × 0.6 ≒ 190 馬力。プレイヤーの最初の車の約 130 馬力より少し上）。</summary>
        public const float MidoPower = 0.6f;
        /// <summary>大門の車に付いている部品。</summary>
        public static readonly string[] DaimonParts = { "engine3", "weight2", "susp2" };
        /// <summary>
        /// 大門の Murakumo は、3 リッターの 6 気筒に載せ替えてある（約 180 馬力 × エンジン 3 の 1.2 × 1.4 ≒ 300 馬力）。
        /// 直線で迫ってくる「力の相手」。そのぶん腕は C（2026-12-11、ユーザーが「力を上げ、腕を下げる」を選んだ。前は A で、直線が速く感じなかった）
        /// </summary>
        public const float DaimonPower = 1.4f;

        /// <summary>
        /// 1 回目の御堂。Yogiri 280R をさらに仕上げた車（エンジン・タービン・軽量化・車高調・セミスリック）と、AI でいちばん上の腕。
        /// 話の上で負ける勝負（ユーザー: 「御堂をかなり速くして、最初に選べる愛車の性能をもっと落として、御堂も御堂の車も速いということにしてまず勝てなくする」）。
        /// 約 133 秒（最初の車の走り屋より約 20 秒速い）
        /// </summary>
        public static readonly StoryBattleSpec Mido1 = new StoryBattleSpec
        {
            opponent = "御堂", carId = MidoCar.CarId, parts = MidoParts, tire = "semislick",
            tier = "SS", powerScale = MidoPower, watchWhenChasing = true, lines = "御堂1", prizeLevel = 2
        };
        /// <summary>戸川 健太。最初の相手。透と同じくらいの車（Kazakiri 16M、そのまま）で、腕は中級より下（勝てる相手）。</summary>
        public static readonly StoryBattleSpec Togawa = new StoryBattleSpec
            { opponent = "戸川", carId = "kazakiri", tier = "D", mustWin = true, lines = "戸川", prizeLevel = 0 };
        /// <summary>
        /// 大門 鉄平 1 回目。透と同じ Murakumo 250 を大きく仕上げた車（エンジン 3・軽量化 2・車高調 2・セミスリック）と、AI の上のほうの腕。
        /// 力の差で負ける勝負（約 138 秒。御堂（約 129 秒）より遅いが、勝てないくらい。2026-12-09、ユーザー: 「全然速くない
        /// 御堂より速くする必要はないけど、勝てないくらいの感じにして欲しい」）。
        /// 2 回目は同じ相手・同じ速さで、透が鷲尾の工場で車を仕上げてから勝つ（相手を遅くして勝たせない）
        /// </summary>
        public static readonly StoryBattleSpec Daimon1 = new StoryBattleSpec
        {
            opponent = "大門", carId = "murakumo", parts = DaimonParts, tire = "semislick",
            tier = "C", powerScale = DaimonPower, lines = "大門1", prizeLevel = 1
        };
        /// <summary>大門 鉄平 2 回目（1 回目と同じ速さ。勝たないと進めない）。</summary>
        public static readonly StoryBattleSpec Daimon2 = new StoryBattleSpec
        {
            opponent = "大門", carId = "murakumo", parts = DaimonParts, tire = "semislick",
            tier = "C", powerScale = DaimonPower, mustWin = true, lines = "大門2", prizeLevel = 1
        };
        /// <summary>仁科 隼。雨の峠。4 輪駆動の Ikazuchi 4WD は雨でも前へ出る。腕は E（はじめたばかり。雨では、最初の車の少し慣れた人より少し遅い）。</summary>
        public static readonly StoryBattleSpec Nishina = new StoryBattleSpec
            { opponent = "仁科", carId = "ikazuchi", tier = "E", rain = true, mustWin = true, lines = "仁科", prizeLevel = 1 };
        /// <summary>
        /// 2 回目の御堂。何本も走ったあとの減ったタイヤのまま挑む。御堂は 1 回目と同じ車・同じ腕
        /// （腕を上げると、中速のコーナーで滑って回り、かえって遅くなった。1.03 / 1.15 でも夜は回った。2026-12-09）。話の上で負ける勝負。
        /// </summary>
        public static readonly StoryBattleSpec Mido2 = new StoryBattleSpec
        {
            opponent = "御堂", carId = MidoCar.CarId, parts = MidoParts, tire = "semislick",
            tier = "SS", powerScale = MidoPower, watchWhenChasing = true, playerWear = 0.85f, lines = "御堂2", prizeLevel = 2
        };

        /// <summary>
        /// 1 章の流れ（2026-12-08 にユーザーの試走の感想で作り直した: 工場で働く場面・大門は負ける → 改造 → 再戦・
        /// 話の上で負ける勝負に勝ったときの会話・線の話は人物でなくガイドで）。
        /// </summary>
        public static readonly StoryStep[] Chapter1 =
        {
            StoryStep.Talk("1_工場_働く"),                         // 1. 店を閉めたあとの工場で働く。鷲尾が「土曜の夜、山頂に行ってみろ」
            StoryStep.Talk("1_霧坂_探す"),                         // 2. 山頂の駐車場で MISTLINE と御堂に出会う
            StoryStep.Battle(Mido1),                               // 3. 御堂に挑み、大きく負ける
            StoryStep.Talk("2_工場_負けて", "2_工場_勝って"),
            StoryStep.Talk("3_霧坂_戸川"),                         // 4. 戸川に勝つ → 仲間になる
            StoryStep.Battle(Togawa),
            StoryStep.Talk("4_霧坂_大門"),                         // 5. 大門。力の差で負ける
            StoryStep.Battle(Daimon1),
            StoryStep.Talk("4_工場_仕上げる", "4_工場_仕上げる_勝って"), // 6. 工場で車を仕上げる（中古の部品を半値で）
            StoryStep.Tune(),
            StoryStep.Talk("4_霧坂_大門ふたたび"),                  // 7. 大門に勝つ
            StoryStep.Battle(Daimon2),
            StoryStep.Talk("5_工場_雨"),                           // 8. 鷲尾が雨の走り方を教える
            StoryStep.Talk("5_霧坂_仁科"),                         // 9. 仁科。雨の峠
            StoryStep.Battle(Nishina),
            StoryStep.Talk("6_霧坂_御堂ふたたび"),                  // 10. もう一度御堂へ（タイヤは減ったまま）
            StoryStep.Battle(Mido2),                               //     減ったタイヤで、いつもの所でブレーキしても曲がれずに負ける
            StoryStep.Talk("7_工場_タイヤ", "7_工場_タイヤ_勝って"),  // 11. 鷲尾がタイヤの話。線の話はガイドで。1 章おわり
        };

        /// <summary>
        /// 鷲尾の工場で買える中古の部品（1 章の大門のあと）。値段は半値（StoryTuneView.PriceRate）。
        /// "highgrip" はタイヤ（ハイグリップ）。この峠は力より曲がる速さで決まるので、いちばん効くのはタイヤ（2026-12-08）
        /// </summary>
        public static readonly string[] TuneParts = { "highgrip", "engine1", "weight1", "brake1", "lsd1", "susp1" };

        // ---- 2 章「埠頭」の相手（2026-12-16。夜の埠頭の賭けのゼロヨン。1 本勝負・合図は灯の振り下ろし） ----
        // 相手の速さは、相手の車と腕（DragSkill: 反応・発進の回転・シフトの正確さ）で決める。物理は変えない。
        // 常連 2 人（沢井・坂巻。名前は Claude の仮）は決まった車、黒田はプレイヤーと同じ車（腕だけの勝負）。
        // どの最初の車でも勝てることは、PlayMode のテスト「二章のゼロヨンの相手…」で確かめる。

        /// <summary>
        /// 黒田 剛の腕。元 MISTLINE。発進の回転はほぼ目安どおり、シフトも正確で、反応も速い（中級と走り屋の間）。
        /// プレイヤーと同じ車に乗るので、勝てるかは反応・発進・シフトで決まる。
        /// 反応は 0.23 秒だと人には厳しすぎるので、0.27 秒にした（同じ車の中級の AI には勝ち、走り屋の AI には負ける。2026-12-16 に測った）。
        /// </summary>
        public static readonly Mocer.AI.DragSkill KurodaSkill = new Mocer.AI.DragSkill
        {
            name = "元 MISTLINE", reaction = 0.27f, reactionSpread = 0.03f, planLaunch = true, overPlanRpm = 400f, shiftEarlyMin = 40f, shiftEarlyMax = 220f
        };

        /// <summary>
        /// 坂巻の腕（埠頭の常連）。発進とシフトは中級と同じで、反応だけ少し遅い。
        /// 中級の反応（0.30 秒）のままだと、いちばん遅い最初の車（Tsumuji 16V）では、上手く走っても勝てなかった。
        /// </summary>
        public static readonly Mocer.AI.DragSkill SakamakiSkill = new Mocer.AI.DragSkill
        {
            name = "常連", reaction = 0.42f, reactionSpread = 0.04f, planLaunch = true, overPlanRpm = 1000f, shiftEarlyMin = 100f, shiftEarlyMax = 400f
        };

        /// <summary>
        /// 沢井（仮の名前）。ルーキーの腕で、最初の車でいちばん遅い Tsumuji 16V（FF）に乗る。賭け金 2 万円。
        /// 最初の相手なので、ふつうに走れば（中級の AI）どの最初の車でも勝てる。
        /// </summary>
        public static readonly StoryDragSpec Sawai = new StoryDragSpec
            { opponent = "沢井", carId = "tsumuji16v", skill = Mocer.AI.DragSkill.Level(0), stake = 20000, mustWin = true, lines = "沢井" };
        /// <summary>
        /// 坂巻（埠頭の常連・仮の名前）。Murakumo 250 に乗る。賭け金 3 万円。
        /// 上手く走れば（走り屋の AI）どの最初の車でも勝てる。ふつうに走ると、遅い車では負けることがある。
        /// </summary>
        public static readonly StoryDragSpec Sakamaki = new StoryDragSpec
            { opponent = "坂巻", carId = "murakumo", skill = SakamakiSkill, stake = 30000, mustWin = true, lines = "坂巻" };
        /// <summary>黒田 剛。戸川の車を賭けた勝負（お金は動かない）。プレイヤーと同じ車で、腕の差を見せる、と言う。</summary>
        public static readonly StoryDragSpec Kuroda = new StoryDragSpec
            { opponent = "黒田", carId = StoryDragSpec.SameCarAsPlayer, skill = KurodaSkill, stake = 0, mustWin = true, lines = "黒田" };

        /// <summary>2 章「埠頭」の台詞のファイル（Resources/Story/chapter2.txt）。</summary>
        public const string Chapter2Script = "chapter2";

        /// <summary>
        /// 2 章の流れ（2026-12-16。docs/story.md の 4 節）。街を走って埠頭へ行く場面・警察から逃げる場面・灯を助手席に乗せる場面は、
        /// 走り回れる街と 3D の灯ができてから入れる（それまでは会話の中で見せる。ユーザーが「その案でいい」）。
        /// </summary>
        public static readonly StoryStep[] Chapter2 =
        {
            StoryStep.Talk("1_工場_お金"),             // 1. 工場がお金に困っていると知る
            StoryStep.Talk("2_霧坂_誘い"),             // 2. 戸川に、夜の埠頭の賭けのゼロヨンに誘われる
            StoryStep.Talk("3_埠頭_黒田と灯"),          // 3. 埠頭。黒田が仕切り、灯が合図を出す。ゼロヨンの走り方（ガイド）
            StoryStep.Drag(Sawai),                     // 4. 賭けのゼロヨン 1（ルーキー・2 万円）
            StoryStep.Talk("4_埠頭_数字を読む"),        //    走ったあと、透が自分で数字を読む。灯が面白がる
            StoryStep.Drag(Sakamaki),                  // 5. 賭けのゼロヨン 2（常連・3 万円）
            StoryStep.Talk("5_工場_返す"),              // 6. 工場。稼いだお金で借金を返す
            StoryStep.Repay(),
            StoryStep.Talk("6_埠頭_戸川の車"),          // 7. 戸川が賭けで車を取られる → 黒田に挑む
            StoryStep.Drag(Kuroda),                    //    黒田と、同じ車で（戸川の車を賭けて）
            StoryStep.Talk("7_埠頭_警察"),              // 8. 警察が来て、みんなで逃げる（いまは会話で。灯を助手席に乗せて）
            StoryStep.Talk("8_埠頭_黒田の話"),          // 9. 黒田から、工場の借金の理由（鷲尾のアメリカ）を聞く
            StoryStep.Talk("9_埠頭_早乙女"),            // 10. 早乙女に表に誘われる。御堂が公式の大会に出る → 3 章へ
        };

        // ---- 3 章「表の扉」（2026-12-16〜。作っている途中: サーキットの公式戦まで。公式のドリフト大会はまだ） ----
        // 表の勝負なので、コースアウトは罰則（TrackLimits。docs/story.md の 7 節）。昼に走る。
        // 相手の速さは、相手の車と腕で決める（物理は変えない）。名前は Claude の仮。
        // 透はいちばん後ろ（6 番目）から出て、3 周で 3 位までに入ると先へ進める（表彰台）。
        // どの最初の車でも、上手く走れば（A の腕の AI）3 位までに入れることは、PlayMode のテスト「三章の公式戦は…」で確かめる。

        /// <summary>
        /// 3 章の公式戦「湾岸ジュニアカップ」の相手（グリッドの前から順）。地方の公式戦に出てくる、表の若手たち。
        /// 前の 2 台は、透の最初の車より少し速い車（Hibari MR・Kogarashi S）と、峠の常連くらいの腕（B）。表彰台の上 2 つは届かない相手。
        /// 後ろの 3 台は、透と同じくらいの車で、腕は D・D・E。はじめは C・C・D にしたが、A の腕の AI がベストラップでは速いのに、
        /// 速さの差が小さくて抜けず、6 台中 5 台で 4〜5 位だった（2026-12-16 に測った）。3 位を取るには、この 3 台を抜く
        /// </summary>
        public static readonly StoryRaceSpec WanganCup = new StoryRaceSpec
        {
            title = "公式戦  湾岸ジュニアカップ",
            rivals = new[]
            {
                new StoryRival { name = "片桐", carId = "hibari", tier = "B" },
                new StoryRival { name = "宇野", carId = "kogarashi", tier = "B" },
                new StoryRival { name = "江藤", carId = "kazahana", tier = "D" },
                new StoryRival { name = "久保", carId = "nowaki", tier = "D" },
                new StoryRival { name = "三浦", carId = "tsumuji16v", tier = "E" },
            },
            laps = 3, needPosition = 3, lines = "湾岸1", prizeLevel = 1,
        };

        /// <summary>
        /// 3 章の公式のドリフト大会の前に、鷲尾の工場で買える中古の部品（「角度を保てる足にする」）。値段は半値（StoryTuneView.PriceRate）。
        /// 切れ角を増やすナックル・2way LSD・ドリフト用のタイヤ（滑ってもグリップが残る）と、1 章からある足・軽さ・吸排気。
        /// </summary>
        public static readonly string[] ContestTuneParts = { "steer1", "lsd2", "drift", "susp1", "weight1", "engine1" };

        /// <summary>3 章の御堂の車（Yogiri 280R）に付いている部品。1 章の仕上げ前（力 ×0.6）から、力を元の約 320 馬力に戻し、2way LSD を足した。</summary>
        public static readonly string[] MidoParts3 = { "weight2", "susp2", "lsd2" };

        /// <summary>
        /// 3 章の公式のドリフト大会「湾岸ドリフトカップ」（湾岸サーキット・昼・1 台ずつ・1 周を 2 本・良いほうの点で順位。1 位で先へ）。
        /// 相手の点は、相手の AI（DriftDriver）が本当に走って出した点（ContestRun の説明。PlayMode DriftDriverTests の
        /// 「試作_大会の相手の点を測る」で測り、同じ値になることを確かめる）。名前は 御堂・白石 のほかは Claude の仮の名前。
        /// </summary>
        public static readonly StoryContestSpec WanganDrift = new StoryContestSpec
        {
            title = "湾岸ドリフトカップ",
            entrants = new[]
            {
                // 走る順（最後が御堂）。点は、ContestRun(AI が出した点, コースアウトと R の回数, 目標の角度のずらし)。
                // 2026-12-17 に測った。AI・物理・湾岸のコースを変えたら測り直す（大会の御堂の点は_AIが本当に走った点 のテストが落ちる）。
                // 車と腕は Claude の案。白石（1 章の MISTLINE のドリフトの人）が御堂の次になるようにした
                // （有馬をはじめ Kazakiri 16M の D にしたら、白石より点が高かった。Kazakiri 16M は AI でもコースアウトが少ない）
                new StoryContestEntrant { name = "有馬", carId = "nowaki", tier = "B",
                    runs = new[] { new ContestRun(4213, 6, 2.1f), new ContestRun(4998, 5, 0.3f) } },
                new StoryContestEntrant { name = "野口", carId = "kogarashi", tier = "C",
                    runs = new[] { new ContestRun(3138, 6, 1.8f), new ContestRun(4749, 5, 2.4f) } },
                new StoryContestEntrant { name = "長谷川", carId = "hibari", tier = "B",
                    runs = new[] { new ContestRun(4033, 7, 1.2f), new ContestRun(4762, 7, 0.9f) } },
                new StoryContestEntrant { name = "白石", carId = "kaze200t", tier = "A",
                    runs = new[] { new ContestRun(9177, 6, -1.5f), new ContestRun(12084, 5, 2.4f) } },
                new StoryContestEntrant { name = "御堂", carId = MidoCar.CarId, parts = MidoParts3, tire = "semislick", tier = "SS",
                    runs = new[] { new ContestRun(15523, 4, 2.1f), new ContestRun(18970, 3, -0.6f) } },
            },
            runs = 2, laps = 1, needPosition = 1, offTrackCut = 0.1f, lines = "大会1", prizeLevel = 1,
        };

        /// <summary>3 章「表の扉」の台詞のファイル（Resources/Story/chapter3.txt）。</summary>
        public const string Chapter3Script = "chapter3";

        /// <summary>
        /// 3 章の流れ（docs/story.md の 4 節・18 節）。公式戦 → 公式のドリフト大会（御堂との決着）→ 御堂がアメリカへ → 鷲尾がお金を受け取らない。
        /// </summary>
        public static readonly StoryStep[] Chapter3 =
        {
            StoryStep.Talk("1_工場_表へ"),          // 1. Lap Theory に入る。車は自分の車のまま、鷲尾の工場で仕上げる
            StoryStep.Tune(),                       //    中古の部品を半値で
            StoryStep.Talk("2_湾岸_早乙女"),         // 2. 湾岸サーキット。早乙女がデータと公式戦の決まりを教える
            StoryStep.Race(WanganCup),              //    公式戦（3 周・6 台・いちばん後ろから。3 位までに入ると先へ）
            StoryStep.Talk("3_湾岸_表彰台"),         //    表彰台。御堂が、公式のドリフト大会に出ると言う
            StoryStep.Talk("4_工場_大会へ"),         // 3. 工場。灯からのメッセージ。ドリフト大会に出ると決める
            StoryStep.Tune(ContestTuneParts),       //    「角度を保てる足にする」: ドリフト向けの中古の部品を半値で
            StoryStep.Talk("5_湾岸_大会"),           // 4. 湾岸サーキットの公式のドリフト大会。早乙女が決まりを教える。御堂と灯
            StoryStep.Contest(WanganDrift),         //    大会（1 周を 2 本・良いほう・1 位で先へ）
            StoryStep.Talk("6_湾岸_大会のあと"),     //    御堂がアメリカへ渡ると言う
            StoryStep.Talk("7_工場_おわり"),         // 5. 工場。鷲尾が賞金を受け取らない（「お前の金は、お前の夢に使え」）
        };

        /// <summary>いま作ってある、いちばん後ろの章。</summary>
        public const int LastChapter = 3;

        /// <summary>その章の出来事の並び（まだ作っていない章は空）。</summary>
        public static StoryStep[] Steps(int chapter) =>
            chapter == 0 ? Prologue : chapter == 1 ? Chapter1 : chapter == 2 ? Chapter2 : chapter == 3 ? Chapter3 : new StoryStep[0];

        /// <summary>その章の台詞のファイルの名前。</summary>
        public static string ScriptName(int chapter) =>
            chapter == 0 ? PrologueScript : chapter == 1 ? Chapter1Script : chapter == 2 ? Chapter2Script : chapter == 3 ? Chapter3Script : "";

        /// <summary>章の名前（画面に出す。名前は仮。作ってから決める）。</summary>
        public static string ChapterTitle(int chapter) =>
            chapter == 0 ? "序章「夜の霧坂」" : chapter == 1 ? "1 章「走り屋」" : chapter == 2 ? "2 章「埠頭」" : chapter == 3 ? "3 章「表の扉」" : $"{chapter} 章";

        /// <summary>いま作ってある章を、すべて終えたか。</summary>
        public static bool Finished(Mocer.Save.StoryState s) =>
            s.started && (s.chapter > LastChapter || (s.chapter == LastChapter && s.step >= Steps(LastChapter).Length));

        /// <summary>
        /// 章の出来事をすべて終えたら、次の章へ進める（次の章を作ってあれば）。進めたら true。
        /// いちばん後ろの章を終えたときは、step を章の長さのまま残す（Finished になる）。
        /// </summary>
        public static bool AdvanceChapter(Mocer.Save.StoryState s)
        {
            if (s.step < Steps(s.chapter).Length || s.chapter >= LastChapter) return false;
            s.chapter++;
            s.step = 0;
            return true;
        }
    }
}
