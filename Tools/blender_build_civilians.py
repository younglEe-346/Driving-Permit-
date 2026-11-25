"""Builds 8 low-poly civilians in Blender and exports one FBX per person for Unity.

    "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b --factory-startup -P Tools/blender_build_civilians.py

Writes Assets/Models/Civilians/civilian_a..h.fbx, civilians_palette.png and Art/Civilians/civilians.blend.

Each person is a small rigid-part puppet (no bones, so it stays cheap on any computer), about 500
triangles, facing +Z with the origin between the feet:

    Body                  pelvis, waist, chest, shoulders, neck, head with face and hair (+ skirt, backpack)
    Leg_L / Leg_R         thigh,            origin = hip joint
    Shin_L / Shin_R       shin,             origin = knee joint
    Foot_L / Foot_R       shoe,             origin = ankle joint
    Arm_L / Arm_R         upper arm,        origin = shoulder joint
    Forearm_L / _R        forearm and hand, origin = elbow joint

The parts are exported side by side (the FBX exporter's axis baking misplaces grandchildren);
TownArt.CivilianModel (Unity) then hangs shin under thigh, foot under shin and forearm under arm,
and CivilianAnimation bends those joints: knees, ankles and elbows, so the legs really walk.
All eight share one 128 x 128 palette texture and one material. The joint heights below must match
Assets/Editor/CivilianAnimation.cs.
"""
import os

import bpy
from mathutils import Vector

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
OUT = os.path.join(ROOT, "Assets", "Models", "Civilians")
PNG = os.path.join(OUT, "civilians_palette.png")
BLEND = os.path.join(ROOT, "Art", "Civilians", "civilians.blend")

# joints (Unity space, metres) - keep in step with CivilianAnimation.cs
HIP_X, HIP_Y, KNEE_Y, ANKLE_Y = 0.095, 0.93, 0.505, 0.085
SHOULDER_X, SHOULDER_Y, ELBOW_Y = 0.235, 1.42, 1.13

GRID, CELL = 8, 16
PALETTE = {
    # skin tones
    "skin0": (0.96, 0.80, 0.66), "skin1": (0.82, 0.62, 0.46), "skin2": (0.62, 0.43, 0.30), "skin3": (0.40, 0.27, 0.18),
    # tops
    "red": (0.80, 0.20, 0.18), "blue": (0.22, 0.48, 0.80), "green": (0.28, 0.62, 0.36), "yellow": (0.95, 0.76, 0.22),
    "white": (0.93, 0.93, 0.91), "orange": (0.96, 0.52, 0.16), "purple": (0.52, 0.32, 0.66), "teal": (0.16, 0.58, 0.60),
    # trousers, shorts, skirts: light enough to read against the asphalt
    "jeans": (0.32, 0.45, 0.66), "beige": (0.80, 0.71, 0.54), "lightgrey": (0.66, 0.66, 0.68), "olive": (0.50, 0.53, 0.34),
    "khaki": (0.74, 0.64, 0.44), "navy": (0.24, 0.28, 0.48), "skirtred": (0.70, 0.18, 0.24), "tights": (0.30, 0.26, 0.28),
    # hair
    "hblack": (0.07, 0.06, 0.05), "hbrown": (0.35, 0.22, 0.12), "hblond": (0.85, 0.70, 0.40), "hgrey": (0.72, 0.72, 0.72),
    # shoes, soles, details
    "shoedark": (0.13, 0.12, 0.11), "shoewhite": (0.92, 0.92, 0.92), "shoebrown": (0.42, 0.26, 0.14), "sole": (0.86, 0.85, 0.80),
    "eye": (0.06, 0.05, 0.05), "belt": (0.20, 0.14, 0.10), "bagblue": (0.16, 0.26, 0.46), "baggreen": (0.22, 0.38, 0.27),
    "capred": (0.78, 0.16, 0.14), "brow": (0.20, 0.13, 0.08),
}
NAMES = list(PALETTE)

