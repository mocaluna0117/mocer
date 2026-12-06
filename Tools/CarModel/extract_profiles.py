"""
三面図（四面図）の画像から、車の形の「輪郭の数字」と「どこが窓・ライトか」を取り出す（2026-12-06）。

使い方（numpy・opencv・pillow の入った Python で）:
    python extract_profiles.py <設定の JSON> <出力のフォルダ>

設定の JSON には、画像のどこに横・上・前・後ろの図があるか、タイヤの中心、窓やライトの中の 1 点（塗りつぶしの種）などを書く
（図ごとに Claude が画像を見て決める。例: design/out/car1_config.json）。

出すもの:
  profiles.json   … Blender で形を作るための数字（長さはすべて m。車の原点は「前後の車軸の真ん中・地面の高さ」）
  labels_<図>.png … 図ごとの「ここは何か」の画像（0 = 外、1 = ボディ、2 = ガラス、3 = 前のライト、4 = 黒い穴（グリルなど）、5 = 後ろのライト）
  check_labels.png … 上の色分けを、人が見て確かめるための画像

図どうしで縮尺が合わないことがある（AI で描いた図など）。そのときは、
  長さ・高さ … 横の図（ホイールベースを、ゲームの車の値に合わせる）
  幅 … ゲームの車の左右のタイヤの間隔（トレッド）に、タイヤの幅とフェンダーのはみ出しを足した値
を正しいとし、上・前・後ろの図は「形（割合）」だけを使う。
"""
import json
import os
import sys

import cv2
import numpy as np

LABEL_BODY, LABEL_GLASS, LABEL_LIGHT, LABEL_DARK, LABEL_TAIL = 1, 2, 3, 4, 5


def load(config_path):
    with open(config_path, encoding="utf-8") as f:
        cfg = json.load(f)
    image_path = os.path.join(os.path.dirname(config_path), cfg["image"])
    gray = cv2.imdecode(np.fromfile(image_path, dtype=np.uint8), cv2.IMREAD_GRAYSCALE)  # 日本語のファイル名でも読めるように
    if gray is None:
        sys.exit(f"画像が読めません: {image_path}")
    erase_annotations(gray, cfg.get("erase", []))
    return cfg, gray


def erase_annotations(gray, items):
    """図に書き込まれた寸法の線・点線・文字など、車でない物を白で消す（設定の erase に書いたときだけ。2026-12-07、H1〜H4 の図から）。
    元の画像は変えない（読みこんだあとの画素だけを消す）。
      {"rect": [左, 上, 右, 下]}                 … 四角の範囲を消す
      {"line": [[x, y], [x, y], ...], "width": 6} … 折れ線に沿って、その太さで消す（車の線をまたぐ点線など）"""
    for item in items:
        if "rect" in item:
            x0, y0, x1, y1 = (int(round(v)) for v in item["rect"])
            gray[y0:y1, x0:x1] = 255
        elif "line" in item:
            points = np.round(np.array(item["line"], float)).astype(np.int32).reshape(-1, 1, 2)
            cv2.polylines(gray, [points], False, 255, int(item.get("width", 6)))


def silhouette(gray, view):
    """図の外側から塗りつぶして、届かなかった所を「車」とする（線のすき間からもれないよう、線を少し太らせる）。"""
    x0, x1, y0, y1 = view["box"]
    ink = (gray[y0:y1, x0:x1] < 160).astype(np.uint8)
    for g in view.get("groundLines", []):  # 地面の線は消す（タイヤと地面の線の間が「車」にならないように）
        ink[g - y0 - 2:g - y0 + 3, :] = 0
    ink = cv2.dilate(ink, np.ones((3, 3), np.uint8))
    h, w = ink.shape
    pad = np.zeros((h + 2, w + 2), np.uint8)
    pad[1:-1, 1:-1] = ink * 255
    mask = np.zeros((h + 4, w + 4), np.uint8)
    cv2.floodFill(pad, mask, (0, 0), 128)
    car = (pad[1:-1, 1:-1] != 128).astype(np.uint8)
    car = cv2.erode(car, np.ones((3, 3), np.uint8))
    if view.get("keepLargest"):
        # 図のまわりの寸法の点線などが、車から離れた小さな島として残るので、いちばん大きなかたまり（車）だけを残す
        # （設定の図に keepLargest: true と書いたときだけ。2026-12-07、H1〜H4 の図から）
        count, labels, stats, _ = cv2.connectedComponentsWithStats(car, connectivity=8)
        if count > 2:
            biggest = 1 + int(np.argmax(stats[1:, cv2.CC_STAT_AREA]))
            car = (labels == biggest).astype(np.uint8)
    return car.astype(bool)


