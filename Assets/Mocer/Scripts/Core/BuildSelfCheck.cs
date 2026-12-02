using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mocer.Core
{
    /// <summary>
    /// 作ったアプリが動くかを確かめるための仕組み（ふだんは何もしない）。
    /// アプリを「-raceSelfCheck 保存先フォルダ」付きで起動したときだけ、すべてのシーンを順に開いて画面を撮影し、終了する。
    /// 窓を出さない起動（-batchmode）でも撮影できるよう、カメラの映像を画像にして保存する。
    /// </summary>
    public class BuildSelfCheck : MonoBehaviour
    {
        string outDir;

        static string FolderFromArgs()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-raceSelfCheck") return args[i + 1];
            return null;
        }

        // 最初のシーンより先に: セーブを一時ファイルにする（本物のセーブを書き換えないため）
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void UseTemporarySave()
        {
            string folder = FolderFromArgs();
            if (folder == null) return;
            Directory.CreateDirectory(folder);
            Mocer.Save.GameProfile.PathOverride = Path.Combine(folder, "selfcheck_save.json");
            // 走りの記録も、本物の記録のフォルダではなく確認用のフォルダに書く
            Mocer.Controls.DriveRecorder.FolderOverride = Path.Combine(folder, "drive_logs");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string folder = FolderFromArgs();
            if (folder == null) return;
            var go = new GameObject("BuildSelfCheck");
            DontDestroyOnLoad(go);
            go.AddComponent<BuildSelfCheck>().outDir = folder;
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(outDir);
            Debug.Log($"[SelfCheck] 開始 シーン数{SceneManager.sceneCountInBuildSettings}");
            for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
            {
                string name = Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(i));
                yield return SceneManager.LoadSceneAsync(i);
                for (int f = 0; f < 90; f++) yield return null; // 少し動かしてから
                Debug.Log($"[SelfCheck] シーン {name}: {(Capture($"{i:00}_{name}.png") ? "撮影した" : "カメラなし")}");

                // テスト広場では実際に横滑りさせて、タイヤの煙とスキッド痕がアプリでも正しく描かれるか撮る
                if (name == "SkidPad") yield return DriftCheck(i);
            }
            Debug.Log("[SelfCheck] 終了");
            Application.Quit(0);
        }

        IEnumerator DriftCheck(int index)
        {
            var input = FindAnyObjectByType<Mocer.Controls.PlayerDriverInput>();
            if (input == null) yield break;
            var car = input.GetComponent<Mocer.Vehicle.VehicleController>();
            input.enabled = false;
            var effects = FindAnyObjectByType<Mocer.Effects.CarEffects>();
            for (float t = 0f; t < 4f && car.SpeedKmh < 60f; t += Time.deltaTime)
            {
                car.command = new Mocer.Vehicle.DriverCommand { throttle = 1f };
                yield return null;
            }
            for (float t = 0f; t < 1.4f; t += Time.deltaTime)
            {
                car.command = t < 0.4f ? new Mocer.Vehicle.DriverCommand { steer = 1f, handbrake = 1f }
                                       : new Mocer.Vehicle.DriverCommand { steer = 1f, throttle = 1f };
                yield return null;
            }
            Capture($"{index:00}_SkidPad_smoke.png");
            // 止まって煙が消えるのを待ち、路面に残った跡を撮る
            for (float t = 0f; t < 4f; t += Time.deltaTime)
            {
                car.command = Mocer.Vehicle.DriverCommand.Stop(car.ForwardSpeed);
                yield return null;
            }
            Capture($"{index:00}_SkidPad_marks.png");
            Debug.Log($"[SelfCheck] 横滑り: 跡 {(effects != null && effects.Marks != null ? effects.Marks.Count : -1)}本 " +
                      $"マテリアル {(effects == null ? "なし" : effects.UsedFallbackMaterials ? "その場で作った（シーンに無い）" : "シーンのアセット")}");
        }

        /// <summary>カメラの映像を、画面の表示（HUD）ごと画像に保存する。</summary>
        bool Capture(string fileName)
        {
            Camera cam = Camera.main;
            if (cam == null) return false;
            foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = cam;
                c.planeDistance = 0.5f;
            }
            Canvas.ForceUpdateCanvases();
            var rt = new RenderTexture(1280, 720, 24);
            RenderTexture previous = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            image.Apply();
            cam.targetTexture = previous;
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(outDir, fileName), image.EncodeToPNG());
            Destroy(image);
            rt.Release();
            return true;
        }
    }
}
