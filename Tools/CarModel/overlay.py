"""
Blender でまっすぐ見た図（render_side.png など）に、三面図の線を赤く重ねて、形が合っているかを確かめる画像を作る（2026-12-06）。

使い方: python overlay.py <設定の JSON> <出力のフォルダ>
出すもの: overlay_side.png・overlay_front.png・overlay_rear.png・overlay_top.png と、4 枚を並べた overlay_all.png
"""
import json
import os
import sys

import cv2
import numpy as np


def main():
    cfg_path, out = sys.argv[1], sys.argv[2]
    with open(cfg_path, encoding="utf-8") as f:
        cfg = json.load(f)
    with open(os.path.join(out, "profiles.json"), encoding="utf-8") as f:
        P = json.load(f)
    with open(os.path.join(out, "renders.json"), encoding="utf-8") as f:
        R = json.load(f)["ortho"]
    image_path = os.path.join(os.path.dirname(cfg_path), cfg["image"])
    gray = cv2.imdecode(np.fromfile(image_path, dtype=np.uint8), cv2.IMREAD_GRAYSCALE)
    V = P["views"]
    half_w, height = P["halfWidth"], P["height"]
    ys = np.array(P["stationsY"])
    y_front, y_rear = ys.max(), ys.min()

    # 三面図の画素 → 車の座標（m）。build_car.py と同じつなぎ方
    def to_model(name, px, py):
        v = V[name]
        if name == "side":
            return np.array([0.0, (v["xMid"] - px) * v["scale"], (v["ground"] - py) * v["scale"] + v["raise"]])
        if name == "top":
            u = (px - v["front"]) / (v["rear"] - v["front"])
            return np.array([(v["centerY"] - py) / v["halfPx"] * half_w, y_front - u * (y_front - y_rear), 0.0])
        sign = -1.0 if name == "front" else 1.0  # 前から見ると、車の右は画像の左
        return np.array([sign * (px - v["centerX"]) / v["halfPx"] * half_w, 0.0, (v["ground"] - py) / (v["ground"] - v["roof"]) * height])

    # 車の座標 → レンダーの画素
    def to_render(name, p):
        r = R[name]
        c, mpp, (w, h) = np.array(r["center"], float), r["mpp"], r["size"]
        d = p - c
        return np.array([w / 2 + np.dot(d, r["right"]) / mpp, h / 2 - np.dot(d, r["up"]) / mpp])

    tiles = []
    for name in ("side", "front", "top", "rear"):
        render = cv2.imread(os.path.join(out, f"render_{name}.png"))
        x0, x1, y0, y1 = cfg[name]["box"]
        # 3 つの点の対応から、三面図 → レンダーの変換（拡大・移動）を決める
        src = np.float32([[x0, y0], [x1, y0], [x0, y1]])
        dst = np.float32([to_render(name, to_model(name, x, y)) for x, y in src])
        m = cv2.getAffineTransform(src, dst)
        lines = (gray < 150).astype(np.uint8) * 255
        crop = np.zeros_like(lines)
        crop[y0:y1, x0:x1] = lines[y0:y1, x0:x1]
        warped = cv2.warpAffine(crop, m, (render.shape[1], render.shape[0]))
        img = render.copy()
        img[warped > 100] = (0, 0, 255)
        cv2.imwrite(os.path.join(out, f"overlay_{name}.png"), img)
        tiles.append(img)
    # 並べる（左上: 横、右上: 前、左下: 上、右下: 後ろ）
    def pad(a, w, h):
        return cv2.copyMakeBorder(a, 0, h - a.shape[0], 0, w - a.shape[1], cv2.BORDER_CONSTANT, value=(255, 255, 255))
    lw = max(tiles[0].shape[1], tiles[2].shape[1])
    rw = max(tiles[1].shape[1], tiles[3].shape[1])
    h1 = max(tiles[0].shape[0], tiles[1].shape[0])
    h2 = max(tiles[2].shape[0], tiles[3].shape[0])
    row1 = np.hstack([pad(tiles[0], lw, h1), pad(tiles[1], rw, h1)])
    row2 = np.hstack([pad(tiles[2], lw, h2), pad(tiles[3], rw, h2)])
    cv2.imwrite(os.path.join(out, "overlay_all.png"), np.vstack([row1, row2]))
    print("書き出した:", os.path.join(out, "overlay_all.png"))


if __name__ == "__main__":
    main()
