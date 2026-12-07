"""
Blender で、三面図から取り出した数字（extract_profiles.py の profiles.json）から車の 3D モデルを作る（2026-12-06、1 台目の試し）。

使い方:
    Blender -b --factory-startup -P build_car.py -- <profiles.json のフォルダ> [--render] [--fbx <書き出す FBX のパス>]

作るもの（このフォルダの中）:
  car.blend        … Blender のファイル（ユーザーも開いて見られる）
  render_*.png     … 確かめるための画像（--render のとき）。横・前・後ろ・上はまっすぐ見た図（三面図と重ねるため）、ほかは斜めから
  renders.json     … まっすぐ見た図の、カメラの位置と 1 画素の大きさ（overlay.py が三面図と重ねるのに使う）
  --fbx のパス     … ゲーム（Unity）に入れる FBX（export_fbx を見る）

車の座標（Blender）: X = 右、Y = 前、Z = 上。原点は「前後の車軸の真ん中・地面の高さ」（ゲームの車と同じ）。

形の作り方（最初の試し。荒い形で、全体の見え方を確かめる）:
  1. 前から後ろへ、2cm ごとに「断面」を作る。断面の高さは横の図の上の線と下の線、幅は上の図の幅、
     断面の形（高さごとの幅の割合）は前の図（前半）と後ろの図（後半）から
  2. 断面をつないで、右半分の面を作り、左右に写す（ミラー）
  3. タイヤの所を、ゲームのタイヤの大きさに合わせて丸く切り抜く（ブーリアン）
  4. 図の線（窓・ライト・グリルの縁と、設定の features）でボディの面を切り、内側の面の材料を替えて、
     押しこむ（へこみ・パネルのすき間）か、押し出す（オーバーフェンダー）
  5. 別の部品（ホイール・ブレーキ・ミラー・ウイング・マフラー・レンズ・インタークーラー・リベット・スプリッター・
     カナード・サイドスカート）を足す。ボディの面の上に置く物は、ボディに光線を当てて面の位置を調べる
"""
import json
import math
import os
import sys

import bpy
import bmesh
import numpy as np
from mathutils import Vector
from mathutils.geometry import tessellate_polygon

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = os.path.abspath(ARGS[0])
RENDER = "--render" in ARGS
FBX = os.path.abspath(ARGS[ARGS.index("--fbx") + 1]) if "--fbx" in ARGS else None

with open(os.path.join(OUT, "profiles.json"), encoding="utf-8") as f:
    P = json.load(f)
PHYS = P["physics"]
HALF_W = P["halfWidth"]
HEIGHT = P["height"]
# 1 台目（Kaze 200T）は、設定に書いていない部品の位置を、この中の値（1 台目の図の画素）で決めている。
# 2 台目からは、その値を使うと別の車の図の場所を指してしまうので、書き忘れたら止める（2026-12-06）
FIRST_CAR = P.get("car") == "Kaze 200T"
# ボディの断面の角（横の面と上の面の境目＝肩、窓の下の線など）を、細い丸みのまま残すか。
# 2026-12-07 に試し、2026-12-08 にユーザーが「くっきりさせる方向でいいです」と決めたので、いまは標準。
# 前の丸い形に戻して比べるときは CAR_CRISP=0 で動かす
CRISP = os.environ.get("CAR_CRISP", "1") != "0"


def part_config(key, first_car_value):
    """設定の parts.<key>。無ければ、1 台目は first_car_value、2 台目からは止める（書き忘れに気づくように）。"""
    value = P.get("parts", {}).get(key)
    if value is not None:
        return value
    if FIRST_CAR:
        return first_car_value
    raise SystemExit(f"[CAR] 設定（config.json）の parts.{key} が無い。2 台目からは、図を見て書くこと")

STATION_STEP = 0.02   # 断面の間隔 [m]
SIDE_POINTS = 26      # 断面の横の面の点の数
TOP_POINTS = 12       # 断面の上の面の点の数
RING = 56             # 断面 1 つ（右半分）の点の数（並べ直したあと）
ARCH_GAP = 0.03       # タイヤとフェンダーのすき間 [m]


# =====================================================================================
# 形の数字
# =====================================================================================

def gaussian(values, sigma):
    """数字の並びを、なめらかにする（図の画素の段差で、ボディの面がでこぼこしないように）。"""
    values = np.asarray(values, float)
    r = int(sigma * 3)
    k = np.exp(-0.5 * (np.arange(-r, r + 1) / sigma) ** 2)
    k /= k.sum()
    pad = np.concatenate([np.full(r, values[0]), values, np.full(r, values[-1])])
    return np.convolve(pad, k, "valid")


SMOOTH = 4.0  # なめらかにする幅（図の画素。約 1.7cm）
ys_src = np.array(P["stationsY"])           # 前（+）から後ろ（-）へ
order = np.argsort(ys_src)
def along(key):
    data = gaussian(P[key], SMOOTH)
    return lambda y: float(np.interp(y, ys_src[order], data[order]))
z_top, z_bot, plan = along("zTop"), along("zBottom"), along("plan")
z_top_fn = z_top
Y_FRONT, Y_REAR = float(ys_src.max()), float(ys_src.min())

tf, wf = np.array(P["frontTemplate"]["t"]), gaussian(P["frontTemplate"]["w"], 2.0)
tr, wr = np.array(P["rearTemplate"]["t"]), gaussian(P["rearTemplate"]["w"], 2.0)


def smoothstep(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


FENDER_FADE = 0.10   # オーバーフェンダーの線の外側で、これだけ離れる間に、もとの形へ戻す [m]


def side_poly(points):
    """横の図の画素の多角形 → (Y, Z) [m] の点の並び。"""
    v = P["views"]["side"]
    return [((v["xMid"] - px) * v["scale"], (v["ground"] - py) * v.get("scaleV", v["scale"]) + v["raise"]) for px, py in points]


# オーバーフェンダー（ボルトで留める、張り出したフェンダー）。図の横の線で囲んだ所。
# (深さ, 多角形, (後ろの端のぼかし, 前の端のぼかし), 前後の範囲)
FLARES = []
for _f in P.get("features", []):
    if _f["kind"] == "flare":
        _poly = side_poly(_f["points"])
        _ys = [q[0] for q in _poly]
        FLARES.append((_f["depth"], _poly, tuple(_f.get("fade", [0.12, 0.12])), (min(_ys), max(_ys))))
LEADS = []  # FLARES と同じ順の、前のふちの辺（leading_edges。関数があとで定義されるので、main の前に作る）


def poly_distance(poly, y, z):
    """横から見た点 (y, z) から、多角形までの距離 [m]。内側なら 0。"""
    inside_ = False
    best = 1e9
    for (y1, z1), (y2, z2) in zip(poly, poly[1:] + poly[:1]):
        if (z1 > z) != (z2 > z) and y < (y2 - y1) * (z - z1) / (z2 - z1) + y1:
            inside_ = not inside_
        dy, dz = y2 - y1, z2 - z1
        t = min(1.0, max(0.0, ((y - y1) * dy + (z - z1) * dz) / (dy * dy + dz * dz + 1e-12)))
        best = min(best, math.hypot(y - (y1 + t * dy), z - (z1 + t * dz)))
    return 0.0 if inside_ else best


LEAD_FADE = 0.12   # オーバーフェンダーの前のふち（前を向いた線）では段差を 0 にし、これだけ内側までに元の段差へ [m]


def leading_edges(poly):
    """多角形の辺のうち、外向きの向きが前（+Y）を向いた辺（前のふち）。横の図で、前から見える段差になる所。"""
    # 多角形の回る向き（面積の符号）で、外向きを決める
    area = sum(y1 * z2 - y2 * z1 for (y1, z1), (y2, z2) in zip(poly, poly[1:] + poly[:1])) / 2
    edges = []
    for (y1, z1), (y2, z2) in zip(poly, poly[1:] + poly[:1]):
        dy, dz = y2 - y1, z2 - z1
        length = math.hypot(dy, dz) + 1e-12
        ny, nz = (dz / length, -dy / length) if area > 0 else (-dz / length, dy / length)
        if ny > 0.45 and min(z1, z2) > 0.05:  # 下の端（地面の高さ）の辺は除く
            edges.append(((y1, z1), (y2, z2)))
    return edges


def segment_distance(edges, y, z):
    best = 1e9
    for (y1, z1), (y2, z2) in edges:
        dy, dz = y2 - y1, z2 - z1
        t = min(1.0, max(0.0, ((y - y1) * dy + (z - z1) * dz) / (dy * dy + dz * dz + 1e-12)))
        best = min(best, math.hypot(y - (y1 + t * dy), z - (z1 + t * dz)))
    return best


def flare_weights(y, z):
    """
    オーバーフェンダーごとに (深さ, 効き 0〜1) を返す。効き = 前後の端のぼかし × 線からの近さ。
    線の内側は 1、線の外側は FENDER_FADE 離れるまでに 0。高さで一律に切らず、図の線の形に沿って消すので、
    フェンダーの上の面も、ドアの後ろも、線の形のままなめらかになる（2026-12-06 に直した。前は前後と高さを別々に
    切っていたので、範囲のずれた所にこぶやくぼみができ、映りこみが波打っていた）
    """
    out = []
    for depth, poly, (fade_rear, fade_front), (ya, yb) in FLARES:
        if not (ya - FENDER_FADE < y < yb + FENDER_FADE):
            out.append((depth, 0.0))
            continue
        band = smoothstep(ya, ya + fade_rear, y) * smoothstep(yb, yb - fade_front, y)
        near = smoothstep(FENDER_FADE, 0.0, poly_distance(poly, y, z))
        out.append((depth, band * near))
    return out


def fender(y, z):
    """タイヤの近くで、どれだけフェンダーを張り出すか（0〜1）。オーバーフェンダーの線の内側は、上から見てタイヤを覆う幅にする。"""
    if FLARES:
        return max(w for _, w in flare_weights(y, z))
    # オーバーフェンダーの無い車: タイヤの上の端より少し上まで、タイヤを覆う幅にする
    arch_r = PHYS["tireRadius"] + ARCH_GAP
    arch_top = PHYS["tireRadius"] + arch_r
    best = 0.0
    for yw in (PHYS["wheelbase"] / 2, -PHYS["wheelbase"] / 2):
        along_y = smoothstep(arch_r + 0.22, arch_r - 0.02, abs(y - yw))
        below_top = smoothstep(arch_top + 0.10, arch_top - 0.02, z)
        best = max(best, along_y * below_top)
    return best


def lead_factor(index, y, z):
    """前のふちからの近さで、段差を消す割合（ふちの上で 0、LEAD_FADE 内側で 1）。前から見て白い線に見えないように（2026-12-06）。"""
    if not LEADS or not LEADS[index]:
        return 1.0
    return smoothstep(0.0, LEAD_FADE, segment_distance(LEADS[index], y, z))


def flare_inset(y, z):
    """
    オーバーフェンダーを出っぱらせるために、先にボディをどれだけ内側へ下げておくか [m]。
    フェンダーの所（図の線の内側）は、あとで同じだけ外へ押し出して、もとの幅（図の幅）に戻す。
    すると、線の外側（フェンダーの上や、バンパー）との間に段差ができる。前後の端では 0 に近づけて、なめらかに消す。
    線から離れると、張り出し（fender）と同じ割合で消す（張り出しより先に段差だけが消えて、くぼみができないように）
    """
    return max([d * w * (lead_factor(i, y, z) if w > 0 else 1.0) for i, (d, w) in enumerate(flare_weights(y, z))] + [0.0])


def section_width(y, z, with_flare=False):
    """前後の位置 y・高さ z での、右半分の幅 [m]。with_flare = True なら、オーバーフェンダーの外側の面の幅（図の幅）。"""
    t = z / HEIGHT
    front = float(np.interp(t, tf, wf))
    rear = float(np.interp(t, tr, wr))
    k = smoothstep(0.3, -0.8, y)  # 前の方は前の図、後ろの方は後ろの図の形（真ん中でまぜる）
    w = HALF_W * plan(y) * (front * (1 - k) + rear * k)
    # タイヤの所は、上から見てタイヤがはみ出さないように、フェンダーを張り出す（ワイドボディのオーバーフェンダーの形）
    w = w + max(0.0, HALF_W - w) * fender(y, z)
    return w if with_flare else w - flare_inset(y, z)


def chaikin(points, iterations=2):
    """角を少し丸める（両端は動かさない）。"""
    pts = points
    for _ in range(iterations):
        new = [pts[0]]
        for a, b in zip(pts[:-1], pts[1:]):
            new.append(a * 0.75 + b * 0.25)
            new.append(a * 0.25 + b * 0.75)
        new.append(pts[-1])
        pts = new
    return pts


def resample(points, n):
    """点の並びを、長さに沿って等しい間隔の n 個に並べ直す。"""
    pts = np.array(points)
    seg = np.linalg.norm(np.diff(pts, axis=0), axis=1)
    s = np.concatenate([[0], np.cumsum(seg)])
    target = np.linspace(0, s[-1], n)
    return np.stack([np.interp(target, s, pts[:, 0]), np.interp(target, s, pts[:, 1])], axis=1)


def section(y):
    """1 つの断面（右半分）。下の真ん中から、横を通って、上の真ん中まで。点は (x, z)。"""
    zt, zb = z_top(y), z_bot(y)
    h = max(zt - zb, 0.01)
    crown = min(0.05, 0.12 * h)        # 上の面のふくらみ（真ん中が高い）
    floor_round = min(0.04, 0.15 * h)  # 下の角の丸み
    pts = [np.array([0.0, zb])]
    w0 = section_width(y, zb + floor_round)
    pts.append(np.array([w0 * 0.85, zb]))
    for k in range(SIDE_POINTS):
        z = zb + floor_round + (zt - crown - zb - floor_round) * k / (SIDE_POINTS - 1)
        pts.append(np.array([section_width(y, z), z]))
    w_top = pts[-1][0]
    for k in range(1, TOP_POINTS + 1):
        x = w_top * (1 - k / TOP_POINTS)
        pts.append(np.array([x, zt - crown * (x / max(w_top, 1e-4)) ** 2]))
    pts = chaikin(pts, 1 if CRISP else 2)
    return resample(pts, RING)


# =====================================================================================
# ボディ
# =====================================================================================

def build_body():
    stations = np.arange(Y_FRONT, Y_REAR, -STATION_STEP)
    stations = np.append(stations, Y_REAR)
    mesh = bpy.data.meshes.new("Body")
    bm = bmesh.new()
    rings = []
    for y in stations:
        sec = section(y)
        rings.append([bm.verts.new((float(x), float(y), float(z))) for x, z in sec])
    for a, b in zip(rings[:-1], rings[1:]):
        for i in range(RING - 1):
            bm.faces.new((a[i], a[i + 1], b[i + 1], b[i]))
    # 前と後ろのふた: 真ん中の線（x = 0）の点と、断面のふちをつなぐ
    for ring, flip in ((rings[0], False), (rings[-1], True)):
        center = bm.verts.new((0.0, ring[0].co.y, (ring[0].co.z + ring[-1].co.z) / 2))
        for i in range(RING - 1):
            tri = (ring[i], ring[i + 1], center) if not flip else (ring[i + 1], ring[i], center)
            bm.faces.new(tri)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if CRISP:
        # 前後の向き（断面と断面の間）だけをならす。断面ごとの細かい差で、映りこみに縦のすじが出ないように。
        # 断面の中の向きはほとんどならさないので、肩や窓の下の線の角は、細い丸みのまま残る
        co = np.array([[tuple(v.co) for v in ring] for ring in rings])  # (断面の数, RING, 3)
        for _ in range(8):
            co[1:-1] = co[1:-1] * 0.5 + (co[:-2] + co[2:]) * 0.25
        # 断面の中は 1 回だけ軽く（図の画素のがたつきを消す）。下と上の真ん中の点（x = 0）は動かさない
        co[:, 1:-1] = co[:, 1:-1] * 0.5 + (co[:, :-2] + co[:, 2:]) * 0.25
        for ring, c in zip(rings, co):
            for v, p in zip(ring, c):
                v.co = Vector((float(p[0]), float(p[1]), float(p[2])))
        for ring in rings:
            ring[0].co.x = 0.0
            ring[-1].co.x = 0.0
    else:
        # 面を少しならす（断面ごとの細かい差で、映りこみに縦のすじが出ないように）。真ん中の線（x = 0）の点は、x を動かさない
        for _ in range(6):
            bmesh.ops.smooth_vert(bm, verts=bm.verts, factor=0.5, mirror_clip_x=True, clip_dist=0.0005,
                                  use_axis_x=True, use_axis_y=True, use_axis_z=True)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("Body", mesh)
    bpy.context.scene.collection.objects.link(obj)
    # 左右に写す（真ん中の点はつなげる）
    mirror = obj.modifiers.new("Mirror", "MIRROR")
    mirror.use_axis[0] = True
    mirror.use_clip = True
    mirror.use_mirror_merge = True
    mirror.merge_threshold = 0.001
    apply_modifiers(obj)
    return obj


def apply_modifiers(obj):
    bpy.context.view_layer.objects.active = obj
    for m in list(obj.modifiers):
        bpy.ops.object.modifier_apply(modifier=m.name)


def wheel_positions():
    yf, yr = PHYS["wheelbase"] / 2, -PHYS["wheelbase"] / 2
    r = PHYS["tireRadius"]
    return [(PHYS["trackFront"] / 2, yf, r), (-PHYS["trackFront"] / 2, yf, r),
            (PHYS["trackRear"] / 2, yr, r), (-PHYS["trackRear"] / 2, yr, r)]


def cut_wheel_arches(body, well_material):
    """タイヤの所を丸く切り抜く（ゲームのタイヤ + すき間の半径）。切った面は、タイヤハウスの黒い材料になる。"""
    radius = PHYS["tireRadius"] + ARCH_GAP
    bm = bmesh.new()
    for x, y, z in wheel_positions():
        inner, outer = 0.42, 1.4  # 車の真ん中から、どこからどこまでを切るか [m]
        x0 = inner if x > 0 else -outer
        x1 = outer if x > 0 else -inner
        geom = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=48,
                                     radius1=radius, radius2=radius, depth=abs(x1 - x0))
        verts = geom["verts"]
        # 円柱は Z 向きに作られるので、X 向きに倒して、車輪の位置へ動かす
        bmesh.ops.rotate(bm, verts=verts, cent=(0, 0, 0), matrix=__import__("mathutils").Matrix.Rotation(math.pi / 2, 3, "Y"))
        bmesh.ops.translate(bm, verts=verts, vec=((x0 + x1) / 2, y, z))
    mesh = bpy.data.meshes.new("ArchCutter")
    bm.to_mesh(mesh)
    bm.free()
    cutter = bpy.data.objects.new("ArchCutter", mesh)
    bpy.context.scene.collection.objects.link(cutter)
    cutter.data.materials.append(well_material)
    mod = body.modifiers.new("Arches", "BOOLEAN")
    mod.operation = "DIFFERENCE"
    mod.solver = "EXACT"
    mod.object = cutter
    mod.material_mode = "TRANSFER"
    apply_modifiers(body)
    bpy.data.objects.remove(cutter)


