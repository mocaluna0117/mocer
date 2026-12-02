# MOCER 引き継ぎ書（2026-12-02 時点）

このファイルは、フォルダ名を `race_game` から `mocer` に変える直前に、それまでの Claude のセッションの内容をまとめたもの。
新しいセッションの Claude と、プロジェクトの持ち主（ユーザー）の両方が読む前提で書いている。

- プロジェクトの場所: `/Users/daiki.kimura/mocer`（旧 `/Users/daiki.kimura/race_game`）
- ゲーム名: **MOCER**（MOCA + RACER。moca はユーザーの愛犬の名前。2026-12-02 にユーザーが命名）
- エンジン: Unity 6（6000.4.8f1）+ URP。Unity 本体は `/Applications/Unity/Hub/Editor/6000.4.8f1/`

---

## 0. 新しいセッションの Claude へ（最初に読む）

1. **やり取りは日本語。** ユーザーはゲーム制作の初心者（Unity の基本操作は知っている）。専門用語は説明しながら、Unity での操作は手順を具体的に書く。コードには日本語のコメントを丁寧に付ける。
2. **計画の M0〜M10 はすべて実装済み**（ただし車の 3D モデルの差し替えなど未実施のものと、計画書と作り方を変えたところがある。「3.」の表を参照）。計画書は `~/.claude/plans/curried-coalescing-origami.md`。いまはユーザーの試走と感想を待ちながら、要望に応じて直していく段階。
3. **ユーザーのメモ（記憶）** は `~/.claude/projects/-Users-daiki-kimura-mocer/memory/` にコピー済み（元は `-Users-daiki-kimura-race-game/memory/`）。特に `race-game-design.md` に設計判断が詳しく残っている。
4. **前のセッションの会話ログ** は `~/.claude/projects/-Users-daiki-kimura-race-game/f2a59d66-f989-4e12-b499-6cc258e18eec.jsonl`（とても大きいので、読むときは grep で必要な所だけ）。
5. **守ること（破るとユーザーに迷惑がかかったもの・頼まれたもの）**
   - テストや自動確認では**音を出さない**（ユーザーに「うるさい」と言われた）。新しく音を出す仕組みを作ったら `Mocer.Audio.GameAudio.Muted` を見ること。
   - **本物のセーブに書かない**（`~/Library/Application Support/DefaultCompany/MOCER/save.json`）。テストは `GameProfile.PathOverride` で一時ファイルを使う。
   - **本体のシーンファイルを Claude が直接書き換えない。** シーンはユーザーが Unity のメニュー `MOCER > セットアップ > すべてのシーンを作成（作り直し）` で作る。Claude はシーンを作るエディタスクリプトを直す。
   - **git のコミット・プッシュは頼まれたときだけ。**
   - 物理を「アーケード寄り」に簡単にする提案はしない（ユーザーが「リアル寄り・精密・操作性重視」を選んだ）。
   - キーボードでも遊べる状態を保つ（ユーザーの試走は実際にはキーボード）。
   - 車は実在メーカー・実在車名を使わない「日本車風の架空車」。

---

## 1. いまの状態（ひとことで）

- 遊べる流れ: タイトル → ガレージ → コース（テスト広場 / サーキット / 峠）・峠バトル・サーキットレース → 賞金 → ガレージで強化。
- 最後に全部のテストを流したとき（名前変更の直後）: **EditMode 112/112、PlayMode 86/86 合格**。そのあと走行ラインのテストを1つ足して **PlayMode は 87 個**（足したテストと既存の走行ラインのテストは合格を確認済み。全体はまだ流していない）。
- Mac 用アプリ: `Builds/Mac/MOCER.app`（git には入れない設定。署名していないので、ほかの Mac では Gatekeeper に止められる）。
- git: 2026-12-02 に最初のコミットをした（ブランチ main、git のユーザー名 mocaluna0117）。同じ日に GitHub の**公開**リポジトリ https://github.com/mocaluna0117/mocer へプッシュした（リモート名 origin、SSH）。コミットのメールは Gmail のまま公開することをユーザーが選んだ。`.gitignore` は Unity 用に用意済み（`Assets` の中の `.pdb` だけは入れる設定）。

