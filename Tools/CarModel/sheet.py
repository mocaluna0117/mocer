"""
いくつかの画像を、番号と名前を付けて 1 枚に並べる（見比べるため。2026-12-06）。

使い方: python sheet.py <出す画像> <横に並べる数> <名前>=<画像> [<名前>=<画像> ...]
例:     python sheet.py wings.png 2 "1 図のウイング（後ろから）"=render_wingset_1_chase.png ...
"""
import sys

from PIL import Image, ImageDraw, ImageFont

FONT = "/System/Library/Fonts/ヒラギノ角ゴシック W6.ttc"  # macOS の日本語の文字


def main():
    out, cols = sys.argv[1], int(sys.argv[2])
    items = [a.split("=", 1) for a in sys.argv[3:]]
    images = [(label, Image.open(path).convert("RGB")) for label, path in items]
    w = max(im.width for _, im in images)
    h = max(im.height for _, im in images)
    band = max(28, h // 14)  # 名前を書く帯の高さ
    rows = (len(images) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * w, rows * (h + band)), (255, 255, 255))
    draw = ImageDraw.Draw(sheet)
    font = ImageFont.truetype(FONT, int(band * 0.62))
    for i, (label, im) in enumerate(images):
        x, y = (i % cols) * w, (i // cols) * (h + band)
        draw.text((x + 10, y + band * 0.15), label, fill=(20, 20, 20), font=font)
        sheet.paste(im, (x, y + band))
    sheet.save(out)
    print("書き出した:", out)


if __name__ == "__main__":
    main()