# =====================================================================================
# 窓・ライト・へこみ・すじ（図の線でボディの面を切ってから、内側の面の材料を替え、押しこむ・押し出す）
# =====================================================================================

LABEL_NAMES = {2: "Glass", 3: "Headlight", 4: "Dark", 5: "Taillight"}
# 図の色分け（窓・ライト・グリル）ごとの、へこませる深さ [m] と、へこみの壁の材料。
# 深さは図からは決まらないので、Claude が実際の車をもとに決めた値
LABEL_DEPTH = {"Glass": 0.006, "Headlight": 0.015, "Taillight": 0.012, "Dark": 0.05}
LABEL_WALL = {"Glass": "Gap", "Headlight": "LightHousing", "Taillight": "LightHousing", "Dark": "Dark"}
GROOVE_WIDTH, GROOVE_DEPTH = 0.006, 0.005  # パネルのすき間（ドアの線など）の幅と深さ [m]


def view_point(view, px, py):
    """図の画素 → その図の面の上の 2 つの座標（横: (Y, Z)、上: (X, Y)、前・後ろ: (X, Z)）。"""
    v = P["views"][view]
    if view == "side":
        return ((v["xMid"] - px) * v["scale"], (v["ground"] - py) * v.get("scaleV", v["scale"]) + v["raise"])
    if view == "top":
        u = (px - v["front"]) / (v["rear"] - v["front"])
        return ((v["centerY"] - py) / v["halfPx"] * HALF_W, Y_FRONT - u * (Y_FRONT - Y_REAR))
    sign = -1.0 if view == "front" else 1.0
    return (sign * (px - v["centerX"]) / v["halfPx"] * HALF_W, (v["ground"] - py) / (v["ground"] - v["roof"]) * HEIGHT)


def ribbon(points, width):
    """折れ線を、幅 width の細い多角形にする（パネルのすき間の線）。"""
    pts = np.asarray(points, float)
    left, right = [], []
    for i in range(len(pts)):
        t = pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]
        t = t / (np.linalg.norm(t) + 1e-9)
        n = np.array([-t[1], t[0]]) * width / 2
        left.append(pts[i] + n)
        right.append(pts[i] - n)
    return left + right[::-1]


def view_ranges(view):
    """図ごとの (奥行きの範囲, 向き) のリスト。横の図は左右の両側に使う。"""
    if view == "side":
        return [((0.15, 1.5), 1), ((-1.5, -0.15), -1)]
    if view == "top":
        # 上の図で形を変えるのは、この高さより上の面だけ。1 台目は 0.65m。低い車（ボンネットやエンジンのふたが
        # 0.65m より下になる車）もあるので、2 台目からは 0.45m（2026-12-06）
        return [((0.65 if FIRST_CAR else 0.45, 2.0), 1)]
    if view == "front":
        return [((Y_FRONT - 0.7, Y_FRONT + 0.5), 1)]
    return [((Y_REAR - 0.5, Y_REAR + 0.7), -1)]


def region_shapes():
    """
    切って形を変える所の一覧（この順に処理する）。1 つは辞書:
      view・poly（図の面の上の多角形 [m]）・range（奥行きの範囲）・sign（向き）・
      material（内側の面の材料。None なら替えない）・wall（へこみの壁の材料）・depth（押しこむ深さ [m]。"flare" なら外へ）
    """
    shapes = []
    def add(view, poly, material, wall, depth, name, on="Paint"):
        for rng, sign in view_ranges(view):
            shapes.append({"view": view, "poly": poly, "range": rng, "sign": sign, "material": material,
                           "wall": wall, "depth": depth, "name": name, "on": on})
    features = P.get("features", [])
    # 1. オーバーフェンダー（先に。あとのへこみ（吸気口）が、フェンダーの面に作られるように）
    for f in features:
        if f["kind"] == "flare":
            add(f["view"], [view_point(f["view"], *p) for p in f["points"]], None, "Paint", "flare", f["name"])
    # 2. 窓・ライト・グリル（図の色分け）
    for r in P["regions"]:
        name = LABEL_NAMES[r["label"]]
        add(r["view"], [view_point(r["view"], px, py) for px, py in r["points"]], name, LABEL_WALL[name], LABEL_DEPTH[name], name)
    # 3. へこみ・すじ（設定の順。ナンバーのへこみ → ナンバープレート のように、外側から書く）
    for f in features:
        pts = [view_point(f["view"], *p) for p in f["points"]]
        copies = [pts]
        if f.get("mirror"):  # 左右の片方だけ書いた形は、もう片方にも写す（X を逆にする）
            copies.append([(-a, b) for a, b in pts])
        for c in copies:
            if f["kind"] == "recess":
                add(f["view"], c, f.get("material"), f.get("wall", "Dark"), f["depth"], f["name"], f.get("on", "Paint"))
            elif f["kind"] == "groove":
                add(f["view"], ribbon(c, GROOVE_WIDTH), "Gap", "Gap", GROOVE_DEPTH, f["name"])
    return shapes


def to_3d(view, a, b, depth):
    if view == "side":
        return (depth, a, b)
    if view == "top":
        return (a, b, depth)
    return (a, depth, b)


def prism(bm, view, poly, depth):
    """多角形を、図の見る向きにのばした柱（切るための道具）。"""
    lo = [bm.verts.new(to_3d(view, a, b, depth[0])) for a, b in poly]
    hi = [bm.verts.new(to_3d(view, a, b, depth[1])) for a, b in poly]
    n = len(poly)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((lo[i], lo[j], hi[j], hi[i]))
    bm.faces.new(lo[::-1])
    bm.faces.new(hi)


def inside(points, poly):
    """点（たくさん）が多角形の内側か（偶奇の数え方）。"""
    poly = np.asarray(poly)
    x, y = points[:, 0], points[:, 1]
    result = np.zeros(len(points), bool)
    for (x1, y1), (x2, y2) in zip(poly, np.roll(poly, -1, axis=0)):
        crosses = ((y1 > y) != (y2 > y)) & (x < (x2 - x1) * (y - y1) / (y2 - y1 + 1e-12) + x1)
        result ^= crosses
    return result


def push_direction(view, sign):
    """「へこませる」向き（図を見ている人から遠ざかる向き）。"""
    if view == "side":
        return Vector((-sign, 0, 0))
    if view == "top":
        return Vector((0, 0, -1))
    if view == "front":
        return Vector((0, -1, 0))
    return Vector((0, 1, 0))


def visible_from(bm, faces, centers, candidates, direction):
    """
    candidates の面のうち、direction の向きに見たとき、いちばん手前にある面（ほかの面に隠れていない面）か。
    面の真ん中へ、外から光線を当てて、最初に当たった所が、その面の真ん中のすぐ近くなら「見える」。
    """
    from mathutils.bvhtree import BVHTree
    tree = BVHTree.FromBMesh(bm)
    result = np.zeros(len(faces), bool)
    d = Vector(direction).normalized()
    for i in np.nonzero(candidates)[0]:
        c = Vector(centers[i])
        loc, _, _, _ = tree.ray_cast(c - d * 3.0, d, 3.5)
        result[i] = loc is not None and (loc - c).length < 0.01
    return result


def inner_point(f):
    """
    面の中に必ず入る 1 点。図の線で切ったあとの面は、ほかの形の端が食いこんだ「へこんだ多角形」になることがあり、
    点の平均（calc_center_median）が面の外、例えば食いこんだすじの中に出てしまう。すると、すじの外の大きな面が
    すじの一部と見なされて、黒く押しこまれた（くっきりの試し、トランクの線の端とテールランプの間。2026-12-08）。
    そこで、面を三角形に分けて、いちばん大きい三角形の重心を使う（三角形の重心は、その三角形の中にある）。
    """
    co = [v.co.copy() for v in f.verts]
    if len(co) == 3:
        return (co[0] + co[1] + co[2]) / 3
    best, best_area = None, -1.0
    for a, b, c in tessellate_polygon([co]):
        area = (co[b] - co[a]).cross(co[c] - co[a]).length
        if area > best_area:
            best, best_area = (co[a] + co[b] + co[c]) / 3, area
    return best if best is not None else f.calc_center_median()