# skin, top, sleeves, lower, legwear, hair colour, hair style, shoes, extra
VARIANTS = {
    "a": dict(skin="skin0", top="blue",   sleeves="long",  lower="jeans",     legs="trousers", hair="hbrown", style="short", shoes="shoedark",  extra=None),
    "b": dict(skin="skin1", top="red",    sleeves="short", lower="navy",      legs="skirt",    hair="hblack", style="long",  shoes="shoedark",  extra=None),
    "c": dict(skin="skin3", top="yellow", sleeves="short", lower="beige",     legs="trousers", hair="hblack", style="short", shoes="shoewhite", extra="bagblue"),
    "d": dict(skin="skin0", top="teal",   sleeves="long",  lower="jeans",     legs="trousers", hair="hblond", style="bun",   shoes="shoewhite", extra=None),
    "e": dict(skin="skin2", top="orange", sleeves="short", lower="olive",     legs="trousers", hair="hblack", style="cap",   shoes="shoebrown", extra=None),
    "f": dict(skin="skin0", top="white",  sleeves="long",  lower="lightgrey", legs="trousers", hair="hgrey",  style="short", shoes="shoebrown", extra=None),
    "g": dict(skin="skin1", top="green",  sleeves="short", lower="khaki",     legs="shorts",   hair="hbrown", style="short", shoes="shoewhite", extra="baggreen"),
    "h": dict(skin="skin3", top="purple", sleeves="long",  lower="skirtred",  legs="skirt",    hair="hblack", style="long",  shoes="shoedark",  extra=None),
}


def uv(name):
    i = NAMES.index(name)
    c, r = i % GRID, i // GRID
    return ((c + 0.5) / GRID, (r + 0.5) / GRID)


def to_blender(p):            # Unity (x right, y up, z forward) -> Blender (front -Y, Z up)
    x, y, z = p
    return (-x, -z, y)


class Mesh:
    def __init__(self):
        self.v, self.f, self.c, self.inside = [], [], [], []

    def hexa(self, y0, y1, bottom, top, color):
        """A tapered box: bottom = (x0, x1, z0, z1) at height y0, top = (x0, x1, z0, z1) at y1."""
        bx0, bx1, bz0, bz1 = bottom
        tx0, tx1, tz0, tz1 = top
        p = [(bx0, y0, bz0), (bx1, y0, bz0), (tx1, y1, tz0), (tx0, y1, tz0),
             (bx0, y0, bz1), (bx1, y0, bz1), (tx1, y1, tz1), (tx0, y1, tz1)]
        centre = tuple(sum(c) / 8.0 for c in zip(*p))
        for q in ((0, 1, 2, 3), (5, 4, 7, 6), (4, 0, 3, 7), (1, 5, 6, 2), (3, 2, 6, 7), (4, 5, 1, 0)):
            s = len(self.v)
            self.v.extend(p[i] for i in q)
            self.f.append([s, s + 1, s + 2, s + 3])
            self.c.append(color)
            self.inside.append(centre)            # every face is turned to face away from this point

    def box(self, x0, x1, y0, y1, z0, z1, color):
        self.hexa(y0, y1, (x0, x1, z0, z1), (x0, x1, z0, z1), color)

    def limb(self, cx, y0, y1, w0, d0, w1, d1, color, dz=0.0):
        """A tapered limb segment centred on x = cx: half-width/half-depth w0, d0 at y0 and w1, d1 at y1."""
        self.hexa(y0, y1, (cx - w0, cx + w0, dz - d0, dz + d0), (cx - w1, cx + w1, dz - d1, dz + d1), color)

    def build(self, name, origin, mat):
        o = to_blender(origin)
        verts = [tuple(a - b for a, b in zip(to_blender(p), o)) for p in self.v]
        # Each face has its own four vertices, so Blender cannot work out which side is outside
        # (recalc_face_normals flips loose faces at random): point each one away from its box centre.
        faces = []
        for f, centre in zip(self.f, self.inside):
            pts = [Vector(verts[i]) for i in f]
            normal = Vector((0.0, 0.0, 0.0))
            for a, b in zip(pts, pts[1:] + pts[:1]):           # Newell's method (safe for skewed quads)
                normal += Vector(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y)))
            mid = sum(pts, Vector((0.0, 0.0, 0.0))) / len(pts)
            inner = Vector(to_blender(centre)) - Vector(o)
            faces.append(list(reversed(f)) if normal.dot(mid - inner) < 0.0 else f)
        me = bpy.data.meshes.new(name)
        me.from_pydata(verts, [], faces)
        me.update()
        layer = me.uv_layers.new(name="UVMap")
        for poly, col in zip(me.polygons, self.c):
            for li in poly.loop_indices:
                layer.data[li].uv = uv(col)
        ob = bpy.data.objects.new(name, me)
        ob.location = o
        ob.data.materials.append(mat)
        bpy.context.scene.collection.objects.link(ob)
        return ob