---

## 2. フォルダ名を変えたあとにやること

### ユーザーがやること
**2026-12-02 に 1〜3 は済んだ**（7つのシーンがそろい、ビルドのシーン一覧も Title が最初になった）。セーブも新しい場所にあり、所持金が旧セーブと同じ ¥95,000 なのを確認した。

1. **Unity Hub** で「Add → Add project from disk」を選び、`/Users/daiki.kimura/mocer` を追加する。古い `race_game` は「見つからない」と表示されるので、一覧から外してよい。
2. そのプロジェクトを Unity で開く（初回は読み込み直しで少し時間がかかる）。
3. メニュー **`MOCER > セットアップ > すべてのシーンを作成（作り直し）`** を実行する。
   - 本体には今、SkidPad / Circuit / Touge の3つのシーンしかない。タイトル・ガレージ・峠バトル・サーキットレースのシーンは、これを実行すると初めてできる。
   - ビルドに入るシーンの一覧（Title が最初）もここでそろう。
4. `Assets/Mocer/Scenes/Title.unity` を開いて再生し、遊ぶ。
5. **セーブの引き継ぎを確認する**: 名前を変える前のセーブ（`DefaultCompany/RaceGame/save.json`）は、新しいアプリやエディタで初めて読み込んだときに `DefaultCompany/MOCER/save.json` へコピーされる（元のファイルは消さない）。所持金と持っている車が残っているかを見る。この処理は一時ファイルのテストでしか確かめていない。
6. VS Code で `/Users/daiki.kimura/mocer` を開き直す。C# のソリューションは `mocer.slnx`（`.vscode/settings.json` も合わせてある）。
7. （任意）アプリを作るときは、シーンを作ったあとに `MOCER > ビルド > Mac用のアプリを作る`。

### Claude がやること（次のセッションの最初）
- 最初のコミットは、ユーザーに頼まれて 1〜3 より先に済ませた（2026-12-02。`.meta` が欠けたファイルが無いことは確認済み）。ユーザーが 1〜3 を済ませると、新しいシーン（Title など）や生成物、Unity が書き換えた設定が変更として出てくる。それをコミットするかは**聞く**（勝手にしない）。
- コミットするときは `Library/ Temp/ Logs/ UserSettings/ Builds/ *.csproj *.slnx .vscode/` が入らないこと（`.gitignore` 済み）を `git status` で確かめる。

---

## 3. まだやっていないこと・次の候補

