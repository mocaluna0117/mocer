using NUnit.Framework;
using Mocer.Controls;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>前の版で作ったシーン（古い補正の設定が保存されている）でも、新しい補正の初期値で動くことを確かめる。</summary>
    public class ControlProfileUpgradeTests
    {
        [Test]
        public void 古いシーンの補正の設定は_新しい初期値に置き換わる()
        {
            CarSpec spec = CarSpecFactory.CreateFRTurboCoupe();
            VehicleController car = CarFactory.Create(spec, withVisuals: false);
            GameObject go = car.gameObject;
            go.SetActive(false); // 起動前に、古いシーンと同じ状態（版の番号なし・新しい項目は0）にする
            var input = go.AddComponent<PlayerDriverInput>();
            input.keyboard = new ControlProfile { spinGuard = 0.8f };
            input.gamepad = new ControlProfile();
            Assert.AreEqual(0, input.keyboard.version);
            Assert.AreEqual(0f, input.keyboard.steering.driftHoldInput);

            go.SetActive(true); // ここで Awake が動く
            float hold = input.keyboard.steering.driftHoldInput;
            float release = input.keyboard.steering.handbrakeRelease;
            float pedal = input.keyboard.driftPedalFall;
            int version = input.keyboard.version, padVersion = input.gamepad.version;
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(spec);

            Assert.AreEqual(ControlProfile.CurrentVersion, version);
            Assert.AreEqual(ControlProfile.CurrentVersion, padVersion);
            Assert.AreEqual(ControlProfile.Keyboard().steering.driftHoldInput, hold, "ドリフトを保つ補正が入る");
            Assert.AreEqual(ControlProfile.Keyboard().steering.handbrakeRelease, release);
            Assert.AreEqual(ControlProfile.Keyboard().driftPedalFall, pedal);
        }

        [Test]
        public void 新しい版の設定は_そのまま使う()
        {
            CarSpec spec = CarSpecFactory.CreateFRTurboCoupe();
            VehicleController car = CarFactory.Create(spec, withVisuals: false);
            GameObject go = car.gameObject;
            go.SetActive(false);
            var input = go.AddComponent<PlayerDriverInput>();
            input.keyboard.spinGuard = 0.33f; // インスペクターで変えた値のつもり
            go.SetActive(true);
            float guard = input.keyboard.spinGuard;
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(spec);
            Assert.AreEqual(0.33f, guard, 1e-5f, "自分で変えた設定は消えない");
        }
    }
}
