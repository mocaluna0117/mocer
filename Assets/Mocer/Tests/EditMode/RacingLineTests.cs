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
                // ラインのきつい所を 5 つ、場所と中心線の半径と並べて出す（コースを変えたときに確かめるため）
                var order = new System.Collections.Generic.List<int>();
                for (int i = 0; i < line.Count; i++) order.Add(i);
                order.Sort((a, b) => line.radius[a].CompareTo(line.radius[b]));
                var sb = new System.Text.StringBuilder();
                int shown = 0; float lastD = -1000f;
                foreach (int i in order)
                {
                    float d = path.frames[i].distance;
                    if (Mathf.Abs(d - lastD) < 30f) continue;
                    sb.Append($" {d:0}m ライン{line.radius[i]:0.0}/中心線{1f / Mathf.Max(Mathf.Abs(path.frames[i].curvature), 1e-4f):0.0}");
                    lastD = d;
                    if (++shown >= 5) break;
                }
                Debug.Log($"[LINE] {def.displayName}: きつい所{sb}");
                Assert.Greater(widest, line.limit * 0.8f, $"{def.displayName}: 道幅を使ってアウト・イン・アウトに走る");

                // コース全体で、ラインの曲がり具合（曲率の 2 乗の合計）が中心線より小さい = 全体として中心線よりゆるく曲がれる。
                // 2026-12-16 までは「ラインのいちばんきつい所が、中心線のいちばんきつい所より 2% ゆるい」で比べていた。
                // ところが 180° のヘアピンでは、ラインは内側いっぱい（半径 28m − 4.3m ≈ 23.6m）を回るので、その場所だけは
                // 中心線よりきつい（後半のヘアピン 4・5 は前からそうだった）。前半のヘアピンを点で置いていたころは、中心線のほうに
                // もっときつい所があったので通っていたが、ヘアピンもなめらかな円弧で描いたら比べ方が成り立たなくなった。
                float lineEnergy = 0f, centerEnergy = 0f;
                for (int i = 0; i < line.Count; i++)
                {
                    float kl = 1f / line.radius[i];
                    float kc = path.frames[i].curvature;
                    lineEnergy += kl * kl;
                    centerEnergy += kc * kc;
                }
                Debug.Log($"[LINE] {def.displayName}: 曲がり具合の合計 ライン {lineEnergy:0.000} / 中心線 {centerEnergy:0.000}（{lineEnergy / centerEnergy:0.00} 倍）");
                Assert.Less(lineEnergy, centerEnergy * 0.8f, $"{def.displayName}: 全体として中心線よりゆるく曲がれる");
                Assert.Greater(line.MinRadius(), path.MinRadius() * 0.9f, $"{def.displayName}: いちばんきつい所も、中心線より大きくきつくはならない");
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
