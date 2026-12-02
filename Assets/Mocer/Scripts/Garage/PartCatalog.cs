using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Garage
{
    /// <summary>パーツの種類。1種類につき1つだけ付けられる。</summary>
    public enum PartCategory
    {
        Engine,      // エンジン
        Turbo,       // タービン
        Weight,      // 軽量化
        Suspension,  // 足回り（車高調）
        Steering,    // 切れ角
        Lsd,         // LSD
        Brakes,      // ブレーキ
        Aero         // エアロ
    }

    /// <summary>
    /// パーツ1つの効果。何も変えない項目は初期値（倍率は1、加算は0、指定なしは-1）のまま。
    /// </summary>
    [Serializable]
    public class PartDefinition
    {
        public string id;
        public PartCategory category;
        public int level;
        public string name;
        public string description;
        public long price;

        [Header("エンジン")]
        public float torqueScale = 1f;      // トルクカーブ全体の倍率
        public float redlineAdd;            // レブリミットを上げる [rpm]

        [Header("タービン")]
        public float boostTorqueScale = 1f; // 過給がかかったときのトルクの倍率（低回転ではあまり効かない）
        public float boostGain = -1f;       // 過給がかかっていないときとの差（大きいほどターボラグを強く感じる）
        public float turboLagAdd;           // ターボラグ [秒]
        public float spoolAdd;              // 過給がかかり始める・かかりきる回転数を上げる [rpm]

        [Header("軽量化")]
        public float massAdd;               // 重さ [kg]（軽くするなら -）
        public float comHeightAdd;          // 重心の高さ [m]

        [Header("足回り")]
        public float springScale = 1f;
        public float damperScale = 1f;
        public float antiRollScale = 1f;

        [Header("切れ角")]
        public float steerAngle = -1f;      // 最大舵角 [度]

        [Header("LSD")]
        public float lsdPreload = -1f;
        public float lsdLockPower = -1f;
        public float lsdLockCoast = -1f;

        [Header("ブレーキ")]
        public float brakeScale = 1f;
        public float handbrakeScale = 1f;

        [Header("エアロ")]
        public float downforceFrontAdd;
        public float downforceRearAdd;
        public float dragAdd;

        /// <summary>このパーツを付けると調整できるようになるセッティング。</summary>
        public bool UnlocksSuspensionTuning => category == PartCategory.Suspension;
        public bool UnlocksLsdTuning => category == PartCategory.Lsd;
    }

    /// <summary>タイヤの種類（コンパウンド＝ゴムの配合）。</summary>
    [Serializable]
    public class TireCompound
    {
        public string id;
        public string name;
        public string description;
        public long price;                  // 4本ひと組の値段
        public float gripScale = 1f;        // グリップの倍率
        public float wearScale = 1f;        // 減りにくさの倍率（大きいほど長持ち）
        public float slideAdd;              // 滑ったあとのグリップの残り具合（+ で滑ってもコントロールしやすい）
        public float optimalTemperature = 75f;
        public float temperatureWindow = 55f;
        public float wetGrip = 0.72f;       // 濡れた路面でのグリップ倍率
    }

    /// <summary>買えるパーツとタイヤの一覧（架空のチューニングパーツ）。</summary>
    public static class PartCatalog
    {
        public static readonly List<PartDefinition> Parts = new List<PartDefinition>
        {
            // ---- エンジン ----
            new PartDefinition { id = "engine1", category = PartCategory.Engine, level = 1, name = "吸排気チューン", price = 25000,
                description = "エアクリーナーとマフラーを交換。トルク+6%", torqueScale = 1.06f },
            new PartDefinition { id = "engine2", category = PartCategory.Engine, level = 2, name = "ECUチューン", price = 60000,
                description = "コンピューターを書き換え。トルク+12%、レブリミット+300rpm", torqueScale = 1.12f, redlineAdd = 300f },
            new PartDefinition { id = "engine3", category = PartCategory.Engine, level = 3, name = "ハイカム＋ポート研磨", price = 140000,
                description = "高回転まで回るエンジンに。トルク+20%、レブリミット+600rpm", torqueScale = 1.2f, redlineAdd = 600f },

            // ---- タービン ----
            new PartDefinition { id = "turbo1", category = PartCategory.Turbo, level = 1, name = "ブーストアップ", price = 40000,
                description = "過給圧を上げる。過給がかかった所のトルク+12%", boostTorqueScale = 1.12f, boostGain = 0.8f },
            new PartDefinition { id = "turbo2", category = PartCategory.Turbo, level = 2, name = "ハイフロータービン", price = 110000,
                description = "大きめのタービン。トルク+25%、ターボラグがやや増える", boostTorqueScale = 1.25f, boostGain = 1.0f, turboLagAdd = 0.1f, spoolAdd = 300f },
            new PartDefinition { id = "turbo3", category = PartCategory.Turbo, level = 3, name = "大型タービン", price = 220000,
                description = "高回転で一気にパワーが出る。トルク+40%、ターボラグが大きい", boostTorqueScale = 1.4f, boostGain = 1.3f, turboLagAdd = 0.25f, spoolAdd = 900f },

            // ---- 軽量化 ----
            new PartDefinition { id = "weight1", category = PartCategory.Weight, level = 1, name = "内装はがし", price = 20000,
                description = "後部座席や内装を外す。-50kg", massAdd = -50f },
            new PartDefinition { id = "weight2", category = PartCategory.Weight, level = 2, name = "カーボンボンネット＋軽量シート", price = 70000,
                description = "-90kg、重心も少し下がる", massAdd = -90f, comHeightAdd = -0.01f },
            new PartDefinition { id = "weight3", category = PartCategory.Weight, level = 3, name = "フル軽量化", price = 150000,
                description = "-140kg、重心が下がる", massAdd = -140f, comHeightAdd = -0.02f },

            // ---- 足回り ----
            new PartDefinition { id = "susp1", category = PartCategory.Suspension, level = 1, name = "車高調（ストリート）", price = 45000,
                description = "硬めのバネと減衰力調整式ダンパー。車高・バネ・ダンパー・スタビの調整ができる",
                springScale = 1.3f, damperScale = 1.25f, antiRollScale = 1.2f, comHeightAdd = -0.03f },
            new PartDefinition { id = "susp2", category = PartCategory.Suspension, level = 2, name = "車高調（サーキット）", price = 95000,
                description = "さらに硬く低く。ロールが減り反応が速い。調整もできる",
                springScale = 1.6f, damperScale = 1.4f, antiRollScale = 1.4f, comHeightAdd = -0.045f },

            // ---- 切れ角 ----
            new PartDefinition { id = "steer1", category = PartCategory.Steering, level = 1, name = "切れ角アップナックル", price = 35000,
                description = "前輪が50度まで切れる。深いドリフトでも立て直しやすい", steerAngle = 50f },
            new PartDefinition { id = "steer2", category = PartCategory.Steering, level = 2, name = "競技用切れ角キット", price = 80000,
                description = "前輪が58度まで切れる", steerAngle = 58f },

            // ---- LSD ----
            new PartDefinition { id = "lsd1", category = PartCategory.Lsd, level = 1, name = "1.5way LSD", price = 30000,
                description = "加速側を強めに効かせる。LSDの調整ができる", lsdPreload = 100f, lsdLockPower = 0.65f, lsdLockCoast = 0.35f },
            new PartDefinition { id = "lsd2", category = PartCategory.Lsd, level = 2, name = "2way LSD", price = 60000,
                description = "加速・減速の両方で強く効く。ドリフト向き。LSDの調整ができる", lsdPreload = 140f, lsdLockPower = 0.75f, lsdLockCoast = 0.7f },

            // ---- ブレーキ ----
            new PartDefinition { id = "brake1", category = PartCategory.Brakes, level = 1, name = "スポーツパッド", price = 18000,
                description = "制動力+15%", brakeScale = 1.15f },
            new PartDefinition { id = "brake2", category = PartCategory.Brakes, level = 2, name = "大径ローター＋対向キャリパー", price = 70000,
                description = "制動力+35%、サイドブレーキ+30%", brakeScale = 1.35f, handbrakeScale = 1.3f },

            // ---- エアロ ----
            new PartDefinition { id = "aero1", category = PartCategory.Aero, level = 1, name = "リアウイング", price = 35000,
                description = "高速で後輪が路面に押し付けられ、安定する。空気抵抗は少し増える", downforceRearAdd = 0.25f, dragAdd = 0.03f },
            new PartDefinition { id = "aero2", category = PartCategory.Aero, level = 2, name = "フルエアロ", price = 80000,
                description = "前後のダウンフォースを大きく増やす", downforceFrontAdd = 0.15f, downforceRearAdd = 0.4f, dragAdd = 0.06f },
        };

        public static readonly List<TireCompound> Tires = new List<TireCompound>
        {
            new TireCompound { id = "sport", name = "スポーツ", price = 15000, description = "最初から付いているタイヤ。バランスが良い" },
            new TireCompound { id = "drift", name = "ドリフト用", price = 25000, gripScale = 1.0f, wearScale = 1.4f, slideAdd = 0.04f,
                description = "硬めで長持ち。滑ってもグリップが残り、ドリフトを続けやすい" },
            new TireCompound { id = "highgrip", name = "ハイグリップ", price = 30000, gripScale = 1.08f, wearScale = 0.8f, optimalTemperature = 80f,
                description = "グリップ+8%。減りは少し早い" },
            new TireCompound { id = "semislick", name = "セミスリック", price = 55000, gripScale = 1.16f, wearScale = 0.6f, optimalTemperature = 90f,
                temperatureWindow = 45f, wetGrip = 0.6f, description = "グリップ+16%。よく減り、温めないと食わず、雨に弱い" },
        };

        public static TireCompound DefaultTire => Tires[0];

        public static PartDefinition Find(string id) => Parts.Find(p => p.id == id);

        public static TireCompound FindTire(string id) => Tires.Find(t => t.id == id) ?? DefaultTire;

        public static List<PartDefinition> InCategory(PartCategory category) => Parts.FindAll(p => p.category == category);

        public static string CategoryName(PartCategory c)
        {
            switch (c)
            {
                case PartCategory.Engine: return "エンジン";
                case PartCategory.Turbo: return "タービン";
                case PartCategory.Weight: return "軽量化";
                case PartCategory.Suspension: return "足回り";
                case PartCategory.Steering: return "切れ角";
                case PartCategory.Lsd: return "LSD";
                case PartCategory.Brakes: return "ブレーキ";
                default: return "エアロ";
            }
        }
    }
}
