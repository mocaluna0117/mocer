using System.Collections.Generic;
using Mocer.Cameras;
using Mocer.Controls;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Mocer.Core
{
    /// <summary>
    /// 画面の仕上げ（2026-12-07）。ユーザー: 「全体的に車ののっぺり感がある気がします。もっとくっきりとスタイリッシュな感じにすることってできませんか？」
    ///
    /// 3D モデルの形は変えずに、描き方だけを良くする（どのシーンにも効くので、シーンを作り直さなくてよい）:
    /// 1. <b>後処理（ポストプロセス）</b>: 画面を描いたあとに、写真の仕上げのような処理をかける。
    ///    明るすぎる所を白く飛ばさずにまとめる（トーンマッピング）・明暗を少し強く（コントラスト）・
    ///    明るいライトのまわりを少しにじませる（ブルーム）・画面の四隅を少し暗く（ビネット）
    /// 2. <b>車に周りの景色を映す</b>: プレイヤーの車についていく「反射プローブ」（その場で周りを 6 方向から撮った画像）。
    ///    いままでは空の色しか映らず、車の横も上も同じような色で、形が見えにくかった。
    ///    道・壁・木・トンネルの照明が映るので、横の面に地平線の筋が入り、面の向きの違いがはっきりする。車そのものは映さない
    /// 3. ふちのギザギザ取りは、URP の設定（Assets/Settings/PC_RPAsset の MSAA 4x）でしている
    ///
    /// 後処理は URP の「カメラの Post Processing」を入にしたときだけ効くので、どのカメラも描く前に入にする
    /// （シーンのカメラも、テストが作るカメラも）。
    /// </summary>
    public static class GameLook
    {
        /// <summary>後処理を使うか（テストで、前と比べるときに切る）。</summary>
        public static bool PostProcessing = true;

        /// <summary>
        /// 車に景色を映す反射プローブを使うか。画面を出さない起動（テスト・自動確認）では、計算を軽くするために使わない
        /// （見た目を撮るテストだけ、入にする）。
        /// </summary>
        public static bool Reflections = true;

        /// <summary>反射プローブが、いま撮っている場所の車（テストで確かめる用）。</summary>
        public static Transform ReflectionTarget => host != null ? host.Target : null;

        /// <summary>車の反射プローブ（無ければ null）。</summary>
        public static ReflectionProbe Probe => host != null ? host.Probe : null;

        static Volume volume;
        static CarReflectionHost host;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            volume = null;
            host = null;
            PostProcessing = true;
            Reflections = !Application.isBatchMode;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            RenderPipelineManager.beginContextRendering -= OnBeginContextRendering;
            RenderPipelineManager.beginContextRendering += OnBeginContextRendering;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            // その場で撮る反射プローブは、品質の設定（Project Settings > Quality の Realtime Reflection Probes）で切になっていると
            // 何も撮らない。設定のファイルはエディタが開いていると上書きされることがあるので、ここで入にする
            QualitySettings.realtimeReflectionProbes = true;
            EnsureObjects();
            ApplyToCameras(Object.FindObjectsByType<Camera>(FindObjectsSortMode.None));
        }

        /// <summary>
        /// シーンを読み込んだら、そのシーンのカメラにも後処理を入にしておく
        /// （画面を出さない起動では、カメラが画面に描かれないので、描く前のしくみだけでは入にならない）。
        /// </summary>
        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ApplyToCameras(Object.FindObjectsByType<Camera>(FindObjectsSortMode.None));
        }

        /// <summary>後処理の入れ物と、反射プローブを作る（シーンを替えても残る）。</summary>
        static void EnsureObjects()
        {
            if (volume == null)
            {
                var go = new GameObject("GameLook_後処理");
                Object.DontDestroyOnLoad(go);
                volume = go.AddComponent<Volume>();
                volume.isGlobal = true;   // 場所に関係なく、画面全体に効く
                volume.priority = 1f;
                volume.sharedProfile = CreateProfile();
            }
            if (host == null)
            {
                var go = new GameObject("GameLook_車の映り込み");
                Object.DontDestroyOnLoad(go);
                host = go.AddComponent<CarReflectionHost>();
            }
        }

        /// <summary>
        /// 後処理の中身。値は、峠の昼・夜で前と後を撮り比べて決めた（2026-12-07）。
        /// （ブルームは「高品質」を使わない。アプリにするとき、URP は使っていない形の後処理を取り除くため。
        /// プロジェクトの設定 Assets/Settings/DefaultVolumeProfile にある形だけを使う）
        /// </summary>
        static VolumeProfile CreateProfile()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "GameLook";

            // 明るすぎる所（空・ライト）を白く飛ばさずにまとめる。ACES は映画の仕上げに近く、色が深く、明暗がはっきりする
            // （Neutral とも撮り比べた。Neutral は少し白っぽく、車の形が ACES ほどはっきりしなかった）
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.value = TonemappingMode.ACES;

            // 明暗を少し強く、色を少しだけ濃く（明るさは少し上げて、トーンマッピングで暗くなるぶんを戻す）
            var color = profile.Add<ColorAdjustments>(true);
            color.postExposure.value = 0.15f;
            color.contrast.value = 8f;
            color.saturation.value = 6f;

            // テールランプ・ヘッドライトなど、とても明るい所だけが少しにじむ
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.value = 1.0f;
            bloom.intensity.value = 0.3f;
            bloom.scatter.value = 0.65f;
            bloom.highQualityFiltering.value = false;

            // 画面の四隅を少しだけ暗くして、真ん中（車）に目が行くように
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.value = 0.18f;
            vignette.smoothness.value = 0.45f;
            return profile;
        }

        /// <summary>どのカメラも、描く前に後処理を入にする（ゲームのカメラだけ。反射プローブやエディタの画面は別）。</summary>
        static void OnBeginContextRendering(ScriptableRenderContext context, List<Camera> cameras)
        {
            ApplyToCameras(cameras);
        }

        static void ApplyToCameras(IEnumerable<Camera> cameras)
        {
            if (volume != null) volume.enabled = PostProcessing;
            foreach (Camera cam in cameras)
            {
                if (cam == null || cam.cameraType != CameraType.Game) continue;
                var data = cam.GetUniversalAdditionalCameraData();
                if (data != null && data.renderPostProcessing != PostProcessing) data.renderPostProcessing = PostProcessing;
            }
        }

        /// <summary>後処理の入・切を変えたあと、いまあるカメラにすぐ反映する（テスト用）。</summary>
        public static void Refresh()
        {
            ApplyToCameras(Object.FindObjectsByType<Camera>(FindObjectsSortMode.None));
        }
    }

    /// <summary>
    /// プレイヤーの車についていき、まわりの景色を撮り続ける反射プローブ（GameLook が作る）。
    /// 1 フレームに 1 方向ずつ撮る（6 方向で 1 枚。重くならないように）。車（Vehicle のレイヤー）は撮らない。
    /// 映るのは、プローブの箱（車のまわり 30m）の中の物だけ。
    /// </summary>
    public class CarReflectionHost : MonoBehaviour
    {
        public Transform Target { get; private set; }
        public ReflectionProbe Probe { get; private set; }

        int renderId = -1;
        float nextSearch;

        void Awake()
        {
            Probe = gameObject.AddComponent<ReflectionProbe>();
            Probe.mode = ReflectionProbeMode.Realtime;
            Probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            Probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            Probe.resolution = 128;
            Probe.hdr = true;
            Probe.size = new Vector3(30f, 16f, 30f);
            Probe.boxProjection = false;
            Probe.importance = 10;       // 空の映り込み（シーンの標準）より優先する
            Probe.nearClipPlane = 0.3f;
            Probe.farClipPlane = 350f;
            Probe.shadowDistance = 0f;   // 映り込みには影を描かない（軽くするため）
            int vehicle = LayerMask.NameToLayer(CarFactory.VehicleLayerName);
            int ui = LayerMask.NameToLayer("UI");
            int mask = ~0;
            if (vehicle >= 0) mask &= ~(1 << vehicle);
            if (ui >= 0) mask &= ~(1 << ui);
            Probe.cullingMask = mask;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void OnDestroy() { SceneManager.sceneLoaded -= OnSceneLoaded; }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode) { Target = null; nextSearch = 0f; }

        void LateUpdate()
        {
            bool on = GameLook.Reflections;
            if (Probe.enabled != on) Probe.enabled = on;
            if (!on) return;
            if (Target == null)
            {
                // 車の無い場面（会話など）で毎フレーム探さないように、0.5 秒ごとに探す
                if (Time.unscaledTime < nextSearch) return;
                nextSearch = Time.unscaledTime + 0.5f;
                Target = FindTarget();
                if (Target == null) return;
            }
            transform.position = Target.position + Vector3.up * 0.9f; // 車の真ん中くらいの高さから撮る
            if (renderId < 0 || Probe.IsFinishedRendering(renderId)) renderId = Probe.RenderProbe();
        }

        /// <summary>映す車: 追いかけるカメラの車 → プレイヤーの車 → シーンにある車（ガレージ・タイトルの飾り）。</summary>
        static Transform FindTarget()
        {
            var chase = Object.FindAnyObjectByType<ChaseCamera>();
            if (chase != null && chase.target != null) return chase.target.transform;
            var player = Object.FindAnyObjectByType<PlayerDriverInput>();
            if (player != null) return player.transform;
            var any = Object.FindAnyObjectByType<VehicleController>();
            return any != null ? any.transform : null;
        }
    }
}
