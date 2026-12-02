using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Environment
{
    /// <summary>
    /// 天気の移り変わりと、路面の水の状態を計算する（見た目は扱わない）。
    /// WeatherSystem がこれを毎物理ステップ進め、結果を車と見た目に反映する。
    /// MonoBehaviour ではないので、テストから直接動かして検証できる。
    /// </summary>
    public class WeatherSimulation
    {
        public readonly List<WeatherSettings> presets;
        public readonly List<WeatherScheduleStep> pattern;
        public readonly TrackWaterParams water;

        /// <summary>いまの天気（移り変わりの途中なら、その中間）。</summary>
        public WeatherSettings Current { get; private set; }

        /// <summary>いまの路面の水の状態。</summary>
        public TrackWaterState Surface;

        /// <summary>移り変わる先の天気の番号。</summary>
        public int TargetIndex { get; private set; }

        /// <summary>移り変わる先の天気の名前。</summary>
        public string TargetName => presets[TargetIndex].name;

        /// <summary>いま天気が移り変わっている途中か。</summary>
        public bool IsTransitioning => transitionElapsed < transitionDuration;

        /// <summary>「変化する天気」のパターンを再生中か。</summary>
        public bool PatternRunning { get; private set; }

        /// <summary>パターンを始めてからの時間 [秒]。</summary>
        public float PatternTime { get; private set; }

        WeatherSettings from, to;
        float transitionElapsed, transitionDuration;
        int nextPatternStep;

        public WeatherSimulation(List<WeatherSettings> presets, List<WeatherScheduleStep> pattern, TrackWaterParams water)
        {
            this.presets = presets != null && presets.Count > 0 ? presets : WeatherPresets.CreateDefaults();
            this.pattern = pattern ?? new List<WeatherScheduleStep>();
            this.water = water ?? new TrackWaterParams();
            SetWeatherInstant(0, true);
        }

        /// <summary>天気を transitionSeconds 秒かけて移り変わらせる。路面の水は天気に合わせて自然に変化していく。</summary>
        public void SetWeather(int index, float transitionSeconds)
        {
            index = Mathf.Clamp(index, 0, presets.Count - 1);
            if (transitionSeconds <= 0f)
            {
                SetWeatherInstant(index, false);
                return;
            }
            from = Current.Clone();
            to = presets[index].Clone();
            TargetIndex = index;
            transitionElapsed = 0f;
            transitionDuration = transitionSeconds;
        }

        /// <summary>
        /// 天気をすぐに切り替える。settleSurface なら、路面もその天気が続いたときの状態にする
        /// （例: 大雨を選んだら、最初から路面に水がたまっている）。
        /// </summary>
        public void SetWeatherInstant(int index, bool settleSurface)
        {
            index = Mathf.Clamp(index, 0, presets.Count - 1);
            TargetIndex = index;
            Current = presets[index].Clone();
            from = Current.Clone();
            to = Current.Clone();
            transitionElapsed = transitionDuration = 0f;
            if (settleSurface) Surface = TrackWaterModel.Equilibrium(water, Current.rain, Current.dampness);
        }

        /// <summary>「変化する天気」のパターンを最初から再生する。</summary>
        public void StartPattern()
        {
            if (pattern.Count == 0) return;
            PatternRunning = true;
            PatternTime = 0f;
            nextPatternStep = 0;
            AdvancePattern(true);
        }

        public void StopPattern()
        {
            PatternRunning = false;
        }

        /// <summary>天気と路面の状態を dt 秒進める。</summary>
        public void Step(float dt)
        {
            if (PatternRunning)
            {
                PatternTime += dt;
                AdvancePattern(false);
            }

            if (IsTransitioning)
            {
                transitionElapsed = Mathf.Min(transitionElapsed + dt, transitionDuration);
                float t = Mathf.SmoothStep(0f, 1f, transitionElapsed / transitionDuration);
                Current = WeatherSettings.Lerp(from, to, t);
            }

            float drying = TrackWaterModel.DryingFactor(Sunlight(Current), Current.ambientTemperature);
            TrackWaterModel.Step(ref Surface, water, Current.rain, Current.dampness, drying, dt);
        }

        void AdvancePattern(bool atStart)
        {
            while (nextPatternStep < pattern.Count && pattern[nextPatternStep].atSeconds <= PatternTime)
            {
                WeatherScheduleStep step = pattern[nextPatternStep];
                if (atStart && nextPatternStep == 0) SetWeatherInstant(step.presetIndex, true);
                else SetWeather(step.presetIndex, step.transitionSeconds);
                nextPatternStep++;
            }
            if (nextPatternStep >= pattern.Count && !IsTransitioning) PatternRunning = false;
        }

        // ---- 太陽 -------------------------------------------------------------

        /// <summary>太陽の高さ [度]。6時と18時に地平線、12時に一番高い（62度）。夜はマイナス。</summary>
        public static float SunElevationDeg(float hour)
        {
            return Mathf.Sin((hour - 6f) / 12f * Mathf.PI) * 62f;
        }

        /// <summary>昼らしさ 0=夜 〜 1=昼。日の出・日の入りの前後でなめらかに変わる。</summary>
        public static float Daylight(float hour)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-6f, 6f, SunElevationDeg(hour)));
        }

        /// <summary>地面に届く日差しの強さ 0〜1。太陽が高く、雲が少ないほど強い。</summary>
        public static float Sunlight(WeatherSettings w)
        {
            float elevation = SunElevationDeg(w.timeOfDay) * Mathf.Deg2Rad;
            return Mathf.Clamp01(Mathf.Sin(elevation)) * (1f - 0.8f * Mathf.Clamp01(w.cloudCover));
        }
    }
}
