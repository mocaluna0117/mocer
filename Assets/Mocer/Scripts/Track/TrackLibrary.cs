using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Tracks
{
    /// <summary>
    /// コースの設計図（架空のコース）。シーン作成メニューとテストの両方から使う。
    /// </summary>
    public static class TrackLibrary
    {
        /// <summary>
        /// 峠「霧坂」の識別名（記録の名前に使う）。
        /// 2026-12-02 にコースを約1.8km → 約3.5km（スタートからゴールまで）に延ばしたので、記録が混ざらないように名前を変えた。
        /// 2026-12-11 に、ゆるい高速コーナーをドリフトして抜けるコーナーに変えたので、もう一度変えた（v2 → v3）。
        /// 2026-12-16 に、2〜4本目と後半の直線をコーナーに変えたので、もう一度変えた（v3 → v4）。
        /// </summary>
        public const string TougeId = "touge_kirizaka_v4";

        /// <summary>延ばす前の峠の識別名（作り直していない古いシーンが使う）。</summary>
        public const string OldTougeId = "touge_kirizaka";

        /// <summary>
        /// 峠「霧坂（きりざか）」: 山の斜面を下る約3.8kmの1本道（スタートからゴールまで約3.5km。ゴールのあとに止まるための直線が250m）。
        /// 道幅9m、両側にガードレール。高低差は約155m。
        ///
        ///  前半（約1.6km）: ジグザグに下りるヘアピン3つ。あいだの各本に「く」の字のコーナー（ゆるいものときついもの）。
        ///  後半（約2.0km）: 左右のコーナー → ゆるい S 字からブレーキの直線 → 直角 → だんだんきつくなる左 → 曲がったトンネル →
        ///        上り坂と見通しの悪い頂上 → 連続ヘアピン（つづら折り）→ 谷を渡る橋 → 小さな上りのS字 → 最後の高速コーナー。
        /// （はじめは道幅7m・ヘアピンの円弧の半径20mだったが、狭くてヘアピンで壁に当たりやすいとの声で、9m・28mに広げた）
        /// </summary>
        public static TrackDefinition CreateTouge()
        {
            // ---- 前半: 平面上の通る点 (x, z)。斜面は +x 方向に下っていて、道はその斜面をジグザグに下りる ----
            // 1本目（北へ）: ドリフトして抜ける「く」の字のコーナーを 2 つ（西へふくらむ。西側は空いている）。
            // 2026-12-11 までは、ゆるい S 字だった。ユーザーの試走: 「ドリフトしなくても走れてしまうようなゆるい高速コーナーで AI の走りに
            // 追いついてしまうので、ドリフトせざるをえないコーナーを増やす」（車の力より腕で差がつくように）
            var planList = new List<Vector2> { new Vector2(0, 0) };
            var pen = new PlanPen(planList, Vector2.zero, 0f);
            pen.Line(60);                                          // スタートの直線
            pen.Arc(35, -45); pen.Line(8); pen.Arc(35, 90); pen.Line(8); pen.Arc(35, -45); // 「く」の字 1（小さい）
            pen.Line(30);
            pen.Arc(40, -60); pen.Line(10); pen.Arc(40, 120); pen.Line(10); pen.Arc(40, -60); // 「く」の字 2（大きい。真ん中は 120° の右）
            pen.LineTo(new Vector2(2, 388));                       // ヘアピン1 の手前へ
            pen.Face(0f);                                          // ヘアピンには真北を向いて入る

            // ヘアピンも、ペンの円弧（半径 28m）で描く（2026-12-16）。
            // それまではヘアピンだけ点を 45° おきに置いていたが、隣の本を 8m おきの点にしたら、つなぎ目で向きが急に
            // 変わって、半径 17m のきつい所ができた。ぜんぶ同じペンで描けば、つなぎ目もなめらかになる。
            pen.Arc(28, 180);                                      // ヘアピン1（右）

            // ---- 2〜4本目: 「く」の字のコーナー（2026-12-16） ----
            // ユーザーの試走: 「最初のヘアピンまでのところしか増えていないです。他のところももう少し直線を減らして、
            // ゆるくてもいいので、コーナーを増やして欲しい」。
            // それまでの「速いS字」は、道の真ん中の線が左右に約7mゆれるだけで、道幅12mの中をほぼまっすぐ走り抜けられた。
            // 各本に、ゆるい（半径70〜80m）ものと、きつい（半径35〜45m）ものを 1 つずつ入れる。
            // 隣の本と近づきすぎないように、2〜4本目は同じ高さ（z）で同じ向きにふくらませる（z≈280 で東、z≈125 で西）。
            // 半径は 50m（坂をゆるくする境目。IsSharpTurn）からはっきり離す。
            // 2本目（南へ）: ゆるく東へ → きつく西へ
            pen.Line(40);
            pen.Bulge(70, 25, 8, -1);
            pen.Line(36);
            pen.Bulge(40, 35, 6, +1);
            pen.Line(pen.Position.y - 48f);                        // z = 48 まで
            pen.Arc(28, -180);                                     // ヘアピン2（左）
            // 3本目（北へ）: きつく西へ → ゆるく東へ
            pen.Line(26);
            pen.Bulge(40, 35, 6, -1);
            pen.Line(34);
            pen.Bulge(80, 22, 8, +1);
            pen.Line(372f - pen.Position.y);                       // z = 372 まで
            pen.Arc(28, 180);                                      // ヘアピン3（右）
            // 4本目（南へ）: 東へ → 小さく西へ → 短い直線（後半の向きをはっきりさせる）。ここから後半へ続く
            pen.Line(20);
            pen.Bulge(45, 40, 6, -1);
            pen.Bulge(35, 26, 4, +1);
            pen.Line(8);
            Vector2[] plan = planList.ToArray();

            // 前半の高さ: スタート直後は平ら、そのあとは約7.5%の下り。ヘアピンの前後はゆるくする
            // （スタートの高さは、いちばん低いゴールの手前でも0mより上になるように決めた）
            var points = new List<Vector3>();
            float y = 170f, travelled = 0f;
            for (int i = 0; i < plan.Length; i++)
            {
                if (i > 0)
                {
                    float length = Vector2.Distance(plan[i - 1], plan[i]);
                    travelled += length;
                    float grade = travelled < 50f ? 0f : IsSharpTurn(plan, i - 1) || IsSharpTurn(plan, i) ? 0.035f : 0.075f;
                    y -= length * grade;
                }
                points.Add(new Vector3(plan[i].x, y, plan[i].y));
            }

            // ---- 後半: 「亀」が向きを変えながら進んで、直線とカーブで道を描く ----
            // Curve(半径, 曲がる角度(+右 / -左), 目標の勾配, 緩和区間の長さ)。勾配は -0.07 なら 7% の下り。
            // 緩和区間: 直線からいきなり円になると急にハンドルを切ることになるので、曲がり具合を少しずつ強める区間を入れる。
            Vector2 last = plan[plan.Length - 1], before = plan[plan.Length - 2];
            var t = new RoadTurtle(last, Mathf.Atan2(last.x - before.x, last.y - before.y), y, -0.075f);
            // A: 下りの左右。ドリフトして抜けるコーナー（2026-12-11 までは半径 150m・170m の高速コーナーだった。1本目と同じ理由で変えた）
            t.Straight(25, -0.07f);
            t.Curve(55, -60, -0.05f, 12);
            t.Straight(30, -0.06f);
            t.Curve(50, 55, -0.05f, 12);
            // B: ゆるい S 字のあと、直線で速度が乗ったところで急ブレーキ → 直角の左
            // （2026-12-16 までは 100m の直線だった。直線を減らしてコーナーを増やす。ブレーキと、直線で力のある車が迫る場所として 72m は残す）
            t.Curve(110, -22, -0.05f, 15);
            t.Curve(110, 22, -0.05f, 15);
            t.Straight(72, -0.05f);
            t.Curve(30, -92, -0.03f, 12);
            // C: だんだんきつくなる左（入口はゆるく見えて、奥で曲がりこむ）
            t.Straight(30, -0.04f);
            t.Curve(95, -28, -0.04f, 15);
            t.Curve(55, -32, -0.035f, 0.01f);
            t.Curve(34, -48, -0.03f, 0.01f);
            t.Straight(35, 0f);
            // D: トンネル（右に曲がっていて先が見えない、少し上り）。2026-12-16 までは半径 400m のほぼまっすぐだった
            Vector3 tunnelIn = t.Position;
            t.Curve(230, 38, 0.025f, 20);
            Vector3 tunnelOut = t.Position;
            t.Straight(20, 0.03f);
            // E: 上り坂 → 見通しの悪い頂上 → すぐ右
            t.Curve(120, 30, 0.05f, 20);
            t.Curve(110, -28, 0.06f, 15); // 上りながら左（2026-12-16 までは 50m の直線。上りの勾配はそのまま）
            t.Straight(30, -0.01f);       // 見通しの悪い頂上
            t.Curve(60, 60, -0.045f, 15);
            // F: つづら折り（ヘアピンの連続）
            t.Straight(40, -0.08f);
            Vector3 hairpin4In = t.Position;
            t.Curve(28, -180, -0.035f, 10); // ヘアピン4（左）。外側に展望台（ヘアピンの外の広場）
            Vector3 hairpin4Out = t.Position;
            t.Straight(65, -0.085f);
            t.Curve(28, 180, -0.035f, 10);
            t.Straight(30, -0.06f);
            // G: ゆるい左のあと、谷を渡る橋（まっすぐ）
            t.Curve(200, -25, -0.04f, 25);
            Vector3 bridgeIn = t.Position;
            t.Straight(120, -0.005f);
            Vector3 bridgeOut = t.Position;
            // H: 小さな上りのS字 → 最後の高速の右 → ゴール
            t.Curve(55, 55, 0.04f, 15);
            t.Curve(55, -55, 0.02f, 15);
            t.Straight(25, -0.04f);
            t.Curve(150, 45, -0.05f, 25);
            t.Straight(30, -0.03f);
            Vector3 finishLine = t.Position; // ゴールライン
            // ゴールのあとの止まるための直線（250m）。ゴールを約130km/hで通るので、
            // ゴール後にゆっくり（0.35G）減速しても止まれる長さにする（80mでは足りず、後ろの車が追突した）
            t.Straight(80, -0.03f);
            t.Straight(170, 0f);
            points.AddRange(t.Finish());

            var def = new TrackDefinition
            {
                id = TougeId,
                displayName = "峠「霧坂」（下り）",
                kind = TrackKind.Touge,
                closed = false,
                controlPoints = points,
                // 2026-12-08 に 9m → 12m（ユーザー: 峠全体を広げる。「抜いて抜かされてみたいなことをさせるには、現状の峠だと狭すぎる」）。
                // 2 台が横に並んで走れ、AI も追い抜きにいける（AIDriver は、車の中心を真ん中から 3.5m 以上ずらせる道でだけ抜きにいく）
                roadWidth = 12f,
                shoulderWidth = 0.6f,
                wallOffset = 0.6f,
                wallHeight = 0.8f,
                wallStyle = WallStyle.Guardrail,
                paveToWall = true,
                curbs = false,
                centerLine = true,
                terrainDrop = 0.4f,
                startDistance = 30f,
                gridBehind = 12f,
                finishDistance = -1f,
                sectors = 3,
                offTrackMargin = 1.5f,
                // 水たまり: 2本目のゆるい「く」の字（速いコーナー）。2026-12-16 までは 700〜800m の速い S 字だった
                puddleZones = new List<PuddleZone> { new PuddleZone { from = 620f, to = 720f, waterFactor = 2f } }
            };

            // 名所の区間: 亀が通った位置を、できあがった曲線の上の距離に直す
            var path = new TrackPath(points, false, def.sampleSpacing);
            def.finishDistance = path.ProjectGlobal(finishLine).distance;
            def.features = new List<TrackFeature>
            {
                new TrackFeature
                {
                    kind = TrackFeatureKind.Tunnel, name = "霧坂トンネル",
                    from = path.ProjectGlobal(tunnelIn).distance, to = path.ProjectGlobal(tunnelOut).distance
                },
                new TrackFeature
                {
                    kind = TrackFeatureKind.Bridge, name = "霧坂大橋",
                    from = path.ProjectGlobal(bridgeIn).distance, to = path.ProjectGlobal(bridgeOut).distance
                }
            };
            // 展望台: ヘアピン4の外側（右）の、円弧の真ん中あたり
            float h4From = path.ProjectGlobal(hairpin4In).distance, h4To = path.ProjectGlobal(hairpin4Out).distance;
            def.features.Add(new TrackFeature
            {
                kind = TrackFeatureKind.Viewpoint, name = "霧坂展望台", side = 1,
                from = Mathf.Lerp(h4From, h4To, 0.3f), to = Mathf.Lerp(h4From, h4To, 0.7f)
            });
            return def;
        }

        /// <summary>
        /// 道を描く「亀」。いまの位置・向き・高さ・勾配を持っていて、1m ずつ進みながら、通った点を 8m ごとに残す。
        /// 曲がり具合（曲率 = 1/半径）と勾配は少しずつ変えるので、急に曲がり始めたり、急に坂が変わったりしない。
        /// </summary>
        sealed class RoadTurtle
        {
            const float Step = 1f;               // 1回に進む長さ [m]
            const float OutputEvery = 8f;        // 通る点を残す間隔 [m]
            const float MaxGradeChange = 0.0022f; // 1m 進むあいだに変えてよい勾配（縦の曲がりの半径 約450m）

            float x, z, heading, y, grade, sinceOutput;
            readonly List<Vector3> points = new List<Vector3>();

            /// <param name="start">始まりの位置 (x, z)</param>
            /// <param name="heading">向き [rad]（0 = +z（北）、+π/2 = +x（東））</param>
            /// <param name="height">始まりの高さ [m]</param>
            /// <param name="startGrade">始まりの勾配（-0.075 = 7.5% の下り）</param>
            public RoadTurtle(Vector2 start, float heading, float height, float startGrade)
            {
                x = start.x; z = start.y; this.heading = heading; y = height; grade = startGrade;
            }

            public Vector3 Position => new Vector3(x, y, z);

            /// <summary>まっすぐ進む。</summary>
            public void Straight(float length, float targetGrade) => Run(length, 0f, 0f, targetGrade);

            /// <summary>
            /// 円弧で曲がる。前後に緩和区間（曲がり具合が 0 から少しずつ変わる区間）を付ける。
            /// 緩和区間を含めて、ちょうど angle 度だけ向きが変わる。
            /// </summary>
            public void Curve(float radius, float angle, float targetGrade, float transition)
            {
                float k = Mathf.Sign(angle) / radius;
                float arc = Mathf.Abs(angle) * Mathf.Deg2Rad * radius - transition;
                Run(transition, 0f, k, targetGrade);
                Run(arc, k, k, targetGrade);
                Run(transition, k, 0f, targetGrade);
            }

            /// <summary>length [m] 進むあいだに、曲がり具合を k0 から k1 へ変えながら進む。</summary>
            void Run(float length, float k0, float k1, float targetGrade)
            {
                int n = Mathf.Max(1, Mathf.RoundToInt(length / Step));
                float ds = length / n;
                for (int i = 0; i < n; i++)
                {
                    float k = Mathf.Lerp(k0, k1, (i + 0.5f) / n);
                    heading += k * ds;
                    grade += Mathf.Clamp(targetGrade - grade, -MaxGradeChange * ds, MaxGradeChange * ds);
                    x += Mathf.Sin(heading) * ds;
                    z += Mathf.Cos(heading) * ds;
                    y += grade * ds;
                    sinceOutput += ds;
                    if (sinceOutput >= OutputEvery)
                    {
                        points.Add(Position);
                        sinceOutput = 0f;
                    }
                }
            }

            /// <summary>最後の点を足して、通った点の並びを返す。</summary>
            public List<Vector3> Finish()
            {
                if (sinceOutput > 1f) points.Add(Position);
                sinceOutput = 0f;
                return points;
            }
        }

        /// <summary>
        /// サーキット「湾岸」: 約2.4kmの周回コース。長いストレート、ヘアピン、シケイン、高速S字。
        /// 道幅12m、カーブには縁石、外側にエスケープゾーン（芝）とタイヤバリア。
        /// </summary>
        public static TrackDefinition CreateCircuit()
        {
            Vector2[] plan =
            {
                // メインストレート（東へ）
                new Vector2(0, 0), new Vector2(150, 0), new Vector2(300, 0), new Vector2(420, 0),
                // 1コーナー（左）
                new Vector2(480, 15), new Vector2(510, 60), new Vector2(510, 110),
                // バックストレート（北へ）→ ヘアピン（左）
                new Vector2(500, 200), new Vector2(480, 250), new Vector2(430, 260), new Vector2(400, 230),
                // シケイン
                new Vector2(370, 190), new Vector2(330, 180), new Vector2(290, 200), new Vector2(250, 190),
                // 高速の左コーナー
                new Vector2(200, 220), new Vector2(150, 280), new Vector2(90, 300),
                // 最終セクション: 左ヘアピン → S字 → 最終コーナー
                new Vector2(30, 290), new Vector2(0, 250), new Vector2(10, 200), new Vector2(40, 150),
                new Vector2(20, 100), new Vector2(-30, 70), new Vector2(-40, 30), new Vector2(-20, 5)
            };

            const float scale = 1.4f;
            var points = new List<Vector3>();
            foreach (Vector2 p in plan) points.Add(new Vector3(p.x * scale, 0f, p.y * scale));

            return new TrackDefinition
            {
                id = "circuit_wangan",
                displayName = "サーキット「湾岸」",
                kind = TrackKind.Circuit,
                closed = true,
                controlPoints = points,
                roadWidth = 12f,
                shoulderWidth = 0f,
                wallOffset = 14f,
                wallHeight = 1.0f,
                wallStyle = WallStyle.TireBarrier,
                curbs = true,
                centerLine = false,
                terrainDrop = 0.05f,
                startDistance = 150f,
                gridBehind = 12f,
                sectors = 3,
                offTrackMargin = 2.5f,
                puddleZones = new List<PuddleZone> { new PuddleZone { from = 480f, to = 600f, waterFactor = 2f } }
            };
        }

        /// <summary>ドラッグレース「埠頭ゼロヨン」の識別名（記録の名前に使う）。</summary>
        public const string DragId = "drag_futo";

        /// <summary>ゼロヨンの左右の車線の中心が、センターラインから何 m 離れているか。</summary>
        public const float DragLaneOffset = 3f;

        /// <summary>
        /// ドラッグレース「埠頭ゼロヨン」: 夜の埠頭の、まっすぐで平らな 2 車線の道（全長 1.1km）。
        /// 道幅 12m（1 車線 6m）、真ん中に実線のセンターライン。
        /// スタートの後ろに 60m、スタートから 400m でゴール、ゴールのあとに止まるための 640m（185km/h からでも余裕を持って止まれる）。
        /// 車は、前輪がスタートラインに乗るように並ぶ（gridBehind = 0。場所は DragRace が決める）。
        /// </summary>
        public static TrackDefinition CreateDragStrip()
        {
            const float start = 60f;
            return new TrackDefinition
            {
                id = DragId,
                displayName = "埠頭ゼロヨン",
                kind = TrackKind.Drag,
                closed = false,
                controlPoints = new List<Vector3> { new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 550f), new Vector3(0f, 0f, 1100f) },
                roadWidth = 12f,
                shoulderWidth = 1f,
                wallOffset = 1.5f,
                wallHeight = 1.0f,
                paveToWall = true,
                wallStyle = WallStyle.ConcreteBlock, // 古い埠頭のコンクリートのブロック（2026-12-16 まではガードレール。形と当たり判定は同じ）
                curbs = false,
                centerLine = true,
                terrainDrop = 0.05f,
                startDistance = start,
                gridBehind = 0f,
                finishDistance = start + 400f,
                sectors = 1,
                offTrackMargin = 2.5f
            };
        }

        /// <summary>i番目の点で、向きが大きく変わるか（ヘアピンの一部か）。</summary>
        static bool IsSharpTurn(Vector2[] plan, int i)
        {
            if (i <= 0 || i >= plan.Length - 1) return false;
            Vector2 a = plan[i] - plan[i - 1], b = plan[i + 1] - plan[i];
            float angle = Vector2.Angle(a, b);
            if (angle > 35f) return true; // ヘアピン（点の間が広い）
            // 点を細かく置いたコーナー: 曲がる角度と点の間の長さから半径を見積もり、半径 50m より小さければきついコーナー
            float length = (a.magnitude + b.magnitude) * 0.5f;
            return angle > 1f && length / (angle * Mathf.Deg2Rad) < 50f;
        }

        /// <summary>
        /// 平面の通る点を、直線と円弧で描く「ペン」（前半の plan 用。高さは plan の決まりで付ける）。
        /// 向きは 0 = +z（北）、+90° = +x（東）。Arc の角度は +右 / -左。点は 8m ごとに置く。
        /// </summary>
        class PlanPen
        {
            readonly List<Vector2> points;
            Vector2 position;
            float heading; // [度]
            const float Step = 8f;

            public PlanPen(List<Vector2> points, Vector2 start, float headingDeg)
            {
                this.points = points; position = start; heading = headingDeg;
            }

            Vector2 Forward => new Vector2(Mathf.Sin(heading * Mathf.Deg2Rad), Mathf.Cos(heading * Mathf.Deg2Rad));

            /// <summary>いまの位置 (x, z)。</summary>
            public Vector2 Position => position;

            /// <summary>向きだけを変える（点は足さない）。LineTo のあとの小さな向きのずれを直すため。</summary>
            public void Face(float headingDeg) => heading = headingDeg;

            public void Line(float length)
            {
                int n = Mathf.Max(1, Mathf.CeilToInt(length / Step));
                Vector2 dir = Forward;
                for (int i = 1; i <= n; i++) points.Add(position + dir * (length * i / n));
                position += dir * length;
            }

            public void Arc(float radius, float angleDeg)
            {
                float arcLength = radius * Mathf.Abs(angleDeg) * Mathf.Deg2Rad;
                int n = Mathf.Max(2, Mathf.CeilToInt(arcLength / Step));
                float side = Mathf.Sign(angleDeg); // 右 +1 / 左 -1
                Vector2 right = new Vector2(Forward.y, -Forward.x);
                Vector2 center = position + right * (radius * side);
                float start = heading;
                for (int i = 1; i <= n; i++)
                {
                    float h = (start + angleDeg * i / n) * Mathf.Deg2Rad;
                    // 中心から見た車の位置: 向き h に対して、右回りなら左（-right）、左回りなら右（+right）の方向
                    Vector2 r = new Vector2(Mathf.Cos(h), -Mathf.Sin(h)); // 向き h の右
                    points.Add(center - r * (radius * side));
                }
                heading = start + angleDeg;
                position = points[points.Count - 1];
            }

            /// <summary>
            /// 「く」の字のコーナー: 円弧で side の側へ angle 度曲がり、反対へ 2×angle 度、もう一度 side の側へ angle 度。
            /// 入る前と同じ向き・同じ横の位置に戻り、真ん中で side の側へふくらむ。side は +1 = 進む向きの右、-1 = 左。
            /// 前に進む長さは 4R·sin(angle) + 2·line·cos(angle)、ふくらみは 2R(1−cos(angle)) + line·sin(angle)。
            /// </summary>
            public void Bulge(float radius, float angleDeg, float line, int side)
            {
                Arc(radius, side * angleDeg);
                Line(line);
                Arc(radius, -side * 2f * angleDeg);
                Line(line);
                Arc(radius, side * angleDeg);
            }

            /// <summary>いまの位置から target までまっすぐ（向きはそちらへ変わる。少しずれを直すため）。</summary>
            public void LineTo(Vector2 target)
            {
                Vector2 d = target - position;
                heading = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
                Line(d.magnitude);
            }
        }
    }
}
