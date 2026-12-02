using NUnit.Framework;
using Mocer.Environment;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>天候（路面の水・天気の移り変わり・ハイドロプレーニング）の計算テスト。</summary>
    public class WeatherTests
    {
        const float Dt = 0.01f;

        static WeatherSimulation NewSimulation()
        {
            return new WeatherSimulation(WeatherPresets.CreateDefaults(), WeatherPresets.CreateChangingPattern(), new TrackWaterParams());
        }

        static void Run(WeatherSimulation sim, float seconds)
        {
            for (int i = 0; i < Mathf.RoundToInt(seconds / Dt); i++) sim.Step(Dt);
        }

        // ---- 路面の水 ----------------------------------------------------------

        [Test]
        public void 大雨が降り出すと_路面は少し遅れて濡れ_水がたまって約3mmで落ち着く()
        {
            WeatherSimulation sim = NewSimulation(); // 晴れで始まる
            Assert.AreEqual(0f, sim.Surface.wetness, 1e-4f);
            sim.SetWeatherInstant(WeatherPresets.HeavyRain, settleSurface: false); // 雨だけ急に降らせる

            Run(sim, 5f);
            Assert.Greater(sim.Surface.wetness, 0.5f, "土砂降りなら数秒で濡れる");
            Assert.Less(sim.Surface.waterDepthMm, 1f, "水がたまるにはもう少しかかる");
            Run(sim, 55f);
            Assert.Greater(sim.Surface.wetness, 0.98f, "1分でしっかり濡れる");
            Run(sim, 120f);
            Assert.AreEqual(3f, sim.Surface.waterDepthMm, 0.15f, "大雨が続くと約3mmの水がたまる");
        }

        [Test]
        public void 小雨では路面はゆっくり濡れ_水たまりはできない()
        {
            WeatherSimulation sim = NewSimulation();
            sim.SetWeatherInstant(WeatherPresets.LightRain, settleSurface: false);
            Run(sim, 10f);
            Assert.That(sim.Surface.wetness, Is.InRange(0.1f, 0.5f), "小雨では10秒ではまだ濡れきらない");
            Run(sim, 230f);
            Assert.Greater(sim.Surface.wetness, 0.98f);
            Assert.Less(sim.Surface.waterDepthMm, 0.3f, "ハイドロプレーニングが起きる深さ（0.3mm）に届かない");
        }

        [Test]
        public void 雨が止むと_まず水が引き_そのあと乾いていく()
        {
            WeatherSimulation sim = NewSimulation();
            sim.SetWeatherInstant(WeatherPresets.HeavyRain, settleSurface: true);
            sim.SetWeatherInstant(WeatherPresets.Sunny, settleSurface: false); // 急に晴れる

            Run(sim, 40f);
            Assert.Less(sim.Surface.waterDepthMm, 1f, "40秒で水はかなり引く");
            Assert.Greater(sim.Surface.wetness, 0.9f, "水が残っている間はまだ乾かない");
            Run(sim, 200f);
            Assert.Less(sim.Surface.wetness, 0.05f, "晴れていれば4分ほどで乾く");
        }

        [Test]
        public void 晴れて暖かいほど速く乾き_夜や曇りで寒いと乾きにくい()
        {
            float sunny = TrackWaterModel.DryingFactor(WeatherSimulation.Sunlight(WeatherPresets.CreateDefaults()[WeatherPresets.Sunny]), 25f);
            float night = TrackWaterModel.DryingFactor(WeatherSimulation.Sunlight(WeatherPresets.CreateDefaults()[WeatherPresets.Night]), 14f);
            float cloudyCold = TrackWaterModel.DryingFactor(0.15f, 8f);
            Assert.AreEqual(1f, sunny, 0.15f, "晴れた昼が基準（約1）");
            Assert.Less(night, sunny * 0.5f);
            Assert.Less(cloudyCold, sunny * 0.6f);
        }

        [Test]
        public void 霧の日は雨がなくても路面がしっとりしている()
        {
            WeatherSimulation sim = NewSimulation();
            sim.SetWeatherInstant(WeatherPresets.Fog, settleSurface: false);
            Run(sim, 300f);
            Assert.AreEqual(sim.Current.dampness, sim.Surface.wetness, 0.01f, "湿り気より乾くことはない");
            Assert.Greater(sim.Surface.wetness, 0.1f);
            Assert.AreEqual(0f, sim.Surface.waterDepthMm);
        }

        // ---- 天気の移り変わり ---------------------------------------------------

        [Test]
        public void 天気は指定した時間をかけて移り変わる()
        {
            WeatherSimulation sim = NewSimulation();
            sim.SetWeather(WeatherPresets.HeavyRain, 10f);
            Assert.IsTrue(sim.IsTransitioning);
            Run(sim, 5f);
            Assert.That(sim.Current.rain, Is.InRange(0.3f, 0.7f), "半分の時間で、だいたい半分");
            Run(sim, 5.1f);
            Assert.IsFalse(sim.IsTransitioning);
            Assert.AreEqual(1f, sim.Current.rain, 1e-4f);
            Assert.AreEqual("大雨", sim.Current.name);
        }

        [Test]
        public void 時刻は近いほうの向きに回って移り変わる()
        {
            Assert.AreEqual(0f, WeatherSettings.LerpHour(22f, 2f, 0.5f), 1e-3f, "22時→2時の中間は0時（12時ではない）");
            Assert.AreEqual(23f, WeatherSettings.LerpHour(22f, 2f, 0.25f), 1e-3f);
            Assert.AreEqual(15f, WeatherSettings.LerpHour(13f, 17f, 0.5f), 1e-3f);
        }

        [Test]
        public void 変化する天気のパターンは決めた時刻に移り変わる()
        {
            WeatherSimulation sim = NewSimulation();
            sim.StartPattern();
            Assert.IsTrue(sim.PatternRunning);
            Assert.AreEqual(WeatherPresets.Sunny, sim.TargetIndex);
            Run(sim, 41f);
            Assert.AreEqual(WeatherPresets.Cloudy, sim.TargetIndex, "40秒で曇りへ");
            Run(sim, 44f);
            Assert.AreEqual(WeatherPresets.HeavyRain, sim.TargetIndex, "80秒で大雨へ");
            Run(sim, 60f);
            Assert.Greater(sim.Surface.waterDepthMm, 1.5f, "大雨の間に水がたまる");
            Run(sim, 200f);
            Assert.AreEqual(WeatherPresets.Sunny, sim.TargetIndex, "最後は晴れ");
            Assert.IsFalse(sim.PatternRunning, "最後まで行ったら止まる");
        }

        [Test]
        public void 太陽は昼に高く_夜は沈んでいる()
        {
            Assert.AreEqual(62f, WeatherSimulation.SunElevationDeg(12f), 0.01f);
            Assert.AreEqual(0f, WeatherSimulation.SunElevationDeg(6f), 0.01f);
            Assert.Less(WeatherSimulation.SunElevationDeg(22f), 0f);
            Assert.AreEqual(1f, WeatherSimulation.Daylight(13f), 0.01f);
            Assert.AreEqual(0f, WeatherSimulation.Daylight(22f), 0.01f);
        }

        // ---- ハイドロプレーニング -------------------------------------------------

        static float KmhAtHalf(TireParams tire, float depth, float wear)
        {
            // ハイドロプレーニングが50%になる速度を探す
            for (float kmh = 20f; kmh < 300f; kmh += 0.5f)
                if (TireModel.HydroplaningAmount(tire, kmh / 3.6f, depth, wear) >= 0.5f) return kmh;
            return float.PositiveInfinity;
        }

        [Test]
        public void ハイドロプレーニングは_浅い水では起きず_深い水を速く走ると起きる()
        {
            var tire = new TireParams();
            Assert.AreEqual(0f, TireModel.HydroplaningAmount(tire, 70f, 0.2f, 0f), "濡れているだけの路面では起きない");
            Assert.AreEqual(0f, TireModel.HydroplaningAmount(tire, 60f / 3.6f, 3f, 0f), "60km/hでは起きない");
            Assert.Greater(TireModel.HydroplaningAmount(tire, 140f / 3.6f, 3f, 0f), 0.9f, "3mmの水を140km/hで走ると浮く");
            float half = KmhAtHalf(tire, 3f, 0f);
            Assert.That(half, Is.InRange(95f, 120f), "新品タイヤ・3mmの水では100km/hを超えたあたりで浮き始める");

            // 速いほど浮く（途中で減らない）
            float previous = 0f;
            for (float kmh = 0f; kmh < 250f; kmh += 5f)
            {
                float h = TireModel.HydroplaningAmount(tire, kmh / 3.6f, 3f, 0f);
                Assert.GreaterOrEqual(h, previous - 1e-6f);
                previous = h;
            }
        }

        [Test]
        public void すり減ったタイヤや深い水たまりでは_低い速度で浮く()
        {
            var tire = new TireParams();
            float fresh = KmhAtHalf(tire, 3f, 0f);
            float worn = KmhAtHalf(tire, 3f, 0.8f);
            float shallow = KmhAtHalf(tire, 1f, 0f);
            float deep = KmhAtHalf(tire, 8f, 0f);
            Assert.Less(worn, fresh - 20f, $"溝が減ると浮きやすい（新品{fresh:0} / 8割摩耗{worn:0} km/h）");
            Assert.Greater(shallow, fresh + 20f, $"浅い水では浮きにくい（1mm {shallow:0} km/h）");
            Assert.Less(deep, fresh, $"深い水たまりでは浮きやすい（8mm {deep:0} km/h）");
        }

        [Test]
        public void ハイドロプレーニング中はグリップがほとんど無くなる()
        {
            var tire = new TireParams();
            TireConditions c = TireConditions.Ideal(tire);
            c.wetness = 1f;
            float wet = TireModel.GripMultiplier(tire, tire.referenceLoad, c);
            c.hydroplaning = 1f;
            float floating = TireModel.GripMultiplier(tire, tire.referenceLoad, c);
            Assert.AreEqual(0.15f, floating / wet, 0.01f);
        }

        [Test]
        public void 濡れた路面では_すり減ったタイヤほど大きくグリップを失う()
        {
            var tire = new TireParams();
            TireConditions fresh = TireConditions.Ideal(tire); fresh.wetness = 1f;
            TireConditions worn = fresh; worn.wear = 0.8f;
            TireConditions dryWorn = TireConditions.Ideal(tire); dryWorn.wear = 0.8f;
            float dry = TireModel.GripMultiplier(tire, tire.referenceLoad, TireConditions.Ideal(tire));
            float wetLossFresh = TireModel.GripMultiplier(tire, tire.referenceLoad, fresh) / dry;
            float wetLossWorn = TireModel.GripMultiplier(tire, tire.referenceLoad, worn) / TireModel.GripMultiplier(tire, tire.referenceLoad, dryWorn);
            Assert.AreEqual(tire.wetGripFactor, wetLossFresh, 0.01f);
            Assert.Less(wetLossWorn, wetLossFresh - 0.1f);
        }
    }
}
