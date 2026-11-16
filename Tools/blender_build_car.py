"""Builds the low-poly driving-school car in Blender and exports it for Unity.

Run (no Blender window needed):
    "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b --factory-startup -P Tools/blender_build_car.py

Writes:
    Art/Car/lowpoly_car.blend            the source file, open it in Blender to edit by hand
    Assets/Models/Car/lowpoly_car.fbx    what Unity uses
    Assets/Models/Car/car_palette.png    256 x 256 colour grid (8 x 8 cells of 32 px)

How it stays cheap:
  * about 1,500 triangles for the whole car, flat-shaded (no smoothing, no normal map)
  * ONE small texture: every face samples the centre of one colour cell, so a face is one colour.
    Repaint a cell in any paint program to recolour the car (cell 0 = body colour).
  * body + 4 wheels share one material. Lamps are separate small objects only because the game
    switches them (TailLights swaps their material, IndicatorBlinker / Headlights hide and show them).

Measurements come from the Unity car (car root = origin, Unity axes: x right, y up, z forward):
  wheel centres (+-1.0, -0.15, +-1.3) at rest, wheel radius 0.45, ground at y = -0.60.
"""
import math
import os

import bmesh
import bpy

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
FBX_PATH = os.path.join(ROOT, "Assets", "Models", "Car", "lowpoly_car.fbx")
PNG_PATH = os.path.join(ROOT, "Assets", "Models", "Car", "car_palette.png")
BLEND_PATH = os.path.join(ROOT, "Art", "Car", "lowpoly_car.blend")

# ----------------------------------------------------------------------------- palette
GRID = 8
CELL = 32
PALETTE = {
    "body":      (0.18, 0.42, 0.72),   # 0  driving-school blue (repaint cell 0 to change)
    "glass":     (0.10, 0.14, 0.19),   # 1
    "black":     (0.06, 0.06, 0.06),   # 2  trim, grille, wheel wells
    "plastic":   (0.20, 0.21, 0.23),   # 3  bumpers, skirts
    "rim":       (0.72, 0.74, 0.77),   # 4
    "tyre":      (0.11, 0.11, 0.11),   # 5
    "lens":      (0.80, 0.86, 0.92),   # 6  headlamp glass (lamp off)
    "taillamp":  (0.45, 0.04, 0.04),   # 7  rear lamp (lamp off)
    "amber":     (0.70, 0.36, 0.04),   # 8  indicator glass (off)
    "plate":     (0.95, 0.95, 0.93),   # 9
    "chrome":    (0.60, 0.63, 0.66),   # 10
    "reverse":   (0.78, 0.78, 0.78),   # 11
    "hub":       (0.25, 0.26, 0.28),   # 12
    "sign":      (0.85, 0.12, 0.10),   # 13 roof sign / school stripe red
    "white":     (0.97, 0.97, 0.97),   # 14
}
INDEX = {name: i for i, name in enumerate(PALETTE)}


def cell_uv(color):
    i = INDEX[color]
    c, r = i % GRID, i // GRID
    return ((c + 0.5) / GRID, (r + 0.5) / GRID)


