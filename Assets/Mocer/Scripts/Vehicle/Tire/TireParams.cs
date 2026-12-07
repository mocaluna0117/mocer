using System;
using UnityEngine;

namespace Mocer.Vehicle
{
    /// <summary>
    /// タイヤ1本の性質（コンパウンド＝ゴムの種類ごとに変わる値）。
    /// CarSpec の中に前輪用・後輪用として持たせる。
    /// </summary>
    [Serializable]
    public class TireParams
    {
        [Header("グリップ（乾いたアスファルト・基準荷重のとき）")]
        [Tooltip("横方向の最大摩擦係数。1.0 なら荷重と同じ力まで踏ん張れる")]
        public float peakFrictionLat = 1.05f;

        [Tooltip("前後方向（加速・ブレーキ）の最大摩擦係数")]
        public float peakFrictionLong = 1.10f;

        [Header("グリップが最大になる滑り量")]
        [Tooltip("横力が最大になるスリップ角（度）。小さいほどキビキビ、大きいほどマイルド")]
        public float peakSlipAngleDeg = 8f;

        [Tooltip("前後力が最大になるスリップ率。0.1 = 路面より10%速く（遅く）回っている状態")]
        public float peakSlipRatio = 0.10f;

        [Header("限界を超えた後")]
        [Tooltip("完全に滑っているときのグリップ ÷ 最大グリップ。1に近いほど滑ってもコントロールしやすい")]
        [Range(0.5f, 0.98f)]
        public float slideGripRatio = 0.82f;

        [Header("大きく空転したとき（2026-12-07）")]
        [Tooltip("駆動の空転で、力が落ち始めるスリップ率。1.5 = タイヤが路面の 2.5 倍の速さで回っている。\n" +
                 "ドリフト中の後輪は、ほとんどの時間これより小さい（走りの記録で、40km/h より速いドリフトの 99% 以上が 1.5 以下。40km/h より遅いと約 8% の時間で超える）")]
        public float spinLossStartRatio = 1.5f;

        [Tooltip("力の落ち方がいちばん大きくなるスリップ率。4 = タイヤが路面の 5 倍の速さで回っている（ゼロヨンで、回転を上げすぎた発進）")]
        public float spinLossFullRatio = 4.0f;

        [Tooltip("いちばん大きく空転したとき、滑っているときの力から、さらに何割落とすか。0 なら落とさない（2026-12-07 より前と同じ）。\n" +
                 "止まった所でタイヤが空回りすると、同じ所の路面とゴムが熱くなって、すべりやすくなると考えた（バーンアウトの煙が出るとき。Claude の推測）。\n" +
                 "その効き目を、まとめて「空転の大きさ」で表す。値はゼロヨンで測って決めた（本物のデータから決めた値ではない）")]
        [Range(0f, 0.6f)] public float spinGripLoss = 0.35f;

        [Header("荷重感度")]
        [Tooltip("基準荷重（N）。この荷重のときに上の摩擦係数になる")]
        public float referenceLoad = 3500f;

        [Tooltip("荷重が基準の2倍になったとき摩擦係数が何割下がるか。実車のタイヤは0.1〜0.2程度")]
        public float loadSensitivity = 0.12f;

        [Header("転がり抵抗")]
        [Tooltip("転がり抵抗係数。荷重×この値の力が常に回転を妨げる")]
        public float rollingResistance = 0.015f;

        [Header("応答の遅れ")]
        [Tooltip("緩和長 [m]。タイヤはゴムがたわんでから力が出るので、この距離を転がるまで横力が立ち上がらない。\n長いほどハンドルへの反応がゆったりになる（実車は0.2〜0.6m）")]
        public float relaxationLength = 0.35f;

        [Header("キャンバー（タイヤの傾き）の影響")]
        [Tooltip("キャンバースラスト。傾いたタイヤは、滑っていなくても傾いた側へ力を出す。\n傾き1度が、滑り角およそ何度ぶんに相当するか")]
        public float camberThrust = 0.10f;

        [Tooltip("曲がる方向へ1度傾いたとき、横グリップが増える割合")]
        public float camberGripGain = 0.012f;

