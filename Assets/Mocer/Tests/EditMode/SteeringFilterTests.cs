using NUnit.Framework;
using Mocer.Controls;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>
    /// キーボードのハンドル補正（SteeringFilter）の自動テスト。
    /// 車を走らせずに、滑り角などを決めた値にして、前輪の角度がどうなるかだけを確かめる。
    /// </summary>
    public class SteeringFilterTests
    {
        const float Dt = 0.01f;
        const float MaxAngle = 40f;

        // 右へドリフトしているときの値（右が＋）。前輪・後輪とも左向き（－）に滑っている
        const float FrontSlip = -25f;
        const float RearSlip = -30f;

        /// <summary>同じ条件で1秒間入力を続けたあとの前輪の角度 [度]。</summary>
        static float AngleAfter(SteeringFilter f, float input, float throttle, float brake, float rearSlip = RearSlip, float seconds = 1f)
        {
            for (float t = 0f; t < seconds; t += Dt)
                f.Update(input, 20f, FrontSlip, rearSlip, MaxAngle, Dt, 2.5f, throttle, 0f, brake);
            return f.AngleDeg;
        }

        static SteeringFilter KeyboardFilter() => ControlProfile.Keyboard().steering;

        /// <summary>逆向きのキーを弱める設定（counterInputScale）を入れたキーボードの補正。初期設定では使っていない。</summary>
        static SteeringFilter WithCounterScale(float scale)
        {
            SteeringFilter f = KeyboardFilter();
            f.counterInputScale = scale;
            f.driftHoldInput = 0f; // ←→を離したときの切り込みを残す働きは、ここでは比べないので切る
            return f;
        }

        [Test]
        public void 逆向きのキーを弱める設定は_ドリフト中だけ効く()
        {
            // ←→を離したとき（補助のカウンターだけ）と、逆向きのキー（←）を押したときの差
            float none = AngleAfter(WithCounterScale(0.3f), 0f, 1f, 0f);
            float weak = AngleAfter(WithCounterScale(0.3f), -1f, 1f, 0f);
            float full = AngleAfter(WithCounterScale(1f), -1f, 1f, 0f);
            Debug.Log($"[STEER] 補助だけ{none:0.0}° ←を押す: 弱める{weak:0.0}° 弱めない{full:0.0}°");
            Assert.AreEqual(0.3f * (none - full), none - weak, 0.5f, "キーで足す量が3割になる");

            // 後輪がほとんど滑っていない（3°）ときは、ふつうのハンドルとして逆へ切れる
            Assert.AreEqual(AngleAfter(WithCounterScale(1f), -1f, 0f, 0f, -3f), AngleAfter(WithCounterScale(0.3f), -1f, 0f, 0f, -3f), 0.01f);
        }

        [Test]
        public void ドリフト中のブレーキで曲がる向きのキーを効かせる設定は_ドリフトの途中だけ効く()
        {
            // brakeTurnIn を入れた場合: アクセルでドリフトしてからブレーキを踏むと、→（曲がる向き）が効く
            SteeringFilter on = KeyboardFilter();
            on.brakeTurnIn = 1f;
            AngleAfter(on, 1f, 1f, 0f, RearSlip, 0.5f); // アクセルでドリフトしている
            float withTurnIn = AngleAfter(on, 1f, 0f, 1f);

            SteeringFilter off = KeyboardFilter();
            AngleAfter(off, 1f, 1f, 0f, RearSlip, 0.5f);
            float without = AngleAfter(off, 1f, 0f, 1f);
            Debug.Log($"[STEER] ドリフト中のブレーキで→: 効かせる{withTurnIn:0.0}° 効かせない{without:0.0}°");
            Assert.Greater(withTurnIn, without + 3f, "→が効いて、カウンターが少なくなる");

            // グリップで曲がっている途中のブレーキ（アクセルでドリフトしていない）では、これまでどおり切り込みを止める
            SteeringFilter grip = KeyboardFilter();
            grip.brakeTurnIn = 1f;
            float gripOn = AngleAfter(grip, 1f, 0f, 1f);
            float gripOff = AngleAfter(KeyboardFilter(), 1f, 0f, 1f);
            Assert.AreEqual(gripOff, gripOn, 0.01f, "グリップ走行中のブレーキは変わらない");
        }
    }
}
