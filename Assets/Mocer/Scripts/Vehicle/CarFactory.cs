using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Vehicle
{
    /// <summary>仮ボディに使うマテリアル（色）のセット。null の項目は自動で作る。</summary>
    public class CarVisualMaterials
    {
        public Material body;
        public Material glass;
        public Material tire;
        public Material rim;
        public Material headlight;
        public Material taillight;
    }

    /// <summary>
    /// CarSpec から車の GameObject を組み立てる。
    /// 見た目は 2 通り:
    /// - 3D モデル（BodySpec.visualModel に名前がある車。Resources/Cars/ の FBX。Kaze 200T・Oboro GT など）
    /// - 箱と円柱を組み合わせた「仮ボディ」（3D モデルがまだ無い車。モデルが読めないときもこちら）
    /// エディタのシーン作成メニューと、自動テストの両方から使う。
    /// </summary>
    public static class CarFactory
    {
        public const string VehicleLayerName = "Vehicle";

        /// <summary>3D モデルを置く場所（Resources の中のフォルダ）。FBX の取り込みの設定は Editor/CarModelImport.cs。</summary>
        public const string ModelFolder = "Cars/";

        /// <summary>
        /// 3D モデルの中の部品の名前（Blender の Tools/CarModel/build_car.py の EXPORT_PARTS と同じ。GT ウイングのいろいろは CarLooks.WingStyles）。
        /// Wheel は原点に置いた車輪 1 つ（右の車輪の向き）、Brake_R / Brake_L は右と左のブレーキ。ここで 4 つの車輪の位置に置き直す。
        /// どの車にもある部品だけ。車によって無いことがある部品は OptionalModelParts。
        /// </summary>
        public static readonly string[] ModelPartNames =
        {
            "Body", "Mirror_R", "Mirror_L", "Exhaust",
            "Splitter", "Canards", "SideSkirts", "Wing_Lip", "Wing_Duck", "Wing_GT", "Wheel", "Brake_R", "Brake_L"
        };

        /// <summary>
        /// 車によって無いことがある部品（図に描いてある車だけ作る）: ヘッドライトの丸いレンズ・グリルの奥のインタークーラー・
        /// オーバーフェンダーのリベット。無ければ、ヘッドライトの光はボディのヘッドライトの面の所に置く。
        /// 屋根の無い車（Kogarashi S）だけの部品: フロントガラス・座席・ロールバー・ハンドル（2026-12-06）。
        /// </summary>
        public static readonly string[] OptionalModelParts = { "Projectors", "Intercooler", "Rivets", "Windshield", "Seats", "RollHoops", "Steering" };

        /// <summary>エアロの「フルエアロ」（ウイングの段階 2）のときだけ出す部品（前の下の板・前の角の小さな羽・横の下の板）。</summary>
        public static readonly string[] FullAeroParts = { "Splitter", "Canards", "SideSkirts" };

        /// <summary>
        /// 車の塗装のつや（0〜1）と金属感（0〜1）。2026-12-07 に 0.78・0 から変えた（ユーザーの「のっぺり感」から）。
        /// 金属感があると、まわりの景色（Core/GameLook の映り込み）が正面から見た面にも映り、空を向いた面は明るく、
        /// 道を向いた面は暗くなるので、面の向きの違い（形）がはっきりする。プレイヤーの車・ストーリーの相手の車はこの値で塗装を作り、
        /// シーンを作るときの相手の車の材料も ApplyPaintFinish でそろえる。
        /// </summary>
        public const float PaintSmoothness = 0.9f;
        public const float PaintMetallic = 0.6f;

        /// <summary>
        /// 色ごとの金属感。明るい色ほど下げる（白に 0.6 を付けると、銀色に見えたため）: 黒・濃い色 0.6 → 白 0.3 くらい。
        /// </summary>
        public static float PaintMetallicFor(Color color)
        {
            float luminance = 0.2126f * color.r + 0.7152f * color.g + 0.0722f * color.b;
            return Mathf.Lerp(PaintMetallic, 0.25f, Mathf.Clamp01(luminance));
        }

        /// <summary>塗装の材料に、つやと金属感を付ける（シーンを作るときに、前に作った材料も直すため）。</summary>
        public static void ApplyPaintFinish(Material material)
        {
            if (material == null) return;
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", PaintSmoothness);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", PaintMetallicFor(material.color));
        }

        static readonly string[] WheelNames = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
        static readonly string[] BrakeNames = { "Brake_FL", "Brake_FR", "Brake_RL", "Brake_RR" };

        /// <summary>
        /// 車を1台作る。
        /// </summary>
        /// <param name="spec">性能データ</param>
        /// <param name="withVisuals">見た目（箱と円柱）も作るか。テストでは不要</param>
        /// <param name="materials">色。null なら既定の色で作る</param>
        public static VehicleController Create(CarSpec spec, bool withVisuals = true, CarVisualMaterials materials = null, CarLook look = null)
        {
            // 「Vehicle」レイヤーが無いプロジェクトでも動くよう、無ければ Ignore Raycast を使う
            int layer = LayerMask.NameToLayer(VehicleLayerName);
            if (layer < 0) layer = 2;

            var root = new GameObject(string.IsNullOrEmpty(spec.displayName) ? "Car" : spec.displayName);
            root.SetActive(false); // 設定が終わるまで Awake を走らせない
            root.layer = layer;

            root.AddComponent<Rigidbody>();

            // --- 当たり判定（ボディの箱）。タイヤはレイで計算するので当たり判定を持たない ---
            UpdateCollider(root.transform, spec, layer);

            var vehicle = root.AddComponent<VehicleController>();
            vehicle.spec = spec;
            // サスペンションのレイは、自分を含む車と「Ignore Raycast」以外すべてに当てる
            vehicle.groundMask = Physics.DefaultRaycastLayers & ~(1 << layer);

            if (withVisuals) BuildVisuals(root.transform, spec, vehicle, materials ?? new CarVisualMaterials(), layer, look);

            root.SetActive(true);
            return vehicle;
        }

        /// <summary>
        /// 車の見た目と当たり判定を、いまの性能データ（大きさ・形）と見た目（色・ウイング）で作り直す。
        /// 車種を乗り換えたとき・色を変えたときに、ゲーム中に呼ぶ。シーンを作るときと同じ関数で組み立てる。
        /// 色は、その車だけの新しいマテリアルで付ける（共通のマテリアルのファイルは書き換えない）。
        /// </summary>
        public static void RebuildBody(VehicleController vehicle, CarLook look)
        {
            Transform root = vehicle.transform;
            int layer = root.gameObject.layer;
            UpdateCollider(root, vehicle.spec, layer);
            foreach (string name in new[] { "Visual", "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR", "Brake_FL", "Brake_FR", "Brake_RL", "Brake_RR" })
            {
                Transform old = root.Find(name);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }
            BuildVisuals(root, vehicle.spec, vehicle, new CarVisualMaterials(), layer, look ?? new CarLook());
        }

        /// <summary>この車に見た目（ボディの箱）が付いているか（テスト用の車には付いていない）。</summary>
        public static bool HasVisuals(VehicleController vehicle) => vehicle.transform.Find("Visual") != null;

        /// <summary>この車の 3D モデル（無ければ null）。Resources から読む（ゲームのアプリの中でも読める）。</summary>
        public static GameObject LoadModel(CarSpec spec)
        {
            if (spec == null || string.IsNullOrEmpty(spec.body.visualModel)) return null;
            return Resources.Load<GameObject>(ModelFolder + spec.body.visualModel);
        }

        /// <summary>
        /// 3D モデルのボディ（部品「Body」）の範囲（車の中の座標）。3D モデルが無ければ false。当たり判定の箱の大きさに使う。
        /// 屋根の無い車（Kogarashi S）は、ボディの上がドアの縁の高さなので、フロントガラス（部品「Windshield」）の上の枠までを含める
        /// （屋根のある車の、屋根の高さの代わり。2026-12-06）。
        /// </summary>
        public static bool ModelBodyBounds(CarSpec spec, out Bounds bounds)
        {
            bounds = default;
            GameObject model = LoadModel(spec);
            Transform body = model != null ? model.transform.Find("Body") : null;
            if (body == null || !body.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) return false;
            bounds = filter.sharedMesh.bounds;
            bounds.center += body.localPosition;
            Transform windshield = model.transform.Find("Windshield");
            if (windshield != null && windshield.TryGetComponent(out MeshFilter glass) && glass.sharedMesh != null)
            {
                Bounds g = glass.sharedMesh.bounds;
                g.center += windshield.localPosition;
                bounds.Encapsulate(g);
            }
            return true;
        }

        /// <summary>この車に 3D モデルがあるか（GT ウイングの形を選べるのは、3D モデルのある車だけ）。</summary>
        public static bool HasModel(CarSpec spec) => LoadModel(spec) != null;

        /// <summary>見た目のボディの色（テストで確かめる用）。仮ボディは真ん中の箱、3D モデルはミラー（ボディの色だけの部品）の色。</summary>
        public static Color PaintColor(VehicleController vehicle)
        {
            Transform visual = vehicle.transform.Find("Visual");
            Transform part = visual.Find("BodyCenter");
            if (part == null) part = visual.Find("Model/Mirror_R");
            return part.GetComponent<Renderer>().sharedMaterial.color;
        }

        static void UpdateCollider(Transform root, CarSpec spec, int layer)
        {
            BodySpec b = spec.body;
            Transform existing = root.Find("BodyCollider");
            GameObject colliderObject = existing != null ? existing.gameObject : new GameObject("BodyCollider");
            colliderObject.layer = layer;
            colliderObject.transform.SetParent(root, false);
            // （Unity の「無い」は C# の null と違うことがあるので、?? ではなく TryGetComponent で調べる）
            if (!colliderObject.TryGetComponent(out BoxCollider box)) box = colliderObject.AddComponent<BoxCollider>();
            float bodyHeight = b.size.y - b.groundClearance;
            box.size = new Vector3(b.size.x, bodyHeight, b.size.z);
            box.center = new Vector3(0f, b.groundClearance + bodyHeight * 0.5f, 0f);
            // 3D モデルのある車は、箱をボディの大きさ（長さ・幅・屋根の高さ・前後の位置）に合わせる（ユーザーの決定、2026-12-06）。
            // 箱の下の面は、これまでどおり地面とのすき間（groundClearance）の高さ（路面の段差でこすらないように）。
            // 重さ・重心・回りにくさ（慣性モーメント）は性能データの数字で決めているので、箱を変えても変わらない。ミラーは含めない
            if (ModelBodyBounds(spec, out Bounds body))
            {
                float height = Mathf.Max(0.3f, body.max.y - b.groundClearance);
                box.size = new Vector3(body.size.x, height, body.size.z);
                box.center = new Vector3(body.center.x, b.groundClearance + height * 0.5f, body.center.z);
            }
            // 壁にこすったとき引っかからないよう、ボディの摩擦は小さくする
            if (box.sharedMaterial == null)
                box.sharedMaterial = new PhysicsMaterial("CarBody")
                {
                    dynamicFriction = 0.15f,
                    staticFriction = 0.15f,
                    bounciness = 0.05f,
                    frictionCombine = PhysicsMaterialCombine.Minimum
                };
        }

        static void BuildVisuals(Transform root, CarSpec spec, VehicleController vehicle, CarVisualMaterials m, int layer, CarLook look)
        {
            // 見た目の指定（色）があれば、その色で新しいマテリアルを作る。無ければ渡されたマテリアル（シーンを作るとき）
            if (look != null)
            {
                if (m.body == null) m.body = MakeMaterial(look.paint, PaintSmoothness, PaintMetallicFor(look.paint)); // 塗装（つやと金属感は PaintSmoothness の説明）
                if (m.rim == null) m.rim = MakeMaterial(look.rim, 0.8f);
            }
            m.body = m.body != null ? m.body : MakeMaterial(new Color(0.80f, 0.08f, 0.10f), PaintSmoothness, PaintMetallicFor(new Color(0.80f, 0.08f, 0.10f)));
            m.glass = m.glass != null ? m.glass : MakeMaterial(new Color(0.05f, 0.07f, 0.09f), 0.9f);
            m.tire = m.tire != null ? m.tire : MakeMaterial(new Color(0.03f, 0.03f, 0.03f), 0.2f);
            m.rim = m.rim != null ? m.rim : MakeMaterial(new Color(0.75f, 0.75f, 0.78f), 0.8f);
            m.headlight = m.headlight != null ? m.headlight : MakeMaterial(new Color(1f, 0.97f, 0.85f), 0.9f);
            m.taillight = m.taillight != null ? m.taillight : MakeMaterial(new Color(0.9f, 0.05f, 0.05f), 0.6f);

            GameObject model = LoadModel(spec);
            if (model != null)
            {
                BuildModelVisuals(root, spec, vehicle, m, layer, look, model);
                return;
            }

            BodySpec b = spec.body;
            var visualRoot = new GameObject("Visual").transform;
            visualRoot.SetParent(root, false);

            float w = b.size.x, len = b.size.z, clearance = b.groundClearance;
            float lowerHeight = 0.46f;
            float cabinHeight = Mathf.Max(0.2f, b.size.y - clearance - lowerHeight);
            float bodyTop = clearance + lowerHeight;

            // タイヤが外から見えるように、車体の中央は細くし、タイヤの前後と間だけ車幅いっぱいにする
            float radius = Mathf.Max(spec.front.wheelRadius, spec.rear.wheelRadius);
            float tireWidth = Mathf.Max(spec.front.wheelWidth, spec.rear.wheelWidth);
            float innerWidth = Mathf.Min(spec.front.track, spec.rear.track) - tireWidth - 0.04f; // 左右のタイヤの内側
            float halfBase = b.wheelbase * 0.5f;
            float wellHalf = radius + 0.07f;                        // タイヤハウス（タイヤが収まるすき間）の半分の長さ
            float sillLength = b.wheelbase - wellHalf * 2f;         // 前後のタイヤの間
            float frontLength = len * 0.5f - (halfBase + wellHalf); // 前タイヤより前
            float rearLength = len * 0.5f - (halfBase + wellHalf);  // 後タイヤより後ろ
            float centerY = clearance + lowerHeight * 0.5f;

            Box(visualRoot, "BodyCenter", new Vector3(0f, centerY, 0f), new Vector3(innerWidth, lowerHeight, len), m.body, layer);
            Box(visualRoot, "BodyMiddle", new Vector3(0f, centerY, 0f), new Vector3(w, lowerHeight, sillLength), m.body, layer);
            Box(visualRoot, "BodyFront", new Vector3(0f, centerY, halfBase + wellHalf + frontLength * 0.5f), new Vector3(w, lowerHeight, frontLength), m.body, layer);
            Box(visualRoot, "BodyRear", new Vector3(0f, centerY, -(halfBase + wellHalf + rearLength * 0.5f)), new Vector3(w, lowerHeight, rearLength), m.body, layer);
            // タイヤの上をおおうフェンダー（薄い板）
            float fenderY = Mathf.Max(bodyTop - 0.03f, radius * 2f + 0.11f);
            Box(visualRoot, "FenderFront", new Vector3(0f, fenderY, halfBase), new Vector3(w, 0.05f, wellHalf * 2f), m.body, layer);
            Box(visualRoot, "FenderRear", new Vector3(0f, fenderY, -halfBase), new Vector3(w, 0.05f, wellHalf * 2f), m.body, layer);

            // キャビン（屋根と窓）: 車体の形で位置と長さを変える
            float cabinCenter = -0.07f, cabinLength = 0.40f, roofLength = 0.30f;
            switch (b.style)
            {
                case BodyStyle.Hatchback: cabinCenter = -0.14f; cabinLength = 0.54f; roofLength = 0.46f; break; // 屋根が後ろの端まで
                case BodyStyle.Sedan: cabinCenter = -0.06f; cabinLength = 0.48f; roofLength = 0.36f; break;
                case BodyStyle.Midship: cabinCenter = 0.04f; cabinLength = 0.36f; roofLength = 0.26f; break;    // 席が前、後ろにエンジン
                case BodyStyle.GT: cabinCenter = -0.13f; cabinLength = 0.36f; roofLength = 0.27f; break;        // 長いボンネット
            }
            if (b.style == BodyStyle.Roadster)
            {
                // オープンカー: 屋根は無く、低いフロントガラスとロールバーだけ
                Box(visualRoot, "Windshield", new Vector3(0f, bodyTop + 0.14f, len * 0.08f), new Vector3(w * 0.82f, 0.28f, 0.06f), m.glass, layer);
                Box(visualRoot, "RollBar", new Vector3(0f, bodyTop + 0.2f, -len * 0.16f), new Vector3(w * 0.7f, 0.06f, 0.06f), m.glass, layer);
                Box(visualRoot, "Seats", new Vector3(0f, bodyTop + 0.08f, -len * 0.05f), new Vector3(w * 0.66f, 0.16f, len * 0.18f), m.glass, layer);
            }
            else
            {
                Box(visualRoot, "Cabin", new Vector3(0f, bodyTop + cabinHeight * 0.5f, len * cabinCenter), new Vector3(w * 0.84f, cabinHeight, len * cabinLength), m.glass, layer);
                Box(visualRoot, "Roof", new Vector3(0f, bodyTop + cabinHeight + 0.01f, len * cabinCenter), new Vector3(w * 0.80f, 0.03f, len * roofLength), m.body, layer);
            }

            // リアウイング: 見た目の指定が無ければ（シーンを作るとき）これまでどおりのスポイラー
            int wing = look != null ? look.wing : 1;
            if (wing <= 0)
            {
                Box(visualRoot, "Wing", new Vector3(0f, bodyTop + 0.03f, -len * 0.47f), new Vector3(w * 0.8f, 0.04f, 0.12f), m.body, layer); // 小さなリップ
            }
            else if (wing == 1)
            {
                Box(visualRoot, "Wing", new Vector3(0f, bodyTop + 0.16f, -len * 0.46f), new Vector3(w * 0.9f, 0.03f, 0.22f), m.body, layer);
            }
            else
            {
                // 大きなGTウイング（2本の支柱の上に、幅いっぱいの翼）
                Box(visualRoot, "Wing", new Vector3(0f, bodyTop + 0.34f, -len * 0.45f), new Vector3(w * 0.98f, 0.04f, 0.32f), m.body, layer);
                Box(visualRoot, "WingStayL", new Vector3(-w * 0.3f, bodyTop + 0.17f, -len * 0.44f), new Vector3(0.04f, 0.32f, 0.14f), m.glass, layer);
                Box(visualRoot, "WingStayR", new Vector3(w * 0.3f, bodyTop + 0.17f, -len * 0.44f), new Vector3(0.04f, 0.32f, 0.14f), m.glass, layer);
            }
            Box(visualRoot, "HeadlightL", new Vector3(-w * 0.33f, clearance + lowerHeight * 0.68f, len * 0.5f), new Vector3(0.34f, 0.10f, 0.03f), m.headlight, layer);
            Box(visualRoot, "HeadlightR", new Vector3(w * 0.33f, clearance + lowerHeight * 0.68f, len * 0.5f), new Vector3(0.34f, 0.10f, 0.03f), m.headlight, layer);
            Box(visualRoot, "TaillightL", new Vector3(-w * 0.33f, clearance + lowerHeight * 0.72f, -len * 0.5f), new Vector3(0.38f, 0.10f, 0.03f), m.taillight, layer);
            Box(visualRoot, "TaillightR", new Vector3(w * 0.33f, clearance + lowerHeight * 0.72f, -len * 0.5f), new Vector3(0.38f, 0.10f, 0.03f), m.taillight, layer);

            // ヘッドライトの光（最初は消しておき、暗いときに WeatherSystem が点ける）
            vehicle.headlights = new[]
            {
                Headlight(visualRoot, "HeadlightBeamL", new Vector3(-w * 0.33f, clearance + lowerHeight * 0.68f, len * 0.5f + 0.05f)),
                Headlight(visualRoot, "HeadlightBeamR", new Vector3(w * 0.33f, clearance + lowerHeight * 0.68f, len * 0.5f + 0.05f))
            };

            // ホイール4つ。親（ピボット）を VehicleController が動かし、子の円柱が見た目になる
            string[] names = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
            vehicle.wheelVisuals = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                bool isFront = i < 2;
                bool isLeft = i % 2 == 0;
                AxleSpec axle = isFront ? spec.front : spec.rear;

                var pivot = new GameObject(names[i]).transform;
                pivot.SetParent(root, false);
                pivot.localPosition = new Vector3((isLeft ? -0.5f : 0.5f) * axle.track, axle.wheelRadius,
                                                  (isFront ? 0.5f : -0.5f) * b.wheelbase);
                vehicle.wheelVisuals[i] = pivot;

                // Unityの円柱は縦向き（Y軸）なので、横に倒してタイヤにする
                GameObject tire = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                StripCollider(tire);
                tire.name = "Tire";
                tire.layer = layer;
                tire.transform.SetParent(pivot, false);
                tire.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                tire.transform.localScale = new Vector3(axle.wheelRadius * 2f, axle.wheelWidth * 0.5f, axle.wheelRadius * 2f);
                tire.GetComponent<Renderer>().sharedMaterial = m.tire;

                // 回転が見えるように、ホイールに十字のスポークを付ける
                Box(pivot, "SpokeA", Vector3.zero, new Vector3(axle.wheelWidth + 0.012f, axle.wheelRadius * 1.25f, 0.07f), m.rim, layer);
                Box(pivot, "SpokeB", Vector3.zero, new Vector3(axle.wheelWidth + 0.012f, 0.07f, axle.wheelRadius * 1.25f), m.rim, layer);
            }
        }

        // ---- 3D モデルの見た目 -------------------------------------------------------

        /// <summary>
        /// 3D モデル（Blender で作った FBX）で見た目を作る。
        /// - ボディと部品は「Visual/Model」の下。材料は名前（Paint・Glass など）を見て、URP の材料に付け替える
        ///   （ボディの色・ホイールの色・ガラス・タイヤ・ライトは、仮ボディと同じ材料 m を使う。シーンの相手の車の色もこれで付く）
        /// - リアウイングは、段階 0 = リップ・1 = ダックテール・2 = GT ウイング（形は look.wingStyle）。
        ///   段階 2（フルエアロ）のときだけ、スプリッター・カナード・サイドスカートも出す（相手の車は look.forceFullAero でも出す）
        /// - 車輪は、走り（CarSpec）の位置に置いた 4 つのピボット（VehicleController が動かす）の下に、モデルの車輪を写して置く。
        ///   ブレーキは回らないので、別の入れ物（Brake_FL など）に入れ、VehicleController が位置と向きだけを合わせる
        /// </summary>
        static void BuildModelVisuals(Transform root, CarSpec spec, VehicleController vehicle, CarVisualMaterials m, int layer, CarLook look, GameObject prefab)
        {
            var visualRoot = new GameObject("Visual").transform;
            visualRoot.SetParent(root, false);
            GameObject model = Object.Instantiate(prefab, visualRoot, false);
            model.name = "Model";
            model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

            // ボディのヘッドライトの面の範囲（レンズの部品が無い車で、ヘッドライトの光を置く所。付け替える前の材料の名前で探す）
            Bounds? headlightArea = MaterialArea(model.transform.Find("Body"), "Headlight");

            // 材料を付け替える（同じ名前の材料は、この車の中で 1 つを使い回す）
            var made = new Dictionary<string, Material>();
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            {
                Material[] shared = r.sharedMaterials;
                for (int i = 0; i < shared.Length; i++)
                {
                    string key = shared[i] != null ? shared[i].name : "";
                    if (!made.TryGetValue(key, out Material mat)) made[key] = mat = ModelMaterial(key, m);
                    shared[i] = mat;
                }
                r.sharedMaterials = shared;
            }

            // リアウイングと、フルエアロの部品
            int wing = look != null ? look.wing : 1;
            int style = look != null ? CarLooks.ClampWingStyle(look.wingStyle) : 0;
            string wingPart = wing <= 0 ? "Wing_Lip" : wing == 1 ? "Wing_Duck" : CarLooks.WingStyles[style].part;
            foreach (Transform part in model.transform)
                if (part.name.StartsWith("Wing_")) part.gameObject.SetActive(part.name == wingPart);
            bool fullAero = wing >= 2 || (look != null && look.forceFullAero); // 相手の車は、段階に関係なく出すことがある（御堂の車）
            foreach (string name in FullAeroParts)
            {
                Transform part = model.transform.Find(name);
                if (part != null) part.gameObject.SetActive(fullAero);
            }

            // 車輪とブレーキ
            Transform wheelTemplate = model.transform.Find("Wheel");
            Transform brakeRight = model.transform.Find("Brake_R");
            Transform brakeLeft = model.transform.Find("Brake_L");
            float modelRadius = wheelTemplate.GetComponent<MeshFilter>().sharedMesh.bounds.extents.y; // モデルのタイヤの半径
            vehicle.wheelVisuals = new Transform[4];
            vehicle.brakeVisuals = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                bool isFront = i < 2;
                bool isLeft = i % 2 == 0;
                AxleSpec axle = isFront ? spec.front : spec.rear;
                var position = new Vector3((isLeft ? -0.5f : 0.5f) * axle.track, axle.wheelRadius, (isFront ? 0.5f : -0.5f) * spec.body.wheelbase);
                // タイヤの大きさが違う車でも使えるように、走りのタイヤの半径に合わせて大きさを変える（Kaze 200T ではほぼ 1 倍）
                float scale = axle.wheelRadius / Mathf.Max(0.05f, modelRadius);

                var pivot = new GameObject(WheelNames[i]).transform;
                pivot.SetParent(root, false);
                pivot.localPosition = position;
                vehicle.wheelVisuals[i] = pivot;
                // モデルの車輪は右の向き（外側が +X）。左は、上から見て 180 度回して外側を -X に向ける
                Transform wheel = Object.Instantiate(wheelTemplate, pivot, false);
                wheel.name = "Tire";
                wheel.SetLocalPositionAndRotation(Vector3.zero, isLeft ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity);
                wheel.localScale = Vector3.one * scale;

                var hub = new GameObject(BrakeNames[i]).transform;
                hub.SetParent(root, false);
                hub.localPosition = position;
                vehicle.brakeVisuals[i] = hub;
                Transform brake = Object.Instantiate(isLeft ? brakeLeft : brakeRight, hub, false);
                brake.name = "Brake";
                brake.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                brake.localScale = Vector3.one * scale;
            }
            // 写しの元は要らないので消す
            foreach (Transform template in new[] { wheelTemplate, brakeRight, brakeLeft })
                Object.DestroyImmediate(template.gameObject);

            // ヘッドライトの光は、モデルのヘッドライトのレンズ（左右 2 つの丸）の前に置く。
            // レンズ（Projectors）の無い車は、ボディのヘッドライトの面（材料 Headlight の所）の、左右の端から少し内側に置く
            Transform projectors = model.transform.Find("Projectors");
            Vector3 beamL, beamR;
            if (projectors != null)
            {
                Bounds lamps = projectors.GetComponent<MeshFilter>().sharedMesh.bounds;
                lamps.center += projectors.localPosition;
                float lampRadius = lamps.extents.y;
                beamL = new Vector3(lamps.min.x + lampRadius, lamps.center.y, lamps.max.z + 0.05f);
                beamR = new Vector3(lamps.max.x - lampRadius, lamps.center.y, lamps.max.z + 0.05f);
            }
            else
            {
                Bounds lights = headlightArea ?? new Bounds(new Vector3(0f, 0.65f, 2f), new Vector3(1.4f, 0.1f, 0.2f));
                float inset = Mathf.Min(0.12f, lights.extents.x * 0.3f);
                beamL = new Vector3(lights.min.x + inset, lights.center.y, lights.max.z + 0.05f);
                beamR = new Vector3(lights.max.x - inset, lights.center.y, lights.max.z + 0.05f);
            }
            vehicle.headlights = new[]
            {
                Headlight(visualRoot, "HeadlightBeamL", beamL),
                Headlight(visualRoot, "HeadlightBeamR", beamR)
            };

            SetLayer(visualRoot, layer);
            for (int i = 0; i < 4; i++)
            {
                SetLayer(vehicle.wheelVisuals[i], layer);
                SetLayer(vehicle.brakeVisuals[i], layer);
            }
        }

        /// <summary>
        /// 部品の中の、ある材料の所（材料ごとに分かれた面のまとまり＝サブメッシュ）の範囲（車の中の座標）。無ければ null。
        /// </summary>
        public static Bounds? MaterialArea(Transform part, string materialName)
        {
            if (part == null || !part.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) return null;
            if (!part.TryGetComponent(out MeshRenderer renderer)) return null;
            Material[] mats = renderer.sharedMaterials;
            Mesh mesh = filter.sharedMesh;
            for (int i = 0; i < mats.Length && i < mesh.subMeshCount; i++)
            {
                if (mats[i] == null || mats[i].name != materialName) continue;
                Bounds b = mesh.GetSubMesh(i).bounds;
                b.center += part.localPosition;
                return b;
            }
            return null;
        }

        static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            foreach (Transform child in t) SetLayer(child, layer);
        }

        /// <summary>
        /// ModelMaterial が色を決めている材料の名前（下の switch と同じ。新しい材料を足したら、両方に書く）。
        /// テストで、どの車の 3D モデルの材料もこの中にあるか（色が決まっていない材料が無いか）を確かめる。
        /// </summary>
        public static readonly string[] ModelMaterialNames =
        {
            "Paint", "Rim", "Glass", "Tire", "Headlight", "Taillight", "Dark", "WheelWell", "Gap", "RimInner", "Nut",
            "BrakeDisc", "Caliper", "WingCarbon", "Carbon", "Chrome", "Aluminium", "LightHousing", "Plate", "MirrorGlass",
            "Lens", "TaillightBar", "Seat"
        };

        /// <summary>
        /// 3D モデルの材料の名前（Blender の build_car.py で付けた名前）から、URP の材料を作る。
        /// ボディの色・ホイール・ガラス・タイヤ・ライトは m（ガレージの色・シーンの材料）を使い、ほかはここで作る。
        /// 色は画面の色（sRGB）で書く（Blender の数字は明るさが比例する色なので、そのままは使わない）。
        /// </summary>
        static Material ModelMaterial(string name, CarVisualMaterials m)
        {
            switch (name)
            {
                case "Paint": return m.body;
                case "Rim": return m.rim;
                case "Glass": return m.glass;
                case "Tire": return m.tire;
                case "Headlight": return m.headlight;
                case "Taillight": return m.taillight;
                case "Dark": return MakeMaterial(Grey(0.07f), 0.35f);                      // グリル・吸気口の奥
                case "WheelWell": return MakeMaterial(Grey(0.04f), 0.1f);                  // タイヤハウスの中
                case "Gap": return MakeMaterial(Grey(0.03f), 0.2f);                        // パネルのすき間・窓のふち
                case "RimInner": return MakeMaterial(Grey(0.15f), 0.5f, 0.6f);             // ホイールの奥
                case "Nut": return MakeMaterial(Grey(0.35f), 0.7f, 1f);                     // ナット・センターキャップ・リベット
                case "BrakeDisc": return MakeMaterial(Grey(0.55f), 0.5f, 1f);
                case "Caliper": return MakeMaterial(new Color(0.75f, 0.10f, 0.08f), 0.65f);  // 赤いブレーキのキャリパー
                case "WingCarbon": return MakeMaterial(Grey(0.08f), 0.75f);                // 図の GT ウイング（つやのある炭素）
                case "Carbon": return MakeMaterial(Grey(0.09f), 0.5f);                     // ほかのウイング・スプリッターなど
                case "Chrome": return MakeMaterial(Grey(0.9f), 0.9f, 1f);                   // マフラー・レンズのふち
                case "Aluminium": return MakeMaterial(Grey(0.75f), 0.6f, 1f);               // インタークーラー
                case "LightHousing": return MakeMaterial(Grey(0.2f), 0.65f, 0.8f);         // ライトの中の黒いケース
                case "Plate": return MakeMaterial(Grey(0.88f), 0.5f);                      // ナンバープレート（文字は無し）
                case "MirrorGlass": return MakeMaterial(Grey(0.8f), 0.97f, 1f);             // ドアミラーの鏡
                case "Lens": return MakeMaterial(Grey(0.95f), 0.95f, 0f, new Color(0.9f, 0.92f, 1f) * 0.8f);              // ヘッドライトの丸いレンズ（いつも少し光る）
                case "TaillightBar": return MakeMaterial(new Color(0.95f, 0.15f, 0.1f), 0.9f, 0f, new Color(1f, 0.08f, 0.04f) * 1.6f); // テールランプの中の光る帯
                case "Seat": return MakeMaterial(Grey(0.16f), 0.12f);                       // 座席の布（屋根の無い車。くぼみの Dark より少し明るく、つやは無し）
                default:
                    Debug.LogWarning($"[CarFactory] 3D モデルの材料「{name}」の色が決まっていないので、暗い灰色にした");
                    return MakeMaterial(Grey(0.1f), 0.4f);
            }
        }

        static Color Grey(float v) => new Color(v, v, v);

        static GameObject Box(Transform parent, string name, Vector3 localPosition, Vector3 size, Material material, int layer)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            StripCollider(go);
            go.name = name;
            go.layer = layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        /// <summary>前方を照らすスポットライト。少し下向きにして路面を照らす。</summary>
        static Light Headlight(Transform parent, string name, Vector3 localPosition)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            // 2026-12-08: 5° 下向き・強さ 25 では、照らすのが車のすぐ前（約 10m）だけで、後ろから追うカメラでは車に隠れて
            // 道がほとんど見えなかった（「全体的に夜が暗すぎる」）。2° 下向きにして、遠く（30〜40m）まで届く強さにした
            go.transform.localRotation = Quaternion.Euler(2f, 0f, 0f);
            var light = go.AddComponent<Light>();
            light.type = LightType.Spot;
            light.range = 150f;
            light.spotAngle = 60f;
            light.innerSpotAngle = 25f;
            light.intensity = 300f; // 光は距離の2乗で弱まるので、30m 先を照らすにはこのくらい必要
            light.color = new Color(1f, 0.96f, 0.86f);
            light.shadows = LightShadows.None; // 影を出すと重いので出さない
            light.enabled = false;
            return light;
        }

        // 見た目用の部品に当たり判定は要らないので外す
        static void StripCollider(GameObject go)
        {
            Collider c = go.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c);
        }

        /// <summary>URPの標準シェーダー（Lit）で単色のマテリアルを作る。</summary>
        public static Material MakeMaterial(Color color, float smoothness) => MakeMaterial(color, smoothness, 0f, Color.black);

        /// <summary>
        /// URP の Lit で、金属らしさ（metallic: 0〜1）と、自分で光る色（emission。黒なら光らない）も決めたマテリアルを作る。
        /// 光る材料は、URP のキーワード _EMISSION を入れ、「GI での光り方」を Baked にする（None だと URP が光りを消す。pitfalls.md）。
        /// </summary>
        public static Material MakeMaterial(Color color, float smoothness, float metallic, Color emission = default)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var material = new Material(shader) { color = color };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            if (emission.maxColorComponent > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }
            return material;
        }
    }
}
