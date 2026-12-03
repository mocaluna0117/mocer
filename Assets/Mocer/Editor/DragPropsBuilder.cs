using Mocer.Race;
using Mocer.Tracks;
using UnityEditor;
using UnityEngine;

namespace Mocer.EditorTools
{
    /// <summary>
    /// ゼロヨンのスタートの合図の物を作る（2026-12-03、ユーザーの希望「振り下ろす人を実際に置きたい」「信号もリアルみがほしい」）。
    ///  ・信号の柱（クリスマスツリー）: 2 つの車線の間、スタートラインの少し先に立てる。本物のドラッグレースの柱を手本にした、
    ///    黒い箱に、車線ごとのランプが縦に並ぶ形（ランプには日よけのひさしと、金属の縁）
    ///  ・振り下ろす人（スターター）: 車線の間、スタートラインの少し先に、運転席の方を向いて立つ。両手に光る棒を持つ
    /// どちらも Unity の基本の形（箱・円柱・球・カプセル）の組み合わせで、当たり判定はない。
    /// 振り下ろす人は仮の姿（人の 3D モデルは、車の見た目と一緒にユーザーと選ぶ）。
    /// 見た目の切り替え（ランプ・腕）は、走っている間に DragStartProps がする。
    /// </summary>
    public static class DragPropsBuilder
    {
        /// <summary>スタートラインから信号の柱まで [m]（本物も、柱はスタートラインの少し先の真ん中にある）。</summary>
        public const float TreeAhead = 7f;

        /// <summary>スタートラインから振り下ろす人まで [m]。</summary>
        public const float FlaggerAhead = 4f;

        public static DragStartProps Build(TrackPath path, TrackDefinition def, DragRace race)
        {
            var root = new GameObject("DragStartProps");
            var props = root.AddComponent<DragStartProps>();
            props.race = race;

            // ---- 材料 ----
            Material housing = Solid("DragTreeHousing", new Color(0.035f, 0.035f, 0.04f), 0.45f);
            Material metal = Solid("DragTreeMetal", new Color(0.62f, 0.64f, 0.68f), 0.75f);
            Material concrete = Solid("DragTreeBase", new Color(0.5f, 0.5f, 0.48f), 0.1f);
            // 消えているランプは、暗い色ガラス（光っているランプとの差がはっきりするように、かなり暗くする）
            props.lampOff = Solid("DragLampOff", new Color(0.06f, 0.055f, 0.05f), 0.9f);
            // 光る材料。強さは、いちばん強い色が少し 1 を超えるくらい（強すぎると色が白く飛ぶ）
            props.stageOn = Glow("DragLampStage", new Color(1f, 0.86f, 0.55f), 1.1f);
            props.amberOn = Glow("DragLampAmber", new Color(1f, 0.55f, 0.04f), 1.2f);
            props.greenOn = Glow("DragLampGreen", new Color(0.15f, 1f, 0.3f), 1.15f);
            props.redOn = Glow("DragLampRed", new Color(1f, 0.08f, 0.06f), 1.2f);
            props.stickOff = Solid("DragStickOff", new Color(0.3f, 0.3f, 0.32f), 0.5f);
            props.stickReady = Glow("DragStickWhite", new Color(0.95f, 0.97f, 1f), 1.05f);

            BuildTree(root.transform, path, def, props, housing, metal, concrete);
            BuildFlagger(root.transform, path, def, props);
            props.Refresh();
            return props;
        }

        // =====================================================================================
        // 信号の柱
        // =====================================================================================

        /// <summary>ランプの大きさ [m]（直径）。本物（約 20cm）より少し大きくして、車の後ろのカメラからも見えるようにする。</summary>
        const float LampSize = 0.28f;
        const float SmallLampSize = 0.14f;

        static void BuildTree(Transform parent, TrackPath path, TrackDefinition def, DragStartProps props,
                              Material housing, Material metal, Material concrete)
        {
            TrackFrame f = path.Evaluate(def.startDistance + TreeAhead);
            // 柱の正面（ランプの向き）を、スタートラインに並んだ車の方へ向ける
            var tree = new GameObject("SignalTree").transform;
            tree.SetParent(parent, false);
            tree.SetPositionAndRotation(f.position, Quaternion.LookRotation(-Flat(f.forward), Vector3.up));
            props.tree = tree.gameObject;

            // 足もとのコンクリートの台と、金属の支柱
            Part(tree, PrimitiveType.Cube, "Base", new Vector3(0f, 0.1f, 0f), new Vector3(1f, 0.2f, 0.6f), concrete);
            Part(tree, PrimitiveType.Cylinder, "Pole", new Vector3(0f, 0.75f, 0f), new Vector3(0.14f, 0.55f, 0.14f), metal);
            // 真ん中の黒い柱と、上のふた
            Part(tree, PrimitiveType.Cube, "Spine", new Vector3(0f, 2.4f, 0f), new Vector3(0.2f, 2.2f, 0.24f), housing);
            Part(tree, PrimitiveType.Cube, "Cap", new Vector3(0f, 3.53f, 0f), new Vector3(1.0f, 0.06f, 0.28f), housing);

            // 車線ごとのランプの列。柱の正面から見て左の列が、左の車線の車のためのランプ
            // （柱は車の方を向いているので、柱の左右（ローカルの X）は、コースの左右と逆になる）
            props.leftLamps = LampColumn(tree, -1f, props, housing, metal);
            props.rightLamps = LampColumn(tree, 1f, props, housing, metal);
        }