| 内容 | 状態・メモ |
|---|---|
| **チュートリアル** | ユーザーの希望（2026-12-02）。特に「走行ラインの色は、車がいちばん良い状態（新品タイヤ・適温）が基準。タイヤが減ったら自分で早めにブレーキする」ことを説明したい。**ゲームには最終的にストーリーも入れる予定で、チュートリアルはそのときに一緒に入れる**（ユーザーの指示、2026-12-02）。それまでは作らない |
| ユーザーの試走と感想 | M1 は「補助を少し下げて、他は完璧」で決定済み。M5〜M10（賞金・ガレージ・バトル・レース・車種・タイトル・音・煙・走行ライン）はまだ感想をもらっていない |
| **音の確認** | 音は録音を使わずプログラムで合成している。Claude は聞けないので、聞こえ方（大きさ・高さ・うるささ）はユーザーに確かめてもらう必要がある |
| README | 2026-12-02 に作成（画像は `Docs/images/`。前のセッションのテストの撮影画像を JPEG にしたもの）。**開発に合わせて更新し続ける**（ユーザーの依頼。`CLAUDE.md` にも記載）。ライセンスは未指定で、ユーザーが決めたら README の「ライセンス」も直す |
| git の最初のコミット | 済み（2026-12-02）。GitHub（公開）にもプッシュ済み。そのあとの変更のコミットやプッシュは、ユーザーに頼まれてから。公開なので、秘密の情報（鍵・パスワードなど）を入れないこと |
| 走り屋 AI のヘアピンでのドリフト | 峠を広げたら遅くなり壁にも当たったので切った（`driftHairpins`）。もう一度考えるかユーザーに提案済み、返事待ち |
| コースのショートカットの罰則 | まだない |
| 前輪の切れ方（アッカーマン）・半開アクセルでの発進 | 既知の弱点（「9. 注意点」参照）。直すとドリフトの手応えが変わるので、ユーザーの了解なしに触らない |
| **車の見た目（計画の M9 で予定していたが未実施）** | いまは箱を組み合わせた形（車種ごとに形は変えてある）。リアルな車のモデルはコードでは作れないので、無料素材（CC0）か Blender で作ったものに差し替える必要がある。どの素材を使うかはユーザーに決めてもらう |
| 音を録音素材に差し替える | 計画では「最初は合成した音、あとで無料素材に差し替え」。いまも合成した音のまま |
| ゲームパッドの振動 | 仕組みは `PlayerDriverInput` に入っているが、実際のコントローラーで震えるかは未確認（計画では M1 で実機確認の予定だった。ユーザーはキーボードで遊んでいる）。Mac ではコントローラーの機種によって効かないことがある |
| 会社名・アプリの識別名（Bundle ID） | 会社名は `DefaultCompany`、識別名は Unity のひな形のまま。変えるかはユーザーが決める（会社名を変えるとセーブの場所も変わるので、そのときはまた引き継ぎ処理が要る） |
| Windows 版 | この Mac の Unity には Windows 用のビルド機能が入っていない。Unity Hub で「Windows Build Support」を足す必要があり、動作確認には Windows の機械が要る |
| 賞金・パーツの値段・ランクの基準 | どれも仮の値。遊んでもらってから調整 |

### 計画書（`~/.claude/plans/curried-coalescing-origami.md`）と作り方を変えたところ

計画書を読むと「こう作るはず」と思う所があるが、実際は次のとおり。計画書のほうは直していない。

| 計画書の記述 | 実際 |
|---|---|
| カメラは Cinemachine の追従カメラ | **Cinemachine は使っていない**（パッケージも入れていない）。自作の `ChaseCamera` で、車の向きと実際に進む方向を混ぜた方向の後ろにカメラを置く（ドリフト中に進行方向が見えるように） |
| スプライン（Splines パッケージ）から道路を作る | **Splines は使っていない**（パッケージも入れていない）。コースの形は `TrackLibrary` の点の並びから、自作の `TrackPath` / `TrackMeshBuilder` で作る |
| タイヤの力にセルフアライニングトルク（ハンドルが自然にまっすぐ戻る力）を含める | **タイヤの力の計算には入っていない。** ハンドルの補正（`SteeringFilter`）の中で、手を離すと前輪が進行方向を向くように似た動きをさせている |
| 使用パッケージ: URP・Input System・Cinemachine・Splines・Test Framework | 実際に入っているのは URP・Input System・Test Framework |

### 計画になかったが、途中の要望で足したもの
走行ライン（緑・黄・赤）、ドリフト補助（F キー）、キー配置の切り替え（K キー）、タイトル画面・設定・一時停止メニュー、旧セーブの引き継ぎ、テストの消音。

---

## 4. ゲームの中身

