"""Builds the round 5 town props in Blender and exports one FBX each for Unity.

    "C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b --factory-startup -P Tools/blender_build_props.py

Writes Assets/Models/Props/*.fbx and Art/Props/props.blend.
Designed in Unity space (x right, y up, z forward, metres). Every object is called
"<Material>__<part>": TownBuilder (Unity) gives each one the town material of that name.

    island_rock      the underside of the floating city (a rounded-rectangle rock, point down, unit size:
                     x and z -1..1, y 0..-1; Unity scales it to the size of the town)
    bus_shelter      glass shelter with a bench, 3.4 x 2.6 x 1.5 m, open towards +z
    market_stall     table, striped awning and fruit crates, 2.4 x 2.6 x 1.8 m
    tunnel_section   a 10 m long box tunnel (12 m wide, 6 m high) with lamps, open at both ends (z)
    tunnel_portal    the stone face of the tunnel mouth, 20 x 9 x 1.4 m, opening 12 x 6 m
    fountain         three stone tiers with water, 6 m wide
    bird             a tiny dark V, 0.5 m wide
"""
import math
import os
import random

import bpy
import bmesh

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
OUT = os.path.join(ROOT, "Assets", "Models", "Props")
BLEND = os.path.join(ROOT, "Art", "Props", "props.blend")


def to_blender(p):
    x, y, z = p
    return (-x, -z, y)


