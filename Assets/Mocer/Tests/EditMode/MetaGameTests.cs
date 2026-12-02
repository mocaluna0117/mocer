using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Mocer.Controls;
using Mocer.Race;
using Mocer.Save;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mocer.Tests
{
    /// <summary>セーブ・ドリフト採点・ランクと賞金・キー配置のテスト。</summary>
    public class MetaGameTests
    {
        string dir;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Application.temporaryCachePath, "savetest_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        // ---- セーブ ----------------------------------------------------------------

        [Test]
        public void 名前を変える前のセーブは_新しい場所が空のときだけ写して引き継ぐ()
        {
            string legacy = Path.Combine(dir, "RaceGame", "save.json");
            string fresh = Path.Combine(dir, "MOCER", "save.json");
            Directory.CreateDirectory(Path.GetDirectoryName(legacy));
            var old = new PlayerProfile();
            old.Earn(77777);
            SaveSystem.Save(old, legacy);

            Assert.IsTrue(SaveSystem.MigrateLegacy(fresh, legacy), "新しい場所が空なら写す");
            Assert.AreEqual(old.money, SaveSystem.Load(fresh).money, "所持金などがそのまま引き継がれる");
            Assert.IsTrue(File.Exists(legacy), "元のセーブは消さずに残す");

            var newer = SaveSystem.Load(fresh);
            newer.Earn(1);
            SaveSystem.Save(newer, fresh);
            Assert.IsFalse(SaveSystem.MigrateLegacy(fresh, legacy), "新しい場所にセーブがあれば上書きしない");
            Assert.AreEqual(old.money + 1, SaveSystem.Load(fresh).money);
            Assert.IsFalse(SaveSystem.MigrateLegacy(Path.Combine(dir, "x", "save.json"), Path.Combine(dir, "none", "save.json")), "前のセーブが無ければ何もしない");
        }

        [Test]
        public void セーブして読み込むと同じ内容に戻る()
        {
            string path = Path.Combine(dir, "save.json");
            var profile = new PlayerProfile();
            profile.Earn(12345);
            profile.keyboardLayout = "zx";
            EventRecord r = profile.RecordFor("touge_kirizaka_ta");
            r.bestTime = 78.5f;
            r.bestRank = "A";
            r.runs = 3;
            for (int i = 0; i < 4; i++) profile.tires.Add(new TireState { wear = 0.1f * i, temperature = 60f });
            SaveSystem.Save(profile, path);
            SaveSystem.Save(profile, path); // 2回目は置き換え

            PlayerProfile loaded = SaveSystem.Load(path);
            Assert.AreEqual(PlayerProfile.StartingMoney + 12345, loaded.money);
            Assert.AreEqual(12345, loaded.totalEarned);
            Assert.AreEqual("zx", loaded.keyboardLayout);
            Assert.AreEqual(78.5f, loaded.FindRecord("touge_kirizaka_ta").bestTime, 1e-4f);
            Assert.AreEqual("A", loaded.FindRecord("touge_kirizaka_ta").bestRank);
            Assert.AreEqual(4, loaded.tires.Count);
            Assert.AreEqual(0.3f, loaded.tires[3].wear, 1e-4f);
            Assert.IsFalse(File.Exists(path + ".tmp"), "一時ファイルが残らない");
        }

        [Test]
        public void セーブが無ければ初期の所持金で始まる()
        {
            PlayerProfile profile = SaveSystem.Load(Path.Combine(dir, "none.json"));
            Assert.AreEqual(PlayerProfile.StartingMoney, profile.money);
            Assert.IsEmpty(profile.records);
        }

        [Test]
        public void 壊れたセーブは残したうえで_新しいデータで始まる()
        {
            string path = Path.Combine(dir, "save.json");
            File.WriteAllText(path, "{ これはJSONではない");
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            PlayerProfile profile = SaveSystem.Load(path);
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
            Assert.AreEqual(PlayerProfile.StartingMoney, profile.money);
            Assert.IsTrue(File.Exists(path + ".broken"), "壊れたファイルは .broken として残る");
        }

        [Test]
        public void お金が足りなければ払えない()
        {
            var profile = new PlayerProfile { money = 10000 };
            Assert.IsFalse(profile.TrySpend(15000));
            Assert.AreEqual(10000, profile.money);
            Assert.IsTrue(profile.TrySpend(10000));
            Assert.AreEqual(0, profile.money);
        }

        [Test]
        public void イベントの記録は1つだけ作られる()
        {
            var profile = new PlayerProfile();
            profile.RecordFor("a").runs++;
            profile.RecordFor("a").runs++;
            Assert.AreEqual(1, profile.records.Count);
            Assert.AreEqual(2, profile.FindRecord("a").runs);
            Assert.IsNull(profile.FindRecord("b"));
        }

        // ---- ドリフト採点 --------------------------------------------------------------

        static void Feed(DriftScorer s, float seconds, float angle, float speed, bool offTrack = false, float dt = 0.01f)
        {
            for (int i = 0; i < Mathf.RoundToInt(seconds / dt); i++) s.Update(dt, angle, speed, offTrack, false);
        }

        [Test]
        public void 角度が浅いか遅いときは点が入らない()
        {
            var s = new DriftScorer();
            Feed(s, 3f, 8f, 80f);   // 角度が浅い
            Feed(s, 3f, 35f, 15f);  // 遅い
            s.Finish();
            Assert.AreEqual(0, s.Total);
        }

        [Test]
        public void ドリフトを続けると点が貯まり_やめて少したつと確定する()
        {
            var s = new DriftScorer();
            Feed(s, 5f, 40f, 80f);
            Assert.IsTrue(s.ChainActive);
            Assert.AreEqual(0, s.Total, "続いている間はまだ確定しない");
            Assert.Greater(s.PendingPoints, 4000);
            Feed(s, 0.5f, 0f, 80f);
            Assert.IsTrue(s.ChainActive, "少しの間は連続が続く（つなげられる）");
            Feed(s, 1f, 0f, 80f);
            Assert.IsFalse(s.ChainActive, "1.2秒たつと確定");
            // 5秒・80km/h・40度: 1000点/秒 × 5秒 × 倍率(1→1.5の平均くらい)
            Assert.That(s.Total, Is.InRange(5000, 8000));
        }

        [Test]
        public void 切り返すと倍率が上がる()
        {
            var a = new DriftScorer();
            Feed(a, 4f, 40f, 80f);
            var b = new DriftScorer();
            Feed(b, 2f, 40f, 80f);
            Feed(b, 2f, -40f, 80f); // 反対向きへ切り返す
            Assert.Greater(b.Multiplier, a.Multiplier + 0.4f);
        }

        [Test]
        public void 壁に当たるとその連続の点は0になる()
        {
            var s = new DriftScorer();
            Feed(s, 4f, 40f, 80f);
            Assert.AreEqual(DriftEvent.ChainFailed, s.Update(0.01f, 40f, 80f, false, true));
            Assert.AreEqual("壁に接触", s.LastFailReason);
            s.Finish();
            Assert.AreEqual(0, s.Total);
        }

        [Test]
        public void スピンやコースアウトでも失敗になる()
        {
            var spin = new DriftScorer();
            Feed(spin, 2f, 40f, 60f);
            Assert.AreEqual(DriftEvent.ChainFailed, spin.Update(0.01f, 120f, 40f, false, false));
            Assert.AreEqual("スピン", spin.LastFailReason);

            var off = new DriftScorer();
            Feed(off, 2f, 40f, 60f);
            Assert.AreEqual(DriftEvent.ChainFailed, off.Update(0.01f, 40f, 60f, true, false));
            Assert.AreEqual("コースアウト", off.LastFailReason);
        }

        [Test]
        public void 角度は35から50度で一番点が高い()
        {
            var s = new DriftScorer();
            Assert.AreEqual(0f, s.AngleFactor(12f), 1e-4f);
            Assert.AreEqual(1f, s.AngleFactor(40f), 1e-4f);
            Assert.Less(s.AngleFactor(20f), 1f);
            Assert.Less(s.AngleFactor(70f), 1f);
            Assert.Greater(DriftScorer.SpeedFactor(120f), DriftScorer.SpeedFactor(60f));
        }

        // ---- ランクと賞金 --------------------------------------------------------------

        [Test]
        public void タイムアタックは速いほど_ドリフトは点が高いほど良いランク()
        {
            List<CourseEvent> events = EventCatalog.For(TrackLibrary.CreateTouge());
            CourseEvent ta = events.Find(e => e.mode == EventMode.TimeAttack);
            CourseEvent drift = events.Find(e => e.mode == EventMode.Drift);
            Assert.AreEqual(Rank.S, ta.Evaluate(ta.thresholdS - 1f, true));
            Assert.AreEqual(Rank.A, ta.Evaluate(ta.thresholdA - 0.1f, true));
            Assert.AreEqual(Rank.B, ta.Evaluate(ta.thresholdB, true));
            Assert.AreEqual(Rank.C, ta.Evaluate(999f, true));
            Assert.AreEqual(Rank.None, ta.Evaluate(60f, false), "無効な走行はランクなし");
            Assert.AreEqual(Rank.S, drift.Evaluate(drift.thresholdS + 1f, true));
            Assert.AreEqual(Rank.C, drift.Evaluate(0f, true));
            Assert.Greater(ta.Prize(Rank.S), ta.Prize(Rank.A));
            Assert.Greater(ta.Prize(Rank.C), 0);
            Assert.AreEqual(0, ta.Prize(Rank.None));
            Assert.AreEqual(TrackLibrary.TougeId + "_ta", ta.id, "記録の名前はコースの識別名から作る");
        }

        [Test]
        public void 延ばす前の古い峠のシーンでは_古い基準と記録の名前のまま()
        {
            // シーンを作り直すまでは、シーンに保存された古い設計図（識別名 touge_kirizaka）が使われる
            TrackDefinition old = TrackLibrary.CreateTouge();
            old.id = TrackLibrary.OldTougeId;
            CourseEvent oldTa = EventCatalog.For(old).Find(e => e.mode == EventMode.TimeAttack);
            Assert.AreEqual("touge_kirizaka_ta", oldTa.id);
            Assert.AreEqual(74f, oldTa.thresholdS, "古い峠（約1.8km）の基準");

            old.id = ""; // 識別名が無いもっと古い設計図も、古い峠として扱う
            Assert.AreEqual("touge_kirizaka_ta", EventCatalog.For(old).Find(e => e.mode == EventMode.TimeAttack).id);

            CourseEvent newTa = EventCatalog.For(TrackLibrary.CreateTouge()).Find(e => e.mode == EventMode.TimeAttack);
            Assert.Greater(newTa.thresholdS, oldTa.thresholdB, "延ばした峠は基準のタイムも長い");
            Assert.Greater(newTa.Prize(Rank.S), oldTa.Prize(Rank.S), "長くなったぶん賞金も多い");
        }

        // ---- キー配置 ------------------------------------------------------------------

        [Test]
        public void どのキー配置も全部の操作にキーがあり_同じキーを2つの操作に使わない()
        {
            // ほかの機能で使っているキー（配置と重なってはいけない）
            var reserved = new HashSet<Key>
            {
                Key.E, Key.Q, Key.M, Key.R, Key.N, Key.K, Key.T, Key.H, Key.Tab, Key.Enter, Key.NumpadEnter,
                Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9
            };
            foreach (KeyboardLayout layout in KeyboardLayouts.All)
            {
                foreach (Key[] group in new[] { layout.steerLeft, layout.steerRight, layout.throttle, layout.brake, layout.handbrake, layout.clutch })
                    Assert.IsNotEmpty(group, layout.displayName);
                var used = new HashSet<Key>();
                foreach (Key k in layout.AllKeys())
                {
                    Assert.IsTrue(used.Add(k), $"{layout.displayName}: {k} が2つの操作に使われている");
                    Assert.IsFalse(reserved.Contains(k), $"{layout.displayName}: {k} はほかの機能で使っている");
                }
            }
            Assert.AreEqual("space_brake", KeyboardLayouts.Default.id, "最初は Space=ブレーキ");
            Assert.AreEqual(Key.Space, KeyboardLayouts.Default.brake[0]);
            Assert.AreEqual(KeyboardLayouts.Default, KeyboardLayouts.Find("存在しない名前"));
            Assert.AreEqual(KeyboardLayouts.All[1], KeyboardLayouts.Next(KeyboardLayouts.All[0]));
            Assert.AreEqual(KeyboardLayouts.All[0], KeyboardLayouts.Next(KeyboardLayouts.All[KeyboardLayouts.All.Length - 1]));
        }
    }
}
