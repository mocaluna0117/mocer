using UnityEngine;

namespace Mocer.Environment
{
    /// <summary>
    /// 暗いときだけ灯る明かり（夜の埠頭の街灯など。2026-12-16）。
    /// 明るい昼に街灯の橙の光が路面を照らすと、路面が茶色くにじんで見えたので、天候のしくみ（WeatherSystem）が
    /// 「明かりを点けるべき」（夜・霧・強い雨。車のヘッドライトと同じ決まり）と言うときだけ、光（Light）を点ける。
    /// 灯りの形（光って見える箱）はそのまま。光の数は変えず、点けたり消したりするだけなので軽い。
    /// </summary>
    public class NightLights : MonoBehaviour
    {
        [Tooltip("夜だけ点ける光。シーンの作成が入れる")]
        public Light[] lights;

        WeatherSystem weather;
        bool applied, lastOn;

        void Start()
        {
            weather = FindAnyObjectByType<WeatherSystem>();
            Apply();
        }

        void LateUpdate() => Apply();

        /// <summary>いまの天候に合わせて、光を点ける・消す（変わったときだけ）。</summary>
        public void Apply()
        {
            // 天候のしくみが無いシーン（テストで作った場など）では、いつも点けておく
            bool on = weather == null || weather.LightsOn;
            if (applied && on == lastOn) return;
            applied = true;
            lastOn = on;
            if (lights == null) return;
            foreach (Light l in lights)
                if (l != null) l.enabled = on;
        }
    }
}
