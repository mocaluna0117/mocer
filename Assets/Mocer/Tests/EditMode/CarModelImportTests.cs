using System.Text;
using NUnit.Framework;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>
    /// Blender で作った車の 3D モデル（Resources/Cars/Kaze200T.fbx）が、ゲームの向き・大きさで取り込めているか。
    /// FBX の書き出しの設定（Blender）と取り込みの設定（CarModelImport）がずれると、車が横を向いたり、
    /// 100 倍の大きさになったりするので、数字で確かめる。
    /// </summary>
    public class CarModelImportTests
    {
        const string ModelName = "Kaze200T";

        static Bounds MeshBounds(Transform part)
        {
            Mesh mesh = part.GetComponent<MeshFilter>().sharedMesh;
            Bounds b = mesh.bounds;
            b.center += part.localPosition;
            return b;
        }

        /// <summary>部品の中の、ある材料の所だけの範囲（材料ごとに分かれた面のまとまり＝サブメッシュ）。</summary>
        static Bounds SubMeshBounds(Transform part, string materialName)
        {
            Mesh mesh = part.GetComponent<MeshFilter>().sharedMesh;
            Material[] mats = part.GetComponent<MeshRenderer>().sharedMaterials;
            for (int i = 0; i < mats.Length && i < mesh.subMeshCount; i++)
                if (mats[i] != null && mats[i].name == materialName)
                {
                    Bounds b = mesh.GetSubMesh(i).bounds;
                    b.center += part.localPosition;
                    return b;
                }
            Assert.Fail($"{part.name} に材料 {materialName} が無い");
            return default;
        }

        [Test]
        public void 車の3Dモデル_部品がそろい_向きと大きさがゲームと同じ()
        {
            GameObject model = Resources.Load<GameObject>(CarFactory.ModelFolder + ModelName);
            Assert.IsNotNull(model, "Resources/Cars/Kaze200T が読めない");

            // 部品の一覧と、回転・大きさ（どれも回転 0・大きさ 1 のはず）
            var log = new StringBuilder("[CARMODEL] 部品:");
            int triangles = 0;
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            {
                if (t == model.transform) continue;
                var filter = t.GetComponent<MeshFilter>();
                int tris = 0;
                if (filter != null)
                    for (int i = 0; i < filter.sharedMesh.subMeshCount; i++) tris += (int)filter.sharedMesh.GetIndexCount(i) / 3;
                triangles += tris;
                log.Append($"\n  {t.name} 位置{t.localPosition} 回転{t.localEulerAngles} 大きさ{t.localScale} 三角形{tris}");
            }
            log.Append($"\n  三角形の合計 {triangles}（車輪は 1 つぶん）");
            Debug.Log(log.ToString());
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            {
                if (t == model.transform) continue;
                Assert.Less(Quaternion.Angle(t.localRotation, Quaternion.identity), 0.1f, t.name + " の回転が 0 でない");
                Assert.AreEqual(1f, t.localScale.x, 1e-3f, t.name + " の大きさ");
                Assert.AreEqual(1f, t.localScale.y, 1e-3f, t.name + " の大きさ");
                Assert.AreEqual(1f, t.localScale.z, 1e-3f, t.name + " の大きさ");
            }

            foreach (string part in CarFactory.ModelPartNames)
                Assert.IsNotNull(model.transform.Find(part), part + " が無い");
            foreach ((string _, string part) in CarLooks.WingStyles)
                Assert.IsNotNull(model.transform.Find(part), part + " が無い");

            // ボディ: 長さ 4.08m（Z）・幅 1.746m（X）・高さ 1.14m（Y）。前が +Z
            Bounds body = MeshBounds(model.transform.Find("Body"));
            Debug.Log($"[CARMODEL] ボディの範囲 {body.min} 〜 {body.max}");
            Assert.AreEqual(4.08f, body.size.z, 0.03f, "長さ（前後が Z）");
            Assert.AreEqual(1.746f, body.size.x, 0.01f, "幅（左右が X）");
            Assert.AreEqual(1.14f, body.max.y, 0.03f, "屋根の高さ（上が Y）");
            Assert.AreEqual(0f, body.center.x, 0.005f, "左右の真ん中");
            Assert.Greater(body.min.y, 0.03f, "ボディの下は地面より上");
            Assert.AreEqual(2.10f, body.max.z, 0.03f, "前の端（原点は前後の車軸の真ん中）");

            // 前と後ろを取り違えていない: ヘッドライトのレンズは前、マフラーは後ろ
            Assert.Greater(MeshBounds(model.transform.Find("Projectors")).center.z, 1.5f, "レンズは前");
            Assert.Less(MeshBounds(model.transform.Find("Exhaust")).center.z, -1.5f, "マフラーは後ろ");
            Assert.Greater(MeshBounds(model.transform.Find("Wing_GT")).center.y, 0.9f, "ウイングは上");

            // 車輪: 原点が中心・軸が X・直径はゲームのタイヤ（0.63m）。外側（ナット）が +X
            Transform wheel = model.transform.Find("Wheel");
            Bounds w = MeshBounds(wheel);
            Debug.Log($"[CARMODEL] 車輪の範囲 {w.min} 〜 {w.max}");
            Assert.AreEqual(0f, w.center.magnitude, 0.01f, "車輪の中心が原点");
            Assert.AreEqual(0.63f, w.size.y, 0.01f, "直径（縦）");
            Assert.AreEqual(0.63f, w.size.z, 0.01f, "直径（前後）");
            Assert.Less(w.size.x, 0.25f, "幅（軸が X）");
            Assert.Greater(SubMeshBounds(wheel, "Nut").center.x, 0.02f, "ナットは外側（+X）");

            // ブレーキ: キャリパーはどちらも後ろ上。右は外側が +X、左は -X
            foreach (string name in new[] { "Brake_R", "Brake_L" })
            {
                Bounds caliper = SubMeshBounds(model.transform.Find(name), "Caliper");
                Assert.Less(caliper.center.z, -0.05f, name + " のキャリパーは後ろ");
                Assert.Greater(caliper.center.y, 0.05f, name + " のキャリパーは上");
            }
        }
    }
}