def shape_regions(body):
    """図の線でボディの面を切り、内側の面の材料を替えて、押しこむ（へこみ・すじ）か押し出す（オーバーフェンダー）。"""
    shapes = region_shapes()
    cutter_index = len(body.data.materials)
    body.data.materials.append(bpy.data.materials.new("Cutter"))
    # 1. 切る道具（柱）をボディに足して、ぶつかる所に線を入れる
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.mode_set(mode="EDIT")
    bm = bmesh.from_edit_mesh(body.data)
    for f in bm.faces:
        f.select = False
    done = set()
    for s in shapes:
        key = (s["view"], id(s["poly"]))
        if key in done:
            continue  # 横の図の形は 1 本の柱で左右とも切れる
        done.add(key)
        before = set(bm.faces)
        lo, hi = (-1.5, 1.5) if s["view"] == "side" else s["range"]
        prism(bm, s["view"], s["poly"], (lo, hi))
        for f in set(bm.faces) - before:
            f.material_index = cutter_index
            f.select = True
    bmesh.update_edit_mesh(body.data)
    bpy.ops.mesh.intersect(mode="SELECT_UNSELECT", separate_mode="CUT", solver="EXACT")
    bm = bmesh.from_edit_mesh(body.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index == cutter_index], context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bmesh.update_edit_mesh(body.data)
    bpy.ops.object.mode_set(mode="OBJECT")
    body.data.materials.pop(index=cutter_index)

    # 2. 形ごとに、内側の面を選んで、材料を替え、押しこむ・押し出す
    index = {m.name: i for i, m in enumerate(body.data.materials)}
    bm = bmesh.new()
    bm.from_mesh(body.data)
    counts = {}
    for s in shapes:
        bm.normal_update()
        faces = list(bm.faces)
        centers = np.array([f.calc_center_median()[:] for f in faces])
        normals = np.array([f.normal[:] for f in faces])
        paint = np.array([f.material_index == index[s.get("on", "Paint")] for f in faces])
        view, sign = s["view"], s["sign"]
        if view == "side":
            pts, d, facing = centers[:, [1, 2]], centers[:, 0], normals[:, 0] * sign
        elif view == "top":
            pts, d, facing = centers[:, [0, 1]], centers[:, 2], normals[:, 2]
        else:
            pts, d, facing = centers[:, [0, 2]], centers[:, 1], normals[:, 1] * sign
        # 4 つ以上の点の面は、点の平均が面の外に出ることがあるので（inner_point）、形の近くの面だけ、面の中の点で測り直す
        poly = np.asarray(s["poly"], float)
        lo2, hi2 = poly.min(axis=0) - 0.05, poly.max(axis=0) + 0.05
        near = paint & (facing > 0.15) & np.all((pts > lo2) & (pts < hi2), axis=1)
        for i in np.nonzero(near)[0]:
            if len(faces[i].verts) > 3:
                centers[i] = inner_point(faces[i])[:]
        if view == "side":
            pts, d = centers[:, [1, 2]], centers[:, 0]
        elif view == "top":
            pts, d = centers[:, [0, 1]], centers[:, 2]
        else:
            pts, d = centers[:, [0, 2]], centers[:, 1]
        hit = paint & (facing > 0.15) & (d > s["range"][0]) & (d < s["range"][1]) & inside(pts, s["poly"])
        if not FIRST_CAR and hit.any():
            # 2 台目から: その図の向きから見える面だけにする。見えない面（例: 後ろのランプの形の中に入るが、
            # ランプの面より前にある、後ろのフェンダーの上の面）まで赤くなったので（2026-12-06）
            hit &= visible_from(bm, faces, centers, hit, push_direction(view, sign))
        sel = [faces[i] for i in np.nonzero(hit)[0]]
        counts[s["name"]] = counts.get(s["name"], 0) + len(sel)
        if not sel:
            continue
        if s["material"]:
            for f in sel:
                f.material_index = index[s["material"]]
        # 押し出して壁を作る（押し出すと元の面が残るので、消す）
        ret = bmesh.ops.extrude_face_region(bm, geom=sel)
        top = {g for g in ret["geom"] if isinstance(g, bmesh.types.BMFace)}
        new_verts = [g for g in ret["geom"] if isinstance(g, bmesh.types.BMVert)]
        bmesh.ops.delete(bm, geom=sel, context="FACES")
        wall = index[s["wall"]]
        if s["depth"] == "flare" and os.environ.get("CAR_DEBUG_FLARE_WALL"):
            # 確かめる用: オーバーフェンダーの段差の壁を緑にする（白い線が壁の面かを見る）
            if "DebugWall" not in index:
                body.data.materials.append(material("DebugWall", (0.0, 0.9, 0.0), roughness=0.5))
                index["DebugWall"] = len(body.data.materials) - 1
            wall = index["DebugWall"]
        for v in new_verts:
            for f in v.link_faces:
                if f not in top:
                    f.material_index = wall
        direction = push_direction(view, sign)
        for v in new_verts:
            if s["depth"] == "flare":
                # 外へ押し出す量。ただし、図の幅（section_width の with_flare）より外へは出さない。
                # ボディの点は断面を並べ直して作るので、計算の高さと少しずれることがあり、段差を消す所（前のふち）で
                # 段差の量が高さで変わると、押し出しすぎてボディが数 mm 広がった（2026-12-06）
                room = max(0.0, section_width(v.co.y, v.co.z, with_flare=True) - abs(v.co.x))
                amount = -min(flare_inset(v.co.y, v.co.z), room)
            else:
                amount = s["depth"]
            v.co += direction * amount
        if s["depth"] == "flare" and wall == index["Paint"]:
            # オーバーフェンダーの前のふちの壁（前を向いた段差の面）は、空を映して白い線に見えたので（2026-12-06）、
            # ドアのすき間と同じ暗い色にする（ボルトで留めた部品と、ボディの間の継ぎ目に見える）。上や横を向いた壁はボディの色のまま
            walls = {f for v in new_verts for f in v.link_faces if f not in top}
            for f in walls:
                f.normal_update()
                if f.normal.y > 0.35:
                    f.material_index = index["Gap"]
    bm.to_mesh(body.data)
    bm.free()
    print("[CAR] 形を変えた面の数:", counts)
    for name, count in counts.items():
        if count < 6:
            # 面が少ないのは、図の位置がボディの面に当たっていない（ほとんど何もしていない）しるし
            print(f"[CAR] 注意: 「{name}」で形を変えた面が {count} しかない。図の位置・どの図か（view）を見直す")


# =====================================================================================
# タイヤとホイール・ミラー
# =====================================================================================

def revolve(bm, profile, steps=64):
    """(x, 半径) の線を、X の軸のまわりに回して面を作る（タイヤ・ホイールの丸い部品）。"""
    verts = [bm.verts.new((x, 0.0, r)) for x, r in profile]
    edges = [bm.edges.new((a, b)) for a, b in zip(verts[:-1], verts[1:])]
    before = set(bm.faces)
    bmesh.ops.spin(bm, geom=verts + edges, cent=(0, 0, 0), axis=(1, 0, 0), angle=2 * math.pi, steps=steps, use_merge=True)
    return list(set(bm.faces) - before)


def box_between(bm, corners):
    """8 つの角（下の 4 つ・上の 4 つ）から、箱を作る。"""
    v = [bm.verts.new(c) for c in corners]
    idx = [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)]
    return [bm.faces.new([v[i] for i in f]) for f in idx]


def build_wheel_mesh():
    """
    右のタイヤとホイール 1 つ分のメッシュ（外側が +X。中心が原点）。4 つの車輪で同じメッシュを使い、左は X を裏返して置く。
    材料: 0 = タイヤ、1 = ホイール（ガレージで色を変える）、2 = ホイールの奥（暗い）、3 = ナット・センターキャップ
    """
    r = PHYS["tireRadius"]
    half = PHYS["tireWidth"] / 2
    # ホイールの形は、設定の parts.wheel（spokes = スポークの数、split = 2 本ずつ並んだスポーク、rimInch = ホイールの大きさ）。
    # 無ければ 1 台目（8 本・18 インチ）
    wheel_cfg = P.get("parts", {}).get("wheel", {})
    spokes = wheel_cfg.get("spokes", 8)
    split = wheel_cfg.get("split", False)
    rim_r = wheel_cfg.get("rimInch", 18) * 0.0254 / 2   # 18 インチ = 0.2286m
    bm = bmesh.new()
    # タイヤ: ビード（ホイールにはまる所）→ 横の面（少しふくらむ）→ 角の丸み → 接地面
    prof = [(-half * 0.93, rim_r), (-half * 1.0, rim_r + 0.03), (-half * 1.02, rim_r + 0.06)]
    for a in np.linspace(math.pi, math.pi / 2, 6):
        prof.append((-half * 0.80 + 0.022 * math.cos(a), r - 0.022 + 0.022 * math.sin(a)))
    for a in np.linspace(math.pi / 2, 0, 6):
        prof.append((half * 0.80 + 0.022 * math.cos(a), r - 0.022 + 0.022 * math.sin(a)))
    prof += [(half * 1.02, rim_r + 0.06), (half * 1.0, rim_r + 0.03), (half * 0.93, rim_r)]
    for f in revolve(bm, prof, 72):
        f.material_index = 0
    # ホイールの筒（奥は暗い）と、外側のふち（リム）
    for f in revolve(bm, [(half * 0.93, rim_r - 0.004), (-half * 0.93, rim_r - 0.004)], 72):
        f.material_index = 2
    lip = [(half * 0.93, rim_r), (half * 0.97, rim_r - 0.008), (half * 0.95, rim_r - 0.022), (half * 0.80, rim_r - 0.026)]
    for f in revolve(bm, lip, 72):
        f.material_index = 1
    # スポーク（1 台目は 8 本。図のとおり）。外側（ふち）より、真ん中が奥へ引っこむ形（コンケーブ）。
    # split なら、1 本の所に細いスポークを 2 本、少し角度をずらして並べる
    x_out, x_hub = half * 0.80, half * 0.50
    angles = []
    for k in range(spokes):
        a = 2 * math.pi * k / spokes
        angles += [a - 0.075, a + 0.075] if split else [a]
    for a in angles:
        ca, sa = math.cos(a), math.sin(a)
        def p(x, radial, side):
            # radial: 中心からの距離、side: スポークの幅の向き
            return (x, radial * ca - side * sa, radial * sa + side * ca)
        r0, r1 = 0.07, rim_r - 0.024
        w0, w1 = (0.011, 0.008) if split else (0.020, 0.012)     # 幅の半分（真ん中・ふち）
        t = 0.022                 # 厚み
        corners = [p(x_hub - t, r0, -w0), p(x_hub - t, r0, w0), p(x_out - t, r1, w1), p(x_out - t, r1, -w1),
                   p(x_hub, r0, -w0), p(x_hub, r0, w0), p(x_out, r1, w1), p(x_out, r1, -w1)]
        for f in box_between(bm, corners):
            f.material_index = 1
    # 真ん中（ハブ）: 円盤とセンターキャップ、ナット 5 つ
    for f in revolve(bm, [(x_hub - 0.02, 0.0), (x_hub - 0.02, 0.075), (x_hub + 0.004, 0.075), (x_hub + 0.006, 0.0)], 40):
        f.material_index = 1
    for f in revolve(bm, [(x_hub + 0.005, 0.0), (x_hub + 0.012, 0.025), (x_hub + 0.005, 0.03)], 24):
        f.material_index = 3
    for k in range(5):
        a = 2 * math.pi * k / 5
        geom = bmesh.ops.create_cone(bm, cap_ends=True, segments=10, radius1=0.009, radius2=0.008, depth=0.02)
        bmesh.ops.rotate(bm, verts=geom["verts"], cent=(0, 0, 0), matrix=__import__("mathutils").Matrix.Rotation(math.pi / 2, 3, "Y"))
        bmesh.ops.translate(bm, verts=geom["verts"], vec=(x_hub + 0.01, 0.048 * math.cos(a), 0.048 * math.sin(a)))
        for f in {f for v in geom["verts"] for f in v.link_faces}:
            f.material_index = 3
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("Wheel")
    bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = True
    mesh.set_sharp_from_angle(angle=math.radians(35))
    return mesh


def build_brake_mesh():
    """ブレーキ（ディスクとキャリパー）。タイヤと一緒に回らないので、別の部品にする。材料: 0 = ディスク、1 = キャリパー"""
    bm = bmesh.new()
    for f in revolve(bm, [(-0.012, 0.09), (-0.012, 0.17), (0.012, 0.17), (0.012, 0.09)], 48):
        f.material_index = 0
    # キャリパー: ディスクの後ろ上を、はさむ形（角度で 70 度ぶん）
    segs = 8
    a0, a1 = math.radians(100), math.radians(170)
    for k in range(segs):
        b0 = a0 + (a1 - a0) * k / segs
        b1 = a0 + (a1 - a0) * (k + 1) / segs
        def q(x, rad, b):
            return (x, rad * math.cos(b), rad * math.sin(b))
        corners = [q(-0.035, 0.125, b0), q(-0.035, 0.125, b1), q(-0.035, 0.195, b1), q(-0.035, 0.195, b0),
                   q(0.035, 0.125, b0), q(0.035, 0.125, b1), q(0.035, 0.195, b1), q(0.035, 0.195, b0)]
        for f in box_between(bm, corners):
            f.material_index = 1
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("Brake")
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def build_wheels(tire_mat, rim_mat, inner_mat, nut_mat, disc_mat, caliper_mat):
    """4 つの車輪に、同じホイールのメッシュを置く（左は X を裏返す）。ブレーキは回らない別の部品。"""
    wheel = build_wheel_mesh()
    for m in (tire_mat, rim_mat, inner_mat, nut_mat):
        wheel.materials.append(m)
    brake = build_brake_mesh()
    for m in (disc_mat, caliper_mat):
        brake.materials.append(m)
    names = ["FR", "FL", "RR", "RL"]
    objs = []
    for name, (x, y, z) in zip(names, wheel_positions()):
        side = 1 if x > 0 else -1
        for mesh, label in ((wheel, "Wheel"), (brake, "Brake")):
            obj = bpy.data.objects.new(f"{label}_{name}", mesh)
            obj.location = (x, y, z)
            obj.scale = (side, 1, 1)
            bpy.context.scene.collection.objects.link(obj)
            objs.append(obj)
    return objs


# 1 台目（Kaze 200T）の GT ウイングの位置。ウイングのいろいろ（WING_VARIANTS）は、この位置からのずれで書いてある
BASE_WING = {"span": 1.56, "chord": 0.30, "yCenter": -1.92, "zTop": 1.09, "stayX": 0.44}


def wing_frame():
    """
    この車の GT ウイングの位置 [m]。設定の parts.wing（横の図の画素）から決める。無ければ 1 台目の値。
      side.le / side.te: 翼の前のふち・後ろのふち（横の図の画素）、side.top: 翼の上の面の高さ（画素）
      spanRatio: 翼の幅 ÷ ボディの幅（後ろの図に羽が無い図もあるので、割合で決める。1 台目は 0.894）
    """
    cfg = part_config("wing", {})
    if not cfg:
        return dict(BASE_WING)
    (y_le, _), (y_te, _) = view_point("side", *cfg["side"]["le"]), view_point("side", *cfg["side"]["te"])
    _, z_top = view_point("side", 0, cfg["side"]["top"])
    span = cfg.get("spanRatio", BASE_WING["span"] / (2 * 0.8725)) * 2 * HALF_W
    return {"span": span, "chord": cfg.get("chord", min(0.34, max(0.24, y_le - y_te))), "yCenter": (y_le + y_te) / 2,
            "zTop": z_top, "stayX": BASE_WING["stayX"] * span / BASE_WING["span"]}


def wing_variant(spec):
    """WING_VARIANTS の 1 つを、この車のウイングの位置に合わせて動かす（1 台目ではそのまま）。"""
    w, b = wing_frame(), BASE_WING
    base_le = b["yCenter"] + b["chord"] / 2
    le_y, le_z = spec["le"]
    out = dict(spec)
    out["le"] = (w["yCenter"] + w["chord"] / 2 + (le_y - base_le), w["zTop"] + (le_z - b["zTop"]))
    out["span"] = spec["span"] + (w["span"] - b["span"])
    out["stay_x"] = spec["stay_x"] * w["span"] / b["span"]
    return out