def region(gray, view, seed, limit):
    """線で囲まれた所（窓・ライト）を、中の 1 点から塗りつぶして取り出す。広すぎたら（線のすき間からもれた）使わない。"""
    x0, x1, y0, y1 = view["box"]
    ink = (gray[y0:y1, x0:x1] < 170).astype(np.uint8)
    ink = cv2.dilate(ink, np.ones((2, 2), np.uint8))
    h, w = ink.shape
    img = (ink * 255).astype(np.uint8)
    mask = np.zeros((h + 2, w + 2), np.uint8)
    sx, sy = seed[0] - x0, seed[1] - y0
    if img[sy, sx] != 0:
        print(f"  ! 種 {seed} が線の上にある（少しずらす）")
        return None
    cv2.floodFill(img, mask, (sx, sy), 77)
    area = img == 77
    area = cv2.dilate(area.astype(np.uint8), np.ones((3, 3), np.uint8)).astype(bool)  # 線の太さのぶん広げる
    if area.sum() > limit:
        print(f"  ! 種 {seed} の領域が広すぎる（{area.sum()} 画素）。線のすき間からもれたので使わない")
        return None
    return area


def interpolate_gaps(values, valid):
    """valid でない所を、前後の値から直線でつなぐ。"""
    idx = np.arange(len(values))
    return np.interp(idx, idx[valid], values[valid])


