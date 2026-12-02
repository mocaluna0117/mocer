using System.Collections.Generic;
using UnityEngine;

namespace Mocer.Environment
{
    /// <summary>
    /// 看板などに書く文字（コースの中に置く、立体の文字）。
    ///
    /// 日本語のフォントは、パソコンに入っているもの（ヒラギノなど）を、ゲームを動かしたときに読み込んで使う
    /// （画面の文字と同じやり方。フォントのファイルをゲームに入れないので、フォントの使用許諾の心配がない）。
    /// そのため、シーンを作るときには文字の形を作れないので、ゲームが始まったときにここで作る。
    /// </summary>
    public class WorldLabel : MonoBehaviour
    {
        [Tooltip("書く文字。改行もできる")]
        [TextArea] public string text = "";

        [Tooltip("文字の高さ [m]（1行ぶんの目安）")]
        public float height = 0.5f;

        public Color color = Color.white;

        [Tooltip("文字を描く材料（シェーダー Mocer/WorldText）。シーンの作成が入れる。" +
                 "空ならフォントの材料を使うが、その場合は壁や山を透けて見えてしまう")]
        public Material material;

        // 実際に使う材料（元の材料ごとに1つ作って、全部の看板で使い回す）
        static readonly Dictionary<Material, Material> runtimeMaterials = new Dictionary<Material, Material>();
        static bool listening;

        void Start()
        {
            if (string.IsNullOrEmpty(text)) return;
            Font font = Mocer.Hud.MenuKit.JapaneseFont;
            if (font == null) return;
            var textMesh = gameObject.AddComponent<TextMesh>(); // 描くための MeshRenderer も一緒に付く
            textMesh.font = font;
            textMesh.fontSize = 96;                 // フォントの細かさ（大きいほどくっきり）
            textMesh.characterSize = height / 9.6f; // fontSize 96 の1行が、だいたい height [m] になる
            textMesh.anchor = TextAnchor.MiddleCenter;
            textMesh.alignment = TextAlignment.Center;
            textMesh.color = color;
            textMesh.text = text;
            GetComponent<MeshRenderer>().sharedMaterial = material != null ? RuntimeMaterial(material, font) : font.material;
        }

        /// <summary>
        /// シーンに入っている材料（文字の画像はまだ空）をコピーして、フォントの文字の画像を入れたもの。
        /// 元の材料を直接書き換えると、エディタで遊んだときに材料のファイルまで変わってしまうので、コピーを使う。
        /// </summary>
        static Material RuntimeMaterial(Material source, Font font)
        {
            if (runtimeMaterials.TryGetValue(source, out Material copy) && copy != null)
            {
                copy.mainTexture = font.material.mainTexture;
                return copy;
            }
            copy = new Material(source) { name = source.name + " (実行中)" };
            copy.mainTexture = font.material.mainTexture;
            runtimeMaterials[source] = copy;
            if (!listening)
            {
                Font.textureRebuilt += OnFontTextureRebuilt;
                listening = true;
            }
            return copy;
        }

        /// <summary>
        /// 新しい文字を使うと、フォントの文字の画像が作り直されることがある。
        /// コピーした材料は自動では追いかけないので、新しい画像を渡し直す。
        /// </summary>
        static void OnFontTextureRebuilt(Font font)
        {
            if (font != Mocer.Hud.MenuKit.JapaneseFont) return;
            foreach (Material copy in runtimeMaterials.Values)
                if (copy != null) copy.mainTexture = font.material.mainTexture;
        }
    }
}
