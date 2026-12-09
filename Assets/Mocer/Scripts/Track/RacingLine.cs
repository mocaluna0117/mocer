using UnityEngine;

namespace Mocer.Tracks
{
    /// <summary>
    /// 走行ライン（速く・楽に曲がれる通り道）と、そのラインの各地点で出してよい速さを求める。
    /// Unity の画面の機能を使わない計算だけなので、自動テストで確かめられる。
    ///
    /// ラインの作り方:
    ///   道幅の中で、なるべく曲がり方がゆるくなるように線を「ぴんと張る」。
    ///   すると自然に、コーナーの手前は外側 → 一番奥（クリッピングポイント）で内側 → 出口でまた外側、という
    ///   レースでよく使う「アウト・イン・アウト」のラインになる。
    ///   （線を短くするだけだと内側にへばりついて逆にきつく曲がることになるので、曲がり具合の変化を小さくする）
    ///
    /// 速さの決め方:
    ///   曲がれる速さ = √(摩擦係数 × 重力 × 半径)。さらに、先のコーナーまでにブレーキで落とせる速さで上限を決める。
    /// </summary>
    public class RacingLine
    {
        public readonly TrackPath path;
        /// <summary>中心線の各点での、ラインの横のずれ [m]（右が+）。</summary>
        public readonly float[] lateral;
        /// <summary>ラインの各点の位置（路面の高さ）。</summary>
        public readonly Vector3[] points;
        /// <summary>ラインの各点での曲がりの半径 [m]（まっすぐなら大きな値）。</summary>
        public readonly float[] radius;
        /// <summary>ラインの各点で出してよい速さ [m/s]（ComputeSpeeds で計算）。</summary>
        public float[] TargetSpeed { get; private set; }

        /// <summary>道の端からどれだけ内側までラインを通すか [m]。</summary>
        public readonly float limit;

        public float Grip { get; private set; }
        public float BrakeG { get; private set; }

        public int Count => points.Length;
        const float G = 9.81f;
        const float MaxSpeed = 90f;

        /// <param name="halfWidth">道幅の半分 [m]</param>
        /// <param name="edgeMargin">道の端から離す距離 [m]（車の幅の半分＋余裕）</param>
        public RacingLine(TrackPath path, float halfWidth, float edgeMargin)
        {
            this.path = path;
            int n = path.Count;
            lateral = new float[n];
            points = new Vector3[n];
            radius = new float[n];
            limit = Mathf.Max(0f, halfWidth - edgeMargin);
            Relax();
            for (int i = 0; i < n; i++) points[i] = Point(i);
            ComputeRadius();
            ComputeSpeeds(0.85f, 0.7f);
        }

        Vector3 Point(int i)
        {
            TrackFrame f = path.frames[i];
            return f.position + f.right * lateral[i];
        }

        // 曲がり具合の変化（2回差分）が小さくなるように、少しずつ動かしていく。
        // 大きな間隔から始めて細かくしていくと、長いコーナーでも早く形が決まる
        void Relax()
        {
            int n = path.Count;
            if (limit <= 0f || n < 8) return;
            int[] strides = { 24, 16, 10, 6, 4, 2, 1 };
            foreach (int stride in strides)
            {
                if (stride * 2 >= n) continue;
                for (int iter = 0; iter < 160; iter++)
                {
                    for (int i = 0; i < n; i++)
                    {
                        // 周回でないコースの両端はまっすぐ中心のまま（スタートとゴール）
                        if (!path.closed && (i < 2 * stride || i >= n - 2 * stride)) continue;
                        Vector3 a2 = Point(path.Neighbor(i, -2 * stride)), a1 = Point(path.Neighbor(i, -stride));
                        Vector3 b1 = Point(path.Neighbor(i, stride)), b2 = Point(path.Neighbor(i, 2 * stride));
                        // 2回差分の二乗の和が一番小さくなる位置: (4(前+後) - (2つ前+2つ後)) / 6
                        Vector3 ideal = (4f * (a1 + b1) - (a2 + b2)) / 6f;
                        TrackFrame f = path.frames[i];
                        Vector3 d = ideal - f.position;
                        float target = d.x * f.right.x + d.z * f.right.z; // 右向きは水平なので、高さは無視する
                        lateral[i] = Mathf.Clamp(Mathf.Lerp(lateral[i], target, 0.5f), -limit, limit);
                    }
                }
            }
        }