        [Tooltip("傾きすぎによる横グリップの低下（傾き[度]の2乗に掛ける）。接地面が減るため")]
        public float camberGripLoss = 0.002f;

        [Header("濡れた路面")]
        [Tooltip("完全に濡れた路面でのグリップ倍率（新品タイヤ）")]
        public float wetGripFactor = 0.72f;

        [Tooltip("新品タイヤが、深さ3mmの水でハイドロプレーニング（水の上に浮いて滑る現象）を起こし始める速度 [km/h]。\n溝が減ったタイヤや、もっと深い水では、より低い速度で起きる")]
        public float hydroplaningSpeedKmh = 105f;

        [Header("温度とグリップ")]
        [Tooltip("最もグリップする温度（℃）。一般的なスポーツタイヤは70〜80℃、レース用はもっと高い")]
        public float optimalTemperature = 75f;

        [Tooltip("熱すぎる側: 適温からこの温度（℃）高いとグリップが約12%落ちる（熱ダレ）。小さいほど熱に弱いタイヤ")]
        public float temperatureWindow = 55f;

        [Tooltip("冷えている側: 適温からこの温度（℃）低いとグリップが約12%落ちる。\n市販タイヤは冷えていてもそこそこ食うので、熱すぎる側より広くしている")]
        public float coldTemperatureWindow = 90f;

        [Header("温まり方・冷え方")]
        [Tooltip("熱容量 [J/℃]。タイヤ表面を1℃温めるのに必要な熱。大きいほど温度変化がゆっくり")]
        public float heatCapacity = 6000f;

        [Tooltip("滑って発生した熱のうち、タイヤに入る割合（残りは路面と空気へ逃げる）")]
        [Range(0f, 1f)] public float slipHeatFraction = 0.28f;

        [Tooltip("止まっていても逃げる熱 [W/℃]（周りの空気との温度差1℃あたり）")]
        public float coolingBase = 30f;

        [Tooltip("走行風で逃げる熱 [W/℃ per m/s]。速く走るほどよく冷える")]
        public float coolingPerSpeed = 5f;

        [Header("摩耗")]
        [Tooltip("新品から使い切るまでに、滑りで消費できるエネルギー [J]。大きいほど長持ちする。\n実車よりずっと早く減る設定（数分のレースで変化が分かるようにするため）")]
        public float wearEnergy = 14000000f;

        [Tooltip("完全に摩耗したときのグリップ倍率")]
        public float wornGripFactor = 0.65f;

        /// <summary>設定値をコピーした新しいインスタンスを返す（パーツ適用時に元データを壊さないため）。</summary>
        public TireParams Clone()
        {
            return (TireParams)MemberwiseClone();
        }
    }

    /// <summary>
    /// タイヤが置かれている「その瞬間の状況」。
    /// 天候（濡れ）・消耗（摩耗と温度）・路面の種類は、すべてここを通してタイヤモデルに伝わる。
    /// </summary>
    [Serializable]
    public struct TireConditions
    {
        [Tooltip("路面そのもののグリップ倍率（アスファルト=1、芝=0.6 など）")]
        public float surfaceGrip;

        [Tooltip("路面の濡れ具合 0=乾燥 〜 1=ずぶ濡れ")]
        [Range(0f, 1f)] public float wetness;

        [Tooltip("タイヤの摩耗 0=新品 〜 1=使い切り")]
        [Range(0f, 1f)] public float wear;

        [Tooltip("タイヤ表面の温度（℃）")]
        public float temperature;

        [Tooltip("路面に対するタイヤの傾き（度）。タイヤの上側が右へ倒れていると+")]
        public float camberDeg;

        [Tooltip("ハイドロプレーニングの度合い 0=接地している 〜 1=完全に水に浮いている")]
        [Range(0f, 1f)] public float hydroplaning;

        /// <summary>乾いたアスファルト・新品・適温という理想状態。</summary>
        public static TireConditions Ideal(TireParams p)
        {
            return new TireConditions
            {
                surfaceGrip = 1f,
                wetness = 0f,
                wear = 0f,
                temperature = p != null ? p.optimalTemperature : 80f
            };
        }
    }
}
