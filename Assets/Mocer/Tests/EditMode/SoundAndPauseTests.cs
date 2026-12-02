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
