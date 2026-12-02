using NUnit.Framework;
using Mocer.Audio;
using Mocer.Core;
using Mocer.Effects;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>合成した車の音・一時停止・スキッド痕の自動テスト。</summary>
    public class SoundAndPauseTests
    {
        const int Rate = 48000;

        static float[] Render(CarSoundSynth s, float seconds, int channels = 2)
        {
            var data = new float[(int)(Rate * seconds) * channels];
            // 実際の音の処理と同じく、小分け（1024サンプルずつ）にして作る
            var block = new float[1024 * channels];
            for (int o = 0; o < data.Length; o += block.Length)
            {
                s.Render(block, channels);
                System.Array.Copy(block, 0, data, o, Mathf.Min(block.Length, data.Length - o));
            }
            return data;
        }

        /// <summary>
        /// 音の高さの目安として、0 をまたいだ回数を数える。
        /// エンジン音には細かいノイズ（荒さ）が混ざっていて、そのままだとノイズの分まで数えてしまうので、
        /// 先に 400Hz より高い音を弱める（低域通過フィルターを4回かける）。
        /// </summary>
        static int ZeroCrossings(float[] data, int channels, int skipFrames)
        {
            float a = 1f - Mathf.Exp(-2f * Mathf.PI * 400f / Rate);
            float f1 = 0f, f2 = 0f, f3 = 0f, f4 = 0f, last = 0f;
            int count = 0;
            for (int i = 0; i < data.Length / channels; i++)
            {
                f1 += (data[i * channels] - f1) * a;
                f2 += (f1 - f2) * a;
                f3 += (f2 - f3) * a;
                f4 += (f3 - f4) * a;
                if (i > skipFrames && (last < 0f) != (f4 < 0f)) count++;
                last = f4;
            }
            return count;
        }

        [Test]
        public void どんな値を入れても_音は_範囲内で_壊れた値にならない()
        {
            var s = new CarSoundSynth(Rate) { turbo = true };
            float[] rpms = { 0f, 900f, 4000f, 9000f, 20000f, -100f };
            foreach (float rpm in rpms)
            {
                s.rpm = rpm; s.load = 1f; s.boost = 1f; s.squeal = 1f; s.hiss = 1f; s.wind = 1f; s.volume = 1f;
                s.TriggerImpact(1f);
                float[] data = Render(s, 0.2f);
                foreach (float v in data)
                {
                    Assert.IsFalse(float.IsNaN(v) || float.IsInfinity(v), $"rpm {rpm} で壊れた値が出た");
                    Assert.LessOrEqual(Mathf.Abs(v), 1f, $"rpm {rpm} で音が大きすぎる");
                }
            }
        }

        [Test]
        public void 回転数が上がると_エンジン音が高くなる()
        {
            int Crossings(float rpm)
            {
                var s = new CarSoundSynth(Rate) { volume = 1f, rpm = rpm, load = 0f };
                Render(s, 0.3f); // 値がなめらかに追いつくまで待つ
                float[] data = Render(s, 1f, 1);
                return ZeroCrossings(data, 1, Rate / 10);
            }
            int low = Crossings(1500f), high = Crossings(6000f);
            Debug.Log($"[SOUND] 1秒あたりのゼロ交差: 1500rpm={low} 6000rpm={high}（4気筒の爆発: {CarSoundSynth.FiringFrequency(1500f, 4):0}Hz / {CarSoundSynth.FiringFrequency(6000f, 4):0}Hz）");
            Assert.Greater(high, low * 2.5f, "4倍の回転数では、音の高さもはっきり上がる");
            Assert.AreEqual(200f, CarSoundSynth.FiringFrequency(6000f, 4), 1e-3f, "4気筒 6000rpm は 1秒に200回爆発する");
        }

        [Test]
        public void 音量0なら無音_衝突音は鳴ってから消える()
        {
            var s = new CarSoundSynth(Rate) { volume = 0f, rpm = 5000f, load = 1f };
            foreach (float v in Render(s, 0.2f)) Assert.AreEqual(0f, v, "音量0では鳴らない");

            var quiet = new CarSoundSynth(Rate) { volume = 1f, rpm = 0f };
            Render(quiet, 0.2f);
            quiet.TriggerImpact(1f);
            float[] hit = Render(quiet, 0.1f, 1);
            float[] later = Render(quiet, 0.1f, 1);
            Render(quiet, 0.8f, 1);
            float[] end = Render(quiet, 0.1f, 1);
            float Peak(float[] d) { float m = 0f; foreach (float v in d) m = Mathf.Max(m, Mathf.Abs(v)); return m; }
            Debug.Log($"[SOUND] 衝突音の大きさ: 直後 {Peak(hit):0.000} 0.1秒後 {Peak(later):0.000} 1秒後 {Peak(end):0.0000}");
            Assert.Greater(Peak(hit), 0.05f, "ぶつかったら音が鳴る");
            Assert.Less(Peak(end), Peak(hit) * 0.05f, "すぐに消える");
        }

        [Test]
        public void 右に振り分けると_左の音が小さくなる()
        {
            var s = new CarSoundSynth(Rate) { volume = 1f, rpm = 3000f, pan = 1f };
            Render(s, 0.3f);
            float[] data = Render(s, 0.2f);
            float left = 0f, right = 0f;
            for (int i = 0; i < data.Length; i += 2) { left += Mathf.Abs(data[i]); right += Mathf.Abs(data[i + 1]); }
            Assert.Less(left, right * 0.1f, "右いっぱいなら、左からはほとんど聞こえない");
        }

        [Test]
        public void 一時停止すると時間が止まり_再開すると戻る_再開したフレームはキーを受け付けない()
        {
            float before = Time.timeScale;
            try
            {
                Time.timeScale = 1f;
                GamePause.Set(true);
                Assert.IsTrue(GamePause.IsPaused);
                Assert.IsTrue(GamePause.InputBlocked);
                Assert.AreEqual(0f, Time.timeScale, "止めている間は時間が進まない");
                Assert.IsTrue(AudioListener.pause, "音も止める");
                GamePause.Set(false);
                Assert.IsFalse(GamePause.IsPaused);
                Assert.AreEqual(1f, Time.timeScale, "再開したら元の速さに戻る");
                Assert.IsFalse(AudioListener.pause);
                Assert.IsTrue(GamePause.InputBlocked, "再開したフレームは、メニューを閉じたキーで別の操作が動かないようにする");
            }
            finally
            {
                GamePause.Set(false);
                Time.timeScale = before;
            }
        }

        // ---- スキール音（タイヤが滑る音）の聞こえ方 ----

        /// <summary>
        /// 音の中身を、高さごとの強さに分けて調べる（Goertzel 法で 60Hz〜6kHz を細かく測る）。
        /// centroid = 音の重心の高さ [Hz]（大きいほど甲高く聞こえる）、
        /// peakiness = いちばん強い高さが平均の何倍か（大きいほど「ピー」という澄んだ単音に近い）。
        /// </summary>
        static void Spectrum(float[] mono, out float centroid, out float peakiness, out float peakHz)
        {
            const int N = 4096;
            int windows = 0;
            int bins = 0;
            for (float f = 60f; f <= 6000f; f *= 1.03f) bins++;
            var power = new double[bins];
            var freqs = new float[bins];
            for (int start = 0; start + N <= mono.Length; start += N)
            {
                int b = 0;
                for (float f = 60f; f <= 6000f; f *= 1.03f, b++)
                {
                    freqs[b] = f;
                    double w = 2.0 * System.Math.PI * f / Rate, c = 2.0 * System.Math.Cos(w), s1 = 0, s2 = 0;
                    for (int i = 0; i < N; i++)
                    {
                        // 窓（端をなめらかに 0 にする）をかけて、区切りの影響を減らす
                        double x = mono[start + i] * (0.5 - 0.5 * System.Math.Cos(2.0 * System.Math.PI * i / (N - 1)));
                        double s0 = x + c * s1 - s2;
                        s2 = s1; s1 = s0;
                    }
                    power[b] += s1 * s1 + s2 * s2 - c * s1 * s2;
                }
                windows++;
            }
            double sum = 0, weighted = 0, max = 0;
            peakHz = 0f;
            for (int b = 0; b < bins; b++)
            {
                // 高さは対数で等間隔（3%ずつ）に測っている。重心は、その点ごとの強さで重みを付けた平均（前と後を比べるための目安）
                double p = power[b] / System.Math.Max(1, windows);
                sum += p; weighted += p * freqs[b];
                if (p > max) { max = p; peakHz = freqs[b]; }
            }
            centroid = sum > 0 ? (float)(weighted / sum) : 0f;
            peakiness = sum > 0 ? (float)(max / (sum / bins)) : 0f;
        }

        static float[] Mono(float[] stereo)
        {
            var m = new float[stereo.Length / 2];
            for (int i = 0; i < m.Length; i++) m[i] = 0.5f * (stereo[2 * i] + stereo[2 * i + 1]);
            return m;
        }

        /// <summary>16ビットの WAV ファイルに書き出す（ユーザーに聞いてもらうため。ここで音は鳴らさない）。</summary>
        static void WriteWav(string path, float[] stereo)
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            using var w = new System.IO.BinaryWriter(System.IO.File.Create(path));
            int bytes = stereo.Length * 2;
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes);
            w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)2);
            w.Write(Rate); w.Write(Rate * 4); w.Write((short)4); w.Write((short)16);
            w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            foreach (float v in stereo) w.Write((short)Mathf.RoundToInt(Mathf.Clamp(v, -1f, 1f) * 32767f));
        }

        /// <summary>
        /// ドリフトの場面の音を作る: 加速（滑りなし）→ コーナーで軽く鳴く → 深いドリフト → 抜ける。
        /// withEngine が false なら、タイヤの音だけ。
        /// </summary>
        static float[] DriftScene(bool withEngine, float pitch = 1f, float tone = 1f)
        {
            var s = new CarSoundSynth(Rate) { turbo = true, volume = 0.8f, rpm = withEngine ? 4500f : 0f, squealPitch = pitch, squealTone = tone };
            var all = new System.Collections.Generic.List<float>();
            const float step = 0.05f;
            for (float t = 0f; t < 7f; t += step)
            {
                float squeal = t < 1f ? 0f
                    : t < 2f ? 0.3f                                   // グリップの限界で軽く鳴く
                    : t < 2.4f ? Mathf.Lerp(0.3f, 1f, (t - 2f) / 0.4f)  // 振り出す
                    : t < 5.5f ? 0.85f + 0.15f * Mathf.Sin(t * 3f)      // 深いドリフト（強さが少し揺れる）
                    : Mathf.Lerp(0.85f, 0f, Mathf.Clamp01((t - 5.5f) / 0.5f));
                s.squeal = squeal;
                if (withEngine)
                {
                    s.rpm = t < 2f ? 4500f + 900f * t : 6400f + 300f * Mathf.Sin(t * 5f);
                    s.load = t < 6f ? 1f : 0.1f;
                    s.boost = t < 6f ? 0.9f : 0.3f;
                    s.wind = 0.25f;
                }
                all.AddRange(Render(s, step));
            }
            return all.ToArray();
        }

        /// <summary>スキール音を測る。深いドリフトの重心の高さ・単音っぽさ・音量を返す。</summary>
        static void MeasureSqueal(float[] tires, string label, out float deepCentroid, out float deepPeak, out float rms)
        {
            // 深いドリフトの部分（3〜5秒）と、軽く鳴く部分（1.2〜1.9秒）を測る
            float[] mono = Mono(tires);
            float[] deep = new float[Rate * 2], light = new float[(int)(Rate * 0.7f)];
            System.Array.Copy(mono, Rate * 3, deep, 0, deep.Length);
            System.Array.Copy(mono, (int)(Rate * 1.2f), light, 0, light.Length);
            Spectrum(deep, out deepCentroid, out deepPeak, out float deepPeakHz);
            Spectrum(light, out float lightCentroid, out float lightPeak, out float lightPeakHz);
            rms = 0f;
            foreach (float v in deep) rms += v * v;
            rms = Mathf.Sqrt(rms / deep.Length);
            Debug.Log($"[SOUND] スキール（{label}）: 深いドリフト 重心{deepCentroid:0}Hz いちばん強い{deepPeakHz:0}Hz 単音っぽさ{deepPeak:0.0} 音量(RMS){rms:0.000} / " +
                      $"軽く鳴く 重心{lightCentroid:0}Hz いちばん強い{lightPeakHz:0}Hz 単音っぽさ{lightPeak:0.0}");
        }

        [Test]
        public void ドリフトの音_甲高い単音ではなく_ザラついた音になる()
        {
            // 聞き比べ用に、標準と、高さ・鳴きの強さを変えた案を WAV に書き出す（ここで音は鳴らさない）
            string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Logs", "sound"));
            // 標準 = ゲームで使っている初期値。高め・低めは、そこから少しずらしたもの
            var d = new CarSoundSynth(Rate);
            (string name, float pitch, float tone)[] variants =
            {
                ("standard", d.squealPitch, d.squealTone),
                ("higher", d.squealPitch * 1.13f, d.squealTone * 1.25f),
                ("lower", d.squealPitch * 0.87f, d.squealTone * 0.75f),
            };
            float stdCentroid = 0f, stdPeak = 0f, stdRms = 0f;
            foreach (var v in variants)
            {
                float[] tires = DriftScene(false, v.pitch, v.tone);
                WriteWav(System.IO.Path.Combine(dir, $"drift_tires_{v.name}.wav"), tires);
                WriteWav(System.IO.Path.Combine(dir, $"drift_scene_{v.name}.wav"), DriftScene(true, v.pitch, v.tone));
                MeasureSqueal(tires, v.name, out float c, out float p, out float r);
                if (v.name == "standard") { stdCentroid = c; stdPeak = p; stdRms = r; }
            }
            Debug.Log($"[SOUND] 書き出し先: {dir}");

            // 2026-12-02 に「甲高くてカッコ良くない」と言われて作り直した。前の音は、重心 954Hz・単音っぽさ 101・音量 0.052 だった
            Assert.Less(stdCentroid, 800f, "甲高くない（音の重心が低い）");
            Assert.Less(stdPeak, 40f, "「ピー」という澄んだ単音ではなく、ザラついた音");
            Assert.Greater(stdRms, 0.02f, "ドリフト中はタイヤの音がはっきり聞こえる");
            Assert.Less(stdRms, 0.07f, "前の音と同じくらいの大きさ（大きくしすぎない）");
        }

        [Test]
        public void スキッド痕は古いものから上書きされる()
        {
            var go = new GameObject("SkidMarksTest", typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                var marks = go.AddComponent<SkidMarks>();
                marks.maxMarks = 8;
                marks.Init();
                for (int i = 0; i < 20; i++)
                    marks.Add(new Vector3(i, 0f, 0f), new Vector3(i + 0.5f, 0f, 0f), Vector3.up, 0.2f, 1f);
                Assert.AreEqual(20, marks.Count, "描いた数を数えている");
                Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(8 * 4, mesh.vertexCount, "メッシュの大きさは最大数のまま（どんどん増えない）");
                // 長さ0の跡は描かない
                marks.Add(Vector3.zero, Vector3.zero, Vector3.up, 0.2f, 1f);
                Assert.AreEqual(20, marks.Count);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
