# 設計

## 基本の情報

- ゲーム名: **MOCER**（MOCA + RACER。moca は作者の愛犬の名前）
- エンジン: Unity 6（6000.4.8f1）+ URP
- 使っているパッケージ: URP・Input System・Test Framework（ほかは Unity のひな形に入っていたもの）
- 開発機: Apple M2・メモリ 8GB。重い素材や負荷の高い描画の設定は控える
- VS Code で開くときの C# のソリューションは `mocer.slnx`（Unity が作るファイル。`.vscode/` と同じく git には入れない）

## フォルダの構成

```text
Assets/Mocer/
  Scripts/Vehicle/      車の物理（VehicleController、Powertrain、TireModel、TireParams、TireThermalModel、
                        CarSpec、CarCatalog、CarFactory など）
  Scripts/Input/        PlayerDriverInput（キーボード・ゲームパッド）、DriveAssist（補助）、KeyboardLayout、SteeringFilter
  Scripts/AI/           AIDriver
  Scripts/Environment/  WeatherSystem / WeatherSimulation（天候）、TrackWater（水たまり）、TrackSurface（路面のグリップ）、
                        EffectMaterials
  Scripts/Track/        TrackDefinition / TrackLibrary（コースの形）、TrackPath、TrackMeshBuilder、RacingLine（走行ラインの計算）
  Scripts/Race/         CourseSession（タイムアタック・ドリフト採点）、DriftScorer、TougeBattle / BattleRules、
                        CircuitRace / RaceRules、LapTimer
  Scripts/Garage/       GarageLogic、GarageUI、PartCatalog、TuningSetup、CarBuild（素の性能＋パーツ＋セッティング → 物理の値）
  Scripts/Save/         PlayerProfile（セーブの中身）、SaveSystem（読み書き・旧セーブの引き継ぎ）、TireShop
  Scripts/UI/           TelemetryHUD、RaceHUD、BattleHUD、DrivingLine（走行ラインの表示）、TitleMenu、PauseMenu、
                        SettingsPanel、MenuKit
  Scripts/Audio/        CarSoundSynth（音の合成）、CarAudio、GameAudio（消音のフラグ）
  Scripts/Effects/      CarEffects、TireEffects（煙）、SkidMarks（タイヤの跡）
  Scripts/Core/         GamePause、FrameRate（垂直同期）、BuildSelfCheck（アプリの自動確認）
  Scripts/Camera/       ChaseCamera
  Editor/               シーンを作るメニュー（SkidPadBuilder、TrackSceneBuilder、GarageSceneBuilder、TitleSceneBuilder）、
                        BuildScript、PreviewRenderer
  Tests/EditMode/       計算のテスト（タイヤ・駆動系・天候・セーブ・経済・走行ラインなど）
  Tests/PlayMode/       実際に車を走らせるテスト
  Data/Cars/            車の性能データ（CarSpec アセット）
  Generated/ Materials/ Scenes/   シーンの作成で作られるもの
Tools/                  テストとビルドのスクリプト（testing.md を参照）
docs/                   この資料と README の画像
```

- 名前空間は `Mocer.*`（`Mocer.Vehicle`、`Mocer.Tracks`、`Mocer.Hud`、`Mocer.Audio`、`Mocer.EditorTools` など）。アセンブリは `Mocer.Runtime` / `Mocer.Editor` / `Mocer.Tests.EditMode` / `Mocer.Tests.PlayMode`
- Unity のメニュー: `MOCER > セットアップ > …`（シーンごと・すべて・車の性能データを初期値に戻す）、`MOCER > ビルド > Mac用のアプリを作る`
- シーンはエディタのスクリプトで作る。シーンファイルを手で直すのではなく、シーンを作るスクリプト（`Editor/`）を直して、ユーザーにメニューから作り直してもらう
- 画面の文字やメニュー（HUD）は、実行時に uGUI（Canvas と Text、OS のフォント）で作っている。OnGUI は使わない（[pitfalls.md](pitfalls.md) を参照）

## 車の物理