def body(v, m):
    skin, top, lower = v["skin"], v["top"], v["lower"]
    pelvis = lower
    m.hexa(0.86, 1.00, (-0.165, 0.165, -0.10, 0.10), (-0.165, 0.165, -0.105, 0.105), pelvis)   # pelvis
    if v["legs"] != "skirt":
        m.hexa(0.985, 1.015, (-0.168, 0.168, -0.108, 0.108), (-0.168, 0.168, -0.108, 0.108), "belt")
    m.hexa(1.00, 1.18, (-0.155, 0.155, -0.10, 0.10), (-0.165, 0.165, -0.105, 0.108), top)      # waist
    m.hexa(1.18, 1.40, (-0.165, 0.165, -0.105, 0.108), (-0.20, 0.20, -0.112, 0.115), top)      # chest
    m.hexa(1.40, 1.475, (-0.20, 0.20, -0.112, 0.115), (-0.12, 0.12, -0.08, 0.08), top)         # shoulders
    m.box(-0.045, 0.045, 1.45, 1.535, -0.05, 0.045, skin)                                       # neck
    # head: jaw and cranium, a nose, eyes and brows
    m.hexa(1.52, 1.60, (-0.072, 0.072, -0.085, 0.080), (-0.094, 0.094, -0.10, 0.105), skin)
    m.hexa(1.60, 1.75, (-0.094, 0.094, -0.10, 0.105), (-0.088, 0.088, -0.095, 0.092), skin)
    m.box(-0.014, 0.014, 1.595, 1.645, 0.100, 0.122, skin)                                      # nose
    for sx in (-1, 1):
        m.box(sx * 0.055, sx * 0.028, 1.648, 1.668, 0.098, 0.106, "eye")
        m.box(sx * 0.062, sx * 0.024, 1.682, 1.692, 0.096, 0.104, "brow")
        m.box(sx * 0.098, sx * 0.090, 1.615, 1.665, -0.02, 0.02, skin)                         # ears
    # hair
    hair, style = v["hair"], v["style"]
    if style == "cap":
        m.hexa(1.705, 1.80, (-0.100, 0.100, -0.108, 0.100), (-0.082, 0.082, -0.09, 0.075), "capred")
        m.box(-0.085, 0.085, 1.705, 1.722, 0.08, 0.205, "capred")                               # peak
        m.box(-0.098, 0.098, 1.60, 1.71, -0.108, -0.06, hair)                                   # hair under it
    else:
        m.hexa(1.70, 1.79, (-0.100, 0.100, -0.110, 0.100), (-0.085, 0.085, -0.10, 0.075), hair)
        m.box(-0.100, 0.100, 1.585, 1.71, -0.112, -0.055, hair)                                  # back
        for sx in (-1, 1):
            m.box(sx * 0.102, sx * 0.093, 1.64, 1.71, -0.07, 0.04, hair)                         # sides
        if style == "long":
            m.hexa(1.36, 1.60, (-0.105, 0.105, -0.135, -0.075), (-0.108, 0.108, -0.118, -0.06), hair)
            for sx in (-1, 1):
                m.box(sx * 0.108, sx * 0.094, 1.50, 1.66, -0.08, 0.03, hair)
        elif style == "bun":
            m.box(-0.05, 0.05, 1.70, 1.80, -0.16, -0.095, hair)
    # skirt flares out over the thighs; a backpack hangs on the back
    if v["legs"] == "skirt":
        m.hexa(0.60, 1.00, (-0.215, 0.215, -0.17, 0.165), (-0.168, 0.168, -0.108, 0.108), lower)
    if v["extra"]:
        bag = v["extra"]
        m.hexa(1.03, 1.40, (-0.135, 0.135, -0.235, -0.10), (-0.12, 0.12, -0.20, -0.105), bag)
        m.box(-0.10, 0.10, 1.10, 1.20, -0.255, -0.23, bag)                                        # front pocket
        for sx in (-1, 1):
            m.box(sx * 0.13, sx * 0.09, 1.14, 1.46, 0.104, 0.122, bag)                           # straps


