using UnityEditor;

namespace Mocer.EditorTools
{
    /// <summary>
    /// 車の 3D モデル（Blender で作った FBX。Assets/Mocer/Resources/Cars/ に置く）を取り込むときの設定。
    /// Unity は FBX を見つけると自動で取り込むので、その前に（OnPreprocessModel で）設定を決める。
    /// - 大きさ: FBX の単位（メートル）のまま（1 = 1m）
    /// - 向き: Blender と Unity の軸の違いを、形のデータに焼き込む（部品の回転が 0 になる）
    /// - 動き・カメラ・ライト・当たり判定は取り込まない（車の当たり判定は CarFactory の箱）
    /// - 材料は取り込むが、色は使わない。CarFactory が、材料の名前（Paint・Glass など）を見て、URP の材料に付け替える
    /// 作り方は Tools/CarModel/README.md。
    /// </summary>
    public class CarModelImport : AssetPostprocessor
    {
        public const string Folder = "Assets/Mocer/Resources/Cars/";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var importer = (ModelImporter)assetImporter;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importVisibility = false;
            importer.importBlendShapes = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.addCollider = false;
            importer.isReadable = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importNormals = ModelImporterNormals.Import;   // Blender で決めた角（はっきりした折り目）をそのまま使う
            importer.importTangents = ModelImporterTangents.None;   // 模様の画像（法線マップ）を使わないので要らない
            importer.generateSecondaryUV = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        }
    }
}
