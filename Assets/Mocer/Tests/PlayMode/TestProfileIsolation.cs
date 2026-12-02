using System.IO;
using NUnit.Framework;
using Mocer.Save;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>
    /// テストの間は、セーブデータを一時的な場所に書く（本物のセーブデータを書き換えないため）。
    /// この名前空間のすべてのテストの前後で1回ずつ動く。
    /// </summary>
    [SetUpFixture]
    public class TestProfileIsolation
    {
        public static string TestSavePath => Path.Combine(Application.temporaryCachePath, "test_save_playmode.json");

        [OneTimeSetUp]
        public void Before()
        {
            if (File.Exists(TestSavePath)) File.Delete(TestSavePath);
            GameProfile.PathOverride = TestSavePath;
            // テストで車が走るたびにスピーカーから音が出ないようにする
            Mocer.Audio.GameAudio.ForceMute = true;
            AudioListener.volume = 0f;
            // 走りの記録も、本物の記録のフォルダに書かない（記録のテストは、自分で一時フォルダに切り替えて使う）
            Mocer.Controls.DriveRecorder.Enabled = false;
            Mocer.Controls.DriveRecorder.FolderOverride = TestDriveLogFolder;
        }

        public static string TestDriveLogFolder => Path.Combine(Application.temporaryCachePath, "test_drive_logs");

        /// <summary>テスト用のセーブを消して、最初の状態（パーツなし・初期の所持金）に戻す。</summary>
        public static void ClearSave()
        {
            if (File.Exists(TestSavePath)) File.Delete(TestSavePath);
            GameProfile.Reload();
        }

        [OneTimeTearDown]
        public void After()
        {
            GameProfile.PathOverride = null;
            Mocer.Audio.GameAudio.ForceMute = false;
            Mocer.Controls.DriveRecorder.Enabled = true;
            Mocer.Controls.DriveRecorder.FolderOverride = null;
        }
    }
}
