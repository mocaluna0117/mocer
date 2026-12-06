# 三面図から車の 3D モデルを作る道具（2026-12-06〜）

ユーザーが描いた車の三面図（横・前・後ろ・上から見た図）から、Claude が Blender で 3D モデルを作るためのスクリプトです。
図と、図から作ったもの（数字・画像・`.blend`）は `design/` に置きます。1 台目（Kaze 200T）は `design/out/` の直下、2 台目からは `design/out/<車>/`（`oboro`・`ikazuchi`・`tsumuji`・`hibari`・`kogarashi`）。図・設定（`config.json`。1 台目は `car1_config.json`）・形の数字（`profiles.json`）は git に入れ（ユーザー: 「入れた方がいいなら入れてください」、2026-12-06）、確かめる画像・`.blend` は入れません（`design/.gitignore`）。`profiles.json` が入っているので、OpenCV が無くても Blender だけで車を作り直せます。
ゲームに入れる FBX（`Assets/Mocer/Resources/Cars/<車>.fbx`）だけは、公開のリポジトリに入れます（ユーザー: 「公開していいです」、2026-12-06）。

## 使うもの

- Blender（`/Applications/Blender.app`。Homebrew の `brew install --cask blender` で入れた。5.3.0）
- numpy・opencv-python-headless・pillow の入った Python（Claude は作業用の場所に仮想環境を作って使っている）

## 流れ

1. **設定を書く**（図ごとに 1 つ。例: `design/out/car1_config.json`）
   画像のどこに横・上・前・後ろの図があるか、地面の線、タイヤの中心、リアウイングの所のトランクの線、
   窓の中の 1 点（塗りつぶしの種）、ライト・グリルの縁をなぞった多角形、ゲームの車の寸法（ホイールベース・トレッド・タイヤ）。
   `features` には、図の中の線から作る形を書く（`kind`: `flare` = オーバーフェンダー、`recess` = へこみ（`depth` がマイナスなら出っぱり）、
   `groove` = パネルのすき間の線。`mirror: true` で左右に写す。`on` でどの材料の面の上に作るか）。
   `parts` には、別の部品の位置（マフラー・ヘッドライトのレンズ・インタークーラー）を書く
2. **輪郭を取り出す**: `python extract_profiles.py <設定> <出力のフォルダ>`
   → `profiles.json`（形の数字）、`labels_*.png`（どこが窓・ライトか）、`check_labels.png`（確かめる用）
3. **Blender で作る**: `Blender -b --factory-startup -P build_car.py -- <出力のフォルダ> --render`
   → `car.blend` と、確かめる画像 `render_*.png`（まっすぐ見た 4 枚と、斜めから 3 枚と、ゲームの追いかけるカメラと同じ位置から 2 枚と、ウイングの 3 段階を見比べる 3 枚 `render_wing_0〜2.png`）
   ほかに、GT ウイングのいろいろ `render_wingset_<番号>_chase/_34/_above.png`
4. **図と重ねる**: `python overlay.py <設定> <出力のフォルダ>` → `overlay_all.png`（図の線が赤）
5. **見比べる画像を 1 枚にする**: `python sheet.py <出す画像> <横の数> "<名前>=<画像>" ...`（名前は日本語で書ける）
6. **ゲームに入れる**: `Blender -b --factory-startup -P build_car.py -- <出力のフォルダ> --fbx <プロジェクト>/Assets/Mocer/Resources/Cars/Kaze200T.fbx`
   → ボディ・部品・ウイングぜんぶ・車輪 1 つ（原点・右の向き）・ブレーキの右と左を 1 つの FBX にする。
   Unity は `Assets/Mocer/Editor/CarModelImport.cs` の設定で取り込み、`CarFactory` が組み立てる
   （材料は名前で付け替え、ウイングとフルエアロの部品を出し分け、車輪を走りの位置に置く）。
   車に使うには、`CarSpecFactory` のその車の `body.visualModel` に FBX の名前を書く。
   向きと大きさは EditMode のテスト `CarModelImportTests`、見た目は PlayMode の `CarModelVisualTests`（`Logs/carmodel_*.png`）で確かめる

## 決まり

- 車の座標（Blender）: X = 右、Y = 前、Z = 上。原点は「前後の車軸の真ん中・地面の高さ」（ゲームの車と同じ）
- 図どうしの縮尺が合わないときは、長さと高さは横の図（ホイールベースをゲームの車に合わせる）、幅はゲームの車のトレッドを正しいとし、
  上・前・後ろの図は形の割合だけを使う
- タイヤの大きさ・位置は、ゲームの走り（`CarSpec`）の値に合わせる（走りの数字は変えない）

## 2 台目から（五車種のシート `design/スポーツカー五車種の設計図シート.png`、2026-12-06）

1 台目の Kaze 200T の形は変えない（同じ `profiles.json` から作ると、部品の点の数・範囲が同じになることを確かめてから入れる）。
そのため、2 台目からだけ効く決まりは、`build_car.py` の `FIRST_CAR`（設定の `car` が `"Kaze 200T"` か）で分けている。

### 1 台の作り方（手順）

1. `grid.py` で図を拡大し、画素の目盛りを付けた画像を見て、位置を読む
   `python grid.py <図> <左> <上> <右> <下> <倍率> <出す画像> [目盛りの間隔]`（表示の位置 → 元の画素: 左 + 表示の横 ÷ 倍率）
