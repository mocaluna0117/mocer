using NUnit.Framework;
using Mocer.Hud;
using Mocer.Tracks;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>走行ライン（通り道と出してよい速さ）の計算を確かめる。</summary>
    public class RacingLineTests
    {
        static RacingLine Make(TrackDefinition def, out TrackPath path)
        {
            path = new TrackPath(def.controlPoints, def.closed, def.sampleSpacing);
            return new RacingLine(path, def.HalfWidth, 1.7f);
        }

        [Test]
        public void 峠とサーキットのラインは_道からはみ出さず_コーナーを中心線よりゆるく曲がる()
        {
            foreach (TrackDefinition def in new[] { TrackLibrary.CreateTouge(), TrackLibrary.CreateCircuit() })
            {
                RacingLine line = Make(def, out TrackPath path);
                float widest = 0f;
                foreach (float l in line.lateral)
                {
                    Assert.LessOrEqual(Mathf.Abs(l), line.limit + 1e-3f, $"{def.displayName}: 道の端から {def.HalfWidth - line.limit:0.0}m より外へ出ない");
                    widest = Mathf.Max(widest, Mathf.Abs(l));
                }
                Debug.Log($"[LINE] {def.displayName}: 一番きつい半径 ライン {line.MinRadius():0.0}m / 中心線 {path.MinRadius():0.0}m、横へ最大 {widest:0.0}m（限界 {line.limit:0.0}m）");
                Assert.Greater(widest, line.limit * 0.8f, $"{def.displayName}: 道幅を使ってアウト・イン・アウトに走る");
                // 2026-12-08 に峠を 12m に広げてからは、ヘアピンで内側いっぱいを通るので、いちばんきつい所は中心線より 3% ほどゆるいだけ（前は 1 割以上）
                Assert.Greater(line.MinRadius(), path.MinRadius() * 1.02f, $"{def.displayName}: 中心線よりゆるく曲がれる");
            }
        }

        [Test]
        public void 出してよい速さは_コーナーで遅く_ブレーキで落とせる範囲でしか変わらない_雨では遅い()
        {
            RacingLine line = Make(TrackLibrary.CreateTouge(), out TrackPath path);
            line.ComputeSpeeds(0.85f, 0.7f);
            float[] v = line.TargetSpeed;
            float min = float.MaxValue, max = 0f;
            for (int i = 0; i < v.Length; i++)
            {
                Assert.LessOrEqual(v[i], Mathf.Sqrt(0.85f * 9.81f * line.radius[i]) + 0.01f, "その場所で曲がれる速さを超えない");
                min = Mathf.Min(min, v[i]);
                max = Mathf.Max(max, v[i]);
                if (i + 1 < v.Length && v[i] > v[i + 1])
                    Assert.LessOrEqual((v[i] * v[i] - v[i + 1] * v[i + 1]) / (2f * path.spacing), 0.7f * 9.81f + 0.01f, "ブレーキで落とせる以上に急に遅くならない");
            }
            Assert.Greater(max, min * 2f, "直線は速く、ヘアピンは遅い");

            line.ComputeSpeeds(0.6f, 0.5f);
            float wetMin = float.MaxValue;
            foreach (float s in line.TargetSpeed) wetMin = Mathf.Min(wetMin, s);
            Debug.Log($"[LINE] 峠の一番遅い所: 乾いた路面 {min * 3.6f:0}km/h / 雨 {wetMin * 3.6f:0}km/h、一番速い所 {max * 3.6f:0}km/h");
            Assert.Less(wetMin, min, "雨では遅くなる");
        }

        [Test]
        public void 色は_余裕があれば緑_急ぐほど黄色から赤()
        {
            RacingLine line = Make(TrackLibrary.CreateTouge(), out _);
            line.ComputeSpeeds(0.85f, 0.7f);
            Assert.AreEqual(0f, line.Urgency(20f, 25f, 50f), "出してよい速さより遅ければ急ぐ必要はない");
            Assert.AreEqual(DrivingLine.Green, DrivingLine.ColorFor(line.Urgency(25f, 22f, 150f)), "遠くで少し遅くするだけなら緑");
            Assert.AreEqual(DrivingLine.Red, DrivingLine.ColorFor(line.Urgency(30f, 12f, 30f)), "近くで大きく遅くする必要があれば赤");
            Color middle = DrivingLine.ColorFor(0.65f);
            Assert.AreEqual(DrivingLine.Yellow, middle, "その間は黄色");
        }
    }
}
