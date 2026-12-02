using NUnit.Framework;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>タイヤの温度と摩耗の計算テスト。</summary>
    public class TireThermalModelTests
    {
        const float Dt = 0.01f;
        const float Ambient = 25f;
        const float Load = 3300f;

        TireParams tire;

        [SetUp]
        public void SetUp()
        {
            tire = new TireParams();
        }

        TireState Run(TireState state, float seconds, float slidePower, float speed, float wetness = 0f, float wearScale = 1f)
        {
            int steps = Mathf.RoundToInt(seconds / Dt);
            for (int i = 0; i < steps; i++)
                TireThermalModel.Step(tire, ref state, slidePower, Load, speed, Ambient, wetness, Dt, wearScale);
            return state;
        }

        [Test]
        public void 滑らずに走るだけなら_ほどほどの温度で落ち着き_ほとんど減らない()
        {
            var state = new TireState { temperature = Ambient };
            state = Run(state, 600f, 0f, 30f); // 108km/hで10分
            Assert.That(state.temperature, Is.InRange(Ambient + 3f, Ambient + 30f));
            Assert.AreEqual(TireThermalModel.EquilibriumTemperature(tire, 0f, Load, 30f, Ambient), state.temperature, 1f, "計算上の落ち着く温度と一致");
            Assert.AreEqual(0f, state.wear, 1e-6f, "滑らなければ摩耗しない");
        }

        [Test]
        public void 滑らせると温度が上がる()
        {
            var rolling = Run(new TireState { temperature = 50f }, 20f, 0f, 20f);
            var sliding = Run(new TireState { temperature = 50f }, 20f, 30000f, 20f); // ドリフト中の後輪くらいの滑り
            Assert.Greater(sliding.temperature, rolling.temperature + 20f);
        }

        [Test]
        public void 摩耗は滑りで使ったエネルギーに比例する()
        {
            // 適温のまま（熱による割り増し無し）で、決まったエネルギーぶん滑らせる
            var state = new TireState { temperature = tire.optimalTemperature };
            const float power = 20000f, seconds = 10f;
            // 温度が変わらないよう、1ステップごとに適温へ戻しながら進める
            for (int i = 0; i < Mathf.RoundToInt(seconds / Dt); i++)
            {
                TireThermalModel.Step(tire, ref state, power, Load, 20f, Ambient, 0f, Dt);
                state.temperature = tire.optimalTemperature;
            }
            Assert.AreEqual(power * seconds / tire.wearEnergy, state.wear, 1e-4f);

            // 2倍の強さで滑らせれば、同じ時間で2倍減る
            var twice = new TireState { temperature = tire.optimalTemperature };
            for (int i = 0; i < Mathf.RoundToInt(seconds / Dt); i++)
            {
                TireThermalModel.Step(tire, ref twice, power * 2f, Load, 20f, Ambient, 0f, Dt);
                twice.temperature = tire.optimalTemperature;
            }
            Assert.AreEqual(state.wear * 2f, twice.wear, 1e-4f);
        }

        [Test]
        public void 熱くなりすぎたタイヤは減りが早い()
        {
            Assert.AreEqual(1f, TireThermalModel.OverheatWearFactor(tire, tire.optimalTemperature), 1e-4f, "適温では割り増し無し");
            Assert.AreEqual(1f, TireThermalModel.OverheatWearFactor(tire, Ambient), 1e-4f, "冷えていても割り増し無し");
            Assert.Greater(TireThermalModel.OverheatWearFactor(tire, tire.optimalTemperature + tire.temperatureWindow), 1.5f, "熱すぎると早く減る");
        }

        [Test]
        public void 熱いタイヤは走行風で冷え_速いほど早く冷える()
        {
            var hot = new TireState { temperature = 130f };
            var slow = Run(hot, 20f, 0f, 5f);
            var fast = Run(hot, 20f, 0f, 40f);
            Assert.Less(slow.temperature, 130f, "滑らせなければ冷える");
            Assert.Less(fast.temperature, slow.temperature - 5f, "速く走るほうがよく冷える");
        }

        [Test]
        public void 濡れた路面ではタイヤが温まりにくい()
        {
            var dry = Run(new TireState { temperature = 50f }, 30f, 20000f, 20f, wetness: 0f);
            var wet = Run(new TireState { temperature = 50f }, 30f, 20000f, 20f, wetness: 1f);
            Assert.Less(wet.temperature, dry.temperature - 10f);
        }

        [Test]
        public void 摩耗の倍率を0にすると減らない()
        {
            var state = Run(new TireState { temperature = 60f }, 30f, 30000f, 20f, wearScale: 0f);
            Assert.AreEqual(0f, state.wear);
            Assert.Greater(state.temperature, 60f, "温度は変化する");
        }

        [Test]
        public void 摩耗は1を超えない()
        {
            var state = Run(new TireState { temperature = 60f }, 600f, 60000f, 20f);
            Assert.AreEqual(1f, state.wear);
        }

        [Test]
        public void 摩耗のグリップ低下は_8割まではゆるやかで_そこから急に落ちる()
        {
            float at0 = TireModel.WearGripFactor(tire, 0f);
            float at80 = TireModel.WearGripFactor(tire, 0.8f);
            float at100 = TireModel.WearGripFactor(tire, 1f);
            Assert.AreEqual(1f, at0, 1e-5f);
            Assert.AreEqual(tire.wornGripFactor, at100, 1e-5f);
            float early = (at0 - at80) / 0.8f;   // 0〜80%での、摩耗1あたりの低下
            float late = (at80 - at100) / 0.2f;  // 80〜100%での、摩耗1あたりの低下
            Assert.Greater(late, early * 2.5f);
            // 途中で増えたりしない
            float previous = 1f;
            for (float w = 0f; w <= 1.0001f; w += 0.02f)
            {
                float f = TireModel.WearGripFactor(tire, w);
                Assert.LessOrEqual(f, previous + 1e-6f);
                previous = f;
            }
        }

        [Test]
        public void 冷えたタイヤと熱すぎるタイヤはグリップが落ちる()
        {
            Assert.AreEqual(1f, TireModel.TemperatureGripFactor(tire, tire.optimalTemperature), 1e-5f);
            float cold = TireModel.TemperatureGripFactor(tire, Ambient);
            float hot = TireModel.TemperatureGripFactor(tire, 140f);
            Assert.That(cold, Is.InRange(0.93f, 0.99f), "冷えていると数%落ちる");
            Assert.Less(hot, 0.9f, "熱ダレすると1割以上落ちる");
            float warm = TireModel.TemperatureGripFactor(tire, tire.optimalTemperature - 30f);
            float hotSame = TireModel.TemperatureGripFactor(tire, tire.optimalTemperature + 30f);
            Assert.Greater(warm, hotSame, "同じ温度差なら、冷えている側より熱すぎる側のほうが大きく落ちる");
        }
    }
}