- Unity の WheelCollider は使わず、自作している。物理は 100Hz（Fixed Timestep 0.01 秒）で、駆動系はさらに細かく分けて計算する
- タイヤは Pacejka 式（Magic Formula）。タイヤの力は「荷重・滑り・キャンバー・路面・濡れ・摩耗・温度・タイヤの種類」から1つの関数で決まる（`TireModel.GripMultiplier` など）。摩耗・天候・パーツは、この関数への入力を変えるだけで効く。新しい要素も、タイヤの関数の入力か CarSpec の値として足す
- 駆動方式は、車輪ごとの力の割合（`WheelState.driveShare`）で FR / FF / MR / 4WD を表す（`DrivetrainSpec`）。後輪駆動は、一般化する前と計算が完全に同じになるよう掛け算の順番を合わせてある。4WD はサイドブレーキ中にセンターの拘束を切る
- スリップストリーム: 前の車の真後ろ 4〜30m で空気抵抗が最大 45% 減る（`VehicleController`）
- 車の性能データ（`Data/Cars` の CarSpec アセット）は、シーンを作り直しても作り直されない（インスペクターでの調整を残すため）。`CarSpecFactory` を変えたら、メニューの「車の性能データを初期値に戻す」が要る

### 補助（`DriveAssist`）

- 前輪の滑り角を約 8° までに制限、カウンターステアの補助、スピンの抑制。どれもハンドルとペダルの入力を補正するだけで、車を見えない力で回す「ヨー補助」は使っていない（物理をリアルに保つため）。補助は FixedUpdate で計算する
- スピンの抑制は、後輪のグリップ（雨・摩耗・熱・ハイドロプレーニング・路面）が低いほど早め・強めに効く（`adaptToGrip`）。乾いた路面・新品のタイヤでは変わらない。このため、摩耗や熱が進むと連続ドリフトは少しずつ失速して終わる
- **ドリフト補助**（キーボードだけ、F キーで入切、セーブの `driftAssist`）: コーナーで曲がるキーとアクセルを押し続けると、自動でサイドブレーキを 0.2 秒引く。45〜110km/h で働き、雨・摩耗・熱のときは働かない
- ドリフトを続けやすくする工夫: サイドブレーキ中はカウンターの補助を弱める、ドリフト中は ←→ を離しても切り込みを残す（`driftHoldInput`）、ドリフト中はアクセルをゆっくり戻す（`driftPedalFall`）、カウンターを速く戻す（`unwindSpeedScale`）、コーナー中のキックダウンを許す
- 補助の設定（`ControlProfile`、キーボード用とゲームパッド用）はシーンの `PlayerDriverInput` に保存される。初期値を変えたら `ControlProfile.CurrentVersion` を上げる（古い版の設定は、起動したときに新しい初期値へ置き換わる）

## タイヤの摩耗と温度

- 4輪それぞれに摩耗（0〜100%）と温度がある
- 摩耗は6割までなら、キーボードで押しっぱなしの操作でも走れる。8割で急に難しくなる（交換どき）
- 連続ドリフトでは、外側の後輪が約 97 秒で 50%、約 172 秒で 80% 減る。温度は約 125℃ で落ち着き、普通に走れば 30 秒で約 40℃ 冷える。冷えている側のグリップの下がり方はゆるやか（`coldTemperatureWindow` = 90）

## 天候

- 雨の強さ、路面の濡れ（雨に遅れて変わり、止むと乾く）、水たまり、霧、時間帯
- 濡れるとグリップが下がり、速度・水の深さ・タイヤの溝の残りに応じてハイドロプレーニング（タイヤが水に浮く）が起きる

## 走行ライン

