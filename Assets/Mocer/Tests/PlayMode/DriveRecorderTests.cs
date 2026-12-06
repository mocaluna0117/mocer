using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Mocer.Controls;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.TestTools;

namespace Mocer.Tests
{
    /// <summary>走りの記録（DriveRecorder）が、プレイヤーの車で CSV を書けるかのテスト。一時フォルダに書く。</summary>
    public class DriveRecorderTests
    {
        [UnityTest]
        public IEnumerator プレイヤーの車の走りが_印や出来事と一緒にCSVに記録される()
        {
            string folder = Path.Combine(Application.temporaryCachePath, "test_drive_logs_record");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            string savedFolder = DriveRecorder.FolderOverride;
            DriveRecorder.Enabled = true;
            DriveRecorder.FolderOverride = folder;

            CarSpec spec = CarSpecFactory.CreateFRTurboCoupe();
            GameObject go = null;
            string path = null;
            try
            {
                VehicleController car = CarFactory.Create(spec, withVisuals: false);
                go = car.gameObject;
                go.AddComponent<PlayerDriverInput>(); // 記録の部品は、ここで自動で付く
                var recorder = go.GetComponent<DriveRecorder>();
                Assert.IsNotNull(recorder, "プレイヤーの車には記録の部品が付く");

                for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
                recorder.AddMark();
                recorder.AddEvent("reset");
                for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
                path = recorder.FilePath;
                Object.Destroy(go); // シーンを抜けたときと同じく、壊すとファイルが閉じる
                go = null;
                yield return null;
            }
            finally
            {
                if (go != null) Object.Destroy(go);
                Object.Destroy(spec);
                DriveRecorder.Enabled = false;
                DriveRecorder.FolderOverride = savedFolder;
            }

            Assert.IsNotNull(path, "ファイルが作られる");
            Assert.IsTrue(File.Exists(path), "ファイルが残る");
            string[] lines = File.ReadAllLines(path);
            Directory.Delete(folder, true);

            Assert.IsTrue(lines[0].StartsWith("# MOCER 走りの記録"), "先頭に説明がある");
            Assert.IsTrue(lines.Any(l => l.StartsWith("# 試しの設定: アッカーマン率")), "試しの設定の値が残る");
            string[] header = lines.First(l => l.StartsWith("t,")).Split(',');
            string[][] rows = lines.Where(l => !l.StartsWith("#") && !l.StartsWith("t,")).Select(l => l.Split(',')).ToArray();
            int markCol = System.Array.IndexOf(header, "mark"), evCol = System.Array.IndexOf(header, "ev");

            Debug.Log($"[RECORD] {rows.Length} 行, 列 {header.Length} 個: {Path.GetFileName(path)}");
            Assert.That(rows.Length, Is.InRange(25, 40), "1 秒に 50 回（0.6 秒ぶん）書く");
            Assert.IsTrue(rows.All(r => r.Length == header.Length), "どの行も列の数がそろっている");
            Assert.AreEqual(1, rows.Count(r => r[markCol] == "1"), "印が 1 つ書かれる");
            Assert.AreEqual(1, rows.Count(r => r[evCol] == "reset"), "出来事が書かれる");
        }
    }
}
