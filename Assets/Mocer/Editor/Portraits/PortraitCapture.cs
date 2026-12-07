using System;
using System.Collections.Generic;
using System.IO;
using Mocer.Story;
using UniGLTF;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UniVRM10;

namespace Mocer.EditorTools
{
    /// <summary>
    /// 会話の絵を作る道具（メニュー: MOCER > 人物 > 会話の絵を作る）。
    /// ユーザーが VRoid Studio で作った人（VRM のファイル）を読み、胸から上を、表情ごとに撮って PNG にする。
    ///
    /// - VRM は、リポジトリの外の iCloud のフォルダから直接読む（Assets には入れない。公開しないため）。
    ///   場所: 環境変数 MOCER_VRM_DIR。無ければ ~/Library/Mobile Documents/com~apple~CloudDocs/model_vroid_studio/mocer
    ///   その中の &lt;人物の id&gt;/&lt;人物の id&gt;.vrm（例: nanase_akari/nanase_akari.vrm）
    /// - 撮った絵は Assets/Mocer/Private/Resources/Portraits/&lt;id&gt;_&lt;表情&gt;.png（git には入れない場所）。
    ///   ゲームは Resources から読み、絵が無ければ、いままでの仮の絵（影絵）を出す
    /// - ゲームを動かすときには VRM のしくみ（UniVRM）を使わない。絵を作るときだけ使う
    /// </summary>
    public static class PortraitCapture
    {
        public const string OutputFolder = "Assets/Mocer/Private/Resources/Portraits";

        // 絵の大きさ [画素]。会話の画面の人物の枠（基準の画面で 360×570）の 2 倍
        const int Width = 720, Height = 1140;

        /// <summary>撮る表情（ファイル名に使う名前と、VRM の表情）。</summary>
        static readonly (string name, ExpressionPreset? preset)[] Expressions =
        {
            ("neutral", null),
            ("happy", ExpressionPreset.happy),
            ("angry", ExpressionPreset.angry),
            ("sad", ExpressionPreset.sad),
            ("surprised", ExpressionPreset.surprised),
            ("relaxed", ExpressionPreset.relaxed),
        };

        public static string VrmFolder
        {
            get
            {
                string env = System.Environment.GetEnvironmentVariable("MOCER_VRM_DIR");
                if (!string.IsNullOrEmpty(env)) return env;
                string home = System.Environment.GetFolderPath(System.Environment.SpecialFolder.Personal);
                return Path.Combine(home, "Library/Mobile Documents/com~apple~CloudDocs/model_vroid_studio/mocer");
            }
        }

        [MenuItem("MOCER/人物/会話の絵を作る")]
        public static void CaptureAll()
        {
            if (!Directory.Exists(VrmFolder))
            {
                Debug.LogError($"[Portrait] VRM のフォルダがありません: {VrmFolder}");
                return;
            }
            // 今のシーンを閉じてよいか（エディタで開いているときだけ聞く）
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Directory.CreateDirectory(OutputFolder);
            int count = 0;
            // 輪郭の線を描く手順を、いまの描き方の設定に一時的に足す（撮り終えたら外す。設定のファイルは保存しない）
            ScriptableRendererData rendererData = CurrentRendererData();
            var outline = ScriptableObject.CreateInstance<PortraitOutlineFeature>();
            outline.name = "MOCER Portrait Outline";
            if (rendererData != null)
            {
                rendererData.rendererFeatures.Add(outline);
                rendererData.SetDirty();
            }
            else Debug.LogWarning("[Portrait] 描き方（URP）の設定が見つからないので、輪郭の線なしで撮る");
            try
            {
                foreach (string id in StoryStyle.PortraitIds)
                {
                    string path = Path.Combine(VrmFolder, id, id + ".vrm");
                    if (!File.Exists(path))
                    {
                        Debug.Log($"[Portrait] {id}: VRM がまだ無いので飛ばす（{id}/{id}.vrm）");
                        continue;
                    }
                    count += CaptureOne(id, path);
                }
            }
            finally
            {
                if (rendererData != null)
                {
                    rendererData.rendererFeatures.Remove(outline);
                    rendererData.SetDirty();
                }
                UnityEngine.Object.DestroyImmediate(outline);
            }
            AssetDatabase.Refresh();
            ImportAsSprites();
            Debug.Log($"[Portrait] 会話の絵を {count} 枚作りました: {OutputFolder}");
        }

