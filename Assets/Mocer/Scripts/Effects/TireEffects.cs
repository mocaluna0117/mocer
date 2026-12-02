using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Effects
{
    /// <summary>
    /// 1台ぶんのタイヤの煙とスキッド痕。タイヤが路面に対して滑る速さ（横滑り＋空転・ロック）が大きいほど濃くなる。
    /// 濡れた路面では煙はほとんど出ない（水しぶきは天候の仕組みが出す）。
    /// </summary>
    public class TireEffects : MonoBehaviour
    {
        public VehicleController car;
        public Material smokeMaterial;
        public SkidMarks skidMarks;

        [Tooltip("この速さ [m/s] より速く滑ると、煙と跡が出始める")]
        public float slideThreshold = 3.5f;

        readonly ParticleSystem[] smoke = new ParticleSystem[4];
        readonly Vector3[] lastMark = new Vector3[4];
        readonly bool[] marking = new bool[4];
        readonly float[] emitDebt = new float[4]; // まだ出していない煙の粒（端数）

        [Tooltip("いちばん濃いときに、1輪から1秒に出す煙の粒の数")]
        public float particlesPerSecond = 60f;

        /// <summary>いまの煙の濃さ（4輪の最大、0〜1。テスト用）。</summary>
        public float SmokeLevel { get; private set; }

        /// <summary>これまでに出した煙の粒の数（テスト用）。</summary>
        public int Emitted { get; private set; }

        void Start()
        {
            for (int i = 0; i < 4; i++) smoke[i] = CreateSmoke(i);
        }

        /// <summary>
        /// 1輪の煙と跡の濃さ 0〜1（ぬれ具合は入れない）。
        /// ゴムが本当に路面をこすって滑っている速さ（WheelState.SlidingSpeed）で決める。
        /// 以前は「こすれる速さ」だけで決めていて、100km/h を超えると ABS のブレーキ（タイヤはロックしていない）でも
        /// 煙と跡が出て、ロックしたように見えた（2026-12-03 のユーザーの声）。本物でも、ABS のブレーキで煙はまず出ない。
        /// </summary>
        public static float LevelOf(WheelState w, float threshold = 3.5f)
        {
            return Mathf.Clamp01((w.SlidingSpeed - threshold) / 12f);
        }

        ParticleSystem CreateSmoke(int index)
        {
            var go = new GameObject("TireSmoke" + index);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.9f, 1.6f);
            main.startColor = new Color(0.88f, 0.88f, 0.9f, 0.3f);
            main.gravityModifier = -0.02f;
            main.maxParticles = 220;
            var emission = ps.emission;
            emission.enabled = false; // 自分で Emit する
            var shape = ps.shape;
            shape.enabled = false;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.6f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = smokeMaterial;
            renderer.sortingFudge = 10f;
            ps.Play();
            return ps;
        }

        void Update()
        {
            if (car == null || !car.IsReady || car.Body == null) return;
            float dt = Time.deltaTime;
            float wet = Mathf.Clamp01(car.SurfaceWetness); // タイヤの下の路面のぬれ具合（トンネルの中は乾いている）
            SmokeLevel = 0f;
            Vector3 carVelocity = car.Body.linearVelocity;
            for (int i = 0; i < 4; i++)
            {
                WheelState w = car.Wheels[i];
                if (!w.grounded) { marking[i] = false; continue; }
                float level = LevelOf(w, slideThreshold);

                // 煙: 乾いた路面ほど多い
                float smokeLevel = level * (1f - wet * 0.9f);
                SmokeLevel = Mathf.Max(SmokeLevel, smokeLevel);
                if (smokeLevel > 0.02f && smoke[i] != null && dt > 0f)
                {
                    // 画面の更新回数（フレームレート）に関係なく、1秒あたりの数が同じになるように端数を持ち越す
                    emitDebt[i] = Mathf.Min(emitDebt[i] + smokeLevel * particlesPerSecond * dt, 8f);
                    int count = Mathf.FloorToInt(emitDebt[i]);
                    emitDebt[i] -= count;
                    for (int n = 0; n < count; n++)
                    {
                        var p = new ParticleSystem.EmitParams
                        {
                            position = w.contactPoint + w.contactNormal * 0.25f + Random.insideUnitSphere * 0.15f,
                            velocity = carVelocity * 0.25f + Random.insideUnitSphere * 0.8f + Vector3.up * 0.4f,
                            startColor = new Color(0.9f, 0.9f, 0.92f, 0.12f + 0.3f * smokeLevel)
                        };
                        smoke[i].Emit(p, 1);
                        Emitted++;
                    }
                }

                // スキッド痕
                if (skidMarks != null && level > 0f)
                {
                    Vector3 point = w.contactPoint;
                    // 車が走れる距離より遠くへ飛んでいたら（やり直し・リセットなどの瞬間移動）、線をつながずに描き始めからにする
                    float reach = carVelocity.magnitude * dt * 2f + 1f;
                    if (marking[i] && (point - lastMark[i]).sqrMagnitude > reach * reach) marking[i] = false;
                    if (!marking[i]) { lastMark[i] = point; marking[i] = true; }
                    else if ((point - lastMark[i]).sqrMagnitude > 0.3f * 0.3f)
                    {
                        AxleSpec axle = i < 2 ? car.spec.front : car.spec.rear;
                        skidMarks.Add(lastMark[i], point, w.contactNormal, axle.wheelWidth, 0.25f + 0.5f * level);
                        lastMark[i] = point;
                    }
                }
                else marking[i] = false;
            }
        }
    }
}
