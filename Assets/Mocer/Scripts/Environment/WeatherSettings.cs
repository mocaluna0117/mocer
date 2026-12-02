using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Environment
{
    /// <summary>
    /// 天気1種類ぶんの設定（晴れ・大雨・夜など）。
    /// WeatherSystem の Inspector で数値を変えられる。
    /// </summary>
    [Serializable]
    public class WeatherSettings
    {
        [Tooltip("表示名")]
        public string name = "晴れ";

        [Tooltip("雨の強さ 0=降っていない 〜 1=大雨（1時間に20mmほどの土砂降り）")]
        [Range(0f, 1f)] public float rain;

        [Tooltip("雲の量 0=快晴 〜 1=どんより曇り。日差し・空の色・路面の乾きやすさに影響する")]
        [Range(0f, 1f)] public float cloudCover = 0.1f;

        [Tooltip("霧の濃さ。0=なし / 0.008=遠くがかすむ / 0.03=70mほど先までしか見えない")]
        public float fogDensity;

        [Tooltip("時刻（0〜24時）。太陽の高さと明るさが決まる")]
        [Range(0f, 24f)] public float timeOfDay = 13f;

        [Tooltip("気温（℃）。タイヤの冷え方と、路面の乾きやすさに影響する")]
        public float ambientTemperature = 25f;

        [Tooltip("雨が降っていなくても路面に残る湿り気 0〜1（霧の朝のしっとりした路面など）")]
        [Range(0f, 1f)] public float dampness;

        public WeatherSettings Clone()
        {
            return (WeatherSettings)MemberwiseClone();
        }

        /// <summary>2つの天気の中間を作る（天気が移り変わる途中に使う）。t=0でa、t=1でb。</summary>
        public static WeatherSettings Lerp(WeatherSettings a, WeatherSettings b, float t)
        {
            t = Mathf.Clamp01(t);
            return new WeatherSettings
            {
                name = t < 0.5f ? a.name : b.name,
                rain = Mathf.Lerp(a.rain, b.rain, t),
                cloudCover = Mathf.Lerp(a.cloudCover, b.cloudCover, t),
                fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, t),
                timeOfDay = LerpHour(a.timeOfDay, b.timeOfDay, t),
                ambientTemperature = Mathf.Lerp(a.ambientTemperature, b.ambientTemperature, t),
                dampness = Mathf.Lerp(a.dampness, b.dampness, t)
            };
        }

        /// <summary>時刻を、近いほうの向きに回って補間する（22時→2時なら、24時をまたいで進む）。</summary>
        public static float LerpHour(float a, float b, float t)
        {
            float delta = Mathf.DeltaAngle(a * 15f, b * 15f) / 15f; // 1時間 = 15度として角度の計算を使う
            return Mathf.Repeat(a + delta * t, 24f);
        }
    }

    /// <summary>「変化する天気」の1段階。開始から atSeconds 秒たったら、presetIndex の天気へ移り始める。</summary>
    [Serializable]
    public class WeatherScheduleStep
    {
        [Tooltip("開始からの時間 [秒]")]
        public float atSeconds;

        [Tooltip("移り変わる先の天気（天気の一覧の番号。0から数える）")]
        public int presetIndex;

        [Tooltip("移り変わるのにかける時間 [秒]")]
        public float transitionSeconds = 20f;
    }

    /// <summary>天気の初期設定。</summary>
    public static class WeatherPresets
    {
        public const int Sunny = 0, Cloudy = 1, LightRain = 2, HeavyRain = 3, Fog = 4, Night = 5;

        public static List<WeatherSettings> CreateDefaults()
        {
            return new List<WeatherSettings>
            {
                new WeatherSettings { name = "晴れ", rain = 0f, cloudCover = 0.1f, fogDensity = 0f, timeOfDay = 13f, ambientTemperature = 25f, dampness = 0f },
                new WeatherSettings { name = "曇り", rain = 0f, cloudCover = 0.85f, fogDensity = 0.002f, timeOfDay = 13f, ambientTemperature = 19f, dampness = 0f },
                new WeatherSettings { name = "小雨", rain = 0.35f, cloudCover = 0.9f, fogDensity = 0.004f, timeOfDay = 13f, ambientTemperature = 16f, dampness = 0f },
                new WeatherSettings { name = "大雨", rain = 1f, cloudCover = 1f, fogDensity = 0.008f, timeOfDay = 13f, ambientTemperature = 14f, dampness = 0f },
                new WeatherSettings { name = "霧", rain = 0f, cloudCover = 0.85f, fogDensity = 0.028f, timeOfDay = 6.8f, ambientTemperature = 11f, dampness = 0.2f },
                new WeatherSettings { name = "夜", rain = 0f, cloudCover = 0.15f, fogDensity = 0.0015f, timeOfDay = 22f, ambientTemperature = 14f, dampness = 0f },
            };
        }

        /// <summary>晴れ → 曇り → 大雨 → 小雨 → 晴れ と移り変わるパターン（約5分）。</summary>
        public static List<WeatherScheduleStep> CreateChangingPattern()
        {
            return new List<WeatherScheduleStep>
            {
                new WeatherScheduleStep { atSeconds = 0f, presetIndex = Sunny, transitionSeconds = 0f },
                new WeatherScheduleStep { atSeconds = 40f, presetIndex = Cloudy, transitionSeconds = 20f },
                new WeatherScheduleStep { atSeconds = 80f, presetIndex = HeavyRain, transitionSeconds = 25f },
                new WeatherScheduleStep { atSeconds = 170f, presetIndex = LightRain, transitionSeconds = 20f },
                new WeatherScheduleStep { atSeconds = 230f, presetIndex = Sunny, transitionSeconds = 40f },
            };
        }
    }
}
