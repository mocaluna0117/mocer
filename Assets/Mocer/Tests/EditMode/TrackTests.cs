using System.Collections.Generic;
using NUnit.Framework;
using Mocer.Race;
using Mocer.Tracks;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>コースの曲線・設計・地形・タイム計測のテスト。</summary>
    public class TrackTests
    {
        // ---- 曲線 ----------------------------------------------------------------

        [Test]
        public void 直線の長さと位置が正しい()
        {
            var path = new TrackPath(new List<Vector3> { Vector3.zero, new Vector3(0, 0, 100) }, false);
            Assert.AreEqual(100f, path.Length, 0.01f);
            Assert.AreEqual(50f, path.Evaluate(50f).position.z, 0.01f);
            Assert.AreEqual(Vector3.forward, path.Evaluate(50f).forward);
            Assert.AreEqual(Vector3.right, path.Evaluate(50f).right);
        }

        [Test]
        public void 位置からコース上の場所と左右のずれが分かる()
        {
            var path = new TrackPath(new List<Vector3> { Vector3.zero, new Vector3(0, 0, 100) }, false);
            TrackProjection right = path.ProjectGlobal(new Vector3(3f, 0.5f, 40f));
            TrackProjection left = path.ProjectGlobal(new Vector3(-2f, 0f, 70f));
            Assert.AreEqual(40f, right.distance, 0.01f);
            Assert.AreEqual(3f, right.lateral, 0.01f, "右にずれていると+");
            Assert.AreEqual(0.5f, right.vertical, 0.01f);
            Assert.AreEqual(-2f, left.lateral, 0.01f, "左にずれていると-");
        }

        static TrackPath Circle(float radius, bool clockwise)
        {
            var points = new List<Vector3>();
            for (int i = 0; i < 24; i++)
            {
                float a = (clockwise ? 1f : -1f) * i * Mathf.PI * 2f / 24f;
                points.Add(new Vector3(Mathf.Sin(a) * radius, 0f, Mathf.Cos(a) * radius));
            }
            return new TrackPath(points, true, 1f);
        }

        [Test]
        public void 円のコースは全長と曲がり具合が正しく_右回りは右カーブになる()
        {
            TrackPath right = Circle(50f, clockwise: true);
            TrackPath left = Circle(50f, clockwise: false);
            Assert.AreEqual(2f * Mathf.PI * 50f, right.Length, 1f);
            Assert.AreEqual(1f / 50f, right.frames[10].curvature, 0.001f, "上から見て時計回り＝右カーブで+");
            Assert.AreEqual(-1f / 50f, left.frames[10].curvature, 0.001f, "反時計回り＝左カーブで-");
            Assert.AreEqual(50f, right.MinRadius(), 3f, "24個の点で円を近似しているので、少しだけずれる");
        }

        [Test]
        public void 周回コースは一周して距離がつながる()
        {
            TrackPath path = Circle(50f, true);
            float L = path.Length;
            Assert.AreEqual(10f, path.DeltaDistance(L - 5f, 5f), 0.01f, "ゴール直前→スタート直後は+10m");
            Assert.AreEqual(-10f, path.DeltaDistance(5f, L - 5f), 0.01f, "逆向きは-10m");
            Assert.Less(Vector3.Distance(path.Evaluate(L - 0.01f).position, path.Evaluate(0f).position), 0.1f);
        }

        // ---- コースの設計 ------------------------------------------------------------

        static IEnumerable<TrackDefinition> Tracks()
        {
            yield return TrackLibrary.CreateTouge();
            yield return TrackLibrary.CreateCircuit();
        }

        [Test]
        public void コースの長さ_カーブの半径_勾配が設計どおり()
        {
            foreach (TrackDefinition def in Tracks())
            {
                var path = new TrackPath(def.controlPoints, def.closed, def.sampleSpacing);
                float maxGrade = 0f;
                for (int i = 0; i < path.Count - 1; i++)
                {
                    Vector3 a = path.frames[i].position, b = path.frames[i + 1].position;
                    float horizontal = new Vector2(b.x - a.x, b.z - a.z).magnitude;
                    maxGrade = Mathf.Max(maxGrade, Mathf.Abs(b.y - a.y) / Mathf.Max(horizontal, 0.01f));
                }
                float drop = path.frames[0].position.y - path.frames[path.Count - 1].position.y;
                Debug.Log($"[TRACK] {def.displayName}: 全長{path.Length:0}m 最小半径{path.MinRadius():0.0}m 最大勾配{maxGrade * 100f:0.0}% 高低差{drop:0}m");

                if (def.kind == TrackKind.Touge)
                {
                    Assert.That(path.Length, Is.InRange(3600f, 4000f), "峠の長さ（約3.8km。ゴールのあとの止まるための直線を含む）");
                    Assert.That(def.RunLength(path), Is.InRange(3350f, 3650f), "スタートからゴールまで約3.5km");
                    float runout = path.Length - (def.startDistance + def.RunLength(path));
                    Assert.GreaterOrEqual(runout, 230f, "ゴールのあと、約130km/hから止まれる長さがある");
                    Assert.GreaterOrEqual(path.MinRadius(), 18f, "ヘアピンでも半径18m以上（狭くて難しいとの声で、ゆるくした）");
                    Assert.LessOrEqual(maxGrade, 0.12f, "勾配は12%以下");
                    Assert.Greater(drop, 80f, "しっかり下る");
                }
                else
                {
                    Assert.That(path.Length, Is.InRange(2000f, 3000f), "サーキットの長さ");
                    Assert.GreaterOrEqual(path.MinRadius(), 18f, "一番きついコーナーでも半径18m以上");
                    Assert.LessOrEqual(maxGrade, 0.01f, "平ら");
                }
            }
        }

        [Test]
        public void 峠にはトンネルと橋があり_スタートからゴールまでの間にある()
        {
            TrackDefinition def = TrackLibrary.CreateTouge();
            var path = new TrackPath(def.controlPoints, def.closed, def.sampleSpacing);
            float finish = def.startDistance + def.RunLength(path);
            foreach (TrackFeature f in def.features)
                Debug.Log($"[TRACK] 名所 {f.name}（{f.kind}）: {f.from:0}〜{f.to:0}m（長さ {f.to - f.from:0}m）");

            TrackFeature tunnel = def.features.Find(f => f.kind == TrackFeatureKind.Tunnel);
            TrackFeature bridge = def.features.Find(f => f.kind == TrackFeatureKind.Bridge);
            Assert.That(tunnel.to - tunnel.from, Is.InRange(140f, 220f), "トンネルの長さ");
            Assert.That(bridge.to - bridge.from, Is.InRange(100f, 140f), "橋の長さ");
            foreach (TrackFeature f in new[] { tunnel, bridge })
            {
                Assert.Greater(f.from, 1500f, f.name + ": 延ばした後半にある");
                Assert.Less(f.to, finish - 100f, f.name + ": ゴールより手前にある");
            }
            Assert.IsTrue(def.InFeature(TrackFeatureKind.Tunnel, (tunnel.from + tunnel.to) * 0.5f));
            Assert.IsFalse(def.InFeature(TrackFeatureKind.Tunnel, tunnel.from - 10f));
            Assert.IsTrue(def.InFeature(TrackFeatureKind.Tunnel, tunnel.from - 10f, 15f), "前後の余裕を含めて調べられる");
        }

        [Test]
        public void コースの別の部分どうしが重なったり近づきすぎたりしない()
        {
            foreach (TrackDefinition def in Tracks())
            {
                var path = new TrackPath(def.controlPoints, def.closed, def.sampleSpacing);
                float corridor = def.WallDistance * 2f + 2f; // 壁と壁がぶつからない距離
                float closest = float.MaxValue;
                string where = "";
                for (int i = 0; i < path.Count; i += 2)
                {
                    for (int j = i + 1; j < path.Count; j += 2)
                    {
                        float along = Mathf.Abs(path.DeltaDistance(path.frames[i].distance, path.frames[j].distance));
                        if (along < 80f) continue; // 近くの同じ道は除く
                        Vector3 a = path.frames[i].position, b = path.frames[j].position;
                        float horizontal = new Vector2(a.x - b.x, a.z - b.z).magnitude;
                        if (horizontal < closest) { closest = horizontal; where = $"{path.frames[i].distance:0}m と {path.frames[j].distance:0}m"; }
                    }
                }
                Debug.Log($"[TRACK] {def.displayName}: 別の部分どうしの最短距離 {closest:0.0}m（{where}）必要 {corridor:0.0}m");
                Assert.Greater(closest, corridor, def.displayName);
            }
        }

        [Test]
        public void 地形は路面より下にあり_路面を突き抜けない()
        {
            foreach (TrackDefinition def in Tracks())
            {
                var path = new TrackPath(def.controlPoints, def.closed, def.sampleSpacing);
                var index = new TrackSpatialIndex(path);
                TrackTerrain.Extent(path, out Vector2 origin, out Vector2 size);
                float[,] heights = TrackTerrain.ComputeHeights(path, def, index, origin, size, TrackTerrain.ResolutionFor(def));

                float worst = float.MinValue;
                string where = "";
                float edge = def.PavedEdge;
                foreach (TrackFrame f in path.frames)
                {
                    foreach (float lateral in new[] { -edge, 0f, edge })
                    {
                        Vector3 p = f.position + f.right * lateral;
                        float above = TrackTerrain.Sample(heights, origin, size, p.x, p.z) - p.y;
                        if (above > worst) { worst = above; where = $"{f.distance:0}m 横{lateral:0.0}m"; }
                    }
                }
                Debug.Log($"[TRACK] {def.displayName}: 地形が路面に一番近づく所 {worst:+0.00;-0.00}m（{where}）");
                Assert.Less(worst, -0.02f, def.displayName + ": 地形が路面より上に出ている");
            }
        }

        [Test]
        public void 峠の橋の下は深い谷で_ほかの道のすぐ横の地面は路面のすぐ下のまま()
        {
            TrackDefinition def = TrackLibrary.CreateTouge();
            var path = new TrackPath(def.controlPoints, def.closed, def.sampleSpacing);
            var index = new TrackSpatialIndex(path);
            TrackTerrain.Extent(path, out Vector2 origin, out Vector2 size);
            float[,] heights = TrackTerrain.ComputeHeights(path, def, index, origin, size, TrackTerrain.ResolutionFor(def));
            TrackFeature bridge = def.features.Find(f => f.kind == TrackFeatureKind.Bridge);

            // 橋の真ん中あたり（両端から 30m より内側）は、路面の 12m 以上下が地面
            float shallowest = float.MaxValue;
            foreach (TrackFrame f in path.frames)
            {
                if (f.distance < bridge.from + 30f || f.distance > bridge.to - 30f) continue;
                shallowest = Mathf.Min(shallowest, f.position.y - TrackTerrain.Sample(heights, origin, size, f.position.x, f.position.z));
            }

            // 橋ではない道（橋の両端から 10m より外）は、路面の端のすぐ外の地面が、路面の 0.02〜1.5m 下（崖や段差にならない）
            float worstGap = 0f;
            string where = "";
            float edge = def.PavedEdge;
            foreach (TrackFrame f in path.frames)
            {
                if (def.InFeature(TrackFeatureKind.Bridge, f.distance, 10f)) continue;
                foreach (float lateral in new[] { -edge, edge })
                {
                    Vector3 p = f.position + f.right * lateral;
                    float below = p.y - TrackTerrain.Sample(heights, origin, size, p.x, p.z);
                    if (below > worstGap) { worstGap = below; where = $"{f.distance:0}m 横{lateral:+0.0;-0.0}m"; }
                }
            }
            Debug.Log($"[TRACK] 橋の下の谷: 一番浅い所でも路面の {shallowest:0.0}m 下 / 橋以外の道の端と地面の差 最大 {worstGap:0.00}m（{where}）");
            Assert.Greater(shallowest, 12f, "橋の下は深い谷");
            Assert.Less(worstGap, 1.5f, "橋以外の道のそばは、地面が路面のすぐ下");
        }

        // ---- タイム計測 --------------------------------------------------------------

        /// <summary>一定の速さで進んだことにして、タイマーを動かす。</summary>
        static List<TimingEvent> Drive(LapTimer timer, ref float progress, float speed, float seconds, float dt = 0.01f)
        {
            var events = new List<TimingEvent>();
            for (int i = 0; i < Mathf.RoundToInt(seconds / dt); i++)
            {
                float previous = progress;
                progress += speed * dt;
                TimingEvent e = timer.Update(previous, progress, dt);
                if (e != TimingEvent.None) events.Add(e);
            }
            return events;
        }

        [Test]
        public void スタートラインを越えると計測が始まり_1周のタイムが正確に測れる()
        {
            var timer = new LapTimer(true, 1000f, 3);
            float progress = -12f;
            Drive(timer, ref progress, 50f, 0.2f);
            Assert.AreEqual(TimingPhase.WaitingForStart, timer.Phase, "ラインの手前では始まらない");
            List<TimingEvent> events = Drive(timer, ref progress, 50f, 21f);
            Assert.Contains(TimingEvent.Started, events);
            Assert.Contains(TimingEvent.Sector, events);
            Assert.Contains(TimingEvent.Lap, events);
            Assert.AreEqual(20f, timer.LastLap.Value, 0.001f, "50m/秒で1000m = 20.000秒（ステップの区切りに関係なく正確）");
            Assert.AreEqual(20f, timer.BestLap.Value, 0.001f);
            Assert.AreEqual(2, timer.Lap);
        }

        [Test]
        public void 速い周がベストになり_区間ごとのベスト比が出る()
        {
            var timer = new LapTimer(true, 1000f, 3);
            float progress = -1f;
            Drive(timer, ref progress, 50f, 20.1f); // 1周目 20秒
            Drive(timer, ref progress, 40f, 1f);
            Assert.AreEqual(TimingEvent.None, timer.Update(progress, progress, 0.01f));
            // 2周目: 遅い（40m/秒）。最初の区間で、ベストより遅れているはず
            Drive(timer, ref progress, 40f, 8f);
            Assert.AreEqual(1, timer.LastSplitIndex);
            Assert.Greater(timer.LastSplitDelta.Value, 0f, "ベストより遅い");
            Drive(timer, ref progress, 40f, 20f);
            Assert.AreEqual(20f, timer.BestLap.Value, 0.01f, "遅い周はベストにならない");
            Assert.Greater(timer.LastLap.Value, 24f);
        }

        [Test]
        public void 無効になった周はベストにならない()
        {
            var timer = new LapTimer(true, 1000f, 3);
            float progress = -1f;
            Drive(timer, ref progress, 50f, 5f);
            timer.Invalidate("コースアウト");
            Assert.IsFalse(timer.LapValid);
            Drive(timer, ref progress, 50f, 16f);
            Assert.IsFalse(timer.LastLapValid);
            Assert.IsNull(timer.BestLap, "無効な周はベストにならない");
            Assert.IsTrue(timer.LapValid, "次の周はまた有効");
        }

        [Test]
        public void 峠はゴールで計測が止まる()
        {
            var timer = new LapTimer(false, 1500f, 3);
            float progress = -5f;
            List<TimingEvent> events = Drive(timer, ref progress, 30f, 60f);
            Assert.Contains(TimingEvent.Finished, events);
            Assert.AreEqual(TimingPhase.Finished, timer.Phase);
            Assert.AreEqual(50f, timer.Time, 0.01f);
            float atFinish = timer.Time;
            Drive(timer, ref progress, 30f, 5f);
            Assert.AreEqual(atFinish, timer.Time, "ゴール後は時間が止まる");
        }

        [Test]
        public void 時間の表示形式()
        {
            Assert.AreEqual("1:23.456", LapTimer.Format(83.456f));
            Assert.AreEqual("0:05.000", LapTimer.Format(5f));
        }

        [Test]
        public void 峠のヘアピンでも_コース上の場所を取り違えない()
        {
            TrackDefinition def = TrackLibrary.CreateTouge();
            var path = new TrackPath(def.controlPoints, def.closed, def.sampleSpacing);
            var progress = new TrackProgress(path, def.startDistance);
            progress.Reset(0f);
            // 中心線から少し外側（ヘアピンの反対側の道に近い側）を、端から端まで進む
            float previous = progress.Progress;
            for (float d = 1f; d < path.Length - 1f; d += 1f)
            {
                TrackFrame f = path.Evaluate(d);
                progress.Update(f.position + f.right * 2.5f * Mathf.Sign(f.curvature + 1e-6f) + Vector3.up * 0.5f);
                Assert.IsFalse(progress.Jumped, $"{d:0}m で場所が飛んだ");
                Assert.AreEqual(1f, progress.Progress - previous, 0.35f, $"{d:0}m");
                previous = progress.Progress;
            }
        }
    }
}
