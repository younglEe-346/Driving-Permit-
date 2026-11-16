"""Builds 4 low-poly civilians in Blender and exports one FBX per person for Unity.

    "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b --factory-startup -P Tools/blender_build_civilians.py

Writes Assets/Models/Civilians/civilian_a..d.fbx, civilians_palette.png and Art/Civilians/civilians.blend.
Each person is about 150 triangles: a Body mesh (hips, torso, neck, head, hair) and four limbs whose
origins are the hip and shoulder joints, so CivilianWalkAnim can swing them without bones.
All four share one 128 x 128 palette texture and one material. Origin = between the feet.
"""
import os

import bmesh
import bpy

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
OUT = os.path.join(ROOT, "Assets", "Models", "Civilians")
PNG = os.path.join(OUT, "civilians_palette.png")
BLEND = os.path.join(ROOT, "Art", "Civilians", "civilians.blend")

GRID, CELL = 8, 16
COLORS = [
    (0.96, 0.80, 0.66), (0.78, 0.57, 0.42), (0.45, 0.30, 0.20),           # 0-2 skin tones
    (0.80, 0.18, 0.16), (0.20, 0.45, 0.75), (0.25, 0.60, 0.32),           # 3-5 shirts
    (0.95, 0.75, 0.20), (0.92, 0.92, 0.90),                               # 6-7 shirts
    (0.18, 0.22, 0.35), (0.25, 0.25, 0.27), (0.45, 0.35, 0.25),           # 8-10 trousers
    (0.08, 0.07, 0.06), (0.35, 0.22, 0.12), (0.80, 0.65, 0.35),           # 11-13 hair
    (0.10, 0.10, 0.10), (0.85, 0.85, 0.85),                               # 14-15 shoes
]
VARIANTS = {   # skin, shirt, trousers, hair, shoes
    "a": (0, 4, 8, 12, 14),
    "b": (1, 3, 9, 11, 15),
    "c": (2, 6, 8, 11, 14),
    "d": (0, 5, 10, 13, 14),
}


def uv(i):
    c, r = i % GRID, i // GRID
    return ((c + 0.5) / GRID, (r + 0.5) / GRID)


def to_blender(p):            # Unity (x right, y up, z forward) -> Blender (front -Y, Z up)
    x, y, z = p
    return (-x, -z, y)


class Mesh:
    def __init__(self):
        self.v, self.f, self.c = [], [], []

    def box(self, x0, x1, y0, y1, z0, z1, color):
        p = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0),
             (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
        for q in ((0, 1, 2, 3), (5, 4, 7, 6), (4, 0, 3, 7), (1, 5, 6, 2), (3, 2, 6, 7), (4, 5, 1, 0)):
            s = len(self.v)
            self.v.extend(p[i] for i in q)
            self.f.append([s, s + 1, s + 2, s + 3])
            self.c.append(color)

    def build(self, name, origin, mat):
        o = to_blender(origin)
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(a - b for a, b in zip(to_blender(p), o)) for p in self.v], [], self.f)
        me.update()
        layer = me.uv_layers.new(name="UVMap")
        for poly, col in zip(me.polygons, self.c):
            for li in poly.loop_indices:
                layer.data[li].uv = uv(col)
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(me)
        bm.free()
        ob = bpy.data.objects.new(name, me)
        ob.location = o
        ob.data.materials.append(mat)
        bpy.context.scene.collection.objects.link(ob)
        return ob


def person(skin, shirt, trousers, hair, shoes, mat):
    body = Mesh()
    body.box(-0.17, 0.17, 0.86, 1.00, -0.10, 0.10, trousers)      # hips
    body.box(-0.20, 0.20, 1.00, 1.44, -0.11, 0.11, shirt)         # torso
    body.box(-0.05, 0.05, 1.44, 1.52, -0.05, 0.05, skin)          # neck
    body.box(-0.10, 0.10, 1.52, 1.75, -0.11, 0.11, skin)          # head
    body.box(-0.11, 0.11, 1.70, 1.79, -0.12, 0.10, hair)          # hair cap
    body.box(-0.11, 0.11, 1.56, 1.72, -0.13, -0.09, hair)         # back of the hair
    body.build("Body", (0.0, 0.0, 0.0), mat)
    for side, sx in (("L", -1), ("R", 1)):
        hip = (sx * 0.095, 0.90, 0.0)
        leg = Mesh()
        leg.box(sx * 0.095 - 0.07, sx * 0.095 + 0.07, 0.08, 0.90, -0.075, 0.075, trousers)
        leg.box(sx * 0.095 - 0.07, sx * 0.095 + 0.07, 0.0, 0.08, -0.08, 0.14, shoes)
        leg.v = [(x - hip[0], y - hip[1], z - hip[2]) for x, y, z in leg.v]
        leg.build("Leg_" + side, hip, mat)
        shoulder = (sx * 0.25, 1.41, 0.0)
        arm = Mesh()
        arm.box(sx * 0.25 - 0.05, sx * 0.25 + 0.05, 0.86, 1.43, -0.05, 0.05, shirt)
        arm.box(sx * 0.25 - 0.045, sx * 0.25 + 0.045, 0.76, 0.86, -0.045, 0.045, skin)
        arm.v = [(x - shoulder[0], y - shoulder[1], z - shoulder[2]) for x, y, z in arm.v]
        arm.build("Arm_" + side, shoulder, mat)


def palette():
    size = GRID * CELL
    img = bpy.data.images.new("civilians_palette", size, size, alpha=False)
    px = [0.0] * (size * size * 4)
    for y in range(size):
        for x in range(size):
            i = (y // CELL) * GRID + (x // CELL)
            r, g, b = COLORS[i] if i < len(COLORS) else (1.0, 0.0, 1.0)
            k = (y * size + x) * 4
            px[k:k + 4] = (r, g, b, 1.0)
    img.pixels[:] = px
    img.filepath_raw = PNG
    img.file_format = "PNG"
    img.save()


def main():
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(os.path.dirname(BLEND), exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    palette()
    for key, cols in VARIANTS.items():
        bpy.ops.wm.read_factory_settings(use_empty=True)
        mat = bpy.data.materials.new("CivilianPalette")
        person(*cols, mat)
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
