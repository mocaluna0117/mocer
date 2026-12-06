# 三面図から車の 3D モデルを作る道具（2026-12-06〜、試し）

ユーザーが描いた車の三面図（横・前・後ろ・上から見た図）から、Claude が Blender で 3D モデルを作るためのスクリプトです。
図と、図から作ったもの（数字・画像・`.blend`）は `design/` に置きます。図・設定（`car1_config.json`）・形の数字（`profiles.json`）は git に入れ（ユーザー: 「入れた方がいいなら入れてください」、2026-12-06）、確かめる画像・`.blend` は入れません（`design/.gitignore`）。`profiles.json` が入っているので、OpenCV が無くても Blender だけで車を作り直せます。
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