### モード
- **テスト広場（SkidPad）**: 平らな広場。定常円や8の字の練習。
- **サーキット（Circuit）** と **峠（Touge）**: タイムアタック、またはドリフト採点（Tab で切替）。ランク S〜C、賞金、初めて達成したときのボーナス。
- **峠バトル（TougeBattle）**: AI と1対1。先行・後追いを2本走って入れ替える。後追いは10m後ろから同時に出て、先行が1.0秒以上引き離せばその本は先行の勝ち。相手の強さ（ルーキー / 中級 / 走り屋）はガレージで選ぶ。
- **サーキットレース（CircuitRace）**: 6台（自分＋AI 5台）、3周、2列に並んで止まった状態からスタート、自分は最後尾。クラスはガレージで選ぶ。順位で賞金（優勝 3万 / 6万 / 12万円、初優勝は+50%）。

### 車（すべて架空。名前は実在の車と重ならないことを検索で確認済み）
| 車 | 駆動 | 値段 |
|---|---|---|
| Kaze 200T | FR・ターボ | 最初の車 |
| Tsumuji 16V | FF | ¥6万 |
| Kogarashi S | FR・軽量 | ¥9万 |
| Hibari | MR | ¥15万 |
| Ikazuchi | 4WD | ¥26万 |
| Oboro GT | FR | ¥38万 |

相手の AI の車はいつも Kaze 200T のノーマル。

### ガレージ
パーツ（8種類 × 2〜3段階）、タイヤ4種類、セッティング（ギア比・キャンバー・車高・バネ・ダンパー・ブレーキの前後配分・デフ）、タイヤ交換（有料）、車の購入・乗り換え、見た目（色・ホイール・エアロ）。持ち金の初期値は ¥30,000。

### 操作（キーボード / ゲームパッド）
- キー配置は4種類から選べる（K キーか設定画面）。初期値は「Space=ブレーキ」（↓ がブレーキだとやりにくい、というユーザーの声から）。
- ハンドル ←→ など / 左スティック、アクセル RT、ブレーキ LT、サイドブレーキ A、クラッチ LB
- シフト E 上げ・Q 下げ / B・X、AT・MT 切替 M / Y、ABS・TCS 切替 1・2 / 十字キー左右
- ドリフト補助の入切 F（キーボードだけ）、タイヤを買う N、リセット R / Select
- ガレージへ G、**一時停止・設定 Esc / Start**（ゲームパッドの Start は「やり直し」から「一時停止」に変えた。やり直しはメニューか Enter）
- 天候 3晴れ 4曇り 5小雨 6大雨 7霧 8夜 9変化
- 表示 T=数値（FPS もここ）、H=操作説明、**L=走行ライン**

---

## 5. プロジェクトの構成

```
Assets/Mocer/
  Scripts/Vehicle/      車の物理（VehicleController、Powertrain、TireModel、TireParams、TireThermalModel、CarSpec、CarCatalog、CarFactory など）
  Scripts/Input/        PlayerDriverInput（キーボード・ゲームパッド）、DriveAssist（補助）、KeyboardLayout、SteeringFilter
  Scripts/AI/           AIDriver
  Scripts/Environment/  WeatherSystem / WeatherSimulation（天候）、TrackWater（水たまり）、TrackSurface（路面のグリップ）、EffectMaterials
  Scripts/Track/        TrackDefinition / TrackLibrary（コースの形）、TrackPath、TrackMeshBuilder、RacingLine（走行ラインの計算）
  Scripts/Race/         CourseSession（タイムアタック・ドリフト採点）、DriftScorer、TougeBattle / BattleRules、CircuitRace / RaceRules、LapTimer
  Scripts/Garage/       GarageLogic、GarageUI、PartCatalog、TuningSetup、CarBuild（素の性能＋パーツ＋セッティング → 物理の値）
  Scripts/Save/         PlayerProfile（セーブの中身）、SaveSystem（読み書き・旧セーブの引き継ぎ）、TireShop
  Scripts/UI/           TelemetryHUD、RaceHUD、BattleHUD、DrivingLine（走行ラインの表示）、TitleMenu、PauseMenu、SettingsPanel、MenuKit
  Scripts/Audio/        CarSoundSynth（音の合成）、CarAudio、GameAudio（消音のフラグ）
  Scripts/Effects/      CarEffects、TireEffects（煙）、SkidMarks（タイヤの跡）
  Scripts/Core/         GamePause、FrameRate（垂直同期）、BuildSelfCheck（アプリの自動確認）
  Scripts/Camera/       ChaseCamera
  Editor/               シーンを作るメニュー（SkidPadBuilder、TrackSceneBuilder、GarageSceneBuilder、TitleSceneBuilder）、BuildScript、PreviewRenderer
  Tests/EditMode/       計算のテスト（タイヤ・駆動系・天候・セーブ・経済・走行ラインなど 112個）
  Tests/PlayMode/       実際に走らせるテスト（87個）
  Data/Cars/            車の性能データ（CarSpec アセット）
  Generated/ Materials/ Scenes/   シーン作成で作られるもの
Tools/                  テスト・ビルドのスクリプト（「8.」参照）
```

