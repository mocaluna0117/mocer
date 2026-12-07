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