        /// <param name="side">コースの左（-1）・右（+1）の車線</param>
        static Renderer[] LampColumn(Transform tree, float side, DragStartProps props, Material housing, Material metal)
        {
            float x = -side * 0.31f; // 柱のローカルの X（コースの右と逆向き）
            // 黒い板（ランプを付ける台）
            Part(tree, PrimitiveType.Cube, side < 0f ? "LeftPanel" : "RightPanel", new Vector3(x, 2.4f, 0f), new Vector3(0.4f, 2.2f, 0.16f), housing);

            // 上から: 並ぶ準備・並んだ（小さいランプ）、黄・黄・黄、緑、赤
            float[] heights = { 3.36f, 3.16f, 2.88f, 2.54f, 2.20f, 1.86f, 1.52f };
            var lamps = new Renderer[DragStartProps.LampCount];
            for (int i = 0; i < lamps.Length; i++)
            {
                bool small = i < DragStartProps.Amber1;
                float d = small ? SmallLampSize : LampSize;
                var y = heights[i];
                // 金属の縁（ランプの後ろの、少し大きい輪）
                Part(tree, PrimitiveType.Cylinder, "Rim", new Vector3(x, y, 0.085f), new Vector3(d + 0.05f, 0.008f, d + 0.05f), metal, Quaternion.Euler(90f, 0f, 0f));
                // レンズ（ここの材料を、光っている / 消えているで切り替える）
                Transform lens = Part(tree, PrimitiveType.Cylinder, "Lamp", new Vector3(x, y, 0.1f), new Vector3(d, 0.012f, d), props.lampOff, Quaternion.Euler(90f, 0f, 0f));
                MeshRenderer r = lens.GetComponent<MeshRenderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lamps[i] = r;
                // 日よけのひさし（大きいランプだけ。昼でも光っているのが見えるように、上からの日光をさえぎる）
                if (!small)
                {
                    Part(tree, PrimitiveType.Cube, "Hood", new Vector3(x, y + d * 0.5f + 0.02f, 0.17f), new Vector3(d + 0.06f, 0.02f, 0.16f), housing);
                    Part(tree, PrimitiveType.Cube, "HoodSideL", new Vector3(x - d * 0.5f - 0.02f, y + 0.04f, 0.15f), new Vector3(0.015f, d * 0.75f, 0.12f), housing);
                    Part(tree, PrimitiveType.Cube, "HoodSideR", new Vector3(x + d * 0.5f + 0.02f, y + 0.04f, 0.15f), new Vector3(0.015f, d * 0.75f, 0.12f), housing);
                }
            }
            return lamps;
        }

        // =====================================================================================
        // 振り下ろす人（仮の姿）
        // =====================================================================================