- 路面に矢印の帯（幅 1.5m）を描く。**緑=そのまま / 黄=速さを落とす / 赤=いますぐブレーキ**。以前の「ブレーキ！」の文字表示（CornerGuide）は、ユーザーの「ダサい」という声でやめた
- ラインは、道幅の中で曲がり具合の変化がなるべく小さくなるように張った線（外 → 内 → 外、端から 1.7m 内側まで）。計算は `RacingLine`（Unity に頼らない純粋な計算）。峠のヘアピンの半径は、中心線の 18.6m に対してラインでは 21.6m、サーキットでは 26.1m → 38.1m
- 出してよい速さ = √(0.82 × μ × g × 半径)。その手前は、0.72 × μ のブレーキで間に合うように後ろから計算する
- **μ（グリップ）の基準は「車がいちばん良い状態」**＝新品のタイヤが適温で、舗装の上を走るとき（`TireConditions.Ideal`）。タイヤが減ったり温度が外れたりしても、ラインの色は変わらない（ユーザーの指示）。タイヤの種類とパーツは反映し、**雨で路面が濡れたときだけ**基準が下がる。峠のヘアピンで出してよい速さは、乾いた路面で約 48km/h、雨で約 41km/h
- 色は「いまの速さからその地点の速さまで落とすのに要る減速 ÷ ブレーキの見込み」で決める（0.4 まで緑 → 0.65 で黄 → 0.85 以上で赤）。テストでは、時速 106km でヘアピンに近づくと 327m 手前で黄色、54m 手前で赤になる。全力のブレーキで要る距離は約 33m なので間に合う
- L キーか設定画面で表示を切り替える（セーブの `showDrivingLine`）。古いシーンでは `TelemetryHUD` がその場で付ける

## AI（`AIDriver`）

- コースの中心線を Stanley 法（車の向きと線からのずれでハンドルを決める方法）でなぞり、先のカーブから速さを決める。強さは `grip` と `brakeG` で調整する。走行ライン（レコードライン）をなぞる方式も試したが、壁に寄りすぎて遅くなったのでやめた
- 峠での強さと、ひとりで走ったときのタイム: ルーキー 0.66 / 0.5 → 1:24、中級 0.78 / 0.65 → 1:18、走り屋 0.9 / 0.8 → 1:15。サーキットでは 1:37.5 / 1:31.5 / 1:25.9
- AI は ABS と TCS を入れて走る。前の車には追突しない間隔を取る（相手の速さまで 0.85 × brakeG で止まれる距離 ＋ 3〜8m。前の車のブレーキの強さも見る）
- サーキットでは、遅い車に追いつくと空いている側（次のコーナーの内側を優先）へ出て抜く。道幅が2台分ある所だけで、峠ではしない。横へ動くのは、動く先が空いているときだけ（横の車と、ミラーで後ろから速く来る車を見る）
- ブレーキ中にお尻が出たら、ブレーキをゆるめる（サーキットの速いコーナーでスピンしていたため）
- 止まってしまったら横へ寄せて抜け出し、4 秒動けなければ（R キーと同じように）12m 先へ置き直す。バックで切り返す方式は不安定だったのでやめた
- ゴールしたあとも、峠バトルの AI は 0.35G でゆっくり減速し、サーキットレースの AI は周回を続ける（止まると邪魔になるため）

## 音

- 録音は使わず、`CarSoundSynth` でエンジン・ターボ・ブローオフ・タイヤのスキール音・濡れた路面・風・衝突の音を合成している（`OnAudioFilterRead`）。音量の初期値は 60%（合成した音が大きめだったため）
- **`GameAudio.Muted`** が立っていると、全部の音が消える。テストの SetUpFixture が `ForceMute` を立てるときと、`-batchmode` で動いているとき。新しく音を出す仕組みを作ったら、必ずこれを見ること

## セーブ

- 場所は `~/Library/Application Support/DefaultCompany/MOCER/save.json`（JSON）。中身は `PlayerProfile`（所持金、記録、いま乗っている車とそのパーツ・セッティング・タイヤ、ほかの車 `storedCars`、キー配置、ドリフト補助、走行ライン、音量、AI の強さ）
- 車を乗り換えると、いま乗っている車の中身と `storedCars` の中身を入れ替える
- 名前を変える前の `DefaultCompany/RaceGame/save.json` は、新しい場所にセーブが無いときだけ1回コピーする（`SaveSystem.MigrateLegacy`、元のファイルは残す）。テストの一時セーブでは動かない
- テストは `GameProfile.PathOverride` で一時ファイルに書く。本物のセーブには書かない

