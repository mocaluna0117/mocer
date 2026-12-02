using System.IO;
using System.Linq;
using NUnit.Framework;
using Mocer.Controls;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>走りの記録（DriveRecorder）の、古いファイルを消す処理のテスト。</summary>
    public class DriveRecorderFileTests
    {
        [Test]
        public void 走りの記録は_新しいものから決まった数だけ残す()
        {
            string folder = Path.Combine(Application.temporaryCachePath, "test_drive_logs_cleanup");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            try
            {
                // 20 個の記録（ファイル名の日時が新しいほど後）と、記録ではないファイルを置く
                for (int i = 0; i < 20; i++) File.WriteAllText(Path.Combine(folder, $"20261202_1200{i:00}_Touge.csv"), "x");
                File.WriteAllText(Path.Combine(folder, "memo.txt"), "x");

                DriveRecorder.DeleteOldFiles(folder, 14);

                string[] left = Directory.GetFiles(folder, "*.csv").Select(Path.GetFileName).OrderBy(n => n).ToArray();
                Assert.AreEqual(14, left.Length, "14 個だけ残る");
                Assert.AreEqual("20261202_120006_Touge.csv", left[0], "古い 6 個が消える");
                Assert.AreEqual("20261202_120019_Touge.csv", left[13], "いちばん新しいものは残る");
                Assert.IsTrue(File.Exists(Path.Combine(folder, "memo.txt")), "記録ではないファイルは消さない");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
