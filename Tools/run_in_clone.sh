#!/bin/zsh
# Unityエディタで本体を開いたままテストしたいとき用。
# プロジェクトの複製（CLONE）に最新の Assets / Packages / ProjectSettings を写して、そちらでテストを実行する。
# 使い方: Tools/run_in_clone.sh <複製先フォルダ> [playmode|editmode|all|build]（build はMac用アプリを作って起動の確認まで）
SRC=${0:A:h:h}  # このスクリプトがあるプロジェクト（フォルダ名が変わっても動くように）
CLONE=$1; MODE=${2:-playmode}
T=${0:A:h}
if [ -z "$CLONE" ]; then echo "複製先フォルダを指定してください"; exit 1; fi
if [ ! -d "$CLONE/Library" ]; then
  mkdir -p "$CLONE"
  # APFSのクローン機能(-c)で複製するので、ディスクをほとんど消費しない
  cp -Rc "$SRC/Library" "$CLONE/Library" 2>/dev/null
fi
# RACE_KEEP_SCENES=1 なら、複製先で作ったシーン・生成物（Scenes / Generated / Materials）を消さずに残す
EXCLUDES=()
if [ -n "$RACE_KEEP_SCENES" ]; then EXCLUDES=(--exclude 'Mocer/Scenes/' --exclude 'Mocer/Generated/' --exclude 'Mocer/Materials/' --exclude 'Mocer/Data/'); fi
rsync -a --delete "${EXCLUDES[@]}" "$SRC/Assets/" "$CLONE/Assets/"
PS_EXCLUDES=()
if [ -n "$RACE_KEEP_SCENES" ]; then PS_EXCLUDES=(--exclude 'EditorBuildSettings.asset'); fi
rsync -a --delete "$SRC/Packages/" "$CLONE/Packages/"
rsync -a --delete "${PS_EXCLUDES[@]}" "$SRC/ProjectSettings/" "$CLONE/ProjectSettings/"
rm -rf "$CLONE/Temp"
case $MODE in
  editmode) RACE_PROJECT="$CLONE" "$T/run_editmode.sh" ;;
  all) RACE_PROJECT="$CLONE" "$T/run_all.sh" ;;
  build) RACE_PROJECT="$CLONE" "$T/build_mac.sh" ;;
  *) RACE_PROJECT="$CLONE" "$T/run_playmode.sh" ;;
esac
