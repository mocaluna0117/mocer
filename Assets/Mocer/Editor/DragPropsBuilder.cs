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
    /// 信号の柱と光る棒は Unity の基本の形（箱・円柱）の組み合わせ。当たり判定はない。
    /// 振り下ろす人は、2026-12-05 から Microsoft Rocketbox の人の 3D モデル（MIT ライセンス。ユーザーの希望
    /// 「のっぺらぼうではなく、リアル感のある女性」）。ユーザーが Rocketbox で OK（「女性のモデルはそれでいいと思います」）。
    /// 2026-12-06 から、服の違う 2 人（Female_Adult_05・Pilot_Female_01）を置き、勝負を始めるたびにランダムに 1 人出す
    /// （ユーザーの希望「バリエーションを出す感じでランダムに」）。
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
        // 振り下ろす人（Microsoft Rocketbox の人の 3D モデル。MIT ライセンス、2026-12-05 から）
        // =====================================================================================

        /// <summary>
        /// 振り下ろす人の候補（Rocketbox のモデルのフォルダ名と、作る材料の名前の頭）。
        /// 勝負を始めるたびに（コースに入ったとき・Enter でやり直したとき）、DragStartProps がこの中からランダムに 1 人出す（2026-12-06、ユーザーの希望「バリエーションを出す感じでランダムに」）。
        /// 骨組みはどのモデルも同じ（3ds Max の Biped）なので、増やすときはモデルをフォルダごと入れて、ここに 1 行足す。
        /// </summary>
        public static readonly (string model, string material)[] Starters =
        {
            ("Female_Adult_05", "Starter"),      // ピンクのジャケットとジーンズ（材料の名前は、前からの StarterBody などのまま）
            ("Pilot_Female_01", "StarterPilot"), // 白いシャツと黒いズボン、つばのある帽子
        };

        /// <summary>候補のモデルのファイル（取り込みの設定は RocketboxImport）。</summary>
        public static string StarterModel(int i) => $"{RocketboxImport.Folder}{Starters[i].model}/{Starters[i].model}.fbx";

        static void BuildFlagger(Transform parent, TrackPath path, TrackDefinition def, DragStartProps props)
        {
            TrackFrame f = path.Evaluate(def.startDistance + FlaggerAhead);
            // 運転席の方（スタートラインに並んだ車）を向いて立つ。モデルは、ローカルの +Z（前）を向いて作られている
            var person = new GameObject("Flagger").transform;
            person.SetParent(parent, false);
            person.SetPositionAndRotation(f.position, Quaternion.LookRotation(-Flat(f.forward), Vector3.up));
            props.flagger = person.gameObject;

            // 候補を全員、同じ場所に置く（出すのは 1 人だけ）
            var starters = new System.Collections.Generic.List<DragStartProps.Starter>();
            for (int i = 0; i < Starters.Length; i++)
            {
                DragStartProps.Starter s = BuildStarter(person, i);
                if (s != null) starters.Add(s);
            }
            props.starters = starters.ToArray();

            for (int i = 0; i < props.starters.Length; i++)
            {
                props.UseStarter(i);
                // 腕を動かす前に、元の姿勢を保存する（このあと指を曲げ、腕を下ろした形にするので、その前に）
                props.CaptureRestPose();
                // 手を握って、光る棒（長さ 44cm）を持たせる。棒は手の骨の子にするので、腕と一緒に動く
                Transform bones = props.starters[i].model.transform;
                props.starters[i].sticks = new[]
                {
                    Stick(MakeFist(bones, props.leftHand, true), "StickLeft", props),
                    Stick(MakeFist(bones, props.rightHand, false), "StickRight", props),
                };
                props.UseStarter(i); // 光る棒を、いま動かしている人の棒にする
                // シーンには、並んでいるときの姿勢（腕を下ろした形）で保存する（エディタでシーンを開いたときも自然に見えるように）。
                // 作っている間は合図がまだ無く、Refresh では腕が動かないため、ここで決める
                props.Pose(DragStartProps.ArmDown, -1f);
            }
            // シーンには 1 人目を出した形で保存する（走るときは、勝負を始めるたびにランダムに選び直す）
            props.UseStarter(0);
        }

        /// <summary>候補の i 番目の人を置き、材料を付け、動かす骨を探す（光る棒は、元の姿勢を保存したあとで持たせる）。</summary>
        static DragStartProps.Starter BuildStarter(Transform person, int index)
        {
            string modelPath = StarterModel(index);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null)
            {
                Debug.LogError($"[MOCER] 振り下ろす人のモデルが見つかりません: {modelPath}");
                return null;
            }
            // モデルは「プレハブのインスタンス」として置く（シーンには元のファイルへの参照と、材料の置き換えだけが入る）
            var human = (GameObject)PrefabUtility.InstantiatePrefab(model);
            human.name = $"Starter_{Starters[index].model}";
            human.transform.SetParent(person, false);
            human.transform.localPosition = Vector3.zero;
            human.transform.localRotation = Quaternion.identity;
            // Unity の動きのしくみ（Animator）が付いていたら止める（腕は DragStartProps が動かす）
            foreach (Animator animator in human.GetComponentsInChildren<Animator>(true)) animator.enabled = false;

            // 材料: モデルの中の材料の名前（例: f005_body・f005_head・f005_opacity・f168_hat）で、自分で作った材料に置き換える
            if (human.GetComponentInChildren<SkinnedMeshRenderer>(true) == null)
                Debug.LogError("[MOCER] 振り下ろす人のモデルに、骨で曲がる体（SkinnedMeshRenderer）がありません。取り込みの設定（RocketboxImport）を確かめる");
            string folder = $"{RocketboxImport.Folder}{Starters[index].model}";
            var made = new System.Collections.Generic.Dictionary<string, Material>();
            foreach (Renderer skin in human.GetComponentsInChildren<Renderer>(true))
            {
                Material[] slots = skin.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    string n = slots[i] != null ? slots[i].name : "";
                    if (!made.TryGetValue(n, out Material m))
                    {
                        m = PartMaterial(folder, Starters[index].material, n);
                        made[n] = m;
                    }
                    if (m != null) slots[i] = m;
                }
                skin.sharedMaterials = slots;
                // 腕を上げると、モデルを作ったときの大きさの箱からはみ出す。はみ出しても消えないように、毎回大きさを測り直す
                if (skin is SkinnedMeshRenderer skinned) skinned.updateWhenOffscreen = true;
            }

            // 動かす骨（3ds Max の「Biped」という骨組みの名前）
            Transform bones = human.transform;
            return new DragStartProps.Starter
            {
                model = human,
                leftClavicle = Bone(bones, "Bip01 L Clavicle"),
                rightClavicle = Bone(bones, "Bip01 R Clavicle"),
                leftUpperArm = Bone(bones, "Bip01 L UpperArm"),
                rightUpperArm = Bone(bones, "Bip01 R UpperArm"),
                leftForearm = Bone(bones, "Bip01 L Forearm"),
                rightForearm = Bone(bones, "Bip01 R Forearm"),
                leftHand = Bone(bones, "Bip01 L Hand"),
                rightHand = Bone(bones, "Bip01 R Hand"),
                spine = Bone(bones, "Bip01 Spine1"),
            };
        }

        /// <summary>
        /// モデルの中の材料の名前（「f005_body」のように「番号_部分」）から、その部分の材料を作る。
        /// 画像のファイルの名前は Rocketbox の決まり（番号_部分_color / 番号_部分_normal）。
        /// 部分: body（体と服）・head（顔）・hat（帽子）・opacity（髪とまつ毛。すき間のある画像）
        /// </summary>
        static Material PartMaterial(string folder, string prefix, string slotName)
        {
            int cut = slotName.LastIndexOf('_');
            if (cut <= 0)
            {
                Debug.LogWarning($"[MOCER] 振り下ろす人の、知らない材料の名前: {slotName}");
                return null;
            }
            string id = slotName.Substring(0, cut);    // 例: f005
            string part = slotName.Substring(cut + 1); // 例: body
            switch (part)
            {
                case "body": return Textured($"{prefix}Body", folder, $"{id}_body_color.jpg", $"{id}_body_normal.png", 0.22f, false);
                case "head": return Textured($"{prefix}Head", folder, $"{id}_head_color.jpg", $"{id}_head_normal.png", 0.25f, false);
                case "hat": return Textured($"{prefix}Hat", folder, $"{id}_hat_color.jpg", $"{id}_hat_normal.png", 0.3f, false);
                case "opacity": return Textured($"{prefix}Hair", folder, $"{id}_opacity_color.png", null, 0.12f, true);
                default:
                    Debug.LogWarning($"[MOCER] 振り下ろす人の、知らない材料の名前: {slotName}");
                    return null;
            }
        }

        /// <summary>棒を手から先へ傾ける角度 [度]（親指の側へ。握った棒は、手の向きより少し親指の側に出る）。</summary>
        const float StickTilt = 20f;

        /// <summary>
        /// 指を曲げて握りこぶしにし、こぶしの中に「握る所」（空の GameObject）を作って返す。
        /// モデルの元の姿勢は手を開いているので、ここで 1 回だけ曲げる（曲げた形はシーンに保存される）。
        /// 骨の向き（ローカルの軸）はわかりにくいので、指の付け根の位置から「手のひらの向き」を計算して、世界の向きで回す。
        /// </summary>
        static Transform MakeFist(Transform root, Transform hand, bool left)
        {
            string side = left ? "L" : "R";
            Transform Finger(string n) => Bone(root, $"Bip01 {side} Finger{n}");
            Transform index = Finger("1"), middle = Finger("2"), pinky = Finger("4"), thumb = Finger("0");
            if (hand == null || index == null || middle == null || pinky == null) return hand;

            Vector3 along = (middle.position - hand.position).normalized;            // 手首から指の付け根への向き
            Vector3 across = (index.position - pinky.position).normalized;           // 小指から人さし指への向き（親指の側）
            // 手のひらが向いている向き（手のひらの外へ）。右手と左手で、計算の向きが逆になる
            Vector3 palm = Vector3.Cross(across, along).normalized * (left ? 1f : -1f);
            // 指を曲げる回転の軸。握ると、指先は手のひらが向いている側へ動く
            // （Unity の AngleAxis は、軸 = Cross(a, b) のとき a を b の側へ回す）
            Vector3 curlAxis = Vector3.Cross(along, palm).normalized;

            // 人さし指〜小指: 付け根・第 2 関節・第 1 関節（指先側）を、それぞれ曲げる
            float[] curl = { 70f, 85f, 55f };
            for (int k = 1; k <= 4; k++)
            {
                Transform segment = Finger($"{k}");
                for (int j = 0; j < 3 && segment != null; j++)
                {
                    segment.rotation = Quaternion.AngleAxis(curl[j], curlAxis) * segment.rotation;
                    segment = j < 2 ? Finger($"{k}{j + 1}") : null;
                }
            }
            // 親指: 曲げた指の上にかぶせるように、手のひらの側へ寄せる
            if (thumb != null)
            {
                Transform thumb1 = Finger("01"), thumb2 = Finger("02");
                Vector3 thumbDir = thumb1 != null ? (thumb1.position - thumb.position).normalized : along;
                Vector3 thumbAxis = Vector3.Cross(thumbDir, palm).normalized;
                if (thumb1 != null) thumb1.rotation = Quaternion.AngleAxis(30f, thumbAxis) * thumb1.rotation;
                if (thumb2 != null) thumb2.rotation = Quaternion.AngleAxis(35f, thumbAxis) * thumb2.rotation;
            }

            // 握る所: 手首と指の付け根の間（付け根寄り）から、手のひらの外へ少し出た所（曲げた指の内側）
            var grip = new GameObject(left ? "StickGripLeft" : "StickGripRight").transform;
            grip.SetParent(hand, false);
            grip.position = Vector3.Lerp(hand.position, middle.position, 0.8f) + palm * 0.03f;
            // 棒の向き（握る所の上（Y）の向き）: 手の向きから、親指の側へ少し傾ける
            Vector3 stickDir = Quaternion.AngleAxis(StickTilt, Vector3.Cross(along, across)) * along;
            grip.rotation = Quaternion.FromToRotation(Vector3.up, stickDir);
            return grip;
        }

        /// <summary>握る所に光る棒を付ける（Unity の円柱は、高さ 2・半径 0.5。長さの向きは上（Y））。</summary>
        static Renderer Stick(Transform grip, string name, DragStartProps props)
        {
            // こぶしの中から 3cm 戻った所から、先へのばす
            Transform s = Part(grip, PrimitiveType.Cylinder, name, new Vector3(0f, DragStartProps.StickLength * 0.5f - 0.03f, 0f),
                               new Vector3(0.045f, DragStartProps.StickLength * 0.5f, 0.045f), props.stickOff);
            var r = s.GetComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        /// <summary>名前で骨を探す（見つからなければ知らせる）。</summary>
        static Transform Bone(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            Debug.LogError($"[MOCER] 振り下ろす人の骨が見つかりません: {name}");
            return null;
        }

        /// <summary>
        /// 画像を貼った材料（人の 3D モデル用）。
        /// cutout = true は髪とまつ毛: 画像の透明なところを切り抜き（アルファクリップ）、薄い板の裏からも見えるよう両面を描く。
        /// </summary>
        static Material Textured(string name, string folder, string baseFile, string normalFile, float smoothness, bool cutout)
        {
            Material material = Solid(name, Color.white, smoothness);
            var baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{baseFile}");
            if (baseMap == null) Debug.LogError($"[MOCER] 画像が見つかりません: {folder}/{baseFile}");
            material.SetTexture("_BaseMap", baseMap);
            material.SetTexture("_MainTex", baseMap);
            material.SetFloat("_Metallic", 0f);

            // 法線マップ（表面の細かいでこぼこ）
            Texture2D normal = normalFile != null ? AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{normalFile}") : null;
            material.SetTexture("_BumpMap", normal);
            material.SetFloat("_BumpScale", 1f);
            if (normal != null) material.EnableKeyword("_NORMALMAP");
            else material.DisableKeyword("_NORMALMAP");

            // 切り抜き（URP の Lit は、数値と「キーワード」と描く順番を、全部そろえないと効かない）
            material.SetFloat("_AlphaClip", cutout ? 1f : 0f);
            material.SetFloat("_Cutoff", 0.4f);
            material.SetFloat("_Cull", cutout ? 0f : 2f); // 0 = 両面、2 = 表だけ
            material.doubleSidedGI = cutout;
            if (cutout)
            {
                material.EnableKeyword("_ALPHATEST_ON");
                material.SetOverrideTag("RenderType", "TransparentCutout");
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            else
            {
                material.DisableKeyword("_ALPHATEST_ON");
                material.SetOverrideTag("RenderType", "Opaque");
                material.renderQueue = -1; // シェーダーの決まりどおり
            }
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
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
