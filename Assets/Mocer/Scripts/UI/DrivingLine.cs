using Mocer.Environment;
using Mocer.Save;
using Mocer.Tracks;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mocer.Hud
{
    /// <summary>
    /// 走行ライン。路面に矢印の帯を描いて、通るとよいラインを示す。
    /// 色でブレーキのタイミングを伝える:
    ///   緑 = いまの速さのままで大丈夫 / 黄 = そろそろ速さを落とす / 赤 = いますぐブレーキ
    /// いまの速さから、その地点で出してよい速さまで落とすのに、どれだけ強いブレーキが要るかで色を決める。
    /// 色の基準は「車がいちばん良い状態」（新品のタイヤ・適温）。タイヤが減ったり温度が外れたりしても色は変わらない。
    /// 雨で路面が濡れたときだけは、ラインの速さが下がる（早めに赤くなる）。
    /// L キーか設定画面で、表示・非表示を切り替えられる。
    /// </summary>
    public class DrivingLine : MonoBehaviour
    {
        public VehicleController vehicle;
        public TrackRuntime track;
        [Tooltip("矢印の帯のマテリアル（シーン作成メニューが作る。無ければその場で作る）")]
        public Material material;

        [Header("見た目")]
        public float width = 1.5f;
        [Tooltip("矢印1つぶんの長さ [m]")]
        public float chevronLength = 2.2f;
        [Tooltip("車の前、何mから描くか")]
        public float startAhead = 3f;
        [Tooltip("何秒先まで描くか（速いほど遠くまで）")]
        public float lookAheadSeconds = 5f;
        public float minLookAhead = 70f;
        public float maxLookAhead = 220f;

        [Header("速さの見込み")]
        [Tooltip("曲がるときに使う摩擦の割合（タイヤの限界に対して）。小さいほど早めに赤くなる")]
        public float gripFactor = 0.82f;
        [Tooltip("ブレーキの強さの見込み（タイヤの限界に対して）")]
        public float brakeFactor = 0.72f;

        public static readonly Color Green = new Color(0.25f, 0.95f, 0.35f);
        public static readonly Color Yellow = new Color(1f, 0.85f, 0.2f);
        public static readonly Color Red = new Color(1f, 0.18f, 0.12f);

        /// <summary>ラインの計算結果（テスト用）。</summary>
        public RacingLine Line { get; private set; }

        /// <summary>表示しているか。</summary>
        public bool Visible { get; private set; } = true;

        /// <summary>描いている範囲で、一番急ぐ必要のある所の度合い（0=緑 〜 1以上=赤）。テスト用。</summary>
        public float MaxUrgency { get; private set; }

        /// <summary>赤く描いている一番手前の所までの距離 [m]（赤が無ければ -1）。テスト用。</summary>
        public float FirstRedDistance { get; private set; } = -1f;

        /// <summary>FirstRedDistance の地点で出してよい速さ [m/s]。テスト用。</summary>
        public float FirstRedTargetSpeed { get; private set; }

        /// <summary>赤とみなす度合い。</summary>
        public const float RedUrgency = 0.85f;

        const int MaxPoints = 240;
        const float Step = 1f;
        Mesh mesh;
        MeshRenderer meshRenderer;
        Vector3[] vertices;
        Color[] colors;
        Vector2[] uvs;
        float distanceHint;
        float nextGripCheck;

        void Start()
        {
            if (track == null) track = FindAnyObjectByType<TrackRuntime>();
            if (track == null || vehicle == null) { enabled = false; return; }
            TrackDefinition def = track.definition;
            Line = new RacingLine(track.Path, def.HalfWidth, 1.7f);
            if (material == null)
                material = EffectMaterials.CreateParticleMaterial("DrivingLine", Color.white, EffectMaterials.CreateChevronTexture());
            BuildMesh();
            SetVisible(GameProfile.Current.showDrivingLine, save: false);
            UpdateGrip(force: true);
            Refresh();
        }

        void BuildMesh()
        {
            var go = new GameObject("DrivingLineMesh");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.AddComponent<MeshFilter>();
            meshRenderer = go.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            vertices = new Vector3[MaxPoints * 2];
            colors = new Color[MaxPoints * 2];
            uvs = new Vector2[MaxPoints * 2];
            var triangles = new int[(MaxPoints - 1) * 6];
            for (int i = 0; i < MaxPoints - 1; i++)
            {
                int v = i * 2, t = i * 6;
                triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 1; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
            }
            mesh = new Mesh { name = "DrivingLine" };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        /// <summary>表示・非表示を切り替える（save=true ならセーブにも書く）。</summary>
        public void SetVisible(bool visible, bool save = true)
        {
            Visible = visible;
            if (meshRenderer != null) meshRenderer.enabled = visible;
            if (save)
            {
                GameProfile.Current.showDrivingLine = visible;
                GameProfile.Save();
            }
        }

        void Update()
        {
            Keyboard keys = Keyboard.current;
            if (keys != null && keys.lKey.wasPressedThisFrame && !Mocer.Core.GamePause.InputBlocked)
            {
                SetVisible(!Visible);
                GameMessages.Post(Visible ? "走行ライン: 表示（緑=そのまま / 黄=速さを落とす / 赤=ブレーキ）" : "走行ライン: 非表示", 3f);
            }
            if (Time.unscaledTime >= nextGripCheck) UpdateGrip(force: false);
            Refresh();
        }

        /// <summary>
        /// ラインの速さを決め直す。基準は「車がいちばん良い状態」= 新品のタイヤが適温で、
        /// 舗装の上を走っているとき（つけているタイヤの種類やパーツは反映する）。
        /// タイヤが減ったり冷えたり熱くなったりしてもラインの色は変わらないので、
        /// そのぶん早めにブレーキするのはプレイヤーの判断になる（ゲーム性のため、わざとそうしている）。
        /// 路面の濡れ（雨）だけは道の状態なので反映する。
        /// </summary>
        public void UpdateGrip(bool force = true)
        {
            nextGripCheck = Time.unscaledTime + 0.5f;
            if (Line == null || vehicle == null || !vehicle.IsReady) return;
            float sum = 0f;
            int count = 0;
            foreach (WheelState w in vehicle.Wheels)
            {
                if (w.tire == null) continue;
                TireConditions best = TireConditions.Ideal(w.tire);
                best.wetness = vehicle.trackWetness;
                sum += w.tire.peakFrictionLat * TireModel.GripMultiplier(w.tire, w.tire.referenceLoad, best);
                count++;
            }
            float mu = count > 0 ? sum / count : 1f;
            float grip = gripFactor * mu, brake = brakeFactor * mu;
            if (force || Mathf.Abs(grip - Line.Grip) > 0.02f * Line.Grip) Line.ComputeSpeeds(grip, brake);
        }

        /// <summary>車の位置と速さに合わせて、帯を描き直す（テストからも呼べる）。</summary>
        public void Refresh()
        {
            if (Line == null || mesh == null || vehicle == null || vehicle.Body == null) return;
            TrackPath path = track.Path;
            Vector3 position = vehicle.Body.position;
            TrackProjection p = path.Project(position, distanceHint, 40f);
            if (p.sqrDistance > 30f * 30f) p = path.ProjectGlobal(position);
            distanceHint = p.distance;

            float speed = Mathf.Max(0f, Vector3.Dot(vehicle.Body.linearVelocity, path.Evaluate(p.distance).forward));
            float lookAhead = Mathf.Clamp(speed * lookAheadSeconds, minLookAhead, maxLookAhead);
            float start = p.distance + startAhead;
            float end = p.distance + lookAhead;
            if (!path.closed) end = Mathf.Min(end, path.Length - 1f);

            MaxUrgency = 0f;
            FirstRedDistance = -1f;
            int used = 0;
            for (float s = start; s <= end && used < MaxPoints; s += Step)
            {
                TrackFrame f = path.Evaluate(s);
                Vector3 center = f.position + f.right * Line.LateralAt(s) + f.up * 0.05f;
                Vector3 side = f.right * (width * 0.5f);
                float ahead = s - p.distance;
                float target = Line.TargetSpeedAt(s);
                float urgency = Line.Urgency(speed, target, ahead - 2f);
                MaxUrgency = Mathf.Max(MaxUrgency, urgency);
                if (urgency >= RedUrgency && FirstRedDistance < 0f)
                {
                    FirstRedDistance = ahead;
                    FirstRedTargetSpeed = target;
                }

                Color c = ColorFor(urgency);
                // 手前と奥はふわっと消す
                float fadeIn = Mathf.Clamp01((ahead - startAhead) / 4f);
                float fadeOut = Mathf.Clamp01((lookAhead - ahead) / 25f);
                c.a = fadeIn * fadeOut;

                int v = used * 2;
                vertices[v] = center - side;
                vertices[v + 1] = center + side;
                colors[v] = colors[v + 1] = c;
                float along = s / chevronLength; // コース上の位置に貼りつける（走っても矢印が流れない）
                uvs[v] = new Vector2(0f, along);
                uvs[v + 1] = new Vector2(1f, along);
                used++;
            }
            // 使わなかった分は、最後の点に重ねて見えなくする
            Vector3 last = used > 0 ? vertices[used * 2 - 1] : position;
            for (int v = used * 2; v < vertices.Length; v++)
            {
                vertices[v] = last;
                colors[v] = Color.clear;
            }
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.uv = uvs;
            mesh.RecalculateBounds();
        }

        /// <summary>急ぐ度合いから色を決める（緑 → 黄 → 赤）。</summary>
        public static Color ColorFor(float urgency)
        {
            if (urgency <= 0.4f) return Green;
            if (urgency < 0.65f) return Color.Lerp(Green, Yellow, (urgency - 0.4f) / 0.25f);
            if (urgency < RedUrgency) return Color.Lerp(Yellow, Red, (urgency - 0.65f) / (RedUrgency - 0.65f));
            return Red;
        }
    }
}