def leg(v, sx, mat):
    cx = sx * HIP_X
    skin, lower, legs = v["skin"], v["lower"], v["legs"]
    thigh_c = lower if legs in ("trousers", "shorts") else ("tights" if v["lower"] == "skirtred" else skin)
    shin_c = lower if legs == "trousers" else thigh_c if legs == "skirt" else skin

    t = Mesh()
    if legs == "shorts":
        t.limb(cx, 0.66, 0.97, 0.078, 0.082, 0.085, 0.088, lower)
        t.limb(cx, 0.52, 0.66, 0.058, 0.062, 0.064, 0.068, skin)
    else:
        t.limb(cx, 0.52, 0.97, 0.062, 0.066, 0.082, 0.086, thigh_c)
    t.build("Leg_" + ("L" if sx < 0 else "R"), (cx, HIP_Y, 0.0), mat)

    s = Mesh()
    s.limb(cx, 0.33, 0.54, 0.056, 0.064, 0.060, 0.064, shin_c, dz=-0.004)          # knee and calf
    s.limb(cx, 0.09, 0.33, 0.046, 0.048, 0.056, 0.064, shin_c, dz=-0.006)          # lower shin
    if legs == "trousers":
        s.limb(cx, 0.09, 0.15, 0.060, 0.066, 0.058, 0.064, lower)                  # hem over the shoe
    s.build("Shin_" + ("L" if sx < 0 else "R"), (cx, KNEE_Y, 0.0), mat)

    f = Mesh()
    f.box(cx - 0.054, cx + 0.054, 0.0, 0.026, -0.078, 0.165, "sole")
    f.hexa(0.026, 0.115, (cx - 0.052, cx + 0.052, -0.074, 0.160), (cx - 0.044, cx + 0.044, -0.062, 0.045), v["shoes"])
    f.build("Foot_" + ("L" if sx < 0 else "R"), (cx, ANKLE_Y, 0.0), mat)


def arm(v, sx, mat):
    cx = sx * SHOULDER_X
    skin, top = v["skin"], v["top"]
    long = v["sleeves"] == "long"
    a = Mesh()
    if long:
        a.limb(cx, 1.12, 1.47, 0.046, 0.048, 0.056, 0.060, top)
    else:
        a.limb(cx, 1.29, 1.47, 0.056, 0.058, 0.060, 0.064, top)                    # short sleeve
        a.limb(cx, 1.12, 1.30, 0.040, 0.042, 0.046, 0.048, skin)
    a.build("Arm_" + ("L" if sx < 0 else "R"), (cx, SHOULDER_Y, 0.0), mat)

    fa = Mesh()
    fa.limb(cx, 0.89, 1.15, 0.036, 0.036, 0.045, 0.046, top if long else skin)
    if long:
        fa.limb(cx, 0.885, 0.92, 0.039, 0.039, 0.039, 0.039, top)                  # cuff
    fa.hexa(0.78, 0.89, (cx - 0.024, cx + 0.024, -0.030, 0.036), (cx - 0.031, cx + 0.031, -0.038, 0.045), skin)   # hand
    fa.box(cx - sx * 0.005 - 0.012, cx - sx * 0.005 + 0.012, 0.82, 0.875, 0.040, 0.062, skin)                     # thumb
    fa.build("Forearm_" + ("L" if sx < 0 else "R"), (cx, ELBOW_Y, 0.0), mat)


def person(v, mat):
    b = Mesh()
    body(v, b)
    b.build("Body", (0.0, 0.0, 0.0), mat)
    for sx in (-1, 1):
        leg(v, sx, mat)
        arm(v, sx, mat)


def palette():
    size = GRID * CELL
    img = bpy.data.images.new("civilians_palette", size, size, alpha=False)
    px = [0.0] * (size * size * 4)
    cols = list(PALETTE.values())
    for y in range(size):
        for x in range(size):
            i = (y // CELL) * GRID + (x // CELL)
            r, g, b = cols[i] if i < len(cols) else (1.0, 0.0, 1.0)
            k = (y * size + x) * 4
            px[k:k + 4] = (r, g, b, 1.0)
    img.pixels[:] = px
    img.filepath_raw = PNG
    img.file_format = "PNG"
    img.save()


def main():
    assert len(PALETTE) <= GRID * GRID
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(os.path.dirname(BLEND), exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    palette()
    for key, v in VARIANTS.items():
        bpy.ops.wm.read_factory_settings(use_empty=True)
        mat = bpy.data.materials.new("CivilianPalette")
        person(v, mat)
        tris = sum(len(p.vertices) - 2 for o in bpy.data.objects for p in o.data.polygons)
        path = os.path.join(OUT, f"civilian_{key}.fbx")
        bpy.ops.export_scene.fbx(filepath=path, use_selection=False, object_types={"MESH"},
                                 apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                                 axis_forward="-Z", axis_up="Y", bake_space_transform=True,
                                 mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False,
                                 path_mode="STRIP")
        print(f"CIV {key} triangles={tris} -> {path}")
        if key == "a":
            bpy.ops.wm.save_as_mainfile(filepath=BLEND)


main()
