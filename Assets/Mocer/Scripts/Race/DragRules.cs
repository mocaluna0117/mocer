using UnityEngine;

namespace Mocer.Race
{
    /// <summary>ドラッグレースの勝負の形（ストーリーに幅を持たせるため、両方ある。2026-12-03 のユーザーの希望）。</summary>
    public enum DragFormat
    {
        /// <summary>1 本勝負。</summary>
        Single,
        /// <summary>3 本勝負（2 本先取）。1 本ごとに左右の車線を入れ替える。</summary>
        BestOfThree
    }

    /// <summary>スタートの合図の種類（これも両方ある）。</summary>
    public enum DragSignalKind
    {
        /// <summary>信号の柱: 黄色が 3 つ順に点いてから緑。間隔が決まっているので、緑を「読んで」出る。</summary>
        Tree,
        /// <summary>人が両手を振り下ろす（路上らしい形）。構えてから振り下ろすまでの長さが毎回違うので、反応する勝負になる。</summary>
        Flagger
    }

    /// <summary>反則。どちらも、その場で負け（本物と同じ。2026-12-03 にユーザーが決めた）。</summary>
    public enum DragFoul
    {
        None,
        /// <summary>フライング: 合図より前に動き出した。</summary>
        JumpStart,
        /// <summary>センターラインを越えて、相手の車線にはみ出した。</summary>
        CrossedCenter
    }

    /// <summary>
    /// 1 本の、1 台ぶんの走り。時刻はすべて「合図（緑・振り下ろし）の瞬間」を 0 とした秒数（合図より前は負）。
    /// </summary>
    public class DragRun
    {
        /// <summary>動き出したか（スタートの位置から StartMoveDistance 進んだか）。</summary>
        public bool started;
        /// <summary>動き出した時刻。これが反応時間（合図より前に動いたら負 = フライング）。</summary>
        public float startTime;
        /// <summary>ゴールしたか。</summary>
        public bool finished;
        /// <summary>ゴールした時刻（合図から。反応時間も入る）。先にゴールした方が勝ち。</summary>
        public float finishTime;
        /// <summary>反則。</summary>
        public DragFoul foul;
        /// <summary>反則をした時刻（両方が反則したときは、先にした方の負け）。</summary>
        public float foulTime;
        /// <summary>進んだ距離 [m]（どちらもゴールできなかったときに比べる）。</summary>
        public float distance;
        /// <summary>動き出してから 60ft（18.29m）・半分の距離まで [秒]（記録なしは -1）。</summary>
        public float sixtyFootTime = -1f, halfTime = -1f;
        /// <summary>ゴールを通ったときの速さ [km/h]。</summary>
        public float trapSpeedKmh;

        /// <summary>反応時間 [秒]（動き出していなければ NaN）。</summary>
        public float Reaction => started ? startTime : float.NaN;

        /// <summary>動き出してからゴールまで [秒]（ET。本物のドラッグレースで「タイム」と呼ぶもの。ゴールしていなければ NaN）。</summary>
        public float Elapsed => started && finished ? finishTime - startTime : float.NaN;
    }

    /// <summary>1 本ぶんの判定。</summary>
    public class DragHeatResult
    {
        public bool playerWon;
        /// <summary>何で決まったか（画面に出す文）。</summary>
        public string reason;
        /// <summary>ゴールの差 [秒]（＋ならプレイヤーが先。反則で決まったときは 0）。</summary>
        public float margin;
        /// <summary>この本の、プレイヤーの走りの振り返り（DragRace が入れる。テストで Judge だけ使うときは null）。</summary>
        public DragReview review;
    }

    /// <summary>
    /// ドラッグレースの決まり（Unity の画面の機能を使わない計算だけなので、自動テストで確かめられる）。
    ///  ・先にゴールラインを越えた方の勝ち。時間は合図の瞬間から数えるので、反応の速さも勝負に入る
    ///  ・フライングとセンターラインのはみ出しは、その場で負け。両方が反則したら、先に反則した方の負け
    ///  ・どちらもゴールできなかったら、遠くまで進んだ方の勝ち
    /// </summary>
    public static class DragRules
    {
        /// <summary>日本の「ゼロヨン」の距離 [m]。</summary>
        public const float ZeroYon = 400f;
        /// <summary>アメリカの 1/4 マイル [m]（アメリカ編で使う）。</summary>
        public const float QuarterMile = 402.34f;
        /// <summary>60ft [m]。発進の上手さがいちばん出る区間。</summary>
        public const float SixtyFeet = 18.29f;
        /// <summary>この距離 [m] 進んだら「動き出した」とみなす（本物の、スタートの光の線を切るまでの距離に近い）。</summary>
        public const float StartMoveDistance = 0.3f;

        /// <summary>1 本を判定する。</summary>
        public static DragHeatResult Judge(DragRun player, DragRun opponent)
        {
            var r = new DragHeatResult();
            bool pFoul = player.foul != DragFoul.None, oFoul = opponent.foul != DragFoul.None;
            if (pFoul || oFoul)
            {
                // 反則した方の負け。両方なら、先に反則した方の負け
                bool playerLoses = pFoul && (!oFoul || player.foulTime <= opponent.foulTime);
                r.playerWon = !playerLoses;
                DragFoul decisive = playerLoses ? player.foul : opponent.foul;
                string who = playerLoses ? "あなた" : "相手";
                r.reason = decisive == DragFoul.JumpStart ? $"{who}のフライング" : $"{who}がセンターラインを越えた";
                return r;
            }
            if (player.finished && opponent.finished)
            {
                r.margin = opponent.finishTime - player.finishTime;
                r.playerWon = r.margin > 0f || (r.margin == 0f && player.Reaction <= opponent.Reaction);
                r.reason = r.playerWon ? $"{Mathf.Abs(r.margin):0.000} 秒差で先にゴール" : $"{Mathf.Abs(r.margin):0.000} 秒差で相手が先にゴール";
                return r;
            }
            if (player.finished != opponent.finished)
            {
                r.playerWon = player.finished;
                r.reason = r.playerWon ? "相手はゴールできなかった" : "ゴールできなかった";
                return r;
            }
            r.playerWon = player.distance >= opponent.distance;
            r.reason = "どちらもゴールできず、遠くまで進んだ方の勝ち";
            return r;
        }