        /// <summary>1 人を読み、表情ごとに撮る。撮った枚数を返す。</summary>
        static int CaptureOne(string id, string path)
        {
            Vrm10Instance vrm = Vrm10.LoadPathAsync(path,
                canLoadVrm0X: true,
                controlRigGenerationOption: ControlRigGenerationOption.None, // 腕の骨を直接動かすので、骨を動かすしくみは作らない
                showMeshes: true,
                awaitCaller: new ImmediateCaller(),
                materialGenerator: new UrpVrm10MaterialDescriptorGenerator()).Result;
            if (vrm == null)
            {
                Debug.LogError($"[Portrait] {id}: 読めませんでした");
                return 0;
            }
            GameObject root = vrm.gameObject;
            try
            {
                Animator animator = root.GetComponent<Animator>();
                LowerArms(animator);

                // 頭の位置から、撮る範囲を決める（頭の上の少し上から、胸の下まで）
                Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
                float top = head.position.y + 0.26f;
                const float span = 0.82f;            // 撮る高さ [m]
                Vector3 center = new Vector3(0f, top - span / 2f, 0f);

                // 光: 正面の左上から。影の色は VRoid の材料（MToon）が決めるので、光は白で 1 つ
                var lightGo = new GameObject("PortraitLight");
                Light light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 0.9f;
                light.color = Color.white;
                lightGo.transform.rotation = Quaternion.Euler(25f, 160f, 0f);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.32f, 0.32f, 0.34f);

                // カメラ: 正面から少し右へ回る（人物の顔が、画面の左＝会話の箱の真ん中の方を向く）。遠近の少ない長いレンズ
                var camGo = new GameObject("PortraitCamera");
                Camera cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f); // 背景は透明
                cam.allowHDR = false;
                cam.allowMSAA = true;
                cam.fieldOfView = 12f;
                cam.nearClipPlane = 0.5f;
                cam.farClipPlane = 50f;
                float distance = span / 2f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                Quaternion yaw = Quaternion.Euler(0f, -18f, 0f);
                camGo.transform.position = center + yaw * new Vector3(0f, 0f, distance);
                camGo.transform.LookAt(center);

                // 目はカメラを見る
                vrm.LookAtTargetType = VRM10ObjectLookAt.LookAtTargetTypes.SpecifiedTransform;
                vrm.LookAtTarget = camGo.transform;