- 名前空間は `Mocer.*`（`Mocer.Vehicle`、`Mocer.Tracks`、`Mocer.Hud`、`Mocer.Audio`、`Mocer.EditorTools` など）。アセンブリは `Mocer.Runtime` / `Mocer.Editor` / `Mocer.Tests.EditMode` / `Mocer.Tests.PlayMode`。
- Unity のメニュー: `MOCER > セットアップ > …（シーンごと・すべて・車の性能データを初期値に戻す）`、`MOCER > ビルド > Mac用のアプリを作る`。
- HUD やメニューは、実行時に uGUI（Canvas と Text）で作っている。

---

## 6. 設計の要点

### 車の物理
- WheelCollider は使わず自作。物理は 100Hz（Fixed Timestep 0.01）、駆動系はさらに細かく分けて計算。
- タイヤは Pacejka 式（Magic Formula）。力は「荷重・滑り・キャンバー・路面・濡れ・摩耗・温度・タイヤの種類」から1つの関数で決まる（`TireModel.GripMultiplier` など）。摩耗・天候・パーツは、この関数への入力を変えるだけで効く。
- 駆動は車輪ごとの力の割合（`WheelState.driveShare`）で FR / FF / MR / 4WD を表す。
- 補助（`DriveAssist`）: 前輪の滑り角の制限、カウンターステア補助、スピン抑制、「ドリフト補助」（曲がるキー＋アクセルを押し続けると自動でサイドブレーキを0.2秒引く）。見えない回転力（ヨー補助）は使っていない（物理をリアルに保つため）。
- 補助の設定（ControlProfile）の初期値を変えたら `ControlProfile.CurrentVersion` を上げる（古い設定が新しい初期値に置き換わる）。
- 車の性能データ（`Data/Cars` の CarSpec アセット）はシーン作成で作り直されない。`CarSpecFactory` を変えたら「性能データを初期値に戻す」が必要。

### タイヤの摩耗と温度
- 4輪それぞれに摩耗（0〜100%）と温度。摩耗が6割までは走れて、8割で急に難しくなる（交換どき）。
- 連続ドリフトで外側の後輪は約97秒で50%、約172秒で80%減る。温度は約125℃で落ち着く。

### 天候
- 雨の強さ、路面の濡れ（雨に遅れて変わり、止むと乾く）、水たまり、霧、時間帯。濡れでグリップが下がり、速度・水の深さ・溝の残りに応じてハイドロプレーニングが起きる。

