using System.IO;
using NUnit.Framework;
using Mocer.Garage;
using Mocer.Save;
using Mocer.Story;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>ストーリー: 台詞のファイルの読み方・序章の並び・セーブ（新しく始める・前のセーブを残す・車を選ぶ）を確かめる。</summary>
    public class StoryTests
    {
        string folder;
        string previousOverride;

        [SetUp]
        public void SetUp()
        {
            // このテストだけの一時フォルダにセーブを書く（前のセーブを残すファイルも、ここにできる）
            previousOverride = GameProfile.PathOverride;
            folder = Path.Combine(Application.temporaryCachePath, "story_tests");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            GameProfile.PathOverride = Path.Combine(folder, "save.json");
        }

        [TearDown]
        public void TearDown()
        {
            GameProfile.PathOverride = previousOverride;
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        [Test]
        public void 台詞のファイルを読める_コロンは全角でも半角でもよく_無い行はナレーション()
        {
            StoryScript s = StoryScript.Parse(
                "# メモ\n" +
                "前の行は使わない\n" +
                "== 場面A\n" +
                "@場所 工場\n" +
                "@目標 止まる\n" +
                "@説明 線は速さの目安。\n" +
                "@説明 赤はブレーキ。\n" +
                "鷲尾: 走れ。\n" +
                "透：はい。\n" +
                "霧が下りてくる。\n" +
                "ナレーション: 夜。\n" +
                "== 場面B\r\n" +
                "鷲尾: 次だ。\r\n");
            Assert.AreEqual(2, s.Sections.Count);
            StorySection a = s.Get("場面A");
            Assert.AreEqual("工場", a.place);
            Assert.AreEqual("止まる", a.goal);
            Assert.AreEqual("線は速さの目安。\n赤はブレーキ。", a.guide, "@説明 は台詞に入れず、ガイドの欄の文にする（2 つあれば改行でつなぐ）");
            Assert.AreEqual(4, a.lines.Count);
            Assert.AreEqual("鷲尾", a.lines[0].speaker);
            Assert.AreEqual("走れ。", a.lines[0].text);
            Assert.AreEqual("透", a.lines[1].speaker, "全角のコロンでもよい");
            Assert.IsTrue(a.lines[2].IsNarration, "コロンの無い行はナレーション");
            Assert.AreEqual("霧が下りてくる。", a.lines[2].text);
            Assert.IsTrue(a.lines[3].IsNarration);
            Assert.AreEqual("次だ。", s.Get("場面B").lines[0].text, "Windows の改行でも読める");
            Assert.IsNull(s.Get("無い場面"));
        }

        [Test]
        public void 台詞に表情を書ける_かっこは全角でも半角でもよく_書かなければ通常()
        {
            StoryScript s = StoryScript.Parse(
                "== 場面\n" +
                "灯(笑): こんばんは。\n" +
                "御堂（怒）：遅い。\n" +
                "透: はい。\n");
            var lines = s.Get("場面").lines;
            Assert.AreEqual("灯", lines[0].speaker, "かっこの前が人の名前");
            Assert.AreEqual("笑", lines[0].expression);
            Assert.AreEqual("こんばんは。", lines[0].text);
            Assert.AreEqual("御堂", lines[1].speaker, "全角のかっこ・コロンでもよい");
            Assert.AreEqual("怒", lines[1].expression);
            Assert.AreEqual("", lines[2].expression, "書かなければ空（通常の絵）");
            Assert.AreEqual("happy", StoryStyle.ExpressionFile("笑"));
            Assert.AreEqual("surprised", StoryStyle.ExpressionFile("驚"));
            Assert.AreEqual("neutral", StoryStyle.ExpressionFile(""));
            Assert.AreEqual("neutral", StoryStyle.ExpressionFile("知らない表情"), "知らない表情は通常の絵");
        }

        [Test]
        public void 会話の絵は人物ごとに決まり_絵の無い人は影絵()
        {
            Assert.AreEqual("nanase_akari", StoryStyle.PortraitId("灯"));
            Assert.AreEqual("mido_rei", StoryStyle.PortraitId("御堂"));
            Assert.AreEqual("makabe_toru", StoryStyle.PortraitId("透"));
            Assert.IsNull(StoryStyle.PortraitId("ナレーション"));
            Assert.IsNull(StoryStyle.Portrait("知らない人", "笑"), "会話の絵の無い人は null（影絵を出す）");
            // 会話の絵は git に入れていない（公開のリポジトリから取ってきたときは無い）。あるときだけ、表情の絵が読めるかを見る
            if (StoryStyle.Portrait("灯", "") == null) Assert.Ignore("会話の絵がまだ無い（MOCER > 人物 > 会話の絵を作る）");
            Assert.IsNotNull(StoryStyle.Portrait("灯", "笑"));
            Assert.AreNotSame(StoryStyle.Portrait("灯", ""), StoryStyle.Portrait("灯", "笑"), "表情ごとに別の絵");
        }

        [Test]
        public void 序章で使う場面が台詞のファイルにすべてある()
        {
            StoryScript s = StoryScript.Load(StoryChapters.PrologueScript);
            foreach (StoryStep step in StoryChapters.Prologue)
                if (step.kind == StepKind.Talk)
                    Assert.IsNotNull(s.Get(step.section), $"会話の場面「{step.section}」がある");
            // 走る出来事（StoryDrive）と車選び（CarChoiceView）が使う場面
            string[] drive =
            {
                "3_駐車場_はじめ", "3_駐車場_止まる", "3_駐車場_ドリフト", "3_駐車場_ドリフトのこつ", "3_駐車場_おわり",
                "4_霧坂_はじめ", "4_霧坂_ブレーキ", "4_霧坂_ドリフト", "4_霧坂_後ろから", "4_霧坂_抜かれた", "4_霧坂_おわり",
            };
            foreach (string name in drive) Assert.IsNotNull(s.Get(name), $"走る場面の台詞「{name}」がある");
            foreach (CarModel m in StoryLogic.StarterCars())
                Assert.IsNotNull(s.Get("車選び_" + m.id), $"車選びの鷲尾のひとこと「車選び_{m.id}」がある");
            Assert.IsNotEmpty(s.Get("3_駐車場_はじめ").goal, "走る場面には目標がある");
            Assert.IsNotEmpty(s.Get("4_霧坂_はじめ").goal);
            // 走行ラインの色は、画面の説明（ガイド）で教える。鷲尾には言わせない（画面の話を人物が言うと不自然なため。2026-12-07）
            StringAssert.Contains("緑", s.Get("4_霧坂_はじめ").guide);
            foreach (StoryLine l in s.Get("4_霧坂_はじめ").lines)
                StringAssert.DoesNotContain("緑", l.text, "走行ラインの色を、人物の台詞で言わない");
            foreach (StorySection sec in s.Sections.Values)
                foreach (StoryLine l in sec.lines)
                    Assert.IsNotEmpty(l.text, $"場面「{sec.name}」に空の台詞が無い");
        }

        [Test]
        public void 序章で抜いていく御堂の車は_Yogiri280Rの図のとおりの姿()
        {
            // 御堂の車は、ユーザーの四面図 M1 から作った Yogiri 280R（2026-12-07。それまでは Oboro GT で代わりにしていた）
            Assert.AreEqual("yogiri", StoryDrive.RivalCarId);
            Assert.AreEqual("Yogiri 280R", CarCatalog.Find(StoryDrive.RivalCarId).name, "車の一覧にある（無い id は最初の車になってしまう）");
            // 序章の姿: 描いたスポイラー（ウイングの段階 1）と、描いたカナードなど（フルエアロの部品）
            CarLook look = MidoCar.Look(0);
            Assert.AreEqual(1, look.wing);
            Assert.IsTrue(look.forceFullAero);
        }

        [Test]
        public void 序章の車選びは区分はじめの6台で_安い順()
        {
            var cars = StoryLogic.StarterCars();
            Assert.AreEqual(6, cars.Count);
            for (int i = 1; i < cars.Count; i++) Assert.LessOrEqual(cars[i - 1].price, cars[i].price);
            Assert.IsFalse(cars.Exists(m => m.id == CarCatalog.StarterId), "鷲尾の Kaze 200T は選ぶ車に入らない");
        }

        [Test]
        public void ストーリーを新しく始めると_前のセーブを別のファイルに残し_設定だけ引き継ぐ()
        {
            PlayerProfile old = GameProfile.Current;
            old.money = 123456;
            old.currentCar = "oboro";
            old.keyboardLayout = "wasd";
            old.driftAssist = false;
            old.masterVolume = 0.2f;
            GameProfile.Save();

            string backup = StoryLogic.StartNewStory();
            Assert.AreEqual(Path.Combine(folder, StoryLogic.BackupFileName), backup);
            Assert.IsTrue(File.Exists(backup), "前のセーブが残っている");
            PlayerProfile kept = SaveSystem.Load(backup);
            Assert.AreEqual(123456, kept.money, "残したセーブの中身は前のまま");
            Assert.AreEqual("oboro", kept.currentCar);

            PlayerProfile now = GameProfile.Current;
            Assert.AreEqual(0, now.money, "お金は 0 から");
            Assert.IsFalse(now.HasCar, "自分の車は無い（序章は借りた車）");
            Assert.IsTrue(now.story.started);
            Assert.AreEqual(0, now.story.chapter);
            Assert.AreEqual(0, now.story.step);
            Assert.AreEqual("wasd", now.keyboardLayout, "キー配置は引き継ぐ");
            Assert.IsFalse(now.driftAssist);
            Assert.AreEqual(0.2f, now.masterVolume, 1e-5f);
            Assert.IsFalse(StoryLogic.CanFreePlay(now), "車を選ぶまではフリー走行できない");
            Assert.AreEqual(0, GarageLogic.OwnedCars(now).Count, "持っている車は無い");

            GameProfile.Reload();
            Assert.IsTrue(GameProfile.Current.story.started, "新しいセーブはファイルに書かれている");

            // もう一度始めても、前に残したファイルは上書きしない
            string second = StoryLogic.StartNewStory();
            Assert.AreNotEqual(backup, second);
            Assert.AreEqual(123456, SaveSystem.Load(backup).money, "最初に残したセーブはそのまま");
        }

        [Test]
        public void セーブが無いときは残すものが無い()
        {
            Assert.IsNull(StoryLogic.StartNewStory());
            Assert.IsTrue(GameProfile.Current.story.started);
        }

        [Test]
        public void 序章で車を選ぶと_その車に乗り_値段を鷲尾に借りる()
        {
            PlayerProfile p = StoryLogic.NewStoryProfile(null);
            CarModel m = CarCatalog.Find("kazahana");
            Assert.IsTrue(StoryLogic.ChooseCar(p, "kazahana"));
            Assert.AreEqual("kazahana", p.currentCar);
            Assert.AreEqual(m.price, p.story.debt, "値段を借りる");
            Assert.AreEqual(0, p.money, "お金は減らない（借りたお金で買う）");
            Assert.AreEqual(m.defaultPaint, p.paint);
            Assert.IsTrue(StoryLogic.CanFreePlay(p), "車を選んだらフリー走行できる");
            CollectionAssert.AreEqual(new[] { "kazahana" }, GarageLogic.OwnedCars(p));
            Assert.IsFalse(StoryLogic.ChooseCar(p, "murakumo"), "2 台目は選べない");
            Assert.IsFalse(StoryLogic.ChooseCar(StoryLogic.NewStoryProfile(null), "無い車"));
        }

        [Test]
        public void 古いセーブにはストーリーの進みが無く_いままでどおり遊べる()
        {
            PlayerProfile p = JsonUtility.FromJson<PlayerProfile>("{\"money\":5000,\"currentCar\":\"hibari\"}");
            Assert.IsFalse(p.story.started);
            Assert.IsTrue(StoryLogic.CanFreePlay(p));
            Assert.IsFalse(StoryChapters.Finished(p.story));
            p.story = new StoryState { started = true, step = StoryChapters.Prologue.Length };
            Assert.IsFalse(StoryChapters.Finished(p.story), "序章を終えても、1 章がある");
            Assert.IsTrue(StoryChapters.AdvanceChapter(p.story), "序章を終えたら 1 章へ進む");
            Assert.AreEqual(1, p.story.chapter);
            Assert.AreEqual(0, p.story.step);
            Assert.IsFalse(StoryChapters.AdvanceChapter(p.story), "章の途中では進まない");
            p.story.step = StoryChapters.Chapter1.Length;
            Assert.IsTrue(StoryChapters.AdvanceChapter(p.story), "1 章を終えたら 2 章へ進む");
            Assert.AreEqual(2, p.story.chapter);
            p.story.step = StoryChapters.Chapter2.Length;
            Assert.IsFalse(StoryChapters.Finished(p.story), "2 章を終えたセーブも、3 章を足したら続きがある");
            Assert.IsTrue(StoryChapters.AdvanceChapter(p.story), "2 章を終えたら 3 章へ進む");
            Assert.AreEqual(3, p.story.chapter);
            Assert.AreEqual(0, p.story.step);
            p.story.step = StoryChapters.Chapter3.Length;
            Assert.IsFalse(StoryChapters.AdvanceChapter(p.story), "作ってある最後の章のあとは進まない");
            Assert.IsTrue(StoryChapters.Finished(p.story), "作ってある章をすべて終えた");
        }

        [Test]
        public void 鷲尾の工場の中古部品は半値で買えて_付く_お金が足りなければ買えない()
        {
            PlayerProfile p = StoryLogic.NewStoryProfile(null);
            StoryLogic.ChooseCar(p, "kazahana");
            PartDefinition engine = PartCatalog.Find("engine1");
            long used = StoryTuneView.UsedPrice(engine);
            Assert.AreEqual(engine.price / 2, used, 100, "半値");
            p.money = used - 1;
            Assert.IsFalse(StoryTuneView.BuyUsed(p, "engine1"), "お金が足りなければ買えない");
            Assert.AreEqual(used - 1, p.money);
            p.money = used + 1000;
            Assert.IsTrue(StoryTuneView.BuyUsed(p, "engine1"));
            Assert.AreEqual(1000, p.money, "半値を払った");
            Assert.IsTrue(GarageLogic.IsInstalled(p, "engine1"), "買ったら付く");
            Assert.IsFalse(StoryTuneView.BuyUsed(p, "engine1"), "同じ部品は 2 回買えない");
            // タイヤ（ハイグリップ）も半値で買えて、4 本とも新しくなる
            p.money = 100000;
            p.tires.Clear();
            for (int i = 0; i < 4; i++) p.tires.Add(new TireState { wear = 0.6f });
            Assert.IsTrue(StoryTuneView.BuyUsed(p, "highgrip"));
            Assert.AreEqual("highgrip", p.tireCompound);
            Assert.AreEqual(100000 - StoryTuneView.UsedPrice(PartCatalog.FindTire("highgrip").price), p.money);
            Assert.AreEqual(0f, p.tires[0].wear, 1e-4f, "タイヤは新しくなる");
            Assert.IsTrue(StoryTuneView.Owned(p, "highgrip"));
        }

        [Test]
        public void 開発用の途中から_その出来事からのセーブを作り_車選びより後なら車を持ち_ストーリーのセーブは残さず上書き()
        {
            // フリー走行のセーブ（ストーリーを始めていない）から → 前のセーブを別のファイルに残す
            GameProfile.Current.money = 12345;
            GameProfile.Current.currentCar = "hibari";
            GameProfile.Save();
            int daimon1 = System.Array.FindIndex(StoryChapters.Chapter1, x => x.battle == StoryChapters.Daimon1);
            string backup = StoryLogic.StartAt(1, daimon1 + 1, "kogarashi");
            Assert.IsNotNull(backup, "フリー走行のセーブは残す");
            Assert.AreEqual(12345, SaveSystem.Load(backup).money);
            PlayerProfile p = GameProfile.Current;
            Assert.IsTrue(p.story.started);
            Assert.AreEqual(1, p.story.chapter);
            Assert.AreEqual(daimon1 + 1, p.story.step);
            Assert.AreEqual("kogarashi", p.currentCar, "車選びより後なので、選んだ車を持っている");
            Assert.AreEqual(CarCatalog.Find("kogarashi").price, p.story.debt, "鷲尾への借りも付く");
            Assert.AreEqual(StoryLogic.DevChapter1Money, p.money, "大門 1 回目より後なので、それまでの賞金くらいを持つ");

            // ストーリーのセーブから → 残さずに上書き。序章の車選びより前なら車は無い
            Assert.IsNull(StoryLogic.StartAt(0, 2, "kogarashi"), "ストーリーのセーブは残さない（試すたびにファイルが増えないように）");
            p = GameProfile.Current;
            Assert.AreEqual(0, p.story.chapter);
            Assert.AreEqual(2, p.story.step);
            Assert.IsFalse(p.HasCar, "車選びより前なので、自分の車は無い（鷲尾の車を借りる）");
            Assert.AreEqual(0, p.money);
            GameProfile.Reload();
            Assert.AreEqual(2, GameProfile.Current.story.step, "保存されている");
            foreach (StoryStep step in StoryChapters.Chapter1) Assert.IsNotEmpty(step.Label, "一覧に出す説明がある");
        }

        [Test]
        public void 話の上で負ける勝負に勝ったら_次の会話は勝ったときの場面()
        {
            StoryStep talk = StoryStep.Talk("負けた", "勝った");
            Assert.AreEqual("負けた", talk.SectionFor(false));
            Assert.AreEqual("勝った", talk.SectionFor(true));
            Assert.AreEqual("ふつう", StoryStep.Talk("ふつう").SectionFor(true), "勝ったときの場面が無ければ、いつもの場面");
        }

        [Test]
        public void 一章で使う場面が台詞のファイルにすべてある()
        {
            StoryScript s = StoryScript.Load(StoryChapters.Chapter1Script);
            int battles = 0;
            foreach (StoryStep step in StoryChapters.Chapter1)
            {
                if (step.kind == StepKind.Talk)
                {
                    Assert.IsNotNull(s.Get(step.section), $"会話の場面「{step.section}」がある");
                    if (step.sectionIfWon != null) Assert.IsNotNull(s.Get(step.sectionIfWon), $"勝ったときの会話の場面「{step.sectionIfWon}」がある");
                }
                if (step.kind != StepKind.Battle) continue;
                battles++;
                foreach (string end in new[] { "_はじめ", "_勝ち", "_負け" })
                    Assert.IsNotNull(s.Get(step.battle.lines + end), $"峠バトルの台詞「{step.battle.lines + end}」がある");
                Assert.IsNotNull(CarCatalog.Find(step.battle.carId), $"{step.battle.opponent} の車がある");
                Assert.AreEqual("TougeBattle", step.Scene);
            }
            Assert.AreEqual(6, battles, "御堂 2 回・戸川・大門 2 回・仁科");
            Assert.IsFalse(StoryChapters.Mido1.mustWin, "御堂は話の上で負ける勝負（勝っても負けても進む）");
            Assert.IsFalse(StoryChapters.Mido2.mustWin);
            Assert.IsFalse(StoryChapters.Daimon1.mustWin, "大門の 1 回目は、力の差で負ける勝負");
            Assert.IsTrue(StoryChapters.Togawa.mustWin && StoryChapters.Daimon2.mustWin && StoryChapters.Nishina.mustWin);
            Assert.AreEqual(StoryChapters.Daimon1.tier, StoryChapters.Daimon2.tier, "大門の 2 回目は 1 回目と同じ速さ（相手を遅くして勝たせない）");
            Assert.AreEqual("SS", StoryChapters.Mido1.tier, "御堂はトップクラス（ユーザー）");
            Assert.AreEqual("SS", StoryChapters.Mido2.tier);
            Assert.AreEqual(StoryChapters.Daimon1.carId, StoryChapters.Daimon2.carId);
            // 御堂は腕で勝つ相手: 1 章の Yogiri は仕上げ前で、力は最初の車より少し上くらい（2026-12-11、ユーザー: 「腕で負ける感じにしたい」）。
            // 後追いの 1 本目は抜かずに後ろから見る（台詞「後ろから見せてもらう」）
            Assert.IsTrue(StoryChapters.Mido1.watchWhenChasing && StoryChapters.Mido2.watchWhenChasing, "御堂は、後追いでは抜かずに見る");
            Assert.IsFalse(StoryChapters.Daimon1.watchWhenChasing, "ほかの相手は、隙があれば抜く");
            Mocer.Vehicle.CarSpec mido = StoryChapters.Mido1.BuildCar();
            Mocer.Vehicle.CarSpec starter = CarCatalog.Create(StoryLogic.StarterCars()[0].id);
            float ratio = Mocer.Garage.CarStats.PowerToWeight(starter) / Mocer.Garage.CarStats.PowerToWeight(mido);
            Assert.That(ratio, Is.InRange(1.0f, 1.35f), "1 章の御堂の車は、最初の車より少し力がある（重さあたり）くらい");
            // 大門は力の相手: 大きいエンジンに載せ替え、元の Murakumo 250 より大きく力がある
            Mocer.Vehicle.CarSpec daimon = StoryChapters.Daimon1.BuildCar();
            Mocer.Vehicle.CarSpec murakumo = CarCatalog.Create(StoryChapters.Daimon1.carId);
            Assert.Greater(Mocer.Garage.CarStats.PeakPower(daimon, out _), Mocer.Garage.CarStats.PeakPower(murakumo, out _) * 1.5f, "大門の車は、元の車より大きく力がある");
            Assert.Greater(Mocer.Garage.CarStats.PowerToWeight(mido), Mocer.Garage.CarStats.PowerToWeight(daimon), "大門の車は、1 章の御堂の車より力がある（重さあたり）");
            foreach (Object o in new Object[] { mido, starter, daimon, murakumo }) Object.DestroyImmediate(o);
            // 話の上で負ける勝負のあとの会話は、勝ったときの場面に分かれる
            int daimon1 = System.Array.FindIndex(StoryChapters.Chapter1, x => x.battle == StoryChapters.Daimon1);
            Assert.IsNotNull(StoryChapters.Chapter1[daimon1 + 1].sectionIfWon, "大門 1 回目のあとは、勝ったときの会話がある");
            Assert.AreEqual(StepKind.Tune, StoryChapters.Chapter1[daimon1 + 2].kind, "大門 1 回目のあとに、車を仕上げる");
            foreach (string id in StoryChapters.TuneParts)
            {
                Assert.IsTrue(PartCatalog.Find(id) != null || PartCatalog.Tires.Exists(t => t.id == id), $"部品かタイヤ {id} がある");
                Assert.IsNotNull(s.Get("部品_" + id), $"部品の鷲尾のひとこと「部品_{id}」がある");
            }
            // 線（走行ライン）の話は人物に言わせず、ガイドで出す（2026-12-08、ユーザーの指示）
            foreach (StorySection sec in s.Sections.Values)
                foreach (StoryLine l in sec.lines)
                    StringAssert.DoesNotMatch("(?<!直)線", l.text, $"「{sec.name}」: 走行ラインの話を人物の台詞で言わない（「直線」はよい）");
            StringAssert.Contains("走行ライン", s.Get("7_工場_タイヤ").guide, "線の話はガイドで出す");
            Assert.Greater(StoryChapters.Mido2.playerWear, 0.5f, "2 回目の御堂は、減ったタイヤで走る");
            Assert.IsTrue(StoryChapters.Nishina.rain, "仁科は雨の峠");
            Assert.AreEqual("1 章「走り屋」", StoryChapters.ChapterTitle(1));
        }

        [Test]
        public void 二章で使う場面が台詞のファイルにすべてあり_賭けのゼロヨンは3つ()
        {
            StoryScript s = StoryScript.Load(StoryChapters.Chapter2Script);
            Assert.Greater(s.Sections.Count, 0, "chapter2.txt を読める");
            int drags = 0, repays = 0;
            foreach (StoryStep step in StoryChapters.Chapter2)
            {
                Assert.IsNotEmpty(step.Label, "開発用の一覧に出す説明がある");
                if (step.kind == StepKind.Talk) Assert.IsNotNull(s.Get(step.section), $"会話の場面「{step.section}」がある");
                if (step.kind == StepKind.Repay) repays++;
                if (step.kind != StepKind.Drag) continue;
                drags++;
                StoryDragSpec d = step.drag;
                foreach (string end in new[] { "_はじめ", "_勝ち", "_負け" })
                    Assert.IsNotNull(s.Get(d.lines + end), $"ゼロヨンの台詞「{d.lines + end}」がある");
                Assert.AreEqual("DragRace", step.Scene);
                Assert.IsTrue(d.mustWin, $"{d.opponent} は勝たないと進めない勝負");
                Assert.IsNotNull(d.skill, $"{d.opponent} の腕がある");
                string carId = d.ResolveCarId("kazahana");
                Assert.IsNotNull(CarCatalog.Find(carId), $"{d.opponent} の車 {carId} がある");
                StringAssert.Contains(d.opponent, d.Skill().name, "相手の名前が、画面に出る腕の名前に入る");
                Assert.AreNotSame(d.skill, d.Skill(), "腕は写しを渡す（元の決まりを書き換えない）");
            }
            Assert.AreEqual(3, drags, "沢井・坂巻・黒田");
            Assert.AreEqual(1, repays, "借りを返す画面が 1 回");
            foreach (string sec in new[] { "返す_半分", "返す_全部", "返す_返さない" })
                Assert.IsNotNull(s.Get(sec), $"借りを返す画面の鷲尾のひとこと「{sec}」がある");
            // 黒田は、プレイヤーと同じ車で走る（「同じ車でいい。腕の差を見せてやる」）。賭けるのは戸川の車なので、お金は動かない
            Assert.AreEqual("murakumo", StoryChapters.Kuroda.ResolveCarId("murakumo"));
            Assert.AreEqual("nowaki", StoryChapters.Kuroda.ResolveCarId("nowaki"));
            Assert.AreEqual(0, StoryChapters.Kuroda.stake);
            Assert.Greater(StoryChapters.Sakamaki.stake, StoryChapters.Sawai.stake, "2 本目の方が賭け金が大きい");
            // 線（走行ライン）の話は人物に言わせない（1 章と同じ決まり）
            foreach (StorySection sec in s.Sections.Values)
                foreach (StoryLine l in sec.lines)
                    StringAssert.DoesNotMatch("(?<!直)線", l.text, $"「{sec.name}」: 走行ラインの話を人物の台詞で言わない");
            StringAssert.Contains("ゼロヨン", s.Get("3_埠頭_黒田と灯").guide, "ゼロヨンの走り方はガイドで出す");
            Assert.AreEqual("2 章「埠頭」", StoryChapters.ChapterTitle(2));
        }

        [Test]
        public void 三章で使う場面が台詞のファイルにすべてあり_公式戦は3位までで罰則あり()
        {
            StoryScript s = StoryScript.Load(StoryChapters.Chapter3Script);
            Assert.Greater(s.Sections.Count, 0, "chapter3.txt を読める");
            int races = 0;
            foreach (StoryStep step in StoryChapters.Chapter3)
            {
                Assert.IsNotEmpty(step.Label, "開発用の一覧に出す説明がある");
                if (step.kind == StepKind.Talk) Assert.IsNotNull(s.Get(step.section), $"会話の場面「{step.section}」がある");
                if (step.kind != StepKind.Race) continue;
                races++;
                StoryRaceSpec r = step.race;
                foreach (string end in new[] { "_はじめ", "_最終周", "_罰則", "_勝ち", "_負け" })
                    Assert.IsNotNull(s.Get(r.lines + end), $"公式戦の台詞「{r.lines + end}」がある");
                Assert.AreEqual("CircuitRace", step.Scene);
                Assert.IsTrue(r.trackLimits, "公式戦（表）はコースアウトの罰則あり（7 節）");
                Assert.AreEqual(3, r.needPosition, "3 位まで（表彰台）で先へ");
                Assert.IsTrue(r.Passed(1) && r.Passed(3));
                Assert.IsFalse(r.Passed(4) || r.Passed(6) || r.Passed(0), "4 位より後ろ・完走できないと進めない");
                Assert.AreEqual(5, r.rivals.Length, "サーキットレースのシーンの相手は 5 台");
                var names = new System.Collections.Generic.HashSet<string>();
                foreach (StoryRival rival in r.rivals)
                {
                    Assert.IsTrue(names.Add(rival.name), $"相手の名前 {rival.name} は重ならない");
                    Assert.IsNotNull(CarCatalog.Find(rival.carId), $"{rival.name} の車 {rival.carId} がある");
                    Assert.AreEqual(rival.tier, Mocer.AI.AISkill.Tier(rival.tier).tier, $"{rival.name} の腕 {rival.tier} がある");
                }
            }
            Assert.AreEqual(1, races, "湾岸ジュニアカップ");
            // 工場の中古部品の場面（3 章の言い方）
            foreach (string id in StoryChapters.TuneParts)
                Assert.IsNotNull(s.Get("部品_" + id), $"部品の場面「部品_{id}」がある");
            // 線（走行ライン）の話は人物に言わせない（1 章と同じ決まり）。白線の話はガイドで
            foreach (StorySection sec in s.Sections.Values)
                foreach (StoryLine l in sec.lines)
                    StringAssert.DoesNotMatch("(?<!直)線", l.text, $"「{sec.name}」: 走行ラインの話を人物の台詞で言わない");
            StringAssert.Contains("3 秒", s.Get("2_湾岸_早乙女").guide, "公式戦の罰則はガイドで出す");
            Assert.AreEqual("3 章「表の扉」", StoryChapters.ChapterTitle(3));
            Assert.AreEqual(3, StoryChapters.LastChapter);
        }

        [Test]
        public void 三章のドリフト大会は_1周を2本で良いほう_1位で先へ_コースアウトは1回ごとに1割引き()
        {
            StoryScript s = StoryScript.Load(StoryChapters.Chapter3Script);
            int at = System.Array.FindIndex(StoryChapters.Chapter3, x => x.kind == StepKind.Contest);
            Assert.GreaterOrEqual(at, 0, "3 章にドリフト大会がある");
            StoryStep step = StoryChapters.Chapter3[at];
            StoryContestSpec c = step.contest;
            Assert.AreEqual("Circuit", step.Scene, "湾岸サーキットのコース（1 台ずつ走るので、サーキットレースのシーンではない）");
            StringAssert.Contains("ドリフト大会", step.Label);
            foreach (string end in new[] { "_はじめ", "_1本目", "_勝ち", "_負け" })
                Assert.IsNotNull(s.Get(c.lines + end), $"大会の台詞「{c.lines + end}」がある");
            Assert.AreEqual(2, c.runs, "2 本走る");
            Assert.AreEqual(1, c.laps, "1 本 = 湾岸 1 周");
            Assert.AreEqual(1, c.needPosition, "1 位（御堂に勝つ）で先へ");

            // 大会の前に、ドリフト向けの中古の部品を選ぶ。部品ごとの鷲尾のひとことがある
            StoryStep tune = StoryChapters.Chapter3[at - 2];
            Assert.AreEqual(StepKind.Tune, tune.kind, "大会の前に部品を付ける");
            CollectionAssert.AreEqual(StoryChapters.ContestTuneParts, tune.tuneParts);
            foreach (string id in StoryChapters.ContestTuneParts)
            {
                Assert.IsTrue(Mocer.Garage.PartCatalog.Find(id) != null || Mocer.Garage.PartCatalog.Tires.Exists(t => t.id == id), $"部品 {id} がある");
                Assert.IsNotNull(s.Get("部品_" + id), $"部品の場面「部品_{id}」がある");
            }
            // 大会のあと: 御堂がアメリカへ・鷲尾がお金を受け取らない
            Assert.AreEqual("6_湾岸_大会のあと", StoryChapters.Chapter3[at + 1].section);
            Assert.AreEqual("7_工場_おわり", StoryChapters.Chapter3[at + 2].section);
            Assert.AreEqual(at + 3, StoryChapters.Chapter3.Length, "3 章はここで終わる");
            StringAssert.Contains("お前の金は、お前の夢に使え", string.Join("\n", s.Get("7_工場_おわり").lines.ConvertAll(l => l.text)));
            StringAssert.Contains("1 割", s.Get("5_湾岸_大会").guide, "大会の罰則はガイドで出す");

            // 罰則: コースアウト（と R）1 回ごとに、その走りの点から 1 割引く
            Assert.AreEqual(10000, c.Final(10000, 0));
            Assert.AreEqual(9000, c.Final(10000, 1));
            Assert.AreEqual(8100, c.Final(10000, 2));
            Assert.Greater(c.Final(10000, 20), 0, "何回出ても 0 点にはならない");

            // 相手: 名前は重ならず、車と腕がある。点は AI が本当に走った点（2 本とも 0 より大きい）。2 本目は 1 本目より良い（測り方の決まり）
            var names = new System.Collections.Generic.HashSet<string>();
            StoryContestEntrant top = null;
            foreach (StoryContestEntrant e in c.entrants)
            {
                Assert.IsTrue(names.Add(e.name), $"名前 {e.name} は重ならない");
                Assert.IsNotNull(CarCatalog.Find(e.carId), $"{e.name} の車 {e.carId} がある");
                Assert.AreEqual(2, e.runs.Length, $"{e.name} は 2 本走る");
                Assert.Greater(e.runs[0].raw, 0, $"{e.name} の 1 本目の点がある（測った点を書く）");
                Assert.GreaterOrEqual(c.Final(e.runs[1]), c.Final(e.runs[0]), $"{e.name}: 2 本目は、16 本の低い順に 12 番目（1 本目は 5 番目）");
                if (top == null || c.BestOf(e, 2) > c.BestOf(top, 2)) top = e;
            }
            Assert.AreEqual("御堂", top.name, "いちばん点の高い相手は御堂（御堂に勝てば 1 位）");
            StoryContestEntrant mido = System.Array.Find(c.entrants, e => e.name == "御堂");
            Assert.AreEqual(MidoCar.CarId, mido.carId);
            Assert.AreEqual("SS", mido.tier, "御堂はいちばん上の腕");
            CollectionAssert.AreEqual(StoryChapters.MidoParts3, mido.parts);
            Assert.AreEqual(1f, mido.powerScale, "3 章の御堂の車は、力を元に戻した（1 章は ×0.6）");

            // 順位: プレイヤーのいちばん良い点で比べる。同じ点ならプレイヤーが上
            long best = c.BestOf(mido, 2);
            Assert.AreEqual(1, c.PlayerPosition(best + 1));
            Assert.AreEqual(1, c.PlayerPosition(best), "同じ点ならプレイヤーが上");
            Assert.AreEqual(2, c.PlayerPosition(best - 1), "御堂より低ければ 2 位以下");
            Assert.IsTrue(c.Passed(1));
            Assert.IsFalse(c.Passed(2), "2 位では進めない");
            Assert.AreEqual(c.entrants.Length + 1, c.PlayerPosition(0), "点が無ければ最下位");
        }

        [Test]
        public void 賭けに負けたら持っているお金から払い_足りない分は鷲尾への借りになる()
        {
            var p = new PlayerProfile { money = 15000 };
            p.story.debt = 60000;
            Assert.AreEqual(5000, StoryLogic.PayStake(p, 20000), "足りない 5000 円は借りに");
            Assert.AreEqual(0, p.money);
            Assert.AreEqual(65000, p.story.debt);
            Assert.AreEqual(20000, StoryLogic.PayStake(p, 20000), "お金が無くても走れて、全部が借りになる");
            Assert.AreEqual(0, p.money);
            Assert.AreEqual(85000, p.story.debt);
            p.money = 50000;
            Assert.AreEqual(0, StoryLogic.PayStake(p, 30000), "足りていれば借りは増えない");
            Assert.AreEqual(20000, p.money);
            Assert.AreEqual(85000, p.story.debt);
            Assert.AreEqual(0, StoryLogic.PayStake(p, 0), "賭け金 0（黒田との勝負）なら何も動かない");
            Assert.AreEqual(20000, p.money);
        }

        [Test]
        public void 借りを返す_半分は1000円単位で_返せるのは持っているお金と借りの少ない方まで()
        {
            var p = new PlayerProfile { money = 87500 };
            p.story.debt = 60000;
            Assert.AreEqual(43000, StoryLogic.HalfRepayment(p), "87500 の半分 43750 → 1000 円単位で 43000");
            Assert.AreEqual(43000, StoryLogic.Repay(p, StoryLogic.HalfRepayment(p)));
            Assert.AreEqual(44500, p.money);
            Assert.AreEqual(17000, p.story.debt);
            Assert.AreEqual(17000, StoryLogic.HalfRepayment(p), "借りより多くは返さない");
            Assert.AreEqual(17000, StoryLogic.Repay(p, 999999), "多く言っても、借りの分だけ");
            Assert.AreEqual(27500, p.money);
            Assert.AreEqual(0, p.story.debt);
            Assert.AreEqual(0, StoryLogic.Repay(p, 1000), "借りが無ければ返さない");
            Assert.AreEqual(0, StoryLogic.HalfRepayment(p));
            var poor = new PlayerProfile { money = 0 };
            poor.story.debt = 60000;
            Assert.AreEqual(0, StoryLogic.Repay(poor, 10000), "お金が無ければ返せない");
            Assert.AreEqual(60000, poor.story.debt);
        }
    }
}
