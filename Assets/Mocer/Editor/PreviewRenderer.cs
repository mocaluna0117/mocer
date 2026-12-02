using System.IO;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Mocer.EditorTools
{
    /// <summary>
    /// シーンのカメラから見た絵を1枚の画像（Logs/preview.png）に保存する確認用の道具。
    /// エディタを開かずに「見た目が壊れていないか」を確かめるために使う。
    /// </summary>
    public static class PreviewRenderer
    {
        public static void RenderFromCommandLine()
        {
            EditorSceneManager.OpenScene("Assets/Mocer/Scenes/SkidPad.unity");
            Camera cam = Camera.main;
            if (cam == null) { Debug.LogError("[MOCER] カメラが見つかりません"); return; }

            // 車を斜め前から見下ろす位置にカメラを置く（タイヤやライトが見えるか確認するため）
            GameObject car = GameObject.Find("Kaze 200T");
            if (car != null)
            {
                cam.transform.position = car.transform.position + new Vector3(4.2f, 2.0f, 4.6f);
                cam.transform.LookAt(car.transform.position + Vector3.up * 0.6f);
            }

            const int width = 1280, height = 720;
            var target = new RenderTexture(width, height, 24);
            cam.targetTexture = target;
            // 起動直後の1枚目は照明の準備が終わっておらず白飛びするので、数回描いてから保存する
            for (int i = 0; i < 3; i++) cam.Render();

            RenderTexture.active = target;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;

            Directory.CreateDirectory("Logs");
            File.WriteAllBytes("Logs/preview.png", image.EncodeToPNG());
            Debug.Log("[MOCER] Logs/preview.png を保存しました");
        }
    }
}