def build_wing_gt(wing_mat, stay_mat):
    """
    大きな GT ウイング（図の羽）。ボディとは別の部品（ゲームでは、エアロパーツで出したり消したりする）。
    位置と大きさは、横・上・後ろの図から Claude が測った値: 幅 約 1.56m・翼の長さ（前後）0.30m・上の面の高さ 約 1.09m
    """
    w = wing_frame()
    span, chord = w["span"], w["chord"]
    y_center, z_top = w["yCenter"], w["zTop"]
    aoa = math.radians(8)     # 後ろを少し上げる（迎え角）
    bm = bmesh.new()
    # 翼の断面（上がふくらんだ形）。前（+Y）から後ろへ
    n = 16
    upper, lower = [], []
    for i in range(n + 1):
        t = i / n
        thick = 0.10 * chord * 5 * (0.2969 * math.sqrt(t) - 0.126 * t - 0.3516 * t * t + 0.2843 * t ** 3 - 0.1015 * t ** 4)
        camber = 0.04 * chord * math.sin(math.pi * t)
        upper.append((-t * chord, camber + thick / 2))
        lower.append((-t * chord, camber - thick / 2))
    outline = upper + lower[::-1][1:-1]
    def place(yy, zz):
        # 迎え角で回して（後ろが上がる）、位置へ
        ry = yy * math.cos(aoa) - zz * math.sin(aoa) * -1
        rz = zz * math.cos(aoa) + yy * math.sin(aoa) * -1
        return y_center + chord / 2 + ry, z_top - 0.025 + rz
    left = [bm.verts.new((-span / 2, *place(a, b))) for a, b in outline]
    right = [bm.verts.new((span / 2, *place(a, b))) for a, b in outline]
    m = len(outline)
    for i in range(m):
        j = (i + 1) % m
        bm.faces.new((left[i], left[j], right[j], right[i]))
    bm.faces.new(left[::-1])
    bm.faces.new(right)
    for f in bm.faces:
        f.material_index = 0
    # 翼の両端の板（エンドプレート）
    for sx in (-1, 1):
        x0 = sx * span / 2
        corners = [(x0 - 0.003, y_center + 0.20, z_top - 0.16), (x0 - 0.003, y_center - 0.19, z_top - 0.12),
                   (x0 + 0.003, y_center - 0.19, z_top - 0.12), (x0 + 0.003, y_center + 0.20, z_top - 0.16),
                   (x0 - 0.003, y_center + 0.14, z_top + 0.03), (x0 - 0.003, y_center - 0.19, z_top + 0.07),
                   (x0 + 0.003, y_center - 0.19, z_top + 0.07), (x0 + 0.003, y_center + 0.14, z_top + 0.03)]
        for f in box_between(bm, corners):
            f.material_index = 0
    # 支柱 2 本（トランクから翼の下へ。後ろの図で、真ん中から左右に約 0.44m）
    for sx in (-1, 1):
        x0 = sx * w["stayX"]
        yb = y_center + 0.06
        zb = z_top_fn(yb) - 0.03   # トランクの面に少しめりこませる
        zt = z_top - 0.05
        corners = [(x0 - 0.006, yb + 0.07, zb), (x0 - 0.006, yb - 0.09, zb), (x0 + 0.006, yb - 0.09, zb), (x0 + 0.006, yb + 0.07, zb),
                   (x0 - 0.006, y_center + 0.06, zt), (x0 - 0.006, y_center - 0.06, zt), (x0 + 0.006, y_center - 0.06, zt), (x0 + 0.006, y_center + 0.06, zt)]
        for f in box_between(bm, corners):
            f.material_index = 1
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("Wing_GT")
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(wing_mat)
    mesh.materials.append(stay_mat)
    obj = bpy.data.objects.new("Wing_GT", mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def deck_edge_y():
    """
    トランクの後ろの端（上の面が、急に下がり始める所）の前後の位置 [m]。
    設定に parts.deckEdge（横の図の画素の横の位置）があればそれを使う（ハッチバックは屋根の後ろの端）。
    無ければ、後ろのタイヤより 0.36m 後ろから探す（1 台目の Kaze 200T は -1.6m から）
    """
    edge = P.get("parts", {}).get("deckEdge")
    if edge is not None:
        return view_point("side", edge, 0)[0]
    y = P["wheelsY"][1] - 0.3625
    while y > Y_REAR + 0.02:
        if (z_top(y) - z_top(y - 0.01)) / 0.01 > 0.6:  # 1cm 後ろへ行くと 6mm 以上下がる所
            return y
        y -= 0.005
    return Y_REAR + 0.05


def deck_z(y, x):
    """トランクの上の面の高さ（真ん中が高く、横へ行くと少し下がる。section() と同じ形）。"""
    zt, zb = z_top(y), z_bot(y)
    crown = min(0.05, 0.12 * max(zt - zb, 0.01))
    w_top = section_width(y, zt - crown)
    return zt - crown * min(1.0, abs(x) / max(w_top, 1e-4)) ** 2


def build_trunk_spoiler(name, height, length, mat):
    """
    トランクの後ろの端に付ける、小さな羽（ウイングの段階 0 と 1 で使う。図には無いので Claude が作った形）。
    height: 後ろの端の立ち上がり [m]、length: 前後の長さ [m]。
    段階 0 = リップ（ほんの少し立ち上がるだけ）、段階 1 = ダックテール（アヒルのしっぽのように反り上がる）
    """
    y_edge = deck_edge_y()
    zt, zb = z_top(y_edge), z_bot(y_edge)
    crown = min(0.05, 0.12 * (zt - zb))
    half = section_width(y_edge, zt - crown) * 0.94  # トランクの平らな所の幅いっぱい
    n = 40
    bm = bmesh.new()
    rows = []
    for i in range(n + 1):
        x = -half + 2 * half * i / n
        # 両端は低くして、なめらかに消える形にする
        end = smoothstep(half, half * 0.80, abs(x))
        h = height * (0.25 + 0.75 * end)
        y_front, y_tip = y_edge + length, y_edge - 0.012
        # 断面（前から後ろへ）: 前はトランクの面に沿って始まり、後ろの端で立ち上がる。下の面はトランクに少しめりこませる
        pts = [
            (y_front, deck_z(y_front, x) - 0.004),
            (y_edge + length * 0.45, deck_z(y_edge + length * 0.45, x) + h * 0.25),
            (y_tip + 0.006, deck_z(y_edge, x) + h),
            (y_tip, deck_z(y_edge, x) + h - 0.008),
            (y_edge + 0.01, deck_z(y_edge, x) - 0.012),
            (y_edge + length * 0.5, deck_z(y_edge + length * 0.5, x) - 0.012),
        ]
        rows.append([bm.verts.new((x, yy, zz)) for yy, zz in pts])
    m = len(rows[0])
    for a, b in zip(rows[:-1], rows[1:]):
        for k in range(m):
            j = (k + 1) % m
            bm.faces.new((a[k], a[j], b[j], b[k]))
    bm.faces.new(rows[0][::-1])
    bm.faces.new(rows[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(mat)
    for poly in mesh.polygons:
        poly.use_smooth = True
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def build_drawn_spoiler(name, mat):
    """
    図に描いてあるトランクのスポイラー（設定の parts.duck.side = 横の図の、スポイラーの輪郭の画素）を、トランクの幅いっぱいに作る
    （2026-12-07、Yogiri 280R。描いた羽を、物語の進みで替えられる別の部品にするため。書いてあるときだけ効く）。
    - 横から見た形は、描いた輪郭のまま。左右へは、トランクの面の丸み（deck_z）に沿わせる
    - 両端（幅の 85% より外）は、スポイラーのいちばん下からの高さを 45% まで下げて、なめらかに消える形にする
      （はじめは、前後の位置ごとのトランクの高さを基準にしたので、トランクより後ろにはみ出した先が、
      後ろの面の高さまで下がって、両端が牙のようにテールランプへ垂れた）
    """
    side = [view_point("side", px, py) for px, py in P["parts"]["duck"]["side"]]  # (前後, 高さ)
    ys = [y for y, _ in side]
    y_mid = (max(ys) + min(ys)) / 2
    z_low = min(z for _, z in side)
    half = section_width(y_mid, z_low) * 0.97
    n = 40
    bm = bmesh.new()
    rows = []
    for i in range(n + 1):
        x = -half + 2 * half * i / n
        keep = 0.45 + 0.55 * smoothstep(half, half * 0.85, abs(x))
        crown = deck_z(y_mid, x) - deck_z(y_mid, 0.0)  # トランクの面の丸み（横へ行くと少し下がる）
        row = [bm.verts.new((x, y, z_low + (z - z_low) * keep + crown)) for y, z in side]
        rows.append(row)
    m = len(rows[0])
    for a, b in zip(rows[:-1], rows[1:]):
        for k in range(m):
            j = (k + 1) % m
            bm.faces.new((a[k], a[j], b[j], b[k]))
    bm.faces.new(rows[0][::-1])
    bm.faces.new(rows[-1])
    obj = finish(name, bm, [mat], smooth=True, sharp_deg=50)
    print(f"[CAR] 描いたスポイラー: 幅 {2 * half:.3f} m・前後 {max(ys) - min(ys):.3f} m・いちばん上 {max(z for _, z in side):.3f} m")
    return obj


# ---- ボディの面の上に置く部品（位置は、ボディに光線を当てて、面の場所を調べて決める） ----

BODY = []  # main で作ったボディ（ray_cast に使う）


def surface(origin, direction):
    """origin から direction へ光線を出して、ボディの面に当たった所と面の向きを返す（当たらなければ None）。"""
    ok, loc, nrm, _ = BODY[0].ray_cast(Vector(origin), Vector(direction).normalized(), distance=20.0)
    return (Vector(loc), Vector(nrm)) if ok else (None, None)


def finish(name, bm, mats, smooth=True, sharp_deg=40):
    """bmesh から物を作って、シーンに置く。"""
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for m in mats:
        mesh.materials.append(m)
    for p in mesh.polygons:
        p.use_smooth = smooth
    if smooth:
        mesh.set_sharp_from_angle(angle=math.radians(sharp_deg))
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def place_revolved(bm, profile, steps, rotation, offset, material_index):
    """revolve（X の軸のまわり）で作った形を、回して・動かして置く。"""
    faces = revolve(bm, profile, steps)
    verts = list({v for f in faces for v in f.verts})
    bmesh.ops.rotate(bm, verts=verts, cent=(0, 0, 0), matrix=rotation)
    bmesh.ops.translate(bm, verts=verts, vec=offset)
    for f in faces:
        f.material_index = material_index
    return faces


def rear_px(px, py):
    return view_point("rear", px, py)


def front_px(px, py):
    return view_point("front", px, py)


def build_exhausts(chrome, dark):
    """
    マフラーの出口 2 本（後ろの図の丸の位置・大きさ）と、ディフューザーのひれ 4 枚。
    出口は、へこませたディフューザーの面から 4cm 外へ出す。筒の中は暗くする
    """
    ex = part_config("exhausts", {"centers": [[1165, 787.5], [1417.5, 787.5]], "radiusPx": 16})
    v = P["views"]["rear"]
    bm = bmesh.new()
    to_y = __import__("mathutils").Matrix.Rotation(math.pi / 2, 3, "Z")  # X の軸 → +Y の軸（出口から前へ、ボディの中へのびる）
    for px, py in ex["centers"]:
        x, z = rear_px(px, py)
        r = ex["radiusPx"] / v["halfPx"] * HALF_W * 0.92
        loc, _ = surface((x, Y_REAR - 1.0, z), (0, 1, 0))
        y_face = loc.y if loc else Y_REAR + 0.05
        tip = y_face - 0.04  # 面から 4cm 出す
        # 断面（X の軸 = 後ろから前へ）: 外の面 → 口のふち（丸め）→ 内の面
        prof = [(0.30, r), (0.02, r), (0.0, r - 0.004), (0.0, r - 0.009), (0.02, r - 0.012), (0.30, r - 0.012)]
        place_revolved(bm, prof, 40, to_y, (x, tip, z), 0)
        # 奥のふた（暗い）
        cap = [(0.10, 0.0), (0.10, r - 0.012)]
        place_revolved(bm, cap, 40, to_y, (x, tip, z), 1)
    # ディフューザーのひれ（下のふちは、ボディの下の面より 2cm 下まで）
    # ひれの位置は、設定の parts.exhausts.fins（幅の半分に対する割合）。無ければ 1 台目の値（±0.372m・±0.233m）
    fins = ex.get("fins", [0.372 / 0.8725, 0.233 / 0.8725])
    # ひれの後ろの端の上の高さ [m]。設定の parts.exhausts.finTopPx（後ろの図の画素の縦の位置）。無ければ 1 台目の 0.21m
    fin_top = rear_px(0, ex["finTopPx"])[1] if "finTopPx" in ex else 0.21
    fin_xs = [sx * f * HALF_W for f in fins for sx in (-1, 1)]
    # 左右で数・位置がちがうひれ（設定の parts.exhausts.finsX。幅の半分に対する割合で、マイナスが左。左右に写さない）。
    # マフラーの出口が片側だけの車（Yogiri 280R）は、出口の側のひれを減らしてあるので（2026-12-07。書いてあるときだけ効く）
    fin_xs += [f * HALF_W for f in ex.get("finsX", [])]
    for x in sorted(fin_xs):
        y0, y1 = Y_REAR + 0.40, Y_REAR + 0.01
        b0, b1 = z_bot(y0) - 0.02, z_bot(y1) - 0.02
        corners = [(x - 0.005, y0, b0), (x - 0.005, y1, b1), (x + 0.005, y1, b1), (x + 0.005, y0, b0),
                   (x - 0.005, y0, b0 + 0.06), (x - 0.005, y1, fin_top), (x + 0.005, y1, fin_top), (x + 0.005, y0, b0 + 0.06)]
        for f in box_between(bm, corners):
            f.material_index = 1
    return finish("Exhaust", bm, [chrome, dark])


def build_projectors(chrome, lens):
    """ヘッドライトの中の丸いレンズ（プロジェクター）。図の丸の位置に、へこませたライトの面から少し出して置く。"""
    pr = P.get("parts", {}).get("projectors")
    if not pr:
        return None
    v = P["views"]["front"]
    bm = bmesh.new()
    to_front = __import__("mathutils").Matrix.Rotation(math.pi / 2, 3, "Z")  # X の軸 → -Y の向きを前に
    for px, py in pr["centers"]:
        x, z = front_px(px, py)
        r = pr["radiusPx"] / v["halfPx"] * HALF_W
        loc, nrm = surface((x, Y_FRONT + 1.0, z), (0, -1, 0))
        if loc is None:
            continue
        # 銀のふち（輪）と、まん中のレンズ。X の軸で作って、前（+Y）へ向ける
        rotation, at = to_front, Vector((x, loc.y - 0.004, z))
        if pr.get("alignToSurface"):
            # ライトが車の角にあって、面が横を向いている車（Oboro GT など）は、前へ向けると外のふちが面から浮くので、
            # 面の向きにそろえて、面に沿って置く（2026-12-06）
            rotation = Vector((1, 0, 0)).rotation_difference(nrm).to_matrix()
            at = loc - nrm * 0.004
        ring = [(0.0, r), (0.012, r), (0.014, r * 0.78), (0.0, r * 0.78)]
        place_revolved(bm, ring, 32, rotation, at, 0)
        glass = [(0.016, 0.0), (0.012, r * 0.78)]
        place_revolved(bm, glass, 32, rotation, at, 1)
    return finish("Projectors", bm, [chrome, lens])


def build_intercooler(metal, dark):
    """グリルの奥のインタークーラー（横じまの板）。図の四角の所に、へこませたグリルの奥の面の少し手前に置く。"""
    box = P.get("parts", {}).get("intercooler", {}).get("box")
    if not box:
        return None
    x0, z1 = front_px(box[0], box[1])
    x1, z0 = front_px(box[2], box[3])
    xa, xb = min(x0, x1), max(x0, x1)
    loc, _ = surface((0.0, Y_FRONT + 1.0, (z0 + z1) / 2), (0, -1, 0))
    if loc is None:
        return None
    y = loc.y + 0.012  # 奥の面から 1.2cm 手前
    bm = bmesh.new()
    # 横の板（4mm の厚さ・1.1cm おき）と、まわりの枠
    z = z0 + 0.006
    while z < z1 - 0.006:
        for f in box_between(bm, [(xa, y, z - 0.002), (xb, y, z - 0.002), (xb, y - 0.02, z - 0.002), (xa, y - 0.02, z - 0.002),
                                  (xa, y, z + 0.002), (xb, y, z + 0.002), (xb, y - 0.02, z + 0.002), (xa, y - 0.02, z + 0.002)]):
            f.material_index = 0
        z += 0.011
    for xs in (xa, xb):
        for f in box_between(bm, [(xs - 0.008, y + 0.005, z0), (xs + 0.008, y + 0.005, z0), (xs + 0.008, y - 0.025, z0), (xs - 0.008, y - 0.025, z0),
                                  (xs - 0.008, y + 0.005, z1), (xs + 0.008, y + 0.005, z1), (xs + 0.008, y - 0.025, z1), (xs - 0.008, y - 0.025, z1)]):
            f.material_index = 1
    return finish("Intercooler", bm, [metal, dark], smooth=False)


def build_rivets(metal):
    """オーバーフェンダーのふちのリベット（留める金具）。図の線の上のふちに沿って、約 11cm おきに置く。"""
    bm = bmesh.new()
    to_side = __import__("mathutils").Matrix.Rotation(0.0, 3, "Z")
    count = 0
    for f in P.get("features", []):
        if f["kind"] != "flare":
            continue
        if f.get("rivets") is False:
            # ボディと一体にふくらんだフェンダー（ブリスターフェンダー）は、金具で留めないのでリベットを付けない
            # （設定に "rivets": false と書いた形だけ。2026-12-07、H3 から）
            continue
        poly = np.array(side_poly(f["points"]))
        # 上のふち = 線のいちばん高い所から 16cm 以内の点（図でもリベットは上のふちに並んでいる）
        top = [p for p in poly if p[1] > poly[:, 1].max() - 0.16]
        seg = np.linalg.norm(np.diff(top, axis=0), axis=1)
        s = np.concatenate([[0], np.cumsum(seg)])
        for d in np.arange(0.06, s[-1] - 0.04, 0.11):
            y = float(np.interp(d, s, [p[0] for p in top]))
            z = float(np.interp(d, s, [p[1] for p in top])) - 0.018  # 線より 1.8cm 内側
            for sx in (1, -1):
                loc, nrm = surface((sx * 2.0, y, z), (-sx, 0, 0))
                if loc is None:
                    continue
                head = [(0.0, 0.007), (0.002, 0.0065), (0.004, 0.004), (0.0045, 0.0)]
                rot = __import__("mathutils").Matrix.Rotation(0.0 if sx > 0 else math.pi, 3, "Z")
                place_revolved(bm, head, 12, rot, (loc.x - sx * 0.001, y, z), 0)
                count += 1
    print("[CAR] リベットの数:", count)
    if count == 0:
        bm.free()
        return None
    return finish("Rivets", bm, [metal])


def loft_strips(bm, rings, material_index, close_ends=True):
    """同じ点の数の断面（輪）を順につないで、面を作る。"""
    rows = [[bm.verts.new(p) for p in ring] for ring in rings]
    m = len(rows[0])
    for a, b in zip(rows[:-1], rows[1:]):
        for k in range(m):
            j = (k + 1) % m
            f = bm.faces.new((a[k], a[j], b[j], b[k]))
            f.material_index = material_index
    if close_ends:
        for row, flip in ((rows[0], True), (rows[-1], False)):
            f = bm.faces.new(row[::-1] if flip else row)
            f.material_index = material_index


def build_splitter(carbon):
    """前の下のスプリッター（地面すれすれの、前へ出た板）。バンパーの下の面に付けて、前へ 5cm 出す。"""
    y_ref = Y_FRONT - 0.15
    z_top_s = z_bot(y_ref) + 0.004
    z_low = z_top_s - 0.016
    rings = []
    xs = np.linspace(-0.80, 0.80, 33) * (HALF_W / 0.8725)  # 1 台目（幅の半分 0.8725m）で ±0.80m
    fronts = []
    for x in xs:
        loc, _ = surface((x, Y_FRONT + 1.0, z_top_s + 0.03), (0, -1, 0))
        fronts.append(loc.y if loc else None)
    ok = [i for i, f in enumerate(fronts) if f is not None]
    xs = xs[ok[0]:ok[-1] + 1]
    fronts = [f for f in fronts[ok[0]:ok[-1] + 1]]
    fronts = np.array([f if f is not None else Y_FRONT - 0.3 for f in fronts])
    # 断面（前後の向き）を、左から右へ並べる: 前のふちは面より 5cm 前、後ろは 25cm 奥
    for x, yf in zip(xs, fronts):
        rings.append([(float(x), yf + 0.05, z_low + 0.004), (float(x), yf + 0.05, z_top_s - 0.004),
                      (float(x), yf - 0.25, z_top_s), (float(x), yf - 0.25, z_low)])
    bm = bmesh.new()
    loft_strips(bm, rings, 0)
    return finish("Splitter", bm, [carbon], smooth=False)


def build_canards(carbon):
    """
    前のバンパーの角の、小さな羽（カナード）。左右に 1 枚ずつ、後ろが上がる向き。
    設定に parts.canards（羽ごとに、横の図の前の端と後ろの端の画素・外へ出す長さ）があれば、図に描いた位置に、描いた数だけ作る
    （Yogiri 280R は上と下の 2 枚。2026-12-07。書いてあるときだけ効く）
    """
    drawn = P.get("parts", {}).get("canards")
    if drawn:
        # 図に描いた羽: (前の端, 後ろの端, 外へ出す長さ)。前の端・後ろの端は (前後, 高さ) [m]
        blades = [(view_point("side", *c["side"][0]), view_point("side", *c["side"][1]), c.get("out", 0.06)) for c in drawn]
    else:
        # 図に無い車: Claude が決めた 1 枚（前の端から 10cm・高さ 0.19m → 36cm・0.29m、外へ 7cm）
        blades = [((Y_FRONT - 0.10, 0.19), (Y_FRONT - 0.36, 0.29), 0.07)]
    bm = bmesh.new()
    for (front_pt, rear_pt, out) in blades:
        for sx in (1, -1):
            # 図に描いた羽は、ボディの幅（HALF_W）の 5mm 内側までにする（ほかの車の羽と同じく、ボディの外へ出さない）
            build_canard_blade(bm, sx, front_pt, rear_pt, out, HALF_W - 0.005 if drawn else None)
    return finish("Canards", bm, [carbon], smooth=False)


def build_canard_blade(bm, sx, front_pt, rear_pt, out, limit=None):
    """
    カナード 1 枚（sx = 1 で右、-1 で左）。前の端と後ろの端の (前後, 高さ) で、ボディの横の面から out [m] 外へ出す。
    limit [m] があれば、羽の外の端を、真ん中からその距離までにする（図に描いた羽。ボディの外へ出さない）
    """
    pts = []
    for y, z in (front_pt, rear_pt):
        loc, _ = surface((sx * 2.0, y, z), (-sx, 0, 0))
        # 当たらなかったら、少しずつ上で当て直す。くっきりにしたら、Murakumo 250 の前の端の下の角が細くなり、
        # 決めた高さでボディに当たらず、羽が x = 0.8m の宙に浮いて前の角から飛び出した（2026-12-08）
        dz = 0.0
        while loc is None and dz < 0.12:
            dz += 0.01
            loc, _ = surface((sx * 2.0, y, z + dz), (-sx, 0, 0))
        pts.append((loc.x if loc else sx * 0.8, y, z))
    (xa, ya, za), (xb, yb, zb) = pts
    if limit is not None:
        out = max(0.01, min(out, limit - abs(xb)))
    t = 0.003
    corners = [(xa - sx * 0.02, ya, za - t), (xb - sx * 0.02, yb, zb - t), (xb + sx * out, yb + 0.04, zb - 0.01 - t), (xa + sx * out * 0.5, ya - 0.02, za - t),
               (xa - sx * 0.02, ya, za + t), (xb - sx * 0.02, yb, zb + t), (xb + sx * out, yb + 0.04, zb - 0.01 + t), (xa + sx * out * 0.5, ya - 0.02, za + t)]
    for f in box_between(bm, corners):
        f.material_index = 0


def build_side_skirts(carbon):
    """前後のオーバーフェンダーの間の、下の板（サイドスカート）。外のふちはフェンダーとそろえる。"""
    if len(FLARES) >= 2:
        y_front = min(ya for _, _, _, (ya, yb) in FLARES if ya + yb > 0) + 0.03   # 前のフェンダーの後ろの端
        y_rear = max(yb for _, _, _, (ya, yb) in FLARES if ya + yb < 0) - 0.03    # 後ろのフェンダーの前の端
    else:
        # オーバーフェンダーの無い車: 前後のタイヤの所の切り抜き（タイヤ + すき間）の間
        arch_r = PHYS["tireRadius"] + ARCH_GAP
        y_front = P["wheelsY"][0] - arch_r - 0.02
        y_rear = P["wheelsY"][1] + arch_r + 0.02
    bm = bmesh.new()
    for sx in (1, -1):
        rings = []
        for y in np.linspace(y_front, y_rear, 40):
            zb = z_bot(y) - 0.012
            w_in = section_width(y, zb + 0.08) - 0.03
            w_out = min(HALF_W - 0.012, section_width(y, zb + 0.08) + 0.035)
            ring = [(w_in, zb), (w_out, zb + 0.012), (w_out, zb + 0.034), (w_in + 0.02, zb + 0.085)]
            rings.append([(sx * a, float(y), b) for a, b in ring])
        loft_strips(bm, rings, 0)
    return finish("SideSkirts", bm, [carbon], smooth=False)


# ---- GT ウイングのいろいろ（図の羽のほかに、Claude が作った形。名前はどれも作った名前で、実在の部品のまねではない） ----

def airfoil(chord, thick=0.10, camber=0.04, n=16):
    """翼の断面（上がふくらみ、下が少し反った形）。前のふち (0, 0) から後ろ（-Y）へ。点は (Y, Z)。"""
    upper, lower = [], []
    for i in range(n + 1):
        t = i / n
        th = thick * chord * 5 * (0.2969 * math.sqrt(t) - 0.126 * t - 0.3516 * t * t + 0.2843 * t ** 3 - 0.1015 * t ** 4)
        cm = camber * chord * math.sin(math.pi * t)
        upper.append((-t * chord, cm + th / 2))
        lower.append((-t * chord, cm - th / 2))
    return upper + lower[::-1][1:-1]


def tilt(points, angle):
    """(Y, Z) の点を、後ろのふちが上がる向きに angle だけ回す（迎え角）。"""
    c, s = math.cos(angle), math.sin(angle)
    return [(y * c + z * s, z * c - y * s) for y, z in points]


# ウイングのいろいろ。elements = 翼（[翼の長さ, 前のふちの位置のずれ (Y, Z), 迎え角（度）] のリスト。2 つなら 2 段の翼）
# stays = 支柱の形（deck: トランクから下で支える / swan: 上から吊る「スワンネック」）、dip = 真ん中を下げる量（3D の翼）、
# endplate = 両端の板の形（前のふちからのずれ (Y, Z) の多角形）
WING_VARIANTS = {
    "Wing_GT_B": {"label": "スワンネック", "span": 1.64, "le": (-1.74, 1.13), "dip": 0.0,
                  "elements": [(0.33, (0, 0), 10)], "stays": "swan", "stay_x": 0.40, "gurney": True,
                  "endplate": [(0.03, -0.20), (-0.40, -0.20), (-0.40, 0.12), (0.0, 0.08)]},
    "Wing_GT_C": {"label": "2 段の翼", "span": 1.66, "le": (-1.73, 1.08), "dip": 0.0,
                  "elements": [(0.26, (0, 0), 6), (0.16, (-0.20, 0.12), 16)], "stays": "deck", "stay_x": 0.42, "gurney": False,
                  "endplate": [(0.05, -0.17), (-0.46, -0.10), (-0.46, 0.17), (-0.30, 0.19), (0.0, 0.07)]},
    "Wing_GT_D": {"label": "ハイマウント", "span": 1.70, "le": (-1.80, 1.33), "dip": 0.0,
                  "elements": [(0.30, (0, 0), 7), (0.12, (-0.27, 0.045), 24)], "stays": "deck", "stay_x": 0.36, "gurney": False,
                  "stay_thick": 0.016, "endplate": [(0.04, -0.22), (-0.44, -0.22), (-0.44, 0.15), (0.02, 0.09)]},
    "Wing_GT_E": {"label": "3D ウイング", "span": 1.66, "le": (-1.76, 1.15), "dip": 0.09,
                  "elements": [(0.30, (0, 0), 9)], "stays": "swan", "stay_x": 0.30, "gurney": True,
                  "endplate": [(0.07, -0.18), (-0.36, -0.25), (-0.41, 0.10), (-0.02, 0.13)]},
}


def prism_x(bm, poly_yz, x0, x1, material_index):
    """(Y, Z) の多角形を、X の向きに x0 から x1 まで厚みをつけた板にする（両端の板・支柱）。"""
    a = [bm.verts.new((x0, y, z)) for y, z in poly_yz]
    b = [bm.verts.new((x1, y, z)) for y, z in poly_yz]
    faces = [bm.faces.new(a[::-1]), bm.faces.new(b)]
    n = len(poly_yz)
    for i in range(n):
        j = (i + 1) % n
        faces.append(bm.faces.new((a[i], a[j], b[j], b[i])))
    bmesh.ops.triangulate(bm, faces=faces[:2], quad_method="BEAUTY", ngon_method="EAR_CLIP")
    for f in bm.faces:
        if f.material_index == 0 and any(v in a or v in b for v in f.verts):
            f.material_index = material_index


def build_wing(name, spec, wing_mat, stay_mat):
    """WING_VARIANTS の 1 つを作る。"""
    span, (y_le, z_le), dip = spec["span"], spec["le"], spec["dip"]
    half = span / 2
    dz = lambda x: -dip * (1 - (x / half) ** 2)  # 3D の翼: 真ん中が下がる
    bm = bmesh.new()
    xs = np.linspace(-half, half, 25)
    main_outline = None
    for chord, (oy, oz), aoa in spec["elements"]:
        outline = tilt(airfoil(chord), math.radians(aoa))
        outline = [(y_le + oy + y, z_le + oz + z) for y, z in outline]
        if main_outline is None:
            main_outline = outline
        rings = [[(float(x), y, z + dz(x)) for y, z in outline] for x in xs]
        loft_strips(bm, [r for r in rings], 0, close_ends=True)
        if spec.get("gurney"):
            # 後ろのふちの小さな立ち板（ガーニーフラップ）
            ty, tz = max(outline, key=lambda p: -p[0])  # いちばん後ろの点
            for x_a, x_b in zip(xs[:-1], xs[1:]):
                za, zb = tz + dz(x_a), tz + dz(x_b)
                box_between(bm, [(x_a, ty, za - 0.002), (x_b, ty, zb - 0.002), (x_b, ty - 0.004, zb - 0.002), (x_a, ty - 0.004, za - 0.002),
                                 (x_a, ty, za + 0.016), (x_b, ty, zb + 0.016), (x_b, ty - 0.004, zb + 0.016), (x_a, ty - 0.004, za + 0.016)])
    # 両端の板（エンドプレート）
    plate = [(y_le + a, z_le + b) for a, b in spec["endplate"]]
    for sx in (-1, 1):
        x = sx * half
        prism_x(bm, plate, x - 0.004, x + 0.004, 0)
    # 支柱
    t = spec.get("stay_thick", 0.012) / 2
    upper = sorted([p for p in main_outline[:len(main_outline) // 2 + 1]], key=lambda p: -p[0])  # 上の面（前から後ろ）
    lower_z = min(p[1] for p in main_outline)
    for sx in (-1, 1):
        x0 = sx * spec["stay_x"]
        off = dz(x0)
        if spec["stays"] == "deck":
            # トランクの面から、翼の下の面まで。上の方が少し後ろ（後ろへ傾いた板）
            yb = y_le - 0.02
            zb = deck_z(yb, x0) - 0.03
            zt = lower_z + off + 0.01
            poly = [(yb + 0.08, zb), (yb - 0.10, zb), (y_le - 0.22, zt), (y_le - 0.04, zt)]
        else:
            # スワンネック: トランクから立ち上がり、翼の前のふちの上を越えて、上の面に付く
            yb = y_le + 0.10
            zb = deck_z(yb, x0) - 0.03
            ztop = max(p[1] for p in main_outline) + off
            path = [(yb, zb), (yb - 0.01, ztop - 0.05), (y_le + 0.03, ztop + 0.06), (y_le - 0.08, ztop + 0.05),
                    (y_le - 0.15, ztop + 0.002)]
            path = chaikin([np.array(p) for p in path], 3)
            ring_list = []
            for i, p in enumerate(path):
                tng = path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]
                tng = tng / (np.linalg.norm(tng) + 1e-9)
                nrm = np.array([-tng[1], tng[0]]) * 0.022
                a, b = p - nrm, p + nrm
                ring_list.append([(x0 - t, a[0], a[1]), (x0 + t, a[0], a[1]), (x0 + t, b[0], b[1]), (x0 - t, b[0], b[1])])
            loft_strips(bm, ring_list, 1)
            continue
        prism_x(bm, poly, x0 - t, x0 + t, 1)
    obj = finish(name, bm, [wing_mat, stay_mat], smooth=True, sharp_deg=35)
    return obj


def rounded_rect(hw, hh, k=32, n=3.2):
    """丸みのある四角（スーパー楕円）の輪の点 (x, z)。hw・hh は半分の幅・高さ。n が大きいほど四角に近い。"""
    pts = []
    for i in range(k):
        a = 2 * math.pi * i / k
        c, s_ = math.cos(a), math.sin(a)
        pts.append((hw * math.copysign(abs(c) ** (2 / n), c), hh * math.copysign(abs(s_) ** (2 / n), s_)))
    return pts


def build_mirrors(paint, dark, mirror):
    """
    ドアミラー。図の形: 横の図では丸みのある四角で、窓の前の下の角から腕で支える。前の図・後ろの図では横長の丸い四角、
    上の図では外の端が後ろへ流れる涙の形。位置と大きさは、Claude が図で測った値（ケース 幅 16cm・高さ 10.5cm・前後 12cm）。
      - ケース: 後ろ（鏡の面）から前へ断面をつなぎ、前は丸く細くする（ボディの色）
      - 鏡: 後ろの面の内側を 9mm へこませ、ふちを黒、面を鏡にする
      - 腕: ボディの横の面から、ケースの内側の下へ（ボディの色）
    材料: 0 = ボディの色、1 = 黒、2 = 鏡。右を作り、左は裏返して写す
    """
    # 位置は設定の parts.mirror.side（横の図の、ケースの真ん中の画素）。無ければ 1 台目（Kaze 200T）の値
    px, py = part_config("mirror", {"side": [458, 201]})["side"]
    y0, zc = view_point("side", px, py)              # ケースの前後の真ん中・高さの真ん中
    hw, hh, depth = 0.080, 0.0525, 0.12
    z_arm = zc - 0.055                               # 腕の付け根の高さ（窓の下の端のあたり）
    hit, _ = surface((2.0, y0 + 0.015, z_arm), (-1.0, 0.0, 0.0))
    xb = hit.x if hit is not None else section_width(y0, z_arm)
    x_in = xb + 0.05                                  # ケースの内側の端（付け根から 5cm 外）
    cx = x_in + hw
    ring = rounded_rect(hw, hh)

    bm = bmesh.new()
    # ケース: t = 0（後ろ）〜 1（前）。後ろ 35% は同じ大きさ、そこから前へ丸く細くなる。前ほど内側へ寄せる（外の端が後ろへ流れる）
    rings = []
    steps = 12
    for i in range(steps + 1):
        t = i / steps
        y = y0 - depth / 2 + depth * t
        u = max(0.0, (t - 0.35) / 0.65)
        sc = max(0.10, math.sqrt(max(0.0, 1.0 - u * u)))
        shift = -(1.0 - sc) * hw * 0.45
        rings.append([bm.verts.new((cx + shift + x * sc, y, zc + z * sc)) for x, z in ring])
    k = len(ring)
    for a, b in zip(rings[:-1], rings[1:]):
        for j in range(k):
            bm.faces.new((a[j], a[(j + 1) % k], b[(j + 1) % k], b[j])).material_index = 0
    nose = bm.verts.new((cx - hw * 0.45 * 0.9, y0 + depth / 2 + 0.004, zc))
    last = rings[-1]
    for j in range(k):
        bm.faces.new((last[j], last[(j + 1) % k], nose)).material_index = 0
    # 鏡: 後ろの輪の内側に、ふち（ボディの色）→ 黒い段 → 鏡の面
    back = rings[0]
    yb = y0 - depth / 2
    rim = 0.008
    inner = [bm.verts.new((cx + x * (hw - rim) / hw, yb, zc + z * (hh - rim) / hh)) for x, z in ring]
    deep = [bm.verts.new((cx + x * (hw - rim) / hw, yb + 0.009, zc + z * (hh - rim) / hh)) for x, z in ring]
    center = bm.verts.new((cx, yb + 0.009, zc))
    for j in range(k):
        n_ = (j + 1) % k
        bm.faces.new((back[n_], back[j], inner[j], inner[n_])).material_index = 0
        bm.faces.new((inner[n_], inner[j], deep[j], deep[n_])).material_index = 1
        bm.faces.new((deep[n_], deep[j], center)).material_index = 2
    # 腕: ボディ（少しめりこませる）から、ケースの内側の下へ。断面は前後に長い楕円（根元は太く）
    def arm_ring(x, y, z, chord, thick, n=14):
        return [bm.verts.new((x, y + chord / 2 * math.cos(2 * math.pi * i / n), z + thick / 2 * math.sin(2 * math.pi * i / n)))
                for i in range(n)]
    base = arm_ring(xb - 0.015, y0 + 0.012, z_arm, 0.085, 0.032)
    mid = arm_ring(xb + 0.02, y0 + 0.006, z_arm + 0.012, 0.06, 0.022)
    tip = arm_ring(x_in + 0.025, y0, zc - 0.022, 0.05, 0.018)
    arm = [base, mid, tip]
    na = len(base)
    for a, b in zip(arm[:-1], arm[1:]):
        for j in range(na):
            bm.faces.new((a[j], a[(j + 1) % na], b[(j + 1) % na], b[j])).material_index = 0
    for cap, flip in ((base, True), (tip, False)):
        c = bm.verts.new(tuple(sum(v.co[i] for v in cap) / na for i in range(3)))
        for j in range(na):
            tri = (cap[j], cap[(j + 1) % na], c) if not flip else (cap[(j + 1) % na], cap[j], c)
            bm.faces.new(tri).material_index = 0
    right = finish("Mirror_R", bm, [paint, dark, mirror], smooth=True, sharp_deg=50)
    # 左: 右の形を裏返す（面の表裏も直す）
    bm = bmesh.new()
    bm.from_mesh(right.data)
    for v in bm.verts:
        v.co.x = -v.co.x
    bmesh.ops.reverse_faces(bm, faces=list(bm.faces))
    left = finish("Mirror_L", bm, [paint, dark, mirror], smooth=True, sharp_deg=50)
    print(f"[CAR] ミラー: 付け根 x={xb:.3f} m・外の端 x={cx + hw:.3f} m（全体の幅 {2 * (cx + hw):.3f} m）")
    return right, left


# =====================================================================================
# 屋根の無い車（オープンカー）の部品: フロントガラス・座席・ロールバー・ハンドル（Kogarashi S。2026-12-06）
# 設定の parts に windshield・seats・rollHoops があるときだけ作る（屋根のある車には作らない）
# =====================================================================================

def side_px(px, py):
    return view_point("side", px, py)


def tube(bm, path, radius, material_index, segs=12, loop=False):
    """
    折れ線 path に沿った、丸い断面の管（ロールバー・ハンドルの輪）。loop = True なら、最後の点と最初の点もつなぐ（輪）。
    断面の向きは、前の点の向きを少しずつ回して決める（急に回って管がねじれないように）。
    """
    pts = [Vector(p) for p in path]
    n = len(pts)
    side = None
    rings = []
    for i, p in enumerate(pts):
        if loop:
            t = pts[(i + 1) % n] - pts[i - 1]
        else:
            t = pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]
        t.normalize()
        side = t.orthogonal().normalized() if side is None else (side - t * side.dot(t)).normalized()
        up = t.cross(side)
        rings.append([tuple(p + radius * (math.cos(2 * math.pi * k / segs) * side + math.sin(2 * math.pi * k / segs) * up))
                      for k in range(segs)])
    if loop:
        rings.append(rings[0])
    loft_strips(bm, rings, material_index, close_ends=not loop)


def windshield_surface():
    """
    フロントガラスの面 S(u, v)。u = -1（左）〜 1（右）、v = 0（下の端）〜 1（上の端）。点は (x, y, z) [m]。
      - 横の図の線（baseFront → topFront）は、外の端（柱）の線。真ん中は、下の方ほど前に出る（sweep。上の図で前に丸い）
      - 幅は前の図の、下の端と上の端の幅（ボディの幅に対する割合）。上の枠は、真ん中が高い弓なり（archPx）
      - 下の端は、ボディの面（ダッシュボードの上）から 2cm 下に埋める（すき間が見えないように）
    """
    cfg = P["parts"]["windshield"]
    sd, fr = cfg["side"], cfg["front"]
    yb, zb = side_px(*sd["baseFront"])
    yt, zt = side_px(*sd["topFront"])
    hb = fr["baseHalfPx"] / fr["bodyHalfPx"] * HALF_W
    ht = fr["topHalfPx"] / fr["bodyHalfPx"] * HALF_W
    vf = P["views"]["front"]
    arch = fr["archPx"] / (vf["ground"] - vf["roof"]) * HEIGHT
    sweep = cfg.get("sweep", 0.0)
    base_z = {}

    def bottom(u):
        key = round(u, 5)
        if key not in base_z:
            loc, _ = surface((u * hb, yb + sweep * (1 - u * u), 3.0), (0, 0, -1))
            base_z[key] = (loc.z if loc is not None else zb) - 0.02
        return base_z[key]

    def S(u, v):
        x = u * (hb + (ht - hb) * v)
        y = yb + (yt - yb) * v + sweep * (1 - v) * (1 - u * u)
        z = bottom(u) + (zt - arch * u * u - bottom(u)) * v
        return Vector((x, y, z))
    return S


def build_windshield(glass, dark):
    """フロントガラス（厚さ 8mm の黒いガラスの板）と、まわりの黒い枠（幅 5cm・厚さ 3.5cm の柱と上の枠）。"""
    S = windshield_surface()

    def normal(u, v):  # 面の外向き（前・上）
        e = 1e-3
        du = S(min(u + e, 1.0), v) - S(max(u - e, -1.0), v)
        dv = S(u, min(v + e, 1.0)) - S(u, max(v - e, 0.0))
        return dv.cross(du).normalized()

    bm = bmesh.new()
    # ガラス: ふちは枠の中に隠れるので、少し内側まで
    nu, nv = 24, 10
    rings = []
    for j in range(nv + 1):
        v = 0.97 * j / nv
        us = [-0.97 + 1.94 * i / nu for i in range(nu + 1)]
        front = [S(u, v) for u in us]
        back = [S(u, v) - normal(u, v) * 0.008 for u in reversed(us)]
        rings.append([tuple(p) for p in front + back])
    loft_strips(bm, rings, 0)
    # 枠: 左の柱（下 → 上）→ 上の枠（左 → 右）→ 右の柱（上 → 下）
    path = [(-1.0, k / 8) for k in range(9)] + [(-1.0 + 2 * k / 16, 1.0) for k in range(1, 16)] + [(1.0, 1 - k / 8) for k in range(9)]
    width, depth = 0.05, 0.035
    frame_rings = []
    for u, v in path:
        p, n = S(u, v), normal(u, v)
        du = -math.copysign(1.0, u) if abs(u) > 0.999 else 0.0
        dv = -1.0 if v > 0.999 else 0.0
        q = S(u + du * 0.08, v + dv * 0.08)
        inward = q - p
        inward = (inward - n * inward.dot(n)).normalized()
        a = p - inward * 0.01
        b = p + inward * (width - 0.01)
        frame_rings.append([tuple(a + n * depth * 0.5), tuple(b + n * depth * 0.5), tuple(b - n * depth * 0.5), tuple(a - n * depth * 0.5)])
    loft_strips(bm, frame_rings, 1)
    top = S(0.0, 1.0)
    print(f"[CAR] フロントガラス: 上の枠の高さ {top.z + depth * 0.5:.3f} m・下の幅 {2 * S(1.0, 0.0).x:.3f} m・上の幅 {2 * S(1.0, 1.0).x:.3f} m")
    return finish("Windshield", bm, [glass, dark], smooth=True, sharp_deg=50)


def seat_layout():
    """座席の左右の位置（x のリスト）・背もたれの後ろの前後の位置・座面の前の端・床の高さ。"""
    cfg = P["parts"]["seats"]
    xs = [view_point("top", px, py)[0] for px, py in cfg["top"]["centers"]]
    # 左右の真ん中から同じだけ離す（図の読み取りの 1 画素の差で、左右がずれないように）
    half = sum(abs(x) for x in xs) / len(xs)
    xs = [math.copysign(half, x) for x in xs]
    y_back = side_px(cfg["side"]["back"], 0)[0]
    y_front = side_px(cfg["side"]["front"], 0)[0]
    # 床: 座席のくぼみ（features）の底。光線を上から当てて調べる（決めうちの高さにしない）
    floors = []
    for x in xs:
        loc, _ = surface((x, (y_back + y_front) / 2, 3.0), (0, 0, -1))
        floors.append(loc.z if loc is not None else 0.3)
    return xs, y_back, y_front, floors


def build_seats(seat_mat, shell_mat):
    """座席 2 つ（バケットシート）。座面・背もたれ（上が細い）・横のふくらみ。背もたれは 15 度後ろへ倒す。"""
    xs, y_back, y_front, floors = seat_layout()
    bm = bmesh.new()
    recline = math.radians(15)
    for x, floor in zip(xs, floors):
        y0 = y_back + 0.10                       # 背もたれの前の面の下
        length = max(0.35, y_front - y0)         # 座面の前後の長さ
        # 座面（前が 3cm 高い）と、座る所の左右のふくらみ
        for f in box_between(bm, [(x - 0.24, y0, floor), (x + 0.24, y0, floor), (x + 0.24, y0 + length, floor), (x - 0.24, y0 + length, floor),
                                  (x - 0.24, y0, floor + 0.12), (x + 0.24, y0, floor + 0.12), (x + 0.24, y0 + length, floor + 0.15), (x - 0.24, y0 + length, floor + 0.15)]):
            f.material_index = 0
        for sx in (-1, 1):
            xa, xb = x + sx * 0.19, x + sx * 0.25
            for f in box_between(bm, [(xa, y0, floor + 0.1), (xb, y0, floor + 0.1), (xb, y0 + length * 0.9, floor + 0.12), (xa, y0 + length * 0.9, floor + 0.12),
                                      (xa, y0, floor + 0.18), (xb, y0, floor + 0.18), (xb, y0 + length * 0.9, floor + 0.2), (xa, y0 + length * 0.9, floor + 0.2)]):
                f.material_index = 1

        # 背もたれ: 下の幅 0.50m → 上の幅 0.30m、高さ 0.52m、厚さ 0.10m。下の前の角を中心に後ろへ倒す
        def back_point(dx, h, t):
            return (x + dx, y0 - h * math.sin(recline) - t * math.cos(recline), floor + 0.08 + h * math.cos(recline) - t * math.sin(recline))
        h1 = 0.52
        for f in box_between(bm, [back_point(-0.25, 0, 0), back_point(0.25, 0, 0), back_point(0.25, 0, 0.10), back_point(-0.25, 0, 0.10),
                                  back_point(-0.15, h1, 0), back_point(0.15, h1, 0), back_point(0.15, h1, 0.10), back_point(-0.15, h1, 0.10)]):
            f.material_index = 1
        # 背もたれの前のクッション（少し細く、前へ 3cm）
        for f in box_between(bm, [back_point(-0.19, 0.08, -0.03), back_point(0.19, 0.08, -0.03), back_point(0.19, 0.08, 0.0), back_point(-0.19, 0.08, 0.0),
                                  back_point(-0.11, h1 - 0.04, -0.03), back_point(0.11, h1 - 0.04, -0.03), back_point(0.11, h1 - 0.04, 0.0), back_point(-0.11, h1 - 0.04, 0.0)]):
            f.material_index = 0
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=0.012, segments=2, affect="EDGES", clamp_overlap=True)
    print(f"[CAR] 座席: x = {', '.join(f'{x:.3f}' for x in xs)} m・床の高さ {', '.join(f'{z:.3f}' for z in floors)} m")
    return finish("Seats", bm, [seat_mat, shell_mat], smooth=True, sharp_deg=60)


def build_roll_hoops(metal):
    """座席の後ろの、輪の形のロールバー（ひっくり返ったときに守る棒）。座席ごとに 1 つ、上が少し後ろへ傾く。"""
    cfg = P["parts"]["rollHoops"]
    xs, _, _, _ = seat_layout()
    ya = side_px(cfg["side"]["x"][0], 0)[0]
    yb_ = side_px(cfg["side"]["x"][1], 0)[0]
    y_mid = (ya + yb_) / 2
    z_top = side_px(0, cfg["side"]["top"])[1]
    belt = surface((xs[0] + 0.34, y_mid, 3.0), (0, 0, -1))[0]
    z_base = (belt.z if belt is not None else z_top - 0.3) - 0.12   # ボディに 12cm 埋める
    half, r = 0.16, 0.024
    rake = math.radians(8)
    bm = bmesh.new()
    for x in xs:
        path = []
        z_bend = z_top - r - half
        for k in range(5):  # 左の足（下 → 上）
            path.append((x - half, 0.0, z_base + (z_bend - z_base) * k / 5))
        for k in range(13):  # 上の半円
            a = math.pi * k / 12
            path.append((x - half * math.cos(a), 0.0, z_bend + half * math.sin(a)))
        for k in range(1, 6):  # 右の足（上 → 下）
            path.append((x + half, 0.0, z_bend - (z_bend - z_base) * k / 5))
        path = [(px, y_mid - (pz - z_base) * math.tan(rake), pz) for px, _, pz in path]
        tube(bm, path, r, 0, segs=12)
    print(f"[CAR] ロールバー: 上の高さ {z_top:.3f} m・付け根 {z_base:.3f} m")
    return finish("RollHoops", bm, [metal], smooth=True, sharp_deg=60)


def build_steering(dark):
    """ハンドル（右ハンドル。日本の車）: 輪・真ん中・3 本の腕・前へのびる軸。"""
    xs, y_back, y_front, floors = seat_layout()
    x = max(xs)  # 右の座席（+X が右）
    belt = side_px(0, P["parts"]["windshield"]["side"]["baseRear"][1])[1] if "windshield" in P["parts"] else max(floors) + 0.4
    center = Vector((x, y_front + 0.08, belt - 0.13))
    tilt = math.radians(28)                         # 上が運転する人の方へ傾く
    n = Vector((0.0, -math.cos(tilt), math.sin(tilt)))  # 輪の面の向き（運転する人の方）
    side = Vector((1.0, 0.0, 0.0))
    up = n.cross(side).normalized()
    if up.z < 0:
        up = -up
    radius = 0.18
    bm = bmesh.new()
    ring = [tuple(center + radius * (math.cos(2 * math.pi * k / 40) * side + math.sin(2 * math.pi * k / 40) * up)) for k in range(40)]
    tube(bm, ring, 0.016, 0, segs=10, loop=True)
    for ang in (0.0, math.pi, -math.pi / 2):        # 左右と下の腕
        end = center + radius * (math.cos(ang) * side + math.sin(ang) * up)
        tube(bm, [tuple(center), tuple(center + (end - center) * 0.5), tuple(end)], 0.012, 0, segs=8)
    hub = [tuple(center - n * 0.03), tuple(center - n * 0.01)]
    tube(bm, hub, 0.05, 0, segs=16)
    column_end = center - n * 0.38 + Vector((0, 0, -0.08))
    tube(bm, [tuple(center - n * 0.02), tuple(column_end)], 0.03, 0, segs=10)
    print(f"[CAR] ハンドル: 真ん中 ({center.x:.3f}, {center.y:.3f}, {center.z:.3f}) m")
    return finish("Steering", bm, [dark], smooth=True, sharp_deg=60)



# =====================================================================================
# ゲーム（Unity）に入れる FBX
# =====================================================================================

# FBX に入れる部品の名前（ゲームの CarFactory は、この名前で部品を探す）
EXPORT_PARTS = ["Body", "Mirror_R", "Mirror_L", "Exhaust", "Projectors", "Intercooler", "Rivets",
                "Splitter", "Canards", "SideSkirts", "Wing_Lip", "Wing_Duck", "Wing_GT",
                "Windshield", "Seats", "RollHoops", "Steering"]  # 最後の 4 つは屋根の無い車だけ


def export_fbx(path):
    """
    ゲームに入れる FBX を書き出す。
      - ボディと、ボディに付く部品（ウイングはぜんぶ。どれを出すかはゲームが決める）
      - 車輪は、原点に置いた 1 つ（右の車輪の向き。外側が +X）と、ブレーキの右と左。
        ゲームが、走り（CarSpec）の車輪の位置に 4 つ置き、タイヤとホイールを回す（ブレーキは回さない）
    向き: Blender の X（右）・Y（前）・Z（上）が、Unity の X（右）・Z（前）・Y（上）になるように書き出す
    （Unity のテスト CarModelImportTests で、長さ・幅・向きを確かめる）。
    """
    names = [n for n in EXPORT_PARTS + list(WING_VARIANTS) if n in bpy.data.objects]  # 車によって無い部品（リベットなど）は飛ばす
    wheel = bpy.data.objects.new("Wheel", bpy.data.objects["Wheel_FR"].data)
    brake_r = bpy.data.objects.new("Brake_R", bpy.data.objects["Brake_FR"].data)
    # 左のブレーキは、右を裏返した形（キャリパーが後ろ上に来るように）。裏返すと面の表裏も逆になるので、向きを直す
    left = bpy.data.objects["Brake_FR"].data.copy()
    left.name = "BrakeLeft"
    bm = bmesh.new()
    bm.from_mesh(left)
    for v in bm.verts:
        v.co.x = -v.co.x
    bmesh.ops.reverse_faces(bm, faces=list(bm.faces))
    bm.to_mesh(left)
    bm.free()
    brake_l = bpy.data.objects.new("Brake_L", left)
    for obj in (wheel, brake_r, brake_l):
        bpy.context.scene.collection.objects.link(obj)
    names += ["Wheel", "Brake_R", "Brake_L"]

    bpy.ops.object.select_all(action="DESELECT")
    tris = 0
    for name in names:
        obj = bpy.data.objects[name]
        obj.select_set(True)
        tris += sum(len(p.vertices) - 2 for p in obj.data.polygons)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=True,
        use_mesh_modifiers=True, mesh_smooth_type="FACE", use_tspace=False,
        add_leaf_bones=False, bake_anim=False, path_mode="AUTO", embed_textures=False)
    print(f"[CAR] FBX を書き出した: {path}（部品 {len(names)}・三角形 {tris}）")
    # 書き出し用に足した物は消す（car.blend には残さない）
    for obj in (wheel, brake_r, brake_l):
        bpy.data.objects.remove(obj)
    bpy.data.meshes.remove(left)


# =====================================================================================
# 材料・光・カメラ
# =====================================================================================

def material(name, color, metallic=0.0, roughness=0.5, coat=0.0, emission=None, strength=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Metallic"].default_value = metallic
    b.inputs["Roughness"].default_value = roughness
    if coat > 0:
        b.inputs["Coat Weight"].default_value = coat
        b.inputs["Coat Roughness"].default_value = 0.03
    if emission is not None:
        b.inputs["Emission Color"].default_value = (*emission, 1)
        b.inputs["Emission Strength"].default_value = strength
    return m


def setup_world():
    sc = bpy.context.scene
    world = bpy.data.worlds.new("World")
    sc.world = world
    world.use_nodes = True
    nt = world.node_tree
    hdr_dir = bpy.utils.system_resource("DATAFILES", path="studiolights/world")
    hdr = None
    for name in ("city.exr", "courtyard.exr", "sunset.exr", "forest.exr"):
        if hdr_dir and os.path.exists(os.path.join(hdr_dir, name)):
            hdr = os.path.join(hdr_dir, name)
            break
    bg = nt.nodes.get("Background")
    if hdr:
        env = nt.nodes.new("ShaderNodeTexEnvironment")
        env.image = bpy.data.images.load(hdr)
        nt.links.new(env.outputs["Color"], bg.inputs["Color"])
        bg.inputs["Strength"].default_value = 1.0
        print("[CAR] まわりの景色の光:", os.path.basename(hdr))
    else:
        bg.inputs["Color"].default_value = (0.7, 0.75, 0.8, 1)
    sun = bpy.data.lights.new("Sun", "SUN")
    sun.energy = 3.0
    sun.angle = math.radians(3)
    so = bpy.data.objects.new("Sun", sun)
    so.rotation_euler = (math.radians(50), math.radians(10), math.radians(140))
    sc.collection.objects.link(so)
    # 地面
    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, 0))
    ground = bpy.context.active_object
    ground.name = "Ground"
    ground.data.materials.append(material("Ground", (0.32, 0.32, 0.33), roughness=0.8))


def camera(name, location, rotation, ortho_scale=None, lens=50):
    cam = bpy.data.cameras.new(name)
    if ortho_scale:
        cam.type = "ORTHO"
        cam.ortho_scale = ortho_scale
    else:
        cam.lens = lens
    obj = bpy.data.objects.new(name, cam)
    obj.location = location
    obj.rotation_euler = rotation
    bpy.context.scene.collection.objects.link(obj)
    return obj


def look_at(obj, target):
    direction = Vector(target) - obj.location
    obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


# 描く画像を絞る（確かめるときに速くする）。例: CAR_RENDER_ONLY=front34,close_flare_front。空ならぜんぶ
RENDER_ONLY = {n for n in os.environ.get("CAR_RENDER_ONLY", "").split(",") if n}


def want(name):
    return not RENDER_ONLY or name in RENDER_ONLY


def render_all(meta):
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.film_transparent = False
    sc.view_settings.view_transform = "AgX"
    ground = bpy.data.objects["Ground"]
    MPP = 0.004  # まっすぐ見た図の、1 画素の大きさ [m]
    cy = (Y_FRONT + Y_REAR) / 2
    cz = HEIGHT / 2 + 0.05
    ortho = {
        # 名前: (カメラの位置, 向き, 横の画素, 縦の画素, 画像の右が車のどの向きか, 画像の上が車のどの向きか)
        "side": ((-10, cy, cz), (math.pi / 2, 0, -math.pi / 2), 1150, 360, (0, -1, 0), (0, 0, 1)),
        "front": ((0, 10, cz), (math.pi / 2, 0, math.pi), 560, 360, (-1, 0, 0), (0, 0, 1)),
        "rear": ((0, -10, cz), (math.pi / 2, 0, 0), 560, 360, (1, 0, 0), (0, 0, 1)),
        "top": ((0, cy, 10), (0, 0, -math.pi / 2), 1150, 560, (0, -1, 0), (1, 0, 0)),
    }
    meta["ortho"] = {}
    for name, (loc, rot, w, h, right, up) in ortho.items():
        if not want(name):
            continue
        cam = camera(f"Cam_{name}", loc, rot, ortho_scale=max(w, h) * MPP)
        sc.camera = cam
        sc.render.resolution_x, sc.render.resolution_y = w, h
        ground.hide_render = name == "top"  # 上からの図は、地面を消す（車の形だけ見る）
        sc.render.filepath = os.path.join(OUT, f"render_{name}.png")
        bpy.ops.render.render(write_still=True)
        meta["ortho"][name] = {"center": loc, "mpp": MPP, "size": [w, h], "right": right, "up": up}
    ground.hide_render = False
    # 斜めから（ゲームの写真のような見え方）
    sc.render.resolution_x, sc.render.resolution_y = 1600, 900
    for name, loc in (("front34", (-5.2, 5.6, 1.6)), ("rear34", (4.8, -5.8, 1.9)), ("low_front", (-2.6, 5.4, 0.55))):
        if not want(name):
            continue
        cam = camera(f"Cam_{name}", loc, (0, 0, 0), lens=50)
        look_at(cam, (0, 0, 0.55))
        sc.camera = cam
        sc.render.filepath = os.path.join(OUT, f"render_{name}.png")
        bpy.ops.render.render(write_still=True)
    # ゲームで追いかけるカメラと同じ位置（ChaseCamera: 後ろ 6.2m・高さ 2.1m・車の 1.0m 上を見る・縦の視野 60 度）
    # 近くから（前と後ろのフェンダー・ミラー。映りこみのでこぼこを見る）
    wheel_y = P["wheelsY"]
    for name, loc, target in (("close_flare_front", (-2.4, wheel_y[0] + 2.0, 1.25), (-0.8, wheel_y[0] + 0.25, 0.6)),
                              ("close_flare_rear", (-2.6, wheel_y[1] - 1.6, 1.35), (-0.8, wheel_y[1] - 0.1, 0.62)),
                              # 後ろのランプ・前のライトを近くから（丸いランプの形・すじの端を見る。2026-12-06）
                              ("close_rear", (0.9, Y_REAR - 2.2, 1.15), (-0.35, Y_REAR, 0.7)),
                              ("close_front", (0.9, Y_FRONT + 2.2, 1.1), (-0.35, Y_FRONT, 0.6)),
                              # 屋根の無い車の座席まわり（斜め後ろの上から。2026-12-06）
                              ("close_cockpit", (-1.9, -2.3, 2.3), (0.0, 0.0, 0.55))):
        if not want(name) or (name == "close_cockpit" and "seats" not in P.get("parts", {})):
            continue
        cam = camera(f"Cam_{name}", loc, (0, 0, 0), lens=50)
        look_at(cam, target)
        sc.camera = cam
        sc.render.filepath = os.path.join(OUT, f"render_{name}.png")
        bpy.ops.render.render(write_still=True)
    for name, loc in (("chase", (0, -6.2, 2.1)), ("chase_side", (-2.4, -5.7, 2.1))):
        if not want(name):
            continue
        cam = camera(f"Cam_{name}", loc, (0, 0, 0))
        cam.data.sensor_fit = "VERTICAL"
        cam.data.angle_y = math.radians(60)
        look_at(cam, (0, 0, 1.0))
        sc.camera = cam
        sc.render.filepath = os.path.join(OUT, f"render_{name}.png")
        bpy.ops.render.render(write_still=True)
    if not want("wing"):
        with open(os.path.join(OUT, "renders.json"), "w", encoding="utf-8") as f:
            json.dump(meta, f, indent=1)
        return
    # ウイングの 3 段階を、同じ位置から見比べる（render_wing_0.png・_1・_2）
    levels = [bpy.data.objects[n] for n in ("Wing_Lip", "Wing_Duck", "Wing_GT")]
    cam = camera("Cam_wing", (2.9, -5.0, 1.75), (0, 0, 0), lens=50)
    look_at(cam, (0, -1.3, 0.65))
    sc.camera = cam
    for level in range(3):
        for k, obj in enumerate(levels):
            obj.hide_render = k != level
        sc.render.filepath = os.path.join(OUT, f"render_wing_{level}.png")
        bpy.ops.render.render(write_still=True)
    for k, obj in enumerate(levels):
        obj.hide_render = k != 2
    # GT ウイングのいろいろを、ゲームのカメラの位置と、斜め後ろの近くから（render_wingset_<番号>_chase.png・_34.png）
    wings = [bpy.data.objects["Wing_GT"]] + [bpy.data.objects[n] for n in WING_VARIANTS]
    sc.render.resolution_x, sc.render.resolution_y = 960, 540
    chase = camera("Cam_wset_chase", (-1.2, -6.2, 2.1), (0, 0, 0))
    chase.data.sensor_fit = "VERTICAL"
    chase.data.angle_y = math.radians(60)
    look_at(chase, (0, 0, 1.0))
    near = camera("Cam_wset_34", (3.4, -5.2, 2.0), (0, 0, 0), lens=45)
    look_at(near, (0, -1.4, 0.85))
    above = camera("Cam_wset_above", (-1.3, -4.3, 3.0), (0, 0, 0), lens=55)  # 後ろの上から見下ろす（翼の段や、支柱の付き方が見える）
    look_at(above, (0, -1.85, 1.05))
    for k, wing in enumerate(wings):
        for obj in wings:
            obj.hide_render = obj is not wing
        for cam, tag in ((chase, "chase"), (near, "34"), (above, "above")):
            sc.camera = cam
            sc.render.filepath = os.path.join(OUT, f"render_wingset_{k + 1}_{tag}.png")
            bpy.ops.render.render(write_still=True)
    for obj in wings:
        obj.hide_render = obj.name != "Wing_GT"
    meta["wingset"] = ["図のウイング"] + [spec["label"] for spec in WING_VARIANTS.values()]
    with open(os.path.join(OUT, "renders.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f, indent=1)


# =====================================================================================

def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    LEADS[:] = [leading_edges(poly) for _, poly, _, _ in FLARES]
    for (_, poly, _, _), lead in zip(FLARES, LEADS):
        print("[CAR] オーバーフェンダーの前のふちの辺:", [(round(a[0], 2), round(a[1], 2)) for a, _ in lead])
    paint = material("Paint", (0.55, 0.03, 0.03), metallic=0.6, roughness=0.32, coat=1.0)
    glass = material("Glass", (0.01, 0.012, 0.015), roughness=0.04)
    head = material("Headlight", (0.8, 0.82, 0.85), metallic=0.9, roughness=0.08, emission=(1, 1, 1), strength=0.4)
    dark = material("Dark", (0.02, 0.02, 0.02), roughness=0.6)
    tail = material("Taillight", (0.5, 0.01, 0.01), roughness=0.1, emission=(1, 0.02, 0.02), strength=0.6)
    well = material("WheelWell", (0.015, 0.015, 0.015), roughness=0.9)
    tire = material("Tire", (0.025, 0.025, 0.025), roughness=0.75)
    rim = material("Rim", (0.62, 0.63, 0.66), metallic=1.0, roughness=0.25)
    inner = material("RimInner", (0.05, 0.05, 0.055), metallic=0.6, roughness=0.5)
    nut = material("Nut", (0.12, 0.12, 0.13), metallic=1.0, roughness=0.3)
    disc = material("BrakeDisc", (0.32, 0.32, 0.33), metallic=1.0, roughness=0.45)
    caliper = material("Caliper", (0.6, 0.04, 0.03), roughness=0.35)
    wing = material("WingCarbon", (0.02, 0.02, 0.022), roughness=0.25, coat=0.8)
    chrome = material("Chrome", (0.8, 0.8, 0.82), metallic=1.0, roughness=0.12)

    gap = material("Gap", (0.008, 0.008, 0.008), roughness=0.8)
    housing = material("LightHousing", (0.06, 0.06, 0.065), metallic=0.8, roughness=0.35)
    plate = material("Plate", (0.78, 0.78, 0.76), roughness=0.45)
    carbon = material("Carbon", (0.02, 0.02, 0.022), roughness=0.5, coat=0.15)
    lens = material("Lens", (0.9, 0.92, 1.0), roughness=0.05, emission=(1, 1, 1), strength=1.5)
    metal = material("Aluminium", (0.55, 0.56, 0.58), metallic=1.0, roughness=0.35)
    tail_bar = material("TaillightBar", (0.9, 0.05, 0.03), roughness=0.1, emission=(1, 0.05, 0.02), strength=4.0)
    mirror_glass = material("MirrorGlass", (0.85, 0.86, 0.88), metallic=1.0, roughness=0.03)

    body = build_body()
    for m in (paint, glass, head, dark, tail, gap, housing, plate, tail_bar):
        body.data.materials.append(m)
    # 図の中の線から作る形（features）が、上のほかの材料を使うときだけ足す（Kogarashi S の座席の後ろのカバーの Carbon など。
    # 使わない車には足さない。足すと、使わない材料も FBX に入るので）
    extra = {f.get(k) for f in P.get("features", []) for k in ("material", "wall", "on")} - {None}
    for m in (carbon, metal):
        if m.name in extra and m.name not in body.data.materials:
            body.data.materials.append(m)
    cut_wheel_arches(body, well)
    shape_regions(body)
    BODY.append(body)
    for p in body.data.polygons:
        p.use_smooth = True
    body.data.set_sharp_from_angle(angle=math.radians(50))
    build_wheels(tire, rim, inner, nut, disc, caliper)
    build_mirrors(paint, dark, mirror_glass)
    # 屋根の無い車（設定の parts に書いてあるときだけ）: フロントガラス・座席・ロールバー・ハンドル
    parts_cfg = P.get("parts", {})
    if "windshield" in parts_cfg:
        build_windshield(glass, dark)
    if "seats" in parts_cfg:
        seat = material("Seat", (0.035, 0.035, 0.038), roughness=0.85)  # 座席の布（ゲームでは CarFactory の Seat）
        build_seats(seat, carbon)
        build_steering(dark)
    if "rollHoops" in parts_cfg:
        build_roll_hoops(metal)
    # ウイングの 3 段階（ゲームのエアロパーツ）: 0 = リップ・1 = ダックテール・2 = GT ウイング（図の羽）。
    # 0 と 1 はボディと同じ色（ゲームで塗装の色を替えると一緒に替わる）
    lip = build_trunk_spoiler("Wing_Lip", 0.018, 0.07, paint)
    if "duck" in parts_cfg:
        # 図に描いてあるスポイラーを、段階 1（ダックテール）にする（Yogiri 280R。2026-12-07）
        duck = build_drawn_spoiler("Wing_Duck", paint)
    else:
        duck = build_trunk_spoiler("Wing_Duck", 0.06, 0.20, paint)
    build_wing_gt(wing, dark)
    # GT ウイングのいろいろ（図の羽のほかに）。ふつうの画像では隠し、render_wingset で 1 つずつ見せる
    variants = [build_wing(name, wing_variant(spec), carbon, dark) for name, spec in WING_VARIANTS.items()]
    for obj in [lip, duck] + variants:
        obj.hide_render = True  # ふつうの画像は、図と同じ GT ウイングで作る
    if "duck" in parts_cfg:
        # 図にスポイラーが描いてある車（GT ウイングは無い）: ふつうの画像は、図と同じスポイラーで作る
        duck.hide_render = False
        bpy.data.objects["Wing_GT"].hide_render = True
    build_exhausts(chrome, dark)
    build_projectors(chrome, lens)
    build_intercooler(metal, dark)
    build_rivets(nut)
    build_splitter(carbon)
    build_canards(carbon)
    build_side_skirts(carbon)
    setup_world()

    # 幅を確かめる（左右の いちばん外 [m]）。ボディ・タイヤ・前と横の部品
    for name in ("Body", "Wheel_FR", "Splitter", "Canards", "SideSkirts", "Rivets", "Wing_GT_D"):
        obj = bpy.data.objects.get(name)
        if obj:
            pts = [obj.matrix_world @ v.co for v in obj.data.vertices]
            far = max(pts, key=lambda q: abs(q.x))
            print(f"[CAR] 幅 {name}: 右半分 {abs(far.x):.4f} m（全体 {2 * abs(far.x):.3f} m。いちばん外の所 前後 {far.y:.2f} m・高さ {far.z:.2f} m）")
    # 部品ごとの点の数と範囲（道具を直したとき、形が変わっていないかを比べる用。parts.json）
    summary = {}
    for obj in bpy.data.objects:
        if obj.type != "MESH":
            continue
        pts = [obj.matrix_world @ v.co for v in obj.data.vertices]
        if not pts:
            continue
        summary[obj.name] = {"verts": len(pts),
                             "min": [round(min(q[i] for q in pts), 4) for i in range(3)],
                             "max": [round(max(q[i] for q in pts), 4) for i in range(3)]}
    with open(os.path.join(OUT, "parts.json"), "w", encoding="utf-8") as f:
        json.dump(summary, f, ensure_ascii=False, indent=1, sort_keys=True)
    meta = {"faces": len(body.data.polygons)}
    print(f"[CAR] ボディの面の数: {meta['faces']}")
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "car.blend"))
    if FBX:
        export_fbx(FBX)
    if RENDER:
        render_all(meta)
    print("[CAR] できた:", OUT)


if os.environ.get("CAR_PROBE"):
    # 確かめる用: CAR_PROBE="y,z" で、その位置の幅の数字を出して終わる
    LEADS[:] = [leading_edges(poly) for _, poly, _, _ in FLARES]
    _y, _z = (float(v) for v in os.environ["CAR_PROBE"].split(","))
    print(f"[PROBE] fender={fender(_y, _z):.3f} inset={flare_inset(_y, _z):.4f} weights={flare_weights(_y, _z)} "
          f"lead={[round(lead_factor(i, _y, _z), 3) for i in range(len(FLARES))]} w={section_width(_y, _z):.4f} w_flare={section_width(_y, _z, True):.4f} HALF_W={HALF_W:.4f}")
else:
    main()