2. `design/out/<車>/config.json` を書く（`image` は `"../../スポーツカー五車種の設計図シート.png"`）。下の「設定の項目」を見る
3. `physics` は `CarSpecFactory` のその車の値（ホイールベース・前後のトレッド・タイヤの半径と幅。前後で違うときは大きい方）。
   ずれていると、EditMode のテスト（`すべての車の3Dモデル_…`）で、タイヤの穴の位置が合わずに落ちる
4. `extract_profiles.py` → `check_labels.png` で窓・ライト・黒い所の色分けを確かめる
5. `build_car.py --render`（速くするには `CAR_RENDER_ONLY=front34,rear34,close_front,close_rear`）。
   `[CAR] 注意:` が出たら、その形がボディにほとんど当たっていない（図の位置か、どの図かを見直す）
6. `--fbx <プロジェクト>/Assets/Mocer/Resources/Cars/<spec.name>.fbx` で書き出し、`CarSpecFactory` の `visualModel` に名前を書く

### 設定の項目（2 台目から足したもの）

- `side.tireRadiusPxV`: 横の図のタイヤが楕円に描かれているとき、縦の半径（画素）。縦の縮尺を直してタイヤを丸くする（`scaleV`）
- `fineRegions: true`: 小さな丸いライトを、角ばらない細かい多角形にする
- `minGroundClearance`: ボディのいちばん下の高さ [m]（描いたタイヤがゲームより大きい図は、車体を下げるので、横の板が地面の高さになる）。0.06
- `<図>.glassPolys`: 塗りつぶせないガラス（黒く塗って描いてある柱など）を、多角形で書く
- `parts` のうち、**書かないと止まる**もの（1 台目の画素を使うと、別の車の図の場所を指すため）: `exhausts`・`mirror`・`wing`
  - `exhausts.fins`: ディフューザーのひれの位置（幅の半分に対する割合）、`exhausts.finTopPx`: ひれの後ろの上の端（後ろの図の画素）
  - `mirror.side`: 横の図の、ドアミラーのケースの真ん中
  - `wing.side.le / te / top`: 横の図の GT ウイングの前のふち・後ろのふち・上の面（`spanRatio` を書かなければ、幅は 1 台目と同じ割合）
- **屋根の無い車（オープンカー。Kogarashi S）だけ**（どれも、書いてあるときだけ効く。ほかの車の形は変わらない）:
  - `side.topOverride`: 横の図の上の線の代わりにする線（フロントガラス・ロールバーの所を、ドアの上の縁の線にする）
  - `front.anchor` / `rear.anchor`: `[その図の行, 横の図の行]`。両方の図に描いてある物（ライトの真ん中など）が同じ高さになるように、
    `roof` の行を計算する（前・後ろの図の行は「地面 → 0m、roof → 車の高さ」で高さに直すが、屋根の無い車は車の高さの所に何も描いていないので）。
    その上の、ボディでない行（フロントガラス・ミラー）は `skipY` で飛ばす
  - `parts.windshield`: フロントガラス（横の図の柱の線・前の図の下と上の幅・上の枠の弓なり・`sweep` = 真ん中が前に出る長さ）
  - `parts.seats`: 座席（上の図の真ん中・横の図の背もたれと座面の前の端）。床の高さは、座席のくぼみの底に光線を当てて調べる。ハンドルも作る（右ハンドル）
  - `parts.rollHoops`: 座席の後ろの輪の形のロールバー（横の図の前後と上の端）
  - 座席のくぼみは `features` の `recess`（上の図・深さ 0.42m・材料 `Dark`）。`features` が `Carbon`・`Aluminium` を使うときだけ、ボディにその材料を足す
- 無くてもよいもの: `projectors`（ヘッドライトの丸いレンズ。`alignToSurface: true` で面に沿わせる。角にあるライトで浮かないように）・
  `intercooler`・`deckEdge`（トランクの後ろの端。ハッチバックは屋根の後ろの端）・`wheel`（`spokes`・`split`・`rimInch`）

### 2 台目からだけの決まり（`build_car.py`）

- 形を変える面は、その図の向きから**見える面だけ**（ほかの面に隠れていない面）。後ろのランプの形が、ランプより前にある後ろのフェンダーの上の面まで赤くしたので
- 上の図の形は、高さ 0.45m より上の面に作る（1 台目は 0.65m。低い車のボンネット・エンジンのふたにも作れるように）

### 気をつけること（五車種で分かったこと）

- 横の図のテールランプは使わない（後ろの図の丸いランプと重なって形が崩れる）。後ろの図のランプが、角まで回りこむ
- 前・後ろ・上の図の「すじ」（groove）の端が、図の向きに対して寝た面にかかると、黒い四角になる。端を少し内側で止める
- 横の図のいちばん後ろの列が、羽（リアウイング）の先だけだと、ボディの下の線がその高さになる（Hibari MR）。`side.rear` を少し前にする
- 前・後ろの図の左右の真ん中は、`extract_profiles.py` が地面の少し上の行から計算する（`profiles.json` の `views.front.centerX`）。
  左右の対になる形（ライト・ランプ）は、この真ん中で左右対称に書く。目で読んだ真ん中と 1〜2 画素ずれると、角の近くのランプのふちがギザギザになった（Kogarashi S）
- 後ろの図のいちばん上の線（トランクの端）は、後ろの図の向きに対して寝た面なので、そこに描いたハイマウントストップランプは、トランクの上の大きな赤い四角になった（Kogarashi S。使っていない）