                if (System.Environment.GetEnvironmentVariable("MOCER_PORTRAIT_DEBUG") == "1")
                {
                    cam.backgroundColor = new Color(0.3f, 0.3f, 0.3f, 1f);
                    var b = new Bounds(root.transform.position, Vector3.zero);
                    int rc = 0;
                    foreach (Renderer r in root.GetComponentsInChildren<Renderer>()) { b.Encapsulate(r.bounds); rc++; }
                    Debug.Log($"[Portrait] {id}: 頭 {head.position} 形の数 {rc} 範囲 {b.min}〜{b.max} カメラ {camGo.transform.position}");
                }
                var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                int n = 0;
                foreach (var (name, preset) in Expressions)
                {
                    // ほかの表情を消してから、この表情だけを入れる
                    foreach (var (_, other) in Expressions)
                        if (other.HasValue) vrm.Runtime.Expression.SetWeight(ExpressionKey.CreateFromPreset(other.Value), 0f);
                    if (preset.HasValue) vrm.Runtime.Expression.SetWeight(ExpressionKey.CreateFromPreset(preset.Value), 1f);
                    vrm.Runtime.Process();
                    if (System.Environment.GetEnvironmentVariable("MOCER_PORTRAIT_DEBUG") == "1")
                    {
                        var sb = new System.Text.StringBuilder();
                        foreach (var kv in vrm.Runtime.Expression.ActualWeights) if (kv.Value > 0f) sb.Append($" {kv.Key}={kv.Value:0.0}");
                        foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>())
                            for (int k = 0; k < smr.sharedMesh.blendShapeCount; k++)
                                if (smr.GetBlendShapeWeight(k) > 0f) sb.Append($" [{smr.name}:{smr.sharedMesh.GetBlendShapeName(k)}={smr.GetBlendShapeWeight(k):0}]");
                        Debug.Log($"[Portrait] {id} {name}:{sb}");
                    }
                    // エディタでは、表情（顔の形の変化）を変えても、描くときに形が作り直されないことがある
                    // （腕の向きは変わるのに、表情は 6 枚とも同じになった）。そこで、いまの形を固まった形に写して描く
                    List<GameObject> baked = Bake(root);
                    // はじめの数回は照明の準備が終わっておらず白くなることがあるので、何回か描いてから保存する
                    for (int i = 0; i < 3; i++) cam.Render();
                    Unbake(root, baked);
                    RenderTexture.active = rt;
                    var image = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
                    image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                    image.Apply();
                    RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(OutputFolder, $"{id}_{name}.png"), image.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(image);
                    n++;
                }
                cam.targetTexture = null;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(camGo);
                UnityEngine.Object.DestroyImmediate(lightGo);
                Debug.Log($"[Portrait] {id}: {n} 枚");
                return n;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>いま使っている描き方（URP）の、描く手順の設定。</summary>
        static ScriptableRendererData CurrentRendererData()
        {
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp && urp.rendererDataList.Length > 0)
                return urp.rendererDataList[0];
            return null;
        }

        /// <summary>動く形（SkinnedMeshRenderer）を、いまの形のまま固まった形に写し、元の形を隠す。</summary>
        static List<GameObject> Bake(GameObject root)
        {
            var list = new List<GameObject>();
            foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!smr.enabled) continue;
                var mesh = new Mesh();
                smr.BakeMesh(mesh, true); // 形は smr の位置・向き・大きさから見た座標になる
                var go = new GameObject(smr.name + "_Baked");
                go.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
                smr.enabled = false;
                list.Add(go);
            }
            return list;
        }

        static void Unbake(GameObject root, List<GameObject> baked)
        {
            foreach (GameObject go in baked)
            {
                UnityEngine.Object.DestroyImmediate(go.GetComponent<MeshFilter>().sharedMesh);
                UnityEngine.Object.DestroyImmediate(go);
            }
            foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.enabled = true;
        }

        /// <summary>
        /// VRoid の人は、腕を横に広げた形（T の字）で出てくる。胸から上を撮ると腕が横に伸びて見えるので、腕を下ろす。
        /// 二の腕の向き（肩から肘）を、ほぼ真下（少し外・少し前）へ回す。
        /// </summary>
        static void LowerArms(Animator animator)
        {
            foreach (var (upper, lower, side) in new[] {
                (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, -1f),
                (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 1f) })
            {
                Transform u = animator.GetBoneTransform(upper), l = animator.GetBoneTransform(lower);
                if (u == null || l == null) continue;
                // 人は +Z を向いている。右手は +X、左手は -X 側
                Vector3 now = (l.position - u.position).normalized;
                Vector3 want = new Vector3(side * 0.22f, -1f, 0.05f).normalized;
                u.rotation = Quaternion.FromToRotation(now, want) * u.rotation;
            }
        }

        /// <summary>撮った PNG を読み込み直す（UI の絵（Sprite）にする設定は PortraitImportRule）。</summary>
        static void ImportAsSprites()
        {
            foreach (string file in Directory.GetFiles(OutputFolder, "*.png"))
                AssetDatabase.ImportAsset(file.Replace('\\', '/'), ImportAssetOptions.ForceUpdate);
        }

        /// <summary>コマンドラインから動かす用（-executeMethod Mocer.EditorTools.PortraitCapture.CaptureFromCommandLine）。</summary>
        public static void CaptureFromCommandLine() => CaptureAll();
    }
}
