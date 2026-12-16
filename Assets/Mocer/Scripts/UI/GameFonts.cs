using UnityEngine;

namespace Mocer.Hud
{
    /// <summary>
    /// ゲームに入れたフォント（字の形のファイル）を読む所（2026-12-16 に入れた。docs/ui.md の 3 節）。
    ///   - 本文と数字: Noto Sans JP（ふつう = Regular、太字 = Bold の 2 つのファイル）
    ///   - 見出し: Dela Gothic One（太く力強いゴシック。勝ち負けの大きな文字など、決まった短い文字だけに使う）
    /// どちらも Google Fonts の配布物で、SIL Open Font License 1.1（売るゲームに入れてよい。フォントだけを売るのは不可）。
    /// ファイルは Assets/Mocer/Resources/Fonts/ にあり、ライセンスの文（OFL_*.txt）も同じ所に置いて、ゲームと一緒に配る。
    ///
    /// 画面はゲームを動かしたときにコードで組み立てるので、ここから Resources.Load で読む（シーンの作り直しは要らない）。
    /// 読めなかったとき（ファイルが無いなど）は、前と同じく OS に入っている日本語の字を使う（Mac → Windows の順に探す）。
    /// </summary>
    public static class GameFonts
    {
        /// <summary>Resources の中のフォントの場所（Assets/Mocer/Resources/Fonts/）。</summary>
        public const string Folder = "Fonts/";
        public const string BodyName = "NotoSansJP-Regular";
        public const string BodyBoldName = "NotoSansJP-Bold";
        public const string HeadingName = "DelaGothicOne-Regular";

        /// <summary>前に使っていた OS の日本語の字（フォントのファイルが読めなかったときの代わり）。</summary>
        static readonly string[] OsFonts = { "Hiragino Sans", "Hiragino Kaku Gothic ProN", "Yu Gothic UI", "Meiryo", "Arial" };

        static Font body, bodyBold, heading, osFont;

        /// <summary>本文と数字の字（Noto Sans JP のふつうの太さ）。</summary>
        public static Font Body => body != null ? body : body = Load(BodyName);

        /// <summary>本文の太字（Noto Sans JP Bold）。読めなければ本文の字（Unity が太く描く）。</summary>
        public static Font BodyBold => bodyBold != null ? bodyBold : bodyBold = Load(BodyBoldName);

        /// <summary>見出しの字（Dela Gothic One）。読めなければ本文の太字。</summary>
        public static Font Heading => heading != null ? heading : heading = Load(HeadingName, BodyBold);

        /// <summary>ゲームに入れたフォントのファイルを読めたか（テスト用。false なら OS の字で代わりに出している）。</summary>
        public static bool Bundled => Resources.Load<Font>(Folder + BodyName) != null;

        /// <summary>
        /// 文字の部品に、字の太さに合うフォントを付ける。太字は、太字のファイル（Noto Sans JP Bold）にして、
        /// 部品の太字の指定は外す（太字のファイルを、さらに Unity が太く描かないように）。
        /// 太字のファイルが無いときは、本文の字のまま、Unity に太く描いてもらう。
        /// </summary>
        public static void Apply(UnityEngine.UI.Text text, FontStyle style)
        {
            bool bold = style == FontStyle.Bold || style == FontStyle.BoldAndItalic;
            Font boldFont = BodyBold;
            if (bold && boldFont != Body)
            {
                text.font = boldFont;
                text.fontStyle = style == FontStyle.BoldAndItalic ? FontStyle.Italic : FontStyle.Normal;
            }
            else
            {
                text.font = Body;
                text.fontStyle = style;
            }
        }

        /// <summary>見出しの字にする（決まった短い文字だけ。幅が広いので、長い文や名前には使わない）。</summary>
        public static void ApplyHeading(UnityEngine.UI.Text text)
        {
            text.font = Heading;
            text.fontStyle = FontStyle.Normal; // もともと太い字なので、さらに太くしない
        }

        static Font Load(string name, Font fallback = null)
        {
            Font f = Resources.Load<Font>(Folder + name);
            if (f != null) return f;
            if (fallback != null) return fallback;
            if (name != BodyName && Body != null) return Body;
            if (osFont == null)
            {
                Debug.LogWarning($"[GameFonts] フォント「{name}」が Resources/{Folder} に無いので、OS の字を使います");
                osFont = Font.CreateDynamicFontFromOSFont(OsFonts, 16);
            }
            return osFont;
        }
    }
}
