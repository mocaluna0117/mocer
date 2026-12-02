using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Mocer.EditorTools
{
    /// <summary>
    /// 配布用のアプリを作る。メニュー「MOCER > ビルド > Mac用のアプリを作る」。
    /// できたアプリは、プロジェクトの Builds/Mac/MOCER.app（ダブルクリックで遊べる）。
    /// </summary>
    public static class BuildScript
    {
        public const string MacPath = "Builds/Mac/MOCER.app";

        /// <summary>ゲームの名前（アプリの名前・ウィンドウの名前・セーブの保存先のフォルダ名になる）。</summary>
        public const string ProductName = "MOCER";

        /// <summary>プロジェクトの設定の製品名を、ゲームの名前にそろえる。</summary>
        public static void ApplyProductName()
        {
            if (PlayerSettings.productName != ProductName) PlayerSettings.productName = ProductName;
        }

        [MenuItem("MOCER/ビルド/Mac用のアプリを作る")]
        public static void BuildMacFromMenu()
        {
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildReport report = BuildMac();
            bool ok = report.summary.result == BuildResult.Succeeded;
            EditorUtility.DisplayDialog("MOCER",
                ok ? $"Mac用のアプリを作りました。\n{Path.GetFullPath(MacPath)}\n（{report.summary.totalSize / (1024 * 1024)}MB）\nダブルクリックで遊べます。"
                   : $"アプリを作れませんでした（{report.summary.result}）。Console のエラーを確認してください。", "OK");
            if (ok) EditorUtility.RevealInFinder(MacPath);
        }

        /// <summary>コマンドラインから実行する用（-executeMethod で呼ぶ）。成功なら終了コード0。</summary>
        public static void BuildMacFromCommandLine()
        {
            BuildReport report = BuildMac();
            Debug.Log($"[MOCER] ビルド結果: {report.summary.result} 大きさ {report.summary.totalSize / (1024 * 1024)}MB 時間 {report.summary.totalTime.TotalSeconds:0}秒 エラー{report.summary.totalErrors} 警告{report.summary.totalWarnings}");
            EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        public static BuildReport BuildMac()
        {
            ApplyProductName();
            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(MacPath));
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = MacPath,
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None
            };
            return BuildPipeline.BuildPlayer(options);
        }
    }
}
