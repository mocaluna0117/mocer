using System;
using UnityEngine;

namespace Mocer.Garage
{
    /// <summary>
    /// セッティング（車の調整）。パーツと違ってお金はかからず、いつでも元に戻せる。
    /// 倍率の項目は 1 が「そのまま」。
    /// バネ・ダンパー・スタビ・車高は車高調を、LSDの項目は LSD を付けていないと効かない。
    /// </summary>
    [Serializable]
    public class TuningSetup
    {
        [Tooltip("ファイナルギア（最終減速比）。大きいほど加速が鋭く、最高速は下がる")]
        public float finalDrive = 4.083f;

        [Tooltip("キャンバー角 [度]（前）。マイナスに大きいほどコーナーで踏ん張るが、まっすぐのブレーキは少し弱くなる")]
        public float camberFront = -1.5f;

        [Tooltip("キャンバー角 [度]（後）")]
        public float camberRear = -1.0f;

        [Tooltip("ブレーキの前輪への配分（0.64 = 前64%）")]
        public float brakeBias = 0.64f;

        [Header("車高調が必要")]
        [Tooltip("車高の変化 [m]（マイナスで低く）")]
        public float rideHeight;
        public float springFront = 1f;
        public float springRear = 1f;
        public float damperFront = 1f;
        public float damperRear = 1f;
        public float antiRollFront = 1f;
        public float antiRollRear = 1f;

        [Header("LSDが必要")]
        [Tooltip("加速側の効き（0〜1）。負の値なら LSD パーツの値のまま")]
        public float lsdLockPower = -1f;
        [Tooltip("減速側の効き（0〜1）")]
        public float lsdLockCoast = -1f;
        [Tooltip("イニシャルトルク [N·m]")]
        public float lsdPreload = -1f;

        public TuningSetup Clone() => (TuningSetup)MemberwiseClone();

        /// <summary>その車の、何も変えていないセッティング（ギア比・キャンバー・ブレーキ配分はその車の値）。</summary>
        public static TuningSetup FromSpec(Mocer.Vehicle.CarSpec spec)
        {
            return new TuningSetup
            {
                finalDrive = spec.gearbox.finalDrive,
                camberFront = spec.front.camberDeg,
                camberRear = spec.rear.camberDeg,
                brakeBias = spec.brakes.frontBias
            };
        }

        /// <summary>各項目の調整できる範囲（最小・最大）。画面のスライダーとテストで使う。</summary>
        public static readonly (string field, string label, float min, float max, string unit)[] Ranges =
        {
            ("finalDrive", "ファイナルギア", 3.5f, 4.8f, ""),
            ("camberFront", "キャンバー（前）", -4f, 0f, "°"),
            ("camberRear", "キャンバー（後）", -3f, 0f, "°"),
            ("brakeBias", "ブレーキ配分（前）", 0.5f, 0.75f, ""),
            ("rideHeight", "車高", -0.04f, 0.02f, "m"),
            ("springFront", "バネ（前）", 0.7f, 1.5f, "×"),
            ("springRear", "バネ（後）", 0.7f, 1.5f, "×"),
            ("damperFront", "ダンパー（前）", 0.7f, 1.5f, "×"),
            ("damperRear", "ダンパー（後）", 0.7f, 1.5f, "×"),
            ("antiRollFront", "スタビ（前）", 0.5f, 1.8f, "×"),
            ("antiRollRear", "スタビ（後）", 0.5f, 1.8f, "×"),
            ("lsdLockPower", "LSD 加速側", 0.2f, 1f, ""),
            ("lsdLockCoast", "LSD 減速側", 0f, 1f, ""),
            ("lsdPreload", "LSD イニシャル", 40f, 250f, "N·m"),
        };

        public float Get(string field)
        {
            return (float)typeof(TuningSetup).GetField(field).GetValue(this);
        }

        public void Set(string field, float value)
        {
            foreach (var r in Ranges)
                if (r.field == field) value = Mathf.Clamp(value, r.min, r.max);
            typeof(TuningSetup).GetField(field).SetValue(this, value);
        }

        /// <summary>この項目を調整するのに必要なパーツの種類（いつでも調整できるなら null）。</summary>
        public static PartCategory? RequiredPart(string field)
        {
            if (field.StartsWith("lsd")) return PartCategory.Lsd;
            if (field == "rideHeight" || field.StartsWith("spring") || field.StartsWith("damper") || field.StartsWith("antiRoll"))
                return PartCategory.Suspension;
            return null;
        }
    }
}
