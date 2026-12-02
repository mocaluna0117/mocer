using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Audio
{
    /// <summary>
    /// 1台ぶんの車の音を鳴らす。音そのものは CarSoundSynth がその場で合成する。
    /// 自分の車は大きく、ほかの車はカメラからの距離で小さくし、左右にも振り分ける。
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class CarAudio : MonoBehaviour
    {
        public VehicleController car;
        [Tooltip("自分の車か（ほかの車は距離で小さくなる）")]
        public bool isPlayer = true;
        [Tooltip("ほかの車の音が聞こえなくなる距離 [m]")]
        public float hearingDistance = 140f;

        CarSoundSynth synth;
        AudioSource source;
        int lastWallHits;

        /// <summary>音の合成器（テスト用）。</summary>
        public CarSoundSynth Synth => synth;

        void Start()
        {
            if (isPlayer) Mocer.Hud.MenuKit.ApplyVolume(); // 設定の音量（コースのシーンから直接始めたときも効くように）
            int rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            synth = new CarSoundSynth(rate) { volume = 0f };
            if (car != null && car.spec != null)
            {
                synth.turbo = car.spec.engine.turbo;
                synth.cylinders = car.spec.engine.redlineRpm > 7800f ? 4 : (car.spec.body.style == BodyStyle.GT ? 6 : 4);
            }
            source = GetComponent<AudioSource>();
            // 音の処理（OnAudioFilterRead）を動かすために、中身が「1」だけの短い音をくり返し再生しておく。
            // 実際の音は OnAudioFilterRead で上書きする
            var clip = AudioClip.Create("CarAudioCarrier", rate, 1, rate, false);
            var ones = new float[rate];
            for (int i = 0; i < ones.Length; i++) ones[i] = 1f;
            clip.SetData(ones, 0);
            source.clip = clip;
            source.loop = true;
            source.spatialBlend = 0f;   // 左右の振り分けと距離による音量は自分で計算する
            source.dopplerLevel = 0f;
            source.playOnAwake = false;
            source.priority = isPlayer ? 0 : 128;
            source.Play();
            if (car != null) lastWallHits = car.WallHitCount;
        }

        /// <summary>
        /// 1輪の鳴きの強さ 0〜1（ぬれ具合は入れない）。限界の少し手前から鳴き始める（WheelState.SquealSpeed）。
        /// 以前は「こすれる速さ」だけで決めていて、速いときは限界に遠いゆるいカーブでも鳴いていた。
        /// </summary>
        public static float SquealLevelOf(WheelState w)
        {
            return Mathf.Clamp01((w.SquealSpeed - 2.5f) / 10f);
        }

        void Update()
        {
            if (synth == null) return;
            if (car == null || !car.IsReady)
            {
                synth.volume = 0f;
                return;
            }

            Powertrain pt = car.Powertrain;
            synth.rpm = pt.EngineRpm;
            synth.load = car.command.throttle;
            synth.boost = pt.Boost;

            // タイヤが鳴く強さ。乾いた路面はキーッ、濡れた路面はシャー
            float slideLevel = 0f;
            for (int i = 0; i < car.Wheels.Length; i++)
                if (car.Wheels[i].grounded) slideLevel = Mathf.Max(slideLevel, SquealLevelOf(car.Wheels[i]));
            float wet = Mathf.Clamp01(car.SurfaceWetness); // タイヤの下の路面のぬれ具合（トンネルの中は乾いている）
            synth.squeal = slideLevel * (1f - wet);
            float speed = Mathf.Abs(car.ForwardSpeed);
            synth.hiss = wet * Mathf.Clamp01(speed / 25f) * 0.6f + slideLevel * wet * 0.4f;
            synth.wind = Mathf.Clamp01(speed / 70f) * Mathf.Clamp01(speed / 70f) * (isPlayer ? 0.7f : 0.2f);

            // 壁にぶつかったら衝突音
            if (car.WallHitCount != lastWallHits)
            {
                lastWallHits = car.WallHitCount;
                synth.TriggerImpact(Mathf.Clamp01(0.4f + speed / 30f));
            }

            // 一時停止中（ゲームの時間が止まっている間）と、テスト中は鳴らさない
            float volume = Time.timeScale > 0f && !GameAudio.Muted ? 1f : 0f;
            float pan = 0f;
            if (!isPlayer)
            {
                Camera cam = Camera.main;
                if (cam != null)
                {
                    Vector3 offset = car.transform.position - cam.transform.position;
                    float distance = offset.magnitude;
                    float near = Mathf.Clamp01(1f - distance / hearingDistance);
                    volume *= 0.55f * near * near;
                    if (distance > 0.1f) pan = Mathf.Clamp(Vector3.Dot(offset / distance, cam.transform.right), -1f, 1f) * 0.7f;
                }
            }
            synth.volume = volume;
            synth.pan = pan;
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            CarSoundSynth s = synth;
            if (s == null)
            {
                System.Array.Clear(data, 0, data.Length);
                return;
            }
            s.Render(data, channels);
        }
    }
}