### 走行ライン（2026-12-02）
- 文字の「ブレーキ！」表示（CornerGuide）はやめて、路面に矢印の帯を描く方式にした。**緑=そのまま / 黄=速さを落とす / 赤=いますぐブレーキ**。
- ラインは道幅の中で、曲がり具合の変化がなるべく小さくなるように張った線（外 → 内 → 外）。計算は `RacingLine`（Unity に依存しない純粋な計算）。
- 出してよい速さ = √(0.82 × μ × g × 半径)。その手前は 0.72 × μ のブレーキで間に合うように後ろから計算する。
- **μ（グリップ）の基準は「車がいちばん良い状態」**＝新品のタイヤが適温で、舗装の上を走るとき（`TireConditions.Ideal`）。タイヤが減ったり温度が外れたりしてもラインの色は変わらない（ユーザーの指示。そこを判断するのがゲーム性になる）。タイヤの種類とパーツは反映し、**雨で路面が濡れたときだけ**基準が下がる。峠のヘアピンで、出してよい速さは乾いた路面で約48km/h、雨で約41km/h。
- 色は「いまの速さから、その地点の速さまで落とすのに要る減速 ÷ ブレーキの見込み」で決める（0.4まで緑 → 0.65 で黄 → 0.85以上で赤）。テストでは、時速106kmでヘアピンに近づくと 327m 手前で黄色、54m 手前で赤になり、全力のブレーキで要る距離は約33m（間に合う）。峠のヘアピンの半径は、中心線 18.6m に対してラインは 21.6m。
- L キーか設定画面で表示を切り替える（セーブの `showDrivingLine`）。

### AI
- 中心線を Stanley 法でなぞり、先のカーブから速さを決める（強さは grip と brakeG で調整）。サーキットでは、遅い車に追いつくと空いている側へ出て抜く。止まったら横へ寄せて抜け、4秒動けなければ先へ置き直す。

### 音
- 録音は使わず、`CarSoundSynth` でエンジン・ターボ・ブローオフ・スキール・濡れた路面・風・衝突を合成している（`OnAudioFilterRead`）。音量の初期値は 60%。
- **`GameAudio.Muted`**（テストの SetUpFixture が `ForceMute` を立てる、または `-batchmode` のとき）で全部消える。

### セーブ
- 場所は `~/Library/Application Support/DefaultCompany/MOCER/save.json`（JSON）。中身は `PlayerProfile`（所持金、記録、いま乗っている車とパーツ・セッティング・タイヤ、ほかの車 `storedCars`、キー配置、ドリフト補助、走行ライン、音量、AI の強さ）。
- 名前変更前の `DefaultCompany/RaceGame/save.json` は、新しい場所にセーブが無いときだけ1回コピーする（`SaveSystem.MigrateLegacy`）。

---

## 7. 作業の分担と進め方

- **Claude**: C# のスクリプト全部、自動テスト、シーンを作るエディタスクリプト、Mac 用アプリのビルド。
- **ユーザー**: Unity のメニューでシーンを作る、遊んで手応えを伝える。
- 手応え（気持ちよさ・難しさ）は自動では判定できないので、ユーザーの感想とテストの数値を合わせて調整する。
- ゲーム性に関わる大きな変更（物理の手応えが変わるものなど）は、先にユーザーに聞く。

---

## 8. テストとビルドのやり方

### 前提
- **Unity Hub が起動していてサインイン済み**であること。閉じていると `No valid Unity Editor license found`（終了コード198）で失敗する。`open -g -a "Unity Hub"` で起動して10秒ほど待つ。
- 同じプロジェクトを Unity エディタで開いているあいだは、本体ではテストできない（二重に開けない）。そのときは**プロジェクトの複製（クローン）**で実行する。

### コマンド（プロジェクトのフォルダで実行）
| やりたいこと | コマンド |
|---|---|
| 複製でテスト（エディタを開いたままでよい） | `Tools/run_in_clone.sh <複製先> [playmode\|editmode\|all\|build]` |
| 特定のテストだけ | `RACE_FILTER="名前の一部" Tools/run_in_clone.sh <複製先> playmode` |
| 複製先のシーンを消さずに使う | `RACE_KEEP_SCENES=1 Tools/run_in_clone.sh <複製先> build` など |
| 本体で全部（エディタを閉じているとき） | `Tools/run_all.sh`（シーン作成 → プレビュー画像 → EditMode → PlayMode） |
| 本体で EditMode / PlayMode だけ | `Tools/run_editmode.sh` / `Tools/run_playmode.sh` |
| Mac 用アプリを作って起動の確認 | `Tools/build_mac.sh`（アプリを `-raceSelfCheck <フォルダ>` で起動し、全シーンを撮影して終わる） |
| テストのログを見る | `python3 Tools/show_log.py Logs/playmode.xml <名前の一部> [行数]` |