        static void BuildFlagger(Transform parent, TrackPath path, TrackDefinition def, DragStartProps props)
        {
            Material skin = Solid("FlaggerSkin", new Color(0.93f, 0.76f, 0.64f), 0.3f);
            Material hair = Solid("FlaggerHair", new Color(0.13f, 0.08f, 0.06f), 0.55f);
            Material jacket = Solid("FlaggerJacket", new Color(0.72f, 0.09f, 0.12f), 0.35f);
            Material shirt = Solid("FlaggerShirt", new Color(0.95f, 0.95f, 0.94f), 0.2f);
            Material pants = Solid("FlaggerPants", new Color(0.07f, 0.07f, 0.09f), 0.25f);
            Material shoes = Solid("FlaggerShoes", new Color(0.92f, 0.92f, 0.92f), 0.3f);

            TrackFrame f = path.Evaluate(def.startDistance + FlaggerAhead);
            // 運転席の方（スタートラインに並んだ車）を向いて立つ
            var person = new GameObject("Flagger").transform;
            person.SetParent(parent, false);
            person.SetPositionAndRotation(f.position, Quaternion.LookRotation(-Flat(f.forward), Vector3.up));
            props.flagger = person.gameObject;

            // 足（動かない）。身長は約 1.65m
            foreach (float s in new[] { -1f, 1f })
            {
                Part(person, PrimitiveType.Capsule, "Leg", new Vector3(s * 0.09f, 0.47f, 0f), new Vector3(0.13f, 0.42f, 0.13f), pants);
                Part(person, PrimitiveType.Cube, "Shoe", new Vector3(s * 0.09f, 0.045f, 0.04f), new Vector3(0.11f, 0.09f, 0.25f), shoes);
            }

            // 体（振り下ろすときに少しかがむので、腰から上をまとめる）
            var body = new GameObject("Body").transform;
            body.SetParent(person, false);
            props.body = body;
            Part(body, PrimitiveType.Sphere, "Hips", new Vector3(0f, 0.9f, 0f), new Vector3(0.3f, 0.2f, 0.2f), pants);
            Part(body, PrimitiveType.Capsule, "Torso", new Vector3(0f, 1.18f, 0f), new Vector3(0.32f, 0.3f, 0.2f), jacket);
            Part(body, PrimitiveType.Cube, "Shirt", new Vector3(0f, 1.2f, 0.092f), new Vector3(0.1f, 0.36f, 0.02f), shirt);
            Part(body, PrimitiveType.Cylinder, "Neck", new Vector3(0f, 1.5f, 0f), new Vector3(0.08f, 0.05f, 0.08f), skin);
            Part(body, PrimitiveType.Sphere, "Head", new Vector3(0f, 1.62f, 0.01f), new Vector3(0.19f, 0.23f, 0.2f), skin);
            // 髪: 頭の上と後ろをおおい、肩まで下ろした長い髪
            Part(body, PrimitiveType.Sphere, "Hair", new Vector3(0f, 1.665f, -0.025f), new Vector3(0.212f, 0.205f, 0.2f), hair);
            Part(body, PrimitiveType.Cube, "LongHair", new Vector3(0f, 1.47f, -0.075f), new Vector3(0.2f, 0.34f, 0.07f), hair);

            // 腕: 肩を軸に回す。腕は、肩から真下に垂れた形で作る（回すのは DragStartProps）
            props.leftShoulder = Arm(body, -1f, skin, jacket, props, out Renderer leftStick);
            props.rightShoulder = Arm(body, 1f, skin, jacket, props, out Renderer rightStick);
            props.sticks = new[] { leftStick, rightStick };
        }

        /// <param name="side">体のローカルの X の向き（-1 / +1）</param>
        static Transform Arm(Transform body, float side, Material skin, Material sleeve, DragStartProps props, out Renderer stick)
        {
            var shoulder = new GameObject(side < 0f ? "LeftShoulder" : "RightShoulder").transform;
            shoulder.SetParent(body, false);
            shoulder.localPosition = new Vector3(side * 0.2f, 1.42f, 0f);
            Part(shoulder, PrimitiveType.Capsule, "UpperArm", new Vector3(0f, -0.15f, 0f), new Vector3(0.09f, 0.15f, 0.09f), sleeve);
            Part(shoulder, PrimitiveType.Capsule, "Forearm", new Vector3(0f, -0.42f, 0f), new Vector3(0.08f, 0.14f, 0.08f), sleeve);
            Part(shoulder, PrimitiveType.Sphere, "Hand", new Vector3(0f, -0.6f, 0f), new Vector3(0.075f, 0.075f, 0.075f), skin);
            // 手に持った光る棒（長さ 44cm）
            Transform s = Part(shoulder, PrimitiveType.Cylinder, "Stick", new Vector3(0f, -0.8f, 0f), new Vector3(0.045f, 0.22f, 0.045f), props.stickOff);
            stick = s.GetComponent<MeshRenderer>();
            stick.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return shoulder;
        }

        // =====================================================================================
        // 部品と材料
        // =====================================================================================

        /// <summary>基本の形を 1 つ置く（当たり判定は消す）。</summary>
        static Transform Part(Transform parent, PrimitiveType type, string name, Vector3 position, Vector3 scale, Material material,
                              Quaternion? rotation = null)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }

        /// <summary>ふつうの材料。色は、すでにある材料にも毎回入れ直す（ここの値を変えたら、シーンを作り直すだけで届くように）。</summary>
        static Material Solid(string name, Color color, float smoothness)
        {
            string path = $"{SkidPadBuilder.MaterialDir}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            color.a = 1f;
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        /// <summary>自分で光る材料（ランプ・光る棒）。日なたでも色がわかるよう、光の色をそのまま強めに出す。</summary>
        static Material Glow(string name, Color color, float intensity)
        {
            Material material = Solid(name, color * 0.5f, 0.85f);
            material.SetColor("_EmissionColor", color * intensity);
            SkidPadBuilder.KeepEmission(material);
            return material;
        }
    }
}
