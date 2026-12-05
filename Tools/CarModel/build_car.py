"""
Blender で、三面図から取り出した数字（extract_profiles.py の profiles.json）から車の 3D モデルを作る（2026-12-06、1 台目の試し）。

使い方:
    Blender -b --factory-startup -P build_car.py -- <profiles.json のフォルダ> [--render]

作るもの（このフォルダの中）:
  car.blend        … Blender のファイル（ユーザーも開いて見られる）
  render_*.png     … 確かめるための画像（--render のとき）。横・前・後ろ・上はまっすぐ見た図（三面図と重ねるため）、ほかは斜めから
  renders.json     … まっすぐ見た図の、カメラの位置と 1 画素の大きさ（overlay.py が三面図と重ねるのに使う）

車の座標（Blender）: X = 右、Y = 前、Z = 上。原点は「前後の車軸の真ん中・地面の高さ」（ゲームの車と同じ）。

形の作り方（最初の試し。荒い形で、全体の見え方を確かめる）:
  1. 前から後ろへ、2cm ごとに「断面」を作る。断面の高さは横の図の上の線と下の線、幅は上の図の幅、
     断面の形（高さごとの幅の割合）は前の図（前半）と後ろの図（後半）から
  2. 断面をつないで、右半分の面を作り、左右に写す（ミラー）
  3. タイヤの所を、ゲームのタイヤの大きさに合わせて丸く切り抜く（ブーリアン）
  4. 面ごとに、向いている方向の図を見て、そこが窓・ライト・グリルならその材料にする
  まだ作らないもの: リアウイング・ホイールのスポーク・ディフューザー（デザインが決まってから）
"""
import json
import math
import os
import sys

import bpy
import bmesh
import numpy as np
from mathutils import Vector

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = os.path.abspath(ARGS[0])
RENDER = "--render" in ARGS

with open(os.path.join(OUT, "profiles.json"), encoding="utf-8") as f:
    P = json.load(f)
PHYS = P["physics"]
HALF_W = P["halfWidth"]
HEIGHT = P["height"]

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
Y_FRONT, Y_REAR = float(ys_src.max()), float(ys_src.min())

tf, wf = np.array(P["frontTemplate"]["t"]), gaussian(P["frontTemplate"]["w"], 2.0)
tr, wr = np.array(P["rearTemplate"]["t"]), gaussian(P["rearTemplate"]["w"], 2.0)


