using UnityEngine;

namespace Mocer.Effects
{
    /// <summary>
    /// タイヤの跡（スキッド痕）。路面に細長い四角を並べて描く。
    /// 1つのメッシュにまとめ、古い跡から順に上書きする（最大 maxMarks 本ぶん）。
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class SkidMarks : MonoBehaviour
    {
        public int maxMarks = 2000;

        Mesh mesh;
        Vector3[] vertices;
        Color32[] colors;
        Vector2[] uvs;
        int next;
        bool dirty;

        /// <summary>これまでに描いた跡の数（テスト用）。</summary>
        public int Count { get; private set; }

        /// <summary>これまでに描いた跡1本の、いちばん長い長さ [m]（テスト用: 瞬間移動で長い線を引いていないか）。</summary>
        public float LongestMark { get; private set; }

        void Awake() { Init(); }

        public void Init()
        {
            if (mesh != null) return;
            vertices = new Vector3[maxMarks * 4];
            colors = new Color32[maxMarks * 4];
            uvs = new Vector2[maxMarks * 4];
            var triangles = new int[maxMarks * 6];
            for (int i = 0; i < maxMarks; i++)
            {
                int v = i * 4, t = i * 6;
                triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 2; triangles[t + 4] = v + 3; triangles[t + 5] = v + 1;
                uvs[v] = new Vector2(0f, 0f); uvs[v + 1] = new Vector2(1f, 0f); uvs[v + 2] = new Vector2(0f, 1f); uvs[v + 3] = new Vector2(1f, 1f);
            }
            mesh = new Mesh { name = "SkidMarks", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.colors32 = colors;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f); // どこに描いても消えないように
            GetComponent<MeshFilter>().sharedMesh = mesh;
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        }

        /// <summary>from から to までの跡を1本足す。width はタイヤの幅、strength は濃さ 0〜1。</summary>
        public void Add(Vector3 from, Vector3 to, Vector3 normal, float width, float strength)
        {
            Init();
            Vector3 along = to - from;
            if (along.sqrMagnitude < 1e-4f) return;
            LongestMark = Mathf.Max(LongestMark, along.magnitude);
            Vector3 side = Vector3.Cross(normal, along).normalized * (width * 0.5f);
            Vector3 lift = normal * 0.02f; // 路面と重なってちらつかないよう少し浮かせる
            int v = next * 4;
            vertices[v] = from - side + lift;
            vertices[v + 1] = from + side + lift;
            vertices[v + 2] = to - side + lift;
            vertices[v + 3] = to + side + lift;
            var c = new Color32(20, 20, 22, (byte)(Mathf.Clamp01(strength) * 255f));
            colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = c;
            next = (next + 1) % maxMarks;
            Count++;
            dirty = true;
        }

        void LateUpdate()
        {
            if (!dirty || mesh == null) return;
            mesh.vertices = vertices;
            mesh.colors32 = colors;
            dirty = false;
        }
    }
}