def make_palette_image():
    size = GRID * CELL
    img = bpy.data.images.new("car_palette", size, size, alpha=False)
    px = [0.0] * (size * size * 4)
    colors = list(PALETTE.values())
    for y in range(size):
        for x in range(size):
            i = (y // CELL) * GRID + (x // CELL)
            r, g, b = colors[i] if i < len(colors) else (1.0, 0.0, 1.0)  # magenta = unused cell
            k = (y * size + x) * 4
            px[k:k + 4] = (r, g, b, 1.0)
    img.pixels[:] = px
    img.filepath_raw = PNG_PATH
    img.file_format = "PNG"
    img.save()
    return img


# ----------------------------------------------------------------------------- mesh builder
def to_blender(p):
    """Unity car space (x right, y up, z forward) -> Blender (front faces -Y, Z up)."""
    x, y, z = p
    return (-x, -z, y)


class Builder:
    """Collects faces in Unity car space, each face tagged with a palette colour."""

    def __init__(self):
        self.verts = []
        self.faces = []
        self.colors = []

    def face(self, pts, color):
        start = len(self.verts)
        self.verts.extend(pts)
        self.faces.append(list(range(start, start + len(pts))))
        self.colors.append(color)

    def box(self, x0, x1, y0, y1, z0, z1, color, colors=None):
        """Axis-aligned box. colors may override per side: keys front/back/left/right/top/bottom."""
        c = colors or {}
        p = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0),
             (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
        self.face([p[0], p[1], p[2], p[3]], c.get("back", color))
        self.face([p[5], p[4], p[7], p[6]], c.get("front", color))
        self.face([p[4], p[0], p[3], p[7]], c.get("left", color))
        self.face([p[1], p[5], p[6], p[2]], c.get("right", color))
        self.face([p[3], p[2], p[6], p[7]], c.get("top", color))
        self.face([p[4], p[5], p[1], p[0]], c.get("bottom", color))

    def loft(self, rings, side_colors, cap_front=None, cap_back=None):
        """rings: list of vertex rings (same count), front to back. side_colors[s][j]: colour of
        the strip between ring s and s+1, ring edge j (or a single colour for every edge)."""
        n = len(rings[0])
        for s in range(len(rings) - 1):
            a, b = rings[s], rings[s + 1]
            for j in range(n):
                k = (j + 1) % n
                col = side_colors[s] if isinstance(side_colors[s], str) else side_colors[s][j]
                if col is None:
                    continue
                self.face([a[j], a[k], b[k], b[j]], col)
        if cap_front:
            self.face(list(rings[0]), cap_front)
        if cap_back:
            self.face(list(reversed(rings[-1])), cap_back)

    def to_object(self, name, location=(0.0, 0.0, 0.0), material=None):
        loc = to_blender(location)
        mesh = bpy.data.meshes.new(name)
        verts = [tuple(v - o for v, o in zip(to_blender(p), loc)) for p in self.verts]
        mesh.from_pydata(verts, [], self.faces)
        mesh.update()
        uv = mesh.uv_layers.new(name="UVMap")
        for poly, color in zip(mesh.polygons, self.colors):
            u, v = cell_uv(color)
            for li in poly.loop_indices:
                uv.data[li].uv = (u, v)
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(mesh)
        bm.free()
        for p in mesh.polygons:
            p.use_smooth = False
        obj = bpy.data.objects.new(name, mesh)
        obj.location = loc
        bpy.context.scene.collection.objects.link(obj)
        if material:
            obj.data.materials.append(material)
        return obj


# ----------------------------------------------------------------------------- the car
GROUND = -0.60
WHEEL_R = 0.45
WHEEL_Y = -0.15
WHEEL_X = 1.0
WHEEL_Z = 1.3


def lower_body(b):
    """The main body: 8-sided cross-sections lofted from nose to tail, with wheel arches."""
    c = 0.05      # chamfer
    #        z      bottom  top(m)  half-width
    st = [(2.05, -0.20, 0.36, 0.78),
          (1.95, -0.32, 0.46, 0.86),
          (1.82, -0.32, 0.48, 0.88),
          (1.74, 0.10, 0.49, 0.88),     # front arch
          (1.60, 0.28, 0.50, 0.88),
          (1.30, 0.38, 0.50, 0.88),
          (1.00, 0.28, 0.51, 0.88),
          (0.86, 0.10, 0.51, 0.88),
          (0.78, -0.32, 0.52, 0.88),
          (-0.78, -0.32, 0.54, 0.88),
          (-0.86, 0.10, 0.54, 0.88),    # rear arch
          (-1.00, 0.28, 0.55, 0.88),
          (-1.30, 0.38, 0.55, 0.88),
          (-1.60, 0.28, 0.55, 0.88),
          (-1.74, 0.10, 0.55, 0.88),
          (-1.82, -0.32, 0.56, 0.88),
          (-1.95, -0.32, 0.56, 0.86),
          (-2.05, -0.22, 0.50, 0.80)]
    rings = []
    for z, bot, top, w in st:
        bw, tw = w - 0.05, w - 0.06
        lo, hi = bot + c, top - c
        if lo > hi:                    # very thin section over an arch: squash the sides
            lo = hi = (bot + top) / 2
        rings.append([(-bw, bot, z), (-w, lo, z), (-w, hi, z), (-tw, top, z),
                      (tw, top, z), (w, hi, z), (w, lo, z), (bw, bot, z)])
    #  edges: 0 low chamfer L, 1 side L, 2 shoulder L, 3 top, 4 shoulder R, 5 side R, 6 low chamfer R, 7 bottom
    strip = ["plastic", "body", "body", "body", "body", "body", "plastic", "black"]
    b.loft(rings, [strip] * (len(rings) - 1), cap_front="body", cap_back="body")


def greenhouse(b):
    """Windows and roof: trapezoid sections from the windscreen base to the tailgate."""
    base = 0.49
    #        z      top    base half-w  roof half-w
    st = [(0.66, 0.53, 0.80, 0.78),
          (-0.05, 1.00, 0.80, 0.66),
          (-0.45, 1.02, 0.80, 0.66),
          (-0.57, 1.02, 0.80, 0.66),
          (-1.25, 1.00, 0.80, 0.66),
          (-1.47, 0.96, 0.80, 0.66),
          (-1.86, 0.58, 0.80, 0.70)]
    rings = [[(-bw, base, z), (-rw, top, z), (rw, top, z), (bw, base, z)] for z, top, bw, rw in st]
    # strip colours per section: [left side, roof/top, right side, bottom]
    strips = [["glass", "glass", "glass", None],      # windscreen + A-pillar triangle
              ["glass", "body", "glass", None],       # front door windows
              ["black", "body", "black", None],       # B-pillar
              ["glass", "body", "glass", None],       # rear door windows
              ["body", "body", "body", None],         # C-pillar
              ["body", "glass", "body", None]]        # tailgate window
    b.loft(rings, strips, cap_front="glass", cap_back="body")
    # roof sign: the driving-school "L" box
    b.box(-0.30, 0.30, 1.02, 1.20, -0.75, -0.35, "white",
          {"front": "sign", "back": "sign"})


def details(b):
    # bumpers
    b.box(-0.82, 0.82, -0.32, -0.04, 1.96, 2.12, "plastic")
    b.box(-0.82, 0.82, -0.32, -0.04, -2.12, -1.96, "plastic")
    # grille and lower intake
    b.box(-0.46, 0.46, 0.02, 0.26, 2.00, 2.075, "black")
    b.box(-0.40, 0.40, -0.26, -0.12, 2.11, 2.13, "black")
    # headlamp housings (the glowing part is a separate object)
    for s in (-1, 1):
        x0, x1 = sorted((s * 0.50, s * 0.78))
        b.box(x0, x1, 0.16, 0.32, 1.96, 2.07, "lens", {"top": "body"})
        ix0, ix1 = sorted((s * 0.80, s * 0.86))
        b.box(ix0, ix1, 0.16, 0.30, 1.90, 2.04, "amber")                     # front indicator glass
        tx0, tx1 = sorted((s * 0.46, s * 0.80))
        b.box(tx0, tx1, 0.20, 0.40, -2.075, -1.98, "black")                  # tail lamp surround
    # number plates
    b.box(-0.26, 0.26, -0.22, -0.10, 2.12, 2.135, "plate")
    b.box(-0.26, 0.26, 0.00, 0.14, -2.075, -2.06, "plate")
    # mirrors
    for s in (-1, 1):
        x0, x1 = sorted((s * 0.84, s * 1.00))
        b.box(x0, x1, 0.54, 0.66, 0.42, 0.56, "body", {"back": "chrome"})
    # door shut lines and handles
    for s in (-1, 1):
        x0, x1 = sorted((s * 0.875, s * 0.885))
        for z in (0.70, -0.51, -0.80):
            b.box(x0, x1, 0.02, 0.48, z - 0.008, z + 0.008, "black")
        for z in (0.30, -0.95):
            b.box(x0, x1, 0.38, 0.41, z - 0.07, z + 0.07, "chrome")
    # side school stripe, just above the wheel arches (arch top is y = 0.38)
    for s in (-1, 1):
        x0, x1 = sorted((s * 0.875, s * 0.89))
        b.box(x0, x1, 0.40, 0.44, -1.90, 1.90, "sign")


def wheel_builder():
    """Tyre + rim lathed around the axle (Unity x). 16 sides. Same mesh on both sides."""
    b = Builder()
    segs = 16
    # profile (radius, x): tyre outer band then rim face, both sides
    prof = [(0.30, -0.13), (0.41, -0.13), (0.45, -0.09), (0.45, 0.09), (0.41, 0.13), (0.30, 0.13)]
    cols = ["tyre", "tyre", "tyre", "tyre", "tyre"]
    ring = lambda r, x, a: (x, r * math.cos(a), r * math.sin(a))
    for i in range(segs):
        a0 = 2 * math.pi * i / segs
        a1 = 2 * math.pi * (i + 1) / segs
        for j in range(len(prof) - 1):
            (r0, x0), (r1, x1) = prof[j], prof[j + 1]
            b.face([ring(r0, x0, a0), ring(r1, x1, a0), ring(r1, x1, a1), ring(r0, x0, a1)], cols[j])
    # rim faces: 5 spokes look by alternating rim / hub colour in a slightly recessed disc
    for side in (-1, 1):
        x_rim = side * 0.125
        x_hub = side * 0.135
        for i in range(segs):
            a0 = 2 * math.pi * i / segs
            a1 = 2 * math.pi * (i + 1) / segs
            b.face([ring(0.30, x_rim, a0), ring(0.30, x_rim, a1), ring(0.10, x_hub, a1), ring(0.10, x_hub, a0)],
                   "rim" if (i % 4) < 2 else "hub")
            b.face([ring(0.10, x_hub, a0), ring(0.10, x_hub, a1), (x_hub, 0.0, 0.0)], "chrome")
    return b


def lamp(name, x0, x1, y0, y1, z0, z1, color, material):
    b = Builder()
    b.box(x0, x1, y0, y1, z0, z1, color)
    centre = ((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)
    # move vertices so the object's origin is the lamp centre
    b.verts = [(x - centre[0], y - centre[1], z - centre[2]) for x, y, z in b.verts]
    obj = b.to_object(name, (0.0, 0.0, 0.0), material)
    obj.location = to_blender(centre)
    return obj


def palette_material(img):
    mat = bpy.data.materials.new("CarPalette")
    try:   # node setup only matters when you open the .blend; Unity gets its own material
        mat.use_nodes = True
        nt = mat.node_tree
        bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = img
        tex.interpolation = "Closest"
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    except Exception as e:  # noqa: BLE001
        print("palette material: node setup skipped:", e)
    return mat


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for d in (os.path.dirname(FBX_PATH), os.path.dirname(BLEND_PATH)):
        os.makedirs(d, exist_ok=True)

    img = make_palette_image()
    mat = palette_material(img)

    body = Builder()
    lower_body(body)
    greenhouse(body)
    details(body)
    body.to_object("Body", material=mat)

    wb = wheel_builder()
    for name, x, z in (("Wheel_FL", -WHEEL_X, WHEEL_Z), ("Wheel_FR", WHEEL_X, WHEEL_Z),
                       ("Wheel_RL", -WHEEL_X, -WHEEL_Z), ("Wheel_RR", WHEEL_X, -WHEEL_Z)):
        w = wb.to_object(name, material=mat)
        w.location = to_blender((x, WHEEL_Y, z))

    # Switchable lamps (Unity gives them their own emissive materials).
    for s, side in ((-1, "L"), (1, "R")):
        x0, x1 = sorted((s * 0.52, s * 0.77))
        lamp("HeadlampGlow_" + side, x0, x1, 0.18, 0.30, 2.07, 2.08, "lens", mat)
        x0, x1 = sorted((s * 0.48, s * 0.78))
        lamp("TailLamp_" + side, x0, x1, 0.24, 0.38, -2.09, -2.07, "taillamp", mat)
        x0, x1 = sorted((s * 0.30, s * 0.44))
        lamp("ReverseLamp_" + side, x0, x1, 0.26, 0.36, -2.085, -2.07, "reverse", mat)
    for name, x, z0, z1 in (("Indicator_FL", -0.83, 1.95, 2.05), ("Indicator_FR", 0.83, 1.95, 2.05)):
        x0, x1 = sorted((x - 0.035, x + 0.035))
        lamp(name, x0, x1, 0.18, 0.28, z0, z1 + 0.003, "amber", mat)
    for name, s in (("Indicator_RL", -1), ("Indicator_RR", 1)):
        x0, x1 = sorted((s * 0.60, s * 0.78))
        lamp(name, x0, x1, 0.15, 0.21, -2.075, -2.06, "amber", mat)

    tris = sum(len(p.vertices) - 2 for o in bpy.data.objects if o.type == "MESH" for p in o.data.polygons)
    print(f"CAR objects={len(bpy.data.objects)} triangles={tris}")

    img.filepath = PNG_PATH
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)
    bpy.ops.export_scene.fbx(
        filepath=FBX_PATH,
        use_selection=False,
        object_types={"MESH"},
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        mesh_smooth_type="FACE",
        use_mesh_modifiers=True,
        add_leaf_bones=False,
        bake_anim=False,
        path_mode="STRIP",
        embed_textures=False,
    )
    print("CAR exported", FBX_PATH)


main()