## ゲームの細かい決まり

遊ぶ人向けの説明（モード・車・操作の表）は [README.md](../README.md) にあります。ここには、それ以外の細かい決まりを書きます。

- 持ち金の初期値は ¥30,000。最初の車は Kaze 200T
- ランク S〜C の基準（峠のタイムアタック）: S 1:14、A 1:19、B 1:27（道幅を広げたときに 2 秒ゆるめた）。初めて達成したときはボーナス
- 峠バトル: 先行・後追いを2本走る。後追いは 10m 後ろから同時に出て、先行が 1.0 秒以上引き離せばその本は先行の勝ち。2本の結果を合わせて勝敗を決める（`BattleRules`）。同じ強さの AI が後追いだと約 1.6 秒遅れる（先行が有利）
- サーキットレース: 6台・3周・2列。止まった状態からスタートし、自分は最後尾。AI の強さはクラスを中心に ±0.06 ばらつかせ（上限は grip 0.91 / brakeG 0.82。超えるとスピンする）、速い順に並べる（遅い順にすると先頭の後ろに数珠つなぎになり、いつもポールの車が勝った）。賞金は優勝 3万 / 6万 / 12万円、2位はその 50% から順に減る。初優勝は +50%
- 相手の AI の車は、いつもパーツなしの Kaze 200T
- 相手の強さ（峠バトル）とクラス（サーキットレース）はガレージで選ぶ（セーブの `battleLevel` / `raceLevel`）
- 軽い2台（Kogarashi S・Hibari）は、サイドブレーキが強いと一瞬で回りすぎるので、サイドブレーキを 1500 / 1400 N·m、切れ角を 43° / 42° にしてある
- キー配置は4種類（K キーか設定画面）。初期値は「Space=ブレーキ」（↓ がブレーキだとやりにくい、というユーザーの声から）
- ゲームパッドの Start は「一時停止」（もとは「やり直し」だった。やり直しは一時停止メニューか Enter）
- 一時停止中（`GamePause`）は `timeScale` を 0 にして音も止める。止めている間と再開した直後のフレームは、キーを受け付けない（`GamePause.InputBlocked`）
- 垂直同期は起動時に入れる（`FrameRate`。`-batchmode` では入れない）
- タイヤの跡は、瞬間移動（やり直し・R キー・AI の置き直し）では線をつながない

## 最初の計画と変えたところ

最初の計画書（M0〜M10）はリポジトリの外にあり、直していません。計画書を読むと「こう作るはず」と思う所がありますが、実際は次のとおりです。

| 計画書の記述 | 実際 |
| --- | --- |
| カメラは Cinemachine の追従カメラ | **Cinemachine は使っていない**（パッケージも入れていない）。自作の `ChaseCamera` で、車の向きと実際に進む方向を混ぜた方向の後ろにカメラを置く（ドリフト中に進む先が見えるように） |
| スプライン（Splines パッケージ）から道路を作る | **Splines は使っていない**（パッケージも入れていない）。コースの形は `TrackLibrary` の点の並びから、自作の `TrackPath` / `TrackMeshBuilder` で作る |
| タイヤの力にセルフアライニングトルク（ハンドルが自然にまっすぐ戻る力）を含める | **タイヤの力の計算には入っていない。** ハンドルの補正（`SteeringFilter`）の中で、手を離すと前輪が進む方向を向くように、似た動きをさせている |
| 車の見た目を M9 で差し替える | まだ。いまは箱を組み合わせた形（[status.md](status.md) を参照） |

**計画になかったが、途中の要望で足したもの**: 走行ライン（緑・黄・赤）、ドリフト補助（F キー）、キー配置の切り替え（K キー）、タイトル画面・設定・一時停止メニュー、旧セーブの引き継ぎ、テストの消音。
