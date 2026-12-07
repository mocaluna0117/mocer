using System.Text;
using NUnit.Framework;
using Mocer.Vehicle;
using UnityEngine;

namespace Mocer.Tests
{
    /// <summary>
    /// Blender で作った車の 3D モデル（Resources/Cars/ の FBX。1 台目は Kaze200T.fbx）が、ゲームの向き・大きさで取り込めているか。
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
            // 車によって無い部品のうち、Kaze 200T にあるもの（レンズ・インタークーラー・リベット）と、無いもの（屋根の無い車だけの部品）
            foreach (string part in new[] { "Projectors", "Intercooler", "Rivets" })
                Assert.IsNotNull(model.transform.Find(part), part + " が無い（Kaze 200T にはある）");
            foreach (string part in new[] { "Windshield", "Seats", "RollHoops", "Steering" })
                Assert.IsNull(model.transform.Find(part), part + " は屋根の無い車だけ（Kaze 200T には無い）");
            foreach (string part in CarFactory.OptionalModelParts)
                StringAssert.IsMatch("^(Projectors|Intercooler|Rivets|Windshield|Seats|RollHoops|Steering)$", part, "上の 2 つの一覧に無い、車によって無い部品");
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

        /// <summary>
        /// 3D モデルのある車（CarCatalog の中で visualModel のある車）を全部調べる（2026-12-06。2 台目から）。
        /// 図ごとに Blender の設定（design/out/&lt;車&gt;/config.json）を手で書くので、
        /// 性能データ（CarSpecFactory）とずれていないか（タイヤの穴が車輪の位置にあるか・車輪がボディからはみ出さないか）を数字で確かめる。
        /// </summary>
        [Test]
        public void すべての車の3Dモデル_部品と材料がそろい_大きさが性能データと合う()
        {
            var log = new StringBuilder("[CARMODEL] 3D モデルのある車:");
            int count = 0;
            foreach (CarModel entry in CarCatalog.Models)
            {
                CarSpec spec = entry.create();
                string name = spec.body.visualModel;
                if (string.IsNullOrEmpty(name))
                {
                    log.Append($"\n  {entry.name}: 3D モデル無し（仮ボディ）");
                    Object.DestroyImmediate(spec);
                    continue;
                }
                count++;
                GameObject model = Resources.Load<GameObject>(CarFactory.ModelFolder + name);
                Assert.IsNotNull(model, $"{entry.name} の 3D モデル Resources/Cars/{name} が読めない");

                // 部品（どの車にもある物）と、GT ウイングの形
                foreach (string part in CarFactory.ModelPartNames)
                    Assert.IsNotNull(model.transform.Find(part), $"{entry.name} に {part} が無い");
                foreach ((string _, string part) in CarLooks.WingStyles)
                    Assert.IsNotNull(model.transform.Find(part), $"{entry.name} に {part} が無い");

                // 回転 0・大きさ 1（取り込みの設定が効いている）と、材料の名前（色が決まっていない材料が無い）
                foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
                {
                    if (t == model.transform) continue;
                    Assert.Less(Quaternion.Angle(t.localRotation, Quaternion.identity), 0.1f, $"{entry.name} の {t.name} の回転が 0 でない");
                    Assert.AreEqual(1f, t.localScale.x, 1e-3f, $"{entry.name} の {t.name} の大きさ");
                    if (!t.TryGetComponent(out MeshRenderer r)) continue;
                    foreach (Material m in r.sharedMaterials)
                        Assert.Contains(m.name, CarFactory.ModelMaterialNames, $"{entry.name} の {t.name} の材料「{m.name}」の色が CarFactory で決まっていない");
                }

                Bounds body = MeshBounds(model.transform.Find("Body"));
                AxleSpec front = spec.front, rear = spec.rear;
                float wheelRadius = Mathf.Max(front.wheelRadius, rear.wheelRadius);
                float halfBase = spec.body.wheelbase * 0.5f;
                log.Append($"\n  {entry.name}: ボディ 長さ{body.size.z:0.000} 幅{body.size.x:0.000} 高さ{body.max.y:0.000} 前の端{body.max.z:0.000} 後ろの端{body.min.z:0.000}");
                Assert.AreEqual(0f, body.center.x, 0.005f, $"{entry.name} のボディの左右の真ん中");
                // ボディのいちばん下は 4cm より上（描いたタイヤが大きい図では車体を下げるので、地面すれすれになったことがある。
                // 設定の minGroundClearance で持ち上げる。1 台目の Kaze 200T は 0.052m）
                Assert.Greater(body.min.y, 0.04f, $"{entry.name} のボディの下が地面に近すぎる");
                // 屋根の高さ（性能データの高さと大きくは違わない）。屋根の無い車は、フロントガラスの上の枠（CarFactory.ModelBodyBounds。当たり判定の箱の上）
                Assert.IsTrue(CarFactory.ModelBodyBounds(spec, out Bounds outer));
                Assert.AreEqual(spec.body.size.y, outer.max.y, 0.12f, $"{entry.name} の屋根の高さ（性能データの高さと大きくは違わない）");
                Assert.Greater(body.max.z, halfBase + wheelRadius, $"{entry.name} の前の端は、前のタイヤより前（前が +Z）");
                Assert.Less(body.min.z, -halfBase - wheelRadius, $"{entry.name} の後ろの端は、後ろのタイヤより後ろ");
                // 車輪はボディの幅の中（タイヤの外側 = トレッドの半分 + タイヤの幅の半分）
                foreach (AxleSpec axle in new[] { front, rear })
                    Assert.GreaterOrEqual(body.extents.x + 0.002f, axle.track * 0.5f + axle.wheelWidth * 0.5f, $"{entry.name} のタイヤがボディの横からはみ出す");

                // タイヤの穴（材料 WheelWell）: 前後の端は、車軸 ± (タイヤの半径 + すき間 3cm)。設定のホイールベース・タイヤの大きさの書きまちがいを見つける
                Bounds wells = SubMeshBounds(model.transform.Find("Body"), "WheelWell");
                Assert.AreEqual(halfBase + wheelRadius + 0.03f, wells.max.z, 0.02f, $"{entry.name} の前のタイヤの穴の前の端（ホイールベース・タイヤの半径が性能データと同じか）");
                Assert.AreEqual(-halfBase - wheelRadius - 0.03f, wells.min.z, 0.02f, $"{entry.name} の後ろのタイヤの穴の後ろの端");

                // 車輪: 直径は大きいほうの車軸のタイヤ（CarFactory が車軸ごとに大きさを合わせる）
                Bounds w = MeshBounds(model.transform.Find("Wheel"));
                Assert.AreEqual(wheelRadius * 2f, w.size.y, 0.01f, $"{entry.name} の車輪の直径");
                Assert.AreEqual(0f, w.center.magnitude, 0.01f, $"{entry.name} の車輪の中心が原点");

                // 前と後ろを取り違えていない: マフラーは後ろ、ヘッドライトの面は前、ウイングは上
                Assert.Less(MeshBounds(model.transform.Find("Exhaust")).center.z, -1.3f, $"{entry.name} のマフラーは後ろ");
                Assert.Greater(SubMeshBounds(model.transform.Find("Body"), "Headlight").center.z, 1.3f, $"{entry.name} のヘッドライトは前");
                Assert.Greater(MeshBounds(model.transform.Find("Wing_GT")).center.y, body.max.y * 0.7f, $"{entry.name} のウイングは上");
                // 屋根の無い車: フロントガラスは前の方の上、座席はボディの中（床がボディの下より上）
                Transform windshield = model.transform.Find("Windshield");
                if (windshield != null)
                {
                    Bounds glass = MeshBounds(windshield);
                    Assert.Greater(glass.center.z, 0f, $"{entry.name} のフロントガラスは前の方");
                    Assert.Greater(glass.max.y, body.max.y, $"{entry.name} のフロントガラスはボディより上まである");
                    Bounds seats = MeshBounds(model.transform.Find("Seats"));
                    Assert.Greater(seats.min.y, body.min.y, $"{entry.name} の座席は床の上");
                    Assert.Less(seats.max.x, body.max.x, $"{entry.name} の座席はボディの幅の中");
                }
                Object.DestroyImmediate(spec);
            }
            Debug.Log(log.ToString());
            Assert.GreaterOrEqual(count, 10, "10 台とも 3D モデル（Kaze 200T・Tsumuji 16V・Kogarashi S・Hibari MR・Ikazuchi 4WD・Oboro GT と、「はじめ」の Kazahana 160・Murakumo 250・Nowaki AWD・Kazakiri 16M）");
        }
    }
}
