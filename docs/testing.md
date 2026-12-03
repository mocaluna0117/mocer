# テストとビルド

## 前提

- **Unity Hub が起動していて、サインインしていること。** 閉じていると `No valid Unity Editor license found`（終了コード 198）で失敗する。`open -g -a "Unity Hub"` で起動して、10 秒ほど待つ
- 同じプロジェクトを Unity エディタで開いているあいだは、本体ではテストできない（同じプロジェクトを2つ同時には開けない）。そのときは**プロジェクトの複製**で実行する

## コマンド（プロジェクトのフォルダで実行）

| やりたいこと | コマンド |
| --- | --- |
| 複製でテスト（エディタを開いたままでよい） | `Tools/run_in_clone.sh <複製先> [playmode\|editmode\|all\|build]` |
| 特定のテストだけ | `RACE_FILTER="名前の一部" Tools/run_in_clone.sh <複製先> playmode` |
| 複製先のシーンを消さずに使う | `RACE_KEEP_SCENES=1 Tools/run_in_clone.sh <複製先> playmode` など |
| 本体で全部（エディタを閉じているとき） | `Tools/run_all.sh`（シーン作成 → プレビュー画像 → EditMode → PlayMode） |
| 本体で EditMode / PlayMode だけ | `Tools/run_editmode.sh` / `Tools/run_playmode.sh` |
| Mac 用アプリを作って、起動を確かめる | `Tools/build_mac.sh`（アプリを `-raceSelfCheck <フォルダ>` で起動し、全シーンを撮影して終わる。一時セーブを使う） |
| テストのログを見る | `python3 Tools/show_log.py Logs/playmode.xml <名前の一部> [行数]` |

- 複製先は、Claude のセッションごとの一時フォルダ（scratchpad）に置く。一時フォルダはセッションが変わったり Mac を再起動したりすると使えなくなるので、新しいセッションでは新しい複製を作る
- **シーンを使うテストは、必ず新しく作ったシーンで流す。** `playmode` / `editmode` は、複製先の Assets（シーンも含む）を本体の中身で上書きする。本体のシーンは、ユーザーが「すべてのシーンを作成」を実行するまで古いままのことがある。そのまま流すと古いコースでテストしてしまう（実際に、走行ラインの数値を古い峠で測って間違えかけた）。新しい複製では最初に `all`、そのあとは `RACE_KEEP_SCENES=1` を付ける。シーンを作るスクリプトを変えたときは `all` で作り直す
- 複製で作ったアプリは `<複製先>/Builds/Mac/MOCER.app`。本体の `Builds/Mac/` へコピーしてユーザーに渡す。ユーザーが自分で作るときは、メニューで「すべてのシーンを作成」→「ビルド > Mac用のアプリを作る」の順に実行する（Title をシーンの一覧に入れるため）
- テストの結果とログは `Logs/`（`editmode.xml`、`playmode.xml`、`*.log`）。テストで撮った画像は `Logs/*.png`（例: `driving_line_green.png` / `_yellow` / `_red` / `_top`）
- Unity がまれに終了コード 138 / 139（Burst のクラッシュ）で落ちることがある。テストの失敗ではないので、もう一度流す
- 全部を流すと、シーンの作成から PlayMode まで約 10 分（2026-12-02、峠を約 3.5km に延ばしたあと。テストは物理を実際の時間より速く進める）。峠を走りきるテスト（AI・バトル）には、念のため `[Timeout]` で長めの上限を付けてある（ふつうの上限は 3 分）
- PC が忙しいとき（ユーザーがエディタで遊んでいるときなど）は、長いテストが上限の時間を超えて落ちることがある。2026-12-03 に、サーキットレースのテスト「速い車なら最後尾から優勝でき…」が、全部を流した中で 189 秒（上限 180 秒）かかって落ちた。単独で流すと 93 秒で合格した。落ちたら、まず単独で流して時間を見る
- 複製を2つ使って同時に流すと、まれにビルドの道具が「bee_backend」のエラーで止まる（[pitfalls.md](pitfalls.md#unity-のハマりどころ)）
- 峠の名所（トンネル・橋・展望台）の見た目は、`TougeLandmarkTests` の「峠の名所の見た目を撮る」で `Logs/landmark_*.png` に撮れる
- ゼロヨンは `DragRaceTests`（AI どうしで走りきる・3 本勝負の車線の入れ替え・フライング・はみ出し・ブレーキで待っても AT がバックに入らない・6 台の ET・プレイヤーの車は MT で始まり AT に変えると覚える・信号の柱と振り下ろす人が合図の時計どおりに光り動く）。画面は `Logs/drag_*.png`（信号の柱・振り下ろし・走っているところ・1 本の結果・勝負の結果・フライング。コースの上の柱と人は、左右の車線から `drag_tree_left/right`・`drag_flagger_left/right`・`drag_flagger_go_left/right`）に撮れる。6 台の ET は 2026-12-03 に測った値から 0.3 秒より大きくずれたら落ちる（物理や車の性能をわざと変えたときは、測り直して `ExpectedEt` を書きかえる）。ゼロヨンのシーンだけを作り直すときは `Mocer.EditorTools.TrackSceneBuilder.BuildDragFromCommandLine` をバッチモードで呼んでから、`RACE_KEEP_SCENES=1 RACE_FILTER="DragRaceTests"` で流す
- サーキット「湾岸」の景色は、`CircuitSceneryTests` の「サーキットの景色を撮る」で `Logs/circuit_*.png` に撮れる（スタート・1 周・ブレーキの目安の看板・横の設備・上から・夜）。景色の作り方だけを複製で手早く確かめるときは、`Mocer.EditorTools.TrackSceneBuilder.BuildCircuitFromCommandLine`（サーキットの 2 つのシーンだけを作り直す）をバッチモードで呼んでから、`RACE_KEEP_SCENES=1 RACE_FILTER="サーキットの景色"` で流す

## テストを書くときの注意

- バッチモード（画面を出さずに動かすモード）では `WaitForEndOfFrame` と `OnGUI` が動かない。画面を撮るときは `camera.Render()` を3回ほど呼んでから RenderTexture を読む（1枚目は白飛びする）
- 壁にたくさん当たるテストは、物理エンジン（PhysX）の接触の解き方が実行ごとに少し変わり、結果がばらつく（スピン 0〜3 回など）。回数ではなく、言いたいことの中心（ドリフトの時間など）で判定する
- セーブは一時ファイル、音は消音、走りの記録（`DriveRecorder`）は止まる（どれも SetUpFixture が自動で行う）。本物のセーブや記録のフォルダに書いたり、音を出したりしないこと。記録のテストは、自分で一時フォルダに切り替えて、終わったら `Enabled = false` に戻す
- 手応えを測るテストの例: `VehicleScenarioTests` の「ドリフトのしやすさ_キーボード」、`TrackDriveTests` の「キーボードで峠をドリフトしながら下る」
