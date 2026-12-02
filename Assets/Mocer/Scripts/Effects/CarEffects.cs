using Mocer.Environment;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Effects
{
    /// <summary>
    /// シーンのすべての車に、タイヤの煙・スキッド痕・音を付ける。シーン作成メニューがコースに1つ置く。
    /// マテリアルはシーン作成メニューがアセットとして作って渡す（アプリにしたときも確実に入るように）。無いときはその場で作る。
    /// </summary>
    public class CarEffects : MonoBehaviour
    {
        public Material smokeMaterial;
        public Material skidMaterial;
        [Tooltip("車の音（エンジン・スキール・風・衝突）も鳴らす")]
        public bool withSound = true;

        SkidMarks skidMarks;
        float nextScan;

        /// <summary>マテリアルがシーンに無く、その場で作ったか（シーン作成メニューで作り直していない古いシーン）。</summary>
        public bool UsedFallbackMaterials { get; private set; }

        void Start()
        {
            UsedFallbackMaterials = smokeMaterial == null || skidMaterial == null;
            if (smokeMaterial == null) smokeMaterial = EffectMaterials.CreateParticleMaterial("TireSmoke", new Color(0.9f, 0.9f, 0.92f, 0.5f), EffectMaterials.CreateSoftDotTexture());
            if (skidMaterial == null) skidMaterial = EffectMaterials.CreateParticleMaterial("SkidMark", Color.white, null);
            var go = new GameObject("SkidMarks");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = skidMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            skidMarks = go.AddComponent<SkidMarks>();
            Scan();
        }

        void Update()
        {
            if (Time.unscaledTime >= nextScan) Scan();
        }

        /// <summary>まだ煙と跡の仕組みが付いていない車（見た目のある車だけ）に付ける。</summary>
        void Scan()
        {
            nextScan = Time.unscaledTime + 1f;
            foreach (VehicleController car in VehicleController.All)
            {
                if (car == null || car.GetComponentInChildren<TireEffects>() != null || !CarFactory.HasVisuals(car)) continue;
                var fx = new GameObject("TireEffects").AddComponent<TireEffects>();
                fx.transform.SetParent(car.transform, false);
                fx.car = car;
                fx.smokeMaterial = smokeMaterial;
                fx.skidMarks = skidMarks;

                if (withSound)
                {
                    var soundObject = new GameObject("CarAudio");
                    soundObject.transform.SetParent(car.transform, false);
                    soundObject.AddComponent<AudioSource>();
                    var sound = soundObject.AddComponent<Mocer.Audio.CarAudio>();
                    sound.car = car;
                    sound.isPlayer = car.GetComponent<Mocer.Controls.PlayerDriverInput>() != null;
                }
            }
        }

        public SkidMarks Marks => skidMarks;
    }
}
