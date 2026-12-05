# Microsoft Rocketbox（人の 3D モデル）

ゼロヨンのスタートの合図をする人（スターター）に使っている、人の 3D モデルです。

- 出どころ: [Microsoft Rocketbox Avatar Library](https://github.com/microsoft/Microsoft-Rocketbox)（`Assets/Avatars/Adults/Female_Adult_05`）
- ライセンス: MIT（同じフォルダの [LICENSE.md](LICENSE.md)。Copyright (c) 2020 Microsoft）
- 取ってきた日: 2026-12-05

## 元のファイルから変えたところ

- 骨組み付きのモデル `Female_Adult_05.fbx` は、そのまま使っている（表情用の `_facial.fbx` は入れていない）
- 画像（元は 2048×2048 の TGA）は、リポジトリを軽くするために形式と大きさを変えた
  - `f005_body_color` / `f005_head_color`: JPEG（2048×2048、品質 90）
  - `f005_body_normal` / `f005_head_normal` / `f005_opacity_color`（髪とまつ毛）: PNG（1024×1024）
  - 光り方の画像（`_specular`）は使っていない
- 取り込みの設定は `Assets/Mocer/Editor/RocketboxImport.cs`、材料と置き方は `Assets/Mocer/Editor/DragPropsBuilder.cs`。
  Rocketbox に付いてくる取り込みの修正スクリプト（`FixRocketboxMaxImport.cs`）は使っていない

---

This folder contains a 3D character from the Microsoft Rocketbox Avatar Library
(https://github.com/microsoft/Microsoft-Rocketbox), licensed under the MIT License
(see LICENSE.md, Copyright (c) 2020 Microsoft). The textures were converted from TGA
to JPEG/PNG and the normal and opacity maps were resized to 1024×1024.
