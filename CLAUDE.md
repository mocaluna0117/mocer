# MOCER（Unity 6 のドリフトレースゲーム）

詳しい経緯・いまの状態・やり残しは **[HANDOVER.md](HANDOVER.md)** にある。新しいセッションでは最初に読むこと。

## いつも守ること
- やり取り・コードのコメント・ゲーム内の文字は日本語。ユーザーはゲーム制作の初心者なので、専門用語は説明し、Unity の操作は手順を具体的に書く。
- テストや自動確認では音を出さない（`Mocer.Audio.GameAudio.Muted` を見る）。
- 本物のセーブ（`~/Library/Application Support/DefaultCompany/MOCER/save.json`）に書かない。テストは `GameProfile.PathOverride` の一時ファイルを使う。
- 本体のシーンファイルは直接書き換えない。シーンはユーザーが `MOCER > セットアップ > すべてのシーンを作成（作り直し）` で作る。
- git のコミット・プッシュは頼まれたときだけ。
- **README.md は開発に合わせて更新する**（ユーザーの依頼、2026-12-02）。機能・操作・車・これからの予定などが変わったら直し、「更新履歴」に日付と内容を足す。GitHub の公開リポジトリ（mocaluna0117/mocer）のトップに出るので、外の人が読む前提で書く。画像は `docs/images/`。
- 物理はリアル寄りを保つ（アーケード寄りに簡単にしない）。キーボードでも遊べる状態を保つ。車は架空の日本車風。

## テスト
- Unity Hub を起動しておく（`open -g -a "Unity Hub"`）。ユーザーがエディタで開いているときは複製で実行する:
  `Tools/run_in_clone.sh <scratchpad の複製先> [playmode|editmode|all|build]`（新しい複製では最初に `all`）
- 本体のシーンはユーザーが作り直すまで古いことがある。`playmode` / `editmode` はそれを複製へ写すので、シーンを使うテストは `RACE_KEEP_SCENES=1`（複製で `all` を流して作ったシーンを使う）で流す。
- 特定のテストだけ: `RACE_FILTER="名前の一部"`。終了コード 138 / 139 は Unity のまれなクラッシュなので流し直す。
