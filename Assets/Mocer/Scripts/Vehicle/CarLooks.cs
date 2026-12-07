using UnityEngine;

namespace Mocer.Vehicle
{
    /// <summary>車の見た目（ボディの色・ホイールの色・リアウイングの大きさと形）。</summary>
    public class CarLook
    {
        public Color paint = new Color(0.80f, 0.08f, 0.10f);
        public Color rim = new Color(0.75f, 0.75f, 0.78f);

        /// <summary>リアウイング: 0=小さなリップ, 1=スポイラー（3D モデルの車はダックテール）, 2=大きなGTウイング（エアロパーツで変わる）。</summary>
        public int wing;

        /// <summary>GT ウイングの形（CarLooks.WingStyles の番号）。3D モデルのある車で、wing が 2 のときだけ使う。見た目だけ。</summary>
        public int wingStyle;

        /// <summary>
        /// 相手の車だけで使う: ウイングの段階に関係なく、フルエアロの部品（スプリッター・カナード・サイドスカート）を出す。
        /// 御堂の車を、ユーザーの図のとおりの姿（描いたスポイラー = 段階 1 + カナードなど）で出すため（2026-12-07）。
        /// プレイヤーの車は使わない（ガレージのエアロパーツの決まりのまま。見た目だけで、走りは変わらない）。
        /// </summary>
        public bool forceFullAero;
    }

    /// <summary>選べる色。</summary>
    public static class CarLooks
    {
        public static readonly (string name, Color color)[] Paints =
        {
            ("レッド", new Color(0.80f, 0.08f, 0.10f)),
            ("ホワイト", new Color(0.92f, 0.92f, 0.90f)),
            ("ブラック", new Color(0.06f, 0.06f, 0.07f)),
            ("シルバー", new Color(0.62f, 0.64f, 0.68f)),
            ("ブルー", new Color(0.10f, 0.28f, 0.80f)),
            ("イエロー", new Color(0.95f, 0.76f, 0.08f)),
            ("グリーン", new Color(0.10f, 0.50f, 0.24f)),
            ("オレンジ", new Color(0.95f, 0.42f, 0.06f)),
            ("パープル", new Color(0.42f, 0.16f, 0.62f)),
            ("ネイビー", new Color(0.06f, 0.10f, 0.28f)),
        };

        public static readonly (string name, Color color)[] Rims =
        {
            ("シルバー", new Color(0.75f, 0.75f, 0.78f)),
            ("ブラック", new Color(0.08f, 0.08f, 0.09f)),
            ("ゴールド", new Color(0.80f, 0.62f, 0.20f)),
            ("ホワイト", new Color(0.92f, 0.92f, 0.92f)),
            ("ガンメタ", new Color(0.30f, 0.31f, 0.34f)),
        };

        /// <summary>塗り替えの値段（円）。</summary>
        public const long PaintPrice = 3000;

        /// <summary>ホイールの色を変える値段（円）。</summary>
        public const long RimPrice = 1000;

        /// <summary>
        /// GT ウイングの形（3D モデルのある車だけ。エアロの「フルエアロ」を付けると、ガレージで選べる）。
        /// 名前と、3D モデルの中の部品の名前。形は見た目だけで、走り（ダウンフォース）はどれも同じ。
        /// 形と名前は Claude が作った（1 つ目はユーザーの図のウイング）。2026-12-06 にユーザーが選び方を決めた。
        /// </summary>
        public static readonly (string name, string part)[] WingStyles =
        {
            ("GTウイング", "Wing_GT"),
            ("スワンネック", "Wing_GT_B"),
            ("2段ウイング", "Wing_GT_C"),
            ("ハイマウント", "Wing_GT_D"),
            ("3Dウイング", "Wing_GT_E"),
        };

        /// <summary>GT ウイングの形を替える値段（円）。塗り替え（3,000 円）とホイールの色（1,000 円）の間にした。</summary>
        public const long WingPrice = 2000;

        public static int ClampWingStyle(int index) => Mathf.Clamp(index, 0, WingStyles.Length - 1);

        public static Color Paint(int index) => Paints[Mathf.Clamp(index, 0, Paints.Length - 1)].color;
        public static Color Rim(int index) => Rims[Mathf.Clamp(index, 0, Rims.Length - 1)].color;
    }
}
