"""
図の一部を拡大して、画素の目盛り（方眼の線と数字）を重ねた画像を作る（2026-12-06）。
設定の JSON に書く画素の位置（タイヤの中心・ライトの縁・ドアの線など）を、Claude が画像を見て読み取るための道具。

使い方（pillow の入った Python で）:
    python grid.py <図の画像> <左> <上> <右> <下> <倍率> <出す画像> [目盛りの間隔]

  例: python grid.py "design/スポーツカー五車種の設計図シート.png" 190 20 680 200 3 design/out/tsumuji/grid_side.png 10
  → 横 190〜680・縦 20〜200 の所を 3 倍にし、10 画素ごとに細い線、50 画素ごとに太い線と数字を書く
"""
import sys

from PIL import Image, ImageDraw


def main():
    src, x0, y0, x1, y1, scale, out = sys.argv[1], *map(int, sys.argv[2:6]), int(sys.argv[6]), sys.argv[7]
    step = int(sys.argv[8]) if len(sys.argv) > 8 else 10
    image = Image.open(src).convert("RGB").crop((x0, y0, x1, y1))
    image = image.resize(((x1 - x0) * scale, (y1 - y0) * scale), Image.LANCZOS)
    draw = ImageDraw.Draw(image, "RGBA")
    # 縦の線（横の位置）
    for x in range((x0 // step + 1) * step, x1, step):
        major = x % 50 == 0
        px = (x - x0) * scale
        draw.line([(px, 0), (px, image.height)], fill=(255, 0, 0, 150) if major else (0, 120, 255, 60), width=1)
        if major:
            draw.text((px + 2, 2), str(x), fill=(255, 0, 0, 255))
            draw.text((px + 2, image.height - 12), str(x), fill=(255, 0, 0, 255))
    # 横の線（縦の位置）
    for y in range((y0 // step + 1) * step, y1, step):
        major = y % 50 == 0
        py = (y - y0) * scale
        draw.line([(0, py), (image.width, py)], fill=(255, 0, 0, 150) if major else (0, 120, 255, 60), width=1)
        if major:
            draw.text((2, py + 2), str(y), fill=(255, 0, 0, 255))
            draw.text((image.width - 30, py + 2), str(y), fill=(255, 0, 0, 255))
    image.save(out)
    print("書き出した:", out, image.size)


if __name__ == "__main__":
    main()
