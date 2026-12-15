using System.Collections.Generic;
using System.IO;
using Mocer.Garage;
using Mocer.Save;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Story
{
    /// <summary>
    /// ストーリーのセーブまわりの決まり（画面を持たないので、テストで確かめやすい）。
    /// ストーリーとフリー走行は 1 つのセーブを使う。ストーリーを始めるとセーブを新しくし、前のセーブは別のファイルに残す
    /// （ユーザーが「1 つのセーブ・新しく始める（おすすめ）」を選んだ。2026-12-07）。
    /// </summary>
    public static class StoryLogic
    {
        /// <summary>前のセーブを残すファイルの名前（セーブと同じフォルダ）。</summary>
        public const string BackupFileName = "save_before_story.json";

        /// <summary>前のセーブを残す場所。すでにあれば上書きせず、日時を付けた名前にする。</summary>
        public static string BackupPath(string savePath)
        {
            string dir = Path.GetDirectoryName(savePath) ?? "";
            string path = Path.Combine(dir, BackupFileName);
            if (!File.Exists(path)) return path;
            return Path.Combine(dir, $"save_before_story_{System.DateTime.Now:yyyyMMdd_HHmmss}.json");
        }

        /// <summary>
        /// ストーリーの初めのセーブを作る。お金は 0、自分の車は無し（序章は鷲尾の Kaze 200T を借りて走る）。
        /// 設定（キー配置・補助・走行ライン・音量）だけは前のセーブから引き継ぐ。
        /// </summary>
        public static PlayerProfile NewStoryProfile(PlayerProfile old)
        {
            var p = new PlayerProfile
            {
                money = 0,
                currentCar = "",
                story = new StoryState { started = true, chapter = 0, step = 0 }
            };
            if (old != null)
            {
                p.keyboardLayout = old.keyboardLayout;
                p.driftAssist = old.driftAssist;
                p.showDrivingLine = old.showDrivingLine;
                p.masterVolume = old.masterVolume;
            }
            return p;
        }

        /// <summary>
        /// ストーリーを新しく始める。いまのセーブのファイルがあれば別の名前で残してから、初めのセーブにして保存する。
        /// 戻り値は、前のセーブを残したファイル（残すものが無ければ null）。
        /// </summary>
        public static string StartNewStory()
        {
            string savePath = GameProfile.CurrentPath;
            string backup = null;
            PlayerProfile old = GameProfile.Current;
            if (File.Exists(savePath))
            {
                GameProfile.Save(); // まだ書いていない変更があれば、先にファイルへ書いてから残す
                backup = BackupPath(savePath);
                File.Copy(savePath, backup);
                Debug.Log($"[Story] 前のセーブを残しました: {backup}");
            }
            GameProfile.Replace(NewStoryProfile(old));
            GameProfile.Save();
            return backup;
        }

        /// <summary>
        /// 序章の終わりに、工場の中古車から 1 台を選ぶ。お金は鷲尾に借りる（借りた額を story.debt に足す）。
        /// 選んだ車に乗る（パーツ無し・その車のセッティング・初めの色）。
        /// </summary>
        public static bool ChooseCar(PlayerProfile p, string carId)
        {
            CarModel model = CarCatalog.Models.Find(m => m.id == carId);
            if (model == null || p.HasCar) return false;
            CarSpec spec = model.create();
            p.currentCar = carId;
            p.ownedParts = new List<string>();
            p.installedParts = new List<string>();
            p.tireCompound = "sport";
            p.tuning = TuningSetup.FromSpec(spec);
            p.tires = new List<TireState>();
            p.paint = model.defaultPaint;
            p.rim = 0;
            p.wingStyle = 0;
            Object.DestroyImmediate(spec);
            p.story.debt += model.price;
            return true;
        }

        // ---- お金（2 章の賭けのゼロヨンと、鷲尾への借金。2026-12-16） ----

        /// <summary>
        /// 賭けに負けて、賭け金を払う。持っているお金から払い、足りない分は鷲尾への借り（story.debt）に足す
        /// （お金が無くても走れて、先へ進めなくなることはない。2026-12-16 ユーザーが決めた）。
        /// 戻り値は、借りに足した額（足りていれば 0）。
        /// </summary>
        public static long PayStake(PlayerProfile p, long stake)
        {
            if (stake <= 0) return 0;
            long fromMoney = System.Math.Min(System.Math.Max(p.money, 0), stake);
            p.money -= fromMoney;
            long borrowed = stake - fromMoney;
            p.story.debt += borrowed;
            return borrowed;
        }

        /// <summary>
        /// 鷲尾への借金を返す。返せるのは、持っているお金と借金の少ない方まで。戻り値は、本当に返した額。
        /// </summary>
        public static long Repay(PlayerProfile p, long amount)
        {
            long pay = System.Math.Max(0, System.Math.Min(amount, System.Math.Min(p.money, p.story.debt)));
            p.money -= pay;
            p.story.debt -= pay;
            return pay;
        }

        /// <summary>借金を返す画面の「半分を返す」の額（持っているお金の半分。1000 円単位に切り捨て、借金より多くはしない）。</summary>
        public static long HalfRepayment(PlayerProfile p)
        {
            long half = System.Math.Max(0, p.money) / 2 / 1000 * 1000;
            return System.Math.Min(half, p.story.debt);
        }

        // ---- 開発用: ストーリーを途中から（2026-12-09、ユーザー: 「開発中として、ストーリーを途中からやれる機能が欲しいです」） ----

        /// <summary>途中から始めるとき、1 章の大門 1 回目より後なら持たせるお金（それまでの賞金くらい。中古部品が 2〜3 個買える）。</summary>
        public const long DevChapter1Money = 36000;

        /// <summary>
        /// 開発用: ストーリーを、その章のその出来事から始められるセーブにする（保存もする）。
        ///  ・いまのセーブがストーリーのセーブでなければ（フリー走行のセーブ）、「はじめから」と同じく別のファイルに残してから新しくする。
        ///    ストーリーのセーブなら、残さずに上書きする（試すたびに残すファイルが増えないように）
        ///  ・序章の車選びより後から始めるときは、carId の車を選んだことにする（鷲尾への借りも付く）
        ///  ・1 章の大門 1 回目より後から始めるときは、DevChapter1Money を持たせる
        /// 戻り値は、前のセーブを残したファイル（残さなければ null）。
        /// </summary>
        public static string StartAt(int chapter, int step, string carId)
        {
            string backup = null;
            PlayerProfile old = GameProfile.Current;
            if (old == null || !old.story.started) backup = StartNewStory();
            else
            {
                GameProfile.Replace(NewStoryProfile(old));
            }
            PlayerProfile p = GameProfile.Current;
            chapter = Mathf.Clamp(chapter, 0, StoryChapters.LastChapter);
            step = Mathf.Clamp(step, 0, Mathf.Max(0, StoryChapters.Steps(chapter).Length - 1));
            p.story.chapter = chapter;
            p.story.step = step;
            p.story.lastWon = false;
            if (AfterCarChoice(chapter, step)) ChooseCar(p, string.IsNullOrEmpty(carId) ? StarterCars()[0].id : carId);
            if (chapter == 1 && step > System.Array.FindIndex(StoryChapters.Chapter1, s => s.battle == StoryChapters.Daimon1))
                p.money = DevChapter1Money;
            if (chapter >= 2) p.money = DevChapter1Money; // 1 章の賞金くらい（2 章は、そこから賭けで増やす）
            GameProfile.Save();
            return backup;
        }

        /// <summary>その出来事は、序章の車選びより後か（自分の車が要るか）。</summary>
        public static bool AfterCarChoice(int chapter, int step)
        {
            if (chapter > 0) return true;
            int choose = System.Array.FindIndex(StoryChapters.Prologue, s => s.kind == StepKind.ChooseCar);
            return step > choose;
        }

        /// <summary>序章で選べる車（区分「はじめ」の車。値段の安い順）。</summary>
        public static List<CarModel> StarterCars()
        {
            var list = CarCatalog.Models.FindAll(m => m.grade == CarCatalog.GradeStarter);
            list.Sort((a, b) => a.price.CompareTo(b.price));
            return list;
        }

        /// <summary>フリー走行ができるか（自分の車を持っていれば。ストーリーの序章で車を選ぶまではできない）。</summary>
        public static bool CanFreePlay(PlayerProfile p) => p.HasCar;
    }
}
