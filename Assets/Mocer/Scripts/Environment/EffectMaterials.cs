using UnityEngine;
using UnityEngine.Rendering;

namespace Mocer.Environment
{
    /// <summary>
    /// 雨粒や水しぶきなど、パーティクル（細かい粒の集まり）用のマテリアルとテクスチャを作る。
    /// シーン作成メニューがアセットとして保存し、無いときは実行時にその場で作る。
    /// </summary>
    public static class EffectMaterials
    {
        /// <summary>中心が白く、外側へ向かって透明になる丸いテクスチャ（ぼんやりした粒に使う）。</summary>
        public static Texture2D CreateSoftDotTexture(int size = 64)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "SoftDot", wrapMode = TextureWrapMode.Clamp };
            float center = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center)) / center;
                    float a = Mathf.Clamp01(1f - d);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }
            texture.Apply();
            return texture;
        }

        /// <summary>
        /// 走行ラインの矢印（＾の形）のテクスチャ。横（u）が帯の幅、縦（v）が進む向きで、縦にくり返して貼る。
        /// 矢印の間にもうっすら色を残して、ラインがつながって見えるようにする。
        /// </summary>
        public static Texture2D CreateChevronTexture(int size = 64)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "Chevron", wrapModeU = TextureWrapMode.Clamp, wrapModeV = TextureWrapMode.Repeat
            };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    float c = Mathf.Abs(u - 0.5f) * 2f;          // 0 = 帯の中央, 1 = 帯の端
                    float band = 0.78f - 0.42f * c;               // 矢印の中心線（中央が先に出る ＾ の形）
                    float d = Mathf.Abs(v - band);
                    // （Unity の Mathf.SmoothStep(a, b, t) は「a〜b の間をなめらかに補間」なので、0〜1 の切り替わりは InverseLerp と組み合わせる）
                    float arrow = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.13f, 0.19f, d));
                    float edge = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.9f, 1f, c));  // 帯の端はぼかす
                    float a = Mathf.Max(arrow, 0.5f) * edge;          // 矢印の間も半分の濃さで塗る（遠くでも色が分かるように）
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            texture.Apply(true);
            return texture;
        }

        /// <summary>
        /// 半透明のパーティクル用マテリアル（URPの Particles/Unlit シェーダー）。
        /// 色はパーティクルごとの色と掛け合わされる。
        /// </summary>
        public static Material CreateParticleMaterial(string name, Color color, Texture texture)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var material = new Material(shader) { name = name };

            // 半透明（アルファブレンド）にする設定。URPのシェーダーは、この組み合わせで透明になる
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;

            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            material.color = color;
            if (texture != null)
            {
                if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
                material.mainTexture = texture;
            }
            return material;
        }
    }
}