- 複製先はセッションの一時フォルダ（scratchpad）に置く。前のセッションの複製 `/private/tmp/claude-503/-Users-daiki-kimura-race-game/f2a59d66-f989-4e12-b499-6cc258e18eec/scratchpad/testclone` が残っていれば使えるが、再起動で消える。
- **落とし穴: シーンを使うテストは、必ず新しく作ったシーンで流す。** `playmode` / `editmode` は複製先の Assets（シーンも含む）を本体で上書きする。本体のシーンは、ユーザーが「すべてのシーンを作成」を実行するまで古いまま（2026-12-02 時点では、峠が道幅を広げる前の形で、タイトルなどのシーンも無い）。そのまま流すと古いコースでテストしてしまう（実際に、走行ラインの数値を古い峠で測って間違えかけた）。新しい複製では最初に `all`、そのあとは `RACE_KEEP_SCENES=1` を付ける。シーンを作るスクリプトを変えたときは `all` で作り直す。
- 複製で作ったアプリは `<複製先>/Builds/Mac/MOCER.app`。本体の `Builds/Mac/` へコピーして渡している。
- テストの撮影画像は `Logs/*.png`（例: `driving_line_green.png` / `_yellow` / `_red` / `_top`）。
- Unity がまれに終了コード 138 / 139（Burst のクラッシュ）で落ちることがある。テストの失敗ではないので、もう一度流す。

### テストを書くときの注意
- バッチモードでは `WaitForEndOfFrame` と `OnGUI` が動かない。画面を撮るときは `camera.Render()` を3回ほど呼んでから RenderTexture を読む（1枚目は白飛びする）。
- 壁にたくさん当たるテストは、物理エンジン（PhysX）の接触の解き方が実行ごとに少し変わり、結果がばらつく。回数ではなく、主張の中心（ドリフトの時間など）で判定する。
- セーブは一時ファイル、音は消音（どちらも SetUpFixture で自動）。

---

## 9. 注意点・ハマりどころ

- **Unity の `Mathf.SmoothStep(a, b, t)`** は a〜b の間をなめらかにつなぐ関数で、GLSL の smoothstep とは違う。0〜1 の切り替えには `Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x))` を使う（取り違えて走行ラインがほぼ透明になった）。
- **Unity の「コンポーネントが無い」は C# の null と違うことがある。** `??` は使わず `TryGetComponent` を使う（シーン作成が実際に壊れた）。
- **Selectable（ボタンなど）の色**は、GameObject を有効にする前に設定する。後からだと最初の表示が白いままになる（`MenuKit` はボタンを無効の状態で作ってから有効にしている）。
- **一時停止メニュー**: W や矢印キーは UI の移動キーも兼ねるので、開いたときに押していたキーを離すまでメニューのキー操作を止めている（押しっぱなしで選択が「タイトルへ」へ動いた実例あり）。
- **止まって待たせるとき**は `DriverCommand.Stop`（低速ならサイドブレーキ）を使う。ブレーキを踏み続けると AT がバックに入って後ろへ走り出す（バトルのカウントダウンで実際に起きた）。
- **シーン作成で太陽を探すとき**は Directional のライトに絞る（ヘッドライトと取り違えた）。
- `CourseSession.cs` は昔の `TimeAttackSession` の GUID を引き継いでいる（既存シーンの参照を保つため）。.meta を作り直さないこと。
- **既知の物理の弱点（未対応）**: 前輪は左右同じ角度に切れる（アッカーマンなし）ので、切れ角58°のキットで低速・フルロック・半開アクセルだと進みにくい。半開アクセルでの発進も自動クラッチが控えめ。直すとドリフトの手応えが変わるので、ユーザーの了解なしに触らない。
- 開発機は M2・メモリ 8GB。重い素材や高負荷な描画設定は控える。
- 旧名の名残: テストの中の `"RaceGame"` は、旧セーブのフォルダ名を表すためにわざと残している（引き継ぎのテスト）。

