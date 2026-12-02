using NUnit.Framework;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>
    /// タイヤモデルの計算が、狙いどおりの性質を持っているかを確かめるテスト。
    /// Unityのメニュー Window > General > Test Runner の EditMode タブから実行できる。
    /// </summary>
    public class TireModelTests
    {
        TireParams tire;
        TireConditions ideal;
        float load;

        [SetUp]
        public void SetUp()
        {
            tire = new TireParams();
            ideal = TireConditions.Ideal(tire);
            load = tire.referenceLoad; // 基準荷重なら荷重感度の補正がかからない
        }

        static float PeakTan(TireParams p) => Mathf.Tan(p.peakSlipAngleDeg * Mathf.Deg2Rad);

        [Test]
        public void 滑っていなければ力は出ない()
        {
            TireModel.Evaluate(tire, load, 0f, 0f, ideal, out float fx, out float fy);
            Assert.AreEqual(0f, fx, 1e-3f);
            Assert.AreEqual(0f, fy, 1e-3f);
        }

        [Test]
        public void 浮いているタイヤは力を出さない()
        {
            TireModel.Evaluate(tire, 0f, 0.5f, 0.5f, ideal, out float fx, out float fy);
            Assert.AreEqual(0f, fx);
            Assert.AreEqual(0f, fy);
        }

        [Test]
        public void 横力は滑りを打ち消す向きに出る()
        {
            TireModel.Evaluate(tire, load, 0f, +0.05f, ideal, out _, out float fyRight);
            TireModel.Evaluate(tire, load, 0f, -0.05f, ideal, out _, out float fyLeft);
            Assert.Less(fyRight, 0f, "右へ滑っているなら左向き(-)の力");
            Assert.Greater(fyLeft, 0f, "左へ滑っているなら右向き(+)の力");
            Assert.AreEqual(-fyRight, fyLeft, 1e-2f, "左右対称");
        }

        [Test]
        public void 前後力は駆動で前向き_制動で後ろ向き()
        {
            TireModel.Evaluate(tire, load, +0.05f, 0f, ideal, out float fxDrive, out _);
            TireModel.Evaluate(tire, load, -0.05f, 0f, ideal, out float fxBrake, out _);
            Assert.Greater(fxDrive, 0f);
            Assert.Less(fxBrake, 0f);
        }

        [Test]
        public void 設定したスリップ角で横力が最大になり_その大きさは摩擦係数かける荷重()
        {
            float best = 0f, bestTan = 0f;
            for (float t = 0.005f; t < 1f; t += 0.0025f)
            {
                TireModel.Evaluate(tire, load, 0f, t, ideal, out _, out float fy);
                if (-fy > best) { best = -fy; bestTan = t; }
            }
            Assert.AreEqual(PeakTan(tire), bestTan, 0.005f, "最大になる位置");
            Assert.AreEqual(tire.peakFrictionLat * load, best, load * 0.002f, "最大値");
        }

        [Test]
        public void 設定したスリップ率で前後力が最大になる()
        {
            float best = 0f, bestKappa = 0f;
            for (float k = 0.005f; k < 1f; k += 0.0025f)
            {
                TireModel.Evaluate(tire, load, k, 0f, ideal, out float fx, out _);
                if (fx > best) { best = fx; bestKappa = k; }
            }
            Assert.AreEqual(tire.peakSlipRatio, bestKappa, 0.005f);
            Assert.AreEqual(tire.peakFrictionLong * load, best, load * 0.002f);
        }

        [Test]
        public void 限界を大きく超えると_設定した割合までグリップが落ちる()
        {
            TireModel.Evaluate(tire, load, 0f, 50f, ideal, out _, out float fy);
            float expected = tire.peakFrictionLat * load * tire.slideGripRatio;
            Assert.AreEqual(expected, -fy, expected * 0.03f);
        }

        [Test]
        public void ホイールスピンさせると横に踏ん張れなくなる()
        {
            // 同じスリップ角のまま、駆動輪を空転させる（パワースライドの原理）
            TireModel.Evaluate(tire, load, 0f, PeakTan(tire), ideal, out _, out float fyGrip);
            TireModel.Evaluate(tire, load, 0.6f, PeakTan(tire), ideal, out _, out float fySpin);
            Assert.Less(Mathf.Abs(fySpin), Mathf.Abs(fyGrip) * 0.5f);
        }

        [Test]
        public void 前後と横の合力は摩擦円を超えない()
        {
            var random = new System.Random(1);
            for (int i = 0; i < 2000; i++)
            {
                float kappa = (float)(random.NextDouble() * 4 - 2);
                float tan = (float)(random.NextDouble() * 4 - 2);
                TireModel.Evaluate(tire, load, kappa, tan, ideal, out float fx, out float fy);
                float nx = fx / (tire.peakFrictionLong * load);
                float ny = fy / (tire.peakFrictionLat * load);
                Assert.LessOrEqual(Mathf.Sqrt(nx * nx + ny * ny), 1.0001f, $"kappa={kappa} tan={tan}");
            }
        }

        [Test]
        public void 荷重が増えると力は増えるが_摩擦係数は下がる()
        {
            TireModel.Evaluate(tire, load, 0f, PeakTan(tire), ideal, out _, out float fy1);
            TireModel.Evaluate(tire, load * 2f, 0f, PeakTan(tire), ideal, out _, out float fy2);
            Assert.Greater(-fy2, -fy1, "荷重が増えれば力そのものは増える");
            Assert.Less(-fy2 / (load * 2f), -fy1 / load, "荷重あたりの力（摩擦係数）は下がる");
        }

        [Test]
        public void 濡れた路面ではグリップが下がる()
        {
            TireConditions wet = ideal;
            wet.wetness = 1f;
            float dry = TireModel.GripMultiplier(tire, load, ideal);
            float wetGrip = TireModel.GripMultiplier(tire, load, wet);
            Assert.AreEqual(tire.wetGripFactor, wetGrip / dry, 0.01f);
        }

        [Test]
        public void 摩耗が進むほどグリップが下がり_雨ではさらに下がる()
        {
            TireConditions half = ideal; half.wear = 0.5f;
            TireConditions worn = ideal; worn.wear = 1f;
            float fresh = TireModel.GripMultiplier(tire, load, ideal);
            float mid = TireModel.GripMultiplier(tire, load, half);
            float end = TireModel.GripMultiplier(tire, load, worn);
            Assert.Less(mid, fresh);
            Assert.Less(end, mid);
            Assert.AreEqual(tire.wornGripFactor, end / fresh, 0.01f);

            // 雨の影響は、摩耗したタイヤのほうが大きい
            TireConditions freshWet = ideal; freshWet.wetness = 1f;
            TireConditions wornWet = worn; wornWet.wetness = 1f;
            float freshLoss = TireModel.GripMultiplier(tire, load, freshWet) / fresh;
            float wornLoss = TireModel.GripMultiplier(tire, load, wornWet) / end;
            Assert.Less(wornLoss, freshLoss);
        }

        [Test]
        public void 摩耗すると限界を超えた後の落ち込みが大きくなる()
        {
            TireConditions worn = ideal; worn.wear = 1f;
            Assert.Less(TireModel.SlideRatio(tire, worn), TireModel.SlideRatio(tire, ideal));
        }

        [Test]
        public void 適温から外れるとグリップが下がる()
        {
            TireConditions cold = ideal; cold.temperature = tire.optimalTemperature - 60f;
            TireConditions hot = ideal; hot.temperature = tire.optimalTemperature + 60f;
            float best = TireModel.GripMultiplier(tire, load, ideal);
            Assert.Less(TireModel.GripMultiplier(tire, load, cold), best);
            Assert.Less(TireModel.GripMultiplier(tire, load, hot), best);
        }

        [Test]
        public void 曲がる方向へ少し傾けると横グリップが増え_逆へ傾けると減る()
        {
            // 右へ滑っている（tan>0）とき、タイヤは左向き(-)の力を出す。左へ傾ける=力の方向へ傾ける
            float Peak(float camberDeg)
            {
                TireConditions c = ideal;
                c.camberDeg = camberDeg;
                float best = 0f;
                for (float t = 0.01f; t < 0.6f; t += 0.005f)
                {
                    TireModel.Evaluate(tire, load, 0f, t, c, out _, out float fy);
                    best = Mathf.Max(best, -fy);
                }
                return best;
            }
            float upright = Peak(0f);
            Assert.Greater(Peak(-3f), upright, "力の方向（左）へ3度傾けると増える");
            Assert.Less(Peak(+3f), upright, "逆（右）へ3度傾けると減る");
            Assert.Less(Peak(-12f), upright, "傾けすぎると減る");
        }

        [Test]
        public void 傾いたタイヤは滑っていなくても傾いた側へ力を出す()
        {
            TireConditions right = ideal; right.camberDeg = 3f;
            TireConditions left = ideal; left.camberDeg = -3f;
            TireModel.Evaluate(tire, load, 0f, 0f, right, out _, out float fyRight);
            TireModel.Evaluate(tire, load, 0f, 0f, left, out _, out float fyLeft);
            Assert.Greater(fyRight, 50f, "右へ傾いていれば右向き(+)");
            Assert.Less(fyLeft, -50f, "左へ傾いていれば左向き(-)");
            Assert.AreEqual(-fyRight, fyLeft, 1f, "左右対称");
        }

        [Test]
        public void 路面のグリップ倍率がそのまま効く()
        {
            TireConditions grass = ideal; grass.surfaceGrip = 0.6f;
            float ratio = TireModel.GripMultiplier(tire, load, grass) / TireModel.GripMultiplier(tire, load, ideal);
            Assert.AreEqual(0.6f, ratio, 1e-4f);
        }
    }
}
