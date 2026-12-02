using UnityEngine;

namespace Mocer.Audio
{
    /// <summary>
    /// ゲーム全体の音を消すかどうか。自動テストやアプリの自動確認（画面を出さない起動）では、
    /// 車が走るたびにスピーカーからエンジン音が鳴ってしまうので、音を出さない。
    /// </summary>
    public static class GameAudio
    {
        /// <summary>テストが音を消すときに true にする。</summary>
        public static bool ForceMute;

        /// <summary>いま音を消しているか（画面を出さない起動 = -batchmode のときも消す）。</summary>
        public static bool Muted => ForceMute || Application.isBatchMode;
    }
}
