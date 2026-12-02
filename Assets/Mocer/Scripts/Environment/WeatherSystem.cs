using System.Collections.Generic;
using Mocer.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Mocer.Environment
{
    /// <summary>
    /// 天候をシーンに反映する。シーンに1つ置く。
    ///
    ///  ・天気の移り変わりと路面の水を計算する（WeatherSimulation）
    ///  ・その結果を、すべての車へ渡す（路面の濡れ・水の深さ・気温）
    ///  ・見た目を変える（太陽と空、霧、雨粒、水しぶき、濡れた路面、ヘッドライト）
    ///
    /// テスト走行用に、キーで天気を切り替えられる:
    ///   3=晴れ 4=曇り 5=小雨 6=大雨 7=霧 8=夜 9=変化する天気 / ゲームパッドは十字キー下で順に切り替え
    ///   同じ数字をもう一度押すと、路面もすぐその天気の状態になる（濡れるのを待たずに試せる）
    /// </summary>
    [DefaultExecutionOrder(-20)] // 車の物理より先に動いて、同じステップのうちに路面の状態を渡す
    public class WeatherSystem : MonoBehaviour
    {
        [Header("天気の種類（数値はここで変えられる）")]
        public List<WeatherSettings> presets = WeatherPresets.CreateDefaults();

        [Header("変化する天気のパターン")]
        public List<WeatherScheduleStep> changingPattern = WeatherPresets.CreateChangingPattern();

        [Header("路面の水")]
        public TrackWaterParams water = new TrackWaterParams();

        [Header("開始時")]
        [Tooltip("最初の天気（上の一覧の番号。0から数える）")]
        public int startPreset = WeatherPresets.Sunny;

        [Tooltip("最初から「変化する天気」のパターンで始める")]
        public bool startWithChangingPattern;

        [Header("テスト走行用の操作")]
        [Tooltip("キー（3〜9）やゲームパッド（十字キー下）で天気を切り替えられるようにする")]
        public bool allowKeyControl = true;

        [Tooltip("キーで切り替えたとき、空や雨が移り変わるのにかける時間 [秒]")]
        public float switchTransitionSeconds = 6f;

        [Header("見た目（空欄なら自動で探す・作る）")]
        [Tooltip("太陽（と夜は月）の役をするライト")]
        public Light sun;

        [Tooltip("雨粒を降らせる基準になるカメラ")]
        public Camera viewCamera;

        [Tooltip("雨で濡れて暗く・つややかになる見た目（路面や白線）")]
        public List<Renderer> wetRenderers = new List<Renderer>();

        public Material rainMaterial;
        public Material sprayMaterial;

        [Tooltip("雨粒の最大数。多いほどリアルだが重い")]
        public int maxRainDrops = 5000;

        [Tooltip("コース（トンネルの中では雨を降らせないために使う。無くてもよい）")]
        public Mocer.Tracks.TrackRuntime track;

        /// <summary>天気の計算（いまの天気・路面の水）。</summary>
        public WeatherSimulation Simulation { get; private set; }

        /// <summary>いまの天気。</summary>
        public WeatherSettings Current => Simulation.Current;

        /// <summary>いまの路面の水の状態。</summary>
        public TrackWaterState Surface => Simulation.Surface;

        /// <summary>カメラがトンネルの中にいて、雨を降らせていないか。</summary>
        public bool Sheltered => sheltered;

        // ---- 見た目用 ----
        Material skyMaterial;
        ParticleSystem rain;
        Vector3 lastCameraPosition;
        float cameraTrackDistance = -1f; // カメラがコースのどこにいるか（探す範囲の目安）
        bool sheltered;                   // カメラがトンネルの中にいる
        readonly Dictionary<VehicleController, ParticleSystem> sprays = new Dictionary<VehicleController, ParticleSystem>();
        readonly List<Color> wetBaseColors = new List<Color>();
        readonly List<float> wetBaseSmoothness = new List<float>();
        MaterialPropertyBlock block;
        Texture2D softDot;
        readonly List<Material> createdMaterials = new List<Material>(); // 実行時に作ったもの（終了時に片付ける）

        void Awake()
        {
            Simulation = new WeatherSimulation(presets, changingPattern, water);
            if (startWithChangingPattern) Simulation.StartPattern();
            else Simulation.SetWeatherInstant(startPreset, true);
        }

        void Start()
        {
            if (sun == null)
            {
                foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional) { sun = l; break; }
            }
            if (viewCamera == null) viewCamera = Camera.main;

            if (wetRenderers.Count == 0)
            {
                foreach (TrackSurface surface in FindObjectsByType<TrackSurface>(FindObjectsSortMode.None))
                {
                    Renderer r = surface.GetComponent<Renderer>();
                    if (r != null) wetRenderers.Add(r);
                }
            }

            block = new MaterialPropertyBlock();
            foreach (Renderer r in wetRenderers)
            {
                Material m = r != null ? r.sharedMaterial : null;
                wetBaseColors.Add(m != null && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white);
                wetBaseSmoothness.Add(m != null && m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : 0.2f);
            }

            // 空のマテリアルは、元のアセットを書き換えないよう複製して使う
            if (RenderSettings.skybox != null)
            {
                skyMaterial = new Material(RenderSettings.skybox);
                RenderSettings.skybox = skyMaterial;
            }

            if (rainMaterial == null || sprayMaterial == null) softDot = EffectMaterials.CreateSoftDotTexture();
            if (rainMaterial == null)
            {
                rainMaterial = EffectMaterials.CreateParticleMaterial("RainDrop", new Color(0.78f, 0.82f, 0.9f, 0.5f), softDot);
                createdMaterials.Add(rainMaterial);
            }
            if (sprayMaterial == null)
            {
                sprayMaterial = EffectMaterials.CreateParticleMaterial("Spray", new Color(0.9f, 0.92f, 0.95f, 0.35f), softDot);
                createdMaterials.Add(sprayMaterial);
            }
            rain = CreateRain();
            if (viewCamera != null) lastCameraPosition = viewCamera.transform.position;

            PushToVehicles();
            UpdateVisuals(0f);
        }

        // ---- 天気の切り替え ----------------------------------------------------

        /// <summary>天気を切り替える。instant なら路面もすぐその天気の状態にする。</summary>
        public void SetWeather(int index, bool instant)
        {
            Simulation.StopPattern();
            if (instant) Simulation.SetWeatherInstant(index, true);
            else Simulation.SetWeather(index, switchTransitionSeconds);
        }

        /// <summary>「変化する天気」のパターンを最初から始める。</summary>
        public void StartChangingPattern()
        {
            Simulation.StartPattern();
        }

        void Update()
        {
            if (allowKeyControl && !Mocer.Core.GamePause.InputBlocked) HandleInput();
        }

        void HandleInput()
        {
            Keyboard keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.digit3Key.wasPressedThisFrame) PressWeatherKey(WeatherPresets.Sunny);
                if (keys.digit4Key.wasPressedThisFrame) PressWeatherKey(WeatherPresets.Cloudy);
                if (keys.digit5Key.wasPressedThisFrame) PressWeatherKey(WeatherPresets.LightRain);
                if (keys.digit6Key.wasPressedThisFrame) PressWeatherKey(WeatherPresets.HeavyRain);
                if (keys.digit7Key.wasPressedThisFrame) PressWeatherKey(WeatherPresets.Fog);
                if (keys.digit8Key.wasPressedThisFrame) PressWeatherKey(WeatherPresets.Night);
                if (keys.digit9Key.wasPressedThisFrame) StartChangingPattern();
            }

            Gamepad pad = Gamepad.current;
            if (pad != null && pad.dpad.down.wasPressedThisFrame)
            {
                // 晴れ → 曇り → … → 夜 → 変化する天気 → 晴れ の順に切り替える
                if (Simulation.PatternRunning) SetWeather(0, false);
                else if (Simulation.TargetIndex >= presets.Count - 1) StartChangingPattern();
                else SetWeather(Simulation.TargetIndex + 1, false);
            }
        }

        /// <summary>
        /// 天気のキーが押されたとき: 1回目は少しずつ移り変わり、同じキーをもう一度押すと路面もすぐその状態にする。
        /// </summary>
        void PressWeatherKey(int index)
        {
            bool again = !Simulation.PatternRunning && Simulation.TargetIndex == index;
            SetWeather(index, again);
        }

        // ---- 物理 ---------------------------------------------------------------

        void FixedUpdate()
        {
            Simulation.Step(Time.fixedDeltaTime);
            PushToVehicles();
        }

        /// <summary>路面の濡れ・水の深さ・気温を、すべての車へ渡す。</summary>
        void PushToVehicles()
        {
            foreach (VehicleController v in VehicleController.All)
            {
                v.trackWetness = Simulation.Surface.wetness;
                v.waterDepthMm = Simulation.Surface.waterDepthMm;
                v.ambientTemperature = Simulation.Current.ambientTemperature;
            }
        }

        // ---- 見た目 -------------------------------------------------------------

        void LateUpdate()
        {
            UpdateVisuals(Time.deltaTime);
        }

        /// <summary>空・光・霧・雨・路面・ヘッドライト・水しぶきを、いまの天気に合わせる。</summary>
        public void UpdateVisuals(float dt)
        {
            WeatherSettings w = Simulation.Current;
            float hour = w.timeOfDay;
            float day = WeatherSimulation.Daylight(hour);
            float cloud = Mathf.Clamp01(w.cloudCover);

            UpdateSunAndSky(w, hour, day, cloud);
            UpdateFog(w, day, cloud);
            UpdateRain(w, dt);
            UpdateWetRoad();
            UpdateVehicles(w, day);
        }

        void UpdateSunAndSky(WeatherSettings w, float hour, float day, float cloud)
        {
            float elevation = WeatherSimulation.SunElevationDeg(hour);

            if (sun != null)
            {
                // 昼は太陽、夜は月の位置から照らす。方角は時刻とともに東から西へ回る
                float azimuth = -35f + (hour - 12f) * 12f;
                Quaternion sunRotation = Quaternion.Euler(Mathf.Max(elevation, 2f), azimuth, 0f);
                Quaternion moonRotation = Quaternion.Euler(38f, azimuth + 180f, 0f);
                sun.transform.rotation = Quaternion.Slerp(moonRotation, sunRotation, day);

                // 太陽が低いと赤っぽく、雲が多いと弱く白っぽくなる
                Color lowSun = new Color(1f, 0.58f, 0.32f), highSun = new Color(1f, 0.96f, 0.88f);
                Color sunColor = Color.Lerp(lowSun, highSun, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 25f, elevation)));
                sunColor = Color.Lerp(sunColor, new Color(0.85f, 0.88f, 0.92f), cloud * 0.7f);
                Color moonColor = new Color(0.55f, 0.65f, 0.9f);
                float sunIntensity = 1.3f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-2f, 12f, elevation)) * (1f - 0.75f * cloud);
                float moonIntensity = 0.12f * (1f - 0.8f * cloud);
                sun.color = Color.Lerp(moonColor, sunColor, day);
                sun.intensity = Mathf.Lerp(moonIntensity, sunIntensity, day);
                sun.shadowStrength = Mathf.Lerp(1f, 0.25f, cloud) * Mathf.Lerp(0.5f, 1f, day);
            }

            // 周りからの光（空・地平線・地面の3色）。曇りは灰色に、夜は暗い紺色に
            Color skyClear = new Color(0.52f, 0.6f, 0.74f), skyOvercast = new Color(0.43f, 0.45f, 0.48f), skyNight = new Color(0.035f, 0.04f, 0.065f);
            Color sky = Color.Lerp(skyNight, Color.Lerp(skyClear, skyOvercast, cloud), day) * (1f - 0.25f * w.rain);
            Color equator = sky * 0.82f;
            Color ground = sky * 0.45f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = ground;
            var probe = new SphericalHarmonicsL2();
            probe.AddAmbientLight(equator);
            probe.AddDirectionalLight(Vector3.up, (sky - equator) * 1.5f, 1f);
            probe.AddDirectionalLight(Vector3.down, (ground - equator) * 1.5f, 1f);
            RenderSettings.ambientProbe = probe;

            // 濡れた路面に映り込む空の明るさ（夜に昼の空が映らないようにする）
            RenderSettings.reflectionIntensity = Mathf.Lerp(0.08f, 1f, day) * (1f - 0.45f * cloud);

            // 空の見た目（Unity標準の空のシェーダーの設定を変える）
            if (skyMaterial != null)
            {
                SetIfExists(skyMaterial, "_Exposure", Mathf.Lerp(0.04f, 1.25f, day) * (1f - 0.5f * cloud));
                SetColorIfExists(skyMaterial, "_SkyTint", Color.Lerp(new Color(0.5f, 0.5f, 0.5f), new Color(0.32f, 0.33f, 0.35f), cloud));
                SetIfExists(skyMaterial, "_AtmosphereThickness", 1f); // 厚くすると夕焼けのように赤くなるので変えない
                SetIfExists(skyMaterial, "_SunSize", Mathf.Lerp(0.04f, 0f, cloud));
                SetColorIfExists(skyMaterial, "_GroundColor", Color.Lerp(new Color(0.06f, 0.06f, 0.08f), new Color(0.37f, 0.35f, 0.34f), day));
            }
        }

        void UpdateFog(WeatherSettings w, float day, float cloud)
        {
            Color fogDay = Color.Lerp(new Color(0.72f, 0.78f, 0.86f), new Color(0.56f, 0.58f, 0.61f), cloud);
            Color fogColor = Color.Lerp(new Color(0.02f, 0.025f, 0.035f), fogDay, day);
            RenderSettings.fog = w.fogDensity > 0.0001f;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = w.fogDensity;
            RenderSettings.fogColor = fogColor;

            // 空には霧がかからない。また標準の空は灰色の曇り空を表現できない。
            // そこで、霧が濃いときや、どんよりした曇りのときは、背景（空）を霧と同じ灰色で塗る
            if (viewCamera != null)
            {
                bool grey = w.fogDensity > 0.015f || cloud >= 0.7f;
                viewCamera.clearFlags = grey ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox;
                viewCamera.backgroundColor = fogColor;
            }
        }

        ParticleSystem CreateRain()
        {
            var go = new GameObject("Rain");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.startLifetime = 1.4f;
            main.startSpeed = 0f;
            main.startSize = 0.03f;
            main.maxParticles = maxRainDrops;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = Color.white;
            main.playOnAwake = false;

            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(1.2f);
            velocity.y = new ParticleSystem.MinMaxCurve(-14f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f);

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(40f, 0.5f, 40f);

            var emission = ps.emission;
            emission.rateOverTime = 0f;

            // 雨粒は落ちる方向に引き伸ばした線として描く
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.035f;
            renderer.lengthScale = 1f;
            renderer.sharedMaterial = rainMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            ps.Play();
            return ps;
        }

        void UpdateRain(WeatherSettings w, float dt)
        {
            if (rain == null) return;
            // トンネルの中では降らせない（入ったときに、降っている途中の雨粒も消す）
            bool nowSheltered = CameraInTunnel();
            if (nowSheltered && !sheltered) rain.Clear();
            sheltered = nowSheltered;
            var emission = rain.emission;
            emission.rateOverTime = sheltered ? 0f : w.rain * maxRainDrops / 1.4f; // 寿命1.4秒で最大数になる量

            if (viewCamera != null)
            {
                // 雨粒が落ちてくるまでにカメラが進む分だけ先回りして、カメラの上から降らせる
                Vector3 position = viewCamera.transform.position;
                Vector3 cameraVelocity = dt > 0f ? (position - lastCameraPosition) / dt : Vector3.zero;
                cameraVelocity.y = 0f;
                if (cameraVelocity.magnitude > 80f) cameraVelocity = Vector3.zero; // リセットで飛んだときは無視
                lastCameraPosition = position;
                rain.transform.position = position + cameraVelocity * 0.7f + Vector3.up * 12f;
            }
        }

        /// <summary>カメラが、トンネルの入口から少し入った所より奥にいるか。</summary>
        bool CameraInTunnel()
        {
            if (track == null || viewCamera == null || track.definition == null) return false;
            if (!track.definition.HasFeature(Mocer.Tracks.TrackFeatureKind.Tunnel)) return false; // トンネルが無いコース
            Mocer.Tracks.TrackPath path = track.Path;
            if (path == null) return false;
            Vector3 position = viewCamera.transform.position;
            // 前の場所の近くだけ探す（毎フレーム全体を探すと重い）。わからないときは全体から探す
            Mocer.Tracks.TrackProjection p = cameraTrackDistance < 0f
                ? path.ProjectGlobal(position)
                : path.Project(position, cameraTrackDistance, 60f);
            if (p.sqrDistance > 400f) p = path.ProjectGlobal(position); // リセットなどで遠くへ飛んだ
            cameraTrackDistance = p.distance;
            const float inside = 6f; // 入口からこれだけ入ったら「中」
            return track.definition.InFeature(Mocer.Tracks.TrackFeatureKind.Tunnel, p.distance, -inside)
                   && Mathf.Abs(p.lateral) < track.definition.WallDistance + 1f && p.vertical < 8f;
        }

        void UpdateWetRoad()
        {
            float wet = Simulation.Surface.wetness;
            float puddle = Mathf.InverseLerp(0.2f, 1.5f, Simulation.Surface.waterDepthMm);
            for (int i = 0; i < wetRenderers.Count; i++)
            {
                Renderer r = wetRenderers[i];
                if (r == null) continue;
                // 濡れると色が暗くなり、表面がつややかになって空や光を映すようになる
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", wetBaseColors[i] * Mathf.Lerp(1f, 0.55f, wet));
                block.SetFloat("_Smoothness", Mathf.Lerp(wetBaseSmoothness[i], 0.82f, wet) + 0.12f * puddle);
                r.SetPropertyBlock(block);
            }
        }

        void UpdateVehicles(WeatherSettings w, float day)
        {
            // 暗いとき・霧や強い雨で見通しが悪いときは、ヘッドライトを点ける
            bool lightsOn = day < 0.6f || w.fogDensity > 0.01f || w.rain > 0.6f;
            foreach (VehicleController v in VehicleController.All)
            {
                if (v.headlights != null)
                    foreach (Light l in v.headlights)
                        if (l != null) l.enabled = lightsOn;
                UpdateSpray(v);
            }
        }

        /// <summary>濡れた路面を走ると、後輪から水しぶきが上がる。速く、水が多いほど多い。</summary>
        void UpdateSpray(VehicleController v)
        {
            if (v == null || !v.IsReady) return;
            if (!sprays.TryGetValue(v, out ParticleSystem ps) || ps == null)
            {
                ps = CreateSpray(v);
                sprays[v] = ps;
            }
            float speed = v.SpeedKmh / 3.6f;
            float water = Mathf.Clamp01(Simulation.Surface.wetness - 0.3f) / 0.7f + Mathf.Clamp01(Simulation.Surface.waterDepthMm / 2f);
            water *= Mathf.Clamp01(v.RearSurfaceWater); // トンネルの中（ぬれない路面）では水しぶきが上がらない
            var emission = ps.emission;
            emission.rateOverTime = water * Mathf.Clamp01((speed - 5f) / 25f) * 160f;
        }

        ParticleSystem CreateSpray(VehicleController v)
        {
            CarSpec spec = v.spec;
            var go = new GameObject("WaterSpray");
            go.transform.SetParent(v.transform, false);
            go.transform.localPosition = new Vector3(0f, 0.15f, -spec.body.wheelbase * 0.5f - 0.25f);
            go.transform.localRotation = Quaternion.Euler(-35f, 180f, 0f); // 後ろ斜め上へ飛ばす
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
            main.maxParticles = 600;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0.35f;
            main.startColor = Color.white;
            main.playOnAwake = false;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(spec.rear.track + spec.rear.wheelWidth, 0.1f, 0.2f);
            shape.randomDirectionAmount = 0.4f;

            // 車の速度の一部を受け継いで、車の後ろに尾を引くように残る
            var inherit = ps.inheritVelocity;
            inherit.enabled = true;
            inherit.mode = ParticleSystemInheritVelocityMode.Initial;
            inherit.curve = new ParticleSystem.MinMaxCurve(0.6f);
            main.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Rigidbody;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.2f));

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.5f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;

            var emission = ps.emission;
            emission.rateOverTime = 0f;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = sprayMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            ps.Play();
            return ps;
        }

        static void SetIfExists(Material m, string property, float value)
        {
            if (m.HasProperty(property)) m.SetFloat(property, value);
        }

        static void SetColorIfExists(Material m, string property, Color value)
        {
            if (m.HasProperty(property)) m.SetColor(property, value);
        }

        void OnDestroy()
        {
            if (skyMaterial != null) Destroy(skyMaterial);
            if (softDot != null) Destroy(softDot);
            foreach (Material m in createdMaterials) if (m != null) Destroy(m);
        }
    }
}
