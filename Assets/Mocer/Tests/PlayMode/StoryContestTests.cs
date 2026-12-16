using System.Collections;
using NUnit.Framework;
using Mocer.AI;
using Mocer.Controls;
using Mocer.Core;
using Mocer.Environment;
using Mocer.Hud;
using Mocer.Race;
using Mocer.Save;
using Mocer.Story;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Mocer.Tests
{
    /// <summary>
    /// 3 章「表の扉」の公式のドリフト大会（StoryContest）:
    ///  ・途中から始めると、湾岸のコースがドリフトの採点・1 周・昼で始まり、右上に順位表（相手の 1 本目の点）が出る
    ///  ・1 本を走り終えると、点とコースアウトの回数が大会に入る（本当に走らせて確かめる）。少しあとに 2 本目が始まり、相手の 2 本目も見える
    ///  ・2 本のいちばん良い点で 1 位でなければ先へ進めない（Enter でもう一度）。1 位なら賞金が出て、少しあとに次の会話へ
    /// </summary>
    public class StoryContestTests
    {
        const float Dt = 0.01f;
        SimulationMode previousMode;

        [SetUp]
        public void SetUp()
        {
            previousMode = Physics.simulationMode;
            TestProfileIsolation.ClearSave();
            StoryDirector.AutoSkipTalk = false;
            StoryDirector.AutoFinishDrive = false;
            StoryDirector.AutoChooseCar = null;
            GameMessages.Post("", 0f); // 前のテストのお知らせを消す（撮る画面に残らないように）
        }

        [TearDown]
        public void TearDown()
        {
            if (StoryDirector.Current != null) Object.Destroy(StoryDirector.Current.gameObject);
            StoryDirector.AutoSkipTalk = false;
            StoryDirector.AutoFinishDrive = false;
            Physics.simulationMode = previousMode;
            GamePause.Set(false);
            Time.timeScale = 1f;
            AudioListener.volume = 0f; // テスト中は音を出さない
            TestProfileIsolation.ClearSave();
        }

        static IEnumerator WaitUntil(System.Func<bool> done, float seconds, string what)
        {
            float t = 0f;
            int frames = 0;
            float game = 0f;
            while (!done() && t < seconds)
            {
                t += Time.unscaledDeltaTime;
                game += Time.deltaTime;
                frames++;
                yield return null;
            }
            StoryContest c = StoryContest.Current;
            if (!done() && c != null)
            {
                // 調べ用: 大会の中の時計と、台詞の箱の残り時間
                var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                object between = typeof(StoryContest).GetField("betweenTimer", flags)?.GetValue(c);
                object box = typeof(StoryContest).GetField("lineBox", flags)?.GetValue(c);
                object left = box?.GetType().GetField("lineLeft", flags)?.GetValue(box);
                object queue = box?.GetType().GetField("lines", flags)?.GetValue(box);
                Debug.Log($"[SCENARIO] 大会の待ちの調べ: ゲームの時間 {game:0.00} 秒・betweenTimer {between}・台詞の残り {left}・順番待ち {(queue as System.Collections.ICollection)?.Count}・"
                          + $"いまの台詞 {c.Showing?.text}・enabled {c.enabled}・active {c.gameObject.activeInHierarchy}");
            }
            Assert.IsTrue(done(), $"{what}（{t:0.0} 秒・{frames} フレーム待った。timeScale {Time.timeScale}・"
                + (c != null ? $"2 本目を待っている {c.WaitingNextRun}・台詞が終わった {c.LinesIdle}・走り終わり {(c.Session != null && c.Session.Result != null)}" : "大会なし") + "）");
        }

        static int ContestStep => System.Array.FindIndex(StoryChapters.Chapter3, x => x.kind == StepKind.Contest);

        [UnityTest]
        [Timeout(600000)]
        public IEnumerator 開発用の途中からで_三章のドリフト大会が始まり_1本ずつ点が入り_1位なら次の会話へ()
        {
            StoryLogic.StartAt(3, ContestStep, "kazahana");
            StoryDirector director = StoryDirector.Begin();
            yield return WaitUntil(() => director.Contest != null && director.Contest.Session != null, 30f, "ドリフト大会が始まる");
            yield return null;
            yield return null;
            Assert.AreEqual("Circuit", SceneManager.GetActiveScene().name);
            StoryContest contest = director.Contest;
            CourseSession session = contest.Session;
            StoryContestSpec spec = StoryChapters.WanganDrift;

            // 大会の決まりが入っている
            Assert.IsTrue(session.storyMode, "ストーリーの走り（記録と賞金を付けない・Enter と Tab を使わない）");
            Assert.AreEqual(EventMode.Drift, session.Mode, "ドリフトの採点");
            Assert.AreEqual(spec.laps, session.Laps, "1 本 = 湾岸 1 周");
            WeatherSystem weather = Object.FindAnyObjectByType<WeatherSystem>();
            if (weather != null) Assert.IsFalse(weather.allowKeyControl, "天気は変えられない（公式の大会は昼）");
            Assert.IsNotNull(contest.Showing, "無線のはじめの台詞を出している");
            Assert.AreEqual("早乙女", contest.Showing.speaker);
            Assert.IsNotNull(TireShop.BlockedReason, "大会の途中は、タイヤを買えない");
            Assert.AreEqual(1, contest.EntrantRunsShown, "走る前は、相手の 1 本目だけ見える");
            string board = string.Join("\n", contest.BoardLines());
            foreach (StoryContestEntrant e in spec.entrants)
                StringAssert.Contains(e.name, board, $"順位表に {e.name} が出る");
            StringAssert.Contains("透（あなた）", board);
            StringAssert.Contains($"{spec.Final(spec.entrants[spec.entrants.Length - 1].runs[0]):N0}", board, "御堂の 1 本目の点が出る");
            StringAssert.Contains("いまの 1 位", contest.BoardNote, "ねらう点を出す");
            TelemetryHUD tele = Object.FindAnyObjectByType<TelemetryHUD>();
            tele.Refresh();
            StringAssert.Contains("1 本目", tele.storyNote, "タイムの欄に何本目かを出す");
            Assert.AreEqual(spec.title, tele.storyTitle, "タイムの欄の見出しは、フリー走行の「ドリフト（2周）」でなく大会の名前");
            Capture("Logs/story_contest_start.png");

            // 1 本目: プレイヤーの車にドリフトの AI を乗せて、本当に 1 周走らせる
            VehicleController car = session.car;
            Physics.simulationMode = SimulationMode.Script;
            car.GetComponent<PlayerDriverInput>().enabled = false;
            car.externalStepping = true;
            session.externalStepping = true;
            car.Powertrain.AutoShift = true;
            var ai = new DriftDriver(car, session.track, session.Progress.Distance);
            ai.ApplyTier("A");
            bool shotRunning = false;
            for (float t = 0f; t < 200f && session.Result == null; t += Dt)
            {
                car.command = ai.Drive(Dt);
                car.Step(Dt);
                Physics.Simulate(Dt);
                session.Tick(Dt);
                if (!shotRunning && session.Drift.Total > 2000)
                {
                    // 走っている画面（右上の順位表・上の中央の点と何本目）
                    shotRunning = true;
                    yield return null;
                    Capture("Logs/story_contest_running.png");
                }
            }
            Assert.IsNotNull(session.Result, "1 周走りきる");
            long raw = session.Result.score;
            int off = session.Result.offTracks + session.Result.resets;
            Assert.Greater(raw, 0, "ドリフトの点が入る（ストーリーの走りでも、走り終わりの点が付く）");
            yield return null; // 大会の Update が、走り終わりを受け取る
            Assert.AreEqual(1, contest.PlayerRuns.Count, "1 本目が入る");
            Assert.AreEqual(raw, contest.PlayerRuns[0].raw, "点は走り終わりの点");
            Assert.AreEqual(off, contest.PlayerRuns[0].offTracks, "コースアウトと R の回数");
            Assert.IsFalse(contest.ResultShown, "まだ 2 本目がある");
            StringAssert.Contains("1 本目", contest.BoardNote, "走り終えた本の、罰則の中身を出す");
            StringAssert.Contains("1 本目 おわり", tele.storyNote, "2 本目が始まるまでは、いま終えた本のことを出す（すぐ「2 本目」にしない）");
            Capture("Logs/story_contest_run1.png");

            // 少しあとに 2 本目が始まる（スタート位置へ戻り、相手の 2 本目が見える）
            yield return WaitUntil(() => session.Result == null, StoryContest.BetweenRunsSeconds + 60f, "2 本目が始まる");
            Assert.AreEqual(2, contest.EntrantRunsShown, "2 本目の前に、相手の 2 本目が見える");
            Assert.AreEqual(0, session.OffTrackCount, "やり直すと、コースアウトの回数は 0 に戻る");

            // 2 本目（走りの中身は 1 本目で確かめたので、ここからは点だけ入れる）: 御堂に届かない → 先へ進めない
            long midoBest = spec.BestOf(System.Array.Find(spec.entrants, e => e.name == "御堂"), 2);
            contest.RecordRun(new RunResult { score = 1000, offTracks = 0 });
            Assert.IsTrue(contest.ResultShown, "2 本走ったので結果が出る");
            Assert.Greater(contest.Position, 1, "御堂に届かなければ 1 位ではない");
            Assert.IsFalse(contest.Leaving, "1 位でなければ先へ進めない");
            StringAssert.Contains("Enter", contest.BoardNote, "もう一度走る案内");
            Assert.IsFalse(GameProfile.Current.story.lastWon);
            Assert.AreEqual(0, GameProfile.Current.RecordFor(session.CurrentEvent.id).runs, "ストーリーの大会は、フリー走行の記録に入れない");

            // もう一度（Enter と同じ）: 2 本とも消えて、1 本目から
            contest.RestartContest();
            Assert.AreEqual(0, contest.PlayerRuns.Count, "やり直すと、2 本とも消える");
            Assert.IsFalse(contest.ResultShown);
            Assert.AreEqual(1, contest.EntrantRunsShown);

            // 1 本目はコースアウト 2 回（点が 2 割弱引かれる）、2 本目で御堂を上回る → 1 位で先へ。賞金が出る
            long money = GameProfile.Current.money;
            contest.RecordRun(new RunResult { score = midoBest + 5000, offTracks = 2 });
            Assert.AreEqual(spec.Final(midoBest + 5000, 2), contest.PlayerBest, "コースアウト 1 回ごとに 1 割引く");
            Assert.IsTrue(contest.WaitingNextRun, "1 本目のあとは、2 本目を待つ");
            yield return WaitUntil(() => !contest.WaitingNextRun, StoryContest.BetweenRunsSeconds + 60f, "2 本目が始まる");
            contest.RecordRun(new RunResult { score = midoBest + 1, offTracks = 0 });
            Assert.AreEqual(1, contest.Position, "御堂を上回れば 1 位");
            Assert.IsTrue(contest.Leaving, "1 位なので先へ");
            Assert.IsTrue(GameProfile.Current.story.lastWon);
            Assert.Greater(GameProfile.Current.money, money, "賞金が出る");
            StringAssert.StartsWith("1 透（あなた）", contest.BoardLines()[0], "順位表のいちばん上は 1 位の透");
            Capture("Logs/story_contest_result.png");
            yield return WaitUntil(() => director.Conversation != null, StoryContest.AfterResultSeconds + 60f, "次の会話へ進む");
            Assert.AreEqual("6_湾岸_大会のあと", director.CurrentStep.section);
            Assert.AreEqual(ContestStep + 1, GameProfile.Current.story.step);
            Assert.IsNull(TireShop.BlockedReason, "大会が終われば、また買える");
        }

        /// <summary>画面を撮る（共通の計器・順位表・台詞の箱の Canvas を、カメラに写るようにしてから）。</summary>
        static void Capture(string path)
        {
            foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!c.isRootCanvas) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = Camera.main;
                c.planeDistance = 0.5f;
            }
            Object.FindAnyObjectByType<TelemetryHUD>()?.Refresh();
            Canvas.ForceUpdateCanvases();
            SkidPadSceneTestsCapture.Save(Camera.main, path, 1280, 720);
        }
    }
}
