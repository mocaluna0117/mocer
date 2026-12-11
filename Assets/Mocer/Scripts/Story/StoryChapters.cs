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
        public Mocer.Vehicle.CarSpec BuildCar()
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

        public static StoryStep Talk(string section) => new StoryStep { kind = StepKind.Talk, section = section };
        public static StoryStep Talk(string section, string ifWon) => new StoryStep { kind = StepKind.Talk, section = section, sectionIfWon = ifWon };
        public static StoryStep Tune() => new StoryStep { kind = StepKind.Tune };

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
                    default: return kind.ToString();
                }
            }
        }

        /// <summary>会話で出す場面（すぐ前の峠バトルに勝っていて、勝ったときの場面があれば、そちら）。</summary>
        public string SectionFor(bool lastWon) => lastWon && !string.IsNullOrEmpty(sectionIfWon) ? sectionIfWon : section;
        public static StoryStep Drive(DriveKind drive) => new StoryStep { kind = StepKind.Drive, drive = drive };
        public static StoryStep ChooseCar() => new StoryStep { kind = StepKind.ChooseCar };
        public static StoryStep Battle(StoryBattleSpec spec) => new StoryStep { kind = StepKind.Battle, battle = spec };

        /// <summary>走る出来事・峠バトルで読み込むシーン。</summary>
        public string Scene => kind == StepKind.Battle ? "TougeBattle" : drive == DriveKind.ParkingLot ? "SkidPad" : "Touge";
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

        /// <summary>いま作ってある、いちばん後ろの章。</summary>
        public const int LastChapter = 1;

        /// <summary>その章の出来事の並び（まだ作っていない章は空）。</summary>
        public static StoryStep[] Steps(int chapter) => chapter == 0 ? Prologue : chapter == 1 ? Chapter1 : new StoryStep[0];

        /// <summary>その章の台詞のファイルの名前。</summary>
        public static string ScriptName(int chapter) => chapter == 0 ? PrologueScript : chapter == 1 ? Chapter1Script : "";

        /// <summary>章の名前（画面に出す。名前は仮。作ってから決める）。</summary>
        public static string ChapterTitle(int chapter) =>
            chapter == 0 ? "序章「夜の霧坂」" : chapter == 1 ? "1 章「走り屋」" : $"{chapter} 章";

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
