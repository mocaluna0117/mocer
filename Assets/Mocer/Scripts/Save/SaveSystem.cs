using System;
using System.IO;
using UnityEngine;

namespace Mocer.Save
{
    /// <summary>
    /// セーブデータの読み書き。
    ///
    ///  ・保存場所は Application.persistentDataPath（Mac なら ~/Library/Application Support/会社名/製品名/）
    ///  ・書き込み中に終了しても壊れないよう、いったん別のファイルに書いてから置き換える
    ///  ・読めないファイル（壊れている）は .broken を付けて残し、新しいデータで始める
    /// </summary>
    public static class SaveSystem
    {
        public const string FileName = "save.json";

        public static string DefaultPath => Path.Combine(Application.persistentDataPath, FileName);

        /// <summary>ゲームの名前を変える前（RaceGame）のセーブの場所。</summary>
        public static string LegacyPath
        {
            get
            {
                DirectoryInfo parent = Directory.GetParent(Application.persistentDataPath);
                return parent == null ? null : Path.Combine(parent.FullName, "RaceGame", FileName);
            }
        }

        /// <summary>
        /// 新しい場所にセーブが無く、名前を変える前の場所にあれば、新しい場所へ写す（元のファイルは残す）。
        /// 写したら true。
        /// </summary>
        public static bool MigrateLegacy(string newPath, string legacyPath)
        {
            if (string.IsNullOrEmpty(legacyPath) || File.Exists(newPath) || !File.Exists(legacyPath)) return false;
            if (Path.GetFullPath(newPath) == Path.GetFullPath(legacyPath)) return false;
            try
            {
                string dir = Path.GetDirectoryName(newPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.Copy(legacyPath, newPath);
                Debug.Log($"[Save] 前の名前のときのセーブを引き継ぎました: {legacyPath} → {newPath}");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Save] 前のセーブを引き継げませんでした: {e.Message}");
                return false;
            }
        }

        public static PlayerProfile Load(string path)
        {
            if (!File.Exists(path)) return new PlayerProfile();
            try
            {
                string json = File.ReadAllText(path);
                var profile = JsonUtility.FromJson<PlayerProfile>(json);
                if (profile == null) throw new InvalidDataException("空のデータ");
                if (profile.records == null) profile.records = new System.Collections.Generic.List<EventRecord>();
                if (profile.tires == null) profile.tires = new System.Collections.Generic.List<Mocer.Vehicle.TireState>();
                if (profile.ownedParts == null) profile.ownedParts = new System.Collections.Generic.List<string>();
                if (profile.installedParts == null) profile.installedParts = new System.Collections.Generic.List<string>();
                if (profile.tuning == null) profile.tuning = new Mocer.Garage.TuningSetup();
                if (string.IsNullOrEmpty(profile.tireCompound)) profile.tireCompound = "sport";
                if (string.IsNullOrEmpty(profile.currentCar)) profile.currentCar = Mocer.Vehicle.CarCatalog.StarterId;
                if (profile.storedCars == null) profile.storedCars = new System.Collections.Generic.List<StoredCar>();
                foreach (StoredCar c in profile.storedCars)
                {
                    if (c.ownedParts == null) c.ownedParts = new System.Collections.Generic.List<string>();
                    if (c.installedParts == null) c.installedParts = new System.Collections.Generic.List<string>();
                    if (c.tires == null) c.tires = new System.Collections.Generic.List<Mocer.Vehicle.TireState>();
                    if (c.tuning == null) c.tuning = new Mocer.Garage.TuningSetup();
                    if (string.IsNullOrEmpty(c.tireCompound)) c.tireCompound = "sport";
                }
                return profile;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MOCER] セーブデータを読めませんでした。新しいデータで始めます（元のファイルは .broken として残します）: {e.Message}");
                try { File.Copy(path, path + ".broken", true); } catch { /* 残せなくても続ける */ }
                return new PlayerProfile();
            }
        }

        public static void Save(PlayerProfile profile, string path)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(profile, true));
            if (!File.Exists(path))
            {
                File.Move(temp, path);
                return;
            }
            try
            {
                File.Replace(temp, path, null); // 置き換えは一度に行われるので、途中で止まっても壊れない
            }
            catch (Exception)
            {
                // 置き換えが使えない環境では、消してから移す
                File.Delete(path);
                File.Move(temp, path);
            }
        }
    }

    /// <summary>
    /// いま遊んでいるプレイヤーのセーブデータ。どのシーンからでも GameProfile.Current で使える。
    /// 初めて使ったときに読み込み、Save() で保存する。
    /// </summary>
    public static class GameProfile
    {
        static PlayerProfile current;
        static string loadedPath;

        /// <summary>保存先を変える（テストで、本物のセーブを書き換えないようにするため）。null なら通常の場所。</summary>
        public static string PathOverride
        {
            get => pathOverride;
            set
            {
                pathOverride = value;
                current = null; // 次に使うとき、新しい場所から読み直す
            }
        }
        static string pathOverride;

        public static string CurrentPath => pathOverride ?? SaveSystem.DefaultPath;

        /// <summary>お金が変わったとき（表示の更新用）。</summary>
        public static event Action Changed;

        public static PlayerProfile Current
        {
            get
            {
                if (current == null || loadedPath != CurrentPath)
                {
                    // ふだんの保存場所を使うときだけ、名前を変える前のセーブを引き継ぐ（テストの一時ファイルでは何もしない）
                    if (pathOverride == null) SaveSystem.MigrateLegacy(SaveSystem.DefaultPath, SaveSystem.LegacyPath);
                    loadedPath = CurrentPath;
                    current = SaveSystem.Load(loadedPath);
                }
                return current;
            }
        }

        public static void Save()
        {
            SaveSystem.Save(Current, CurrentPath);
            Changed?.Invoke();
        }

        /// <summary>セーブの中身をまるごと入れ替える（ストーリーを新しく始めるとき）。保存はしないので、続けて Save() を呼ぶ。</summary>
        public static void Replace(PlayerProfile profile)
        {
            loadedPath = CurrentPath;
            current = profile;
        }

        /// <summary>読み込み直す（テスト用）。</summary>
        public static void Reload()
        {
            current = null;
        }

        public static void NotifyChanged()
        {
            Changed?.Invoke();
        }
    }
}