def main():
    cfg, gray = load(sys.argv[1])
    out = sys.argv[2]
    os.makedirs(out, exist_ok=True)
    phys = cfg["physics"]
    side, top, front, rear = cfg["side"], cfg["top"], cfg["front"], cfg["rear"]

    # ---- 縮尺: 横の図のホイールベースを、ゲームの車に合わせる ----
    (fx, fy), (rx, ry) = side["wheels"]
    s = phys["wheelbase"] / (rx - fx)                                # 1 画素 = s [m]
    x_mid = (fx + rx) / 2
    # 横の図が、縦と横で違う割合で描かれていることがある（タイヤが横長の楕円に見える。AI で描いた図など）。
    # 設定に tireRadiusPxV（タイヤの縦の半径の画素）があれば、タイヤが丸くなるように縦の縮尺を直す
    s_v = s * side["tireRadiusPx"] / side["tireRadiusPxV"] if "tireRadiusPxV" in side else s
    # 描いたタイヤは、ゲームのタイヤより小さいことがある。タイヤの中心の高さをゲームに合わせるため、車体を持ち上げる
    wheel_center_px = side["ground"] - (fy + ry) / 2
    raise_m = phys["tireRadius"] - wheel_center_px * s_v
    print(f"縮尺 {s * 1000:.3f} mm/画素（縦 {s_v * 1000:.3f}）  描いたタイヤの半径 {side['tireRadiusPx'] * s:.3f} m（ゲーム {phys['tireRadius']} m）  車体を {raise_m * 100:.1f} cm 上げる")

    def Y(x):  # 画像の横の位置 → 車の前後（前が +）
        return (x_mid - np.asarray(x, float)) * s

    def Z(y):  # 画像の縦の位置 → 高さ
        return (side["ground"] - np.asarray(y, float)) * s_v + raise_m

    # ---- 横の図: 前後の各位置での、上の線と下の線 ----
    sil = {}
    for name in ("side", "top", "front", "rear"):
        sil[name] = silhouette(gray, cfg[name])
    sx0, _, sy0, _ = side["box"]
    xs = np.arange(side["front"], side["rear"] + 1)
    z_top = np.zeros(len(xs))
    z_bot = np.zeros(len(xs))
    bot_valid = np.ones(len(xs), bool)
    deck = np.array(side["rearDeck"], float)
    over = np.array(side["topOverride"], float) if "topOverride" in side else None
    for i, x in enumerate(xs):
        col = np.where(sil["side"][:, x - sx0])[0]
        if len(col) == 0:
            bot_valid[i] = False
            continue
        top_y = col.min() + sy0
        if x >= deck[0, 0]:  # 羽（リアウイング）の所は、トランクの線（設定の rearDeck）を使う
            top_y = np.interp(x, deck[:, 0], deck[:, 1])
        if over is not None and over[0, 0] <= x <= over[-1, 0]:
            # 屋根の無い車: フロントガラス・ロールバーの所は、ドアの上の縁の線（設定の topOverride）を使う（2026-12-06、Kogarashi S）
            top_y = np.interp(x, over[:, 0], over[:, 1])
        z_top[i] = top_y
        z_bot[i] = col.max() + sy0
        for wx, _ in side["wheels"]:  # タイヤの所は、ボディの下の線がわからないので、前後からつなぐ
            if abs(x - wx) < side["wheelSkip"]:
                bot_valid[i] = False
    z_bot = interpolate_gaps(z_bot, bot_valid)
    # ボディの下の線の高さ [m]。描いたタイヤがゲームより大きい図では、車体を下げるので（raise がマイナス）、
    # 地面すれすれに描いた横の板やリップが、地面の高さ（0m）まで下がった。設定に minGroundClearance があれば、
    # それより下は持ち上げる（2026-12-06。1 台目は設定に無いので今のまま。1 台目のいちばん低い所は 0.052m）
    bottom_m = Z(z_bot)
    if "minGroundClearance" in cfg:
        low = bottom_m < cfg["minGroundClearance"]
        if low.any():
            print(f"ボディの下を {cfg['minGroundClearance']} m まで持ち上げた所: {low.sum()} か所（いちばん低かったのは {bottom_m.min():.3f} m）")
        bottom_m = np.maximum(bottom_m, cfg["minGroundClearance"])
    print(f"長さ {(xs[-1] - xs[0]) * s:.3f} m  高さ {Z(z_top.min()):.3f} m")

    # ---- 上の図: 前後の各位置での幅（いちばん広い所を 1 とした割合） ----
    tx0, _, ty0, _ = top["box"]
    t_cols = np.arange(top["front"], top["rear"] + 1)
    half = np.zeros(len(t_cols))
    valid = np.ones(len(t_cols), bool)
    for i, x in enumerate(t_cols):
        col = np.where(sil["top"][:, x - tx0])[0]
        if len(col) == 0 or any(a <= x <= b for a, b in top["skipX"]):  # ドアミラーの所は使わない
            valid[i] = False
            continue
        half[i] = (col.max() - col.min()) / 2
    half = interpolate_gaps(half, valid)
    plan = half / half.max()
    # 上の図の前後を、横の図の前後に合わせる（長さの割合だけを使う）
    u_top = (t_cols - top["front"]) / (top["rear"] - top["front"])
    u_side = (xs - side["front"]) / (side["rear"] - side["front"])
    plan_at_side = np.interp(u_side, u_top, plan)

    # ---- 前・後ろの図の「屋根」の行 ----
    # 前・後ろの図の行は、地面の行 → 0m、roof の行 → 車の高さ（height）として高さに直す（build_car.py の view_point と断面の形）。
    # 屋根の無い車（Kogarashi S）は、車の高さ（座席の後ろのカバーの上）の所に、前・後ろの図では何も描いていない（フロントガラスが見える）。
    # 設定に anchor: [その図の行, 横の図の行]（両方の図に描いてある物。ライトの真ん中など）があれば、その 2 つが同じ高さになるように
    # roof の行を計算する（その上の、ボディでない行は skipY で飛ばす）。2026-12-06
    height_m = float(Z(z_top.min()))
    for name in ("front", "rear"):
        v = cfg[name]
        if "anchor" in v:
            view_row, side_row = v["anchor"]
            v["roof"] = int(round(v["ground"] - (v["ground"] - view_row) * height_m / float(Z(side_row))))
            print(f"{name} の図の roof の行: {v['roof']:.1f}（{view_row} の行 = 横の図の {side_row} の行 = {float(Z(side_row)):.3f} m）")

    # ---- 前・後ろの図: 高さごとの幅（断面の形。いちばん広い所を 1 とした割合） ----
    def template(view, name):
        vx0, vx1, vy0, _ = view["box"]
        rows = np.arange(view["roof"], view["ground"] + 1)
        cx = None
        widths = np.zeros(len(rows))
        ok = np.ones(len(rows), bool)
        for i, y in enumerate(rows):
            row = np.where(sil[name][y - vy0, :])[0] + vx0
            if len(row) == 0 or any(a <= y <= b for a, b in view.get("skipY", [])):  # ミラー・羽の高さは使わない
                ok[i] = False
                continue
            widths[i] = (row.max() - row.min()) / 2
            if cx is None and y > view["roof"] + 3:
                cx = (row.max() + row.min()) / 2
        widths = interpolate_gaps(widths, ok)
        t = (view["ground"] - rows) / (view["ground"] - view["roof"])  # 0 = 地面、1 = 屋根
        order = np.argsort(t)
        return t[order], widths[order] / widths.max()

    tf, wf = template(front, "front")
    tr, wr = template(rear, "rear")

    # 幅: ゲームの車のタイヤの外側に、フェンダーのはみ出しを足す
    tire_outer = max(phys["trackFront"], phys["trackRear"]) / 2 + phys["tireWidth"] / 2
    half_width = tire_outer + cfg["fenderOverhang"]
    print(f"幅 {half_width * 2:.3f} m（タイヤの外側 {tire_outer * 2:.3f} m + はみ出し）")

    # ---- 窓・ライトの場所（図ごとの色分けの画像） ----
    views_out = {}
    regions = []
    preview = cv2.cvtColor(gray, cv2.COLOR_GRAY2BGR)
    colors = {LABEL_GLASS: (255, 160, 60), LABEL_LIGHT: (0, 220, 255), LABEL_DARK: (60, 60, 60), LABEL_TAIL: (40, 40, 230)}
    for name in ("side", "top", "front", "rear"):
        view = cfg[name]
        x0, x1, y0, y1 = view["box"]
        lab = sil[name].astype(np.uint8) * LABEL_BODY
        limit = sil[name].sum() * 0.3
        for key, code in (("glassSeeds", LABEL_GLASS), ("lightSeeds", LABEL_LIGHT), ("tailSeeds", LABEL_TAIL)):
            for seed in view.get(key, []):
                area = region(gray, view, seed, limit)
                if area is not None:
                    lab[area & sil[name]] = code
        # 中に細かい線が多い所（ライト）は、塗りつぶしではなく、外の縁をなぞった多角形で決める
        # glassPolys: 塗りつぶせないガラス（黒く塗って描いてあるピラーなど。2026-12-06 から）
        for key, code in (("glassPolys", LABEL_GLASS), ("lightPolys", LABEL_LIGHT), ("tailPolys", LABEL_TAIL), ("darkPolys", LABEL_DARK)):
            for poly in view.get(key, []):
                pts = (np.array(poly, np.int32) - [x0, y0]).reshape(-1, 1, 2)
                area = np.zeros_like(lab)
                cv2.fillPoly(area, [pts], 1)
                lab[(area > 0) & sil[name]] = code
        for rx0, ry0, rx1, ry1 in view.get("darkRects", []):
            lab[ry0 - y0:ry1 - y0, rx0 - x0:rx1 - x0] = np.where(sil[name][ry0 - y0:ry1 - y0, rx0 - x0:rx1 - x0], LABEL_DARK, 0)
        cv2.imwrite(os.path.join(out, f"labels_{name}.png"), lab * 50)
        # 窓・ライトの縁を、なめらかな多角形にする（Blender で、ボディの面をこの線で切るため）
        for code in (LABEL_GLASS, LABEL_LIGHT, LABEL_DARK, LABEL_TAIL):
            contours, _ = cv2.findContours((lab == code).astype(np.uint8), cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_NONE)
            for c in contours:
                if cv2.contourArea(c) < 25:
                    continue
                pts = c[:, 0, :].astype(float)
                k = 5  # 縁のがたつき（画素の段差）をならす
                pad = np.concatenate([pts[-k:], pts, pts[:k]])
                kernel = np.ones(2 * k + 1) / (2 * k + 1)
                smooth = np.stack([np.convolve(pad[:, 0], kernel, "valid"), np.convolve(pad[:, 1], kernel, "valid")], axis=1)
                # 線を減らすときの、元の線からのずれの許し [画素]。0.6 だと、小さな丸いランプ（半径 9 画素）が
                # 8 角形になったので、設定に "fineRegions": true があれば、小さい形ほど細かくする（2026-12-06。1 台目は今のまま）
                eps = 0.6
                if cfg.get("fineRegions"):
                    eps = min(0.6, 0.012 * np.sqrt(cv2.contourArea(c)))
                simple = cv2.approxPolyDP(smooth.astype(np.float32).reshape(-1, 1, 2), eps, True)[:, 0, :]
                regions.append({"view": name, "label": int(code), "points": (simple + [x0, y0]).round(2).tolist()})
        tint = preview[y0:y1, x0:x1]
        for code, c in colors.items():
            tint[lab == code] = (0.5 * tint[lab == code] + 0.5 * np.array(c)).astype(np.uint8)
        views_out[name] = {"box": view["box"]}

    cv2.imwrite(os.path.join(out, "check_labels.png"), preview)

    # 画像の位置と、車の座標のつなぎ方（Blender で、面がどの図のどこに当たるかを調べるため）
    views_out["side"].update({"xMid": x_mid, "ground": side["ground"], "scale": s, "scaleV": s_v, "raise": raise_m})
    # 上の図: 前後は横の図の長さに合わせ、左右は幅（half_width）に合わせる
    t_center = None
    col_mid = np.where(sil["top"][:, (top["front"] + top["rear"]) // 2 - tx0])[0]
    t_center = (col_mid.max() + col_mid.min()) / 2 + ty0
    views_out["top"].update({"front": top["front"], "rear": top["rear"], "centerY": float(t_center), "halfPx": float(half.max())})
    for name in ("front", "rear"):
        v = cfg[name]
        vx0, _, vy0, _ = v["box"]
        row = np.where(sil[name][v["ground"] - 20 - vy0, :])[0] + vx0
        views_out[name].update({"centerX": float((row.max() + row.min()) / 2), "halfPx": float((row.max() - row.min()) / 2),
                                "ground": v["ground"], "roof": v["roof"]})

    profiles = {
        "car": cfg["car"],
        "physics": phys,
        "halfWidth": half_width,
        "stationsY": Y(xs).tolist(),           # 前から後ろへ
        "zTop": Z(z_top).tolist(),
        "zBottom": bottom_m.tolist(),
        "plan": plan_at_side.tolist(),          # その位置の幅の割合（いちばん広い所 = 1）
        "frontTemplate": {"t": tf.tolist(), "w": wf.tolist()},
        "rearTemplate": {"t": tr.tolist(), "w": wr.tolist()},
        "height": float(Z(z_top.min())),
        "wheelsY": [float(Y(fx)), float(Y(rx))],
        "views": views_out,
        "regions": regions,
        # 図の中の線から作る、へこみ・出っぱり・すじと、別の部品の位置（設定に書いた画素のまま渡す。build_car.py が車の座標に直す）
        "features": cfg.get("features", []),
        "parts": cfg.get("parts", {}),
    }
    with open(os.path.join(out, "profiles.json"), "w", encoding="utf-8") as f:
        json.dump(profiles, f, ensure_ascii=False, indent=1)
    print("書き出した:", os.path.join(out, "profiles.json"))


if __name__ == "__main__":
    main()
