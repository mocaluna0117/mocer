using UnityEditor;

namespace Mocer.EditorTools
{
    /// <summary>
    /// Rocketbox の人の 3D モデル（Assets/Mocer/ThirdParty/Rocketbox/ の中だけ）の取り込みの設定（2026-12-05）。
    /// 「AssetPostprocessor」は、Unity がファイルを取り込む（インポートする）たびに呼ばれ、設定を決められるしくみ。
    /// ほかのフォルダのファイルには何もしない（Rocketbox に付いてくる修正スクリプトは、全部のモデルに効いてしまうので使わない）。
    ///  ・モデル: 動き（アニメーション）を取り込まない。腕は DragStartProps がプログラムで動かすので、
    ///    Unity の動きのしくみ（Animator）が骨を上書きしないようにする（骨と体の形のつながり（スキン）は残す）
    ///  ・画像: 名前が _normal で終わるものは「法線マップ」（表面の細かいでこぼこを、光の当たり方で見せる画像）として、
    ///    髪の画像（_opacity_color）は、すき間（透明なところ）のある画像として取り込む
    /// </summary>
    public class RocketboxImport : AssetPostprocessor
    {
        public const string Folder = "Assets/Mocer/ThirdParty/Rocketbox/";

        /// <summary>設定を変えたら、この数を 1 つ増やす（Unity が、このフォルダのファイルを取り込み直す）。</summary>
        public override uint GetVersion() => 3;

        static bool Ours(string path) => path.Replace('\\', '/').StartsWith(Folder);

        void OnPreprocessModel()
        {
            if (!Ours(assetPath)) return;
            var model = (ModelImporter)assetImporter;
            // 「Generic」にする（「None」にすると、骨に合わせて体の形を曲げるしくみ（スキン）が消えて、ただの置物になる）。
            // 人型の設定（Avatar）は作らず、動き（アニメーション）も取り込まない
            model.animationType = ModelImporterAnimationType.Generic;
            model.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            model.optimizeGameObjects = false;                      // 骨を Transform のまま残す（プログラムで回すため）
            model.importAnimation = false;                          // ファイルに入っている短い動き（Take 001）は使わない
            model.importCameras = false;
            model.importLights = false;
            model.importBlendShapes = false;
            model.isReadable = false;
            // 大きさは、ファイルに書いてある単位（cm）から m に直す（身長は約 1.76m になる）
            model.useFileScale = true;
            model.globalScale = 1f;
            // 材料はファイルの名前のまま作らせて、シーンを作るときに自分の材料（DragPropsBuilder）に置き換える
            model.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        }

        void OnPreprocessTexture()
        {
            if (!Ours(assetPath)) return;
            var texture = (TextureImporter)assetImporter;
            string name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            // ふつうの平らな画像として取り込む（指定しないと、空の景色用の「キューブマップ」として取り込まれることがあった）
            texture.textureShape = TextureImporterShape.Texture2D;
            if (name.EndsWith("_normal"))
            {
                texture.textureType = TextureImporterType.NormalMap;
                texture.sRGBTexture = false;
            }
            else
            {
                texture.textureType = TextureImporterType.Default;
                texture.sRGBTexture = true;
                // 髪とまつ毛の画像は、透明なところのふちがにじまないようにする
                texture.alphaIsTransparency = name.EndsWith("_opacity_color");
            }
            texture.mipmapEnabled = true;
            texture.anisoLevel = 4;
            texture.maxTextureSize = 2048;
        }
    }
}
