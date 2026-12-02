using System.IO;
using NUnit.Framework;
using Mocer.Save;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>テストの間は、セーブデータを一時的な場所に書く（本物のセーブデータを書き換えないため）。</summary>
    [SetUpFixture]
    public class TestProfileIsolationEditMode
    {
        [OneTimeSetUp]
        public void Before()
        {
            string path = Path.Combine(Application.temporaryCachePath, "test_save_editmode.json");
            if (File.Exists(path)) File.Delete(path);
            GameProfile.PathOverride = path;
            // 走りの記録も、本物の記録のフォルダに書かない（記録のテストは、自分で一時フォルダに切り替えて使う）
            Mocer.Controls.DriveRecorder.Enabled = false;
            Mocer.Controls.DriveRecorder.FolderOverride = Path.Combine(Application.temporaryCachePath, "test_drive_logs");
        }

        [OneTimeTearDown]
        public void After()
        {
            GameProfile.PathOverride = null;
            Mocer.Controls.DriveRecorder.Enabled = true;
            Mocer.Controls.DriveRecorder.FolderOverride = null;
        }
    }
}
