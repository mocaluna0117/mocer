#!/bin/zsh
# Mac用のアプリを作り、窓を出さずに起動して全シーンを撮影する（できたアプリが動くかの確認）。
# 対象プロジェクトは環境変数 RACE_PROJECT で変えられる（省略時は本体）。エディタで開いていると実行できない。
P=${RACE_PROJECT:-${0:A:h:h}}  # 省略時は、このスクリプトがあるプロジェクト
U=/Applications/Unity/Hub/Editor/6000.4.8f1/Unity.app/Contents/MacOS/Unity
cd "$P"; mkdir -p Logs
$U -batchmode -quit -projectPath "$P" -executeMethod Mocer.EditorTools.BuildScript.BuildMacFromCommandLine -logFile "$P/Logs/build_mac.log"
echo "build exit=$?"
grep -h "ビルド結果\|error CS\|Build Failed\|BuildFailedException" Logs/build_mac.log | head -10
APP="$P/Builds/Mac/MOCER.app"
if [ -d "$APP" ]; then
  du -sh "$APP"
  rm -rf Logs/selfcheck; mkdir -p Logs/selfcheck
  "$APP/Contents/MacOS/MOCER" -batchmode -raceSelfCheck "$P/Logs/selfcheck" -logFile "$P/Logs/selfcheck.log" &
  PID=$!
  for i in {1..120}; do sleep 1; kill -0 $PID 2>/dev/null || break; done
  kill $PID 2>/dev/null
  echo "selfcheck:"; grep -h "SelfCheck\|Exception\|Shader\|error" Logs/selfcheck.log | head -30
  ls Logs/selfcheck
fi
