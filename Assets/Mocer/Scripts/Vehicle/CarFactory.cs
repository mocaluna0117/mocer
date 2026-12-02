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
    /// いまは箱と円柱を組み合わせた「仮ボディ」。後で3Dモデルに差し替える（M9）。
    /// エディタのシーン作成メニューと、自動テストの両方から使う。
    /// </summary>
    public static class CarFactory
    {
        public const string VehicleLayerName = "Vehicle";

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
            foreach (string name in new[] { "Visual", "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" })
            {
                Transform old = root.Find(name);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }
            BuildVisuals(root, vehicle.spec, vehicle, new CarVisualMaterials(), layer, look ?? new CarLook());
        }

        /// <summary>この車に見た目（ボディの箱）が付いているか（テスト用の車には付いていない）。</summary>
        public static bool HasVisuals(VehicleController vehicle) => vehicle.transform.Find("Visual") != null;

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
                if (m.body == null) m.body = MakeMaterial(look.paint, 0.78f);
                if (m.rim == null) m.rim = MakeMaterial(look.rim, 0.8f);
            }
            m.body = m.body != null ? m.body : MakeMaterial(new Color(0.80f, 0.08f, 0.10f), 0.75f);
            m.glass = m.glass != null ? m.glass : MakeMaterial(new Color(0.05f, 0.07f, 0.09f), 0.9f);
            m.tire = m.tire != null ? m.tire : MakeMaterial(new Color(0.03f, 0.03f, 0.03f), 0.2f);
            m.rim = m.rim != null ? m.rim : MakeMaterial(new Color(0.75f, 0.75f, 0.78f), 0.8f);
            m.headlight = m.headlight != null ? m.headlight : MakeMaterial(new Color(1f, 0.97f, 0.85f), 0.9f);
            m.taillight = m.taillight != null ? m.taillight : MakeMaterial(new Color(0.9f, 0.05f, 0.05f), 0.6f);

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
            go.transform.localRotation = Quaternion.Euler(5f, 0f, 0f);
            var light = go.AddComponent<Light>();
            light.type = LightType.Spot;
            light.range = 70f;
            light.spotAngle = 70f;
            light.innerSpotAngle = 35f;
            light.intensity = 25f; // 光は距離の2乗で弱まるので、20m先を照らすにはこのくらい必要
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
        public static Material MakeMaterial(Color color, float smoothness)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var material = new Material(shader) { color = color };
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            return material;
        }
    }
}