class Part:
    def __init__(self):
        self.verts, self.faces = [], []

    def face(self, pts):
        s = len(self.verts)
        self.verts.extend(pts)
        self.faces.append(list(range(s, s + len(pts))))

    def box(self, x0, x1, y0, y1, z0, z1, skip=()):
        p = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0),
             (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
        for side, q in (("back", (0, 1, 2, 3)), ("front", (5, 4, 7, 6)), ("left", (4, 0, 3, 7)),
                        ("right", (1, 5, 6, 2)), ("top", (3, 2, 6, 7)), ("bottom", (4, 5, 1, 0))):
            if side not in skip:
                self.face([p[i] for i in q])

    def cylinder(self, cx, cz, r, y0, y1, n=16, r1=None):
        r1 = r if r1 is None else r1
        for i in range(n):
            a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
            p0, p1 = (cx + r * math.cos(a0), cz + r * math.sin(a0)), (cx + r * math.cos(a1), cz + r * math.sin(a1))
            q0, q1 = (cx + r1 * math.cos(a0), cz + r1 * math.sin(a0)), (cx + r1 * math.cos(a1), cz + r1 * math.sin(a1))
            self.face([(p0[0], y0, p0[1]), (p1[0], y0, p1[1]), (q1[0], y1, q1[1]), (q0[0], y1, q0[1])])
            self.face([(cx, y1, cz), (q0[0], y1, q0[1]), (q1[0], y1, q1[1])])      # top cap
            self.face([(cx, y0, cz), (p1[0], y0, p1[1]), (p0[0], y0, p0[1])])      # bottom cap

    def to_object(self, name):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([to_blender(v) for v in self.verts], [], self.faces)
        mesh.update()
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(mesh)
        bm.free()
        for p in mesh.polygons:
            p.use_smooth = False
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        return obj


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def export(name, objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    path = os.path.join(OUT, name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                             axis_forward="-Z", axis_up="Y", bake_space_transform=True,
                             mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False, path_mode="STRIP")
    tris = sum(len(p.vertices) - 2 for o in objs for p in o.data.polygons)
    print(f"PROP {name}: {len(objs)} objects, {tris} triangles -> {path}")


# ---------------------------------------------------------------------------------------------

def island_rock():
    """Rounded-rectangle rock hanging under the ground, jagged, ending in a point."""
    rnd = random.Random(5)
    n_ring, n_seg = 12, 72
    n_pow = 5.0                                    # superellipse: nearly a rectangle at the top, rounder below
    p = Part()
    rings = []
    for r in range(n_ring + 1):
        t = r / n_ring
        scale = (1.0 - t) ** 0.75 * 0.97 + 0.03
        depth = -(t ** 0.85)
        sharp = 5.0 - 3.2 * t
        ring = []
        for s in range(n_seg):
            a = 2 * math.pi * s / n_seg
            ca, sa = math.cos(a), math.sin(a)
            x = math.copysign(abs(ca) ** (2 / sharp), ca)
            z = math.copysign(abs(sa) ** (2 / sharp), sa)
            wob = 1.0 + (rnd.random() - 0.5) * 0.16 * min(1.0, t * 3)
            ring.append((x * scale * wob, depth + (rnd.random() - 0.5) * 0.03 * t, z * scale * wob))
        rings.append(ring)
    for r in range(n_ring):
        for s in range(n_seg):
            s2 = (s + 1) % n_seg
            p.face([rings[r][s], rings[r][s2], rings[r + 1][s2], rings[r + 1][s]])
    # bottom: a fan to the lowest point
    tip = (0.0, -1.05, 0.0)
    last = rings[-1]
    for s in range(n_seg):
        p.face([last[s], last[(s + 1) % n_seg], tip])
    # top cap (hidden under the ground) closes the solid so the normals all point outwards
    p.face(list(rings[0]))
    return [p.to_object("Rock__island")]


def bus_shelter():
    glass, pole, wood = Part(), Part(), Part()
    pole.box(-1.7, 1.7, 2.45, 2.58, -0.75, 0.75)                       # roof
    for x in (-1.6, 1.6):
        pole.box(x - 0.05, x + 0.05, 0.0, 2.45, -0.7, -0.6)
        pole.box(x - 0.05, x + 0.05, 0.0, 2.45, 0.6, 0.7)
    glass.box(-1.6, 1.6, 0.25, 2.3, -0.66, -0.62)                      # back
    glass.box(-1.62, -1.58, 0.25, 2.3, -0.66, 0.66)                    # left
    glass.box(1.58, 1.62, 0.25, 2.3, -0.66, 0.66)                      # right
    wood.box(-1.3, 1.3, 0.45, 0.52, -0.5, -0.05)                       # bench seat
    wood.box(-1.3, 1.3, 0.5, 0.95, -0.55, -0.5)                        # bench back
    pole.box(-1.25, -1.15, 0.0, 0.45, -0.45, -0.1)
    pole.box(1.15, 1.25, 0.0, 0.45, -0.45, -0.1)
    return [glass.to_object("Glass__panes"), pole.to_object("Pole__frame"), wood.to_object("Wood__bench")]


def market_stall():
    wood, pole, a, b = Part(), Part(), Part(), Part()
    wood.box(-1.1, 1.1, 0.8, 0.9, -0.5, 0.5)                           # table top
    for x in (-1.0, 1.0):
        for z in (-0.4, 0.4):
            wood.box(x - 0.04, x + 0.04, 0.0, 0.8, z - 0.04, z + 0.04)
    for x in (-1.15, 1.15):
        pole.box(x - 0.03, x + 0.03, 0.0, 2.3, -0.62, -0.56)           # rear poles
        pole.box(x - 0.03, x + 0.03, 0.0, 1.9, 0.56, 0.62)             # front poles
    n = 8
    for i in range(n):                                                  # striped awning, sloping forward
        x0 = -1.25 + 2.5 * i / n
        x1 = -1.25 + 2.5 * (i + 1) / n
        quad = [(x0, 2.3, -0.7), (x1, 2.3, -0.7), (x1, 1.9, 0.75), (x0, 1.9, 0.75)]
        (a if i % 2 == 0 else b).face(quad)
        (a if i % 2 == 0 else b).face(list(reversed(quad)))
    fr, fg, fy = Part(), Part(), Part()
    fr.box(-0.9, -0.4, 0.9, 1.1, -0.35, 0.05)
    fg.box(-0.25, 0.25, 0.9, 1.1, -0.35, 0.05)
    fy.box(0.4, 0.9, 0.9, 1.1, -0.35, 0.05)
    return [wood.to_object("Wood__table"), pole.to_object("Pole__poles"), a.to_object("AwningA__stripes"),
            b.to_object("AwningB__stripes"), fr.to_object("FruitR__crate"), fg.to_object("FruitG__crate"), fy.to_object("FruitY__crate")]


def tunnel_section():
    stone, lamp = Part(), Part()
    w, h, t, L = 6.0, 6.0, 0.8, 10.0                                    # half width, height, wall thickness, length
    stone.box(-w - t, -w, 0.0, h + t, 0.0, L, skip=("front", "back"))
    stone.box(w, w + t, 0.0, h + t, 0.0, L, skip=("front", "back"))
    stone.box(-w - t, w + t, h, h + t, 0.0, L, skip=("front", "back"))
    for z in (2.5, 7.5):
        lamp.box(-0.6, 0.6, h - 0.12, h - 0.02, z - 0.3, z + 0.3)
    return [stone.to_object("Stone__tunnel"), lamp.to_object("TunnelLamp__lamps")]


def tunnel_portal():
    stone, dark = Part(), Part()
    w, h, W, H, d = 6.0, 6.0, 10.0, 9.0, 1.4
    stone.box(-W, -w, 0.0, H, 0.0, d)
    stone.box(w, W, 0.0, H, 0.0, d)
    stone.box(-w, w, h, H, 0.0, d)
    stone.box(-W - 0.3, W + 0.3, H, H + 0.4, -0.1, d + 0.2)           # cornice
    return [stone.to_object("Stone__portal")]


def fountain():
    stone, water = Part(), Part()
    stone.cylinder(0.0, 0.0, 3.0, 0.0, 0.45, 24)
    stone.cylinder(0.0, 0.0, 1.4, 0.45, 1.5, 16, 1.0)
    stone.cylinder(0.0, 0.0, 0.25, 1.5, 2.4, 10, 0.12)
    water.cylinder(0.0, 0.0, 2.7, 0.40, 0.5, 24)
    water.cylinder(0.0, 0.0, 1.3, 1.45, 1.55, 16)
    return [stone.to_object("Stone__fountain"), water.to_object("Water__basin")]


def bird():
    p = Part()
    wing = [(0.0, 0.0, 0.1), (0.28, 0.06, -0.05), (0.0, 0.0, -0.12)]
    wing2 = [(0.0, 0.0, 0.1), (0.0, 0.0, -0.12), (-0.28, 0.06, -0.05)]
    for q in (wing, wing2):
        p.face(q)
        p.face(list(reversed(q)))
    return [p.to_object("Bird__body")]


def main():
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(os.path.dirname(BLEND), exist_ok=True)
    for name, fn in (("island_rock", island_rock), ("bus_shelter", bus_shelter), ("market_stall", market_stall),
                     ("tunnel_section", tunnel_section), ("tunnel_portal", tunnel_portal),
                     ("fountain", fountain), ("bird", bird)):
        clear()
        export(name, fn())
        if name == "island_rock":
            bpy.ops.wm.save_as_mainfile(filepath=BLEND)


main()