        // 前後 6m の3点を通る円の半径（水平面で測る）
        void ComputeRadius()
        {
            int n = path.Count;
            const int s = 3;
            for (int i = 0; i < n; i++)
            {
                int ia = path.Neighbor(i, -s), ib = path.Neighbor(i, s);
                if (ia == i || ib == i) { radius[i] = 10000f; continue; }
                Vector2 a = Flat(points[ia]), p = Flat(points[i]), b = Flat(points[ib]);
                float cross = Mathf.Abs((b.x - p.x) * (a.y - p.y) - (b.y - p.y) * (a.x - p.x));
                float denom = (b - a).magnitude * (b - p).magnitude * (a - p).magnitude;
                float k = denom > 1e-6f ? 2f * cross / denom : 0f;
                radius[i] = k > 1e-4f ? Mathf.Min(1f / k, 10000f) : 10000f;
            }
        }

        static Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);

        /// <summary>
        /// 各点で出してよい速さを計算し直す（雨やタイヤの減りでグリップが変わったとき）。
        /// </summary>
        /// <param name="grip">曲がるときに使ってよい摩擦係数</param>
        /// <param name="brakeG">ブレーキで落とせる強さ [G]</param>
        public void ComputeSpeeds(float grip, float brakeG)
        {
            Grip = grip;
            BrakeG = brakeG;
            int n = path.Count;
            var v = new float[n];
            for (int i = 0; i < n; i++) v[i] = Mathf.Min(MaxSpeed, Mathf.Sqrt(Mathf.Max(grip, 0.05f) * G * radius[i]));
            // 先のコーナーに間に合うように、後ろから順に「ブレーキで落とせる速さ」で上限を決める（周回コースは2周ぶん）
            float decel = 2f * Mathf.Max(brakeG, 0.05f) * G * path.spacing;
            int passes = path.closed ? 2 * n : n;
            for (int k = passes - 1; k >= 1; k--)
            {
                int i = path.closed ? (k - 1) % n : k - 1;
                int next = path.closed ? k % n : k;
                v[i] = Mathf.Min(v[i], Mathf.Sqrt(v[next] * v[next] + decel));
            }
            TargetSpeed = v;
        }

        /// <summary>中心線に沿った距離での、ラインの横のずれ [m]（点と点の間はなめらかにつなぐ）。</summary>
        public float LateralAt(float distance) => Sample(lateral, distance);

        /// <summary>中心線に沿った距離での、ラインの曲がりの半径 [m]（まっすぐなら大きな値）。</summary>
        public float RadiusAt(float distance) => Sample(radius, distance);

        /// <summary>中心線に沿った距離での、出してよい速さ [m/s]。</summary>
        public float TargetSpeedAt(float distance) => Sample(TargetSpeed, distance);

        /// <summary>中心線に沿った距離での、ラインの位置。</summary>
        public Vector3 PositionAt(float distance)
        {
            TrackFrame f = path.Evaluate(distance);
            return f.position + f.right * LateralAt(distance);
        }

        float Sample(float[] values, float distance)
        {
            float d = path.WrapDistance(distance);
            float x = d / path.spacing;
            int i = Mathf.FloorToInt(x);
            float t = x - i;
            int n = values.Length;
            int a, b;
            if (path.closed)
            {
                a = ((i % n) + n) % n;
                b = (a + 1) % n;
            }
            else
            {
                a = Mathf.Clamp(i, 0, n - 1);
                b = Mathf.Min(a + 1, n - 1);
            }
            return Mathf.Lerp(values[a], values[b], t);
        }

        /// <summary>ラインの一番きつい所の半径 [m]。</summary>
        public float MinRadius()
        {
            float min = float.MaxValue;
            foreach (float r in radius) min = Mathf.Min(min, r);
            return min;
        }

        /// <summary>
        /// いまの速さで、距離 ahead [m] 先の地点まで行くと、どれだけ急いでブレーキが要るか。
        /// 0 = 余裕（緑）, 1 = 想定しているブレーキの強さいっぱい（赤）。それ以上もありうる。
        /// </summary>
        public float Urgency(float speed, float targetSpeed, float ahead)
        {
            if (speed <= targetSpeed) return 0f;
            float needDecel = (speed * speed - targetSpeed * targetSpeed) / (2f * Mathf.Max(ahead, 1f)); // 要る減速 [m/s²]
            return needDecel / (Mathf.Max(BrakeG, 0.05f) * G);
        }
    }
}
