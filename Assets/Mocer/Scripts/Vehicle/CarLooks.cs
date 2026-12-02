using UnityEngine;

namespace Mocer.Vehicle
{
    /// <summary>車の見た目（ボディの色・ホイールの色・リアウイングの大きさ）。</summary>
    public class CarLook
    {
        public Color paint = new Color(0.80f, 0.08f, 0.10f);
        public Color rim = new Color(0.75f, 0.75f, 0.78f);

        /// <summary>リアウイング: 0=小さなリップ, 1=スポイラー, 2=大きなGTウイング（エアロパーツで変わる）。</summary>
        public int wing;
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

        public static Color Paint(int index) => Paints[Mathf.Clamp(index, 0, Paints.Length - 1)].color;
        public static Color Rim(int index) => Rims[Mathf.Clamp(index, 0, Rims.Length - 1)].color;
    }
}
