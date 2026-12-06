using NUnit.Framework;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>
    /// 左右の前輪の切れ角（アッカーマン機構）の計算を確かめる。
    /// 外側の前輪の角度は、アッカーマン率 1 のとき「cot 外 = cot 内 + トレッド / ホイールベース」になる。
    /// </summary>
    public class SteeringGeometryTests
    {
        // Kaze 200T と同じ寸法（トレッド 1.47m、ホイールベース 2.475m）
        const float Track = 1.47f;
        const float Wheelbase = 2.475f;

        [Test]
        public void アッカーマン率0なら_外側も内側と同じ角度()
        {
            foreach (float deg in new[] { -58f, -12f, 0f, 5f, 40f })
                Assert.AreEqual(deg, VehicleController.OuterSteerAngleDeg(deg, Track, Wheelbase, 0f), 1e-5f);
        }

        [Test]
        public void アッカーマン率1なら_左右の前輪が同じ点を中心に回る角度()
        {
            foreach (float inner in new[] { 5f, 12f, 40f, 58f })
            {
                float outer = VehicleController.OuterSteerAngleDeg(inner, Track, Wheelbase, 1f);
                // cot 外 − cot 内 = トレッド / ホイールベース
                float cotOuter = 1f / Mathf.Tan(outer * Mathf.Deg2Rad);
                float cotInner = 1f / Mathf.Tan(inner * Mathf.Deg2Rad);
                Assert.AreEqual(Track / Wheelbase, cotOuter - cotInner, 1e-3f, $"内側 {inner}°");
                Assert.Less(outer, inner, "外側は内側より少なく切れる");
            }
            // 測った値（docs/pitfalls.md に書いた数値）: 40° → 29.2°、58° → 39.4°
            Assert.AreEqual(29.2f, VehicleController.OuterSteerAngleDeg(40f, Track, Wheelbase, 1f), 0.1f);
            Assert.AreEqual(39.4f, VehicleController.OuterSteerAngleDeg(58f, Track, Wheelbase, 1f), 0.1f);
        }

        [Test]
        public void 左に切っても同じ大きさで_途中の率は間の角度()
        {
            float right = VehicleController.OuterSteerAngleDeg(40f, Track, Wheelbase, 1f);
            float left = VehicleController.OuterSteerAngleDeg(-40f, Track, Wheelbase, 1f);
            Assert.AreEqual(-right, left, 1e-5f, "左に切ると、外側の角度も左向き（マイナス）で同じ大きさ");

            float half = VehicleController.OuterSteerAngleDeg(40f, Track, Wheelbase, 0.5f);
            Assert.AreEqual((40f + right) * 0.5f, half, 1e-4f, "率 0.5 は、左右同じ角度と理想の角度のちょうど間");
        }

        [Test]
        public void 小さく切ったときは_左右の差はわずか()
        {
            // 峠を走るときくらいの切れ角（5°）では、率 1 でも差は 0.25° くらい
            float outer = VehicleController.OuterSteerAngleDeg(5f, Track, Wheelbase, 1f);
            Assert.Less(5f - outer, 0.4f);
            Assert.Greater(5f - outer, 0.1f);
        }
    }
}