---

## 10. 参考の場所

| もの | 場所 |
|---|---|
| 計画書（M0〜M10） | `~/.claude/plans/curried-coalescing-origami.md` |
| Claude のメモ（新） | `~/.claude/projects/-Users-daiki-kimura-mocer/memory/` |
| Claude のメモ（旧・元のまま残す） | `~/.claude/projects/-Users-daiki-kimura-race-game/memory/` |
| 前のセッションの会話ログ | `~/.claude/projects/-Users-daiki-kimura-race-game/f2a59d66-f989-4e12-b499-6cc258e18eec.jsonl` |
| セーブ（本物・テストで書かない） | `~/Library/Application Support/DefaultCompany/MOCER/save.json` |
| 旧セーブ（引き継ぎ元） | `~/Library/Application Support/DefaultCompany/RaceGame/save.json` |
| Mac 用アプリ | `Builds/Mac/MOCER.app` |
| テストの結果とログ | `Logs/`（editmode.xml、playmode.xml、*.log、撮影画像） |

---

## 11. これまでの流れ

- **2026-08-14**: 最初の試作（アーケード物理の方針）。コードは残っていない。
- **2026-11-30**: 方針を全面的に変えて一から作り直し。エンジンを比較して Unity 6 + URP に決定、計画書を作成。M0（プロジェクト作成）と M1（車の物理の核、テスト広場）。ユーザーがキーボードで試走し「補助を少し下げて、他は完璧」。
- **2026-11-30〜12-01**（日ごとの区切りはおおよそ）: M1.5（空力・ABS/TCS・ターボラグなど）、M2（タイヤの摩耗と温度）、M3（天候）、M4（コース生成・峠とサーキット）、M5（ドリフト採点・賞金・セーブ）、M6（ガレージ）。「もっとドリフトしやすく」の要望で入力側の補助を改良し「ドリフト補助」を追加。M7（峠バトル）、M8（サーキットレース）。
- **2026-12-02**:
  - M9（車種6台、FF/MR/4WD、見た目のカスタマイズ）。
  - 峠が「狭くてヘアピンで壁にぶつかる」→ 道幅 7.5→9m、ヘアピンを作り直し、ランク基準を+2秒。
  - M10（タイトル、設定、一時停止、煙とタイヤの跡、合成音、Mac 用アプリ）。
  - テストの音が「うるさい」→ テストと自動確認では全部消音に。
  - 「ブレーキ！」の文字表示が「ダサい」→ 走行ライン（緑・黄・赤）に置き換え。
  - ゲーム名を **MOCER** に決定し、コードの中まで名前を変更（RaceGame → Mocer）。セーブの引き継ぎ処理を追加。
  - 走行ラインの色の基準を「車がいちばん良い状態」に変更（タイヤが悪くなっても色は同じ。雨だけ反映）。チュートリアルで説明する予定。
  - この引き継ぎ書を書いて、フォルダ名を `race_game` → `mocer` に変更。
  - 新しいセッションで git の最初のコミット。チュートリアルは、あとでストーリーを入れるときに一緒に作ることに決定。
  - GitHub に公開リポジトリ https://github.com/mocaluna0117/mocer を作ってプッシュ。ユーザーがシーンを作り直した（Title などの4シーンができた。Unity が開いたときに `com.unity.purchasing` を 4.15.0 → 5.6.0 に上げた）。README を作成。