        /// <summary>勝負が決まるのに必要な勝ち数。</summary>
        public static int WinsNeeded(DragFormat format) => format == DragFormat.Single ? 1 : 2;

        /// <summary>勝負が決まったか。</summary>
        public static bool IsDecided(DragFormat format, int playerWins, int opponentWins)
            => playerWins >= WinsNeeded(format) || opponentWins >= WinsNeeded(format);

        /// <summary>
        /// 賞金（円）。強い相手ほど多く、3 本勝負は多め。負けても参加ぶんの少額は出る。
        /// 1 本が約 15 秒と短いので、峠バトル（1 本約 2 分半）より少なくしている（仮の値。遊んでもらってから調整する）。
        /// </summary>
        public static long Prize(int level, DragFormat format, bool won)
        {
            long[] win = { 10000, 20000, 40000 };
            long w = win[Mathf.Clamp(level, 0, win.Length - 1)];
            if (format == DragFormat.BestOfThree) w = w * 5 / 2;
            return won ? w : (format == DragFormat.BestOfThree ? 2000 : 1000);
        }

        /// <summary>その強さ・勝負の形で、初めて勝ったときのボーナスの割合。</summary>
        public const float FirstWinBonus = 0.5f;

        /// <summary>勝った回数の記録の名前（コース・勝負の形・強さごと。bestScore に勝った回数を入れる）。</summary>
        public static string RecordId(string trackId, DragFormat format, int level)
            => $"{trackId}_drag_{(format == DragFormat.Single ? "single" : "bo3")}_{level}";

        /// <summary>車ごとの、いちばん速いタイム（ET）の記録の名前（bestTime に入れる）。</summary>
        public static string TimeRecordId(string trackId, string carId) => $"{trackId}_drag_et_{carId}";
    }

    /// <summary>
    /// スタートの合図の進み方。時刻 0 = 合図の手順が始まった瞬間（信号の柱なら 1 つ目の黄色、振り下ろしなら腕を上げ始めた瞬間）。
    /// </summary>
    public class DragStartSignal
    {
        /// <summary>信号の柱: 黄色が点く間隔 [秒]（3 つ目の黄色のこの時間あとに緑）。</summary>
        public const float AmberInterval = 0.5f;
        public const int Ambers = 3;
        /// <summary>振り下ろし: 両手を上げて構えるまで [秒]。</summary>
        public const float FlaggerRaise = 0.6f;
        /// <summary>振り下ろし: 構えてから振り下ろすまでの長さ [秒]（毎回この範囲で変わる）。</summary>
        public const float FlaggerHoldMin = 1.0f, FlaggerHoldMax = 2.5f;
        /// <summary>振り下ろし: 振り下ろす動きの長さ [秒]。短くして「振り下ろし始め = 合図」がはっきりわかるようにする。</summary>
        public const float FlaggerSwing = 0.1f;

        public readonly DragSignalKind kind;
        /// <summary>合図（緑・振り下ろし始め）の時刻 [秒]。</summary>
        public readonly float goTime;

        DragStartSignal(DragSignalKind kind, float goTime)
        {
            this.kind = kind;
            this.goTime = goTime;
        }

        /// <summary>信号の柱（黄 0 秒・0.5 秒・1.0 秒、緑 1.5 秒）。</summary>
        public static DragStartSignal Tree() => new DragStartSignal(DragSignalKind.Tree, Ambers * AmberInterval);

        /// <summary>人が振り下ろす形。構えてから振り下ろすまでの長さは、乱数で毎回変える。</summary>
        public static DragStartSignal Flagger(System.Random random)
        {
            float hold = Mathf.Lerp(FlaggerHoldMin, FlaggerHoldMax, (float)random.NextDouble());
            return new DragStartSignal(DragSignalKind.Flagger, FlaggerRaise + hold);
        }

        /// <summary>合図が出たか。</summary>
        public bool IsGo(float t) => t >= goTime;

        /// <summary>信号の柱: いま点いている黄色の数（0〜3）。緑のあとは 0。</summary>
        public int AmbersLit(float t)
        {
            if (kind != DragSignalKind.Tree || t < 0f || IsGo(t)) return 0;
            return Mathf.Clamp(Mathf.FloorToInt(t / AmberInterval) + 1, 0, Ambers);
        }

        /// <summary>振り下ろし: 腕の高さ 0（下ろしている）〜1（真上に構えている）。</summary>
        public float FlaggerArms(float t)
        {
            if (t < 0f) return 0f;
            if (t < FlaggerRaise) return Mathf.SmoothStep(0f, 1f, t / FlaggerRaise);
            if (t < goTime) return 1f;
            return 1f - Mathf.Clamp01((t - goTime) / FlaggerSwing);
        }
    }
}
