#!/bin/zsh
# シーン生成 → プレビュー画像 → EditModeテスト → PlayModeテスト を順に実行する。
# Unityエディタでこのプロジェクトを開いたままだと実行できない（閉じてから実行する）。
P=${RACE_PROJECT:-${0:A:h:h}}  # 省略時は、このスクリプトがあるプロジェクト
T=${0:A:h}
U=/Applications/Unity/Hub/Editor/6000.4.8f1/Unity.app/Contents/MacOS/Unity
cd "$P"; mkdir -p Logs
$U -batchmode -quit -projectPath "$P" -executeMethod Mocer.EditorTools.TrackSceneBuilder.BuildAllFromCommandLine -logFile "$P/Logs/build_scene.log"; echo "build_scene exit=$?"
grep -n "error CS\|\[Mocer\]\|Exception" Logs/build_scene.log | sort -u | head -20
rm -f Logs/preview.png
$U -batchmode -quit -projectPath "$P" -executeMethod Mocer.EditorTools.PreviewRenderer.RenderFromCommandLine -logFile "$P/Logs/preview.log"; echo "preview exit=$?"
RACE_PROJECT="$P" "$T/run_editmode.sh"
RACE_PROJECT="$P" "$T/run_playmode.sh"
