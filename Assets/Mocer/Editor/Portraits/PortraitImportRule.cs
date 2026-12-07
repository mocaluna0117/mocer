using UnityEditor;

namespace Mocer.EditorTools
{
    /// <summary>
    /// 会話の絵のフォルダ（Assets/Mocer/Private/Resources/Portraits）に置いた PNG を、いつも UI の絵（Sprite）として読み込む。
    /// 絵だけを別の場所から写したとき（読み込みの設定のファイル .meta が無いとき）も、ふつうの画像として読まれないように
    /// （ふつうの画像だと、ゲームが絵を見つけられず、影絵のままになった。2026-12-08）。
    /// </summary>
    public class PortraitImportRule : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(PortraitCapture.OutputFolder + "/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = false;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
        }
    }
}