def smoothstep(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def fender(y, z):
    """タイヤの近くで、どれだけフェンダーを張り出すか（0〜1）。タイヤの上の端より少し上まで、タイヤを覆う幅にする。"""
    arch_r = PHYS["tireRadius"] + ARCH_GAP
    arch_top = PHYS["tireRadius"] + arch_r
    best = 0.0
    for yw in (PHYS["wheelbase"] / 2, -PHYS["wheelbase"] / 2):
        along_y = smoothstep(arch_r + 0.22, arch_r - 0.02, abs(y - yw))
        below_top = smoothstep(arch_top + 0.10, arch_top - 0.02, z)
        best = max(best, along_y * below_top)
    return best


def section_width(y, z):
    """前後の位置 y・高さ z での、右半分の幅 [m]。"""
    t = z / HEIGHT
    front = float(np.interp(t, tf, wf))
    rear = float(np.interp(t, tr, wr))
    k = smoothstep(0.3, -0.8, y)  # 前の方は前の図、後ろの方は後ろの図の形（真ん中でまぜる）
    w = HALF_W * plan(y) * (front * (1 - k) + rear * k)
    # タイヤの所は、上から見てタイヤがはみ出さないように、フェンダーを張り出す（ワイドボディのオーバーフェンダーの形）
    return w + max(0.0, HALF_W - w) * fender(y, z)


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
    pts = chaikin(pts, 2)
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
# 窓・ライト（図の縁の線で、ボディの面を切ってから、内側の面の材料を替える）
# =====================================================================================

LABEL_NAMES = {2: "Glass", 3: "Headlight", 4: "Dark", 5: "Taillight"}


def view_point(view, px, py):
    """図の画素 → その図の面の上の 2 つの座標（横: (Y, Z)、上: (X, Y)、前・後ろ: (X, Z)）。"""
    v = P["views"][view]
    if view == "side":
        return ((v["xMid"] - px) * v["scale"], (v["ground"] - py) * v["scale"] + v["raise"])
    if view == "top":
        u = (px - v["front"]) / (v["rear"] - v["front"])
        return ((v["centerY"] - py) / v["halfPx"] * HALF_W, Y_FRONT - u * (Y_FRONT - Y_REAR))
    sign = -1.0 if view == "front" else 1.0
    return (sign * (px - v["centerX"]) / v["halfPx"] * HALF_W, (v["ground"] - py) / (v["ground"] - v["roof"]) * HEIGHT)


def region_shapes():
    """切る形の一覧: (材料の名前, 図, 2D の多角形, 奥行きの範囲, 向き)。横の図の形は、左右の両側に使う。"""
    shapes = []
    for r in P["regions"]:
        poly = [view_point(r["view"], px, py) for px, py in r["points"]]
        name = LABEL_NAMES[r["label"]]
        if r["view"] == "side":
            shapes.append((name, "side", poly, (0.15, 1.5), 1))
            shapes.append((name, "side", poly, (-1.5, -0.15), -1))
        elif r["view"] == "top":
            shapes.append((name, "top", poly, (0.65, 2.0), 1))
        elif r["view"] == "front":
            shapes.append((name, "front", poly, (Y_FRONT - 0.7, Y_FRONT + 0.5), 1))
        else:
            shapes.append((name, "rear", poly, (Y_REAR - 0.5, Y_REAR + 0.7), -1))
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


def paint_regions(body):
    """窓・ライト・グリルの縁でボディの面を切り、内側の面の材料を替える。"""
    shapes = region_shapes()
    cutter_index = len(body.data.materials)
    body.data.materials.append(bpy.data.materials.new("Cutter"))
    # 1. 切る道具（柱）をボディに足して、ぶつかる所に線を入れる
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.mode_set(mode="EDIT")
    bm = bmesh.from_edit_mesh(body.data)
    for f in bm.faces:
        f.select = False
    for _, view, poly, depth, _ in shapes:
        before = set(bm.faces)
        prism(bm, view, poly, depth)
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
    # 2. 内側の面の材料を替える（その図の方を向いている面だけ）
    index = {m.name: i for i, m in enumerate(body.data.materials)}
    polys = body.data.polygons
    centers = np.array([p.center[:] for p in polys])
    normals = np.array([p.normal[:] for p in polys])
    paint_faces = np.array([p.material_index == index["Paint"] for p in polys])
    new_index = np.array([p.material_index for p in polys])
    counts = {}
    for name, view, poly, depth, sign in shapes:
        if view == "side":
            pts, d, facing = centers[:, [1, 2]], centers[:, 0], normals[:, 0] * sign
        elif view == "top":
            pts, d, facing = centers[:, [0, 1]], centers[:, 2], normals[:, 2]
        else:
            pts, d, facing = centers[:, [0, 2]], centers[:, 1], normals[:, 1] * sign
        hit = paint_faces & (facing > 0.15) & (d > depth[0]) & (d < depth[1]) & inside(pts, poly)
        new_index[hit] = index[name]
        counts[name] = counts.get(name, 0) + int(hit.sum())
    for p, i in zip(polys, new_index):
        p.material_index = int(i)
    print("[CAR] 窓・ライトにした面の数:", counts)


# =====================================================================================
# タイヤとホイール・ミラー
# =====================================================================================

def build_wheels(tire_mat, rim_mat, hub_mat):
    r = PHYS["tireRadius"]
    w = PHYS["tireWidth"]
    rim_r = 0.229  # 18 インチのホイール
    objs = []
    for i, (x, y, z) in enumerate(wheel_positions()):
        bm = bmesh.new()
        # タイヤ: 断面（角の丸い四角）を、車軸のまわりに回して作る
        prof = []
        half = w / 2
        for a in np.linspace(-math.pi / 2, math.pi / 2, 9):  # 外側の丸み
            prof.append((half * 0.92 * math.sin(a), r - 0.02 + 0.02 * math.cos(a)))
        prof = [(-half, rim_r)] + [(-half * 0.98, r - 0.035)] + prof + [(half * 0.98, r - 0.035), (half, rim_r)]
        verts = [bm.verts.new((px, 0.0, pr)) for px, pr in prof]
        edges = [bm.edges.new((a, b)) for a, b in zip(verts[:-1], verts[1:])]
        bmesh.ops.spin(bm, geom=verts + edges, cent=(0, 0, 0), axis=(1, 0, 0), angle=2 * math.pi, steps=48, use_merge=True)
        tire_faces = list(bm.faces)
        for fc in tire_faces:
            fc.material_index = 0
        # ホイール: 外側の面に、少し引っこんだ円盤（スポークはデザインが決まってから）
        side = 1 if x > 0 else -1
        disc = bmesh.ops.create_circle(bm, cap_ends=True, segments=48, radius=rim_r)
        bmesh.ops.rotate(bm, verts=disc["verts"], cent=(0, 0, 0), matrix=__import__("mathutils").Matrix.Rotation(math.pi / 2, 3, "Y"))
        bmesh.ops.translate(bm, verts=disc["verts"], vec=(side * (half - 0.03), 0, 0))
        for fc in {f for v in disc["verts"] for f in v.link_faces}:
            fc.material_index = 1
        hub = bmesh.ops.create_circle(bm, cap_ends=True, segments=24, radius=0.07)
        bmesh.ops.rotate(bm, verts=hub["verts"], cent=(0, 0, 0), matrix=__import__("mathutils").Matrix.Rotation(math.pi / 2, 3, "Y"))
        bmesh.ops.translate(bm, verts=hub["verts"], vec=(side * (half - 0.025), 0, 0))
        for fc in {f for v in hub["verts"] for f in v.link_faces}:
            fc.material_index = 2
        bmesh.ops.recalc_face_normals(bm, faces=tire_faces)
        mesh = bpy.data.meshes.new(f"Wheel{i}")
        bm.to_mesh(mesh)
        bm.free()
        for m in (tire_mat, rim_mat, hub_mat):
            mesh.materials.append(m)
        obj = bpy.data.objects.new(f"Wheel{i}", mesh)
        obj.location = (x, y, z)
        bpy.context.scene.collection.objects.link(obj)
        for p in mesh.polygons:
            p.use_smooth = True
        objs.append(obj)
    return objs


def build_mirrors(paint, glass):
    """ドアミラー（荒い形）。位置は横の図と上の図から（Claude が画像で測った値）。"""
    side = P["views"]["side"]
    s = side["scale"]
    y = (side["xMid"] - 457) * s
    z = (side["ground"] - 205) * s + side["raise"]
    # ボディの横の面に、少しめりこむ位置（浮かないように）
    x = section_width(y, z - 0.05) + 0.17 / 2 - 0.03
    for sx in (1, -1):
        bpy.ops.mesh.primitive_cube_add(size=1, location=(sx * x, y, z))
        m = bpy.context.active_object
        m.name = "Mirror"
        m.scale = (0.17, 0.09, 0.075)
        bev = m.modifiers.new("Round", "BEVEL")
        bev.width = 0.025
        bev.segments = 3
        m.data.materials.append(paint)
        apply_modifiers(m)
        for p in m.data.polygons:
            p.use_smooth = True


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
        cam = camera(f"Cam_{name}", loc, (0, 0, 0), lens=50)
        look_at(cam, (0, 0, 0.55))
        sc.camera = cam
        sc.render.filepath = os.path.join(OUT, f"render_{name}.png")
        bpy.ops.render.render(write_still=True)
    with open(os.path.join(OUT, "renders.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f, indent=1)


# =====================================================================================

def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    paint = material("Paint", (0.55, 0.03, 0.03), metallic=0.6, roughness=0.32, coat=1.0)
    glass = material("Glass", (0.01, 0.012, 0.015), roughness=0.04)
    head = material("Headlight", (0.8, 0.82, 0.85), metallic=0.9, roughness=0.08, emission=(1, 1, 1), strength=0.4)
    dark = material("Dark", (0.02, 0.02, 0.02), roughness=0.6)
    tail = material("Taillight", (0.5, 0.01, 0.01), roughness=0.1, emission=(1, 0.02, 0.02), strength=0.6)
    well = material("WheelWell", (0.015, 0.015, 0.015), roughness=0.9)
    tire = material("Tire", (0.025, 0.025, 0.025), roughness=0.75)
    rim = material("Rim", (0.35, 0.36, 0.38), metallic=1.0, roughness=0.3)
    hub = material("Hub", (0.08, 0.08, 0.09), metallic=0.8, roughness=0.4)

    body = build_body()
    for m in (paint, glass, head, dark, tail):
        body.data.materials.append(m)
    cut_wheel_arches(body, well)
    paint_regions(body)
    for p in body.data.polygons:
        p.use_smooth = True
    body.data.set_sharp_from_angle(angle=math.radians(50))
    build_wheels(tire, rim, hub)
    build_mirrors(paint, glass)
    setup_world()

    meta = {"faces": len(body.data.polygons)}
    print(f"[CAR] ボディの面の数: {meta['faces']}")
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "car.blend"))
    if RENDER:
        render_all(meta)
    print("[CAR] できた:", OUT)


main()
