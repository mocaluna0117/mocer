using System.Collections.Generic;
using Mocer.Environment;
using Mocer.Hud;
using Mocer.Race;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Mocer.Story
{
    /// <summary>
    /// ストーリーの公式のドリフト大会（3 章「表の扉」の湾岸ドリフトカップ。StoryDirector が、サーキット（湾岸）のシーンを読み込んだときに付ける）。
    ///   - 1 台ずつ走る。1 本 = 湾岸 1 周（StoryContestSpec.laps）。2 本走って、いちばん良い点で順位を決める
    ///   - 点はいまのドリフトの採点（DriftScorer）。表の勝負なので、コースアウトと R（道に戻す）1 回ごとに、その走りの点から 1 割引く
    ///   - 相手の点は、相手の AI が本当に走って出した点（StoryContestSpec の ContestRun）。相手は各回、プレイヤーより先に走る（その回の点を先に見せる）
    ///   - タイヤ: 1 本ごとに新品にする（チームが用意する）。天気は昼の晴れ（変えられない）
    ///   - 画面: 右上に順位表、上の中央のタイムの欄（自己ベストの行）に「何本目・コースアウトの回数」、画面の下に早乙女の無線（&lt;頭&gt;_はじめ・_1本目・_勝ち・_負け）
    ///   - 終わったら: 決めた順位までに入れば次へ。届かなければ Enter でもう一度（2 本とも）
    /// </summary>
    public class StoryContest : MonoBehaviour
    {
        /// <summary>いま動いている大会（無ければ null）。</summary>
        public static StoryContest Current { get; private set; }

        /// <summary>1 本目が終わってから 2 本目を始めるまでの秒数（結果を読む時間。台詞を言い終えるまでは待つ）。</summary>
        public const float BetweenRunsSeconds = 5f;
        /// <summary>結果が出てから次へ進むまで、少なくとも待つ秒数。</summary>
        public const float AfterResultSeconds = 6f;

        StoryContestSpec spec;
        StoryScript script;
        StoryDirector director;
        CourseSession session;
        TelemetryHUD tele;

        readonly List<ContestRun> playerRuns = new List<ContestRun>();
        float betweenTimer = -1f, afterResult;
        bool runRecorded, finished, paidThisAttempt;

        // 画面の下の台詞（公式戦と同じ）
        readonly StoryLineBox lineBox = new StoryLineBox();

        // 右上の順位表
        RectTransform board;
        Text boardTitle, boardNote;
        readonly List<Text[]> rows = new List<Text[]>(); // 行ごとに [順位, 名前, 1 本目, 2 本目, 最高]

        /// <summary>この大会の決まり（テスト用）。</summary>
        public StoryContestSpec Spec => spec;
        /// <summary>大会で使っているコースの進行（テスト用）。</summary>
        public CourseSession Session => session;
        /// <summary>プレイヤーが走り終えた本（罰則の前の点と、コースアウトと R の回数）。</summary>
        public IReadOnlyList<ContestRun> PlayerRuns => playerRuns;
        /// <summary>プレイヤーのいちばん良い点（罰則のあと。まだ走っていなければ 0）。</summary>
        public long PlayerBest
        {
            get
            {
                long best = 0;
                foreach (ContestRun r in playerRuns) best = System.Math.Max(best, spec.Final(r));
                return best;
            }
        }
        /// <summary>1 本目を走り終えて、2 本目が始まるのを待っているか。</summary>
        public bool WaitingNextRun => betweenTimer >= 0f;
        /// <summary>結果（2 本走り終えた）が出たか。</summary>
        public bool ResultShown { get; private set; }
        /// <summary>結果が出て、次へ進むのを待っているか（決めた順位に入った）。</summary>
        public bool Leaving { get; private set; }
        /// <summary>結果の順位（結果が出るまでは 0）。</summary>
        public int Position { get; private set; }
        /// <summary>相手の点を何本目まで見せているか（プレイヤーが k 本目を走る前に、相手の k 本目を見せる）。</summary>
        public int EntrantRunsShown => Mathf.Min(spec.runs, playerRuns.Count + (ResultShown ? 0 : 1));

        /// <summary>大会の決まりと台詞を渡す（StoryDirector が、シーンを読み込んだすぐあと＝ほかの物の Start より前に呼ぶ）。</summary>
        public void Setup(StoryContestSpec spec, StoryScript script, StoryDirector director)
        {
            Current = this;
            this.spec = spec;
            this.script = script ?? new StoryScript();
            this.director = director;
            session = FindAnyObjectByType<CourseSession>();
            if (session != null)
            {
                session.storyMode = true;               // 記録と賞金を付けない・Enter と Tab を使わない（やり直しはこの大会が受け持つ）
                session.startMode = EventMode.Drift;    // ドリフトの採点で始める（CourseSession.Start より前なので、ここで決める）
                session.lapsOverride = spec.laps;       // 1 本 = 湾岸 1 周
            }
            // 天気: 昼の晴れ（公式の大会。天気のキーでは変えられないようにする）
            WeatherSystem weather = FindAnyObjectByType<WeatherSystem>();
            if (weather != null)
            {
                weather.allowKeyControl = false;
                weather.SetWeather(WeatherPresets.Sunny, true);
            }
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        void Start()
        {
            // 念のため: シーンの側がもう始まっていて、ドリフトになっていなければ切り替える
            if (session != null)
                for (int i = 0; session.Mode != EventMode.Drift && i < 5; i++) session.SwitchMode();
            tele = FindAnyObjectByType<TelemetryHUD>();
            if (tele != null)
            {
                // 画面の下に台詞を出すので、操作説明とタイヤの欄は隠す（1 周の大会で、1 本ごとに新品にするので、タイヤの減りは見なくてよい）。
                // 右下のお金と天気の欄も隠す（天気は決まっていて、途中でタイヤを買えず、ガレージへも行けない）
                tele.hideTirePanel = true;
                tele.showHelp = false;
                tele.hideMoneyAndWeather = true;
                tele.storyStatus = "R=コースに戻る（コースアウト 1 回と数える）";
                tele.storyTitle = spec.title; // 見出しは「ドリフト（2周）」でなく大会の名前（1 周の大会なので）
            }
            lineBox.Build(transform, "StoryContestCanvas");
            BuildBoard();
            BeginRun();
            Say(spec.lines + "_はじめ");
        }

        /// <summary>1 本を始める: タイヤを新品にする（チームが用意する）。スタート位置へ戻すのは、呼ぶ側（やり直し）。</summary>
        void BeginRun()
        {
            runRecorded = false;
            if (session != null && session.car != null && session.car.tires != null) session.car.FitNewTires();
            RefreshBoard();
        }

        void Update()
        {
            lineBox.Update(Time.deltaTime);
            if (session == null || finished) return;

            // 1 本を走り終えた（スタートラインを越えて、決めた周の数を走った）
            if (!runRecorded && session.Result != null) RecordRun(session.Result);
            RefreshNote(); // 走り終えたのと同じフレームで、順位表の下の一言も出し直す（前は 1 フレーム遅れて、前の一言が残った）

            // 1 本目のあと: 結果を読む時間をおいて、2 本目を始める
            if (betweenTimer >= 0f)
            {
                betweenTimer += Time.deltaTime;
                if (betweenTimer >= BetweenRunsSeconds && lineBox.Idle)
                {
                    betweenTimer = -1f;
                    session.Restart();
                    BeginRun();
                }
            }

            // 届かなかった: Enter（ゲームパッドは A）でもう一度（2 本とも）
            if (ResultShown && !Leaving && RetryPressed()) RestartContest();

            if (Leaving)
            {
                afterResult += Time.deltaTime;
                if (afterResult >= AfterResultSeconds && lineBox.Idle)
                {
                    finished = true;
                    if (director != null) director.DriveFinished();
                }
            }
        }

        /// <summary>プレイヤーの 1 本を記録する（テストからも呼べる。罰則の前の点と、コースアウト・R の回数）。</summary>
        public void RecordRun(RunResult result)
        {
            if (runRecorded || ResultShown) return;
            runRecorded = true;
            playerRuns.Add(new ContestRun(result.score, result.offTracks + result.resets, 0f));
            if (playerRuns.Count < spec.runs)
            {
                if (script.Get(spec.lines + "_1本目") != null) Say(spec.lines + "_1本目");
                betweenTimer = 0f;
                RefreshBoard();
                RefreshNote();
                return;
            }

            // 全部走った: 順位を決める
            ResultShown = true;
            Position = spec.PlayerPosition(PlayerBest);
            bool won = spec.Passed(Position);
            // 賞金（公式戦と同じ決まり。2 本走り終えるたびに、順位に応じて）
            if (!paidThisAttempt)
            {
                paidThisAttempt = true;
                long prize = RaceRules.Prize(spec.prizeLevel, Position);
                if (prize > 0) Mocer.Save.GameProfile.Current.Earn(prize);
            }
            // 次の会話を分けるために覚えておく
            Mocer.Save.GameProfile.Current.story.lastWon = won;
            Mocer.Save.GameProfile.Save();
            Say(spec.lines + (won ? "_勝ち" : "_負け"));
            Leaving = won;
            RefreshBoard();
            RefreshNote();
        }

        /// <summary>もう一度（2 本とも）。スタート位置へ戻し、プレイヤーの点を消す。</summary>
        public void RestartContest()
        {
            playerRuns.Clear();
            ResultShown = false;
            Leaving = false;
            Position = 0;
            paidThisAttempt = false;
            betweenTimer = -1f;
            afterResult = 0f;
            session.Restart();
            BeginRun();
            RefreshNote();
        }

        static bool RetryPressed()
        {
            if (Mocer.Core.GamePause.InputBlocked) return false;
            Keyboard keys = Keyboard.current;
            Gamepad pad = Gamepad.current;
            return (keys != null && (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame))
                   || (pad != null && pad.buttonSouth.wasPressedThisFrame);
        }

        // ---- 画面 ----------------------------------------------------------------

        const float BoardWidth = 330f;
        const float RowHeight = 24f;

        /// <summary>右上の順位表を作る（表の色: 深い紺の板と、上のふちの橙の細い線）。</summary>
        void BuildBoard()
        {
            RectTransform root = MenuKit.CreateCanvas(transform, "StoryContestBoard", 140, out _);
            int count = (spec.entrants != null ? spec.entrants.Length : 0) + 1;
            float height = 58f + RowHeight * (count + 1) + 30f;
            var go = new GameObject("Board", typeof(RectTransform)) { layer = 5 };
            board = (RectTransform)go.transform;
            board.SetParent(root, false);
            board.anchorMin = board.anchorMax = board.pivot = new Vector2(1f, 1f);
            board.anchoredPosition = new Vector2(-12f, -12f);
            board.sizeDelta = new Vector2(BoardWidth, height);
            go.AddComponent<Image>().color = HudStyle.Panel(true, 0.9f);
            HudStyle.AccentLine(board);

            boardTitle = MenuKit.Label(board, 12, 6, BoardWidth - 24, 24, 15, FontStyle.Bold);
            boardTitle.text = spec.title;
            Text sub = MenuKit.Label(board, 12, 30, BoardWidth - 24, 20, 12);
            sub.color = HudStyle.Muted;
            sub.text = $"1 周を {spec.runs} 本・良いほうの点で順位 ・ コースアウト 1 回 −{spec.offTrackCut * 100f:0}%";

            // 見出しの行
            float y = 56f;
            Text[] head = Row(y);
            head[0].text = "";
            head[1].text = "名前";
            head[2].text = "1 本目";
            head[3].text = spec.runs > 1 ? "2 本目" : "";
            head[4].text = "最高";
            foreach (Text t in head) t.color = HudStyle.Muted;
            y += RowHeight;
            for (int i = 0; i < count; i++, y += RowHeight) rows.Add(Row(y));

            boardNote = MenuKit.Label(board, 12, y + 4, BoardWidth - 24, 22, 12);
            boardNote.color = HudStyle.Muted;
        }

        Text[] Row(float y)
        {
            return new[]
            {
                MenuKit.Label(board, 10, y, 22, RowHeight, 13, FontStyle.Bold, TextAnchor.MiddleRight),
                MenuKit.Label(board, 38, y, 96, RowHeight, 13),
                MenuKit.Label(board, 134, y, 62, RowHeight, 13, FontStyle.Normal, TextAnchor.MiddleRight),
                MenuKit.Label(board, 198, y, 62, RowHeight, 13, FontStyle.Normal, TextAnchor.MiddleRight),
                MenuKit.Label(board, 262, y, 58, RowHeight, 13, FontStyle.Bold, TextAnchor.MiddleRight),
            };
        }

        /// <summary>順位表の中身を出し直す（いちばん良い点の高い順。プレイヤーの行は橙）。</summary>
        void RefreshBoard()
        {
            if (board == null) return;
            int shown = EntrantRunsShown;
            var list = new List<(string name, string run1, string run2, long best, bool player)>();
            if (spec.entrants != null)
                foreach (StoryContestEntrant e in spec.entrants)
                    list.Add((e.name, RunText(e.runs, 0, shown), RunText(e.runs, 1, shown), spec.BestOf(e, shown), false));
            list.Add(("透（あなた）", PlayerRunText(0), PlayerRunText(1), PlayerBest, true));
            // いちばん良い点の高い順（同じ点ならプレイヤーが上。StoryContestSpec.PlayerPosition と同じ）
            list.Sort((a, b) => b.best != a.best ? b.best.CompareTo(a.best) : (b.player ? 1 : 0) - (a.player ? 1 : 0));
            for (int i = 0; i < rows.Count && i < list.Count; i++)
            {
                var item = list[i];
                Text[] row = rows[i];
                row[0].text = item.best > 0 ? $"{i + 1}" : "";
                row[1].text = item.name;
                row[2].text = item.run1;
                row[3].text = spec.runs > 1 ? item.run2 : "";
                row[4].text = item.best > 0 ? $"{item.best:N0}" : "—";
                Color c = item.player ? HudStyle.Accent : HudStyle.Text;
                foreach (Text t in row) t.color = c;
            }
        }

        /// <summary>相手の k 本目の点（まだ見せていなければ「—」）。</summary>
        string RunText(ContestRun[] runs, int k, int shown) =>
            runs != null && k < runs.Length && k < shown ? $"{spec.Final(runs[k]):N0}" : "—";

        string PlayerRunText(int k) => k < playerRuns.Count ? $"{spec.Final(playerRuns[k]):N0}" : "—";

        /// <summary>順位表の下の一言と、タイムの欄の「何本目・コースアウト」を出し直す。</summary>
        void RefreshNote()
        {
            if (boardNote == null) return;
            int runNo = Mathf.Min(spec.runs, playerRuns.Count + 1);
            if (ResultShown)
            {
                boardNote.text = Leaving ? $"結果: {Position} 位" : $"結果: {Position} 位 ・ {spec.needPosition} 位までで先へ。Enter でもう一度";
                boardNote.color = Leaving ? HudStyle.Good : HudStyle.Bad;
            }
            else if (runRecorded && playerRuns.Count > 0)
            {
                // いま走り終えた本の、罰則の中身
                ContestRun r = playerRuns[playerRuns.Count - 1];
                boardNote.text = r.offTracks > 0
                    ? $"{playerRuns.Count} 本目: {r.raw:N0} 点 − コースアウト {r.offTracks} 回 → {spec.Final(r):N0} 点"
                    : $"{playerRuns.Count} 本目: {r.raw:N0} 点（コースアウトなし）";
                boardNote.color = HudStyle.Text;
            }
            else
            {
                // 走る前・走っている間: いまの 1 位の点（ねらう点）
                long top = 0;
                string topName = "";
                if (spec.entrants != null)
                    foreach (StoryContestEntrant e in spec.entrants)
                    {
                        long b = spec.BestOf(e, EntrantRunsShown);
                        if (b > top) { top = b; topName = e.name; }
                    }
                boardNote.text = top > 0 ? $"いまの 1 位: {topName} {top:N0} 点" : "";
                boardNote.color = HudStyle.Muted;
            }
            if (tele != null && session != null)
            {
                if (ResultShown) tele.storyNote = $"結果 {Position} 位";
                else if (runRecorded && playerRuns.Count > 0)
                    // 走り終えて、次の本を待っている間は、いま終えた本のコースアウトの回数（すぐ「2 本目」にしない）
                    tele.storyNote = $"{playerRuns.Count} 本目 おわり   コースアウト {playerRuns[playerRuns.Count - 1].offTracks} 回";
                else
                    tele.storyNote = $"{runNo} 本目 / {spec.runs} 本   コースアウト {session.OffTrackCount + session.ResetCount} 回";
            }
        }

        // ---- 画面の下の台詞 ----------------------------------------------------------

        void Say(string section) => lineBox.Say(script, section);

        /// <summary>いま画面の下に出している台詞（テスト用。無ければ null）。</summary>
        public StoryLine Showing => lineBox.Showing;

        /// <summary>画面の下の台詞を出し終わったか（順番待ちも無い。テスト用）。</summary>
        public bool LinesIdle => lineBox.Idle;

        /// <summary>順位表の行の文字（テスト用。上から順に「順位 名前 1 本目 2 本目 最高」）。</summary>
        public List<string> BoardLines()
        {
            var list = new List<string>();
            foreach (Text[] row in rows) list.Add(string.Join(" ", System.Array.ConvertAll(row, t => t.text)));
            return list;
        }

        /// <summary>順位表の下の一言（テスト用）。</summary>
        public string BoardNote => boardNote != null ? boardNote.text : "";
    }
}
