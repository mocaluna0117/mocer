using UnityEngine;

namespace Mocer.Race
{
    /// <summary>
    /// 公式戦（表）のコースアウトの罰則（docs/story.md の 7 節。2026-12-07 ユーザーが決めた:
    /// 「公式戦だと、コースアウトは罰則にしたいです。裏の場合は無しでいいと思います」）。
    ///
    /// 決まり（形は Claude の案。2026-12-16）:
    ///  ・4 輪とも白線（路面の端）の外へ出たら「コースアウト」
    ///  ・コースに戻ったとき、出ていた間に速さをあまり落としていなければ（出たときの KeepSpeedRatio 以上を保った）、
    ///    近道をしたか、はみ出して速さを保った＝得をしたとみなして、ゴールのタイムに PenaltySeconds 秒を足す
    ///  ・大きく速さを落としていれば（芝で減速した・回った）、もう損をしているので罰則なし
    ///  ・出たときがもう遅かったら（MinSpeed 未満。回って止まりかけ・ヘアピンをゆっくり、など）、その 1 回は数えない
    ///    （出たあとに外で加速して戻っても、罰則にしない。2026-12-16 に直した）
    ///  ・R でコースに戻したとき（位置が大きく飛んだとき）は、数えない
    /// 速さは、車の向きに関係のない「動いている速さ」（横向きに滑っていても、その速さ）を渡す。
    /// 実物のレースの「コースの外で得をしたら罰則」に近い形。裏の勝負（峠・埠頭）では使わない。
    /// 1 台に 1 つ持ち、毎フレーム Update を呼ぶ。物理には触らない（タイムを足すだけ）。
    /// </summary>
    public class TrackLimits
    {
        /// <summary>1 回の罰則で足す秒数。</summary>
        public const float PenaltySeconds = 3f;
        /// <summary>出ていた間の速さが、出たときのこの割合より下がらなければ「得をした」とみなす。</summary>
        public const float KeepSpeedRatio = 0.8f;
        /// <summary>車の幅の半分 [m]（車の真ん中がこれだけ白線の外へ出ると、4 輪とも外）。架空の 6 台はどれも幅 1.7m 前後。</summary>
        public const float CarHalfWidth = 0.85f;
        /// <summary>戻ったとみなすのは、外へ出たときの位置からこれだけ内側へ入ったとき [m]（出入りの境目でばたつかないため）。</summary>
        public const float ReturnMargin = 0.3f;
        /// <summary>白線を越えたときの速さがこれより遅ければ、その 1 回は数えない [m/s]（止まりかけ・回ったあとの車が、ゆっくり外を通ったとき）。</summary>
        public const float MinSpeed = 8f;

        public enum Result
        {
            None,       // 何も起きていない（コースの中・まだ外にいる）
            Left,       // いま 4 輪とも外へ出た
            Penalty,    // 戻った。速さを保っていたので罰則
            NoPenalty,  // 戻った。速さを落としていたので罰則なし
        }

        /// <summary>いま 4 輪とも外にいるか。</summary>
        public bool Off { get; private set; }
        /// <summary>外へ出た回数。</summary>
        public int Excursions { get; private set; }
        /// <summary>罰則の回数。</summary>
        public int Penalties { get; private set; }
        /// <summary>足す秒数の合計。</summary>
        public float PenaltyTime => Penalties * PenaltySeconds;

        float entrySpeed, minSpeed;
        bool ignored; // いまの 1 回は、出たときが遅かったので数えない

        /// <summary>はじめから（レースのやり直し）。</summary>
        public void Reset()
        {
            Off = ignored = false;
            Excursions = Penalties = 0;
            entrySpeed = minSpeed = 0f;
        }

        /// <summary>4 輪とも白線の外か（lateral = 中心線から横へのずれ、halfWidth = 道幅の半分）。</summary>
        public static bool AllWheelsOff(float lateral, float halfWidth) => Mathf.Abs(lateral) > halfWidth + CarHalfWidth;

        /// <summary>
        /// 毎フレーム呼ぶ。lateral = 中心線から横へのずれ [m]、halfWidth = 道幅の半分 [m]、speed = 速さ [m/s]、
        /// jumped = 位置が大きく飛んだ（R でコースに戻した）。
        /// </summary>
        public Result Update(float lateral, float halfWidth, float speed, bool jumped)
        {
            if (jumped)
            {
                // R で戻した: 出ていた分は数えない
                Off = ignored = false;
                return Result.None;
            }
            float outside = Mathf.Abs(lateral) - halfWidth; // 白線から外へ出ている長さ（車の真ん中で）
            if (!Off)
            {
                if (outside <= CarHalfWidth) return Result.None;
                // 4 輪とも外へ出た。出た瞬間の速さを覚える（遅ければ、この 1 回は数えない）
                Off = true;
                entrySpeed = minSpeed = speed;
                ignored = speed < MinSpeed;
                if (ignored) return Result.None;
                Excursions++;
                return Result.Left;
            }

            minSpeed = Mathf.Min(minSpeed, speed);
            if (outside > CarHalfWidth - ReturnMargin) return Result.None; // まだ外
            Off = false;
            if (ignored)
            {
                // 遅く出た 1 回: 外で加速して戻っても数えない
                ignored = false;
                return Result.None;
            }
            if (minSpeed >= entrySpeed * KeepSpeedRatio)
            {
                Penalties++;
                return Result.Penalty;
            }
            return Result.NoPenalty;
        }
    }
}
